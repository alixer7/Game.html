using System;

namespace Overcrest.Core
{
    /// <summary>Look and motion of one kind of particle.</summary>
    public sealed class FxKind
    {
        public int Tile, Tiles = 1; public float Size0 = 0.3f, Size1 = 1, Life = 0.6f, Drag = 2, Gravity, Alpha = 1, In = 0.08f, Spin = 1, Stretch, Glow; public F3 Colour = new F3(1, 1, 1);
        /// <summary>True for smoke and dust, which are lit by the scene; false for things that shine themselves.</summary>
        public bool Lit = true;
    }

    /// <summary>Fixed pool of sprites, simulated and written into a mesh on the CPU: a few hundred cost well under a tenth of a millisecond.</summary>
    public sealed class Particles
    {
        private struct P { public F3 X, V; public F4 C; public float Age, Life, S0, S1, Rot, Spin, Drag, Grav, In, Stretch, Add; public byte Tile; }
        private readonly P[] _p; private int _n; private readonly Rng _r = new Rng(77);
        public int Count { get { return _n; } }
        public Particles(int max) { _p = new P[max]; }
        public void Clear() { _n = 0; }

        /// <summary>light multiplies the colour of lit kinds.</summary>
        public void Emit(FxKind k, in V3 at, in V3 v, in F3 light, double size = 1, double alpha = 1, double life = 1)
        {
            if (_n >= _p.Length) return; ref P p = ref _p[_n++]; float a = (float)(k.Alpha * alpha), j = (float)_r.Range(0.8, 1.2), s = (float)(size * _r.Range(0.75, 1.25));
            p.X = new F3(at); p.V = new F3(v); p.Age = 0; p.Life = (float)(k.Life * life * _r.Range(0.75, 1.25)); p.S0 = k.Size0 * s; p.S1 = k.Size1 * s; p.Rot = (float)_r.Range(0, DM.TAU); p.Spin = (float)_r.Range(-k.Spin, k.Spin); p.Drag = k.Drag; p.Grav = k.Gravity; p.In = k.In; p.Stretch = k.Stretch; p.Tile = (byte)(k.Tile + (k.Tiles > 1 ? (int)(_r.Next() * k.Tiles) : 0));
            F3 c = k.Lit ? new F3(k.Colour.x * light.x * j, k.Colour.y * light.y * j, k.Colour.z * light.z * j) : k.Colour; p.C = new F4(c.x * a, c.y * a, c.z * a, a * (1 - k.Glow));
        }

        public void Update(float dt)
        {
            for (int i = 0; i < _n;)
            {
                ref P p = ref _p[i]; p.Age += dt; if (p.Age >= p.Life) { _p[i] = _p[--_n]; continue; }
                float d = 1f / (1f + p.Drag * dt); p.V.x *= d; p.V.y = p.V.y * d - p.Grav * dt; p.V.z *= d; p.X.x += p.V.x * dt; p.X.y += p.V.y * dt; p.X.z += p.V.z * dt; p.Rot += p.Spin * dt; i++;
            }
        }

        public void Draw(FxMesh m, in Pose cam)
        {
            F3 rt = new F3(cam.q.Right), up = new F3(cam.q.Up), fw = new F3(cam.q.Forward), eye = new F3(cam.p);
            for (int i = 0; i < _n; i++)
            {
                ref P p = ref _p[i]; float t = p.Age / p.Life, s = p.S0 + (p.S1 - p.S0) * (1 - (1 - t) * (1 - t)), dx = p.X.x - eye.x, dy = p.X.y - eye.y, dz = p.X.z - eye.z, z = dx * fw.x + dy * fw.y + dz * fw.z; if (z < 1.1f || z > 260) continue;
                float a = Math.Min(1, p.Age / Math.Max(1e-3f, p.In)) * (1 - t) * (p.Stretch > 0 ? 1 : 1 - t * 0.3f) * Math.Min(1, (z - 1.1f) * (p.Stretch > 0 ? 1.2f : 0.42f)); F4 c = new F4(p.C.x * a, p.C.y * a, p.C.z * a, p.C.w * a); F3 e, f;
                if (p.Stretch > 0)
                {
                    // along the way it moves on screen
                    float l = (float)Math.Sqrt(p.V.x * p.V.x + p.V.y * p.V.y + p.V.z * p.V.z); if (l < 1e-3f) continue; float k = Math.Max(s, l * p.Stretch) / l; e = new F3(p.V.x * k * 0.5f, p.V.y * k * 0.5f, p.V.z * k * 0.5f); float nx = p.V.y * dz - p.V.z * dy, ny = p.V.z * dx - p.V.x * dz, nz = p.V.x * dy - p.V.y * dx, nl = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz); if (nl < 1e-4f) continue; nl = s * 0.5f / nl; f = new F3(nx * nl, ny * nl, nz * nl);
                }
                else { float cs = (float)Math.Cos(p.Rot) * s * 0.5f, sn = (float)Math.Sin(p.Rot) * s * 0.5f; e = new F3(rt.x * cs + up.x * sn, rt.y * cs + up.y * sn, rt.z * cs + up.z * sn); f = new F3(up.x * cs - rt.x * sn, up.y * cs - rt.y * sn, up.z * cs - rt.z * sn); }
                m.Tile(new F3(p.X.x - e.x - f.x, p.X.y - e.y - f.y, p.X.z - e.z - f.z), new F3(p.X.x - e.x + f.x, p.X.y - e.y + f.y, p.X.z - e.z + f.z), new F3(p.X.x + e.x + f.x, p.X.y + e.y + f.y, p.X.z + e.z + f.z), new F3(p.X.x + e.x - f.x, p.X.y + e.y - f.y, p.X.z + e.z - f.z), p.Tile, c, c);
            }
        }
    }
}
