
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

namespace BraveTweaker
{
    internal sealed class BuiltInExtensionState : IDisposable
    {
        private const string Key = "extensionsIdentifiers/disabled";
        private const int SqliteRow = 100;
        private const int SqliteDone = 101;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private IntPtr database;

        internal BuiltInExtensionState(string file)
        {
            if (!File.Exists(file)) throw new FileNotFoundException("Open this VS Code profile once to create its state database.", file);
            int status = sqlite3_open_v2(Utf8(file), out database, 2, IntPtr.Zero);
            if (status != 0)
            {
                Dispose();
                throw new IOException("Could not open the VS Code state database (SQLite " + status + ").");
            }
        }

        internal string[] Disabled()
        {
            return ReadEntries().Select(Id).Where(id => id != null).ToArray();
        }

        internal int SetDisabled(IEnumerable<string> identifiers, bool disable, Action<string> backup)
        {
            var ids = new HashSet<string>(identifiers, StringComparer.OrdinalIgnoreCase);
            if (ids.Any(id => !CodeDebloat.BuiltInIds.Contains(id, StringComparer.OrdinalIgnoreCase)))
                throw new ArgumentException("Only listed optional built-in extensions can be changed.");
            Execute("BEGIN IMMEDIATE");
            try
            {
                var entries = ReadEntries();
                string original = json.Serialize(entries);
                int changes;
                if (disable)
                {
                    var current = new HashSet<string>(entries.Select(Id), StringComparer.OrdinalIgnoreCase);
                    string[] added = ids.Where(id => !current.Contains(id)).ToArray();
                    entries.AddRange(added.Select(id => new Dictionary<string, object> { { "id", id } }));
                    changes = added.Length;
                }
                else
                {
                    changes = entries.RemoveAll(entry => ids.Contains(Id(entry)));
                }
                if (changes > 0)
                {
                    backup(original);
                    using (var statement = Prepare("INSERT OR REPLACE INTO ItemTable (key, value) VALUES (?, ?)"))
                    {
                        Bind(statement.Value, 1, Key);
                        Bind(statement.Value, 2, json.Serialize(entries));
                        Check(sqlite3_step(statement.Value), SqliteDone);
                    }
                }
                Execute("COMMIT");
                return changes;
            }
            catch
            {
                Execute("ROLLBACK");
                throw;
            }
        }

        private static string Id(Dictionary<string, object> entry)
        {
            object id;
            return entry != null && entry.TryGetValue("id", out id) ? id as string : null;
        }

        private List<Dictionary<string, object>> ReadEntries()
        {
            using (var statement = Prepare("SELECT value FROM ItemTable WHERE key = ?"))
            {
                Bind(statement.Value, 1, Key);
                int status = sqlite3_step(statement.Value);
                if (status == SqliteDone) return new List<Dictionary<string, object>>();
                Check(status, SqliteRow);
                var value = sqlite3_column_text(statement.Value, 0);
                var bytes = new byte[sqlite3_column_bytes(statement.Value, 0)];
                if (value == IntPtr.Zero || bytes.Length == 0) throw new InvalidDataException("The disabled extensions list has an unexpected type.");
                Marshal.Copy(value, bytes, 0, bytes.Length);
                var result = json.Deserialize<List<Dictionary<string, object>>>(Encoding.UTF8.GetString(bytes));
                if (result == null || result.Any(entry => Id(entry) == null))
                    throw new InvalidDataException("The disabled extensions list has an unexpected format.");
                return result;
            }
        }

        private void Execute(string command)
        {
            using (var statement = Prepare(command))
                Check(sqlite3_step(statement.Value), SqliteDone);
        }

        private Statement Prepare(string sql)
        {
            IntPtr pointer;
            int status = sqlite3_prepare_v2(database, Utf8(sql), -1, out pointer, IntPtr.Zero);
            if (status != 0)
            {
                if (pointer != IntPtr.Zero) sqlite3_finalize(pointer);
                Check(status, 0);
            }
            return new Statement(pointer);
        }

        private void Bind(IntPtr statement, int index, string value)
        {
            byte[] utf8 = Utf8(value);
            Check(sqlite3_bind_text(statement, index, utf8, utf8.Length - 1, new IntPtr(-1)), 0);
        }

        private static byte[] Utf8(string value) { return Encoding.UTF8.GetBytes(value + "\0"); }

        private static void Check(int status, int expected)
        {
            if (status != expected)
                throw new IOException("The VS Code database returned SQLite " + status + ". Close VS Code or open Extensions in VS Code to make the change.");
        }

        public void Dispose()
        {
            if (database == IntPtr.Zero) return;
            sqlite3_close(database);
            database = IntPtr.Zero;
        }

        private sealed class Statement : IDisposable
        {
            public IntPtr Value { get; private set; }
            public Statement(IntPtr value) { Value = value; }
            public void Dispose() { sqlite3_finalize(Value); }
        }

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_open_v2(byte[] name, out IntPtr handle, int flags, IntPtr vfs);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_close(IntPtr handle);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_prepare_v2(IntPtr handle, byte[] sql, int length, out IntPtr statement, IntPtr tail);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_finalize(IntPtr statement);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_bind_text(IntPtr statement, int index, byte[] value, int length, IntPtr destructor);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_step(IntPtr statement);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sqlite3_column_text(IntPtr statement, int column);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_column_bytes(IntPtr statement, int column);
    }
}
