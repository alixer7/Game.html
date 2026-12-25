using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Overcrest.Core;
using static Overcrest.Lab.Gl;

namespace Overcrest.Lab
{
    /// <summary>Photographs a glTF plant with an orthographic camera into a cut-out texture for foliage cards.</summary>
    public static unsafe class Impostor
    {
        sealed class Prim { public float[] V; public int[] I; public string Tex, Alpha; }

        static float[] Floats(JsonElement g, byte[] bin, int acc, int comps)
        {
            var a = g.GetProperty("accessors")[acc]; var bv = g.GetProperty("bufferViews")[a.GetProperty("bufferView").GetInt32()]; int n = a.GetProperty("count").GetInt32(), ct = a.GetProperty("componentType").GetInt32();
            int off = (bv.TryGetProperty("byteOffset", out var o) ? o.GetInt32() : 0) + (a.TryGetProperty("byteOffset", out var o2) ? o2.GetInt32() : 0); int sz = ct == 5126 ? 4 : ct == 5123 ? 2 : 1, stride = bv.TryGetProperty("byteStride", out var st) ? st.GetInt32() : sz * comps;
            var r = new float[n * comps]; for (int i = 0; i < n; i++) for (int c = 0; c < comps; c++) { int p = off + i * stride + c * sz; r[i * comps + c] = ct == 5126 ? BitConverter.ToSingle(bin, p) : ct == 5123 ? BitConverter.ToUInt16(bin, p) / 65535f : bin[p] / 255f; }
            return r;
        }

        static int[] Ints(JsonElement g, byte[] bin, int acc)
        {
            var a = g.GetProperty("accessors")[acc]; var bv = g.GetProperty("bufferViews")[a.GetProperty("bufferView").GetInt32()]; int n = a.GetProperty("count").GetInt32(), ct = a.GetProperty("componentType").GetInt32();
            int off = (bv.TryGetProperty("byteOffset", out var o) ? o.GetInt32() : 0) + (a.TryGetProperty("byteOffset", out var o2) ? o2.GetInt32() : 0); var r = new int[n];
            for (int i = 0; i < n; i++) r[i] = ct == 5125 ? (int)BitConverter.ToUInt32(bin, off + i * 4) : ct == 5123 ? BitConverter.ToUInt16(bin, off + i * 2) : bin[off + i]; return r;
        }

        /// <summary>impostor model.gltf out.png WxH side|top|dir:yaw,pitch nodes|all [x0,y0,x1,y1 crop 0..1]</summary>
        public static int Run(string[] a)
        {
            string file = a[0], dir = Path.GetDirectoryName(file); var wh = a[2].Split('x').Select(int.Parse).ToArray(); const int SS = 4; var g = JsonDocument.Parse(File.ReadAllText(file)).RootElement;
            var bin = File.ReadAllBytes(Path.Combine(dir, g.GetProperty("buffers")[0].GetProperty("uri").GetString())); var prims = new List<Prim>();
            var keep = a[4] == "all" ? null : a[4].Split(',').Select(int.Parse).ToHashSet(); double yaw = 0, pitch = 0; if (a[3] == "top") pitch = 90; else if (a[3].StartsWith("dir:")) { var q = a[3].Substring(4).Split(',').Select(double.Parse).ToArray(); yaw = q[0]; pitch = q[1]; }
            var alphas = Directory.GetFiles(Path.Combine(dir, "textures"), "*lpha.*"); int ni = -1;
            foreach (var n in g.GetProperty("nodes").EnumerateArray())
            {
                ni++; if (keep != null && !keep.Contains(ni) || !n.TryGetProperty("mesh", out var mi)) continue;
                double[] T(string k, params double[] d) => n.TryGetProperty(k, out var v) ? v.EnumerateArray().Select(x => x.GetDouble()).ToArray() : d;
                var t = T("translation", 0, 0, 0); var r = T("rotation", 0, 0, 0, 1); var s = T("scale", 1, 1, 1); var rq = new Qd(r[0], r[1], r[2], r[3]); if (keep != null && keep.Count == 1) t = new double[3];
                foreach (var pr in g.GetProperty("meshes")[mi.GetInt32()].GetProperty("primitives").EnumerateArray())
                {
                    var at = pr.GetProperty("attributes"); var P = Floats(g, bin, at.GetProperty("POSITION").GetInt32(), 3); var N = Floats(g, bin, at.GetProperty("NORMAL").GetInt32(), 3); var U = Floats(g, bin, at.GetProperty("TEXCOORD_0").GetInt32(), 2); int c = P.Length / 3; var v = new float[c * 8];
                    for (int i = 0; i < c; i++) { V3 p = rq * new V3(P[i * 3] * s[0], P[i * 3 + 1] * s[1], P[i * 3 + 2] * s[2]) + new V3(t[0], t[1], t[2]), nn = rq * new V3(N[i * 3], N[i * 3 + 1], N[i * 3 + 2]); v[i * 8] = (float)p.x; v[i * 8 + 1] = (float)p.y; v[i * 8 + 2] = (float)p.z; v[i * 8 + 3] = (float)nn.x; v[i * 8 + 4] = (float)nn.y; v[i * 8 + 5] = (float)nn.z; v[i * 8 + 6] = U[i * 2]; v[i * 8 + 7] = U[i * 2 + 1]; }
                    var m = g.GetProperty("materials")[pr.GetProperty("material").GetInt32()]; string name = m.GetProperty("name").GetString(); int ti = m.GetProperty("pbrMetallicRoughness").GetProperty("baseColorTexture").GetProperty("index").GetInt32(); string uri = g.GetProperty("images")[g.GetProperty("textures")[ti].GetProperty("source").GetInt32()].GetProperty("uri").GetString();
                    bool masked = m.TryGetProperty("alphaMode", out _); string al = alphas.FirstOrDefault(x => { var k = Path.GetFileNameWithoutExtension(x).ToLower(); return k == "alpha" ? masked : name.ToLower().Contains(k.Split('_')[0].TrimEnd('s')); });
                    prims.Add(new Prim { V = v, I = Ints(g, bin, pr.GetProperty("indices").GetInt32()), Tex = Path.Combine(dir, uri), Alpha = al });
                }
            }
            V3 f = Qd.FromYawPitchRoll(yaw * DM.DEG, -pitch * DM.DEG, 0) * V3.Forward, up = pitch > 85 ? V3.Forward : V3.Up; V3 right = V3.Cross(up, f).Normalized; up = V3.Cross(f, right); V3 mn = new V3(1e9, 1e9, 1e9), mx = -mn;
            foreach (var p in prims) for (int i = 0; i < p.V.Length; i += 8) { V3 q = new V3(p.V[i], p.V[i + 1], p.V[i + 2]); q = new V3(V3.Dot(q, right), V3.Dot(q, up), V3.Dot(q, f)); mn = V3.Min(mn, q); mx = V3.Max(mx, q); }
            Console.WriteLine($"{prims.Count} parts, {prims.Sum(p => p.I.Length / 3)} triangles, size {mx.x - mn.x:0.00} x {mx.y - mn.y:0.00} x {mx.z - mn.z:0.00} m");
            if (a.Length > 5) { var k = a[5].Split(',').Select(double.Parse).ToArray(); double w0 = mx.x - mn.x, h0 = mx.y - mn.y; mx.x = mn.x + w0 * k[2]; mn.x += w0 * k[0]; mx.y = mn.y + h0 * k[3]; mn.y += h0 * k[1]; }
            double cx = (mn.x + mx.x) / 2, hx = (mx.x - mn.x) / 2 * 1.03, hy = (mx.y - mn.y) * 1.02, y0 = mn.y; // keep the foot on the lower edge
            Init(); int W = wh[0] * SS, H = wh[1] * SS;
            glGenRenderbuffers(1, out int cb); glBindRenderbuffer(RB, cb); glRenderbufferStorageMultisample(RB, 0, 0x8058, W, H); glGenRenderbuffers(1, out int db); glBindRenderbuffer(RB, db); glRenderbufferStorageMultisample(RB, 0, 0x8CAC, W, H); glGenFramebuffers(1, out int fb); glBindFramebuffer(FB, fb); glFramebufferRenderbuffer(FB, COLOR0, RB, cb); glFramebufferRenderbuffer(FB, DEPTH_ATT, RB, db);
            int vs = Compile(0x8B31, "#version 300 es\nlayout(location=0) in vec3 p; layout(location=1) in vec3 n; layout(location=2) in vec2 t; uniform vec4 X; uniform vec4 Y; uniform vec4 Z; out vec2 uv; out vec3 nn; out float d; void main(){ uv=t; nn=vec3(dot(n,X.xyz),dot(n,Y.xyz),dot(n,Z.xyz)); vec4 q=vec4(p,1.0); d=dot(q,Z); gl_Position=vec4(dot(q,X),dot(q,Y),d*2.0-1.0,1.0); }", "imp"), fs = Compile(0x8B30, "#version 300 es\nprecision highp float; in vec2 uv; in vec3 nn; in float d; uniform sampler2D a; uniform sampler2D b; uniform vec4 k; out vec4 o; void main(){ if(k.x>0.5 && texture(b,uv).r<0.45) discard; vec3 n=normalize(nn)*(gl_FrontFacing?1.0:-1.0); float s=mix(1.12,0.42,smoothstep(0.1,0.95,d))*mix(0.72,1.1,abs(n.z)); o=vec4(texture(a,uv).rgb*s,1.0);}", "imp"); int pr2 = Link(vs, fs, "imp");
            glViewport(0, 0, W, H); glClearColor(0, 0, 0, 0); glDepthMask(1); glClear(COLOR_BIT | DEPTH_BIT); glEnable(DEPTH_TEST); glDisable(CULL_FACE); glDisable(BLEND); glUseProgram(pr2);
            void U4(string n, double x, double y, double z, double w) => glUniform4f(glGetUniformLocation(pr2, n), (float)x, (float)y, (float)z, (float)w); double dz = mx.z - mn.z + 1e-3;
            U4("X", right.x / hx, right.y / hx, right.z / hx, -cx / hx); U4("Y", up.x * 2 / hy, up.y * 2 / hy, up.z * 2 / hy, -1 - y0 * 2 / hy); U4("Z", f.x / dz, f.y / dz, f.z / dz, -mn.z / dz); glUniform1i(glGetUniformLocation(pr2, "a"), 0); glUniform1i(glGetUniformLocation(pr2, "b"), 1);
            var tex = new Dictionary<string, int>(); int Tex(string path) { if (tex.TryGetValue(path, out int t)) return t; var im = Images.Load(path); glGenTextures(1, out t); glBindTexture(TEX2D, t); fixed (byte* p = im.Rgba) glTexImage2D(TEX2D, 0, 0x8058, im.W, im.H, 0, 0x1908, UBYTE, p); glGenerateMipmap(TEX2D); glTexParameteri(TEX2D, 0x2801, 0x2703); return tex[path] = t; }
            foreach (var p in prims)
            {
                glGenVertexArrays(1, out int vao); glBindVertexArray(vao); glGenBuffers(1, out int vb); glBindBuffer(ARRAY_BUFFER, vb); fixed (float* q = p.V) glBufferData(ARRAY_BUFFER, (IntPtr)(p.V.Length * 4), q, STATIC); glGenBuffers(1, out int ib); glBindBuffer(ELEMENT_BUFFER, ib); fixed (int* q = p.I) glBufferData(ELEMENT_BUFFER, (IntPtr)(p.I.Length * 4), q, STATIC);
                for (int i = 0; i < 3; i++) { glEnableVertexAttribArray(i); glVertexAttribPointer(i, i == 2 ? 2 : 3, FLOAT, 0, 32, (IntPtr)(i * 12)); }
                int ta = Tex(p.Tex), tb = p.Alpha != null ? Tex(p.Alpha) : ta; glActiveTexture(TEX0); glBindTexture(TEX2D, ta); glActiveTexture(TEX0 + 1); glBindTexture(TEX2D, tb); U4("k", p.Alpha != null ? 1 : 0, 0, 0, 0); glDrawElements(TRIANGLES, p.I.Length, UINT, IntPtr.Zero);
            }
            Check("impostor"); var px = new byte[W * H * 4]; fixed (byte* p = px) glReadPixels(0, 0, W, H, 0x1908, UBYTE, p);
            // box filter with weighted colour, then grow the colour into the empty area so that mip maps keep their hue
            var o = new float[wh[0] * wh[1] * 4]; for (int y = 0; y < wh[1]; y++) for (int x = 0; x < wh[0]; x++) { float r = 0, gg = 0, b = 0, al = 0; for (int j = 0; j < SS; j++) for (int i = 0; i < SS; i++) { int q = ((y * SS + j) * W + x * SS + i) * 4; float w = px[q + 3] / 255f; r += px[q] * w; gg += px[q + 1] * w; b += px[q + 2] * w; al += w; } int k = (y * wh[0] + x) * 4; if (al > 0) { o[k] = r / al; o[k + 1] = gg / al; o[k + 2] = b / al; } o[k + 3] = al / (SS * SS); }
            var has = new float[wh[0] * wh[1]]; for (int i = 0; i < has.Length; i++) has[i] = o[i * 4 + 3] > 0 ? 1 : 0;
            for (int it = 0; it < 24; it++) { var h2 = (float[])has.Clone(); for (int y = 0; y < wh[1]; y++) for (int x = 0; x < wh[0]; x++) { int k = y * wh[0] + x; if (has[k] > 0) continue; float r = 0, gg = 0, b = 0, c = 0; for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) { int xx = x + i, yy = y + j; if (xx < 0 || yy < 0 || xx >= wh[0] || yy >= wh[1]) continue; int q = yy * wh[0] + xx; if (has[q] <= 0) continue; r += o[q * 4]; gg += o[q * 4 + 1]; b += o[q * 4 + 2]; c++; } if (c > 0) { o[k * 4] = r / c; o[k * 4 + 1] = gg / c; o[k * 4 + 2] = b / c; h2[k] = 1; } } has = h2; }
            var outp = new byte[wh[0] * wh[1] * 4]; for (int i = 0; i < outp.Length; i++) outp[i] = (byte)Math.Clamp(i % 4 == 3 ? o[i] * 255 : o[i], 0, 255); Images.SavePng(a[1], wh[0], wh[1], outp, true, true); return 0;
        }
    }
}
