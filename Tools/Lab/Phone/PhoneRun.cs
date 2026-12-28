using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Overcrest.Core;
using Overcrest.Phone;
using P = Overcrest.Phone.Gles;

namespace Overcrest.Lab
{
    /// <summary>The files of the phone player on this machine.</summary>
    public sealed class PhoneFiles : IFiles, IHost
    {
        readonly string _assets = Path.Combine(Shots.Root(), "Tools/Phone/Assets"), _data; public PhoneFiles(string data) { _data = data; CacheFolder = Path.Combine(data, "cache"); Directory.CreateDirectory(CacheFolder); }
        public string CacheFolder { get; }
        public byte[] Read(string p) { string own = Environment.GetEnvironmentVariable("OC_SHADERS"); p = p == "shaders.bin" && !string.IsNullOrEmpty(own) ? own : Path.Combine(_assets, p); return File.Exists(p) ? File.ReadAllBytes(p) : null; }
        public byte[] Asset(string p) => Read(p + ".bytes"); public string AssetText(string p) => File.ReadAllText(Path.Combine(_assets, p + ".txt"));
        public byte[] ReadFile(string n) { n = Path.Combine(_data, n); return File.Exists(n) ? File.ReadAllBytes(n) : null; }
        public void WriteFile(string n, byte[] d) { n = Path.Combine(_data, n); if (d == null) File.Delete(n); else File.WriteAllBytes(n, d); }
        public void Haptic(double s, int ms) { } public long Today => 20000;
    }

    /// <summary>Runs the phone player's game loop and renderer off screen, exactly as the app does.</summary>
    public static unsafe class PhoneRun
    {
        /// <summary>phone out.png WxH cols command... : track:ID go wait:S bot[:skill] until:T finish tap:X,Y page:NAME set:key=value shot scan:S cost:S draw:S</summary>
        public static int Run(string[] a)
        {
            var wh = a[1].Split('x').Select(int.Parse).ToArray(); int w = wh[0], h = wh[1], cols = int.Parse(a[2]); string data = Path.Combine(Path.GetTempPath(), "overcrest-phone-" + Environment.ProcessId); var shots = new List<string>(); var clock = Stopwatch.StartNew(); Gl.Init();
            try
            {
                var files = new PhoneFiles(data); var app = new App(files) { Threads = false }; var input = new InputFrame { PixelW = w, PixelH = h, Safe = new Box(w / (double)h > 1.9 ? h * 0.075 : 0, 0, w - 2 * (w / (double)h > 1.9 ? h * 0.075 : 0), h) }; var view = new GameView(app, files); var mixer = new Mixer(files, 48000); List<short> tape = null; var block = new short[1600];
                int tex = P.Texture(); P.glBindTexture(P.Texture2D, tex); P.glTexImage2D(P.Texture2D, 0, P.Srgb8Alpha8, w, h, 0, P.Rgba, P.UByte, null); int fb = P.Frame(); P.glBindFramebuffer(P.Framebuffer, fb); P.glFramebufferTexture2D(P.Framebuffer, P.Colour0, P.Texture2D, tex, 0); int fb2 = 0, tex2 = 0;
                bool drawn = false; var queue = new FingerQueue(); void Step() { queue.Take(input.Fingers, h); app.Frame(1 / 60.0, input); if (app.SettingsChanged) view.ApplySettings(); view.Update(); if (tape != null) { mixer.Play(app.Sound, 1 / 60.0); mixer.Fill(block, 400); for (int i = 0; i < 800; i++) tape.Add(block[i]); mixer.Fill(block, 400); for (int i = 0; i < 800; i++) tape.Add(block[i]); } input.Back = false; }
                void Tap(double x, double y) { float k = h / 1080f; queue.Add(9, (float)x * k, (float)y * k, TouchPhase.Began); queue.Add(9, (float)x * k, (float)y * k, TouchPhase.Ended); Step(); Step(); Step(); }
                void Shot(bool srgb)
                {
                    int target = fb; if (!srgb) { if (fb2 == 0) { tex2 = P.Texture(); P.glBindTexture(P.Texture2D, tex2); P.glTexImage2D(P.Texture2D, 0, P.Rgba8, w, h, 0, P.Rgba, P.UByte, null); fb2 = P.Frame(); P.glBindFramebuffer(P.Framebuffer, fb2); P.glFramebufferTexture2D(P.Framebuffer, P.Colour0, P.Texture2D, tex2, 0); } target = fb2; }
                    view.Draw(target, w, h, srgb); P.Check("frame"); if (!drawn) { view.Draw(target, w, h, srgb); drawn = true; } P.glBindFramebuffer(P.Framebuffer, target); var px = new byte[w * h * 4]; fixed (byte* p = px) P.glReadPixels(0, 0, w, h, P.Rgba, P.UByte, p); P.Check("read");
                    string f = a[0].Replace(".png", $"_{shots.Count}.png"); Images.SavePng(f, w, h, px, true); shots.Add(f); Console.WriteLine($"shot {shots.Count - 1}: {app.Page} {(app.Race != null ? app.Race.Clock : 0):0.00} s, {view.Calls} draw calls, {view.Triangles} triangles, {clock.Elapsed.TotalSeconds:0.0} s");
                }
                while (app.Track == null || !view.Ready) Step(); Console.WriteLine(view.Description);
                foreach (string c in a.Skip(3))
                {
                    int i = c.IndexOf(':'); string k = i < 0 ? c : c.Substring(0, i), v = i < 0 ? "" : c.Substring(i + 1); double D(string s) => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
                    switch (k)
                    {
                        case "track": app.Select(App.FindTrack(v).Id); do Step(); while (app.Loading || app.Pending != null); Step(); break; case "go": app.Go(Page.Race); Step(); break; case "wait": for (double t = 0; t < D(v); t += 1 / 60.0) Step(); break;
                        case "bot": { var l = Best.Load(app.Track.Data, app.Track.Info.Id, 0, out double _); var bot = new Driver(l); app.Race.Pilot = s => { if (s.Phase != RacePhase.Countdown) return bot.Drive(s.Car.S); bot.Reset(); return new VehicleInput(0, true, false); }; break; }
                        case "until": while (app.Race.Clock < D(v) && app.Race.Sim.Phase != RacePhase.Finished) Step(); break; case "finish": while (app.Race.Sim.Phase != RacePhase.Finished) Step(); break;
                        case "tap": { var q = v.Split(','); Tap(D(q[0]), D(q[1])); break; } case "page": app.Go(Enum.Parse<Page>(v, true)); Step(); break; case "back": input.Back = true; Step(); break; case "set": { var q = v.Split('='); app.Profile.Read(app.Profile.Write() + q[0] + " " + q[1] + "\n"); view.ApplySettings(); break; }
                        case "shot": Shot(v != "plain"); break;
                        case "cost":
                        {
                            // What one frame costs the processor without drawing. Run it on Mono to know what a phone has to do.
                            double game = 0, scene = 0, sound = 0, worst = 0; int n = 0; var buffer = new short[1600]; var t0 = new Stopwatch();
                            for (; n < D(v) * 60 && app.Race.Sim.Phase != RacePhase.Finished; n++)
                            {
                                t0.Restart(); app.Frame(1 / 60.0, input); double g = t0.Elapsed.TotalMilliseconds; view.Update(); double e = t0.Elapsed.TotalMilliseconds; mixer.Play(app.Sound, 1 / 60.0); mixer.Fill(buffer, 400); mixer.Fill(buffer, 400); double m = t0.Elapsed.TotalMilliseconds;
                                game += g; scene += e - g; sound += m - e; worst = Math.Max(worst, e);
                            }
                            Console.WriteLine($"{app.Track.Info.Id}: game {game / n:0.000} ms, scene {scene / n:0.000} ms, sound {sound / n:0.000} ms per frame; slowest frame without sound {worst:0.0} ms"); break;
                        }
                        case "memory":
                        {
                            // What is alive on the managed side and what the whole process holds, graphics driver included.
                            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); var me = Process.GetCurrentProcess(); me.Refresh();
                            Console.WriteLine($"{app.Track?.Info.Id,-16} managed {GC.GetTotalMemory(true) / 1048576.0,7:0} MB, process {me.WorkingSet64 / 1048576.0,7:0} MB, items {view.Renderer.Items.Count}"); break;
                        }
                        case "tally":
                        {
                            // Which materials the triangles of a race belong to, on average per picture; one picture for every second.
                            view.Draw(fb, w, h, true); drawn = true; view.Renderer.Tally = new Dictionary<string, (int Calls, long Triangles)>(); int n = 0;
                            for (double t = 0; t < D(v) && app.Race.Sim.Phase != RacePhase.Finished; t += 1) { for (int q = 0; q < 60; q++) Step(); view.Draw(fb, w, h, true); n++; }
                            foreach (var x in view.Renderer.Tally.OrderByDescending(x => x.Value.Triangles).Take(26)) Console.WriteLine($"{x.Value.Triangles / n / 1000.0,8:0.0} thousand  {x.Value.Calls / (double)n,6:0.0} calls  {x.Key}");
                            view.Renderer.Tally = null; break;
                        }
                        case "scan":
                        {
                            // Looks at the raw picture every quarter of a second for values that are not numbers, infinite or absurd.
                            int bad = 0, frames = 0; double peak = 0; float[] raw = null; Renderer r = view.Renderer; int sw = 0, sh = 0;
                            int Bad(out int at)
                            {
                                view.Draw(fb, w, h, true); sw = r.SceneWidth; sh = r.SceneHeight; raw ??= new float[sw * sh * 4]; P.glBindFramebuffer(P.Framebuffer, r.SceneFrame); fixed (float* p = raw) P.glReadPixels(0, 0, sw, sh, P.Rgba, P.Float, p); int n = 0; at = 0;
                                for (int q = 0; q < raw.Length; q++) { if ((q & 3) == 3) continue; float x = raw[q]; if (float.IsNaN(x) || float.IsInfinity(x) || x < 0 || x > 200) { n++; at = q / 4; } else if (x > peak) peak = x; }
                                return n;
                            }
                            for (double t = 0; t < D(v) && app.Race.Sim.Phase != RacePhase.Finished; t += 0.25)
                            {
                                for (int q = 0; q < 15; q++) Step();
                                if (!drawn) { view.Draw(fb, w, h, true); drawn = true; } frames++;
                                int n = Bad(out int at); if (n == 0) continue;
                                if (++bad > 12) continue;

                                // which draw call was it
                                int lo = 0, hi = 4096; while (hi - lo > 1) { r.Limit = (lo + hi) / 2; if (Bad(out _) > 0) hi = r.Limit; else lo = r.Limit; }
                                r.Limit = hi; Bad(out int first); string who = r.Drawn, value = raw[first * 4] + " " + raw[first * 4 + 1] + " " + raw[first * 4 + 2]; r.Limit = int.MaxValue;
                                Console.WriteLine($"  {app.Track.Info.Id} {app.Race.Clock:0.00} s: {n} bad values, first drawn by {who} at {first % sw},{sh - 1 - first / sw} of {sw}x{sh}: {value}");
                            }
                            Console.WriteLine($"{app.Track.Info.Id}: {frames} pictures, {bad} with bad values, brightest {peak:0}"); P.Check("scan"); break;
                        }
                        case "draw":
                        {
                            // What drawing costs, four pictures for every second of the race. Only good for comparing: here the processor plays the graphics chip.
                            var ms = new List<double>(); var tris = new List<long>(); var calls = new List<int>(); var t1 = new Stopwatch(); var one = new byte[4];
                            for (double t = 0; t < D(v) && app.Race.Sim.Phase != RacePhase.Finished; t += 0.25)
                            {
                                for (int q = 0; q < 15; q++) Step(); if (!drawn) { view.Draw(fb, w, h, true); view.Draw(fb, w, h, true); drawn = true; }
                                t1.Restart(); view.Draw(fb, w, h, true); P.glBindFramebuffer(P.Framebuffer, fb); fixed (byte* p = one) P.glReadPixels(0, 0, 1, 1, P.Rgba, P.UByte, p); ms.Add(t1.Elapsed.TotalMilliseconds); tris.Add(view.Triangles); calls.Add(view.Calls);
                            }
                            Console.WriteLine($"{app.Track.Info.Id}: {ms.Count} pictures of {w}x{h}, {ms.Average():0} ms on average, the slowest tenth {ms.OrderByDescending(x => x).Take(Math.Max(1, ms.Count / 10)).Average():0} ms; {calls.Average():0} calls (at most {calls.Max()}), {tris.Average() / 1000:0} thousand triangles (at most {tris.Max() / 1000})"); break;
                        }
                        case "record": tape = new List<short>(); break;
                        case "wav": { var x = new double[2][]; for (int q = 0; q < 2; q++) { x[q] = new double[tape.Count / 2]; for (int j = 0; j < x[q].Length; j++) x[q][j] = tape[j * 2 + q] / 32768.0; } Audio.SoundFiles.Wav(v, 48000, x); tape = null; break; }
                        case "speed": { var sw = Stopwatch.StartNew(); long before = GC.GetTotalAllocatedBytes(true); int n = v == "" ? 60 : int.Parse(v); double logic = 0; for (int f = 0; f < n; f++) { double t0 = sw.Elapsed.TotalMilliseconds; Step(); logic += sw.Elapsed.TotalMilliseconds - t0; view.Draw(fb, w, h, true); } P.glFinish(); Console.WriteLine($"{n} frames: logic {logic / n:0.00} ms, all {sw.Elapsed.TotalMilliseconds / n:0.0} ms on this machine, {(GC.GetTotalAllocatedBytes(true) - before) / n} bytes of garbage per frame"); break; }
                        default: throw new Exception("unknown command " + c);
                    }
                }
                if (shots.Count > 0) Shots.Sheet(a[0], cols, shots.ToArray(), shots.Count > 1 ? Math.Min(w, 1920 / cols) : w);
            }
            finally { Directory.Delete(data, true); }
            return 0;
        }
    }
}
