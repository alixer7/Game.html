// Port of the string helpers from blunted2/src/base/utils.cpp, plus exact C runtime semantics for
// atof / atoi / printf("%f") which the data loaders depend on (e.g. animation variables are normalised,
// printed with %f and parsed back - the 6-decimal rounding is part of the game's data).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace GameplayFootball.Blunted
{
    public static class StringUtils
    {
        /// <summary>
        /// C++ tokenize(): splits on any of the delimiter characters, skipping empty tokens.
        /// </summary>
        public static List<string> tokenize(string str, string delimiters)
        {
            var tokens = new List<string>();
            int pos = 0, n = str.Length;
            while (pos < n)
            {
                while (pos < n && delimiters.IndexOf(str[pos]) >= 0) pos++;
                if (pos >= n) break;
                int start = pos;
                while (pos < n && delimiters.IndexOf(str[pos]) < 0) pos++;
                tokens.Add(str.Substring(start, pos - start));
            }
            return tokens;
        }

        /// <summary>
        /// C++ file_to_vector() applied to file contents: std::getline with a 32767 byte buffer,
        /// carriage returns removed. A trailing newline does not produce an extra empty line, and a line
        /// longer than the buffer stops reading (failbit), exactly as in the original.
        /// </summary>
        public static List<string> file_to_vector(string contents)
        {
            var destination = new List<string>();
            int pos = 0, n = contents.Length;
            while (pos < n)
            {
                int end = contents.IndexOf('\n', pos);
                bool hasNewline = end >= 0;
                if (!hasNewline) end = n;
                int length = end - pos;
                if (length > 32766) break; // getline failbit -> loop ends
                destination.Add(contents.Substring(pos, length).Replace("\r", ""));
                pos = hasNewline ? end + 1 : n;
            }
            return destination;
        }

        /// <summary>C++ file_to_string(): lines concatenated WITHOUT newlines, CRs removed.</summary>
        public static string file_to_string(string contents)
        {
            var sb = new StringBuilder();
            foreach (string line in file_to_vector_1024(contents)) sb.Append(line);
            return sb.ToString().Replace("\r", "");
        }

        static IEnumerable<string> file_to_vector_1024(string contents)
        {
            // file_to_string uses a 1024 byte getline buffer
            int pos = 0, n = contents.Length;
            while (pos < n)
            {
                int end = contents.IndexOf('\n', pos);
                bool hasNewline = end >= 0;
                if (!hasNewline) end = n;
                if (end - pos > 1023) yield break;
                yield return contents.Substring(pos, end - pos);
                pos = hasNewline ? end + 1 : n;
            }
        }

        public static string int_to_str(int i)
        {
            return i.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>snprintf("%f", r) - float promoted to double, 6 decimals, round-half-even on the exact value (glibc).</summary>
        public static string real_to_str(float r)
        {
            return FormatFixed6(r);
        }

        /// <summary>sprintf("%f, %f, %f", ...)</summary>
        public static string GetStringFromVector(Vector3 vec)
        {
            return FormatFixed6(vec.x) + ", " + FormatFixed6(vec.y) + ", " + FormatFixed6(vec.z);
        }

        /// <summary>base/utils.cpp get_file_name (resources are identified by this name; note that the second step
        /// uses the index found in the unchopped string, as in the original).</summary>
        public static string get_file_name(string filename)
        {
            string chompedFilename = filename.Substring(filename.LastIndexOf('\\') + 1);
            int slash = filename.LastIndexOf('/');
            chompedFilename = chompedFilename.Substring(Math.Min(slash + 1, chompedFilename.Length));
            return chompedFilename;
        }

        public static Vector3 GetVectorFromString(string vecString)
        {
            if (vecString == "")
            {
                // original: printf("vectorfromstring warning, no value\n");
                return new Vector3(0.0f);
            }
            List<string> tokenizedString = tokenize(vecString, ",");
            System.Diagnostics.Debug.Assert(tokenizedString.Count > 0);
            System.Diagnostics.Debug.Assert(tokenizedString.Count <= 3);
            Vector3 vector = new Vector3();
            vector.x = (float)atof(tokenizedString[0]);
            if (tokenizedString.Count > 1) vector.y = (float)atof(tokenizedString[1]);
            if (tokenizedString.Count > 2) vector.z = (float)atof(tokenizedString[2]);
            return vector;
        }

        public static Quaternion GetQuaternionFromString(string quatString)
        {
            List<string> tokenizedString = tokenize(quatString, ",");
            System.Diagnostics.Debug.Assert(tokenizedString.Count == 4);
            float angle = (float)(atof(tokenizedString[0]) / 360.0 * 2.0 * BluntMath.pi); // degrees in the file
            Vector3 vector;
            vector.x = (float)atof(tokenizedString[1]);
            vector.y = (float)atof(tokenizedString[2]);
            vector.z = (float)atof(tokenizedString[3]);
            Quaternion quaternion = Quaternion.Identity;
            quaternion.SetAngleAxis(angle, vector);
            return quaternion;
        }

        // ------------------------------------------------------------------ C runtime

        static bool IsCSpace(char c)
        {
            return c == ' ' || c == '\t' || c == '\n' || c == '\v' || c == '\f' || c == '\r';
        }

        /// <summary>C atof/strtod (decimal forms): longest valid prefix after leading whitespace, 0 if none.</summary>
        public static double atof(string s)
        {
            int i = 0, n = s.Length;
            while (i < n && IsCSpace(s[i])) i++;
            bool negative = false;
            if (i < n && (s[i] == '+' || s[i] == '-')) { negative = s[i] == '-'; i++; }
            int intStart = i;
            while (i < n && s[i] >= '0' && s[i] <= '9') i++;
            string intDigits = s.Substring(intStart, i - intStart);
            string fracDigits = "";
            if (i < n && s[i] == '.')
            {
                int fracStart = ++i;
                while (i < n && s[i] >= '0' && s[i] <= '9') i++;
                fracDigits = s.Substring(fracStart, i - fracStart);
            }
            if (intDigits.Length == 0 && fracDigits.Length == 0)
            {
                // no digits: inf / nan or nothing
                string rest = s.Substring(intStart).ToLowerInvariant();
                if (rest.StartsWith("inf")) return negative ? double.NegativeInfinity : double.PositiveInfinity;
                if (rest.StartsWith("nan")) return double.NaN;
                return 0.0;
            }
            string exponent = "";
            if (i < n && (s[i] == 'e' || s[i] == 'E'))
            {
                int j = i + 1;
                int signPos = j;
                if (j < n && (s[j] == '+' || s[j] == '-')) j++;
                int expDigitsStart = j;
                while (j < n && s[j] >= '0' && s[j] <= '9') j++;
                if (j > expDigitsStart) exponent = "e" + s.Substring(signPos, j - signPos);
            }
            string number = (negative ? "-" : "") + (intDigits.Length > 0 ? intDigits : "0") + "." +
                            (fracDigits.Length > 0 ? fracDigits : "0") + exponent;
            return double.Parse(number, NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        /// <summary>C atoi: leading whitespace, optional sign, digits.</summary>
        public static int atoi(string s)
        {
            int i = 0, n = s.Length;
            while (i < n && IsCSpace(s[i])) i++;
            bool neg = false;
            if (i < n && (s[i] == '+' || s[i] == '-')) { neg = s[i] == '-'; i++; }
            long value = 0;
            while (i < n && s[i] >= '0' && s[i] <= '9')
            {
                value = value * 10 + (s[i] - '0');
                if (value > int.MaxValue + 1L) value = int.MaxValue + 1L; // saturate (UB in C anyway)
                i++;
            }
            if (neg) value = -value;
            return (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, value));
        }

        static readonly BigInteger million = new BigInteger(1000000);

        /// <summary>
        /// Exact printf("%.6f", (double)value): exact binary value, rounded half-to-even at the 6th decimal.
        /// (.NET's "F6" rounds ties away from zero, which differs from glibc for exact ties like 1/128.)
        /// </summary>
        public static string FormatFixed6(double value)
        {
            if (double.IsNaN(value)) return value < 0 ? "-nan" : "nan";
            if (double.IsInfinity(value)) return value < 0 ? "-inf" : "inf";

            long bits = BitConverter.DoubleToInt64Bits(value);
            bool negative = bits < 0;
            int exponent = (int)((bits >> 52) & 0x7FF);
            long mantissa = bits & 0xFFFFFFFFFFFFFL;
            if (exponent == 0) exponent = 1; else mantissa |= 1L << 52;
            exponent -= 1075; // value = mantissa * 2^exponent

            BigInteger scaled; // round(|value| * 10^6)
            if (exponent >= 0)
            {
                scaled = (new BigInteger(mantissa) << exponent) * million;
            }
            else
            {
                BigInteger num = new BigInteger(mantissa) * million;
                BigInteger den = BigInteger.One << (-exponent);
                BigInteger q = BigInteger.DivRem(num, den, out BigInteger rem);
                BigInteger twice = rem * 2;
                int cmp = twice.CompareTo(den);
                if (cmp > 0 || (cmp == 0 && !q.IsEven)) q += 1;
                scaled = q;
            }

            BigInteger intPart = BigInteger.DivRem(scaled, million, out BigInteger frac);
            string s = intPart.ToString(CultureInfo.InvariantCulture) + "." + frac.ToString(CultureInfo.InvariantCulture).PadLeft(6, '0');
            return negative ? "-" + s : s; // printf keeps the sign of -0.0 ("-0.000000")
        }
    }
}
