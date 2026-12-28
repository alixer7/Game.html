using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Overcrest.Core;
using U = UnityEngine;
using UR = UnityEngine.Rendering;
using URP = UnityEngine.Rendering.Universal;

namespace Overcrest.Lab
{
    /// <summary>
    /// Runs the game's real Unity layer on the stand-in engine, touches the screen like a player would and draws what is in
    /// the scene afterwards: objects, materials, lights and settings come from the engine side, nothing from the core.
    /// </summary>
    public sealed class SceneView
    {
        readonly Rend _rend = new Rend(Shots.Root()) { OwnSky = false }; readonly Dictionary<U.Mesh, (GpuMesh mesh, int version)> _meshes = new Dictionary<U.Mesh, (GpuMesh, int)>(); readonly U.Camera _camera; readonly U.Light _sun;
        public Rend Rend => _rend; public int Objects;
        public SceneView() { _camera = U.Object.FindAnyObjectByType<U.Camera>(); _sun = U.Object.FindAnyObjectByType<U.Light>(); }

        static F4 F(U.Vector4 v) => new F4(v.x, v.y, v.z, v.w);
        static V3 V(U.Vector3 v) => new V3(v.x, v.y, v.z);
        static F4 Lin(U.Color c, float k) { var l = c.linear; return new F4(l.r * k, l.g * k, l.b * k, 1); }

        /// <summary>The formulas with which the pipeline turns its settings into shader inputs.</summary>
        EnvDef Environment()
        {
            F4 G(string n) => F(U.Shader.GlobalVectors[n]); var world = G("_OcWorld"); var sky = G("_OcSkyParams"); var e = new EnvDef { Fog = G("_OcFog"), FogTint = G("_OcFogTint"), FogSun = G("_OcFogSun"), AmbSky = G("_OcAmbSky"), AmbGround = G("_OcAmbGround"), Reflection = sky.y, Night = world.y, Wet = world.z, Snow = world.w };
            e.SunDir = -V(_sun.transform.rotation * U.Vector3.forward); e.Sun = Lin(_sun.color, _sun.intensity); e.Sky = U.Shader.GlobalTextures["_OcSky"].name.Substring("Reflection ".Length);
            if ((_sun.shadows == U.LightShadows.None) != (_sun.shadowStrength == 0) || (_sun.shadows == U.LightShadows.None) != (e.Night >= 0.5f)) throw new Exception("light shadows do not fit the time of day");
            var volumes = U.Object.Living.OfType<UR.Volume>().Where(v => v.gameObject.activeInHierarchy).ToArray(); if (volumes.Length != 1) throw new Exception(volumes.Length + " volumes in the scene");
            var p = volumes[0].sharedProfile; if (!p.TryGet(out URP.Bloom b) || !p.TryGet(out URP.ColorAdjustments c) || !p.TryGet(out URP.Vignette v2) || !p.TryGet(out URP.Tonemapping t) || t.mode.value != URP.TonemappingMode.Neutral) throw new Exception("grading is incomplete");
            e.BloomThreshold = U.Mathf.GammaToLinearSpace(b.threshold.value); e.BloomIntensity = b.intensity.value; e.BloomScatter = 0.05f + 0.9f * b.scatter.value; e.Exposure = U.Mathf.Pow(2, c.postExposure.value); e.Contrast = 1 + c.contrast.value / 100; e.Saturation = 1 + c.saturation.value / 100; e.Filter = Lin(c.colorFilter.value, 1); e.Vignette = v2.intensity.value * 1.5f;
            return e;
        }

        MaterialDef Convert(U.Material m)
        {
            var d = new MaterialDef(m.name, m.shader.name, m.Keywords.ToArray()); foreach (var v in m.Vectors) d.Vectors[v.Key] = F(v.Value); foreach (var f in m.Floats) d.Floats[f.Key] = f.Value; foreach (var t in m.Textures) d.Textures[t.Key] = t.Value.name; d.Queue = m.renderQueue;
            var p = _rend.Bank.Get(d.Shader, "UniversalForward", d.Keywords) ?? _rend.Bank.Get(d.Shader, "Default", d.Keywords); int queue = d.Queue >= 0 ? d.Queue : p.Queue; d.Transparent = queue > 2500; return d;
        }

        GpuMesh Upload(U.Mesh m)
        {
            if (_meshes.TryGetValue(m, out var old) && old.version == m.Version) return old.mesh; if (old.mesh != null) old.mesh.Dispose(); GpuMesh g;
            if (m.Vertices != null) g = GpuMesh.From(m); else
            {
                g = new GpuMesh(); g.Stream("positionOS", m.Points.Select(p => new F3(p.x, p.y, p.z)).ToArray(), 3); string[] names = { "uv", "aux", "tint" }; for (int i = 0; i < 3; i++) if (m.Channels[i] != null) g.Stream(names[i], m.Channels[i].Select(F).ToArray(), 4); g.Indices(m.Triangles);
            }
            g.Min = V(m.bounds.min); g.Max = V(m.bounds.max); _meshes[m] = (g, m.Version); return g;
        }

        public void Save(string path)
        {
            var env = Environment(); _rend.Environment(env, U.Shader.GlobalVectors["_OcSkyParams"].w > 0); _rend.Time = U.Shader.GlobalVectors["_OcWorld"].x; foreach (var v in U.Shader.GlobalVectors) _rend.Glob[v.Key] = new[] { v.Value.x, v.Value.y, v.Value.z, v.Value.w }; _rend.GlowPixels(U.Shader.GlobalTextures.TryGetValue("_OcGlowMap", out var lanterns) ? (lanterns as U.Texture2D)?.Data : null);
            var materials = new Dictionary<U.Material, MaterialDef>(); var list = new List<Draw>(); Objects = 0; var ranges = _camera.layerCullDistances;
            foreach (var r in U.Object.Living.OfType<U.MeshRenderer>().ToArray())
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue; var mesh = r.gameObject.GetComponent<U.MeshFilter>().sharedMesh; if (mesh == null || r.sharedMaterial == null) throw new Exception("renderer '" + r.gameObject.name + "' has no mesh or material");
                if (!materials.TryGetValue(r.sharedMaterial, out var mat)) materials[r.sharedMaterial] = mat = Convert(r.sharedMaterial); Objects++; if (mesh.Vertices != null && mesh.SubMesh.indexCount == 0) continue;
                var t = r.transform; var q = t.rotation; bool still = q.x == 0 && q.y == 0 && q.z == 0 && t.position.sqrMagnitude == 0; bool everywhere = mesh.bounds.extents.x > 10000; float range = ranges[r.gameObject.layer];
                bool casts = r.shadowCastingMode != UR.ShadowCastingMode.Off; var own = mat; if (casts != (mat.CastShadows && !mat.Transparent)) { own = (MaterialDef)Clone(mat); own.CastShadows = casts; }
                list.Add(new Draw { Mesh = Upload(mesh), Mat = own, World = still || everywhere, Pose = new Pose(V(t.position), new Qd(q.x, q.y, q.z, q.w)), Range = range > 0 ? range : 1e9f, Shade = r.shadowCastingMode == UR.ShadowCastingMode.ShadowsOnly ? Shade.Only : Shade.Both });
            }
            int w = U.Screen.width, h = U.Screen.height; List<Draw> over = null; var sheet = U.Object.FindAnyObjectByType<U.CanvasRenderer>();
            if (sheet != null && sheet.Mesh != null && sheet.gameObject.activeInHierarchy)
            {
                var rect = (U.RectTransform)sheet.transform; var canvas = U.Object.FindAnyObjectByType<U.Canvas>(); if (canvas.renderMode != U.RenderMode.ScreenSpaceOverlay || (canvas.additionalShaderChannels & (U.AdditionalCanvasShaderChannels.TexCoord1 | U.AdditionalCanvasShaderChannels.TexCoord2)) != (U.AdditionalCanvasShaderChannels.TexCoord1 | U.AdditionalCanvasShaderChannels.TexCoord2)) throw new Exception("canvas settings");
                double x = rect.anchorMin.x * w + rect.anchoredPosition.x, y = rect.anchorMin.y * h + rect.anchoredPosition.y; over = new List<Draw> { new Draw { Mesh = Upload(sheet.Mesh), Mat = Convert(sheet.Material), World = false, Scale = rect.localScale.x, Pose = new Pose(new V3(x, y, 0), Qd.Identity) } };
                _rend.OverlayMatrix = new M4 { E = new double[] { 2.0 / w, 0, 0, -1, 0, 2.0 / h, 0, -1, 0, 0, 1, 0, 0, 0, 0, 1 } };
            }
            var c = _camera.transform; var cq = c.rotation; _rend.Save(path, new Cam { Pose = new Pose(V(c.position), new Qd(cq.x, cq.y, cq.z, cq.w)), Fov = _camera.fieldOfView, Near = _camera.nearClipPlane, Far = _camera.farClipPlane }, list, w, h, over);
            foreach (var dead in _meshes.Keys.Where(m => m == null).ToArray()) { _meshes[dead].mesh.Dispose(); _meshes.Remove(dead); }
        }

        static object Clone(MaterialDef m) { var d = new MaterialDef(m.Name, m.Shader, m.Keywords) { CastShadows = m.CastShadows, Transparent = m.Transparent, Queue = m.Queue }; foreach (var v in m.Vectors) d.Vectors[v.Key] = v.Value; foreach (var f in m.Floats) d.Floats[f.Key] = f.Value; foreach (var t in m.Textures) d.Textures[t.Key] = t.Value; return d; }
    }

    public static class StageRun
    {
        static readonly List<string> Shot = new List<string>(); static Stopwatch _clock = Stopwatch.StartNew();
        static void Frames(int n) { for (int i = 0; i < n; i++) { U.SceneLoop.Frame(1 / 60f); for (int j = U.Input.Touches.Count - 1; j >= 0; j--) { var t = U.Input.Touches[j]; if (t.phase == U.TouchPhase.Ended) U.Input.Touches.RemoveAt(j); else { t.phase = U.TouchPhase.Stationary; U.Input.Touches[j] = t; } } } }
        static void Tap(double x, double y) { double k = U.Screen.height / 1080.0; var t = new U.Touch { fingerId = 7, position = new U.Vector2((float)(x * k), (float)(U.Screen.height - y * k)), phase = U.TouchPhase.Began }; U.Input.Touches.Add(t); Frames(2); t.phase = U.TouchPhase.Ended; U.Input.Touches[U.Input.Touches.Count - 1] = t; Frames(1); }
        static void Until(Stage s, Func<App, bool> done, string what) { var limit = Stopwatch.StartNew(); while (!done(Backstage.AppOf(s))) { Frames(1); if (limit.Elapsed.TotalSeconds > 60) throw new Exception("gave up waiting for " + what); System.Threading.Thread.Sleep(1); } }
        static void Report(string what) { Console.WriteLine($"{_clock.Elapsed.TotalSeconds,6:0.0} s  {what}"); }
        static int Count<T>() where T : U.Object => U.Object.Living.OfType<T>().Count();

        /// <summary>stage out.png [WxH] : editor preview, start of the game, a race, another track, end; reports problems and leftovers.</summary>
        public static int Run(string[] a)
        {
            var wh = (a.Length > 1 ? a[1] : "1600x720").Split('x').Select(int.Parse).ToArray(); string data = Path.Combine(Path.GetTempPath(), "overcrest-stage-" + Environment.ProcessId); Directory.CreateDirectory(data); int bad = 0; void Fail(string m) { Console.WriteLine("PROBLEM " + m); bad++; }
            void Take(SceneView v, string name) { string f = a[0].Replace(".png", "_" + name + ".png"); v.Save(f); Shot.Add(f); Report($"{name}: {v.Objects} objects, {v.Rend.Calls} draw calls, {v.Rend.Triangles} triangles"); }
            U.Application.ProjectPath = Shots.Root(); U.Application.persistentDataPath = data; U.Screen.width = wh[0]; U.Screen.height = wh[1]; U.Screen.safeArea = new U.Rect(wh[1] * 0.075f, 0, wh[0] - wh[1] * 0.15f, wh[1]);
            try
            {
                // the editor, not playing
                U.Application.isEditor = true; U.Application.isPlaying = false; U.Application.isMobilePlatform = false; for (int i = 0; i < 4; i++) U.QualitySettings.Pipelines[i] = new URP.UniversalRenderPipelineAsset { name = "Pipeline " + i };
                var stage = Backstage.OpenScene("first-light"); int before = U.Object.Living.Count(); var view = new SceneView(); void Preview(string id) { Backstage.Choose(stage, id); var limit = Stopwatch.StartNew(); while (!Backstage.StepPreview(stage)) { if (limit.Elapsed.TotalSeconds > 60) throw new Exception("the preview never finished"); System.Threading.Thread.Sleep(1); } }
                Preview("first-light"); Take(view, "preview"); foreach (var o in U.Object.Living.Where(o => o is U.GameObject || o is U.Mesh || o is U.Material)) if (o.name != "Main Camera" && o.name != "Sun" && o.name != "Stage" && o.hideFlags != U.HideFlags.DontSave) { Fail("the preview leaves '" + o.name + "' (" + o.GetType().Name + ") in the scene file"); break; }
                Preview("neon-tide"); Take(view, "preview2"); int meshes = Count<U.Mesh>(); Preview("first-light"); Preview("neon-tide"); if (Count<U.Mesh>() != meshes) Fail($"previews leak meshes: {meshes} then {Count<U.Mesh>()}");

                // pressing Play destroys the preview and starts the game
                stage.gameObject.SetActive(false); if (Count<U.MeshRenderer>() != 0) Fail(Count<U.MeshRenderer>() + " renderers survive the end of the preview"); Report("preview closed");
                U.Application.isPlaying = true; U.Application.isEditor = false; U.Application.isMobilePlatform = true; stage.gameObject.SetActive(true); Until(stage, x => x.Track != null && !x.Loading, "the first track"); Frames(60); Take(view, "home");
                var app = Backstage.AppOf(stage); foreach (var face in ((U.Cubemap)U.Shader.GlobalTextures["_OcSky"]).Faces) if (face == null) Fail("reflection is incomplete"); Report($"quality {U.QualitySettings.GetQualityLevel()}, target {U.Application.targetFrameRate} fps, detail range {U.Object.FindAnyObjectByType<U.Camera>().layerCullDistances[8]} m");

                app.Go(Page.Race); Frames(1); var line = Best.Load(app.Track.Data, app.Track.Info.Id, 0, out double _); var bot = new Driver(line); app.Race.Pilot = s => { if (s.Phase != RacePhase.Countdown) return bot.Drive(s.Car.S); bot.Reset(); return new VehicleInput(0, true, false); }; while (app.Race.Clock < 9.2) Frames(1); Take(view, "race"); if (U.Screen.sleepTimeout != -1) Fail("the display may switch off during a race");
                while (app.Race.Sim.Phase != RacePhase.Finished) Frames(1); Frames(150); Take(view, "finish"); if (!app.Results) Fail("no results after the finish");

                app.Go(Page.Home); Frames(30); app.Select("whiteout"); int waited = 0; while (app.Loading || app.Track.Info.Id != "whiteout") { Frames(1); waited++; System.Threading.Thread.Sleep(16); } Frames(60); Report($"changed the track in {waited} frames"); Take(view, "whiteout"); int renderers = Count<U.MeshRenderer>(), all = Count<U.Mesh>();
                app.Select("first-light"); while (app.Loading) { Frames(1); System.Threading.Thread.Sleep(5); } Frames(5); app.Select("whiteout"); while (app.Loading) { Frames(1); System.Threading.Thread.Sleep(5); } Frames(5); if (Count<U.MeshRenderer>() != renderers || Count<U.Mesh>() != all) Fail($"changing tracks leaks: {renderers}/{all} then {Count<U.MeshRenderer>()}/{Count<U.Mesh>()}");

                // leaving the app in the middle of a race
                app.Go(Page.Race); Frames(200); U.SceneLoop.Send("OnApplicationPause", true); if (!app.Paused) Fail("the race goes on while the app is in the background"); Frames(1); Take(view, "paused"); if (!File.Exists(Path.Combine(data, "Profile", "profile.txt")) && Directory.GetFiles(Path.Combine(data, "Profile")).Length == 0) Fail("nothing was saved"); Report("saved: " + string.Join(", ", Directory.GetFiles(Path.Combine(data, "Profile")).Select(Path.GetFileName)));
                stage.gameObject.SetActive(false); U.Object.DestroyDoomed(); int left = Count<U.MeshRenderer>() + Count<U.Mesh>() + Count<U.Material>(); if (left != 0) Fail(left + " objects left after the end"); U.Application.isPlaying = false;
            }
            finally { Directory.Delete(data, true); }
            foreach (string p in U.Debug.Problems.Distinct()) Fail(p); Shots.Sheet(a[0], 2, Shot.ToArray(), 960); Report(bad == 0 ? "the Unity layer works" : bad + " problems"); return bad == 0 ? 0 : 1;
        }
    }
}
