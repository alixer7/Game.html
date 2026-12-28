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
    /// <summary>
    /// Plays like a small child: taps, drags, many fingers at once, back key, leaving the app, long hitches. Uses the session
    /// of the phone player with real loading threads, so whatever stops here would stop on a phone.
    /// </summary>
    public static unsafe class Monkey
    {
        /// <summary>monkey seconds seed [WxH]</summary>
        public static int Run(string[] a)
        {
            double seconds = a.Length > 0 ? double.Parse(a[0], System.Globalization.CultureInfo.InvariantCulture) : 50;
            int seed = a.Length > 1 ? int.Parse(a[1]) : 1;
            int[] size = (a.Length > 2 ? a[2] : "480x216").Split('x').Select(int.Parse).ToArray();
            int w = size[0], h = size[1];
            string data = Path.Combine(Path.GetTempPath(), "overcrest-monkey-" + Environment.ProcessId);
            var history = new Queue<string>();
            var visits = new SortedDictionary<string, int>();
            int frames = 0, pictures = 0, taps = 0, races = 0, finishes = 0, sessions = 1;
            Gl.Init();
            var clock = Stopwatch.StartNew();
            try
            {
                var files = new PhoneFiles(data);
                var mixer = new Mixer(files, 48000);
                var sound = new short[1600];
                int texture = P.Texture();
                P.glBindTexture(P.Texture2D, texture);
                P.glTexImage2D(P.Texture2D, 0, P.Srgb8Alpha8, w, h, 0, P.Rgba, P.UByte, null);
                int target = P.Frame();
                P.glBindFramebuffer(P.Framebuffer, target);
                P.glFramebufferTexture2D(P.Framebuffer, P.Colour0, P.Texture2D, texture, 0);

                var dice = new Random(seed);
                var safe = new Box(h * 0.075, 0, w - h * 0.15, h);
                var session = new Session(files, files, mixer);
                var fingers = new Dictionary<int, (float x, float y, float dx, float dy, int left)>();
                double drawn = 0;
                int next = 1;
                Page page = Page.Home;
                RacePhase phase = RacePhase.Countdown;

                // On a phone the drawing context and all that belongs to it is gone by then. Here all starts share one.
                static unsafe void Wipe(int texture, int target)
                {
                    int[] All(int but) => Enumerable.Range(1, 50000).Where(i => i != but).ToArray();
                    fixed (int* buffers = All(0), textures = All(texture), frames = All(target))
                    {
                        P.glBindVertexArray(0);
                        P.glDeleteBuffers(50000, buffers); P.glDeleteVertexArrays(50000, buffers); P.glDeleteRenderbuffers(50000, buffers);
                        P.glDeleteTextures(49999, textures); P.glDeleteFramebuffers(49999, frames);
                    }
                    P.glUseProgram(0); for (int i = 1; i < 4000; i++) { P.glDeleteProgram(i); P.glDeleteShader(i); }
                    while (P.glGetError() != 0) { }
                }

                void Note(string what) { history.Enqueue(frames + ": " + what); if (history.Count > 24) history.Dequeue(); }

                // Without help the monkey would never see a finish line.
                void Drive(App app)
                {
                    Line line = Best.Load(app.Track.Data, app.Track.Info.Id, 0, out double _);
                    var driver = new Driver(line);
                    app.Race.Pilot = s =>
                    {
                        if (s.Phase != RacePhase.Countdown) return driver.Drive(s.Car.S);
                        driver.Reset();
                        return new VehicleInput(0, true, false);
                    };
                    Note("artificial driver");
                }

                while (clock.Elapsed.TotalSeconds < seconds)
                {
                    // Fingers: short taps, some within a single frame, and long drags with several at once.
                    foreach (int id in fingers.Keys.ToArray())
                    {
                        var f = fingers[id];
                        f.x += f.dx; f.y += f.dy; f.left--;
                        if (f.left <= 0) { session.Touch(id, f.x, f.y, TouchPhase.Ended); fingers.Remove(id); }
                        else { if (f.dx != 0 || f.dy != 0) session.Touch(id, f.x, f.y, TouchPhase.Held); fingers[id] = f; }
                    }
                    bool driving = session.Driving;
                    if (dice.Next(driving ? 14 : 7) == 0 && fingers.Count < 5)
                    {
                        int id = dice.Next(3) == 0 ? next++ : Enumerable.Range(0, 10).First(i => !fingers.ContainsKey(i));
                        float x = (float)dice.NextDouble() * w, y = (float)dice.NextDouble() * h;
                        if (driving && dice.Next(8) != 0) { x = w * (dice.Next(2) == 0 ? 0.05f + 0.22f * x / w : 0.72f + 0.25f * x / w); y = h * (0.55f + 0.42f * y / h); }
                        if (session.App.Page == Page.Home && !session.App.Loading && dice.Next(12) == 0) { x = w * 0.875f; y = h * 0.68f; }
                        session.Touch(id, x, y, TouchPhase.Began);
                        taps++;
                        int kind = dice.Next(4);
                        Note("finger " + id + " at " + (x * 1080 / h).ToString("0") + "," + (y * 1080 / h).ToString("0") + (kind == 0 ? " tap" : " held"));
                        if (kind == 0) session.Touch(id, x, y, TouchPhase.Ended);
                        else fingers[id] = (x, y, kind == 1 ? 0 : (float)(dice.NextDouble() - 0.5) * w * 0.05f, kind == 1 ? 0 : (float)(dice.NextDouble() - 0.5) * h * 0.02f, 1 + dice.Next(driving ? 90 : 12));
                    }

                    InputFrame input = session.Input;
                    int key = dice.Next(driving ? 2600 : 420);
                    if (key < 2) { input.Back = true; Note("back"); }
                    if (key == 2) { input.Restart = true; Note("restart"); }
                    if (key == 3) { input.Respawn = true; Note("respawn"); }
                    if (key == 4) { input.Camera = true; Note("camera"); }
                    if (key == 5) { input.Enter = true; Note("enter"); }
                    if (key == 6) input.Left = true;
                    if (key == 7) input.Right = true;
                    if (key == 8) input.Up = true;
                    if (key == 9) input.Down = true;
                    if (dice.Next(1500) == 0) { session.Suspend(); Note("left the app and came back"); }
                    if (dice.Next(a.Length > 3 ? 1500 : 9000) == 0)
                    {
                        // The system has thrown everything away; the player starts again from the saved state.
                        session.Suspend();
                        fingers.Clear();
                        Wipe(texture, target);
                        if (a.Length > 3 && a[3] == "memory")
                        {
                            session = null; GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); var me = Process.GetCurrentProcess();
                            Console.WriteLine($"{clock.Elapsed.TotalSeconds,6:0} s, start {sessions + 1}: managed {GC.GetTotalMemory(true) / 1048576.0,6:0} MB, kept by the collector {GC.GetGCMemoryInfo().TotalCommittedBytes / 1048576.0,6:0} MB, process {me.WorkingSet64 / 1048576.0,6:0} MB");
                        }
                        session = new Session(files, files, mixer);
                        sessions++;
                        Note("new start");
                        continue;
                    }

                    double time = dice.Next(200) == 0 ? dice.NextDouble() * 1.2 : dice.Next(12) == 0 ? 2 / 60.0 : 1 / 60.0;
                    session.Frame(time, 1 / 60.0, w, h, safe);
                    mixer.Fill(sound, 800);
                    frames++;

                    App app = session.App;
                    if (app.Loading) System.Threading.Thread.Sleep(4);
                    string where = app.Page + (app.Paused ? " paused" : app.Results ? " results" : app.Loading ? " loading" : "") + (app.Track == null ? "" : " " + app.Track.Info.Id);
                    visits.TryGetValue(where, out int n);
                    visits[where] = n + 1;
                    if (app.Page != page) { page = app.Page; Note("page " + page); if (page == Page.Race) { races++; if (dice.Next(3) != 0) Drive(app); } }
                    RacePhase now = app.Race != null ? app.Race.Sim.Phase : RacePhase.Countdown;
                    if (now != phase) { phase = now; if (phase == RacePhase.Finished) finishes++; }

                    // Drawing takes most of the time here, so only some frames are drawn, more of them where something changes.
                    if (n < 2 || clock.Elapsed.TotalSeconds > drawn + 5)
                    {
                        session.View.Draw(target, w, h, true);
                        P.Check("frame " + frames + ", " + where);
                        drawn = clock.Elapsed.TotalSeconds;
                        pictures++;
                    }
                }
                Console.WriteLine($"seed {seed}: {frames} frames ({frames / 3600.0:0.0} minutes of play), {taps} fingers, {races} races, {finishes} finishes, {sessions} starts, {pictures} pictures, no problem");
                Console.WriteLine("  " + string.Join(", ", visits.Select(v => v.Key + " " + v.Value)));
                return 0;
            }
            catch (Exception problem)
            {
                Console.WriteLine($"seed {seed}, frame {frames}: {problem}");
                foreach (string line in history) Console.WriteLine("  " + line);
                return 1;
            }
            finally { try { Directory.Delete(data, true); } catch (IOException) { } }
        }
    }
}
