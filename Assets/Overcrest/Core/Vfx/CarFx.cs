using System;

namespace Overcrest.Core
{
    /// <summary>Turns what the simulation reports into smoke, dust, sparks, flames, tyre marks and light on the road.</summary>
    public sealed class CarFx
    {
        public readonly Particles Air = new Particles(700); public readonly Skids Marks = new Skids(); public readonly FxMesh Mesh = new FxMesh(1600);
        private readonly Rng _r = new Rng(9); private readonly EnvDef _env; private readonly F3 _light; private readonly Theme _theme; private readonly TrackData _track;
        private readonly Trail[] _tips = { new Trail(0.55), new Trail(0.55) }, _tails = { new Trail(0.22), new Trail(0.22) }; private double _jet, _super, _slip; private readonly F3[] _weather = new F3[150]; private bool _set; private double _time;

        // ---------------------------------------------------------------- kinds

        private static readonly FxKind Smoke = new FxKind { Tile = 0, Tiles = 4, Size0 = 0.6f, Size1 = 3.2f, Life = 0.95f, Drag = 2.6f, Gravity = -0.7f, Alpha = 0.30f, In = 0.035f, Colour = new F3(0.62f, 0.63f, 0.66f) };
        private static readonly FxKind Dust = new FxKind { Tile = 0, Tiles = 4, Size0 = 0.75f, Size1 = 3.9f, Life = 1.1f, Drag = 2.4f, Gravity = -0.35f, Alpha = 0.38f, In = 0.03f, Colour = new F3(1, 1, 1) };
        private static readonly FxKind Clods = new FxKind { Tile = 4, Tiles = 2, Size0 = 0.45f, Size1 = 1.0f, Life = 0.55f, Drag = 0.4f, Gravity = 16, Alpha = 0.9f, In = 0.01f, Spin = 5, Colour = new F3(0.8f, 0.8f, 0.8f) };
        private static readonly FxKind Flakes = new FxKind { Tile = 6, Size0 = 0.5f, Size1 = 1.7f, Life = 0.7f, Drag = 1.2f, Gravity = 6, Alpha = 0.8f, In = 0.01f, Spin = 3, Colour = new F3(1, 1, 1) };
        private static readonly FxKind Spray = new FxKind { Tile = 7, Size0 = 0.45f, Size1 = 2.5f, Life = 0.55f, Drag = 1.6f, Gravity = 5, Alpha = 0.34f, In = 0.02f, Spin = 1, Colour = new F3(0.75f, 0.8f, 0.86f) };
        private static readonly FxKind Mist = new FxKind { Tile = 0, Tiles = 4, Size0 = 0.8f, Size1 = 4.4f, Life = 0.8f, Drag = 1.4f, Gravity = -0.3f, Alpha = 0.10f, In = 0.08f, Colour = new F3(0.8f, 0.85f, 0.9f) };
        private static readonly FxKind Spark = new FxKind { Tile = 8, Size0 = 0.055f, Size1 = 0.03f, Life = 0.42f, Drag = 0.7f, Gravity = 19, Alpha = 1, In = 0.001f, Stretch = 0.028f, Glow = 1, Lit = false, Colour = new F3(9f, 4.2f, 1.1f) };
        private static readonly FxKind Volt = new FxKind { Tile = 8, Size0 = 0.05f, Size1 = 0.02f, Life = 0.22f, Drag = 1.5f, Gravity = 2, Alpha = 1, In = 0.001f, Stretch = 0.024f, Glow = 1, Lit = false, Colour = new F3(1.2f, 4.6f, 9f) };
        private static readonly FxKind Ember = new FxKind { Tile = 10, Size0 = 0.10f, Size1 = 0.03f, Life = 0.55f, Drag = 1.5f, Gravity = -1, Alpha = 1, In = 0.001f, Glow = 1, Lit = false, Colour = new F3(7f, 2.2f, 0.4f) };
        private static readonly FxKind Ring = new FxKind { Tile = 11, Size0 = 1.4f, Size1 = 7.5f, Life = 0.34f, Drag = 0, Alpha = 0.55f, In = 0.001f, Spin = 0, Glow = 1, Lit = false, Colour = new F3(2.4f, 2.2f, 2.0f) };
        private static readonly FxKind Chips = new FxKind { Tile = 14, Size0 = 0.12f, Size1 = 0.12f, Life = 2.6f, Drag = 1.3f, Gravity = 2.6f, Alpha = 1, In = 0.01f, Spin = 9, Colour = new F3(1, 1, 1) };

        public CarFx(TrackData t, Theme theme) { _track = t; _theme = theme; _env = theme.Env; var a = _env.AmbSky; var g = _env.AmbGround; var s = _env.Sun; _light = new F3(a.x * 0.8f + g.x * 0.3f + s.x * 0.20f, a.y * 0.8f + g.y * 0.3f + s.y * 0.20f, a.z * 0.8f + g.z * 0.3f + s.z * 0.20f); }

        private F3 Ground(Surf s)
        {
            switch (s)
            {
                case Surf.Dirt: { string look = _theme.Material(Mat.Dirt).Textures["_ColorMap"]; return look == "Laterite_c" ? new F3(0.52f, 0.27f, 0.15f) : look == "Beach_c" ? new F3(0.55f, 0.46f, 0.33f) : new F3(0.42f, 0.33f, 0.24f); }
                case Surf.Sand: return new F3(0.62f, 0.50f, 0.34f); case Surf.Snow: return new F3(0.90f, 0.93f, 0.97f); case Surf.Ice: return new F3(0.80f, 0.90f, 0.97f); case Surf.Grass: return new F3(0.30f, 0.30f, 0.17f); case Surf.Rock: return new F3(0.4f, 0.38f, 0.35f);
                case Surf.Wild: return _theme.Id == 1 ? new F3(0.52f, 0.30f, 0.17f) : _theme.Id == 2 ? new F3(0.90f, 0.93f, 0.97f) : new F3(0.36f, 0.32f, 0.22f); default: return new F3(0.62f, 0.63f, 0.66f);
            }
        }
        private static bool Loose(Surf s) { return s == Surf.Dirt || s == Surf.Sand || s == Surf.Snow || s == Surf.Grass || s == Surf.Wild || s == Surf.Rock; }
        private F3 Lit(F3 c) { return new F3(c.x * _light.x, c.y * _light.y, c.z * _light.z); }
        private V3 Jitter(double r) { return new V3(_r.Range(-r, r), _r.Range(-r, r), _r.Range(-r, r)); }

        public void Clear() { Air.Clear(); Marks.Lift(); foreach (var t in _tips) t.Clear(); foreach (var t in _tails) t.Clear(); _jet = _super = _slip = 0; }

        // ---------------------------------------------------------------- per tick

        /// <summary>After every tick of the race. The state is the car's, the events are what has just happened to it.</summary>
        public void Tick(in VehicleState s, VehicleEvents e, in VehicleInput input)
        {
            double v = s.Speed; V3 up = s.Q.Up, right = s.Q.Right, fw = s.Q.Forward, travel = v > 1 ? s.V / v : fw; double slip = DM.Clamp01((s.Slide - 0.25) * 1.5) * DM.Clamp01((v - 9) / 8);
            for (int i = 0; i < 4; i++)
            {
                var w = s.Wheel(i); if (!w.Contact) { Marks.Wheel(i, V3.Zero, V3.Up, V3.Forward, 0, 0, false, default(F3), 1); continue; } bool rear = i > 1; Surf f = w.Surface; bool loose = Loose(f); double load = DM.Clamp(w.Load, 0, 2), spin = input.Gas && v < 16 && s.LongAcc > 9 ? 1 - v / 16 : 0, lockUp = input.Brake && v > 6 ? DM.Clamp01((v - 6) / 20) * 0.55 : 0;
                V3 p = w.ContactP, n = w.ContactN.LengthSq > 0.5 ? w.ContactN : up;
                // marks
                double mark = loose ? DM.Clamp01(0.35 + slip * 0.5) * DM.Clamp01(v / 6) : f == Surf.Ice ? slip * 0.35 : f == Surf.Wet ? slip * 0.25 : f == Surf.Mag || f == Surf.Polymer ? slip * 0.35 : Math.Max(slip * (rear ? 0.85 : 0.6), Math.Max(rear ? spin * 0.8 : 0, lockUp * (rear ? 0.35 : 0.5))) * DM.Clamp01(load + 0.2);
                F3 g = Ground(f), mc = !loose ? (f == Surf.Ice ? Lit(new F3(0.75f, 0.85f, 0.95f)) : new F3(0.012f, 0.012f, 0.013f)) : Lit(new F3(g.x * 0.42f, g.y * 0.42f, g.z * 0.45f)); if (f == Surf.Water || f == Surf.Deep) mark = 0; else if (!loose && f != Surf.Wet && s.Wet > 0.05) mark = Math.Max(mark, 0.45 * s.Wet); Marks.Wheel(i, p, n, travel, rear ? 0.34 : 0.28, mark * 0.8, loose, mc, 0.35 + v * 0.016);
                // what comes off the tyres
                V3 back = s.V * _r.Range(0.45, 0.72) + n * _r.Range(0.6, 2.2) + Jitter(0.9), at = p + n * 0.22 - travel * _r.Range(0, v * 0.01);
                // water and ice that the tyres still carry: as long as something flies off, they do not grip yet
                if (s.Wet > 0.05 && f != Surf.Water && f != Surf.Deep && f != Surf.Wet && _r.Chance(s.Wet * (rear ? 0.75 : 0.4) * DM.Clamp01((v - 8) / 25))) Air.Emit(Spray, at, s.V * 0.5 + n * _r.Range(1.2, 3.6) + right * _r.Range(-1.4, 1.4), _light, 0.55 + 0.35 * s.Wet, 0.35 + 0.5 * s.Wet);
                if (s.Icy > 0.05 && f != Surf.Ice && _r.Chance(s.Icy * (rear ? 0.65 : 0.35) * DM.Clamp01((v - 8) / 25))) { Flakes.Colour = new F3(0.80f, 0.92f, 1.0f); Air.Emit(Flakes, at, s.V * 0.5 + n * _r.Range(1.0, 3.8) + right * _r.Range(-1.8, 1.8), _light, 0.7, 0.4 + 0.5 * s.Icy); }
                if (loose)
                {
                    double amount = (0.20 + slip * 0.55 + spin * 0.6) * DM.Clamp01(v / 14 + spin) * (rear ? 1 : 0.45); bool snow = f == Surf.Snow || f == Surf.Wild && _env.Snow > 0; if (_r.Chance(amount)) { Dust.Colour = g; Air.Emit(Dust, at, back, _light, 0.75 + slip * 0.5, (f == Surf.Grass || f == Surf.Wild && _theme.Id != 1 ? 0.5 : 1) * (0.6 + slip * 0.6)); }
                    if (_r.Chance((0.05 + slip * 0.30 + spin * 0.3) * DM.Clamp01(v / 12 + spin))) { var k = snow ? Flakes : Clods; k.Colour = new F3(g.x * 0.75f, g.y * 0.75f, g.z * 0.75f); Air.Emit(k, at, s.V * 0.45 + n * _r.Range(2, 6) + right * _r.Range(-2, 2) - travel * _r.Range(0, 5), _light, 0.9, 1); }
                }
                else if (f == Surf.Water || f == Surf.Deep)
                {
                    // Every wheel throws a fan to its side; the faster, the higher and the longer it stands.
                    double k = DM.Clamp01((v - 4) / 50), side = (i & 1) == 0 ? -1 : 1; int fan = _r.Chance(k * 0.8) ? 2 : 1;
                    for (int j = 0; j < fan; j++) if (_r.Chance(0.35 + k * 0.6)) Air.Emit(Spray, at + right * (side * 0.2), s.V * _r.Range(0.35, 0.85) + n * _r.Range(2 + 2 * k, 4 + 6 * k) + right * (side * _r.Range(1 + k, 3 + 6 * k)), _light, 0.9 + k * 0.9, 0.9 + k * 0.5);
                    if (rear && _r.Chance(0.3 + k * 0.5)) Air.Emit(Mist, at, back, _light, 1.0 + k * 0.6, 1.2);
                }
                else if (f == Surf.Wet)
                {
                    double amount = DM.Clamp01((v - 8) / 45) * (rear ? 0.55 : 0.28) + slip * 0.2; if (_r.Chance(amount)) Air.Emit(Spray, at, s.V * 0.42 + n * _r.Range(1.5, 4.5) + right * _r.Range(-1.6, 1.6), _light, 0.7 + v * 0.008, 0.5 + v * 0.008); if (rear && _r.Chance(amount * 0.5)) Air.Emit(Mist, at, back, _light, 0.7 + v * 0.007, 1);
                }
                else if (f == Surf.Ice) { if (_r.Chance(slip * 0.35)) { Flakes.Colour = g; Air.Emit(Flakes, at, s.V * 0.4 + n * _r.Range(1, 4) + right * _r.Range(-2, 2), _light, 0.7, 0.8); } if (_r.Chance(slip * 0.15)) { Dust.Colour = g; Air.Emit(Dust, at, back, _light, 0.55, 0.4); } }
                else if (f == Surf.Mag) { if (_r.Chance(DM.Clamp01(v / 60) * 0.10 + slip * 0.2)) Air.Emit(Volt, at, s.V * 0.5 + n * _r.Range(1, 4) + Jitter(4), _light); }
                else if (_r.Chance((slip * 0.42 + spin * 0.5 + lockUp * 0.10) * (rear ? 1 : 0.4) * DM.Clamp01(load + 0.3))) Air.Emit(Smoke, at, back, _light, 0.75 + slip * 0.35, 0.55 + slip * 0.6);
            }
            // sparks where the body scrapes, more where it hits
            foreach (var h in e.Impacts)
            {
                bool soft = Loose(h.Surface) || h.Surface == Surf.Bumper; V3 along = V3.Reject(s.V, h.Normal); int count = soft ? 0 : (int)Math.Min(26, h.Speed * 1.3 + h.Slide * 0.05); for (int i = 0; i < count; i++) Air.Emit(Spark, h.Point + Jitter(0.12), along * _r.Range(0.35, 0.95) + h.Normal * _r.Range(1, 7) + Jitter(2.6 + h.Speed * 0.18), _light, _r.Range(0.7, 1.5)); if (h.Speed > 6) for (int i = 0; i < 4; i++) { Dust.Colour = Ground(soft ? h.Surface : Surf.Asphalt); Air.Emit(Dust, h.Point, s.V * 0.3 + h.Normal * 2 + Jitter(2), _light, 0.6, 0.6); }
            }
            if (s.WallTicks > 0 && v > 12 && _r.Chance(0.7)) { V3 side = right * (V3.Dot(s.V, right) >= 0 ? 0.95 : -0.95); Air.Emit(Spark, s.P + side + fw * _r.Range(-1.8, 1.9) - up * 0.1, s.V * _r.Range(0.6, 0.95) - side * 2 + Jitter(2.5), _light, _r.Range(0.6, 1.3)); }
            if (e.Landed && e.LandSpeed > 3)
            {
                Surf f = s.W2.Contact ? s.W2.Surface : s.W0.Surface; int n = (int)Math.Min(16, 3 + e.LandSpeed); V3 at = s.P - up * 0.42; Dust.Colour = Ground(f); for (int i = 0; i < n; i++) { double a = i * DM.TAU / n; V3 d = right * DM.Cos(a) + fw * DM.Sin(a); Air.Emit(Dust, at + d * 0.9, s.V * 0.45 + d * _r.Range(2.5, 6) + up * 0.6, _light, 0.7, Loose(f) ? 1 : 0.45); }
                if (!Loose(f) && e.LandSpeed > 7) for (int i = 0; i < 14; i++) Air.Emit(Spark, at + right * _r.Range(-0.8, 0.8) - fw * _r.Range(0, 1.8), s.V * _r.Range(0.5, 0.9) + up * _r.Range(1, 5) + Jitter(2.5), _light, 1.1);
            }
            if (e.BoostStart) { Ring.Colour = e.SuperBoost ? new F3(3.4f, 0.5f, 0.9f) : new F3(3.2f, 1.7f, 0.5f); Air.Emit(Ring, s.P - fw * 2.2, s.V * 0.9, _light, 0.7); _super = e.SuperBoost ? 1 : 0; }
            if (s.BoostTime > 0 && _r.Chance(0.6)) Air.Emit(Ember, s.P - fw * 2.3 + up * 0.05 + Jitter(0.15), s.V * 0.7 - fw * 6 + Jitter(1.6), _light);
        }

        /// <summary>Paper chips over the finish line.</summary>
        public void Confetti(in Pose gate, double half)
        {
            uint[] c = { _theme.Accent, _theme.Accent2, 0xFFFFFF, 0xFFC93C }; for (int i = 0; i < 170; i++) { var k = MaterialDef.Colour(c[i & 3]); Chips.Colour = new F3(k.x + 0.02f, k.y + 0.02f, k.z + 0.02f); double x = _r.Range(-half, half); Air.Emit(Chips, gate.TransformPoint(new V3(x, _r.Range(3, 8), _r.Range(6, 34))), gate.q * new V3(_r.Range(-3, 3), _r.Range(-1, 4), _r.Range(0, 12)), new F3(_light.x * 1.6f, _light.y * 1.6f, _light.z * 1.6f), 1, 1, 1); }
        }

        // ---------------------------------------------------------------- per frame

        public double Jet { get { return _jet; } }
        /// <summary>1 for the orange flame of a boost, 2 for the blue one of slipdrive; what the exhaust lights show.</summary>
        public double JetColour { get { return _slip > 0.4 && _jet < 0.5 ? 2 : 1; } }

        /// <summary>Everything that depends on the picture rather than the simulation. c is the interpolated car.</summary>
        public void Frame(double dt, in CarPoint c, in Pose cam, CollisionWorld world, in TrackPosition at, bool visible, double wheelY)
        {
            _time += dt; float fdt = (float)Math.Min(dt, 0.05); Air.Update(fdt); Mesh.Clear(); V3 fw = c.Q.Forward, up = c.Q.Up, rt = c.Q.Right;
            _jet += ((c.Boost > 0 ? 1 : 0) - _jet) * (1 - Math.Exp(-dt * (c.Boost > 0 ? 40 : 7))); _slip += (c.Slipdrive - _slip) * (1 - Math.Exp(-dt * 9)); double flick = 0.82 + 0.18 * DM.Sin(_time * 91) * DM.Sin(_time * 57);
            if (visible)
            {
                Shadow(c, world);
                // flames from both pipes
                double j = Math.Max(_jet, _slip * 0.75); if (j > 0.03) for (int i = -1; i <= 1; i += 2)
                {
                    V3 p = c.P - fw * 2.18 + up * 0.0 + rt * (0.13 * i); double len = (0.5 + 1.5 * j) * flick * (1 + 0.3 * _super), w = 0.20 + 0.16 * j; F4 col = _jet >= _slip * 0.75 ? (_super > 0.5 ? new F4((float)(7 * j), (float)(1.0 * j), (float)(2.0 * j), 0) : new F4((float)(8 * j), (float)(3.0 * j), (float)(0.7 * j), 0)) : new F4((float)(0.7 * j), (float)(2.2 * j), (float)(6.5 * j), 0);
                    for (int k = 0; k < 2; k++) { V3 s = (k == 0 ? up : rt) * w; Mesh.Tile(new F3(p - fw * len - s), new F3(p - fw * len + s), new F3(p + s), new F3(p - s), 9, col, col); } V3 o = p - fw * 0.25, near = cam.p - o; double far = Math.Max(near.Length, 0.1), pull = Math.Min(1.7, far * 0.5), size = 0.85 * j * (1 - pull / far); o += near * (pull / far); V3 b = cam.q.Right * size, h = cam.q.Up * size; var gl = new F4(col.x * 0.10f, col.y * 0.10f, col.z * 0.10f, 0); Mesh.Tile(new F3(o - b - h), new F3(o - b + h), new F3(o + b + h), new F3(o + b - h), 10, gl, gl);
                }
                double load = DM.Clamp01(Math.Abs(V3.Dot(c.V, rt)) / 30 + _slip) * DM.Clamp01((c.Speed - 45) / 30) * c.Ground, tail = DM.Clamp01(_env.Night * 1.2 - 0.3) * DM.Clamp01((c.Speed - 20) / 40);
                for (int i = 0; i < 2; i++) { double s = i == 0 ? -1 : 1; _tips[i].Update(c.P + fw * -2.06 + up * 0.55 + rt * (0.90 * s), load * 0.5, dt, 1.2); _tails[i].Update(c.P + fw * -2.17 + up * 0.09 + rt * (0.86 * s), tail, dt, 1.0); }
            }
            float air = 0.8f * (float)DM.Clamp01((c.Speed - 22) / 20); foreach (var t in _tips) t.Draw(Mesh, cam.p, 0.05, 0.30, new F4(_light.x * air, _light.y * air, _light.z * air, 0.75f * air), 11); foreach (var t in _tails) t.Draw(Mesh, cam.p, 0.10, 0.03, new F4(1.15f, 0.05f, 0.03f, 0), 2.3);
            Weather(c, cam, dt); Air.Draw(Mesh, cam);
        }

        /// <summary>Soft dark patch that ties the car to the ground, also on cars and in places the sun does not reach.</summary>
        public void Shadow(in CarPoint c, CollisionWorld world)
        {
            V3 up = c.Q.Up; if (world == null || !world.Raycast(c.P + up * 0.2, -up, 3.2, out RayHit h)) return; double k = 1 - DM.Clamp01((h.T - 0.70) / 2.2); V3 n = h.N.LengthSq > 0.5 ? h.N : up, f = V3.Reject(c.Q.Forward, n).Normalized, r = V3.Cross(n, f), o = h.P + n * 0.022 - f * 0.05; double grow = 1 + (1 - k) * 0.35; V3 a = r * (1.62 * grow), b = f * (3.35 * grow); var col = new F4(0, 0, 0, (float)(0.80 * k * k)); Mesh.Tile(new F3(o - a - b), new F3(o - a + b), new F3(o + a + b), new F3(o + a - b), 12, col, col);
        }

        /// <summary>Snow, rain, dust or just motes in the air, wrapped around the camera. At speed they become streaks.</summary>
        private void Weather(in CarPoint c, in Pose cam, double dt)
        {
            const double R = 17; int n = _weather.Length; F4 col; double fall, size, streak; V3 wind; int tile = 10;
            switch (_theme.Id)
            {
                case 1: col = new F4(0.42f, 0.24f, 0.13f, 0.30f); fall = 0.3; size = 0.045; streak = 0.012; wind = new V3(7, 0, 3); n = 90; break;
                case 2: case 9: col = new F4(0.95f, 0.97f, 1.0f, 0.85f); fall = 2.6; size = 0.055; streak = 0.012; wind = new V3(2.4, 0, 1.2); break;
                case 3: col = new F4(0.40f, 0.46f, 0.58f, 0.28f); fall = 17; size = 0.018; streak = 0.030; wind = new V3(2, 0, 0); break;
                case 4: col = new F4(1.0f, 0.95f, 0.9f, 0.30f); fall = 0.2; size = 0.05; streak = 0.012; wind = new V3(3, 0, 5); n = 70; break;
                case 5: col = new F4(1.0f, 0.62f, 0.35f, 0.25f); fall = 0.2; size = 0.035; streak = 0.012; wind = new V3(1, 0.2, 1); n = 60; break;
                default: col = new F4(1.0f, 0.98f, 0.9f, 0.30f); fall = 0.15; size = 0.035; streak = 0.012; wind = new V3(2, 0, 1); n = 70; break;
            }
            float br = _theme.Id == 3 || _theme.Id == 5 ? 0.6f : 1; col = new F4(col.x * col.w * _light.x * br, col.y * col.w * _light.y * br, col.z * col.w * _light.z * br, col.w * 0.8f); if (!_set) { _set = true; for (int i = 0; i < _weather.Length; i++) _weather[i] = new F3((float)_r.Range(-R, R), (float)_r.Range(-R, R), (float)_r.Range(-R, R)); }
            V3 v = wind - V3.Up * fall, rel = v - c.V; double l = Math.Max(rel.Length, 0.01), len = Math.Max(size, Math.Min(l * streak, 2.4)); V3 along = rel / l, ctr = cam.p + cam.q.Forward * (R * 0.72); float k = (float)Math.Min(1, 0.35 + 0.65 * size / Math.Max(size, len * 0.25));
            for (int i = 0; i < n; i++)
            {
                V3 p = (V3)_weather[i] + v * dt; p = new V3(Wrap(p.x, ctr.x, R), Wrap(p.y, ctr.y, R), Wrap(p.z, ctr.z, R)); _weather[i] = new F3(p); V3 d = p - cam.p; double z = V3.Dot(d, cam.q.Forward); if (z < 0.8) continue; double fade = DM.Clamp01((z - 0.8) * 0.6) * DM.Clamp01((R * 1.6 - z) * 0.2) * k; V3 side = V3.Cross(along, d); if (side.LengthSq < 1e-6) continue; side = side.Normalized * (size * 0.5 * (1 + z * 0.03)); V3 e = along * (len * 0.5); var q = new F4((float)(col.x * fade), (float)(col.y * fade), (float)(col.z * fade), (float)(col.w * fade)); Mesh.Tile(new F3(p - e - side), new F3(p - e + side), new F3(p + e + side), new F3(p + e - side), tile, q, q);
            }
        }
        private static double Wrap(double x, double c, double r) { double d = x - c; d -= Math.Floor((d + r) / (2 * r)) * 2 * r; return c + d; }
    }
}
