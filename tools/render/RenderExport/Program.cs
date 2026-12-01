// Screenshot exporter: plays a match with the ported Core and writes what the original renderer would draw at some
// steps, for tools/render/viewer.html (three.js):
//   static.json + static.bin : stadium, pitch and goals (world space, original axes: z up), materials
//   pitch_0N.png             : the procedural pitch textures (Core/Presentation/ProceduralPitch)
//   frame_<step>.json/.bin   : camera (Match::GetCamera), sun, skinned bodies of all players and officials
//                              (HumanoidBase::UpdateFullbodyModel, the original CPU skinning), hair, ball, score/clock
// Texture names are file names (as the original's resource manager uses them); render.sh converts the data's images
// to PNG next to the output.
//
// usage: RenderExport <data dir> <out dir> <team1> <team2> <seed> <human side -1|0|1> <step>[,<step>...] [mobile]
//   mobile: the modern gameplay profile, a showcase stick (any angle, analog) and the control overlay state per frame
//           (controlled player, stick, power bar) for the viewer's phone preview; prints steps with a charging bar.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using GameplayFootball;
using GameplayFootball.Blunted;
using GameplayFootball.Tests;
using BVector3 = GameplayFootball.Blunted.Vector3;
using BQuaternion = GameplayFootball.Blunted.Quaternion;

/// <summary>Mobile preview: an analog stick sweeping smoothly through the angles towards the opponent goal, sprint
/// on and off, pass / shot buttons held long enough to see the power bar, taps to restart set pieces.</summary>
sealed class ShowcaseHIDevice : IHIDevice
{
    int step;
    readonly bool[] state = new bool[(int)e_ButtonFunction.e_ButtonFunction_Size];
    readonly bool[] previous = new bool[(int)e_ButtonFunction.e_ButtonFunction_Size];
    BVector3 direction;
    public Func<bool> inSetPiece = () => false;
    public float attackDirection = 1; // +1: the opponent goal is at +x

    public ShowcaseHIDevice() { deviceType = e_HIDeviceType.e_HIDeviceType_Gamepad; identifier = "showcase"; }
    public BVector3 Stick => direction;

    public override void LoadConfig() { }
    public override void SaveConfig() { }
    public override void Process()
    {
        step++;
        for (int i = 0; i < state.Length; i++) previous[i] = state[i];
        Array.Clear(state, 0, state.Length);
        if (inSetPiece())
        {
            direction = new BVector3(0);
            state[(int)e_ButtonFunction.e_ButtonFunction_ShortPass] = step % 60 < 8;
            return;
        }
        double angle = (attackDirection > 0 ? 0 : Math.PI) + 1.2 * Math.Sin(step / 130.0) + 0.35 * Math.Sin(step / 47.0);
        float deflection = 0.75f + 0.2f * (float)Math.Sin(step / 90.0);
        direction = new BVector3((float)Math.Cos(angle), (float)Math.Sin(angle), 0) * deflection;
        state[(int)e_ButtonFunction.e_ButtonFunction_Sprint] = (step / 400) % 2 == 1;
        state[(int)e_ButtonFunction.e_ButtonFunction_ShortPass] = step % 350 >= 280;           // 0.7 s holds: the bar fills
        state[(int)e_ButtonFunction.e_ButtonFunction_Shot] = step % 1300 >= 1230 && step % 350 < 280;
    }
    public override bool GetButton(e_ButtonFunction b) { return state[(int)b]; }
    public override float GetButtonValue(e_ButtonFunction b) { return state[(int)b] ? 1.0f : 0.0f; }
    public override void SetButton(e_ButtonFunction b, bool s) { state[(int)b] = s; }
    public override bool GetPreviousButtonState(e_ButtonFunction b) { return previous[(int)b]; }
    public override BVector3 GetDirection() { return direction; }
}

static class Program
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    sealed class BinWriter
    {
        readonly MemoryStream ms = new MemoryStream();
        public int Offset => (int)ms.Length;
        public int AddFloats(List<float> values)
        {
            int offset = Offset;
            var buf = new byte[values.Count * 4];
            for (int i = 0; i < values.Count; i++) BitConverter.TryWriteBytes(new Span<byte>(buf, i * 4, 4), values[i]);
            ms.Write(buf, 0, buf.Length);
            return offset;
        }
        public int AddInts(List<int> values)
        {
            int offset = Offset;
            var buf = new byte[values.Count * 4];
            for (int i = 0; i < values.Count; i++) BitConverter.TryWriteBytes(new Span<byte>(buf, i * 4, 4), values[i]);
            ms.Write(buf, 0, buf.Length);
            return offset;
        }
        public void Save(string path) { File.WriteAllBytes(path, ms.ToArray()); }
    }

    static string F(float f) { return f.ToString("R", Inv); }
    static string V(BVector3 v) { return "[" + F(v.x) + "," + F(v.y) + "," + F(v.z) + "]"; }
    static string Q(BQuaternion q) { return "[" + F(q.x) + "," + F(q.y) + "," + F(q.z) + "," + F(q.w) + "]"; }
    static string S(string s) { return "\"" + (s ?? "").Replace("\\", "/").Replace("\"", "'") + "\""; }

    /// <summary>Writes one GeometryData (all its triangle meshes) transformed to world space.</summary>
    static void WriteGeometry(StringBuilder json, BinWriter bin, GeometryData data, BQuaternion rotation, BVector3 position, BVector3 scale,
                              Func<GameplayFootball.Blunted.Material, string> textureOverride, string name)
    {
        List<MaterializedTriangleMesh> meshes = data.GetTriangleMeshesRef();
        for (int mi = 0; mi < meshes.Count; mi++)
        {
            MaterializedTriangleMesh m = meshes[mi];
            int block = m.verticesDataSize / GeometryData.TriangleMeshElementCount;
            int vertexCount = block / 3;
            var pos = new List<float>(vertexCount * 3);
            var nrm = new List<float>(vertexCount * 3);
            var uv = new List<float>(vertexCount * 2);
            for (int v = 0; v < vertexCount; v++)
            {
                int o = v * 3;
                BVector3 p = new BVector3(m.vertices[o] * scale.x, m.vertices[o + 1] * scale.y, m.vertices[o + 2] * scale.z);
                p = rotation * p + position;
                BVector3 n = rotation * new BVector3(m.vertices[o + block], m.vertices[o + block + 1], m.vertices[o + block + 2]);
                pos.Add(p.x); pos.Add(p.y); pos.Add(p.z);
                nrm.Add(n.x); nrm.Add(n.y); nrm.Add(n.z);
                uv.Add(m.vertices[o + block * 2]); uv.Add(-m.vertices[o + block * 2 + 1]);
            }
            var idx = new List<int>();
            if (m.indices.Length > 0) idx.AddRange(m.indices); else for (int i = 0; i < vertexCount; i++) idx.Add(i);

            string tex = textureOverride != null ? textureOverride(m.material) : null;
            if (tex == null && m.material != null && m.material.diffuseTexture != null) tex = StringUtils.get_file_name(m.material.diffuseTexture);
            float shininess = m.material != null ? m.material.shininess : 0;
            float specular = m.material != null ? m.material.specular_amount : 0;
            BVector3 selfIllum = m.material != null ? m.material.self_illumination : new BVector3(0);
            if (json.Length > 0 && json[json.Length - 1] == '}') json.Append(",\n");
            json.Append("{\"name\":").Append(S(name + "#" + mi))
                .Append(",\"pos\":[").Append(bin.AddFloats(pos)).Append(',').Append(pos.Count).Append(']')
                .Append(",\"nrm\":[").Append(bin.AddFloats(nrm)).Append(',').Append(nrm.Count).Append(']')
                .Append(",\"uv\":[").Append(bin.AddFloats(uv)).Append(',').Append(uv.Count).Append(']')
                .Append(",\"idx\":[").Append(bin.AddInts(idx)).Append(',').Append(idx.Count).Append(']')
                .Append(",\"tex\":").Append(S(tex ?? ""))
                .Append(",\"shininess\":").Append(F(shininess))
                .Append(",\"specular\":").Append(F(specular))
                .Append(",\"selfIllum\":").Append(V(selfIllum))
                .Append('}');
        }
    }

    static void WriteNode(StringBuilder json, BinWriter bin, Node node, Func<GameplayFootball.Blunted.Material, string> textureOverride)
    {
        var geoms = new List<Geometry>();
        node.GetObjects(e_ObjectType.e_ObjectType_Geometry, geoms, true);
        foreach (Geometry g in geoms)
        {
            if (g.GetGeometryData() == null) continue;
            WriteGeometry(json, bin, g.GetGeometryData(), g.GetDerivedRotation(), g.GetDerivedPosition(), g.GetDerivedScale(), textureOverride, g.GetName());
        }
    }

    // ------------------------------------------------------------------------------------------- PNG

    static uint Crc(byte[] data, int start, int length)
    {
        uint c = 0xffffffff;
        for (int i = start; i < start + length; i++)
        {
            c ^= data[i];
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xedb88320u ^ (c >> 1) : c >> 1;
        }
        return c ^ 0xffffffff;
    }

    static void Chunk(Stream s, string type, byte[] data)
    {
        byte[] len = BitConverter.GetBytes(data.Length); Array.Reverse(len);
        s.Write(len, 0, 4);
        byte[] td = new byte[4 + data.Length];
        Encoding.ASCII.GetBytes(type).CopyTo(td, 0);
        data.CopyTo(td, 4);
        s.Write(td, 0, td.Length);
        byte[] crc = BitConverter.GetBytes(Crc(td, 0, td.Length)); Array.Reverse(crc);
        s.Write(crc, 0, 4);
    }

    /// <summary>RGB, row 0 = first row of the original surface. PNG rows are top-down and three.js flips them
    /// (flipY), so the first surface row ends up at v = 0, as with glTexImage2D.</summary>
    static void WritePng(string path, int w, int h, byte[] rgb)
    {
        using var fs = File.Create(path);
        fs.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);
        var ihdr = new byte[13];
        byte[] wb = BitConverter.GetBytes(w); Array.Reverse(wb); wb.CopyTo(ihdr, 0);
        byte[] hb = BitConverter.GetBytes(h); Array.Reverse(hb); hb.CopyTo(ihdr, 4);
        ihdr[8] = 8; ihdr[9] = 2; ihdr[10] = 0; ihdr[11] = 0; ihdr[12] = 0;
        Chunk(fs, "IHDR", ihdr);
        var raw = new MemoryStream();
        using (var z = new ZLibStream(raw, CompressionLevel.Fastest, true))
        {
            for (int y = 0; y < h; y++)
            {
                z.WriteByte(0);
                z.Write(rgb, y * w * 3, w * 3);
            }
        }
        Chunk(fs, "IDAT", raw.ToArray());
        Chunk(fs, "IEND", new byte[0]);
    }

    // ------------------------------------------------------------------------------------------- BMP

    static PitchSourceImage ReadBmp(string path, bool withAlpha)
    {
        byte[] b = File.ReadAllBytes(path);
        int offset = BitConverter.ToInt32(b, 10);
        int w = BitConverter.ToInt32(b, 18);
        int h = BitConverter.ToInt32(b, 22);
        int bpp = BitConverter.ToInt16(b, 28);
        bool bottomUp = h > 0;
        h = Math.Abs(h);
        int stride = ((w * bpp / 8) + 3) & ~3;
        var img = new PitchSourceImage { width = w, height = h, r = new float[w * h], g = new float[w * h], b = new float[w * h], a = new float[w * h] };
        for (int y = 0; y < h; y++)
        {
            int row = bottomUp ? h - 1 - y : y; // image row y (top = 0), as SDL surfaces
            for (int x = 0; x < w; x++)
            {
                int o = offset + row * stride + x * (bpp / 8);
                int i = y * w + x;
                img.b[i] = b[o]; img.g[i] = b[o + 1]; img.r[i] = b[o + 2];
                img.a[i] = (bpp == 32 && withAlpha) ? b[o + 3] / 256.0f : 1.0f; // a / 256.0f as in GeneratePitch
            }
        }
        return img;
    }

    static string FindImage(string dataDir, string relativeWithoutExtension)
    {
        foreach (string ext in new[] { ".png", ".bmp", ".jpg" })
        {
            string p = Path.Combine(dataDir, relativeWithoutExtension + ext);
            if (File.Exists(p)) return p;
        }
        return null;
    }

    // ------------------------------------------------------------------------------------------- main

    static int Main(string[] args)
    {
        if (args.Length < 7)
        {
            Console.Error.WriteLine("usage: RenderExport <data dir> <out dir> <team1> <team2> <seed> <human side> <step>[,<step>...]");
            return 1;
        }
        string dataDir = args[0];
        string outDir = args[1];
        int team1 = int.Parse(args[2]), team2 = int.Parse(args[3]);
        uint seed = uint.Parse(args[4]);
        int humanSide = int.Parse(args[5]);
        var captureSteps = new SortedSet<int>();
        foreach (string s in args[6].Split(',')) captureSteps.Add(int.Parse(s));
        bool mobile = args.Length > 7 && args[7] == "mobile";
        Directory.CreateDirectory(outDir);

        var fs = new DirectoryFileSystem(dataDir);
        GameGlobals.SetFileSystem(fs);
        var db = new Database();
        if (!db.Load(fs.ReadAllBytes("databases/default/database.sqlite"))) throw new Exception("database");
        GameGlobals.SetDB(db);
        var config = new Properties();
        if (mobile) config.Set("gameplay_profile", "modern");
        GameGlobals.SetConfiguration(config);
        PlayerBase.ResetPlayerCount();

        Console.WriteLine("loading animations and models...");
        var resources = new ResourceCache(fs);
        var anims = new AnimCollection();
        anims.Load(resources, "media/animations");
        var loader = new ObjectLoader(resources);
        Node playerNode = loader.LoadObject("media/objects/players/player.object");
        playerNode.SetName("player");
        playerNode.SetLocalMode(e_LocalMode.e_LocalMode_Absolute);
        Node fullbodyNode = loader.LoadObject("media/objects/players/fullbody.object");
        Node stadiumNode = loader.LoadObject("media/objects/stadiums/test/test.object");
        Node goalsNode = loader.LoadObject("media/objects/stadiums/goals.object");
        Node ballNode = loader.LoadObject("media/objects/balls/generic.object");
        var adboards = new List<string>();
        // the generic boards the game uses (tools/data/make_default_adboards.py; the original ones show real companies)
        if (fs.Exists("databases/default/adboards/generic_adboard_01.png")) adboards.AddRange(fs.ListFiles("databases/default/adboards", "png", false));
        else foreach (string ext in new[] { "png", "bmp", "jpg" }) adboards.AddRange(fs.ListFiles("media/textures/adboards", ext, false));

        var assets = new MatchAssets
        {
            anims = anims,
            playerNode = playerNode,
            fullbodyNode = fullbodyNode,
            colorCoords = VertexColors.GetVertexColors(fs),
            stadiumNode = stadiumNode,
            adboardFiles = adboards,
        };

        BluntMath.randomseed(seed);
        var matchData = new MatchData(team1, team2);
        var showcase = new ShowcaseHIDevice();
        var controllers = new List<IHIDevice> { mobile ? showcase : new ScriptedHIDevice() };
        var setup = new List<SideSelection>();
        if (humanSide != 0) setup.Add(new SideSelection { controllerID = 0, side = humanSide });
        var match = new Match(matchData, controllers, assets, setup);
        showcase.inSetPiece = () => !match.IsInPlay() || match.IsInSetPiece();
        HumanGamer gamer = null;
        if (humanSide != 0 && match.GetTeam(humanSide < 0 ? 0 : 1).GetHumanGamers().Count > 0) gamer = match.GetTeam(humanSide < 0 ? 0 : 1).GetHumanGamers()[0];
        if (gamer != null) showcase.attackDirection = -match.GetTeam(humanSide < 0 ? 0 : 1).GetSide();
        var paused = 0;
        match.OnExtendedReplayMoment += m => { paused = 1; m.Pause(false); };

        // ---- static scene
        Console.WriteLine("generating pitch...");
        string pitchDir = Path.Combine(dataDir, "media/textures/pitch");
        PitchSourceImage seamless = ReadBmp(FindImage(dataDir, "media/textures/pitch/seamlessgrass08"), false);
        PitchSourceImage overlay = ReadBmp(FindImage(dataDir, "media/textures/pitch/overlay"), true);
        PitchChunk[] chunks = ProceduralPitch.Generate(seamless, overlay, match.GetGrassNormalRepeatMultiplier(), 1024, 512, 512, 256, 1024, 512, (int)seed);
        foreach (PitchChunk c in chunks)
        {
            WritePng(Path.Combine(outDir, "pitch_0" + c.index + ".png"), c.diffuseW, c.diffuseH, c.diffuse);
        }

        Console.WriteLine("writing stadium...");
        IReadOnlyDictionary<MaterializedTriangleMesh, string> adboardChoice = match.GetAdboardAssignments();
        var staticJson = new StringBuilder();
        var staticBin = new BinWriter();
        {
            var meshes = new StringBuilder();
            foreach (Node n in new[] { stadiumNode, goalsNode })
            {
                var geoms = new List<Geometry>();
                n.GetObjects(e_ObjectType.e_ObjectType_Geometry, geoms, true);
                foreach (Geometry g in geoms)
                {
                    GeometryData data = g.GetGeometryData();
                    if (data == null) continue;
                    List<MaterializedTriangleMesh> tm = data.GetTriangleMeshesRef();
                    WriteGeometry(meshes, staticBin, data, g.GetDerivedRotation(), g.GetDerivedPosition(), g.GetDerivedScale(),
                                  mat =>
                                  {
                                      foreach (MaterializedTriangleMesh t in tm)
                                      {
                                          if (t.material == mat && adboardChoice.TryGetValue(t, out string file)) return StringUtils.get_file_name(file);
                                      }
                                      return null;
                                  }, g.GetName());
                }
            }
            staticJson.Append("{\"meshes\":[").Append(meshes).Append("]}");
        }
        File.WriteAllText(Path.Combine(outDir, "static.json"), staticJson.ToString());
        staticBin.Save(Path.Combine(outDir, "static.bin"));

        // hairstyles are loaded the way HumanoidBase does (media/objects/players/hairstyles/<style>.ase)
        var hairCache = new Dictionary<string, GeometryData>();

        int lastStep = 0;
        foreach (int s in captureSteps) lastStep = Math.Max(lastStep, s);
        Console.WriteLine("playing " + lastStep + " steps...");
        int lastScore = 0;
        for (int step = 1; step <= lastStep; step++)
        {
            foreach (IHIDevice c in controllers) c.Process();
            match.Step();
            int score = match.GetScore(0) + match.GetScore(1);
            if (score != lastScore) { Console.WriteLine($"goal at step {step}: {match.GetScore(0)}-{match.GetScore(1)}"); lastScore = score; }
            if (mobile && gamer != null && gamer.GetHumanController().GetActionMode() == 2 && step % 5 == 0)
            {
                float g = gamer.GetHumanController().GetGaugeFactor();
                if (g > 0.3f && g < 0.75f) Console.WriteLine($"charging at step {step}: {gamer.GetHumanController().GetActionButton()} {g:F2}");
            }
            if (!captureSteps.Contains(step)) continue;

            var json = new StringBuilder();
            var bin = new BinWriter();
            match.GetCamera(out BQuaternion camOrientation, out BQuaternion camNodeOrientation, out BVector3 camPos, out float fov, out float nearCap, out float farCap);
            if (mobile && gamer != null && gamer.GetSelectedPlayer() != null)
            {
                Player sp = gamer.GetSelectedPlayer();
                HumanController hc = gamer.GetHumanController();
                json.Append("{\"control\":{\"position\":").Append(V(sp.GetPosition()))
                    .Append(",\"height\":").Append(F(sp.GetPlayerData().GetHeight()))
                    .Append(",\"name\":").Append(S(sp.GetPlayerData().GetLastName()))
                    .Append(",\"stick\":").Append(V(showcase.Stick))
                    .Append(",\"actionMode\":").Append(hc.GetActionMode())
                    .Append(",\"gauge\":").Append(F(hc.GetGaugeFactor()))
                    .Append(",\"button\":").Append(S(hc.GetActionButton().ToString()))
                    .Append(",\"attacking\":").Append(sp.GetTeam().GetFadingTeamPossessionAmount() >= 1.0f ? "true" : "false")
                    .Append("},");
                json.Append("\"step\":").Append(step);
            }
            else json.Append("{\"step\":").Append(step);
            json
                .Append(",\"camera\":{\"position\":").Append(V(camPos))
                .Append(",\"rotation\":").Append(Q(camNodeOrientation * camOrientation))
                .Append(",\"fov\":").Append(F(fov)).Append(",\"near\":").Append(F(nearCap)).Append(",\"far\":").Append(F(farCap)).Append('}')
                .Append(",\"sun\":{\"position\":").Append(V(match.GetSunPosition())).Append(",\"color\":").Append(V(match.GetSunColor())).Append('}');

            ulong t = match.GetDisplayedMatchTime_ms();
            json.Append(",\"hud\":{\"team0\":").Append(S(matchData.GetTeamData(0).GetShortName()))
                .Append(",\"team1\":").Append(S(matchData.GetTeamData(1).GetShortName()))
                .Append(",\"score0\":").Append(match.GetScore(0)).Append(",\"score1\":").Append(match.GetScore(1))
                .Append(",\"time\":").Append(S(string.Format("{0:00}:{1:00}", (int)(t / 60000.0), (int)(t / 1000.0) % 60)))
                .Append(",\"message\":").Append(S(match.GetMessageCaption()))
                .Append(",\"color0\":").Append(V(matchData.GetTeamData(0).GetColor1()))
                .Append(",\"color1\":").Append(V(matchData.GetTeamData(1).GetColor1()))
                .Append('}');

            // ball
            Ball ball = match.GetBall();
            json.Append(",\"ball\":{\"position\":").Append(V(ball.GetPositionBuffer())).Append(",\"rotation\":").Append(Q(ball.GetOrientationBuffer())).Append(",\"meshes\":[");
            {
                var bm = new StringBuilder();
                WriteNode(bm, bin, ballNode, null);
                json.Append(bm);
            }
            json.Append("]}");

            // players + officials
            var bodies = new List<(PlayerBase p, string kit, string role)>();
            var players = new List<Player>();
            match.GetActiveTeamPlayers(0, players);
            match.GetActiveTeamPlayers(1, players);
            foreach (Player p in players) bodies.Add((p, StringUtils.get_file_name(p.GetKit()), p.GetTeam().IsHumanControlled(p.GetID()) ? "human" : "ai"));
            var officials = new List<PlayerBase>();
            match.GetOfficialPlayers(officials);
            foreach (PlayerBase o in officials) bodies.Add((o, "referee_kit.png", "official"));

            json.Append(",\"bodies\":[");
            bool firstBody = true;
            foreach (var (p, kit, role) in bodies)
            {
                p.UpdateFullbodyNodes();
                p.UpdateFullbodyModel();
                HumanoidBase h = p.GetHumanoid();
                FullbodyModel model = h.GetFullbodyModel();
                BVector3 offset = h.GetFullbodyOffset();
                string skin = "skin0" + p.GetPlayerData().GetSkinColor() + ".png";
                var bm = new StringBuilder();
                WriteGeometry(bm, bin, model.GetGeometryData(), BQuaternion.Identity, offset, new BVector3(1), mat =>
                {
                    string n = mat != null && mat.diffuseTexture != null ? StringUtils.get_file_name(mat.diffuseTexture) : null;
                    if (n == "skin.jpg") return skin;
                    if (n == "kit_template.png") return kit;
                    return null;
                }, "body" + p.GetID());

                // hair (HumanoidBase::UpdateFullbodyModel: joint 2 position * zMultiplier + offset, joint 2 orientation)
                string style = p.GetPlayerData().GetHairStyle();
                if (!hairCache.TryGetValue(style, out GeometryData hair))
                {
                    hair = fs.Exists("media/objects/players/hairstyles/" + style + ".ase") ? resources.FetchGeometry("media/objects/players/hairstyles/" + style + ".ase") : null;
                    hairCache[style] = hair;
                }
                if (hair != null && model.joints.Count > 2)
                {
                    Node neck = model.joints[2].node;
                    BVector3 hairPos = (neck.GetDerivedPosition() - offset) * model.zMultiplier + offset;
                    string hairTex = p.GetPlayerData().GetHairColor() + ".png";
                    WriteGeometry(bm, bin, hair, neck.GetDerivedRotation(), hairPos, new BVector3(1), mat => hairTex, "hair" + p.GetID());
                }

                if (!firstBody) json.Append(',');
                firstBody = false;
                json.Append("{\"id\":").Append(p.GetID()).Append(",\"role\":").Append(S(role))
                    .Append(",\"position\":").Append(V(p.GetPosition())).Append(",\"meshes\":[").Append(bm).Append("]}");
            }
            json.Append("]}");

            File.WriteAllText(Path.Combine(outDir, "frame_" + step + ".json"), json.ToString());
            bin.Save(Path.Combine(outDir, "frame_" + step + ".bin"));
            Console.WriteLine($"frame {step}: phase {match.GetMatchPhase()}, score {match.GetScore(0)}-{match.GetScore(1)}, time {t / 1000} s, inPlay {match.IsInPlay()}, setPiece {match.GetRefereeBuffer().desiredSetPiece}");
        }
        return 0;
    }
}
