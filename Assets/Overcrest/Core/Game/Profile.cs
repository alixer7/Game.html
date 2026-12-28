using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Overcrest.Core
{
    public enum SteerMode { Slide, Buttons, Tilt }
    public enum GhostChoice { None, Best, Medal, Crest }

    /// <summary>Everything the player can adjust.</summary>
    public sealed class Settings
    {
        // controls
        public SteerMode Steer = SteerMode.Slide; public double Sensitivity = 0.5, Curve = 0.35, ButtonSize = 0.5, ButtonAlpha = 0.55; public bool AutoGas = true, Mirror, Haptics = true;
        // race
        public GhostChoice Ghost = GhostChoice.Best; public bool Standing, LiveDelta = true, Mph; public int Camera; public double Shake = 0.6;
        // picture: 0 performance, 1 balanced, 2 high, 3 ultra; -1 lets the game choose
        public int Quality = -1; public double Scale = 1; public int Fps = 60; public bool ShowFps;
        // sound
        public double Master = 0.9, Effects = 0.9, Engine = 0.75, Music = 0.55;
        public int Look; public string Name = "You"; public string LastTrack = "meadow-line"; public bool Tips = true;
    }

    public struct Score { public double Time; public long Day; }

    /// <summary>Best times of one track.</summary>
    public sealed class Record
    {
        public const int Keep = 8;
        public readonly List<Score> Scores = new List<Score>(); public double[] Splits = new double[0]; public int Runs, Starts;
        public double Best { get { return Scores.Count > 0 ? Scores[0].Time : 0; } }
        /// <summary>Sorts a finished run in and returns its place, 0 for a new record, -1 if it did not make the list.</summary>
        public int Add(double time, long day)
        {
            int i = 0; while (i < Scores.Count && Scores[i].Time <= time) i++; if (i >= Keep) return -1; Scores.Insert(i, new Score { Time = time, Day = day }); if (Scores.Count > Keep) Scores.RemoveAt(Keep); return i;
        }
    }

    /// <summary>What the engine layer has to provide: files and a little hardware.</summary>
    public interface IHost
    {
        /// <summary>A file that ships with the game, or null.</summary>
        byte[] Asset(string path);
        string AssetText(string path);
        /// <summary>Player data.</summary>
        byte[] ReadFile(string name);
        void WriteFile(string name, byte[] data);
        void Haptic(double strength, int ms);
        long Today { get; }
    }

    /// <summary>Settings and records, stored as readable text. Ghosts are separate files so that a broken one costs nothing else.</summary>
    public sealed class Profile
    {
        public Settings Set = new Settings();
        public readonly Dictionary<string, Record> Records = new Dictionary<string, Record>();
        private readonly IHost _host;
        private const string File = "profile.txt";
        /// <summary>Raised when tracks or physics change so much that older times and ghosts mean nothing any more. Settings stay.</summary>
        private const int Edition = 3; private bool _outdated;

        public Profile(IHost host) { _host = host; }

        public Record For(string track) { if (!Records.TryGetValue(track, out Record r)) Records[track] = r = new Record(); return r; }

        private static string N(double v) { return v.ToString("R", CultureInfo.InvariantCulture); }
        private static double D(string s, double fallback) { return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && !double.IsNaN(v) && !double.IsInfinity(v) ? v : fallback; }

        public string Write()
        {
            var b = new StringBuilder(); Action<string, string> P = (k, v) => b.Append(k).Append(' ').Append(v).Append('\n'); Func<bool, string> B = v => v ? "1" : "0"; var s = Set;
            P("version", Edition.ToString()); P("steer", ((int)s.Steer).ToString()); P("sensitivity", N(s.Sensitivity)); P("curve", N(s.Curve)); P("buttonSize", N(s.ButtonSize)); P("buttonAlpha", N(s.ButtonAlpha)); P("autoGas", B(s.AutoGas)); P("mirror", B(s.Mirror)); P("haptics", B(s.Haptics));
            P("ghost", ((int)s.Ghost).ToString()); P("standing", B(s.Standing)); P("liveDelta", B(s.LiveDelta)); P("mph", B(s.Mph)); P("camera", s.Camera.ToString()); P("shake", N(s.Shake)); P("quality", s.Quality.ToString()); P("scale", N(s.Scale)); P("fps", s.Fps.ToString()); P("showFps", B(s.ShowFps));
            P("master", N(s.Master)); P("effects", N(s.Effects)); P("engine", N(s.Engine)); P("music", N(s.Music)); P("look", s.Look.ToString()); P("name", s.Name.Replace('\n', ' ')); P("lastTrack", s.LastTrack); P("tips", B(s.Tips));
            foreach (var r in Records)
            {
                var line = new StringBuilder(r.Key).Append(' ').Append(r.Value.Runs).Append(' ').Append(r.Value.Starts); foreach (var q in r.Value.Scores) line.Append(' ').Append(N(q.Time)).Append('@').Append(q.Day); P("record", line.ToString());
                if (r.Value.Splits.Length > 0) { line = new StringBuilder(r.Key); foreach (double q in r.Value.Splits) line.Append(' ').Append(N(q)); P("splits", line.ToString()); }
            }
            return b.ToString();
        }

        public void Read(string text)
        {
            var s = Set = new Settings(); Records.Clear(); int edition = 1;
            foreach (string raw in text.Split('\n'))
            {
                int i = raw.IndexOf(' '); if (i <= 0) continue; string k = raw.Substring(0, i), v = raw.Substring(i + 1).Trim(); bool on = v == "1"; Func<double, double, double, double> R = (lo, hi, d) => DM.Clamp(D(v, d), lo, hi); Func<int, int, int, int> I = (lo, hi, d) => (int)DM.Clamp(Math.Round(D(v, d)), lo, hi);
                switch (k)
                {
                    case "version": edition = I(1, 999, 1); break;
                    case "steer": s.Steer = (SteerMode)I(0, 2, 0); break; case "sensitivity": s.Sensitivity = R(0, 1, 0.5); break; case "curve": s.Curve = R(0, 1, 0.35); break; case "buttonSize": s.ButtonSize = R(0, 1, 0.5); break; case "buttonAlpha": s.ButtonAlpha = R(0, 1, 0.55); break;
                    case "autoGas": s.AutoGas = on; break; case "mirror": s.Mirror = on; break; case "haptics": s.Haptics = on; break; case "ghost": s.Ghost = (GhostChoice)I(0, 3, 1); break; case "standing": s.Standing = on; break; case "liveDelta": s.LiveDelta = on; break; case "mph": s.Mph = on; break;
                    case "camera": s.Camera = I(0, 2, 0); break; case "shake": s.Shake = R(0, 1, 0.6); break; case "quality": s.Quality = I(-1, 3, -1); break; case "scale": s.Scale = R(0.5, 1, 1); break; case "fps": s.Fps = I(30, 144, 60); break; case "showFps": s.ShowFps = on; break;
                    case "master": s.Master = R(0, 1, 0.9); break; case "effects": s.Effects = R(0, 1, 0.9); break; case "engine": s.Engine = R(0, 1, 0.75); break; case "music": s.Music = R(0, 1, 0.55); break; case "look": s.Look = I(0, CarLook.All.Length - 1, 0); break; case "name": if (v.Length > 0) s.Name = v.Length > 16 ? v.Substring(0, 16) : v; break; case "lastTrack": s.LastTrack = v; break; case "tips": s.Tips = on; break;
                    case "record":
                    {
                        var p = v.Split(' '); var r = For(p[0]); if (p.Length > 1) r.Runs = (int)D(p[1], 0); if (p.Length > 2) r.Starts = (int)D(p[2], 0); for (int j = 3; j < p.Length; j++) { var q = p[j].Split('@'); double t = D(q[0], 0); if (t > 1) r.Scores.Add(new Score { Time = t, Day = q.Length > 1 ? (long)D(q[1], 0) : 0 }); } r.Scores.Sort((x, y) => x.Time.CompareTo(y.Time)); break;
                    }
                    case "splits": { var p = v.Split(' '); var l = new List<double>(); for (int j = 1; j < p.Length; j++) l.Add(D(p[j], 0)); For(p[0]).Splits = l.ToArray(); break; }
                }
            }
            _outdated = edition < Edition; if (_outdated) { Records.Clear(); s.LastTrack = Campaign.Tracks[0].Id; }
        }

        public void Load()
        {
            try { var b = _host.ReadFile(File); if (b != null) Read(Encoding.UTF8.GetString(b)); } catch (Exception) { Set = new Settings(); Records.Clear(); }
            if (_outdated) { foreach (var t in Campaign.Tracks) _host.WriteFile("ghost-" + t.Id + ".bytes", null); Save(); _outdated = false; }
        }
        public void Save() { _host.WriteFile(File, Encoding.UTF8.GetBytes(Write())); }

        public Ghost LoadGhost(string track) { try { var b = _host.ReadFile("ghost-" + track + ".bytes"); return b == null ? null : Ghost.Read(b); } catch (Exception) { return null; } }
        public void SaveGhost(Ghost g) { _host.WriteFile("ghost-" + g.Track + ".bytes", g.Write()); }
        public void Reset(string track) { Records.Remove(track); _host.WriteFile("ghost-" + track + ".bytes", null); Save(); }
    }
}
