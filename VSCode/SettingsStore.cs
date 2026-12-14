
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace BraveTweaker
{
    internal sealed class SettingChange
    {
        public string[] Path { get; private set; }
        public string Value { get; private set; }
        public Func<string, string> Transform { get; private set; }
        public SettingChange(string[] path, string value, Func<string, string> transform = null)
        {
            Path = path;
            Value = value;
            Transform = transform;
        }
    }

    internal sealed class SettingsStore
    {
        private readonly string stateDirectory;
        private readonly JavaScriptSerializer serializer = new JavaScriptSerializer();

        public SettingsStore(string stateDirectory)
        {
            this.stateDirectory = stateDirectory;
        }

        internal sealed class Entry
        {
            public string[] Path { get; set; }
            public string Before { get; set; }
            public string Applied { get; set; }
        }

        internal sealed class Transaction
        {
            public List<Entry> Previous { get; set; }
            public List<Entry> Next { get; set; }
            public List<Entry> Writes { get; set; }
        }

        public JsoncFile Read(string file)
        {
            return Open(file).Document;
        }

        public int Apply(string file, IEnumerable<SettingChange> changes, SettingChange expected = null)
        {
            Snapshot original = Open(file);
            string journal = JournalPath(file);
            var previous = LoadJournal(journal, original.Document);
            if (expected != null && !JsoncFile.Equivalent(original.Document.Read(expected.Path), expected.Value))
                throw new InvalidOperationException("This value changed after it was loaded. Reload from disk before saving.");

            var next = new List<Entry>(previous);
            var writes = new List<Entry>();
            foreach (SettingChange change in changes)
            {
                string before = original.Document.Read(change.Path);
                string value = change.Transform == null ? change.Value : change.Transform(before);
                Entry prior = next.Find(item => item.Path.SequenceEqual(change.Path));
                if (prior != null && !JsoncFile.Equivalent(prior.Applied, before))
                    throw new InvalidOperationException("This setting changed outside Armamentarium: " + string.Join(" / ", change.Path));
                if (JsoncFile.Equivalent(before, value)) continue;

                original.Document.Set(change.Path, value);
                writes.Add(new Entry { Path = change.Path, Before = before, Applied = value });
                if (prior != null) next.Remove(prior);
                string restore = prior == null ? before : prior.Before;
                if (!JsoncFile.Equivalent(restore, value))
                    next.Add(new Entry { Path = change.Path, Before = restore, Applied = value });
            }
            Commit(file, original, journal, previous, next, writes);
            return writes.Count;
        }

        public int Revert(string file, Action<string> reportConflict, Func<string[], bool> includes = null)
        {
            Snapshot original = Open(file);
            string journal = JournalPath(file);
            var previous = LoadJournal(journal, original.Document);
            var next = new List<Entry>(previous);
            var writes = new List<Entry>();
            foreach (Entry entry in previous.Where(entry => includes == null || includes(entry.Path)))
            {
                string actual = original.Document.Read(entry.Path);
                if (JsoncFile.Equivalent(actual, entry.Before))
                {
                    next.Remove(entry);
                    continue;
                }
                if (!JsoncFile.Equivalent(actual, entry.Applied))
                {
                    reportConflict(string.Join(" / ", entry.Path));
                    continue;
                }
                original.Document.Set(entry.Path, entry.Before);
                writes.Add(new Entry { Path = entry.Path, Before = actual, Applied = entry.Before });
                next.Remove(entry);
            }
            Commit(file, original, journal, previous, next, writes);
            return writes.Count;
        }

        private void Commit(string file, Snapshot snapshot, string journal,
            List<Entry> previous, List<Entry> next, List<Entry> writes)
        {
            if (writes.Count == 0)
            {
                if (previous.Count != next.Count) SaveJournal(journal, next);
                return;
            }
            var transaction = new Transaction { Previous = previous, Next = next, Writes = writes };
            SaveText(journal + ".pending", serializer.Serialize(transaction));
            WriteAtomic(file, snapshot.Encoding.GetPreamble().Concat(snapshot.Encoding.GetBytes(snapshot.Document.Text)).ToArray(),
                snapshot.Bytes, checkSnapshot: true);
            SaveJournal(journal, next);
            File.Delete(journal + ".pending");
        }

        private List<Entry> LoadJournal(string path, JsoncFile document)
        {
            string pending = path + ".pending";
            if (File.Exists(pending))
            {
                var transaction = serializer.Deserialize<Transaction>(File.ReadAllText(pending));
                var recovered = new List<Entry>(transaction.Previous);
                foreach (Entry write in transaction.Writes)
                {
                    string actual = document.Read(write.Path);
                    if (JsoncFile.Equivalent(actual, write.Before)) continue;
                    // An uncertain write retains an expected value so a later revert exposes a conflict.
                    recovered.RemoveAll(entry => entry.Path.SequenceEqual(write.Path));
                    Entry next = transaction.Next.Find(entry => entry.Path.SequenceEqual(write.Path));
                    if (next != null) recovered.Add(next);
                    else if (!JsoncFile.Equivalent(actual, write.Applied))
                    {
                        Entry prior = transaction.Previous.Find(entry => entry.Path.SequenceEqual(write.Path));
                        if (prior != null) recovered.Add(prior);
                    }
                }
                SaveJournal(path, recovered);
                File.Delete(pending);
                return recovered;
            }
            return File.Exists(path)
                ? serializer.Deserialize<List<Entry>>(File.ReadAllText(path))
                : new List<Entry>();
        }

        private void SaveJournal(string path, List<Entry> entries)
        {
            if (entries.Count == 0) File.Delete(path);
            else SaveText(path, serializer.Serialize(entries));
        }

        private static void SaveText(string path, string text)
        {
            WriteAtomic(path, Encoding.UTF8.GetBytes(text), null, checkSnapshot: false);
        }

        private string JournalPath(string file)
        {
            Directory.CreateDirectory(stateDirectory);
            using (var sha = SHA256.Create())
            {
                string name = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(
                    Path.GetFullPath(file).ToUpperInvariant()))).Replace("-", "");
                return Path.Combine(stateDirectory, name + ".json");
            }
        }

        private sealed class Snapshot
        {
            public byte[] Bytes;
            public Encoding Encoding;
            public JsoncFile Document;
        }

        private static Snapshot Open(string file)
        {
            byte[] bytes;
            try { bytes = File.ReadAllBytes(file); }
            catch (FileNotFoundException) { bytes = null; }
            catch (DirectoryNotFoundException) { bytes = null; }

            Encoding encoding = new UTF8Encoding(false, true);
            if (bytes != null)
            {
                if (Begins(bytes, 0xEF, 0xBB, 0xBF)) encoding = new UTF8Encoding(true, true);
                else if (Begins(bytes, 0xFF, 0xFE)) encoding = new UnicodeEncoding(false, true, true);
                else if (Begins(bytes, 0xFE, 0xFF)) encoding = new UnicodeEncoding(true, true, true);
            }
            int offset = encoding.GetPreamble().Length;
            string text = bytes == null ? "{}" + Environment.NewLine : encoding.GetString(bytes, offset, bytes.Length - offset);
            return new Snapshot { Bytes = bytes, Encoding = encoding, Document = new JsoncFile(text) };
        }

        private static bool Begins(byte[] bytes, params byte[] signature)
        {
            return bytes.Take(signature.Length).SequenceEqual(signature);
        }

        private static void WriteAtomic(string path, byte[] contents, byte[] expected, bool checkSnapshot)
        {
            string directory = Path.GetDirectoryName(path);
            Directory.CreateDirectory(directory);
            string temporary = Path.Combine(directory, ".armamentarium-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(contents, 0, contents.Length);
                    stream.Flush(true);
                }
                string backup = temporary + ".backup";
                for (int attempt = 0; ; attempt++)
                {
                    try
                    {
                        bool exists = File.Exists(path);
                        if (checkSnapshot && (exists != (expected != null) ||
                            (exists && !File.ReadAllBytes(path).SequenceEqual(expected))))
                            throw new IOException("The file changed while this action was running. Review it and retry.");
                        if (exists) File.Replace(temporary, path, backup);
                        else File.Move(temporary, path);
                        File.Delete(backup);
                        break;
                    }
                    catch (IOException ex)
                    {
                        int reason = ex.HResult & 0xFFFF;
                        if (attempt < 2 && (reason == 32 || reason == 33 || reason == 1175) && File.Exists(temporary))
                        {
                            Thread.Sleep(60 * (attempt + 1));
                            continue;
                        }
                        if (File.Exists(backup) && !File.Exists(path))
                            File.Move(backup, path);
                        throw;
                    }
                }
            }
            finally
            {
                File.Delete(temporary);
            }
        }
    }
}
