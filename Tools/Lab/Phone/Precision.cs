using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Overcrest.Lab
{
    /// <summary>
    /// Gives "half" in the shaders the meaning it has in Unity's compiler: an operation may use 16 bits only if everything that
    /// goes into it is 16 bits. glslang decides the other way round, by where the result goes, and so squeezes world positions
    /// into 16 bits as soon as a direction made of them is stored in a half. Works on SPIR-V before it is optimised, while the
    /// variables of the source are still there.
    /// </summary>
    public sealed class Precision
    {
        private const int Name = 5, MemberName = 6, Decorate = 71, MemberDecorate = 72, TypeFloat = 22, TypeVector = 23, TypeMatrix = 24, TypeImage = 25, TypeArray = 28, TypeRuntimeArray = 29, TypeStruct = 30, TypePointer = 32;
        private const int Constant = 43, ConstantComposite = 44, ConstantNull = 46, Undef = 1, Function = 54, Parameter = 55, Call = 57, Variable = 59, Load = 61, AccessChain = 65, InBoundsAccessChain = 66;
        private const int Uniform = 2, UniformConstant = 0, Relaxed = 0;

        private struct Type { public int Op, Inner, Storage; public int[] Members; }

        /// <summary>How many operations lost their 16 bits, of how many that had them.</summary>
        public int Raised, Marked;

        /// <summary>Rewrites a module. Pictures deliver 16 bit values as well, which holds all that is stored in them; only shadow maps need more.
        /// <paramref name="halves"/> are the names of uniforms that the source declares as half.</summary>
        public byte[] Fix(byte[] module, HashSet<string> halves)
        {
            var w = new uint[module.Length / 4]; Buffer.BlockCopy(module, 0, w, 0, module.Length);
            if (w[0] != 0x07230203) throw new Exception("not a SPIR-V module");
            var types = new Dictionary<uint, Type>(); var relaxed = new HashSet<uint>(); var members = new HashSet<(uint, uint)>(); var memberNames = new Dictionary<(uint, uint), string>();
            var typeOf = new Dictionary<uint, uint>(); var constant = new Dictionary<uint, uint>(); var small = new Dictionary<uint, bool>(); var pictures = new List<uint>();

            bool Float(uint type) { while (types.TryGetValue(type, out Type t)) { if (t.Op == TypeFloat) return true; if (t.Op != TypeVector && t.Op != TypeMatrix && t.Op != TypeArray) return false; type = (uint)t.Inner; } return false; }
            bool High(uint id) => typeOf.TryGetValue(id, out uint t) && Float(t) && !constant.ContainsKey(id) && !relaxed.Contains(id);
            void Raise(uint id) { if (relaxed.Remove(id)) Raised++; }

            for (int at = 5; at < w.Length; at += (int)(w[at] >> 16))
            {
                int op = (int)(w[at] & 0xffff), n = (int)(w[at] >> 16); if (n == 0) throw new Exception("broken module");
                switch (op)
                {
                    case MemberName: memberNames[(w[at + 1], w[at + 2])] = Text(w, at + 3, n - 3); break;
                    case Decorate: if (w[at + 2] == Relaxed) { relaxed.Add(w[at + 1]); Marked++; } break;
                    case MemberDecorate: if (w[at + 3] == Relaxed) members.Add((w[at + 1], w[at + 2])); break;
                    case TypeFloat: types[w[at + 1]] = new Type { Op = op }; break;
                    case TypeVector: case TypeMatrix: case TypeArray: case TypeRuntimeArray: types[w[at + 1]] = new Type { Op = op, Inner = (int)w[at + 2] }; break;
                    case TypeImage: types[w[at + 1]] = new Type { Op = op, Inner = (int)w[at + 4] }; break;
                    case TypeStruct: types[w[at + 1]] = new Type { Op = op, Members = Enumerable.Range(2, n - 2).Select(i => (int)w[at + i]).ToArray() }; break;
                    case TypePointer: types[w[at + 1]] = new Type { Op = op, Storage = (int)w[at + 2], Inner = (int)w[at + 3] }; break;
                    case Constant: case ConstantComposite: case ConstantNull: case Undef: case 48: case 49: case 50: case 51: case 52:
                        typeOf[w[at + 2]] = w[at + 1]; constant[w[at + 2]] = op == Constant ? w[at + 3] : 0; break;
                    case Function: typeOf[w[at + 2]] = 0; break;
                    case Parameter: case Variable:
                        if (op == Variable && w[at + 3] == UniformConstant && types.TryGetValue((uint)types[w[at + 1]].Inner, out Type image) && image.Op == TypeImage && image.Inner != 1 && relaxed.Add(w[at + 2])) pictures.Add(w[at + 2]);
                        small[w[at + 2]] = relaxed.Contains(w[at + 2]); typeOf[w[at + 2]] = w[at + 1]; break;
                    case AccessChain: case InBoundsAccessChain:
                    {
                        uint from = w[at + 3], type = (uint)types[typeOf[from]].Inner; bool block = types[typeOf[from]].Storage == Uniform, half = small.TryGetValue(from, out bool s) && s;
                        for (int i = 4; i < n; i++)
                        {
                            Type t = types[type];
                            if (t.Op != TypeStruct) { type = (uint)t.Inner; continue; }
                            uint m = constant[w[at + i]]; half = members.Contains((type, m)) || (block && memberNames.TryGetValue((type, m), out string name) && halves.Contains(name)); type = (uint)t.Members[m];
                        }
                        small[w[at + 2]] = half; typeOf[w[at + 2]] = w[at + 1]; break;
                    }
                    case Load: typeOf[w[at + 2]] = w[at + 1]; if (Float(w[at + 1]) && !(small.TryGetValue(w[at + 3], out bool fits) && fits)) Raise(w[at + 2]); break;
                    case Call: typeOf[w[at + 2]] = w[at + 1]; if (Float(w[at + 1]) && !relaxed.Contains(w[at + 3])) Raise(w[at + 2]); break;
                    default:
                        if (op == 111 || op == 112) { typeOf[w[at + 2]] = w[at + 1]; Raise(w[at + 2]); break; } // whole numbers to float
                        int first = Operands(op, out int last); if (first < 0) { if (HasResult(op)) typeOf[w[at + 2]] = w[at + 1]; break; }
                        typeOf[w[at + 2]] = w[at + 1]; if (!Float(w[at + 1])) break;
                        for (int i = first; i < Math.Min(n, last); i++) if (High(w[at + i])) { Raise(w[at + 2]); break; }
                        break;
                }
            }

            // write it again without the marks that were taken away
            var r = new List<uint>(w.Length); r.AddRange(w.Take(5)); bool added = false;
            for (int at = 5; at < w.Length; at += (int)(w[at] >> 16))
            {
                int op = (int)(w[at] & 0xffff), n = (int)(w[at] >> 16);
                if (op == Decorate && !added) { added = true; foreach (uint p in pictures) { r.Add(3u << 16 | Decorate); r.Add(p); r.Add(Relaxed); } }
                if (op == Decorate && w[at + 2] == Relaxed && !relaxed.Contains(w[at + 1])) continue;
                for (int i = 0; i < n; i++) r.Add(w[at + i]);
            }
            var bytes = new byte[r.Count * 4]; Buffer.BlockCopy(r.ToArray(), 0, bytes, 0, bytes.Length); return bytes;
        }

        /// <summary>Which words of an instruction are values that its result is computed from.</summary>
        private static int Operands(int op, out int last)
        {
            last = int.MaxValue;
            if (op == 12) return 5;                                // extended instructions: set and number come first
            if (op == 79) { last = 5; return 3; }                  // shuffle: two vectors, then component numbers
            if (op == 81) { last = 4; return 3; }                  // extract: one composite, then component numbers
            if (op == 82) { last = 5; return 3; }                  // insert: object, composite, then component numbers
            if (op == 77 || op == 78 || op == 80 || op == 83 || op == 84) return 3; // vector parts, construct, copy, transpose
            if (op == 169) return 4;                               // select: the condition does not count
            if (op >= 126 && op <= 148) return 3;                  // arithmetic
            if (op >= 207 && op <= 215) return 3;                  // derivatives
            return -1;
        }

        private static bool HasResult(int op)
        {
            return op >= 86 && op <= 98 || op >= 109 && op <= 124 || op >= 126 && op <= 205 || op == 100 || op == 245;
        }

        private static string Text(uint[] w, int at, int n)
        {
            var b = new byte[n * 4]; Buffer.BlockCopy(w, at * 4, b, 0, b.Length); int end = Array.IndexOf(b, (byte)0); return System.Text.Encoding.ASCII.GetString(b, 0, end < 0 ? b.Length : end);
        }
    }
}
