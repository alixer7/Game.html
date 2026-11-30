// Read-only SQLite 3 file reader in plain C# (no native library: works in the Editor, on Android/iOS/IL2CPP).
//
// The original game reads its database (players, teams, leagues) through SQLite 3.7.3 (Blunted2 utils/database.cpp).
// This reader loads every table of a database file into memory: rows in rowid order, values typed as SQLite stores
// them (null, long, double, string, byte[]). Implemented from the documented file format
// (https://www.sqlite.org/fileformat2.html): table b-trees, overflow pages, records, varints. Index b-trees are not
// needed (all queries of the game are evaluated in memory, see Database.cs).

using System;
using System.Collections.Generic;
using System.Text;

namespace GameplayFootball.Blunted
{
    public sealed class SqliteTable
    {
        public string name;
        public string sql;
        public readonly List<string> columns = new List<string>();
        /// <summary>column index of an "INTEGER PRIMARY KEY" (rowid alias), or -1</summary>
        public int rowidAliasColumn = -1;
        public readonly List<long> rowids = new List<long>();
        public readonly List<object[]> rows = new List<object[]>();

        public int ColumnIndex(string column)
        {
            for (int i = 0; i < columns.Count; i++) if (string.Equals(columns[i], column, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }
    }

    public sealed class SqliteFile
    {
        readonly byte[] data;
        readonly int pageSize;
        readonly int usableSize;
        readonly Encoding textEncoding;

        public readonly Dictionary<string, SqliteTable> tables = new Dictionary<string, SqliteTable>(StringComparer.OrdinalIgnoreCase);

        public SqliteFile(byte[] data)
        {
            this.data = data;
            if (data.Length < 100 || Encoding.ASCII.GetString(data, 0, 15) != "SQLite format 3") throw new FormatException("not a SQLite 3 database");
            pageSize = (data[16] << 8) | data[17];
            if (pageSize == 1) pageSize = 65536;
            usableSize = pageSize - data[20];
            int encoding = (int)ReadUInt32(56);
            textEncoding = encoding == 2 ? Encoding.Unicode : encoding == 3 ? Encoding.BigEndianUnicode : (Encoding)new UTF8Encoding(false);

            // sqlite_master: type, name, tbl_name, rootpage, sql
            var master = new List<KeyValuePair<long, object[]>>();
            ReadTableTree(1, master);
            foreach (KeyValuePair<long, object[]> entry in master)
            {
                object[] r = entry.Value;
                if (r.Length < 5 || !(r[0] is string type) || type != "table") continue;
                string name = (string)r[1];
                if (name.StartsWith("sqlite_", StringComparison.Ordinal)) continue;
                var table = new SqliteTable { name = name, sql = r[4] as string };
                ParseColumns(table);
                var rows = new List<KeyValuePair<long, object[]>>();
                ReadTableTree((int)(long)r[3], rows);
                foreach (KeyValuePair<long, object[]> row in rows)
                {
                    object[] values = new object[table.columns.Count];
                    for (int c = 0; c < values.Length && c < row.Value.Length; c++) values[c] = row.Value[c]; // ALTER TABLE ADD COLUMN: older rows are shorter
                    if (table.rowidAliasColumn >= 0) values[table.rowidAliasColumn] = row.Key;
                    table.rowids.Add(row.Key);
                    table.rows.Add(values);
                }
                tables[name] = table;
            }
        }

        // ------------------------------------------------------------------------------------------ b-tree

        int PageOffset(int page) { return (page - 1) * pageSize; }

        uint ReadUInt32(int offset) { return (uint)((data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3]); }
        int ReadUInt16(int offset) { return (data[offset] << 8) | data[offset + 1]; }

        long ReadVarint(ref int offset)
        {
            long value = 0;
            for (int i = 0; i < 8; i++)
            {
                byte b = data[offset++];
                value = (value << 7) | (long)(b & 0x7f);
                if ((b & 0x80) == 0) return value;
            }
            value = (value << 8) | data[offset++];
            return value;
        }

        void ReadTableTree(int page, List<KeyValuePair<long, object[]>> rows)
        {
            int pageStart = PageOffset(page);
            int header = page == 1 ? pageStart + 100 : pageStart;
            byte type = data[header];
            int cellCount = ReadUInt16(header + 3);
            if (type == 0x05) // interior table page
            {
                int cellPointers = header + 12;
                for (int i = 0; i < cellCount; i++)
                {
                    int cell = pageStart + ReadUInt16(cellPointers + i * 2);
                    ReadTableTree((int)ReadUInt32(cell), rows);
                }
                ReadTableTree((int)ReadUInt32(header + 8), rows); // right-most child
            }
            else if (type == 0x0d) // leaf table page
            {
                int cellPointers = header + 8;
                for (int i = 0; i < cellCount; i++)
                {
                    int offset = pageStart + ReadUInt16(cellPointers + i * 2);
                    long payloadSize = ReadVarint(ref offset);
                    long rowid = ReadVarint(ref offset);
                    byte[] payload = ReadPayload(offset, (int)payloadSize);
                    rows.Add(new KeyValuePair<long, object[]>(rowid, ParseRecord(payload)));
                }
            }
            else throw new FormatException("unexpected b-tree page type " + type + " on page " + page);
        }

        byte[] ReadPayload(int offset, int payloadSize)
        {
            int x = usableSize - 35;
            if (payloadSize <= x)
            {
                byte[] local = new byte[payloadSize];
                Buffer.BlockCopy(data, offset, local, 0, payloadSize);
                return local;
            }
            int m = ((usableSize - 12) * 32 / 255) - 23;
            int k = m + ((payloadSize - m) % (usableSize - 4));
            int localSize = k <= x ? k : m;
            byte[] payload = new byte[payloadSize];
            Buffer.BlockCopy(data, offset, payload, 0, localSize);
            int written = localSize;
            int overflowPage = (int)ReadUInt32(offset + localSize);
            while (written < payloadSize && overflowPage != 0)
            {
                int pageStart = PageOffset(overflowPage);
                int chunk = Math.Min(payloadSize - written, usableSize - 4);
                Buffer.BlockCopy(data, pageStart + 4, payload, written, chunk);
                written += chunk;
                overflowPage = (int)ReadUInt32(pageStart);
            }
            return payload;
        }

        object[] ParseRecord(byte[] p)
        {
            int offset = 0;
            long headerSize = ReadVarint(p, ref offset);
            var serialTypes = new List<long>();
            while (offset < headerSize) serialTypes.Add(ReadVarint(p, ref offset));
            int body = (int)headerSize;
            object[] values = new object[serialTypes.Count];
            for (int i = 0; i < serialTypes.Count; i++)
            {
                long t = serialTypes[i];
                switch (t)
                {
                    case 0: values[i] = null; break;
                    case 1: values[i] = (long)(sbyte)p[body]; body += 1; break;
                    case 2: values[i] = (long)(short)((p[body] << 8) | p[body + 1]); body += 2; break;
                    case 3: values[i] = SignExtend(BigEndian(p, body, 3), 24); body += 3; break;
                    case 4: values[i] = (long)(int)BigEndian(p, body, 4); body += 4; break;
                    case 5: values[i] = SignExtend(BigEndian(p, body, 6), 48); body += 6; break;
                    case 6: values[i] = (long)BigEndian(p, body, 8); body += 8; break;
                    case 7: values[i] = BitConverter.Int64BitsToDouble((long)BigEndian(p, body, 8)); body += 8; break;
                    case 8: values[i] = 0L; break;
                    case 9: values[i] = 1L; break;
                    default:
                        if (t >= 12 && (t & 1) == 0)
                        {
                            int n = (int)((t - 12) / 2);
                            byte[] blob = new byte[n];
                            Buffer.BlockCopy(p, body, blob, 0, n);
                            values[i] = blob;
                            body += n;
                        }
                        else if (t >= 13)
                        {
                            int n = (int)((t - 13) / 2);
                            values[i] = textEncoding.GetString(p, body, n);
                            body += n;
                        }
                        break;
                }
            }
            return values;
        }

        static long ReadVarint(byte[] p, ref int offset)
        {
            long value = 0;
            for (int i = 0; i < 8; i++)
            {
                byte b = p[offset++];
                value = (value << 7) | (long)(b & 0x7f);
                if ((b & 0x80) == 0) return value;
            }
            value = (value << 8) | p[offset++];
            return value;
        }

        static ulong BigEndian(byte[] p, int offset, int count)
        {
            ulong v = 0;
            for (int i = 0; i < count; i++) v = (v << 8) | p[offset + i];
            return v;
        }

        static long SignExtend(ulong v, int bits)
        {
            int shift = 64 - bits;
            return ((long)(v << shift)) >> shift;
        }

        // ------------------------------------------------------------------------------------------ schema

        static readonly string[] constraintKeywords = { "CONSTRAINT", "PRIMARY", "UNIQUE", "CHECK", "FOREIGN" };

        static void ParseColumns(SqliteTable table)
        {
            string sql = table.sql ?? "";
            int open = sql.IndexOf('(');
            int close = sql.LastIndexOf(')');
            if (open < 0 || close <= open) return;
            string body = sql.Substring(open + 1, close - open - 1);

            // split at top-level commas
            var parts = new List<string>();
            int depth = 0, start = 0;
            char quote = '\0';
            for (int i = 0; i < body.Length; i++)
            {
                char ch = body[i];
                if (quote != '\0') { if (ch == quote) quote = '\0'; continue; }
                if (ch == '"' || ch == '\'' || ch == '`') { quote = ch; continue; }
                if (ch == '[') { quote = ']'; continue; }
                if (ch == '(') depth++;
                else if (ch == ')') depth--;
                else if (ch == ',' && depth == 0) { parts.Add(body.Substring(start, i - start)); start = i + 1; }
            }
            parts.Add(body.Substring(start));

            foreach (string rawPart in parts)
            {
                string part = rawPart.Trim();
                if (part.Length == 0) continue;
                string firstWord = part.Split(new[] { ' ', '\t', '\r', '\n', '(' }, StringSplitOptions.RemoveEmptyEntries)[0].ToUpperInvariant();
                if (Array.IndexOf(constraintKeywords, firstWord) >= 0) continue;

                string name;
                string rest;
                char q = part[0];
                if (q == '"' || q == '`' || q == '[' || q == '\'')
                {
                    char endQuote = q == '[' ? ']' : q;
                    int end = part.IndexOf(endQuote, 1);
                    name = part.Substring(1, end - 1);
                    rest = part.Substring(end + 1);
                }
                else
                {
                    int end = 0;
                    while (end < part.Length && !char.IsWhiteSpace(part[end])) end++;
                    name = part.Substring(0, end);
                    rest = part.Substring(end);
                }
                string restUpper = " " + string.Join(" ", rest.ToUpperInvariant().Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)) + " ";
                if (restUpper.StartsWith(" INTEGER PRIMARY KEY", StringComparison.Ordinal) && !restUpper.Contains(" DESC ")) table.rowidAliasColumn = table.columns.Count;
                table.columns.Add(name);
            }
        }
    }
}
