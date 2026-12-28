using System;
using System.Collections.Generic;
using System.Diagnostics;
using Overcrest.Core;
using static Overcrest.Phone.Gles;

namespace Overcrest.Phone
{
    /// <summary>
    /// Shows what the public state of the <see cref="App"/> describes: the track, both cars, effects and the interface. It is
    /// the counterpart of the Unity layer and decides nothing about the game.
    /// </summary>
    public sealed unsafe class GameView
    {
        private const double OpeningBudget = 60, RunningBudget = 4;

        private static readonly int[] Lines = { 720, 900, 1080, 1440 };
        private static readonly Detail[] Details =
        {
            new Detail { Samples = 2, ShadowSize = 768, FeatureRange = 130, Anisotropy = 2 },
            new Detail { Samples = 2, ShadowSize = 1024, FeatureRange = 190, Anisotropy = 4 },
            new Detail { Samples = 4, ShadowSize = 1536, FeatureRange = 260, Anisotropy = 4 },
            new Detail { Samples = 4, ShadowSize = 2048, FeatureRange = 340, Anisotropy = 8 }
        };

        private sealed class MovingPart { public Node Node; public Func<double, Pose> At; }

        /// <summary>Everything that comes and goes with a track.</summary>
        private sealed class Scene
        {
            public LoadedTrack Track;
            public IEnumerator<bool> Steps;
            public readonly List<Item> Items = new List<Item>();
            public readonly List<MovingPart> Moving = new List<MovingPart>();
            public readonly Dictionary<Mat, Material> Materials = new Dictionary<Mat, Material>();
        }

        private readonly App _app;
        private readonly Renderer _renderer;
        private readonly CarPainter _player, _rival;
        private readonly Item _marks, _sheet;
        private readonly int[] _sheetBuffers = new int[4];
        private readonly CarView _warmUp = new CarView { Visible = true, IsGhost = true, Fade = 0 };

        private Item _air;
        private int _airQuads;
        private Scene _scene, _next;
        private Skids _shownMarks;
        private bool _warm;
        private int _level, _automatic;
        private double _share = 1, _time;
        private int _frames, _slow;

        public GameView(App app, IFiles files)
        {
            _app = app;
            _automatic = Guess(Gles.Text(0x1F01));
            _level = Level();
            _renderer = new Renderer(files, Details[_level]);
            CarMesh[] car = CarMesh.Load(files.Read("Models/Car.bytes"));
            _player = new CarPainter(_renderer, car[0], false);
            _rival = new CarPainter(_renderer, car[1], true);
            _marks = Quads(Skids.Max, CarLook.MarkMaterial());
            _sheet = Sheet();
            _renderer.Items.Add(_marks);
        }

        public string Description { get { return _renderer.Description + ", level " + _level + ", " + _renderer.Programs.Compiled + " programs compiled, " + _renderer.Programs.Cached + " from the cache"; } }
        internal Renderer Renderer { get { return _renderer; } }
        public int Calls { get { return _renderer.Calls; } }
        public int Triangles { get { return _renderer.Triangles; } }
        public bool Ready { get { return _scene != null; } }

        // ---------------------------------------------------------------- how much picture

        private int Level() { return Math.Max(0, Math.Min(Details.Length - 1, _app.Profile.Set.Quality >= 0 ? _app.Profile.Set.Quality : _automatic)); }

        /// <summary>Call when the player has changed a setting.</summary>
        public void ApplySettings()
        {
            int level = Level();
            if (level == _level) return;
            _level = level;
            _renderer.Detail = Details[level];
            foreach (Scene s in new[] { _scene, _next }) if (s != null) foreach (Item i in s.Items) if (i.Range < float.MaxValue) i.Range = Details[level].FeatureRange;
        }

        /// <summary>Gives way if the device cannot keep up, but only while nobody is driving.</summary>
        public void Watch(double seconds, bool driving, double target)
        {
            if (_app.Profile.Set.Quality >= 0) return;
            if (driving)
            {
                _time += seconds;
                if (++_frames < 180) return;
                _slow = _time / _frames > 1.15 * target ? _slow + 1 : 0;
                _time = _frames = 0;
                return;
            }
            _time = _frames = 0;
            if (_slow < 2) return;
            _slow = 0;
            if (_share * 0.85 >= 0.7) _share *= 0.85;
            else if (_automatic > 0) { _automatic--; _share = 1; }
            ApplySettings();
        }

        internal static int Guess(string chip)
        {
            int number = 0;
            for (int i = 0; i < chip.Length; i++)
            {
                if (chip[i] < '0' || chip[i] > '9') { if (number > 0) break; continue; }
                number = number * 10 + (chip[i] - '0');
            }
            if (chip.Contains("Adreno")) return number >= 730 ? 2 : number >= 640 ? 1 : 0;
            if (chip.Contains("Immortalis")) return 2;
            if (chip.Contains("Mali")) return number >= 710 ? 2 : number >= 610 || number >= 76 && number <= 78 ? 1 : 0;
            if (chip.Contains("Xclipse")) return number >= 900 ? 2 : 1;
            return chip.Contains("PowerVR") ? 0 : 1;
        }

        // ---------------------------------------------------------------- tracks

        /// <summary>Brings the scene in line with the game. A new track is uploaded in small steps, so menus keep moving.</summary>
        public void Update()
        {
            if (_app.Pending != null) Prepare(_app.Track == null ? OpeningBudget : RunningBudget);
            if (_app.Track == null || _scene == null) return;

            foreach (MovingPart m in _scene.Moving) Place(m.Node, m.At(_app.SceneTime));
            _player.Show(_app.Player, _scene.Track.Theme);
            if (_warm) _rival.Show(_app.Rival, _scene.Track.Theme);
            else
            {
                // An invisible ghost in the first frame makes the driver prepare everything before the race.
                _warmUp.Body = _app.Player.Body;
                for (int i = 0; i < 4; i++) _warmUp.Wheels[i] = _app.Player.Wheels[i];
                _rival.Show(_warmUp, _scene.Track.Theme);
                _warm = true;
            }
            ShowAir(_app.Fx);
            ShowMarks(_app.Marks);
        }

        private void Prepare(double milliseconds)
        {
            if (_next != null && _next.Track != _app.Pending) { Drop(_next); _next = null; }
            if (_next == null)
            {
                _next = new Scene { Track = _app.Pending };
                _next.Steps = Build(_next).GetEnumerator();
            }
            var clock = Stopwatch.StartNew();
            while (_next.Steps.MoveNext()) if (clock.Elapsed.TotalMilliseconds >= milliseconds) return;

            Scene old = _scene;
            _scene = _next;
            _next = null;
            if (old != null) Drop(old);
            foreach (Item i in _scene.Items) _renderer.Items.Add(i);
            _renderer.Environment(_scene.Track.Theme, _scene.Track.Baked);
            _renderer.Glow(_scene.Track.Data.Glow);
            _warm = false;
            _app.Adopt();

            var used = new HashSet<int>();
            _player.Show(_app.Player, _scene.Track.Theme);
            _renderer.Collect(used);
            foreach (Material m in _sheetMaterials) foreach (int[] ids in m.Textures.Values) used.UnionWith(ids);
            _renderer.Textures.Trim(used);
            GC.Collect();
        }

        private readonly List<Material> _sheetMaterials = new List<Material>();

        private IEnumerable<bool> Build(Scene s)
        {
            int levels;
            _renderer.Textures.Sky(s.Track.Theme.Env.Sky, out levels);
            _renderer.Textures.Find(s.Track.Theme.Env.Sky);
            yield return true;
            foreach (PackedMesh mesh in s.Track.Meshes)
            {
                if (!s.Materials.ContainsKey(mesh.Material)) { Find(s, mesh.Material); yield return true; }
                Add(s, mesh, _renderer.Origin);
                yield return true;
            }
            foreach (MovingMesh moving in s.Track.Moving)
            {
                Node node = _renderer.NewNode();
                foreach (PackedMesh mesh in moving.Meshes) Add(s, mesh, node);
                Place(node, moving.At(0));
                s.Moving.Add(new MovingPart { Node = node, At = moving.At });
                yield return true;
            }

            // The graphics memory has its own copies now.
            s.Track.Meshes = null;
            s.Track.Moving = null;
        }

        private Material Find(Scene s, Mat id)
        {
            if (!s.Materials.TryGetValue(id, out Material m)) s.Materials[id] = m = _renderer.Create(s.Track.Theme.Material(id));
            return m;
        }

        private void Add(Scene s, PackedMesh mesh, Node node)
        {
            Material material = Find(s, mesh.Material);
            s.Items.Add(new Item { Mesh = _renderer.Upload(mesh), Material = material, Node = node, Casts = material.Caster != null && mesh.Shade != Shade.None, Seen = mesh.Shade != Shade.Only, Range = mesh.Detail ? Details[_level].FeatureRange : float.MaxValue });
        }

        private void Drop(Scene s)
        {
            var gone = new HashSet<Item>(s.Items);
            _renderer.Items.RemoveAll(gone.Contains);
            foreach (Item i in s.Items) Renderer.Delete(i.Mesh);
            foreach (MovingPart m in s.Moving) DeleteBuffer(m.Node.Buffer);
            foreach (Material m in s.Materials.Values) DeleteBuffer(m.Buffer);
        }

        internal static void Place(Node n, in Pose p) { n.Pose = p; n.Dirty = true; }

        // ---------------------------------------------------------------- effects

        private Item Quads(int quads, MaterialDef def)
        {
            var m = new Mesh { Array = VertexArray(), Vertices = Buffer(), Indices = Buffer(), Extent = new F3(1e9f, 1e9f, 1e9f) };
            int[] pattern = FxMesh.Indices(quads);
            var ix = new ushort[pattern.Length];
            for (int i = 0; i < ix.Length; i++) ix[i] = checked((ushort)pattern[i]);
            glBindVertexArray(m.Array);
            Upload(ArrayBuffer, m.Vertices, null, quads * 4 * 36, Dynamic);
            fixed (ushort* p = ix) Upload(IndexBuffer, m.Indices, p, ix.Length * 2, Static);
            Renderer.Attribute("positionOS", 3, Float, false, 36, 0);
            Renderer.Attribute("uv", 2, Float, false, 36, 12);
            Renderer.Attribute("tint", 4, Float, false, 36, 20);
            glBindVertexArray(0);
            return new Item { Mesh = m, Material = _renderer.Create(def), Node = _renderer.Origin };
        }

        private void ShowAir(FxMesh source)
        {
            if (_air == null || _airQuads != source.Max)
            {
                if (_air != null) { _renderer.Items.Remove(_air); Renderer.Delete(_air.Mesh); }
                _airQuads = source.Max;
                _air = Quads(source.Max, CarLook.FxMaterial());
                _renderer.Items.Add(_air);
            }
            _air.Mesh.Count = source.Quads * 6;
            if (source.Quads == 0) return;
            fixed (FxVertex* v = source.V) Upload(ArrayBuffer, _air.Mesh.Vertices, v, source.Quads * 4 * 36, Stream);
        }

        /// <summary>Marks stay where they are, so only the new ones are sent.</summary>
        private void ShowMarks(Skids source)
        {
            _marks.Mesh.Count = Skids.Max * 6;
            int from = source.DirtyFrom, to = source.DirtyTo;
            if (source != _shownMarks) { _shownMarks = source; from = 0; to = Skids.Max; }
            if (from >= 0 && to > from)
            {
                glBindBuffer(ArrayBuffer, _marks.Mesh.Vertices);
                fixed (FxVertex* v = source.Mesh.V) glBufferSubData(ArrayBuffer, (IntPtr)(from * 4 * 36), (IntPtr)((to - from) * 4 * 36), v + from * 4);
            }
            source.DirtyFrom = -1;
            source.DirtyTo = 0;
        }

        // ---------------------------------------------------------------- interface

        private Item Sheet()
        {
            var m = new Mesh { Array = VertexArray(), Indices = Buffer(), IndexType = UInt };
            string[] names = { "positionOS", "uv", "aux", "tint" };
            glBindVertexArray(m.Array);
            glBindBuffer(IndexBuffer, m.Indices);
            for (int i = 0; i < 4; i++)
            {
                _sheetBuffers[i] = Buffer();
                glBindBuffer(ArrayBuffer, _sheetBuffers[i]);
                Renderer.Attribute(names[i], i == 0 ? 3 : 4, Float, false, 0, 0);
            }
            glBindVertexArray(0);
            Material material = _renderer.Create(new MaterialDef("Interface", "Overcrest/Ui").Tex("_MainTex", "Font").Set("_Params", 1024, 0, 1, 0));
            _sheetMaterials.Add(material);
            return new Item { Mesh = m, Material = material, Node = _renderer.Origin };
        }

        private void ShowSheet(UiMesh source)
        {
            int n = source.Verts;
            _sheet.Mesh.Count = source.Count;
            fixed (F3* p = source.Pos) Upload(ArrayBuffer, _sheetBuffers[0], p, n * 12, Stream);
            fixed (F4* p = source.A) Upload(ArrayBuffer, _sheetBuffers[1], p, n * 16, Stream);
            fixed (F4* p = source.B) Upload(ArrayBuffer, _sheetBuffers[2], p, n * 16, Stream);
            fixed (F4* p = source.C) Upload(ArrayBuffer, _sheetBuffers[3], p, n * 16, Stream);
            glBindVertexArray(_sheet.Mesh.Array);
            fixed (int* p = source.Idx) Upload(IndexBuffer, _sheet.Mesh.Indices, p, source.Count * 4, Stream);
        }

        // ---------------------------------------------------------------- a frame

        private int _final, _finalTexture, _finalW, _finalH;

        /// <summary>Draws the game. If the target cannot store sRGB, the picture is made in a texture first and encoded on the way.</summary>
        public void Draw(int target, int w, int h, bool srgb)
        {
            int surface = srgb ? target : Intermediate(w, h);
            if (_scene != null)
            {
                double scale = Math.Min(1, Lines[_level] / (double)h) * _app.Profile.Set.Scale * (_app.Profile.Set.Quality >= 0 ? 1 : _share);
                scale = Math.Max(0.3, Math.Min(1, scale));
                for (int i = 0; i < Headlights.Names.Length; i++) _renderer.Set(Headlights.Names[i], _app.Lamps[i]);
                _renderer.Draw(_app.Camera, _app.Fov, _app.Time, Math.Max(16, (int)(w * scale) & ~1), Math.Max(16, (int)(h * scale) & ~1), surface, w, h);
            }
            else
            {
                glBindFramebuffer(Framebuffer, surface);
                glClearColor(0.0033f, 0.0075f, 0.0165f, 1);
                glClear(ColourBit);
            }
            if (_app.Ui.Mesh.Verts > 0)
            {
                ShowSheet(_app.Ui.Mesh);
                _renderer.Overlay(_sheet, _app.Ui.W, _app.Ui.H, surface, w, h);
            }
            if (!srgb) _renderer.Encode(_finalTexture, target, w, h);
        }

        private int Intermediate(int w, int h)
        {
            if (_final != 0 && w == _finalW && h == _finalH) return _final;
            DeleteFrame(_final);
            DeleteTexture(_finalTexture);
            _finalW = w;
            _finalH = h;
            _finalTexture = Texture();
            glBindTexture(Texture2D, _finalTexture);
            glTexImage2D(Texture2D, 0, Srgb8Alpha8, w, h, 0, Rgba, UByte, null);
            glTexParameteri(Texture2D, 0x2801, 0x2600);
            glTexParameteri(Texture2D, 0x2800, 0x2600);
            _final = Frame();
            glBindFramebuffer(Framebuffer, _final);
            glFramebufferTexture2D(Framebuffer, Colour0, Texture2D, _finalTexture, 0);
            return _final;
        }
    }

    /// <summary>One car on screen, solid or as a ghost: a body, four wheels and four hubs.</summary>
    internal sealed class CarPainter
    {
        private readonly Renderer _renderer;
        private readonly bool _ghost;
        private readonly Node[] _nodes = new Node[9];
        private readonly Dictionary<Mat, Material> _materials = new Dictionary<Mat, Material>();
        private int _look = -1;
        private Theme _theme;

        public CarPainter(Renderer renderer, CarMesh mesh, bool ghost)
        {
            _renderer = renderer;
            _ghost = ghost;
            Restyle(0, Theme.Get(0));
            for (int i = 0; i < _nodes.Length; i++)
            {
                if (ghost && i > 4) break;
                bool front = i == 1 || i == 2 || i == 5 || i == 6;
                MeshSet set = i == 0 ? mesh.Body : i < 5 ? (front ? mesh.WheelF : mesh.WheelR) : front ? mesh.HubF : mesh.HubR;
                Node node = _nodes[i] = renderer.NewNode();
                node.Visible = false;
                foreach (PackedMesh part in MeshPacker.Pack(set, whole: true))
                {
                    if (ghost && part.Material == Mat.CarDecal) continue;
                    bool shadow = !ghost && part.Material != Mat.CarDecal && part.Material != Mat.CarLight;
                    Material material = _materials[ghost ? Mat.CarPaint : part.Material];
                    renderer.Items.Add(new Item { Mesh = renderer.Upload(part), Material = material, Node = node, Casts = shadow && material.Caster != null, Close = true });
                }
            }
        }

        public void Show(CarView view, Theme theme)
        {
            foreach (Node n in _nodes) if (n != null) n.Visible = view.Visible;
            if (!view.Visible) return;
            if (view.Look != _look || theme != _theme) Restyle(view.Look, theme);
            GameView.Place(_nodes[0], view.Body);
            for (int i = 0; i < 4; i++)
            {
                GameView.Place(_nodes[1 + i], view.Wheels[i]);
                if (_nodes[5 + i] != null) GameView.Place(_nodes[5 + i], view.Hubs[i]);
            }
            CarLook look = CarLook.All[_look];
            foreach (Material m in _materials.Values)
            {
                if (_ghost) { Renderer.Set(m, "_Ghost", new F4(view.Fade, 0, 0, 0)); continue; }
                Renderer.Set(m, "_Lights", new F4(1, 1, view.Brake, view.Jet * view.JetColour));
                Renderer.Set(m, "_Look", new F4(look.Flake, 0.45f, look.Number, view.Heat));
                Renderer.Set(m, "_AmbSky", view.AmbSky);
                Renderer.Set(m, "_AmbGround", view.AmbGround);
            }
        }

        private void Restyle(int look, Theme theme)
        {
            _look = look;
            _theme = theme;
            CarLook paint = CarLook.All[look];
            if (_ghost) { Apply(Mat.CarPaint, paint.GhostMaterial()); return; }
            foreach (KeyValuePair<Mat, MaterialDef> part in paint.Materials(theme.Env)) Apply(part.Key, part.Value);
        }

        private void Apply(Mat id, MaterialDef def)
        {
            if (_materials.TryGetValue(id, out Material m)) _renderer.Fill(m, def);
            else _materials[id] = _renderer.Create(def);
        }
    }
}
