// The playable game: start screen (teams, side, difficulty, match length), the match (the ported Core at a fixed
// 10 ms step, MIGRATION_PLAN.md §3.12), its view, the scoreboard / messages, pause and full time.
//
// Usage: an empty scene with one GameObject that has this component (menu "Gameplay Football > Create Match Scene"
// does it), after "Gameplay Football > Import Game Data...".
//
// Controls (the original defaults): arrows move; S short pass / press, A high pass / slide, D shoot / team press,
// W through ball / keeper rush, E sprint, C dribble (with E: knock on), Q switch player; Escape pauses.
// Gamepad (Xbox layout): A/B/X/Y, RB sprint, RT dribble, LB switch. Phones: on-screen controls.

using System.Collections.Generic;
using GameplayFootball.Blunted;
using GameplayFootball.Utils;
using UnityEngine;
using BVector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball.Runtime
{
    public sealed class MatchRunner : MonoBehaviour
    {
        enum State { Menu, Loading, Playing, Paused, FullTime, Error }

        [Tooltip("High quality pitch textures (the original release size; slower to generate on phones)")]
        public bool highQualityPitch = true;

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

        // the match
        Match match;
        MatchView view;
        PitchTextures pitch;
        readonly FixedStepClock clock = new FixedStepClock();
        TouchControls touch;
        MergedHIDevice controller;
        List<IHIDevice> controllers;
        float goalPauseUntil = -1;
        bool gameOver;
        int loadingFrames;

        const float _default_Difficulty = GameDefines._default_Difficulty;
        const float _default_MatchDuration = GameDefines._default_MatchDuration;

        void Start()
        {
            Application.targetFrameRate = 60;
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

            // DirectoryParser::Parse("media/textures/adboards", "png"): the imported textures (any image type)
            var adboards = new List<string>();
            if (textures != null)
            {
                foreach (TextureLibrary.Entry e in textures.entries)
                {
                    if (e.texture != null && e.path.Replace('\\', '/').StartsWith("media/textures/adboards/")) adboards.Add(e.path);
                }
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
            GameGlobals.SetConfiguration(config);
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
            guiScale = Mathf.Max(1.0f, Screen.height / 720.0f);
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

            // ---- start screen
            GUI.Label(new Rect(0, 30, w, 50), "League Soccer", title);
            float cx = w * 0.5f;
            float y = 110;
            TeamPicker(new Rect(cx - 330, y, 300, 40), "Home", ref homeIndex);
            TeamPicker(new Rect(cx + 30, y, 300, 40), "Away", ref awayIndex);
            y += 110;

            GUI.Label(new Rect(cx - 330, y, 200, 30), "You play", normal);
            string[] sides = { "Home", "Away", "Watch (AI vs AI)" };
            int sel = side == -1 ? 0 : side == 1 ? 1 : 2;
            sel = GUI.Toolbar(new Rect(cx - 200, y, 530, 34), sel, sides, button);
            side = sel == 0 ? -1 : sel == 1 ? 1 : 0;
            y += 55;

            GUI.Label(new Rect(cx - 330, y, 200, 30), "Difficulty " + Mathf.RoundToInt(difficulty * 100) + "%", normal);
            difficulty = GUI.HorizontalSlider(new Rect(cx - 120, y + 10, 450, 20), difficulty, 0.0f, 1.0f);
            y += 45;

            float factor = duration * 0.2f + 0.05f; // Match: matchDurationFactor
            GUI.Label(new Rect(cx - 330, y, 210, 30), "Match length " + (90 * factor).ToString("0.0") + " min", normal);
            duration = GUI.HorizontalSlider(new Rect(cx - 120, y + 10, 450, 20), duration, 0.0f, 1.0f);
            y += 45;

            touch.visible = GUI.Toggle(new Rect(cx - 330, y, 400, 30), touch.visible, "  On-screen controls (touch)");
            y += 60;

            if (GUI.Button(new Rect(cx - 150, y, 300, 56), "Kick off", button) && homeIndex != awayIndex)
            {
                state = State.Loading;
                loadingFrames = 0;
            }
            y += 80;
            GUI.Label(new Rect(cx - 330, y, 660, 110),
                "Keyboard: arrows move · S pass / press · A lob / slide · D shoot / team press · W through ball / keeper · E sprint · C dribble · Q switch · Esc pause\n" +
                "Gamepad: A pass · B lob · X shoot · Y through · RB sprint · RT dribble · LB switch", new GUIStyle(normal) { wordWrap = true, fontSize = 13 });
        }

        void TeamPicker(Rect r, string label, ref int index)
        {
            GUI.Label(new Rect(r.x, r.y - 28, r.width, 26), label, normal);
            if (GUI.Button(new Rect(r.x, r.y, 40, r.height), "<", button)) index = (index + teams.Count - 1) % teams.Count;
            Panel(new Rect(r.x + 44, r.y, r.width - 88, r.height), new Color(1, 1, 1, 0.08f));
            GUI.Label(new Rect(r.x + 44, r.y, r.width - 88, r.height), teams[index].name, new GUIStyle(normal) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold });
            if (GUI.Button(new Rect(r.x + r.width - 40, r.y, 40, r.height), ">", button)) index = (index + 1) % teams.Count;
        }

        void DrawHud()
        {
            if (match == null) return;
            MatchData data = match.GetMatchData();
            ulong t = match.GetDisplayedMatchTime_ms();
            string time = ((int)(t / 60000.0)).ToString("00") + ":" + ((int)(t / 1000.0) % 60).ToString("00");
            float x = 20, y = 16;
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

            string message = match.GetMessageCaption();
            if (!string.IsNullOrEmpty(message))
            {
                float w = Screen.width / guiScale;
                GUI.Label(new Rect(0, 64, w, 40), message, big);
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
