// Shared between the Unity Test Runner (EditMode) and the dotnet test project (tests/Core.Tests).
// Locates tests/golden/* produced by tools/reference/build.sh from the ORIGINAL C++ sources.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace GameplayFootball.Tests
{
    public static class GoldenData
    {
        public static string Path(string fileName)
        {
            return Find(System.IO.Path.Combine("tests", "golden", fileName), false);
        }

        /// <summary>Directory tests/fixtures/&lt;name&gt;.</summary>
        public static string FixtureDirectory(string name)
        {
            return Find(System.IO.Path.Combine("tests", "fixtures", name), true);
        }

        static string Find(string relative, bool directory)
        {
            foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            {
                DirectoryInfo dir = new DirectoryInfo(start);
                while (dir != null)
                {
                    string candidate = System.IO.Path.Combine(dir.FullName, relative);
                    if (directory ? Directory.Exists(candidate) : File.Exists(candidate)) return candidate;
                    dir = dir.Parent;
                }
            }
            throw new FileNotFoundException("not found (run tools/reference/build.sh): " + relative);
        }

        public static IEnumerable<string[]> Records(string fileName)
        {
            string path = Path(fileName);
            TextReader reader = path.EndsWith(".gz")
                ? (TextReader)new StreamReader(new System.IO.Compression.GZipStream(File.OpenRead(path), System.IO.Compression.CompressionMode.Decompress))
                : new StreamReader(File.OpenRead(path));
            using (reader)
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length == 0) continue;
                    yield return line.Split(';');
                }
            }
        }

        public static float F(string s)
        {
            return float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Tracks the worst deviation per category so failures are informative.</summary>
    public sealed class DeviationTracker
    {
        public readonly Dictionary<string, double> MaxAbs = new Dictionary<string, double>();
        public readonly Dictionary<string, string> Worst = new Dictionary<string, string>();
        public readonly Dictionary<string, int> Count = new Dictionary<string, int>();

        public void Add(string category, float expected, float actual, string context)
        {
            double d;
            if (float.IsNaN(expected) && float.IsNaN(actual)) d = 0;
            else if (float.IsNaN(expected) || float.IsNaN(actual)) d = double.PositiveInfinity;
            else d = Math.Abs((double)expected - actual);
            Count[category] = (Count.TryGetValue(category, out int c) ? c : 0) + 1;
            if (!MaxAbs.TryGetValue(category, out double m) || d > m)
            {
                MaxAbs[category] = d;
                Worst[category] = context + " expected=" + expected.ToString("R", CultureInfo.InvariantCulture) +
                                  " actual=" + actual.ToString("R", CultureInfo.InvariantCulture);
            }
        }

        public string Report()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var kv in MaxAbs)
            {
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,-20} n={1,6} maxAbs={2:E3}  worst: {3}",
                    kv.Key, Count[kv.Key], kv.Value, Worst[kv.Key]));
            }
            return sb.ToString();
        }
    }
}
