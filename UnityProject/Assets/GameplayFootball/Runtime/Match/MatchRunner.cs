// The playable game: start screen (teams, side, difficulty, match length), the match (the ported Core at a fixed
// 10 ms step, MIGRATION_PLAN.md §3.12), its view, the scoreboard / messages, pause and full time.
//
// Usage: an empty scene with one GameObject that has this component (menu "Gameplay Football > Create Match Scene"
// does it), after "Gameplay Football > Import Game Data...".
//
// Controls (the original defaults): arrows move; S short pass / press, A high pass / slide, D shoot / team press,
// W through ball / keeper rush, E sprint, C dribble (with E: knock on), Q switch player; Escape pauses.
// Gamepad (Xbox layout): A/B/X/Y, RB sprint, RT dribble, LB switch. Phones: on-screen controls (TouchControls).
//
// Made for phones in landscape (sizes in millimetres, safe area, 120 Hz panels): DeviceLayout. Gameplay profile:
// "Modern" (the default: free 360-degree control, low aim assist, realistic speeds; GameplayProfile.Modern) or
// "Classic" (the original game, bit-exact).

using System.Collections.Generic;
using GameplayFootball.Blunted;
using GameplayFootball.Utils;
using UnityEngine;
using BVector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball.Runtime
{
    public sealed class MatchRunner : MonoBehaviour
    {
        enum State { Menu, Loading, Playing, Paused, FullTime, Error, Licences }

        [Tooltip("High quality pitch textures (the original release size; slower to generate on phones)")]
        public bool highQualityPitch = true;

        [Tooltip("Use the original data's advertising boards. They show real companies and web addresses: only for private use, not for a published game.")]
        public bool useOriginalAdboards = false;

        State state = State.Menu;
        string error = "";

        // loaded once
        IGameFileSystem fs;
        ResourceCache resources;
        TextureLibrary textures;
        MatchAssets assets;
        Node goalsNode, ballNode;
        readonly List<(int id, string name)> teams = new List<(int, string)>();

        // menu choices
        int homeIndex = 0, awayIndex = 1;
        int side = -1; // -1 home, 1 away, 0 watch
        float difficulty = _default_Difficulty;
        float duration = _default_MatchDuration;
        bool modernGameplay = true;
        bool highFrameRate = true;

        // the match
        Match match;
        MatchView view;
        PitchTextures pitch;
        readonly FixedStepClock clock = new FixedStepClock();
        TouchControls touch;
        MergedHIDevice controller;
        List<IHIDevice> controllers;
        ControlOverlay overlay;
        float goalPauseUntil = -1;
        bool gameOver;
        int loadingFrames;

        const float _default_Difficulty = GameDefines._default_Difficulty;
        const float _default_MatchDuration = GameDefines._default_MatchDuration;

        void Start()
        {
            DeviceLayout.ConfigureScreen(TargetFrameRate);
            Log.Sink = (type, cls, method, message) =>
            {
                if (type == e_LogType.e_Error || type == e_LogType.e_FatalError) Debug.LogError(cls + "::" + method + ": " + message);
                else if (type == e_LogType.e_Warning) Debug.LogWarning(cls + "::" + method + ": " + message);
            };
            try
            {
                fs = DefaultGameData.Open();
                var db = new Database();
                if (!db.Load(fs.ReadAllBytes(DefaultGameData.DatabasePath))) throw new System.Exception("cannot read " + DefaultGameData.DatabasePath);
                GameGlobals.SetDB(db);
                GameGlobals.SetFileSystem(fs);
                DatabaseResult result = db.Query("select id, name from teams order by id");
                foreach (List<string> row in result.data) teams.Add((StringUtils.atoi(row[0]), row[1]));
                if (teams.Count < 2) throw new System.Exception("the database has fewer than 2 teams");
            }
            catch (System.Exception e)
            {
                error = e.Message;
                state = State.Error;
                Debug.LogException(e);
            }
            touch = new TouchControls { visible = Application.isMobilePlatform };
        }

        /// <summary>120 fps on phones with a 120 Hz panel (Android clamps to the panel); 60 saves battery.</summary>
        int TargetFrameRate => highFrameRate ? 120 : 60;

        // ------------------------------------------------------------------------------------------- loading

        void LoadAssets()
        {
            if (assets != null) return;
            resources = new ResourceCache(fs);
            textures = TextureLibrary.Load();
            var anims = new AnimCollection();
            anims.Load(resources, "media/animations");
            var loader = new ObjectLoader(resources);
            Node playerNode = loader.LoadObject("media/objects/players/player.object");
            playerNode.SetName("player");
            playerNode.SetLocalMode(e_LocalMode.e_LocalMode_Absolute);
            Node fullbodyNode = loader.LoadObject("media/objects/players/fullbody.object");
            Node stadiumNode = fs.Exists("media/objects/stadiums/test/test.object") ? loader.LoadObject("media/objects/stadiums/test/test.object") : null;
            goalsNode = fs.Exists("media/objects/stadiums/goals.object") ? loader.LoadObject("media/objects/stadiums/goals.object") : null;
            ballNode = loader.LoadObject("media/objects/balls/generic.object");

            // the original: DirectoryParser::Parse("media/textures/adboards", "png"). Those boards show real companies,
            // so by default the built-in generic boards are used (DefaultGameData.AdboardPaths)
            var adboards = DefaultGameData.AdboardPaths();
            if (useOriginalAdboards && textures != null)
            {
                adboards.Clear();
                foreach (TextureLibrary.Entry e in textures.entries)
                {
                    if (e.texture != null && e.path.Replace('\\', '/').StartsWith("media/textures/adboards/")) adboards.Add(e.path);
                }
                if (adboards.Count == 0) adboards = DefaultGameData.AdboardPaths(); // not imported (skipped as real brands)
            }

            assets = new MatchAssets
            {
                anims = anims,
                animPositionCache = new AnimPositionCache(anims),
                playerNode = playerNode,
                fullbodyNode = fullbodyNode,
                colorCoords = VertexColors.GetVertexColors(fs),
                stadiumNode = stadiumNode,
                adboardFiles = adboards,
            };
        }

        void StartMatch()
        {
            LoadAssets();

            var config = new Properties();
            config.Set("match_duration", duration);
            config.Set("match_difficulty", difficulty);
            config.Set("audio_volume", 0.5f);
            config.Set("gameplay_profile", modernGameplay ? "modern" : "classic");
            GameGlobals.SetConfiguration(config);
            DeviceLayout.ConfigureScreen(TargetFrameRate);
            GameGlobals.SetTeamKitNum(0, 1);
            GameGlobals.SetTeamKitNum(1, 2);

            PlayerBase.ResetPlayerCount();
            BluntMath.randomseed((uint)System.Environment.TickCount);
            BluntMath.fastrandomseed();

            controllers = new List<IHIDevice>();
            var sources = new List<IHIDevice> { new HIDKeyboard(), touch.device };
            for (int i = 0; i < UserEventManager._JOYSTICK_MAX; i++) sources.Add(new HIDGamepad(i));
            controller = new MergedHIDevice(sources);
            controllers.Add(controller);
            var setup = new List<SideSelection>();
            if (side != 0) setup.Add(new SideSelection { controllerID = 0, side = side });

            var matchData = new MatchData(teams[homeIndex].id, teams[awayIndex].id);
            match = new Match(matchData, controllers, assets, setup);
            match.OnExtendedReplayMoment += m => goalPauseUntil = Time.unscaledTime + 2.5f;
            match.OnGameOver += m => gameOver = true;
            gameOver = false;

            overlay = null;
            if (side != 0)
            {
                List<HumanGamer> gamers = match.GetTeam(side < 0 ? 0 : 1).GetHumanGamers();
                if (gamers.Count > 0) overlay = new ControlOverlay(match, gamers[0], touch, controller);
            }
            touch.analog = modernGameplay;

            view = new MatchView(match, fs, resources, textures);
            view.Build(assets.stadiumNode, goalsNode, ballNode);

            pitch = new PitchTextures();
            pitch.Start(textures, match.GetGrassNormalRepeatMultiplier(), highQualityPitch && !Application.isMobilePlatform, System.Environment.TickCount, 0.5f);

            clock.Reset();
            touch.visible = Application.isMobilePlatform || touch.visible;
            state = State.Playing;
        }

        void EndMatch()
        {
            if (view != null) view.Destroy();
            if (match != null) match.Exit();
            view = null;
            match = null;
            overlay = null;
            state = State.Menu;
        }

        // ------------------------------------------------------------------------------------------- loop

        void Update()
        {
            InputBridge.Poll();

            if (state == State.Loading)
            {
                if (++loadingFrames < 3) return; // let "Loading..." reach the screen first
                try { StartMatch(); }
                catch (System.Exception e) { error = e.Message; state = State.Error; Debug.LogException(e); }
                return;
            }
            if (match == null) return;

            if (pitch != null && pitch.IsDone)
            {
                if (pitch.Finish()) view.SetPitchTextures(pitch);
                pitch = null;
            }

            if (EscapePressed())
            {
                if (state == State.Playing) state = State.Paused;
                else if (state == State.Paused) state = State.Playing;
            }

            if (state == State.Playing)
            {
                if (side != 0)
                {
                    Team ours = match.GetTeam(side < 0 ? 0 : 1);
                    touch.attacking = ours.GetFadingTeamPossessionAmount() >= 1.0f;
                }
                touch.Update();

                // the original's menu shows a replay of the goal here, then unpauses
                if (match.GetPause() && goalPauseUntil > 0 && Time.unscaledTime >= goalPauseUntil)
                {
                    match.Pause(false);
                    goalPauseUntil = -1;
                }

                int steps = clock.Advance(Time.deltaTime);
                for (int i = 0; i < steps; i++)
                {
                    foreach (IHIDevice c in controllers) c.Process(); // GameTask::ProcessPhase: controllers first
                    match.Step();
                    view.Snapshot();
                    if (overlay != null) overlay.Snapshot();
                }
                if (gameOver) state = State.FullTime;
            }

            view.Sync(state == State.Playing ? clock.Alpha : 1.0f);
        }

        bool escapeWasDown;
        bool EscapePressed()
        {
            bool down = UserEventManager.GetInstance().GetKeyboardState(27);
            bool pressed = down && !escapeWasDown;
            escapeWasDown = down;
            return pressed;
        }

        // ------------------------------------------------------------------------------------------- GUI

        GUIStyle title, big, normal, button, box;
        float guiScale = 1;

        void Styles()
        {
            guiScale = DeviceLayout.GuiScale;
            if (title != null) return;
            title = new GUIStyle(GUI.skin.label) { fontSize = 34, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            title.normal.textColor = Color.white;
            big = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            big.normal.textColor = Color.white;
            normal = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleLeft };
            normal.normal.textColor = Color.white;
            button = new GUIStyle(GUI.skin.button) { fontSize = 18 };
            box = new GUIStyle(GUI.skin.box);
            box.normal.background = Texture2D.whiteTexture;
        }

        void Panel(Rect r, Color c)
        {
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        void OnGUI()
        {
            Styles();
            if (state == State.Playing || state == State.Paused || state == State.FullTime)
            {
                GUI.matrix = Matrix4x4.identity;
                if (overlay != null && view != null && state != State.FullTime) overlay.Draw(view.Camera, state == State.Playing ? clock.Alpha : 1.0f);
                if (state == State.Playing) touch.Draw();
                GUI.matrix = Matrix4x4.Scale(new UnityEngine.Vector3(guiScale, guiScale, 1));
                DrawHud();
                if (state == State.Paused) DrawPause();
                if (state == State.FullTime) DrawFullTime();
                return;
            }

            GUI.matrix = Matrix4x4.Scale(new UnityEngine.Vector3(guiScale, guiScale, 1));
            float w = Screen.width / guiScale, h = Screen.height / guiScale;
            Panel(new Rect(0, 0, w, h), new Color(0.05f, 0.08f, 0.12f, 1));

            if (state == State.Error)
            {
                GUI.Label(new Rect(0, h * 0.3f, w, 60), "Cannot start", title);
                GUI.Label(new Rect(40, h * 0.3f + 70, w - 80, 120), error + "\n\nUse 'Gameplay Football > Import Game Data...' in the Unity editor first.", normal);
                return;
            }
            if (state == State.Loading)
            {
                GUI.Label(new Rect(0, h * 0.45f, w, 60), "Loading...", title);
                return;
            }
            if (state == State.Licences)
            {
                DrawLicences(w, h);
                return;
            }

            // ---- start screen: two columns inside the safe area (fits a 400 unit tall phone screen and a desktop)
            Rect safe = DeviceLayout.SafeAreaGui;
            Rect area = new Rect(safe.x / guiScale + 16, safe.y / guiScale + 8, safe.width / guiScale - 32, safe.height / guiScale - 16);
            GUI.Label(new Rect(area.x, area.y, area.width, 44), "League Soccer", title);
            float colW = Mathf.Min(420, (area.width - 30) * 0.5f);
            float leftX = area.center.x - 15 - colW, rightX = area.center.x + 15;
            float y = area.y + 82;
            TeamPicker(new Rect(leftX, y, colW, 40), "Home", ref homeIndex);
            TeamPicker(new Rect(leftX, y + 76, colW, 40), "Away", ref awayIndex);

            GUI.Label(new Rect(leftX, y + 128, colW, 26), "You play", normal);
            string[] sides = { "Home", "Away", "Watch" };
            int sel = side == -1 ? 0 : side == 1 ? 1 : 2;
            sel = GUI.Toolbar(new Rect(leftX, y + 154, colW, 38), sel, sides, button);
            side = sel == 0 ? -1 : sel == 1 ? 1 : 0;

            float ry = y - 26;
            GUI.Label(new Rect(rightX, ry, colW, 26), "Gameplay", normal);
            int gameplay = GUI.Toolbar(new Rect(rightX, ry + 26, colW, 38), modernGameplay ? 0 : 1, new[] { "Modern", "Classic" }, button);
            modernGameplay = gameplay == 0;
            ry += 74;

            difficulty = Stepper(new Rect(rightX, ry, colW, 40), "Difficulty " + Mathf.RoundToInt(difficulty * 100) + "%", difficulty, 0.1f);
            ry += 48;

            float factor = duration * 0.2f + 0.05f; // Match: matchDurationFactor
            duration = Stepper(new Rect(rightX, ry, colW, 40), "Length " + (90 * factor).ToString("0.0") + " min", duration, 0.1f);
            ry += 48;

            // toggle buttons: big enough for a thumb (IMGUI check boxes are ~3 mm on a phone)
            touch.visible = GUI.Toggle(new Rect(rightX, ry, colW * 0.6f - 4, 40), touch.visible, touch.visible ? "Touch: ON" : "Touch: OFF", button);
            bool hfr = GUI.Toggle(new Rect(rightX + colW * 0.6f + 4, ry, colW * 0.4f - 4, 40), highFrameRate, highFrameRate ? "120 fps" : "60 fps", button);
            if (hfr != highFrameRate) { highFrameRate = hfr; DeviceLayout.ConfigureScreen(TargetFrameRate); }

            float by = Mathf.Max(y + 206, ry + 50);
            if (GUI.Button(new Rect(area.center.x - 140, by, 280, 52), "Kick off", button) && homeIndex != awayIndex)
            {
                state = State.Loading;
                loadingFrames = 0;
            }
            if (GUI.Button(new Rect(area.xMax - 120, area.yMax - 40, 120, 38), "Licences", button)) { state = State.Licences; licencesScroll = Vector2.zero; }
            if (!DeviceLayout.IsPhoneSized)
            {
                GUI.Label(new Rect(area.x, by + 62, area.width, 60),
                    "Keyboard: arrows move · S pass / press · A lob / slide · D shoot / team press · W through ball / keeper · E sprint · C dribble · Q switch · Esc pause\n" +
                    "Gamepad: A pass · B lob · X shoot · Y through · RB sprint · RT dribble · LB switch", new GUIStyle(normal) { wordWrap = true, fontSize = 13, alignment = TextAnchor.UpperCenter });
            }
        }

        // ------------------------------------------------------------------------------------------- licences

        string licencesText;
        Vector2 licencesScroll;

        /// <summary>Third-party notices (Resources/DefaultData/licenses.txt; the fastapprox licence requires them in
        /// binary distributions). Scrolls by dragging with a finger.</summary>
        void DrawLicences(float w, float h)
        {
            if (licencesText == null)
            {
                TextAsset t = Resources.Load<TextAsset>("DefaultData/licenses");
                licencesText = t != null ? t.text : "Licences file missing (Resources/DefaultData/licenses.txt).";
            }
            Rect safe = DeviceLayout.SafeAreaGui;
            Rect area = new Rect(safe.x / guiScale + 16, safe.y / guiScale + 8, safe.width / guiScale - 32, safe.height / guiScale - 16);
            GUI.Label(new Rect(area.x, area.y, area.width, 40), "Licences", big);
            var style = new GUIStyle(normal) { wordWrap = true, fontSize = 12, alignment = TextAnchor.UpperLeft };
            Rect view = new Rect(area.x, area.y + 44, area.width, area.height - 44 - 50);
            float contentH = style.CalcHeight(new GUIContent(licencesText), view.width - 24);
            Event e = Event.current;
            if (e.type == EventType.MouseDrag && view.Contains(e.mousePosition)) { licencesScroll.y -= e.delta.y; e.Use(); }
            licencesScroll = GUI.BeginScrollView(view, licencesScroll, new Rect(0, 0, view.width - 24, contentH));
            GUI.Label(new Rect(0, 0, view.width - 24, contentH), licencesText, style);
            GUI.EndScrollView();
            if (GUI.Button(new Rect(area.center.x - 100, area.yMax - 44, 200, 42), "Back", button)) state = State.Menu;
        }

        /// <summary>"-" label "+" in steps (0..1): sliders are too fiddly under a thumb.</summary>
        float Stepper(Rect r, string label, float value, float step)
        {
            if (GUI.Button(new Rect(r.x, r.y, 48, r.height), "-", button)) value = Mathf.Clamp01(Mathf.Round((value - step) * 100) / 100);
            Panel(new Rect(r.x + 52, r.y, r.width - 104, r.height), new Color(1, 1, 1, 0.08f));
            GUI.Label(new Rect(r.x + 52, r.y, r.width - 104, r.height), label, new GUIStyle(normal) { alignment = TextAnchor.MiddleCenter });
            if (GUI.Button(new Rect(r.xMax - 48, r.y, 48, r.height), "+", button)) value = Mathf.Clamp01(Mathf.Round((value + step) * 100) / 100);
            return value;
        }

        void TeamPicker(Rect r, string label, ref int index)
        {
            GUI.Label(new Rect(r.x, r.y - 28, r.width, 26), label, normal);
            if (GUI.Button(new Rect(r.x, r.y, 48, r.height), "<", button)) index = (index + teams.Count - 1) % teams.Count;
            Panel(new Rect(r.x + 52, r.y, r.width - 104, r.height), new Color(1, 1, 1, 0.08f));
            GUI.Label(new Rect(r.x + 52, r.y, r.width - 104, r.height), teams[index].name, new GUIStyle(normal) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold });
            if (GUI.Button(new Rect(r.x + r.width - 48, r.y, 48, r.height), ">", button)) index = (index + 1) % teams.Count;
        }

        void DrawHud()
        {
            if (match == null) return;
            MatchData data = match.GetMatchData();
            ulong t = match.GetDisplayedMatchTime_ms();
            string time = ((int)(t / 60000.0)).ToString("00") + ":" + ((int)(t / 1000.0) % 60).ToString("00");
            Rect safe = DeviceLayout.SafeAreaGui;
            float x = safe.x / guiScale + 12, y = safe.y / guiScale + 8;
            BVector3 c0 = data.GetTeamData(0).GetColor1(), c1 = data.GetTeamData(1).GetColor1();
            Panel(new Rect(x, y, 6, 36), new Color(c0.x / 255f, c0.y / 255f, c0.z / 255f));
            Panel(new Rect(x + 6, y, 80, 36), new Color(0.04f, 0.06f, 0.1f, 0.85f));
            GUI.Label(new Rect(x + 6, y, 80, 36), data.GetTeamData(0).GetShortName(), big);
            Panel(new Rect(x + 86, y, 80, 36), new Color(1, 1, 1, 0.92f));
            var score = new GUIStyle(big);
            score.normal.textColor = new Color(0.07f, 0.07f, 0.07f);
            GUI.Label(new Rect(x + 86, y, 80, 36), match.GetScore(0) + " - " + match.GetScore(1), score);
            Panel(new Rect(x + 166, y, 80, 36), new Color(0.04f, 0.06f, 0.1f, 0.85f));
            GUI.Label(new Rect(x + 166, y, 80, 36), data.GetTeamData(1).GetShortName(), big);
            Panel(new Rect(x + 246, y, 6, 36), new Color(c1.x / 255f, c1.y / 255f, c1.z / 255f));
            Panel(new Rect(x + 252, y, 84, 36), new Color(0.12f, 0.15f, 0.2f, 0.9f));
            GUI.Label(new Rect(x + 252, y, 84, 36), time, big);

            // pause (phones have no Escape key; the Android back button maps to it too)
            if (state == State.Playing)
            {
                float px = (safe.xMax / guiScale) - 12 - 44;
                if (GUI.Button(new Rect(px, y - 2, 44, 40), "II", button)) state = State.Paused;
            }

            string message = match.GetMessageCaption();
            if (!string.IsNullOrEmpty(message))
            {
                float w = Screen.width / guiScale;
                GUI.Label(new Rect(0, y + 46, w, 40), message, big);
            }
            if (match.GetPause() && goalPauseUntil > 0)
            {
                float w = Screen.width / guiScale, h = Screen.height / guiScale;
                GUI.Label(new Rect(0, h * 0.42f, w, 60), "GOAL!", title);
            }
        }

        void DrawPause()
        {
            float w = Screen.width / guiScale, h = Screen.height / guiScale;
            Panel(new Rect(0, 0, w, h), new Color(0, 0, 0, 0.55f));
            GUI.Label(new Rect(0, h * 0.3f, w, 60), "Paused", title);
            if (GUI.Button(new Rect(w * 0.5f - 150, h * 0.45f, 300, 50), "Resume", button)) state = State.Playing;
            if (GUI.Button(new Rect(w * 0.5f - 150, h * 0.45f + 64, 300, 50), "Quit to menu", button)) EndMatch();
        }

        void DrawFullTime()
        {
            float w = Screen.width / guiScale, h = Screen.height / guiScale;
            Panel(new Rect(0, 0, w, h), new Color(0, 0, 0, 0.55f));
            MatchData data = match.GetMatchData();
            GUI.Label(new Rect(0, h * 0.28f, w, 60), "Full time", title);
            GUI.Label(new Rect(0, h * 0.28f + 60, w, 50), data.GetTeamData(0).GetName() + "  " + match.GetScore(0) + " - " + match.GetScore(1) + "  " + data.GetTeamData(1).GetName(), big);
            float total = data.GetPossessionTime_ms(0) + data.GetPossessionTime_ms(1);
            if (total > 0)
            {
                GUI.Label(new Rect(0, h * 0.28f + 105, w, 30), "Possession " + Mathf.RoundToInt(100 * data.GetPossessionTime_ms(0) / total) + "% - " + Mathf.RoundToInt(100 * data.GetPossessionTime_ms(1) / total) + "%   ·   Shots " + data.GetShots(0) + " - " + data.GetShots(1), new GUIStyle(normal) { alignment = TextAnchor.MiddleCenter });
            }
            if (GUI.Button(new Rect(w * 0.5f - 150, h * 0.58f, 300, 50), "Back to menu", button)) EndMatch();
        }
    }
}
