// Port of Blunted2 utils/database.{hpp,cpp}: Database::Query(sql) -> DatabaseResult (header + rows of text).
//
// The original passes the SQL to SQLite 3.7.3 (sqlite3_get_table). Here the tables are loaded into memory by
// SqliteFile and the statement is evaluated by a small interpreter covering the SQL the game uses, so every call
// site keeps the original query string. Values come back as sqlite3_get_table returns them: NULL -> "",
// integers in decimal, reals formatted like SQLite's "%!.15g", text as is.
//
// Supported now: SELECT <columns | *> FROM table[, table] [WHERE expr] [ORDER BY col [ASC|DESC], ...] [LIMIT n]
// with =, ==, !=, <>, <, <=, >, >=, AND, OR, NOT, parentheses, number and string literals, table.column.
// The statements that modify the database (league mode: UPDATE / INSERT / CREATE / ALTER) are added in phase 8.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace GameplayFootball.Blunted
{
    public sealed class DatabaseResult
    {
        public readonly List<string> header = new List<string>();
        public readonly List<List<string>> data = new List<List<string>>();
    }

    public sealed class Database
    {
        SqliteFile file;

        public bool Load(byte[] sqliteFileBytes)
        {
            try
            {
                file = new SqliteFile(sqliteFileBytes);
                return true;
            }
            catch (Exception e)
            {
                Log.Error("Database", "Load", "could not open database: " + e.Message);
                file = null;
                return false;
            }
        }

        public SqliteTable GetTable(string name)
        {
            return file != null && file.tables.TryGetValue(name, out SqliteTable t) ? t : null;
        }

        public DatabaseResult Query(string query)
        {
            var result = new DatabaseResult();
            try
            {
                var parser = new SqlParser(query);
                parser.ParseSelect(this, result);
            }
            catch (Exception e)
            {
                Log.Fatal("Database", "Query", "SQLite error message: '" + e.Message + "' in query: " + query);
            }
            return result;
        }

        // ------------------------------------------------------------------------------------------ values

        /// <summary>sqlite3_get_table's text of a value (sqlite3_column_text).</summary>
        public static string ToText(object value)
        {
            switch (value)
            {
                case null: return "";
                case long l: return l.ToString(CultureInfo.InvariantCulture);
                case double d: return RealToText(d);
                case string s: return s;
                case byte[] b:
                    int n = Array.IndexOf(b, (byte)0);
                    return Encoding.UTF8.GetString(b, 0, n < 0 ? b.Length : n); // copied as a C string
                default: return value.ToString();
            }
        }

        /// <summary>SQLite's "%!.15g": 15 significant digits, always with a decimal point.</summary>
        public static string RealToText(double d)
        {
            if (double.IsNaN(d)) return "NaN";
            if (double.IsInfinity(d)) return d > 0 ? "Inf" : "-Inf";
            string s = d.ToString("G15", CultureInfo.InvariantCulture);
            int e = s.IndexOf('E');
            string mantissa = e >= 0 ? s.Substring(0, e) : s;
            string exponent = "";
            if (e >= 0)
            {
                int exp = int.Parse(s.Substring(e + 1), CultureInfo.InvariantCulture);
                exponent = "e" + (exp < 0 ? "-" : "+") + Math.Abs(exp).ToString("00", CultureInfo.InvariantCulture);
            }
            if (mantissa.IndexOf('.') < 0) mantissa += ".0";
            return mantissa + exponent;
        }

        /// <summary>SQLite comparison order: NULL &lt; numbers &lt; text &lt; blob.</summary>
        internal static int Compare(object a, object b)
        {
            int ca = TypeClass(a), cb = TypeClass(b);
            if (ca != cb)
            {
                // numeric literal vs text column holding a number (and vice versa): compare as numbers
                if ((ca == 1 && cb == 2) || (ca == 2 && cb == 1))
                {
                    if (TryNumber(a, out double na) && TryNumber(b, out double nb)) return na.CompareTo(nb);
                }
                return ca.CompareTo(cb);
            }
            switch (ca)
            {
                case 0: return 0;
                case 1:
                    if (a is long la && b is long lb) return la.CompareTo(lb);
                    return Convert.ToDouble(a, CultureInfo.InvariantCulture).CompareTo(Convert.ToDouble(b, CultureInfo.InvariantCulture));
                case 2: return string.CompareOrdinal((string)a, (string)b);
                default:
                    byte[] x = (byte[])a, y = (byte[])b;
                    for (int i = 0; i < Math.Min(x.Length, y.Length); i++) if (x[i] != y[i]) return x[i].CompareTo(y[i]);
                    return x.Length.CompareTo(y.Length);
            }
        }

        static int TypeClass(object v)
        {
            if (v == null) return 0;
            if (v is long || v is double) return 1;
            if (v is string) return 2;
            return 3;
        }

        static bool TryNumber(object v, out double n)
        {
            if (v is long l) { n = l; return true; }
            if (v is double d) { n = d; return true; }
            if (v is string s) return double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out n);
            n = 0;
            return false;
        }

        // ------------------------------------------------------------------------------------------ interpreter

        sealed class SqlParser
        {
            readonly List<string> tokens = new List<string>();
            int pos;

            public SqlParser(string sql)
            {
                int i = 0;
                while (i < sql.Length)
                {
                    char c = sql[i];
                    if (char.IsWhiteSpace(c) || c == ';') { i++; continue; }
                    if (c == '\'' || c == '"' || c == '`')
                    {
                        var sb = new StringBuilder();
                        sb.Append(c);
                        i++;
                        while (i < sql.Length)
                        {
                            if (sql[i] == c)
                            {
                                if (i + 1 < sql.Length && sql[i + 1] == c) { sb.Append(c); i += 2; continue; } // escaped quote
                                break;
                            }
                            sb.Append(sql[i++]);
                        }
                        i++;
                        tokens.Add(sb.ToString());
                        continue;
                    }
                    if (char.IsLetterOrDigit(c) || c == '_' || c == '.')
                    {
                        int start = i;
                        while (i < sql.Length && (char.IsLetterOrDigit(sql[i]) || sql[i] == '_' || sql[i] == '.')) i++;
                        tokens.Add(sql.Substring(start, i - start));
                        continue;
                    }
                    if (i + 1 < sql.Length)
                    {
                        string two = sql.Substring(i, 2);
                        if (two == "<=" || two == ">=" || two == "!=" || two == "<>" || two == "==") { tokens.Add(two); i += 2; continue; }
                    }
                    tokens.Add(c.ToString());
                    i++;
                }
            }

            string Peek() { return pos < tokens.Count ? tokens[pos] : ""; }
            bool PeekIs(string keyword) { return string.Equals(Peek(), keyword, StringComparison.OrdinalIgnoreCase); }
            string Next() { return tokens[pos++]; }
            void Expect(string keyword)
            {
                if (!PeekIs(keyword)) throw new FormatException("expected '" + keyword + "' near '" + Peek() + "'");
                pos++;
            }

            sealed class Source
            {
                public SqliteTable table;
                public object[] row;
            }

            public void ParseSelect(Database db, DatabaseResult result)
            {
                Expect("select");
                var columnExprs = new List<string>();
                bool star = false;
                do
                {
                    if (Peek() == "*") { Next(); star = true; }
                    else columnExprs.Add(Next());
                } while (Peek() == "," && Next() == ",");

                Expect("from");
                var sources = new List<Source>();
                do
                {
                    string name = Next();
                    SqliteTable t = db.GetTable(name);
                    if (t == null) throw new FormatException("no such table: " + name);
                    sources.Add(new Source { table = t });
                } while (Peek() == "," && Next() == ",");

                int whereStart = -1, whereEnd = -1;
                if (PeekIs("where"))
                {
                    Next();
                    whereStart = pos;
                    while (pos < tokens.Count && !PeekIs("order") && !PeekIs("limit")) pos++;
                    whereEnd = pos;
                }

                var orderColumns = new List<KeyValuePair<string, bool>>(); // column, descending
                if (PeekIs("order"))
                {
                    Next();
                    Expect("by");
                    do
                    {
                        string col = Next();
                        bool desc = false;
                        if (PeekIs("asc")) Next();
                        else if (PeekIs("desc")) { Next(); desc = true; }
                        orderColumns.Add(new KeyValuePair<string, bool>(col, desc));
                    } while (Peek() == "," && Next() == ",");
                }

                int limit = -1;
                if (PeekIs("limit"))
                {
                    Next();
                    limit = int.Parse(Next(), CultureInfo.InvariantCulture);
                }

                // header
                if (star)
                {
                    foreach (Source s in sources) result.header.AddRange(s.table.columns);
                }
                foreach (string c in columnExprs)
                {
                    int dot = c.LastIndexOf('.');
                    result.header.Add(dot >= 0 ? c.Substring(dot + 1) : c); // short column names
                }

                // rows: nested loop over the sources (in rowid order), filtered by WHERE
                var matches = new List<object[]>();
                var orderKeys = new List<object[]>();
                Enumerate(sources, 0, () =>
                {
                    if (whereStart >= 0)
                    {
                        int save = pos;
                        pos = whereStart;
                        object v = ParseOr(sources, whereEnd);
                        pos = save;
                        if (!IsTrue(v)) return;
                    }
                    var row = new List<object>();
                    if (star) foreach (Source s in sources) row.AddRange(s.row);
                    foreach (string c in columnExprs) row.Add(ResolveColumn(sources, c));
                    matches.Add(row.ToArray());
                    var keys = new object[orderColumns.Count];
                    for (int k = 0; k < keys.Length; k++) keys[k] = ResolveColumn(sources, orderColumns[k].Key);
                    orderKeys.Add(keys);
                });

                var order = new List<int>();
                for (int i = 0; i < matches.Count; i++) order.Add(i);
                if (orderColumns.Count > 0)
                {
                    // stable: ties keep the scan (rowid) order
                    var keyed = order.ToArray();
                    MergeSort(keyed, (x, y) =>
                    {
                        for (int k = 0; k < orderColumns.Count; k++)
                        {
                            int c = Compare(orderKeys[x][k], orderKeys[y][k]);
                            if (c != 0) return orderColumns[k].Value ? -c : c;
                        }
                        return 0;
                    });
                    order = new List<int>(keyed);
                }

                for (int i = 0; i < order.Count && (limit < 0 || i < limit); i++)
                {
                    var textRow = new List<string>();
                    foreach (object v in matches[order[i]]) textRow.Add(ToText(v));
                    result.data.Add(textRow);
                }
            }

            static void MergeSort(int[] a, Comparison<int> cmp)
            {
                int[] tmp = new int[a.Length];
                for (int width = 1; width < a.Length; width *= 2)
                {
                    for (int lo = 0; lo < a.Length; lo += 2 * width)
                    {
                        int mid = Math.Min(lo + width, a.Length), hi = Math.Min(lo + 2 * width, a.Length);
                        int l = lo, r = mid, o = lo;
                        while (l < mid && r < hi) tmp[o++] = cmp(a[r], a[l]) < 0 ? a[r++] : a[l++];
                        while (l < mid) tmp[o++] = a[l++];
                        while (r < hi) tmp[o++] = a[r++];
                    }
                    Array.Copy(tmp, a, a.Length);
                }
            }

            static void Enumerate(List<Source> sources, int index, Action onRow)
            {
                if (index == sources.Count) { onRow(); return; }
                Source s = sources[index];
                foreach (object[] row in s.table.rows)
                {
                    s.row = row;
                    Enumerate(sources, index + 1, onRow);
                }
            }

            static object ResolveColumn(List<Source> sources, string name)
            {
                string table = null, column = name;
                int dot = name.LastIndexOf('.');
                if (dot >= 0) { table = name.Substring(0, dot); column = name.Substring(dot + 1); }
                foreach (Source s in sources)
                {
                    if (table != null && !string.Equals(s.table.name, table, StringComparison.OrdinalIgnoreCase)) continue;
                    int c = s.table.ColumnIndex(column);
                    if (c >= 0) return s.row[c];
                    if (string.Equals(column, "rowid", StringComparison.OrdinalIgnoreCase)) return s.row.Length > 0 ? (object)s.table.rowids[s.table.rows.IndexOf(s.row)] : null;
                }
                throw new FormatException("no such column: " + name);
            }

            static bool IsTrue(object v)
            {
                if (v is long l) return l != 0;
                if (v is double d) return d != 0;
                if (v is string s) return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) && n != 0;
                return false;
            }

            object ParseOr(List<Source> sources, int end)
            {
                object left = ParseAnd(sources, end);
                while (pos < end && PeekIs("or"))
                {
                    Next();
                    object right = ParseAnd(sources, end);
                    left = (IsTrue(left) || IsTrue(right)) ? 1L : 0L;
                }
                return left;
            }

            object ParseAnd(List<Source> sources, int end)
            {
                object left = ParseNot(sources, end);
                while (pos < end && PeekIs("and"))
                {
                    Next();
                    object right = ParseNot(sources, end);
                    left = (IsTrue(left) && IsTrue(right)) ? 1L : 0L;
                }
                return left;
            }

            object ParseNot(List<Source> sources, int end)
            {
                if (pos < end && PeekIs("not"))
                {
                    Next();
                    return IsTrue(ParseNot(sources, end)) ? 0L : 1L;
                }
                return ParseComparison(sources, end);
            }

            object ParseComparison(List<Source> sources, int end)
            {
                object left = ParsePrimary(sources, end);
                if (pos < end)
                {
                    string op = Peek();
                    if (op == "=" || op == "==" || op == "!=" || op == "<>" || op == "<" || op == "<=" || op == ">" || op == ">=")
                    {
                        Next();
                        object right = ParsePrimary(sources, end);
                        if (left == null || right == null) return null;
                        int c = Compare(left, right);
                        bool r;
                        switch (op)
                        {
                            case "=": case "==": r = c == 0; break;
                            case "!=": case "<>": r = c != 0; break;
                            case "<": r = c < 0; break;
                            case "<=": r = c <= 0; break;
                            case ">": r = c > 0; break;
                            default: r = c >= 0; break;
                        }
                        return r ? 1L : 0L;
                    }
                }
                return left;
            }

            object ParsePrimary(List<Source> sources, int end)
            {
                string t = Next();
                if (t == "(")
                {
                    object v = ParseOr(sources, end);
                    Expect(")");
                    return v;
                }
                if (t == "-")
                {
                    object v = ParsePrimary(sources, end);
                    if (v is long l) return -l;
                    if (v is double d) return -d;
                    return v;
                }
                if (t[0] == '\'') return t.Substring(1);
                if (t[0] == '"' || t[0] == '`')
                {
                    // SQLite: an identifier if such a column exists, else a string literal
                    string inner = t.Substring(1);
                    try { return ResolveColumn(sources, inner); } catch (FormatException) { return inner; }
                }
                if (char.IsDigit(t[0]) || (t[0] == '.' && t.Length > 1))
                {
                    if (long.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out long l)) return l;
                    return double.Parse(t, NumberStyles.Float, CultureInfo.InvariantCulture);
                }
                if (string.Equals(t, "null", StringComparison.OrdinalIgnoreCase)) return null;
                return ResolveColumn(sources, t);
            }
        }
    }
}
