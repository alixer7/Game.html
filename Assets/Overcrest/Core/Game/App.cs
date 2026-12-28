using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Overcrest.Core
{
    public enum Page { Home, Garage, Options, Race }

    /// <summary>How one car is to be drawn.</summary>
    public sealed class CarView
    {
        public bool Visible, IsGhost; public Pose Body; public readonly Pose[] Wheels = new Pose[4], Hubs = new Pose[4]; public int Look; public float Brake, Jet, JetColour = 1, Heat, Fade = 1; public F4 AmbSky, AmbGround;
    }

    /// <summary>
    /// The whole game without an engine: screens, races, records, and a description of every frame. An engine layer feeds it
    /// touches and time, and draws what the public fields say.
    /// </summary>
    public sealed class App
    {
        public readonly IHost Host; public readonly Profile Profile; public readonly Ui Ui; public readonly Sound Sound = new Sound(); public readonly Controls Controls = new Controls(); public readonly Hud Hud = new Hud(); public readonly Menus Menus;
        /// <summary>The track on display, and one that has been built but not uploaded yet. The engine layer calls Adopt when it is.</summary>
        public LoadedTrack Track, Pending; public Race Race; public Page Page = Page.Home; public bool Paused, Results; public double Time, PausedAt;
        public Pose Camera = Pose.Identity; public double Fov = 55; public Headlights Lamps; public readonly CarView Player = new CarView(), Rival = new CarView { IsGhost = true };
        /// <summary>Moment in time at which moving parts of the scenery stand.</summary>
        public double SceneTime; public FxMesh Fx; public Skids Marks; public double Black = 1; public string Wanted; public bool SettingsChanged;
        /// <summary>Outcome of the last finished run.</summary>
        public double FinalTime, PreviousBest; public int FinalPlace, FinalMedal, PreviousMedal; public bool NewRecord; public double ResultAge;
        public bool Threads = true; public double FrameRate = 60;
        /// <summary>How long the track on screen took to load, in seconds.</summary>
        public double LoadTime { get { return _loadTime; } }


        private readonly SceneCam _scene = new SceneCam(); private Task<LoadedTrack> _task; private string _loading; private double _loadStart, _loadTime; private bool _startWhenReady; private double _orbit, _orbitV, _sky = 1, _finishBlend; private int _probe; private readonly double[] _probes = new double[8]; private Pose _finishFrom; private bool _dirty; private double _dirtyAge;
        public readonly Dictionary<string, double> CrestTimes = new Dictionary<string, double>(), ApexTimes = new Dictionary<string, double>();

        public App(IHost host)
        {
            Host = host; Profile = new Profile(host); Profile.Load(); Ui = new Ui(new FontAtlas(host.AssetText("UI/Font"))); Menus = new Menus(this); for (int i = 0; i < 8; i++) _probes[i] = 1;
            foreach (var t in Campaign.Tracks) { var b = host.Asset("Ghosts/" + t.Id); if (b != null) try { var all = Ghost.ReadAll(b); CrestTimes[t.Id] = all[0].Time; foreach (var g in all) if (g.Name == Medal.Apex) ApexTimes[t.Id] = g.Time; } catch (Exception) { } }
            Select(FindTrack(Profile.Set.LastTrack).Id);
        }

        public static TrackInfo FindTrack(string id) { foreach (var t in Campaign.Tracks) if (t.Id == id) return t; return Campaign.Tracks[0]; }
        public int MedalOf(string id) { return Profile.Records.TryGetValue(id, out Record r) && CrestTimes.TryGetValue(id, out double c) ? Medal.For(r.Best, c) : 0; }
        public bool Loading { get { return Track == null || Track.Info.Id != Wanted; } }

        // ---------------------------------------------------------------- loading

        /// <summary>Shows another track as soon as it has been built. What is on screen stays until then.</summary>
        public void Select(string id) { Wanted = id; if (Profile.Set.LastTrack != id) { Profile.Set.LastTrack = id; Touch(); } }

        private void Load()
        {
            if (_task != null)
            {
                // Somebody chose another track in the meantime: this one is not built to its end, or the next would have to wait for it.
                if (_loading != Wanted) Rows.Stop = true;
                if (!_task.IsCompleted) return;
                var task = _task; var failed = task.Exception; bool stopped = Rows.Stop; _task = null; Rows.Stop = false; if (failed != null && !stopped) throw failed;
                if (failed == null && task.Result.Info.Id == Wanted) Pending = task.Result; else GC.Collect(); return;
            }
            if (Pending != null || Wanted == null || Track != null && Track.Info.Id == Wanted) return; var info = FindTrack(Wanted); var medals = Host.Asset("Ghosts/" + info.Id); _loading = info.Id; _loadStart = Time;
            Rows.Threads = Threads; Rows.Stop = false; if (Threads) _task = Task.Factory.StartNew(() => LoadedTrack.Build(info, medals), TaskCreationOptions.LongRunning); else Pending = LoadedTrack.Build(info, medals);
        }

        /// <summary>The engine layer has uploaded the pending track: from now on it is the one on screen.</summary>
        public void Adopt()
        {
            if (Pending == null) return; Track = Pending; Pending = null; _loadTime = Time - _loadStart; Ui.Accent = Track.Theme.Accent; Race = new Race(Track, Profile.Set); Fx = Race.Fx.Mesh; Marks = Race.Fx.Marks; _scene.Reset(); Rivals(); Black = Math.Max(Black, 0.6); for (int i = 0; i < 8; i++) _probes[i] = 1; _sky = 1; if (_startWhenReady && Track.Info.Id == Wanted) { _startWhenReady = false; Go(Page.Race); }
        }

        public void Rivals() { if (Race != null) Race.Rivals(Profile.LoadGhost(Track.Info.Id), MedalOf(Track.Info.Id)); }

        // ---------------------------------------------------------------- flow

        public void Go(Page p)
        {
            if (p == Page.Race) { if (Loading) { _startWhenReady = true; return; } Rivals(); Race.Restart(); Profile.For(Track.Info.Id).Starts++; Hud.Reset(); Paused = Results = false; Black = 1; Controls.Release(); }
            else if (Page == Page.Race) { Race.Restart(); Paused = Results = false; Black = 1; _scene.Reset(_scene.Shot + 1); } if (p == Page.Garage) { _orbit = 0.65; _orbitV = 0; Black = Math.Max(Black, 0.8); if (Race != null) Race.Restart(); } if (Page == Page.Garage && p == Page.Home) Black = Math.Max(Black, 0.8); Page = p; if (_dirty) Flush();
        }

        /// <summary>Something in the profile changed; it is written a moment later so that dragging a slider does not hammer the disk.</summary>
        public void Touch() { _dirty = true; _dirtyAge = 0; }
        public void Flush() { if (!_dirty) return; _dirty = false; Profile.Save(); }

        public void RestartRace() { Take(); if (Race.Sim.Phase != RacePhase.Countdown) Profile.For(Track.Info.Id).Starts++; Race.Restart(); Results = Paused = false; Black = Math.Max(Black, 0.55); Sound.Play(Hit.Restart, 0.6 * Profile.Set.Master * Profile.Set.Effects); Controls.Release(); }

        /// <summary>Books a finished run: time, place, medal, ghost.</summary>
        private void Finish()
        {
            var r = Profile.For(Track.Info.Id); FinalTime = Race.Sim.FinishTime; PreviousBest = r.Best; PreviousMedal = MedalOf(Track.Info.Id); r.Runs++; FinalPlace = r.Add(FinalTime, Host.Today); NewRecord = FinalPlace == 0; if (NewRecord) { r.Splits = new double[Race.Sim.CheckpointsHit]; Array.Copy(Race.Sim.Splits, r.Splits, r.Splits.Length); } FinalMedal = Track.Crest > 0 ? Medal.For(FinalTime, Track.Crest) : 0; ResultAge = 0; Touch(); _finishBlend = 0; _finishFrom = Race.Cam.Pose;
            double v = Profile.Set.Master * Profile.Set.Effects; Sound.Play(Hit.Finish, v); if (Track.Theme.Arena) Sound.Play(Hit.Cheer, v * (NewRecord ? 0.9 : 0.5)); if (FinalMedal > PreviousMedal) Sound.Play(Hit.Medal, v); else if (NewRecord) Sound.Play(Hit.Record, v); Buzz(1, 60);
        }

        /// <summary>Stores the ghost of a record once its recording is complete.</summary>
        private void Take() { if (Race == null) return; Race.Commit(); if (Race.Finished == null) return; var g = Race.Finished; Race.Finished = null; if (NewRecord && Math.Abs(g.Time - FinalTime) < 1e-9) { Profile.SaveGhost(g); Rivals(); } }

        public void Buzz(double strength, int ms) { if (Profile.Set.Haptics) Host.Haptic(strength, ms); }

        // ---------------------------------------------------------------- frame

        public void Frame(double dt, InputFrame f)
        {
            Time += dt; Load(); Sound.Begin(); FrameRate += (1 / Math.Max(dt, 1e-3) - FrameRate) * 0.05; Ui.Begin(f.PixelW, f.PixelH, f.Safe, f.Fingers, Math.Min(dt, 0.05)); Black = Math.Max(0, Black - dt * 3.4); if (_dirty && (_dirtyAge += dt) > 1.2) Flush(); double sdt = Math.Min(dt, 0.1); SettingsChanged = false;
            if (Race != null) { Race.Now = default(FrameEvents); if (Page == Page.Race) RaceFrame(sdt, f); else MenuFrame(sdt, f); } else { Ui.Rect(new Box(0, 0, Ui.W, Ui.H), Ink.Hex(0x0A0F17)); Menus.Splash(Ui); }
            if (Race != null && Black > 0.001) { Ui.Alpha = 1; Ui.OffX = Ui.OffY = 0; Ui.Rect(new Box(-4, -4, Ui.W + 8, Ui.H + 8), Ink.Hex(0x05070B, DM.Smooth(Black))); } if (Profile.Set.ShowFps) Ui.Halo(Math.Round(FrameRate).ToString("0") + " fps" + (Page == Page.Home && _loadTime > 0 ? "  ·  track loaded in " + _loadTime.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s" : ""), Ui.Safe.R - 20, Ui.H - 22, 24, Ink.White.Fade(0.8), Face.Text, 1);
            if (Ui.Clicked) { Sound.Play(Hit.Click, 0.5 * Profile.Set.Master * Profile.Set.Effects); Buzz(0.3, 12); } Sound.Frame(Page == Page.Race && !(Track == null) ? Race : null, dt, Profile.Set, Paused); Sound.Ambience = Track != null ? Track.Theme.Id : -1;
        }

        private void RaceFrame(double dt, InputFrame f)
        {
            var s = Profile.Set; bool finished = Race.Sim.Phase == RacePhase.Finished; ResultAge += finished ? dt : 0;
            if (f.Back) { if (Results || Paused) { if (Menus.CloseOptions()) { } else if (Paused) Paused = false; } else Paused = true; } if (f.Restart && !Paused) RestartRace(); if (f.Camera) { s.Camera = (s.Camera + 1) % 3; Touch(); } if (f.Enter && Results) RestartRace();
            // Buttons first, so that a finger on them never steers.
            double show = Ui.Anim("hud", Paused || Results ? 0 : 1, 9); Ui.Alpha = show; Ui.Active = !Paused && !Results; double e = 62; if (show > 0.01) { if (Widgets.Round(Ui, "pause", Ui.Safe.X + 28 + e, 28 + e, 96, "pause", 0.85)) Paused = true; if (Widgets.Round(Ui, "again", Ui.Safe.R - 28 - e, 28 + e, 104, "restart", 0.95)) RestartRace(); if (Race.Sim.CheckpointsHit > 0 && !finished && Widgets.Round(Ui, "respawn", Ui.Safe.R - 160 - e, 28 + e, 96, "flag", 0.85, Race.Astray && Ui.Time * 1.8 % 1 < 0.55) || f.Respawn && !Paused && !finished) { Race.Respawn(s.Standing); Black = 0.5; } } Ui.Alpha = 1; Ui.Active = true;
            var input = Paused || Results ? new VehicleInput(0, false, false) : Controls.Read(Ui, s, f); if (!Paused) { Race.Advance(dt, input); if (Race.Now.Finished) Finish(); if (Race.Now.Respawned || Race.Now.Restarted) Black = Math.Max(Black, 0.5); if (Race.Finished != null) Take(); Feel(); } if (finished && ResultAge > 1.5 && !Results) { Results = true; Menus.OpenResults(); }
            if (!Paused || true) Race.Look(Paused ? 0 : dt); Camera = Race.Cam.Pose; Fov = Race.Cam.Fov;
            if (finished) { _finishBlend = Math.Min(1, _finishBlend + dt / 2.2); double k = DM.Smooth(_finishBlend); Orbit(dt, DM.Lerp(-Math.PI, -0.62, k) + Math.Max(0, ResultAge - 1.6) * 0.10, DM.Lerp(6.6, 6.9, k), DM.Lerp(2.0, 1.35, k), out Pose p, out double fv, 0.36 * DM.Smooth((ResultAge - 1.0) / 1.0)); double j = DM.Smooth(ResultAge / 0.45); Camera = new Pose(V3.Lerp(Camera.p, p.p, j), Qd.Slerp(Camera.q, p.q, j)); Fov = DM.Lerp(Fov, fv, j); }
            SceneTime = Race.SceneTime; Views(dt, true); if (!finished) Controls.Draw(Ui, s, Paused ? 0 : 1); else Controls.Draw(Ui, s, 0); Hud.Quiet = Paused; if (show > 0.01) Hud.Draw(Ui, Race, s, Profile, dt, show); if (Results) Menus.Results(Ui, dt); if (Paused) Menus.Pause(Ui, dt);
        }

        private void Feel()
        {
            var e = Race.Now; if (e.Impact > 3) Buzz(DM.Clamp01(e.Impact / 20), 30); else if (e.Land > 6) Buzz(DM.Clamp01(e.Land / 22) * 0.8, 28); else if (e.Boost) Buzz(0.7, 40); else if (e.Checkpoint) Buzz(0.4, 18); else if (e.DriftStart) Buzz(0.25, 12);
        }

        private void MenuFrame(double dt, InputFrame f)
        {
            if (f.Back) { if (Page == Page.Options || Page == Page.Garage) Go(Page.Home); } if (Page == Page.Home && !Loading) { if (f.Enter) Go(Page.Race); } if (Page == Page.Home && (f.Left || f.Right)) { var l = Campaign.Tracks; int i = Array.IndexOf(l, FindTrack(Wanted)); Select(l[(i + (f.Right ? 1 : l.Length - 1)) % l.Length].Id); } if (Page == Page.Race) return;
            SceneTime = Time;
            if (Page == Page.Garage) { if (Ui.Held("spin", out _, out _, out double dx, out _, out bool up)) { _orbitV = -dx * 0.012; if (up) { } Ui.Held("spin", out double hx, out double hy, out _, out _, out _); Ui.Anchor("spin", hx, hy); _orbit += _orbitV * 0.6; } else { _orbitV *= Math.Exp(-dt * 3); _orbit += _orbitV * dt * 12 + dt * 0.10; } Orbit(dt, _orbit, 6.3, 1.25, out Camera, out Fov, 0.10, 0.52); }
            else { int shot = _scene.Shot; _scene.Update(Track.Data, dt); Camera = _scene.Pose; Fov = _scene.Fov; double p = _scene.Progress; Black = Math.Max(Black, Math.Max(1 - p * 14, (p - 0.94) * 16)); }
            Race.Advance(0, new VehicleInput(0, false, true)); Race.Fx.Frame(dt, Race.Car, Camera, Track.World, Race.Sim.Tracker.Position, true, 0); Views(dt, false); Menus.Draw(Ui, dt);
        }

        /// <summary>Camera on a circle around the car, kept above the ground and out of walls.</summary>
        private void Orbit(double dt, double angle, double dist, double height, out Pose pose, out double fov, double side = 0, double raise = 0)
        {
            V3 c = Race.Car.P + V3.Up * 0.25; double a = angle + DM.Atan2(Race.Car.Q.Forward.x, Race.Car.Q.Forward.z); V3 d = new V3(DM.Sin(a), 0, DM.Cos(a)), e = c + d * dist + V3.Up * height, to = e - c; double l = to.Length; if (Track.World.Raycast(c + V3.Up * 0.6, to / l, l, out RayHit h)) e = c + V3.Up * 0.6 + to / l * Math.Max(2.4, h.T - 0.35); V3 look = (c - e).Normalized, rt = V3.Cross(V3.Up, look).Normalized; fov = 38; pose = new Pose(e, Qd.Look((c + rt * (side * dist * 0.4) - V3.Up * raise - e).Normalized, V3.Up));
        }

        // ---------------------------------------------------------------- cars

        private void Views(double dt, bool racing)
        {
            var t = Race.Sim.Car.T; ref VehicleState s = ref Race.Sim.Car.S; double stat = t.SpringMax - t.Gravity / t.Spring; Player.Visible = !(racing && Race.Cam.Mode == 2 && Race.Sim.Phase != RacePhase.Finished); Player.Look = Profile.Set.Look;
            Place(Player, Race.Car, t, s.W0.Length, s.W1.Length, s.W2.Length, s.W3.Length, stat, Race.Spin, Race.Dive, Race.Roll); Player.Brake = Race.Input.Brake || !racing ? 1 : 0; Player.Jet = (float)Math.Max(Race.Fx.Jet, Race.Car.Slipdrive * 0.8); Player.JetColour = (float)Race.Fx.JetColour; Player.Heat = (float)Race.Heat; Player.AmbSky = Shade(Race.Car.P, dt); Player.AmbGround = Track.Theme.Env.AmbGround; Player.Fade = 1; Lamps = Headlights.Of(Race.Car, Track.Theme.Env.Night);
            var g = Race.Ghosts[0]; Rival.Visible = racing && g.Visible && g.Fade > 0.02 && Page == Page.Race; if (Rival.Visible) { var f = g.Frame; for (int i = 0; i < 4; i++) _ghostSpin[i] = g.Spin; Place(Rival, g.Point, t, Ghost.UnpackLength(f.L0), Ghost.UnpackLength(f.L1), Ghost.UnpackLength(f.L2), Ghost.UnpackLength(f.L3), stat, _ghostSpin, 0, 0); Rival.Look = g.Look; Rival.Brake = g.Point.Brake ? 1 : 0; Rival.Jet = g.Point.Boost > 0 ? 1 : 0; Rival.Fade = (float)g.Fade; Rival.AmbSky = Player.AmbSky; Rival.AmbGround = Player.AmbGround; }
        }
        private readonly double[] _ghostSpin = new double[4];

        /// <summary>
        /// Poses of body and wheels. Wheels always stand where the simulation has them; the body moves only half as much as the
        /// springs do, which looks firm without the wheels leaving the ground.
        /// </summary>
        public static void Place(CarView v, in CarPoint c, VehicleTuning t, double l0, double l1, double l2, double l3, double stat, double[] spin, double dive, double roll)
        {
            const double Soft = 0.5; double c0 = stat - l0, c1 = stat - l1, c2 = stat - l2, c3 = stat - l3, lift = (c0 + c1 + c2 + c3) * 0.25 * Soft, pitch = ((c0 + c1) - (c2 + c3)) * 0.5 / (t.WheelZF - t.WheelZR) * Soft, lean = ((c1 + c3) - (c0 + c2)) * 0.5 / (2 * t.WheelX) * Soft;
            v.Body = new Pose(c.P + c.Q.Up * lift, c.Q * Qd.FromYawPitchRoll(0, pitch + dive, -lean - roll)); double sp = c.Speed, steer = c.Steer * DM.Lerp(0.46, 0.10, DM.Clamp01(sp / 85)) + (c.Slide > 0.2 && sp > 5 ? DM.Clamp(c.Slip, -0.6, 0.6) * 0.75 * c.Slide : 0); steer = DM.Clamp(steer, -0.62, 0.62);
            for (int i = 0; i < 4; i++) { double len = i == 0 ? l0 : i == 1 ? l1 : i == 2 ? l2 : l3; bool left = (i & 1) == 0; V3 p = c.P + c.Q * new V3(left ? -t.WheelX : t.WheelX, t.MountY - len, i < 2 ? t.WheelZF : t.WheelZR); var hub = c.Q * Qd.AxisAngle(V3.Up, (i < 2 ? steer : 0) + (left ? Math.PI : 0)); v.Hubs[i] = new Pose(p, hub); v.Wheels[i] = new Pose(p, hub * Qd.AxisAngle(V3.Right, left ? -spin[i] : spin[i])); }
        }

        /// <summary>Light around the car: one ray towards the sky per frame, averaged, dims it under bridges and in tunnels.</summary>
        private F4 Shade(in V3 p, double dt)
        {
            int k = _probe++ & 7; double a = k * 2.399963, up = 0.35 + 0.65 * ((k * 5 & 7) / 7.0), r = Math.Sqrt(Math.Max(0, 1 - up * up)); V3 d = new V3(DM.Cos(a) * r, up, DM.Sin(a) * r); _probes[k] = Track.World.Raycast(p + V3.Up * 0.8, d, 60, out _) ? 0 : 1; double open = 0; for (int i = 0; i < 8; i++) open += _probes[i] / 8; _sky += (open - _sky) * (1 - Math.Exp(-dt * 10)); var e = Track.Theme.Env; float m = (float)(0.22 + 0.78 * _sky); return new F4(e.AmbSky.x * m, e.AmbSky.y * m, e.AmbSky.z * m, 1);
        }
    }
}
