// Port of blunted2/src/utils/xmlloader.{hpp,cpp} - the engine's tiny XML-ish parser.
// Original: written by bastiaan konings schuiling 2008 - 2014, public domain.
//
// Semantics kept on purpose: no attributes, values have ALL whitespace removed, children are a
// std::multimap (sorted by tag, insertion order among equal tags), find() returns the first match.

using System;
using System.Collections.Generic;
using System.Text;

namespace GameplayFootball.Blunted
{
    public sealed class XMLTree
    {
        public string value = "";

        /// <summary>std::multimap&lt;std::string, XMLTree&gt; - kept sorted by key (ordinal), stable for equal keys.</summary>
        public readonly List<KeyValuePair<string, XMLTree>> children = new List<KeyValuePair<string, XMLTree>>();

        public void InsertChild(string tag, XMLTree child)
        {
            // multimap::insert places the new element after existing equal keys
            int i = children.Count;
            while (i > 0 && string.CompareOrdinal(children[i - 1].Key, tag) > 0) i--;
            children.Insert(i, new KeyValuePair<string, XMLTree>(tag, child));
        }

        /// <summary>multimap::find - first child with this tag, or null.</summary>
        public XMLTree FindChild(string tag)
        {
            for (int i = 0; i < children.Count; i++)
            {
                if (children[i].Key == tag) return children[i].Value;
            }
            return null;
        }

        /// <summary>C++ value-copy of the struct (deep copy).</summary>
        public XMLTree Clone()
        {
            var t = new XMLTree { value = value };
            for (int i = 0; i < children.Count; i++)
            {
                t.children.Add(new KeyValuePair<string, XMLTree>(children[i].Key, children[i].Value.Clone()));
            }
            return t;
        }
    }

    public sealed class XMLLoader
    {
        /// <summary>LoadFile: the file contents are first joined WITHOUT newlines (file_to_string).</summary>
        public XMLTree LoadFileContents(string contents)
        {
            string source = StringUtils.file_to_string(contents);
            XMLTree tree = new XMLTree();
            BuildTree(tree, source);
            return tree;
        }

        public XMLTree Load(string file)
        {
            XMLTree tree = new XMLTree();
            BuildTree(tree, file);
            return tree;
        }

        public string GetSource(XMLTree source, int depth = 0)
        {
            var result = new StringBuilder();
            if (source.children.Count == 0)
            {
                if (source.value != "")
                {
                    result.Append('\t', depth);
                    result.Append(source.value);
                    result.Append("\n");
                }
            }
            else
            {
                foreach (var child in source.children)
                {
                    result.Append('\t', depth);
                    result.Append("<" + child.Key + ">\n");
                    result.Append(GetSource(child.Value, depth + 1));
                    result.Append('\t', depth);
                    result.Append("</" + child.Key + ">\n");
                }
            }
            return result.ToString();
        }

        static bool IsCSpace(char c)
        {
            return c == ' ' || c == '\t' || c == '\n' || c == '\v' || c == '\f' || c == '\r';
        }

        void BuildTree(XMLTree tree, string source)
        {
            int index = source.IndexOf('<', 0);
            if (index < 0)
            {
                // no tags, must be a value
                var sb = new StringBuilder(source.Length);
                foreach (char c in source) if (!IsCSpace(c)) sb.Append(c);
                tree.value = sb.ToString();
                return;
            }

            // a tag (or multiple), so must contain children
            while (index >= 0)
            {
                int index_end = Find(source, ">", index);
                string tag = source.Substring(index + 1, index_end - index - 1);
                index = index_end;

                // index is now directly behind opening tag
                // find closing tag
                int recurse_counter = 1;
                while (recurse_counter != 0)
                {
                    int index_nexttag_open = Find(source, "<" + tag + ">", index_end + 1);
                    int index_nexttag_close = Find(source, "</" + tag + ">", index_end + 1);

                    // (npos is the largest size_t, so "open > close || open == npos" works with npos = int.MaxValue)
                    if (index_nexttag_open > index_nexttag_close || index_nexttag_open == npos)
                    {
                        recurse_counter--;
                        index_end = index_nexttag_close;
                    }
                    else
                    {
                        recurse_counter++;
                        index_end = index_nexttag_open;
                    }

                    if (index_end == npos)
                    {
                        Log.Fatal("XMLLoader", "BuildTree", "No closing tag found for <" + tag + ">");
                    }
                }

                string data = source.Substring(index + 1, index_end - index - 1);

                XMLTree child = new XMLTree();
                BuildTree(child, data);
                tree.InsertChild(tag, child);

                // close
                index = Find(source, ">", index_end);
                // find next tag
                index = index == npos ? -1 : source.IndexOf('<', index);
            }
        }

        const int npos = int.MaxValue;

        static int Find(string s, string needle, int from)
        {
            if (from > s.Length) return npos;
            int i = s.IndexOf(needle, from, StringComparison.Ordinal);
            return i < 0 ? npos : i;
        }
    }
}
