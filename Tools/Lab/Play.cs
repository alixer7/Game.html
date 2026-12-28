using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>Files for a headless game: assets from the project, player data in a throw-away folder.</summary>
    public sealed class LabHost : IHost
    {
        readonly string _res, _data; public LabHost(string data) { _res = Path.Combine(Shots.Root(), "Assets/Overcrest/Resources"); _data = data; Directory.CreateDirectory(data); }
        public byte[] Asset(string p) { p = Path.Combine(_res, p + ".bytes"); return File.Exists(p) ? File.ReadAllBytes(p) : null; }
        public string AssetText(string p) => File.ReadAllText(Path.Combine(_res, p + ".txt"));
        public byte[] ReadFile(string n) { n = Path.Combine(_data, n); return File.Exists(n) ? File.ReadAllBytes(n) : null; }
        public void WriteFile(string n, byte[] d) { n = Path.Combine(_data, n); if (d == null) { if (File.Exists(n)) File.Delete(n); } else File.WriteAllBytes(n, d); }
        public void Haptic(double s, int ms) { } public long Today => 20000;
    }

    /// <summary>Runs the real game loop with a scripted player and draws its frames exactly as the engine layer would.</summary>
    public sealed class Player
    {
        public readonly App App; public readonly InputFrame In = new InputFrame(); public readonly Rend Rend; readonly int _w, _h; LoadedTrack _shown; List<Draw> _static; CarMesh[] _car; readonly Dictionary<int, Dictionary<Mat, MaterialDef>> _looks = new Dictionary<int, Dictionary<Mat, MaterialDef>>(); readonly MaterialDef _fx = CarLook.FxMaterial(), _marks = CarLook.MarkMaterial(), _ui = new MaterialDef("Ui", "Overcrest/Ui").Tex("_MainTex", "Font").Set("_Params", 1024, 0, 1, 0);
        public Driver Bot; public Line Line;

        public Player(int w, int h, string data, bool draw = true)
        {
            _w = w; _h = h; App = new App(new LabHost(data)) { Threads = false }; In.PixelW = w; In.PixelH = h; double notch = w / (double)h > 1.9 ? h * 0.075 : 0; In.Safe = new Box(notch, 0, w - 2 * notch, h); if (draw) { Rend = new Rend(Shots.Root()); _car = CarMesh.Load(new LabHost(data).Asset("Models/Car")); }
        }

        /// <summary>Advances the game by one display frame.</summary>
        public void Step(double dt = 1 / 60.0) { App.Frame(dt, In); for (int i = In.Fingers.Count - 1; i >= 0; i--) { var f = In.Fingers[i]; if (f.Phase == TouchPhase.Ended) In.Fingers.RemoveAt(i); else { f.Phase = TouchPhase.Held; In.Fingers[i] = f; } } In.Back = In.Enter = In.Restart = In.Respawn = false; if (App.Pending != null) App.Adopt(); }

        /// <summary>A tap in interface units (1080 high, origin top left).</summary>
        public void Tap(double x, double y) { double k = _h / 1080.0; var f = new Finger { Id = 900, X = x * k, Y = _h - y * k, Phase = TouchPhase.Began }; In.Fingers.Add(f); Step(); Step(); int i = In.Fingers.FindIndex(q => q.Id == 900); f.Phase = TouchPhase.Ended; if (i >= 0) In.Fingers[i] = f; Step(); }
        public void Hold(int id, double x, double y) { double k = _h / 1080.0; int i = In.Fingers.FindIndex(q => q.Id == id); var f = new Finger { Id = id, X = x * k, Y = _h - y * k, Phase = i < 0 ? TouchPhase.Began : TouchPhase.Held }; if (i < 0) In.Fingers.Add(f); else In.Fingers[i] = f; }
        public void Lift(int id) { int i = In.Fingers.FindIndex(q => q.Id == id); if (i >= 0) { var f = In.Fingers[i]; f.Phase = TouchPhase.Ended; In.Fingers[i] = f; } }

        /// <summary>Lets the stored best line drive.</summary>
        /// <summary>Puts the car a second ahead of a gate, rolling at 150 km/h. Counted along the track, the finish is the last one.</summary>
        public void ToGate(int n) { var sim = App.Race.Sim; var gates = sim.Track.Gates.Where(q => q.Kind != GateKind.Start).OrderBy(q => q.Progress).ToList(); var g = gates[n < 0 ? gates.Count + n : n]; Place(sim, g, 40); }
        public static void Place(RaceSim sim, Gate g, double back) { var s = sim.Car.S; s.Q = g.Pose.q; s.P = g.Pose.p - g.Pose.q.Forward * back + g.Pose.q.Up * sim.Car.T.RideHeight; s.V = g.Pose.q.Forward * 41.7; s.W = V3.Zero; sim.Car.S = s; }

        public void UseBot(double skill = 1)
        {
            var r = App.Race; var b = Enumerable.Range(0, r.Track.Data.Routes.Count).Select(i => (l: Best.Load(r.Track.Data, r.Track.Info.Id, i, out double t), t)).Where(x => x.l != null).OrderBy(x => x.t).FirstOrDefault(); Line = b.l ?? Line.Create(r.Track.Data, r.Track.Data.Routes[0]); if (skill < 1) Line.Speeds(skill); Bot = new Driver(Line); r.Pilot = s => { if (s.Phase == RacePhase.Countdown) { Bot.Reset(); return new VehicleInput(0, true, false); } return Bot.Drive(s.Car.S); };
        }

        static GpuMesh Dynamic(FxMesh m) { var g = new GpuMesh { Min = new V3(-1e5, -1e5, -1e5), Max = new V3(1e5, 1e5, 1e5) }; int n = m.Quads * 4; g.Stream("positionOS", m.V.Take(n).Select(v => v.P).ToArray(), 3); g.Stream("uv", m.V.Take(n).Select(v => v.Uv).ToArray(), 2); g.Stream("tint", m.V.Take(n).Select(v => v.C).ToArray(), 4); g.Indices(FxMesh.Indices(m.Quads)); return g; }

        IEnumerable<Draw> Car(CarView v, Theme th)
        {
            var c = _car[v.IsGhost ? 1 : 0]; if (!_looks.TryGetValue(v.Look, out var mats)) _looks[v.Look] = mats = CarLook.All[v.Look].Materials(th.Env); var ghost = v.IsGhost ? CarLook.All[v.Look].GhostMaterial().Set("_Ghost", v.Fade, 0, 0, 0) : null;
            var over = new Dictionary<string, F4> { ["_Lights"] = new F4(1, 1, v.Brake, v.Jet * v.JetColour), ["_AmbSky"] = v.AmbSky, ["_AmbGround"] = v.AmbGround }; var look = CarLook.All[v.Look]; over["_Look"] = new F4(look.Flake, 0.45f, look.Number, v.Heat);
            IEnumerable<Draw> One(MeshSet m, Pose p) { foreach (var d in Rend.Object(m, p, th)) { var mat = Rend.PartOf(d.Mesh); if (ghost != null) { if (mat == Mat.CarDecal) continue; d.Mat = ghost; } else { d.Mat = mats[mat]; d.Over = over; } yield return d; } }
            foreach (var d in One(c.Body, v.Body)) yield return d; for (int i = 0; i < 4; i++) { foreach (var d in One(i < 2 ? c.WheelF : c.WheelR, v.Wheels[i])) yield return d; if (ghost == null) foreach (var d in One(i < 2 ? c.HubF : c.HubR, v.Hubs[i])) yield return d; }
        }

        public void Save(string path, bool ui = true)
        {
            var a = App; if (_shown != a.Track) { _shown = a.Track; Rend.Environment(_shown.Theme, false); Rend.Glow(_shown.Data.Glow); _static = Rend.Track(_shown); _looks.Clear(); }
            var l = new List<Draw>(_static); l.AddRange(Rend.Moving(_shown.Data, _shown.Theme, a.SceneTime)); if (a.Player.Visible) l.AddRange(Car(a.Player, _shown.Theme)); if (a.Rival.Visible) l.AddRange(Car(a.Rival, _shown.Theme)); var dyn = new List<GpuMesh>(); void Fx(FxMesh m, MaterialDef mat) { if (m.Quads == 0) return; var g = Dynamic(m); dyn.Add(g); l.Add(new Draw { Mesh = g, Mat = mat }); } Fx(a.Marks.Mesh, _marks); Fx(a.Fx, _fx);
            List<Draw> over = null; var um = a.Ui.Mesh; if (ui && um.Verts > 0) { var g = new GpuMesh(); g.Stream("positionOS", um.Pos.Take(um.Verts).ToArray(), 3); g.Stream("uv", um.A.Take(um.Verts).ToArray(), 4); g.Stream("aux", um.B.Take(um.Verts).ToArray(), 4); g.Stream("tint", um.C.Take(um.Verts).ToArray(), 4); g.Indices(um.Idx.Take(um.Count).ToArray()); dyn.Add(g); over = new List<Draw> { new Draw { Mesh = g, Mat = _ui } }; double w = a.Ui.W, h = a.Ui.H; Rend.OverlayMatrix = new M4 { E = new double[] { 2 / w, 0, 0, -1, 0, 2 / h, 0, -1, 0, 0, 1, 0, 0, 0, 0, 1 } }; }
            for (int i = 0; i < Headlights.Names.Length; i++) Rend.G(Headlights.Names[i], a.Lamps[i]); Rend.Time = a.Time; Rend.Save(path, new Cam { Pose = a.Camera, Fov = a.Fov }, l, _w, _h, over); foreach (var g in dyn) g.Dispose();
        }

        /// <summary>
        /// game out.png WxH cols command... : track:ID, go, wait:SECONDS, bot[:skill], tap:X,Y, hold:ID,X,Y, lift:ID, page:garage, back, set:look=3, shot[:noui], film:SECONDS:FPS:out.mp4
        /// </summary>
        public static int Run(string[] a)
        {
            var wh = a[1].Split('x').Select(int.Parse).ToArray(); int cols = int.Parse(a[2]); string data = Path.Combine(Path.GetTempPath(), "overcrest-play-" + Environment.ProcessId); var p = new Player(wh[0], wh[1], data); var files = new List<string>(); var sw = Stopwatch.StartNew();
            try
            {
                foreach (string c in a.Skip(3))
                {
                    int i = c.IndexOf(':'); string k = i < 0 ? c : c.Substring(0, i), v = i < 0 ? "" : c.Substring(i + 1); double D(string s) => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture); double[] N() => v.Split(',').Select(D).ToArray();
                    switch (k)
                    {
                        case "track": p.App.Select(App.FindTrack(v).Id); p.Step(); p.Step(); break; case "go": p.App.Go(Page.Race); p.Step(); break; case "gate": p.ToGate(int.Parse(v)); break; case "wait": for (double t = 0; t < D(v); t += 1 / 60.0) p.Step(); break; case "bot": p.UseBot(v == "" ? 1 : D(v)); break; case "tap": p.Tap(N()[0], N()[1]); break; case "hold": p.Hold((int)N()[0], N()[1], N()[2]); break; case "lift": p.Lift((int)D(v)); break; case "back": p.In.Back = true; p.Step(); break;
                        case "page": p.App.Go(Enum.Parse<Page>(v, true)); p.Step(); break; case "until": { double at = D(v); int n = 0; while (p.App.Race.Clock < at && p.App.Race.Sim.Phase != RacePhase.Finished && n++ < 12000) p.Step(); break; }
                        case "finish": { int n = 0; while (p.App.Race.Sim.Phase != RacePhase.Finished && n++ < 12000) p.Step(); break; }
                        case "set": { var q = v.Split('='); p.App.Profile.Read(p.App.Profile.Write() + q[0] + " " + q[1] + "\n"); break; }
                        case "shot": { string f = a[0].Replace(".png", $"_{files.Count}.png"); p.Save(f, v != "noui"); files.Add(f); var r = p.App.Race; Console.WriteLine($"shot {files.Count - 1}: {p.App.Page} t={r.Clock:0.00} {r.Car.Speed * 3.6:0} km/h, {p.Rend.Triangles} triangles, {p.Rend.Calls} calls, particles {r.Fx.Air.Count}, fx quads {r.Fx.Mesh.Quads}, ui verts {p.App.Ui.Mesh.Verts}"); break; }
                        case "film": { var q = v.Split(':'); int n = (int)(D(q[0]) * D(q[1])); string dir = Path.Combine(data, "film"); Directory.CreateDirectory(dir); for (int j = 0; j < n; j++) { for (int s = 0; s < Math.Max(1, (int)Math.Round(60 / D(q[1]))); s++) p.Step(); p.Save(Path.Combine(dir, $"{j:00000}.png")); } Images.Shell("ffmpeg", $"-v error -y -framerate {q[1]} -i {dir}/%05d.png -c:v libx264 -crf 21 -pix_fmt yuv420p -movflags +faststart \"{q[2]}\""); Console.WriteLine($"film {q[2]}: {n} frames, {sw.ElapsedMilliseconds} ms"); break; }
                        default: throw new Exception("unknown command " + c);
                    }
                }
                if (files.Count > 0) Shots.Sheet(a[0], cols, files.ToArray(), files.Count > 1 ? Math.Min(wh[0], 1920 / cols) : wh[0]); Console.WriteLine($"{sw.ElapsedMilliseconds} ms");
            }
            finally { Directory.Delete(data, true); }
            return 0;
        }
    }
}
