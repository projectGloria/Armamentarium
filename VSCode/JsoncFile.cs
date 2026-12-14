
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace BraveTweaker
{
    internal sealed class JsoncFile
    {
        private static readonly Regex Scalar = new Regex(@"\G(?:true|false|null|-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?)");
        private static readonly Regex Quoted = new Regex(@"\G""(?:[^""\\\x00-\x1f]|\\(?:[""\\/bfnrt]|u[0-9a-fA-F]{4}))*""");
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();

        private sealed class Node
        {
            public int Start;
            public int End;
            public List<Member> Members;
            public string Canonical;
        }

        private sealed class Member
        {
            public string Key;
            public int Start;
            public int Comma = -1;
            public Node Value;
        }

        private int position;
        private Node root;
        public string Text { get; private set; }

        public JsoncFile(string text)
        {
            Parse(text);
        }

        private void Parse(string text)
        {
            Text = text;
            position = 0;
            SkipTrivia();
            root = ReadValue(0);
            SkipTrivia();
            if (root.Members == null || position != Text.Length)
                throw Invalid("Expected one JSON object");
        }

        public string Read(string[] path)
        {
            Node node = Find(path);
            return node == null ? null : Text.Substring(node.Start, node.End - node.Start);
        }

        public static bool Equivalent(string first, string second)
        {
            if (first == second) return true;
            if (first == null || second == null) return false;
            return Canonical(first) == Canonical(second);
        }

        internal static string Canonical(string value)
        {
            return new JsoncFile("{\"value\":" + value + "}").root.Members[0].Value.Canonical;
        }

        public void Set(string[] path, string value)
        {
            var parentPath = path.Take(path.Length - 1).ToArray();
            Node parent = Find(parentPath);
            if (parent == null)
            {
                if (value == null) return;
                Set(parentPath, "{}");
                parent = Find(parentPath);
            }
            EnsureObject(parent);
            string key = path[path.Length - 1];
            int index = parent.Members.FindIndex(member => member.Key == key);

            if (index >= 0)
            {
                Member member = parent.Members[index];
                if (Equivalent(Text.Substring(member.Value.Start, member.Value.End - member.Value.Start), value))
                    return;
                string updated = Text;
                if (value != null)
                    updated = updated.Remove(member.Value.Start, member.Value.End - member.Value.Start).Insert(member.Value.Start, value);
                else
                {
                    if (member.Comma >= 0) updated = updated.Remove(member.Comma, 1);
                    updated = updated.Remove(member.Start, member.Value.End - member.Start);
                    if (member.Comma < 0 && index > 0)
                        updated = updated.Remove(parent.Members[index - 1].Comma, 1);
                }
                Parse(updated);
                return;
            }

            if (value == null) return;
            string newline = Text.Contains("\r\n") ? "\r\n" : "\n";
            string indent = parent.Members.Count > 0 ? LineIndent(parent.Members[0].Start) : null;
            if (indent == null)
                indent = (LineIndent(parent.End - 1) ?? new string(' ', (path.Length - 1) * 4)) + "    ";

            string entry = Serializer.Serialize(key) + ": " + value;
            string changed;
            int close = parent.End - 1;
            string closeIndent = LineIndent(close);
            if (closeIndent == null)
                changed = Text.Insert(close, " " + entry + " ");
            else
                changed = Text.Insert(close - closeIndent.Length, indent + entry + newline);

            if (parent.Members.Count > 0)
            {
                Member last = parent.Members[parent.Members.Count - 1];
                if (last.Comma < 0)
                    changed = changed.Insert(last.Value.End, ",");
            }
            Parse(changed);
        }

        private string LineIndent(int index)
        {
            int line = index == 0 ? 0 : Text.LastIndexOf('\n', index - 1) + 1;
            for (int i = line; i < index; i++)
                if (Text[i] != ' ' && Text[i] != '\t') return null;
            return Text.Substring(line, index - line);
        }

        private Node Find(IEnumerable<string> path)
        {
            Node node = root;
            foreach (string key in path)
            {
                EnsureObject(node);
                Member member = node.Members.Find(m => m.Key == key);
                if (member == null) return null;
                node = member.Value;
            }
            return node;
        }

        private static void EnsureObject(Node node)
        {
            if (node.Members == null)
                throw new InvalidDataException("A settings section must contain a JSON object.");
        }

        private Node ReadValue(int depth)
        {
            if (depth == 128) throw Invalid("JSON is nested too deeply");
            SkipTrivia();
            var node = new Node { Start = position };
            if (Take('{'))
            {
                node.Members = new List<Member>();
                var keys = new HashSet<string>(StringComparer.Ordinal);
                SkipTrivia();
                while (!Take('}'))
                {
                    var member = new Member { Start = position, Key = ReadString() };
                    if (!keys.Add(member.Key)) throw Invalid("Duplicate key " + member.Key);
                    SkipTrivia();
                    Require(':');
                    member.Value = ReadValue(depth + 1);
                    node.Members.Add(member);
                    SkipTrivia();
                    if (Take('}')) break;
                    Require(',');
                    member.Comma = position - 1;
                    SkipTrivia();
                }
                node.Canonical = "{" + string.Join(",", node.Members.OrderBy(m => m.Key, StringComparer.Ordinal)
                    .Select(m => Serializer.Serialize(m.Key) + ":" + m.Value.Canonical)) + "}";
            }
            else if (Take('['))
            {
                var elements = new List<string>();
                SkipTrivia();
                while (!Take(']'))
                {
                    elements.Add(ReadValue(depth + 1).Canonical);
                    SkipTrivia();
                    if (Take(']')) break;
                    Require(',');
                    SkipTrivia();
                }
                node.Canonical = "[" + string.Join(",", elements) + "]";
            }
            else if (position < Text.Length && Text[position] == '"')
                node.Canonical = Serializer.Serialize(ReadString());
            else
            {
                Match match = Scalar.Match(Text, position);
                if (!match.Success) throw Invalid("Expected a JSON value");
                position += match.Length;
                node.Canonical = match.Value;
            }
            node.End = position;
            return node;
        }

        private string ReadString()
        {
            Match match = Quoted.Match(Text, position);
            if (!match.Success) throw Invalid("Expected a JSON string");
            position += match.Length;
            return Serializer.Deserialize<string>(match.Value);
        }

        private void SkipTrivia()
        {
            while (position < Text.Length)
            {
                char current = Text[position];
                if (current == ' ' || current == '\t' || current == '\n' || current == '\r')
                {
                    position++;
                    continue;
                }
                if (position + 1 >= Text.Length || current != '/') return;
                if (Text[position + 1] == '/')
                {
                    position += 2;
                    while (position < Text.Length && Text[position] != '\n' && Text[position] != '\r') position++;
                }
                else if (Text[position + 1] == '*')
                {
                    int end = Text.IndexOf("*/", position + 2, StringComparison.Ordinal);
                    if (end < 0) throw Invalid("Unclosed comment");
                    position = end + 2;
                }
                else return;
            }
        }

        private bool Take(char token)
        {
            if (position >= Text.Length || Text[position] != token) return false;
            position++;
            return true;
        }

        private void Require(char token)
        {
            if (!Take(token)) throw Invalid("Expected '" + token + "'");
        }

        private InvalidDataException Invalid(string detail)
        {
            return new InvalidDataException(detail + " at character " + (position + 1) + ".");
        }
    }
}
