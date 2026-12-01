// Port of src/onthepitch/match.{hpp,cpp}: the match loop (Match::Process), goals, ball/body and body/body
// collisions, possession bookkeeping, the in-game camera, the random sun and adboards.
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.
//
// What stays in the Runtime layer (Unity): scene nodes, the stadium/pitch/goal netting meshes, GUI (scoreboard,
// radar, messages), sounds, replays. The match exposes the state they need (camera, sun, crowd excitement, messages,
// sound events, phase/replay signals).
//
// Timing (MIGRATION_PLAN.md §3.12): the driver calls Process() every 10 ms, then PreparePutBuffers / FetchPutBuffers
// / Put with snapshot time = put time = GetIterations() * 10 (the original's gameSequenceInfo.timesRan *
// sequenceTime_ms). The original's wall clock bookkeeping (timeSincePrevious*) only fed presentation.
//
// Random numbers: every random() call of the original is kept in the same order, including the presentation ones
// (sun, adboards, camera shudder), because they share the gameplay random generator.

using System;
using System.Collections.Generic;
using GameplayFootball.Blunted;
using GameplayFootball.Utils;
using static GameplayFootball.Blunted.BluntMath;
using static GameplayFootball.GameDefines;
using static GameplayFootball.AIfunctions;
using static GameplayFootball.e_MatchPhase;
using static GameplayFootball.e_FunctionType;
using Vector3 = GameplayFootball.Blunted.Vector3;
using Quaternion = GameplayFootball.Blunted.Quaternion;

namespace GameplayFootball
{
    /// <summary>menutask.hpp SideSelection: which team (-1 = team 0, 1 = team 1, 0 = none) a controller plays for.</summary>
    public struct SideSelection
    {
        public int controllerID;
        public int side;
    }

    /// <summary>The loaded assets the original Match constructor fetched itself.</summary>
    public sealed class MatchAssets
    {
        public AnimCollection anims;
        /// <summary>optional; computed from anims when null</summary>
        public AnimPositionCache animPositionCache;
        /// <summary>media/objects/players/player.object (name "player", absolute local mode)</summary>
        public Node playerNode;
        /// <summary>media/objects/players/fullbody.object</summary>
        public Node fullbodyNode;
        public SortedDictionary<Vector3, Vector3> colorCoords;
        /// <summary>media/objects/stadiums/test/test.object, or null (SuperDebug pitch only / not available)</summary>
        public Node stadiumNode;
        /// <summary>media/textures/adboards/*.png</summary>
        public List<string> adboardFiles = new List<string>();
    }

    public sealed class Match : IHumanoidMatch, IBallMatchContext
    {
        const uint replaySize_ms = 10000;
        const int camPosSize = 150;

        readonly MatchData matchData;
        readonly Team[] teams = new Team[2];
        readonly Officials officials;
        readonly List<IHIDevice> controllers;

        // camera user settings
        float cameraUserZoom;
        float cameraUserHeight;
        float cameraUserFOV;
        float cameraUserAngleFactor;

        readonly AnimCollection anims;
        readonly AnimPositionCache animPositionCache;

        readonly Ball ball;

        readonly MentalImageHistory mentalImages = new MentalImageHistory();

        ulong iterations;
        ulong matchTime_ms;
        ulong actualTime_ms;
        ulong buf_matchTime_ms;
        ulong buf_actualTime_ms;
        ulong fetchedbuf_matchTime_ms;
        ulong fetchedbuf_actualTime_ms;
        ulong goalScoredTimer;

        ulong previousPutTime_ms;

        bool pause;
        e_MatchPhase matchPhase;
        bool inPlay;
        bool inSetPiece;
        bool goalScored; // true after goal scored, false again after next match state change
        bool ballIsInGoal;
        int lastGoalTeamID;
        Player lastGoalScorer;
        readonly int[] lastTouchTeamIDs = new int[(int)e_TouchType.e_TouchType_SIZE];
        int lastTouchTeamID;
        int bestPossessionTeamID;
        Player designatedPossessionPlayer;
        Player ballRetainer;

        bool gameOver;

        readonly ValueHistory possessionSideHistory;

        bool autoUpdateIngameCamera;

        // camera
        Quaternion cameraOrientation = Quaternion.Identity;
        Quaternion cameraNodeOrientation = Quaternion.Identity;
        Vector3 cameraNodePosition;
        float cameraFOV;
        float cameraNearCap;
        float cameraFarCap;

        readonly TemporalSmoother<Quaternion> buf_cameraOrientation = TemporalSmoothers.CreateQuaternion();
        readonly TemporalSmoother<Quaternion> buf_cameraNodeOrientation = TemporalSmoothers.CreateQuaternion();
        readonly TemporalSmoother<Vector3> buf_cameraNodePosition = TemporalSmoothers.CreateVector3();
        readonly TemporalSmoother<float> buf_cameraFOV = TemporalSmoothers.CreateFloat();
        float buf_cameraNearCap;
        float buf_cameraFarCap;
        Quaternion fetchedbuf_cameraOrientation = Quaternion.Identity;
        Quaternion fetchedbuf_cameraNodeOrientation = Quaternion.Identity;
        Vector3 fetchedbuf_cameraNodePosition;
        float fetchedbuf_cameraFOV;
        float fetchedbuf_cameraNearCap;
        float fetchedbuf_cameraFarCap;

        ulong lastBodyBallCollisionTime_ms;

        readonly LinkedList<Vector3> camPos = new LinkedList<Vector3>();

        Referee referee;

        float excitement;

        Vector3 previousBallPos;

        readonly float matchDurationFactor;
        readonly float matchDifficulty;

        // presentation state for the Runtime layer
        readonly float grassNormalRepeatMultiplier;
        Vector3 sunPosition;
        Vector3 sunColor;
        readonly Dictionary<MaterializedTriangleMesh, string> adboardAssignments = new Dictionary<MaterializedTriangleMesh, string>();
        string messageCaption = "";
        ulong messageCaptionRemoveTime_ms;
        float crowdGain01, crowdGain02; // before the audio volume setting

        // not sure about how signals work in this game at the moment (original comment)
        public event Action<Match> OnMatchPhaseChange;
        public event Action<Match> OnShortReplayMoment;
        public event Action<Match> OnExtendedReplayMoment;
        public event Action<Match> OnGameOver;
        /// <summary>A sound to play: name ("whistle_short", "whistle_long") and base gain (times audio_volume).</summary>
        public event Action<string, float> SoundEvent;
        public event Action<string, int> MessageEvent;

        readonly GameplayProfile gameplayProfile;
        readonly HumanoidSettings humanoidSettings;

        public GameplayProfile GetGameplayProfile() { return gameplayProfile; }
        public HumanoidSettings GetHumanoidSettings() { return humanoidSettings; }

        public Match(MatchData matchData, List<IHIDevice> controllers, MatchAssets assets, List<SideSelection> controllerSetup)
        {
            this.matchData = matchData;
            this.controllers = controllers ?? new List<IHIDevice>();

            iterations = 0;
            actualTime_ms = 0;
            buf_matchTime_ms = 0;
            buf_actualTime_ms = 0;
            goalScoredTimer = 0;

            matchDurationFactor = GameGlobals.GetConfiguration().GetReal("match_duration", 1.0f) * 0.2f + 0.05f;
            matchDifficulty = GameGlobals.GetConfiguration().GetReal("match_difficulty", 0.8f);

            // not in the original: the gameplay profile (classic = original behaviour)
            gameplayProfile = GameplayProfile.FromConfiguration();
            humanoidSettings = new HumanoidSettings { Profile = gameplayProfile };

            // ball
            ball = new Ball(this);
            ball.AudioVolume = GameGlobals.GetConfiguration().GetReal("audio_volume", 0.5f);

            // animation database
            anims = assets.anims;

            // cache animation positions
            animPositionCache = assets.animPositionCache ?? new AnimPositionCache(anims);

            designatedPossessionPlayer = null;

            // teams
            System.Diagnostics.Debug.Assert(matchData != null);
            teams[0] = new Team(0, this, matchData.GetTeamData(0));
            teams[1] = new Team(1, this, matchData.GetTeamData(1));
            teams[0].InitPlayers(assets.playerNode, assets.fullbodyNode, assets.colorCoords);
            teams[1].InitPlayers(assets.playerNode, assets.fullbodyNode, assets.colorCoords);

            List<Player> activePlayers = new List<Player>();
            teams[0].GetActivePlayers(activePlayers);
            designatedPossessionPlayer = activePlayers[0];
            ballRetainer = null;

            // officials ("media/objects/players/textures/referee_kit.png")
            officials = new Officials(this, assets.playerNode, assets.fullbodyNode, assets.colorCoords, anims);

            // camera
            cameraNodePosition = new Vector3(40, 0, 100);
            cameraUserZoom = GameGlobals.GetConfiguration().GetReal("camera_zoom", _default_CameraZoom);
            cameraUserHeight = GameGlobals.GetConfiguration().GetReal("camera_height", _default_CameraHeight);
            cameraUserFOV = GameGlobals.GetConfiguration().GetReal("camera_fov", _default_CameraFOV);
            cameraUserAngleFactor = GameGlobals.GetConfiguration().GetReal("camera_anglefactor", _default_CameraAngleFactor);

            autoUpdateIngameCamera = true;

            // stadium
            if (assets.stadiumNode != null) RandomizeAdboards(assets.stadiumNode, assets.adboardFiles);

            // pitch: GeneratePitch draws the mowing stripe width from the gameplay generator (the textures themselves
            // are generated by the Runtime layer, see ProceduralPitch)
            grassNormalRepeatMultiplier = (random(0, 1) > 0.5f) ? 1.0f : 0.5f;

            // sun
            SetRandomSunParams();

            // human gamers
            UpdateControllerSetup(controllerSetup);

            // match params
            matchTime_ms = 0;
            pause = false;
            inPlay = false;
            inSetPiece = false;
            goalScored = false;
            ballIsInGoal = false;
            lastGoalTeamID = 0;
            for (int i = 0; i < (int)e_TouchType.e_TouchType_SIZE; i++) lastTouchTeamIDs[i] = -1;
            lastTouchTeamID = -1;
            lastGoalScorer = null;
            bestPossessionTeamID = -1;
            SetMatchPhase(e_MatchPhase_PreMatch);

            previousPutTime_ms = 0;

            // everybody hates him, this poor bloke
            referee = new Referee(this);

            messageCaptionRemoveTime_ms = actualTime_ms + 5000;

            excitement = 0.0f;
            lastBodyBallCollisionTime_ms = 0;
            gameOver = false;

            possessionSideHistory = new ValueHistory(6000);
        }

        public void Exit()
        {
            teams[0].Exit();
            teams[1].Exit();
            mentalImages.Clear();
        }

        // ------------------------------------------------------------------------------------------- presentation

        public void SetRandomSunParams()
        {
            float brightness = 1.0f;

            Vector3 sunPos = new Vector3(-1.2f, 0.4f, 1.0f); // sane default
            float averageHeightMultiplier = 1.3f;
            float sunX = clamp(random(-1.7f, 1.7f), -1.0f, 1.0f);
            float sunY = clamp(random(-1.7f, 1.7f), -1.0f, 1.0f);
            sunPos = new Vector3(sunX, sunY, averageHeightMultiplier);
            sunPos.Normalize();
            if (random(0, 1) > 0.5f && sunPos.y > 0.25f) sunPos.y = -sunPos.y; // sun more often on (default) camera side (coming from front == clearer lighting on players)
            sunPosition = sunPos * 10000.0f;

            Vector3 sunColorNoon = new Vector3((float)0.9, (float)0.8, (float)1.0); sunColorNoon *= 1.4f;
            Vector3 sunColorDusk = new Vector3((float)1.4, (float)0.9, (float)0.7); sunColorDusk *= 1.2f;

            float noonBias = MathF.Pow(NormalizedClamp(sunPos.z, 0.5f, 1.0f), 1.2f);
            Vector3 color = sunColorNoon * noonBias + sunColorDusk * (1.0f - noonBias);

            float rx = random((float)-0.1, (float)0.1);
            float ry = random((float)-0.1, (float)0.1);
            float rz = random((float)-0.1, (float)0.1);
            Vector3 randomAddition = new Vector3(rx, ry, rz);
            randomAddition *= 1.2f;
            color += randomAddition;

            sunColor = color * brightness;
        }

        /// <summary>Puts a random adboard texture on every stadium mesh whose texture starts with "ad_placeholder".
        /// The original lists the directory in filesystem order; the port sorts the names.</summary>
        void RandomizeAdboards(Node stadiumNode, List<string> files)
        {
            List<string> adboardSurfaces = new List<string>(files);
            adboardSurfaces.Sort(StringComparer.Ordinal);
            if (adboardSurfaces.Count == 0) return;

            List<Geometry> stadiumGeoms = new List<Geometry>();
            stadiumNode.GetObjects(e_ObjectType.e_ObjectType_Geometry, stadiumGeoms, true);

            for (int g = 0; g < stadiumGeoms.Count; g++)
            {
                GeometryData adboardGeom = stadiumGeoms[g].GetGeometryData();
                if (adboardGeom == null) continue;
                List<MaterializedTriangleMesh> tmesh = adboardGeom.GetTriangleMeshesRef();
                for (int i = 0; i < tmesh.Count; i++)
                {
                    // the original's resource ident string is the file name (ResourceManager::Fetch: get_file_name)
                    string identString = tmesh[i].material.diffuseTexture != null ? StringUtils.get_file_name(tmesh[i].material.diffuseTexture) : null;
                    if (identString != null)
                    {
                        if (identString.StartsWith("ad_placeholder", StringComparison.Ordinal))
                        {
                            adboardAssignments[tmesh[i]] = adboardSurfaces[(int)MathF.Floor(random(0, adboardSurfaces.Count - 1.001f))];
                            tmesh[i].material.specular_amount = 0.2f;
                            tmesh[i].material.shininess = 0.1f;
                        }
                    }
                }
            }
        }

        /// <summary>Mowing stripe width for ProceduralPitch.Generate (1.0 or 0.5).</summary>
        public float GetGrassNormalRepeatMultiplier() { return grassNormalRepeatMultiplier; }
        public Vector3 GetSunPosition() { return sunPosition; }
        public Vector3 GetSunColor() { return sunColor; }
        public IReadOnlyDictionary<MaterializedTriangleMesh, string> GetAdboardAssignments() { return adboardAssignments; }
        public float GetExcitement() { return excitement; }
        /// <summary>crowd01 / crowd02 gains before multiplying by the audio volume</summary>
        public float GetCrowdGain(int index) { return index == 0 ? crowdGain01 : crowdGain02; }

        public void UpdateControllerSetup(List<SideSelection> sides)
        {
            // remove current gamers
            teams[0].DeleteHumanGamers();
            teams[1].DeleteHumanGamers();

            if (sides == null) return;

            // add new
            for (int i = 0; i < sides.Count; i++)
            {
                if (sides[i].side != 0)
                {
                    int teamID = (int)Math.Round(sides[i].side * 0.5 + 0.5, MidpointRounding.AwayFromZero);
                    teams[teamID].AddHumanGamer(controllers[sides[i].controllerID], (e_PlayerColor)i); // todo: proper color
                }
            }
        }

        public void SpamMessage(string msg, int time_ms = 3000)
        {
            messageCaption = msg;
            messageCaptionRemoveTime_ms = actualTime_ms + (ulong)time_ms;
            MessageEvent?.Invoke(msg, time_ms);
        }

        /// <summary>The caption shown by the GUI, or "" once its time is up.</summary>
        public string GetMessageCaption() { return messageCaptionRemoveTime_ms <= fetchedbuf_actualTime_ms ? "" : messageCaption; }

        internal void RaiseSoundEvent(string name, float gain) { SoundEvent?.Invoke(name, gain); }
        internal void RaiseMatchPhaseChange() { OnMatchPhaseChange?.Invoke(this); }

        // ------------------------------------------------------------------------------------------- accessors

        public int GetScore(int teamID) { return matchData.GetGoalCount(teamID); }
        public Ball GetBall() { return ball; }
        public Team GetTeam(int teamID) { return teams[teamID]; }

        public Player GetPlayer(int playerID)
        {
            for (int t = 0; t < 2; t++)
            {
                List<Player> all = teams[t].GetAllPlayers();
                for (int p = 0; p < all.Count; p++)
                {
                    if (all[p].GetID() == playerID) return all[p];
                }
            }
            System.Diagnostics.Debug.Assert(false); // shouldn't be here ;)
            return null;
        }

        public void GetAllTeamPlayers(int teamID, List<Player> players) { teams[teamID].GetAllPlayers(players); }
        public void GetActiveTeamPlayers(int teamID, List<Player> players) { teams[teamID].GetActivePlayers(players); }
        public void GetOfficialPlayers(List<PlayerBase> players) { officials.GetPlayers(players); }

        public AnimCollection GetAnimCollection() { return anims; }
        public AnimCollection GetAnims() { return anims; }

        public MentalImage GetMentalImage(int history_ms) { return mentalImages.GetMentalImage(history_ms); }
        public void UpdateLatestMentalImageBallPredictions() { mentalImages.UpdateLatestMentalImageBallPredictions(); }

        public void ResetSituation(Vector3 focusPos)
        {
            camPos.Clear();
            SetBallRetainer(null);
            SetGoalScored(false);
            mentalImages.Clear();
            goalScored = false;
            ballIsInGoal = false;
            for (int i = 0; i < (int)e_TouchType.e_TouchType_SIZE; i++) lastTouchTeamIDs[i] = -1;
            lastTouchTeamID = -1;
            lastGoalScorer = null;
            bestPossessionTeamID = -1;

            possessionSideHistory.Clear();

            lastBodyBallCollisionTime_ms = 0;

            ball.ResetSituation(focusPos);
            teams[0].ResetSituation(focusPos);
            teams[1].ResetSituation(focusPos);
        }

        public void Pause(bool doPause) { pause = doPause; }
        public bool GetPause() { return pause; }

        public void SetMatchPhase(e_MatchPhase newMatchPhase)
        {
            matchPhase = newMatchPhase;
            if (matchPhase == e_MatchPhase_1stHalf) matchTime_ms = 0;
            else if (matchPhase == e_MatchPhase_2ndHalf) matchTime_ms = 2700000;
            else if (matchPhase == e_MatchPhase_1stExtraTime) matchTime_ms = 5400000;
            else if (matchPhase == e_MatchPhase_2ndExtraTime) matchTime_ms = 6300000;
            else if (matchPhase == e_MatchPhase_Penalties) matchTime_ms = 7200000;

            if (matchPhase == e_MatchPhase_2ndHalf)
            {
                teams[0].RelaxFatigue(0.05f);
                teams[1].RelaxFatigue(0.05f);
            }
        }

        public e_MatchPhase GetMatchPhase() { return matchPhase; }

        public void StartPlay() { inPlay = true; }
        public void StopPlay() { inPlay = false; }
        public bool IsInPlay() { return inPlay; }

        public void StartSetPiece() { inSetPiece = true; }
        public void StopSetPiece() { inSetPiece = false; }
        public bool IsInSetPiece() { return inSetPiece; }
        public Referee GetReferee() { return referee; }
        public Officials GetOfficials() { return officials; }
        public RefereeBuffer GetRefereeBuffer() { return referee.GetBuffer(); }

        public void SetGoalScored(bool onOff) { if (onOff == false) ballIsInGoal = false; goalScored = onOff; }
        public bool IsGoalScored() { return goalScored; }
        public int GetLastGoalTeamID() { return lastGoalTeamID; }
        public Player GetLastGoalScorer() { return lastGoalScorer; }

        public void SetLastTouchTeamID(int id, e_TouchType touchType = e_TouchType.e_TouchType_Intentional_Kicked)
        {
            lastTouchTeamIDs[(int)touchType] = id;
            lastTouchTeamID = id;
            referee.BallTouched();
        }

        public int GetLastTouchTeamID(e_TouchType touchType) { return lastTouchTeamIDs[(int)touchType]; }
        public int GetLastTouchTeamID() { return lastTouchTeamID; }
        public Team GetLastTouchTeam(e_TouchType touchType) { return lastTouchTeamIDs[(int)touchType] != -1 ? teams[lastTouchTeamIDs[(int)touchType]] : null; }
        public Team GetLastTouchTeam() { return lastTouchTeamID != -1 ? teams[lastTouchTeamID] : teams[0]; }
        public Player GetLastTouchPlayer(e_TouchType touchType) { return GetLastTouchTeam(touchType) != null ? GetLastTouchTeam(touchType).GetLastTouchPlayer(touchType) : null; }
        public Player GetLastTouchPlayer() { return GetLastTouchTeam() != null ? GetLastTouchTeam().GetLastTouchPlayer() : null; }
        public float GetLastTouchBias(int decay_ms, ulong time_ms = 0) { return GetLastTouchTeam() != null ? GetLastTouchTeam().GetLastTouchBias(decay_ms, time_ms) : 0; }
        public bool IsBallInGoal() { return ballIsInGoal; }

        public int GetBestPossessionTeamID() { return bestPossessionTeamID; }
        public Player GetDesignatedPossessionPlayer() { return designatedPossessionPlayer; }
        public Player GetBallRetainer() { return ballRetainer; }
        public void SetBallRetainer(Player retainer) { ballRetainer = retainer; }

        public float GetAveragePossessionSide(int time_ms) { return possessionSideHistory.GetAverage((uint)time_ms); }

        public ulong GetIterations() { return iterations; }
        public ulong GetMatchTime_ms() { return matchTime_ms; }
        public ulong GetActualTime_ms() { return actualTime_ms; }
        /// <summary>The match clock as last shown by the GUI (fetchedbuf_matchTime_ms).</summary>
        public ulong GetDisplayedMatchTime_ms() { return fetchedbuf_matchTime_ms; }

        public void GameOver() { gameOver = true; }
        public bool IsGameOver() { return gameOver; }

        public void GetCameraParams(out float zoom, out float height, out float fov, out float angleFactor)
        {
            zoom = cameraUserZoom;
            height = cameraUserHeight;
            fov = cameraUserFOV;
            angleFactor = cameraUserAngleFactor;
        }

        public void SetCameraParams(float zoom, float height, float fov, float angleFactor)
        {
            cameraUserZoom = zoom;
            cameraUserHeight = height;
            cameraUserFOV = fov;
            cameraUserAngleFactor = angleFactor;
        }

        public void SetAutoUpdateIngameCamera(bool autoUpdate = true)
        {
            if (autoUpdate != autoUpdateIngameCamera)
            {
                camPos.Clear();
                autoUpdateIngameCamera = autoUpdate;
            }
        }

        /// <summary>The camera of the latest FetchPutBuffers: camera rotation (relative to its node), node rotation,
        /// node position, field of view (degrees), near and far capping.</summary>
        public void GetCamera(out Quaternion orientation, out Quaternion nodeOrientation, out Vector3 nodePosition, out float fov, out float nearCap, out float farCap)
        {
            orientation = fetchedbuf_cameraOrientation;
            nodeOrientation = fetchedbuf_cameraNodeOrientation;
            nodePosition = fetchedbuf_cameraNodePosition;
            fov = fetchedbuf_cameraFOV;
            nearCap = fetchedbuf_cameraNearCap;
            farCap = fetchedbuf_cameraFarCap;
        }

        public MatchData GetMatchData() { return matchData; }
        public float GetMatchDurationFactor() { return matchDurationFactor; }
        public float GetMatchDifficulty() { return matchDifficulty; }
        public List<Vector3> GetAnimPositionCache(Animation anim) { return animPositionCache.Get(anim); }
        public ulong GetPreviousPutTime_ms() { return previousPutTime_ms; }
        public int GetReplaySize_ms() { return (int)replaySize_ms; }
        public int GetReplayCamCount() { return 4; }

        // ------------------------------------------------------------------------------------------- camera

        public void UpdateIngameCamera()
        {
            float fov;
            float zoom;
            float height;

            fov = 0.5f + cameraUserFOV * 0.5f;
            zoom = cameraUserZoom;
            height = cameraUserHeight * 1.5f;

            float playerBias = 0.6f;
            Vector3 ballPos = ball.Predict(0) * (1.0f - playerBias) + GetDesignatedPossessionPlayer().GetPosition() * playerBias;
            // look in possession player's direction
            ballPos += GetDesignatedPossessionPlayer().GetDirectionVec() * 1.0f;
            // look in possession team's attacking direction
            ballPos += new Vector3(((teams[0].GetFadingTeamPossessionAmount() - 1.0f) * -teams[0].GetSide() + (teams[1].GetFadingTeamPossessionAmount() - 1.0f) * -teams[1].GetSide()) * 4.0f, 0, 0);

            ballPos.z *= 0.1f;

            float maxW = (float)(pitchHalfW * 0.84f * (1.0 / (zoom + 0.01f)));
            float maxH = (float)(pitchHalfH * 0.60f * (1.0 / (zoom + 0.01f)) * (height * 0.75f + 0.25f));
            if (MathF.Abs(ballPos.x) > maxW) ballPos.x = maxW * signSide(ballPos.x);
            if (MathF.Abs(ballPos.y) > maxH) ballPos.y = maxH * signSide(ballPos.y);

            float shudderX = random(-0.1f, 0.1f);
            float shudderY = random(-0.1f, 0.1f);
            Vector3 shudder = new Vector3(shudderX, shudderY, 0) * (ball.GetMovement().GetLength() * 0.8f + 6.0f);
            shudder *= 0.2f;
            camPos.AddLast(ballPos + shudder * ((float)camPos.Count / (float)camPosSize));
            if (camPos.Count > camPosSize) camPos.RemoveFirst();

            Vector3 average = new Vector3();
            float count = 0;
            float indexSize = camPos.Count;
            int index = 0;
            for (LinkedListNode<Vector3> camIter = camPos.First; camIter != null; camIter = camIter.Next)
            {
                float weight = MathF.Sin((index / indexSize - 0.3f) * 1.4f * pi) * 0.5f + 0.5f; // healthy mix of latest & middle
                weight *= MathF.Pow(1.0f - index / indexSize, 0.3f); // sharp cutoff @ latest (because cameraperson can't 'foresee' the current moment that fast)
                average += camIter.Value * weight;
                count += weight;
                index++;
            }

            average /= count;

            float angleFac = 1.0f - cameraUserAngleFactor * 0.4f; // 0.0 == 90 degrees max, 1.0 == sideline view

            // normal cam (camMethod 1 == wide; the original's birds-eye / tele variants are disabled)

            if (!IsGoalScored() || (IsGoalScored() && goalScoredTimer < 1000))
            {
                // wide cam
                zoom = (0.6f + zoom * 1.0f) * (1.0f / fov);
                height = 4.0f + height * 10;

                float distRot = average.y / 800.0f;

                cameraOrientation.SetAngleAxis(distRot + (0.42f - height * 0.01f) * pi, new Vector3(1, 0, 0));
                cameraNodeOrientation.SetAngleAxis((-average.x / pitchHalfW) * (1.0f - angleFac) * 0.25f * pi * 1.24f, new Vector3(0, 0, 1));
                cameraNodePosition = average * new Vector3(1.0f * (1.0f - cameraUserAngleFactor * 0.2f) * (1.0f - cameraUserZoom * 0.3f), 0.9f - cameraUserZoom * 0.3f, 0.2f) + new Vector3(0, -41.4f - (cameraUserFOV * 3.7f) + MathF.Pow(height, 1.2f) * 0.46f, 10.0f + height) * zoom;
                cameraFOV = (fov * 28.0f) - (cameraNodePosition.y / 30.0f);
                cameraNearCap = cameraNodePosition.z;
                cameraFarCap = 200;
            }
            else
            {
                // scorer cam
                Vector3 targetPos = ball.Predict(0).Get2D();
                if (lastGoalScorer != null)
                {
                    targetPos = lastGoalScorer.GetPosition();
                }

                float rot = (float)goalScoredTimer * 0.0005f;
                cameraOrientation.SetAngleAxis(0.45f * pi, new Vector3(1, 0, 0));
                cameraNodeOrientation.SetAngleAxis(rot, new Vector3(0, 0, 1));
                cameraNodePosition = targetPos + new Vector3(0, -1, 0).GetRotated2D(rot) * 15.0f + new Vector3(0, 0, 3);
                cameraFOV = 35.0f;

                cameraNearCap = 1;
                cameraFarCap = 220;

                if (goalScoredTimer == 6000)
                {
                    pause = true;
                    OnExtendedReplayMoment?.Invoke(this);
                }
            }
        }

        public void FollowCamera(ref Quaternion orientation, ref Quaternion nodeOrientation, ref Vector3 position, ref float FOV, Vector3 targetPosition, float zoom)
        {
            orientation.SetAngleAxis(0.4f * pi, new Vector3(1, 0, 0));
            nodeOrientation.SetAngleAxis((float)(targetPosition.GetAngle2D() + 1.5 * pi), new Vector3(0, 0, 1));
            position = targetPosition - targetPosition.Get2D().GetNormalized(new Vector3(0, -1, 0)) * 10 * (1.0f / zoom) + new Vector3(0, 0, 3);
            FOV = 60.0f;
        }

        /// <summary>Replay camera (the Runtime replay player calls this with the replayed ball position).</summary>
        public void SetReplayCamera(int camType, Vector3 target, float modifierValue)
        {
            switch (camType)
            {
                // default wide view
                case 0:
                    {
                        float zoom = 1.0f + modifierValue * 0.5f;
                        cameraFOV = 30 * zoom;
                        cameraNodePosition = new Vector3(target.x, target.y - 50.0f, 20.0f);
                        cameraOrientation.SetAngleAxis(0.37f * pi, new Vector3(1, 0, 0));
                        cameraNodeOrientation = Quaternion.Identity;
                        cameraNearCap = 20.0f;
                        cameraFarCap = 250.0f;
                    }
                    break;

                // behind goal
                case 1:
                    {
                        int side = -1;
                        if (target.x > 0) side = 1;
                        float zoom = 1.0f + modifierValue * 0.5f;
                        cameraNodePosition = new Vector3(70 * side, -30, 20);
                        float targetDist = clamp((cameraNodePosition - target).GetLength() / 100.0f, 0.2f, 1.0f);
                        cameraFOV = (56 - targetDist * 50) * zoom;
                        cameraOrientation.SetAngleAxis((0.3f + targetDist * 0.15f) * pi, new Vector3(1, 0, 0));
                        cameraNodeOrientation.SetAngleAxis((target - cameraNodePosition).GetAngle2D() + 1.5f * pi, new Vector3(0, 0, 1));
                        cameraNearCap = 20.0f;
                        cameraFarCap = 250.0f;
                    }
                    break;

                // close, rotateable
                case 2:
                    {
                        float rot = modifierValue * pi;
                        cameraNodePosition = target + new Vector3(MathF.Sin(rot), MathF.Cos(rot), 0.18f) * 10;
                        cameraFOV = 30;
                        cameraOrientation.SetAngleAxis(0.45f * pi, new Vector3(1, 0, 0));
                        cameraNodeOrientation.SetAngleAxis((target - cameraNodePosition).GetAngle2D() + 1.5f * pi, new Vector3(0, 0, 1));
                        cameraNearCap = 1.0f;
                        cameraFarCap = 250.0f;
                    }
                    break;

                // birds-eye
                case 3:
                    {
                        cameraNodePosition = target + new Vector3(0, 0, 40 + modifierValue * 20);
                        cameraFOV = 30;
                        cameraOrientation = Quaternion.Identity;
                        cameraNodeOrientation = Quaternion.Identity;
                        cameraNearCap = 10.0f;
                        cameraFarCap = 100.0f;
                    }
                    break;
            }

            // the replay view shows these directly
            fetchedbuf_cameraOrientation = cameraOrientation;
            fetchedbuf_cameraNodeOrientation = cameraNodeOrientation;
            fetchedbuf_cameraNodePosition = cameraNodePosition;
            fetchedbuf_cameraFOV = cameraFOV;
            fetchedbuf_cameraNearCap = cameraNearCap;
            fetchedbuf_cameraFarCap = cameraFarCap;
        }

        // ------------------------------------------------------------------------------------------- THE SPICE

        public void Process()
        {
            // debug: F1 picks a new sun (it is also the keyboard's "select" button by default)
            if (UserEventManager.GetInstance().GetKeyboardState(SDLKeys.SDLK_F1))
            {
                SetRandomSunParams();
                UserEventManager.GetInstance().SetKeyboardState(SDLKeys.SDLK_F1, false);
            }

            if (gameOver)
            {
                OnGameOver?.Invoke(this);
            }

            if (!pause)
            {
                if (IsInPlay())
                {
                    CheckBallCollisions();
                }

                // HIJ IS EEN HONDELUUUL
                referee.Process();

                // ball
                previousBallPos = ball.Predict(0);
                ball.Process();

                // create mental images for the AI to use
                mentalImages.TakeSnapshot(this);

                // obvious
                teams[0].UpdateSwitch();
                teams[1].UpdateSwitch();
                teams[0].Process();
                teams[1].Process();
                officials.Process();

                teams[0].UpdatePossessionStats();
                teams[1].UpdatePossessionStats();
                CalculateBestPossessionTeamID();

                if (GetBallRetainer() == null)
                {
                    int bestTeamID = GetBestPossessionTeamID();
                    if (bestTeamID != -1)
                    {
                        Player candidate = teams[GetBestPossessionTeamID()].GetDesignatedTeamPossessionPlayer();
                        if (candidate != GetDesignatedPossessionPlayer())
                        {
                            uint designatedTime = (uint)GetDesignatedPossessionPlayer().GetTimeNeededToGetToBall_ms();
                            uint candidateTime = (uint)candidate.GetTimeNeededToGetToBall_ms();
                            float timeRating = (float)(candidateTime + 10) / (float)(designatedTime + 10);
                            if (timeRating < 0.85f) designatedPossessionPlayer = candidate;
                        }
                    }
                    else
                    {
                        // just stick with current team
                        designatedPossessionPlayer = teams[GetDesignatedPossessionPlayer().GetTeamID()].GetDesignatedTeamPossessionPlayer();
                    }
                }
                else
                {
                    designatedPossessionPlayer = GetBallRetainer();
                }

                CheckHumanoidCollisions();

                // crowd excitement

                if (GetBestPossessionTeamID() != -1)
                {
                    float cur_excitement;
                    if (!IsGoalScored())
                    {
                        if (IsInPlay())
                        {
                            float distance = (new Vector3(pitchHalfW * -teams[GetBestPossessionTeamID()].GetSide(), 0, 0) - GetPlayer(teams[GetBestPossessionTeamID()].GetBestPossessionPlayerID()).GetPosition()).GetLength();
                            distance = clamp(distance / 80.0f, 0.3f, 0.7f);
                            cur_excitement = 1.0f - distance;
                            cur_excitement = MathF.Pow(cur_excitement, 1.2f);
                        }
                        else
                        {
                            cur_excitement = 0.2f;
                        }
                    }
                    else
                    {
                        cur_excitement = 1.0f;
                    }
                    if (cur_excitement > excitement)
                    {
                        // fast rise
                        excitement = clamp(excitement * 0.98f + cur_excitement * 0.02f, 0.0f, 1.0f);
                    }
                    else
                    {
                        // slow decay
                        excitement = clamp(excitement * 0.998f + cur_excitement * 0.002f, 0.0f, 1.0f);
                    }
                    crowdGain01 = (excitement) * 0.5f;
                    crowdGain02 = clamp((excitement - 0.3f) * 1.43f, 0.0f, 1.0f) * 0.5f;
                }

                // time

                if (IsInPlay() && !IsInSetPiece()) matchTime_ms = (ulong)((float)matchTime_ms + 10 * (1.0f / matchDurationFactor)); // C++: unsigned long += float
                actualTime_ms += 10;
                if (IsGoalScored()) goalScoredTimer += 10; else goalScoredTimer = 0;

                if (IsInPlay() && !IsInSetPiece()) GetMatchData().AddPossessionTime_10ms(designatedPossessionPlayer.GetTeamID());

                // check for goals

                bool t1goal = CheckForGoal(teams[0].GetSide());
                bool t2goal = CheckForGoal(teams[1].GetSide());
                if (t1goal) ballIsInGoal = true;
                if (t2goal) ballIsInGoal = true;
                if (IsInPlay())
                {
                    if (t1goal)
                    {
                        matchData.SetGoalCount(teams[1].GetID(), matchData.GetGoalCount(1) + 1);
                        goalScored = true;
                        lastGoalTeamID = teams[1].GetID();
                        teams[1].GetController().UpdateTactics();
                    }
                    if (t2goal)
                    {
                        matchData.SetGoalCount(teams[0].GetID(), matchData.GetGoalCount(0) + 1);
                        goalScored = true;
                        lastGoalTeamID = teams[0].GetID();
                        teams[0].GetController().UpdateTactics();
                    }
                    if (t1goal || t2goal)
                    {
                        // find out who scored
                        bool ownGoal = true;
                        if (GetLastTouchTeamID(e_TouchType.e_TouchType_Intentional_Kicked) == GetLastGoalTeamID() || GetLastTouchTeamID(e_TouchType.e_TouchType_Intentional_Nonkicked) == GetLastGoalTeamID()) ownGoal = false;

                        if (!ownGoal)
                        {
                            lastGoalScorer = teams[GetLastGoalTeamID()].GetLastTouchPlayer();
                            if (lastGoalScorer != null)
                            {
                                SpamMessage("GOAL for " + matchData.GetTeamData(GetLastGoalTeamID()).GetName() + "! " + lastGoalScorer.GetPlayerData().GetLastName() + " scores!", 4000);
                            }
                            else
                            {
                                SpamMessage("GOAL!!!", 4000);
                            }
                        }
                        else
                        { // own goal
                            lastGoalScorer = teams[Math.Abs(GetLastGoalTeamID() - 1)].GetLastTouchPlayer();
                            if (lastGoalScorer != null)
                            {
                                SpamMessage("OWN GOAL! " + lastGoalScorer.GetPlayerData().GetLastName() + " is so unlucky!", 4000);
                            }
                            else
                            {
                                SpamMessage("It's an OWN GOAL! oh noes!", 4000);
                            }
                        }
                    }
                }

                // average possession side

                if (IsInPlay())
                {
                    if (GetBestPossessionTeamID() >= 0)
                    {
                        float sideValue = 0;
                        sideValue += (GetTeam(0).GetFadingTeamPossessionAmount() - 0.5f) * GetTeam(0).GetSide();
                        sideValue += (GetTeam(1).GetFadingTeamPossessionAmount() - 0.5f) * GetTeam(1).GetSide();
                        possessionSideHistory.Insert(sideValue);
                    }
                }

                if (GetReferee().GetBuffer().active == true &&
                    (GetReferee().GetCurrentFoulType() == 2 || GetReferee().GetCurrentFoulType() == 3) &&
                    GetReferee().GetBuffer().stopTime < unchecked(GetActualTime_ms() - 1000))
                {
                    if (GetReferee().GetBuffer().prepareTime > GetActualTime_ms())
                    { // FOUL, film referee
                        SetAutoUpdateIngameCamera(false);
                        FollowCamera(ref cameraOrientation, ref cameraNodeOrientation, ref cameraNodePosition, ref cameraFOV, officials.GetReferee().GetPosition() + new Vector3(0, 0, 0.8f), 1.5f);
                        cameraNearCap = 1;
                        cameraFarCap = 220;
                        if (officials.GetReferee().GetCurrentFunctionType() == e_FunctionType_Special) referee.AlterSetPiecePrepareTime(GetActualTime_ms() + 1000);
                    }
                    else
                    { // back to normal
                        SetAutoUpdateIngameCamera(true);
                    }
                }
            } // end if !pause

            if (autoUpdateIngameCamera) UpdateIngameCamera();

            if (!pause)
            {
                uint zoomTime = 2000;
                uint startTime = 0;
                if (actualTime_ms < zoomTime + startTime)
                { // nice effect at the start
                    Quaternion initialOrientation = Quaternion.Identity;
                    initialOrientation.SetAngleAxis(0.0f * pi, new Vector3(1, 0, 0));
                    Quaternion zOrientation = Quaternion.Identity;
                    initialOrientation = zOrientation * initialOrientation;

                    Vector3 initialPosition = new Vector3(0.0f, 0.0f, 60.0f);

                    int subTime = (int)clamp(actualTime_ms - startTime, 0, zoomTime);
                    float bias = subTime / (float)(zoomTime);
                    bias *= pi;
                    bias = MathF.Sin(bias - 0.5f * pi) * -0.5f + 0.5f;

                    cameraOrientation = cameraOrientation.GetSlerped(bias, Quaternion.Identity);
                    cameraNodeOrientation = cameraNodeOrientation.GetSlerped(bias, initialOrientation);
                    cameraNodePosition = cameraNodePosition * (1.0f - bias) + initialPosition * bias;
                    cameraFOV = cameraFOV * (1.0f - bias) + 40 * bias;
                    cameraNearCap = cameraNearCap * (1.0f - bias) + 2.0f * bias;
                }
            } // end if !pause

            iterations++;
        }

        public void PreparePutBuffers(ulong snapshotTime_ms)
        {
            if (!GetPause())
            {
                teams[0].PreparePutBuffers(snapshotTime_ms);
                teams[1].PreparePutBuffers(snapshotTime_ms);
                officials.PreparePutBuffers(snapshotTime_ms);
            }

            buf_cameraOrientation.SetValue(cameraOrientation, snapshotTime_ms);
            buf_cameraNodeOrientation.SetValue(cameraNodeOrientation, snapshotTime_ms);
            buf_cameraNodePosition.SetValue(cameraNodePosition, snapshotTime_ms);
            buf_cameraFOV.SetValue(cameraFOV, snapshotTime_ms);
            buf_cameraNearCap = cameraNearCap;
            buf_cameraFarCap = cameraFarCap;

            buf_matchTime_ms = matchTime_ms;
            buf_actualTime_ms = actualTime_ms;
        }

        public void FetchPutBuffers(ulong putTime_ms)
        {
            if (GetIterations() < 1) return; // no processes done yet

            previousPutTime_ms = putTime_ms;

            fetchedbuf_matchTime_ms = buf_matchTime_ms;
            fetchedbuf_actualTime_ms = buf_actualTime_ms;

            fetchedbuf_cameraOrientation = buf_cameraOrientation.GetValue(putTime_ms);
            fetchedbuf_cameraNodeOrientation = buf_cameraNodeOrientation.GetValue(putTime_ms);
            fetchedbuf_cameraNodePosition = buf_cameraNodePosition.GetValue(putTime_ms);
            fetchedbuf_cameraFOV = buf_cameraFOV.GetValue(putTime_ms);
            fetchedbuf_cameraNearCap = buf_cameraNearCap;
            fetchedbuf_cameraFarCap = buf_cameraFarCap;

            if (!GetPause())
            {
                teams[0].FetchPutBuffers(putTime_ms);
                teams[1].FetchPutBuffers(putTime_ms);
                officials.FetchPutBuffers(putTime_ms);
            }
        }

        public void Put()
        {
            if (GetIterations() < 2) return; // no processes done yet

            if (!GetPause())
            {
                teams[0].Put();
                teams[1].Put();
                officials.Put();
            }
        }

        /// <summary>One 10 ms step: Process, then the put cycle (MIGRATION_PLAN.md §3.12).</summary>
        public void Step()
        {
            Process();
            ulong snapshotTime_ms = GetIterations() * 10;
            PreparePutBuffers(snapshotTime_ms);
            FetchPutBuffers(snapshotTime_ms);
            Put();
        }

        // ------------------------------------------------------------------------------------------- rules / physics

        bool CheckForGoal(int side)
        {
            if (MathF.Abs(ball.Predict(10).x) < pitchHalfW - 1.0) return false;

            Line line = new Line();
            line.SetVertex(0, previousBallPos);
            line.SetVertex(1, ball.Predict(0));

            float goalX = (pitchHalfW + lineHalfW + 0.11f) * side;
            Triangle goal1 = new Triangle();
            goal1.SetVertex(0, new Vector3(goalX, 3.7f, 0));
            goal1.SetVertex(1, new Vector3(goalX, -3.7f, 0));
            goal1.SetVertex(2, new Vector3(goalX, 3.7f, 2.5f));
            goal1.SetNormals(new Vector3(-side, 0, 0));
            Triangle goal2 = new Triangle();
            goal2.SetVertex(0, new Vector3(goalX, -3.7f, 0));
            goal2.SetVertex(1, new Vector3(goalX, -3.7f, 2.5f));
            goal2.SetVertex(2, new Vector3(goalX, 3.7f, 2.5f));
            goal2.SetNormals(new Vector3(-side, 0, 0));

            bool intersect = goal1.IntersectsLine(line, out Vector3 intersectVec);
            if (!intersect)
            {
                intersect = goal2.IntersectsLine(line, out intersectVec);
            }

            // extra check: ball could have gone 'in' via the side netting, if line begin == inside pitch, but outside of
            // post, and line end == in goal. disallow!
            if (MathF.Abs(previousBallPos.y) > 3.7 && MathF.Abs(previousBallPos.x) > pitchHalfW - lineHalfW - 0.11) return false;

            return intersect;
        }

        void CalculateBestPossessionTeamID()
        {
            if (GetBallRetainer() != null)
            {
                int retainTeamID = GetBallRetainer().GetTeamID();
                bestPossessionTeamID = retainTeamID;
            }
            else
            {
                int[] bestTime_ms = { 100000, 100000 };
                for (int teamID = 0; teamID < 2; teamID++)
                {
                    bestTime_ms[teamID] = teams[teamID].GetTimeNeededToGetToBall_ms();
                }

                if (bestTime_ms[0] < bestTime_ms[1]) bestPossessionTeamID = 0;
                else if (bestTime_ms[0] > bestTime_ms[1]) bestPossessionTeamID = 1;
                else if (bestTime_ms[0] == bestTime_ms[1]) bestPossessionTeamID = -1;
            }
        }

        struct PlayerBounce
        {
            public Player opp;
            public float force;
        }

        void CheckHumanoidCollisions()
        {
            List<Player> players = new List<Player>();

            GetTeam(0).GetActivePlayers(players);
            GetTeam(1).GetActivePlayers(players);

            // outer vectors index == players[] index
            List<List<PlayerBounce>> playerBounces = new List<List<PlayerBounce>>();

            // insert an empty entry for every player
            for (int i1 = 0; i1 < players.Count; i1++) playerBounces.Add(new List<PlayerBounce>());

            // check each combination of humanoids once
            for (int i1 = 0; i1 < players.Count - 1; i1++)
            {
                for (int i2 = i1 + 1; i2 < players.Count; i2++)
                {
                    CheckHumanoidCollision(players[i1], players[i2], playerBounces[i1], playerBounces[i2]);
                }
            }

            // do bouncy magic
            for (int i1 = 0; i1 < players.Count; i1++)
            {
                float totalForce = 0.0f;

                for (int i2 = 0; i2 < playerBounces[i1].Count; i2++)
                {
                    totalForce += playerBounces[i1][i2].force;
                }

                if (totalForce > 0.0f)
                {
                    Vector3 bounceVec = new Vector3();
                    for (int i2 = 0; i2 < playerBounces[i1].Count; i2++)
                    {
                        PlayerBounce bounce = playerBounces[i1][i2];
                        bounceVec += (bounce.opp.GetMovement() - players[i1].GetMovement()) * bounce.force * (bounce.force / totalForce);
                    }

                    // okay, accumulated all, now distribute them in normalized fashion
                    players[i1].OffsetPosition(bounceVec * 0.01f * 1.0f);
                }
            }
        }

        void CheckHumanoidCollision(Player p1, Player p2, List<PlayerBounce> p1Bounce, List<PlayerBounce> p2Bounce)
        {
            float distanceFactor = 0.72f;
            float bouncePlayerRadius = 0.5f * distanceFactor;
            float similarPlayerRadius = 0.8f * distanceFactor;
            float similarExp = 0.2f;
            float similarForceFactor = 0.25f; // 0.5f would be the full effect

            Vector3 p1pos = p1.GetPosition();
            Vector3 p2pos = p2.GetPosition();

            float distance = (p1pos - p2pos).GetLength();

            float bounceBias = 0.0f;
            Vector3 bounceVec = new Vector3();
            float p1backFacing = 0.5f;
            float p2backFacing = 0.5f;

            if (distance < bouncePlayerRadius * 2.0f ||
                distance < (bouncePlayerRadius + similarPlayerRadius) * 2.0f)
            {
                bounceVec = (p1pos - p2pos).GetNormalized(new Vector3(0, -1, 0));

                // back facing
                Vector3 p1facing = p1.GetDirectionVec().GetRotated2D(p1.GetRelBodyAngle() * 0.7f);
                Vector3 p2facing = p2.GetDirectionVec().GetRotated2D(p2.GetRelBodyAngle() * 0.7f);
                p1backFacing = clamp(p1facing.GetDotProduct(bounceVec) * 0.5f + 0.5f, 0.0f, 1.0f); // 0 .. 1 == worst .. best
                p2backFacing = clamp(p2facing.GetDotProduct(-bounceVec) * 0.5f + 0.5f, 0.0f, 1.0f);

                if (distance < bouncePlayerRadius * 2.0f)
                {
                    bounceBias += p1backFacing * 0.8f;
                    bounceBias -= p2backFacing * 0.8f;

                    // velocity, faster is worse
                    float p1velocity = p1.GetFloatVelocity();
                    float p2velocity = p2.GetFloatVelocity();
                    bounceBias -= clamp(((p1velocity - p2velocity) / sprintVelocity) * 0.2f, -0.2f, 0.2f);

                    if (p1.TouchPending() && p1.GetCurrentFunctionType() == e_FunctionType_Interfere) bounceBias += 0.1f + 0.4f * p1.GetStat("technical_standingtackle");
                    if (p1.TouchPending() && p1.GetCurrentFunctionType() == e_FunctionType_Sliding) bounceBias += 0.1f + 0.4f * p1.GetStat("technical_slidingtackle");
                    if (p2.TouchPending() && p2.GetCurrentFunctionType() == e_FunctionType_Interfere) bounceBias -= 0.1f + 0.4f * p2.GetStat("technical_standingtackle");
                    if (p2.TouchPending() && p2.GetCurrentFunctionType() == e_FunctionType_Sliding) bounceBias -= 0.1f + 0.4f * p2.GetStat("technical_slidingtackle");

                    if (p1 == GetDesignatedPossessionPlayer()) bounceBias += 0.4f;
                    if (p2 == GetDesignatedPossessionPlayer()) bounceBias -= 0.4f;

                    // closest to ball
                    if (p1 == p1.GetTeam().GetDesignatedTeamPossessionPlayer() &&
                        p2 == p2.GetTeam().GetDesignatedTeamPossessionPlayer())
                    {
                        float p1BallDistance = (GetBall().Predict(10).Get2D() - p1.GetPosition()).GetLength();
                        float p2BallDistance = (GetBall().Predict(10).Get2D() - p2.GetPosition()).GetLength();
                        float ballDistanceDiffFactor = clamp(Math.Min(p2BallDistance, 1.2f) - Math.Min(p1BallDistance, 1.2f), -0.6f, 0.6f) * 1.0f; // std::min is cap so difference won't matter if ball is far away
                        bounceBias += ballDistanceDiffFactor;
                    }

                    bounceBias += p1.GetStat("physical_balance") * 1.0f;
                    bounceBias -= p2.GetStat("physical_balance") * 1.0f;
                    if (gameplayProfile.UseBodyMass) bounceBias += clamp((p1.GetMass() - p2.GetMass()) / 40.0f, -0.35f, 0.35f); // not in the original: heavier wins the shoulder

                    bounceBias = clamp(bounceBias, -1.0f, 1.0f);
                    bounceBias *= 0.5f;

                    // convert bounceBias to 0 .. 1 instead of -1 .. 1
                    float bounceBias0to1 = bounceBias * 0.5f + 0.5f;

                    Vector3 offset1 = (p1pos - p2pos).GetNormalized(0) * (bouncePlayerRadius - distance * 0.5f) * (1.0f - bounceBias0to1) * 2.0f;
                    Vector3 offset2 = (p2pos - p1pos).GetNormalized(0) * (bouncePlayerRadius - distance * 0.5f) * bounceBias0to1 * 2.0f;

                    // make players snap to the side of opponents (rather, just a bit in front of them too)

                    if (GetDesignatedPossessionPlayer() == p2 && p2.HasPossession())
                    {
                        Vector3 p2_leftside = p2pos + p2.GetDirectionVec().GetRotated2D(0.3f * pi) * bouncePlayerRadius * 2;
                        Vector3 p2_rightside = p2pos + p2.GetDirectionVec().GetRotated2D(-0.3f * pi) * bouncePlayerRadius * 2;
                        float p1_to_p2_left = (p1pos - p2_leftside).GetLength();
                        float p1_to_p2_right = (p1pos - p2_rightside).GetLength();
                        Vector3 p2side = p1_to_p2_left < p1_to_p2_right ? p2_leftside : p2_rightside;
                        offset1 += (p2side - p1pos).GetNormalizedMax(0.01f) * p1.GetStat("physical_balance") * 0.3f;
                    }
                    else if (GetDesignatedPossessionPlayer() == p1 && p1.HasPossession())
                    {
                        Vector3 p1_leftside = p1pos + p1.GetDirectionVec().GetRotated2D(0.3f * pi) * bouncePlayerRadius * 2;
                        Vector3 p1_rightside = p1pos + p1.GetDirectionVec().GetRotated2D(-0.3f * pi) * bouncePlayerRadius * 2;
                        float p2_to_p1_left = (p2pos - p1_leftside).GetLength();
                        float p2_to_p1_right = (p2pos - p1_rightside).GetLength();
                        Vector3 p1side = p2_to_p1_left < p2_to_p1_right ? p1_leftside : p1_rightside;
                        offset2 += (p1side - p2pos).GetNormalizedMax(0.01f) * p2.GetStat("physical_balance") * 0.3f;
                    }

                    // can not bump faster than sprint
                    offset1.NormalizeMax(sprintVelocity * 0.01f);
                    offset2.NormalizeMax(sprintVelocity * 0.01f);

                    p1.OffsetPosition(offset1);
                    p2.OffsetPosition(offset2);
                }

                // take over each others movement a bit (precalc phase)

                float similarBias = 0.0f;

                if (similarForceFactor > 0.0f && distance < (bouncePlayerRadius + similarPlayerRadius) * 2.0f)
                {
                    float shellDistance = Math.Max(0.0f, distance - bouncePlayerRadius * 2.0f);

                    similarBias += p1backFacing * 0.8f;
                    similarBias -= p2backFacing * 0.8f;

                    // velocity, faster is worse
                    float p1velocity = p1.GetFloatVelocity();
                    float p2velocity = p2.GetFloatVelocity();
                    similarBias -= clamp(((p1velocity - p2velocity) / sprintVelocity) * 0.2f, -0.2f, 0.2f);

                    if (p1 == GetDesignatedPossessionPlayer()) similarBias += 0.6f;
                    if (p2 == GetDesignatedPossessionPlayer()) similarBias -= 0.6f;

                    // closest to ball
                    if (p1 == p1.GetTeam().GetDesignatedTeamPossessionPlayer() &&
                        p2 == p2.GetTeam().GetDesignatedTeamPossessionPlayer())
                    {
                        float p1BallDistance = (GetBall().Predict(10).Get2D() - p1.GetPosition()).GetLength();
                        float p2BallDistance = (GetBall().Predict(10).Get2D() - p2.GetPosition()).GetLength();
                        float ballDistanceDiffFactor = clamp(Math.Min(p2BallDistance, 1.2f) - Math.Min(p1BallDistance, 1.2f), -0.6f, 0.6f) * 1.0f;
                        similarBias += ballDistanceDiffFactor;
                    }

                    similarBias += p1.GetStat("physical_balance") * 1.0f;
                    similarBias -= p2.GetStat("physical_balance") * 1.0f;
                    if (gameplayProfile.UseBodyMass) similarBias += clamp((p1.GetMass() - p2.GetMass()) / 40.0f, -0.35f, 0.35f); // not in the original

                    similarBias = clamp(similarBias, -1.0f, 1.0f);
                    similarBias *= 0.9f;

                    float similarForce = clamp(1.0f - (shellDistance / (similarPlayerRadius * 2.0f)), 0.0f, 1.0f);
                    similarForce = MathF.Pow(similarForce, similarExp);
                    similarForce *= similarForceFactor;

                    float similarBias0to1 = similarBias * 0.5f + 0.5f;

                    PlayerBounce player1Bounce;
                    player1Bounce.opp = p2;
                    player1Bounce.force = similarForce * (1.0f - similarBias0to1);
                    p1Bounce.Add(player1Bounce);

                    PlayerBounce player2Bounce;
                    player2Bounce.opp = p1;
                    player2Bounce.force = similarForce * similarBias0to1;
                    p2Bounce.Add(player2Bounce);
                }

                // u b trippin?

                if (distance < bouncePlayerRadius * 2.0f)
                {
                    float p1sensitivity = 0.0f;
                    float p2sensitivity = 0.0f;

                    p1sensitivity += (1.0f - p1backFacing) * 1.0f;
                    p2sensitivity += (1.0f - p2backFacing) * 1.0f;

                    // velocity, faster is worse
                    float p1velocity = p1.GetFloatVelocity();
                    float p2velocity = p2.GetFloatVelocity();
                    p1sensitivity += NormalizedClamp(p1velocity, idleVelocity, sprintVelocity) * 1.0f;
                    p2sensitivity += NormalizedClamp(p2velocity, idleVelocity, sprintVelocity) * 1.0f;

                    if (p1.HasBestPossession() == true) p1sensitivity += 1.0f;
                    if (p2.HasBestPossession() == true) p2sensitivity += 1.0f;

                    float balanceWeight = 3.0f;
                    p1sensitivity += (1.0f - p1.GetStat("physical_balance") * 1.0f) * balanceWeight;
                    p2sensitivity += (1.0f - p2.GetStat("physical_balance") * 1.0f) * balanceWeight;

                    p1sensitivity += clamp(p1.GetDecayingPositionOffsetLength() * 10.0f, 0.0f, 1.0f);
                    p2sensitivity += clamp(p2.GetDecayingPositionOffsetLength() * 10.0f, 0.0f, 1.0f);

                    if (gameplayProfile.UseBodyMass)
                    { // not in the original: lighter players are knocked over a little easier
                        p1sensitivity += clamp((GameplayProfile.ReferenceMass - p1.GetMass()) / 30.0f, -0.4f, 0.4f);
                        p2sensitivity += clamp((GameplayProfile.ReferenceMass - p2.GetMass()) / 30.0f, -0.4f, 0.4f);
                    }

                    // penetration
                    float penetrationWeight = 6.0f;
                    float penetration = ((p1.GetPosition() + p1.GetMovement() * 0.03f) - (p2.GetPosition() + p2.GetMovement() * 0.03f)).GetLength();
                    p1sensitivity += MathF.Pow(1.0f - NormalizedClamp(penetration, 0.0f, bouncePlayerRadius * 2.0f), 0.4f) * penetrationWeight;
                    p2sensitivity += MathF.Pow(1.0f - NormalizedClamp(penetration, 0.0f, bouncePlayerRadius * 2.0f), 0.4f) * penetrationWeight;

                    // ball proximity (usually means: stability is less because we sacrifice balance to control the ball)
                    float p1BallDistance = (GetBall().Predict(10).Get2D() - p1.GetPosition()).GetLength();
                    float p2BallDistance = (GetBall().Predict(10).Get2D() - p2.GetPosition()).GetLength();
                    p1sensitivity += 1.0f - NormalizedClamp(p1BallDistance, 0.0f, 0.7f);
                    p2sensitivity += 1.0f - NormalizedClamp(p2BallDistance, 0.0f, 0.7f);

                    // divided by elements active
                    p1sensitivity /= 5.0f + balanceWeight + penetrationWeight;
                    p2sensitivity /= 5.0f + balanceWeight + penetrationWeight;

                    float trip0threshold = 0.38f;
                    float trip1threshold = 0.48f;
                    float trip2threshold = 0.58f;

                    if (p1sensitivity > trip0threshold)
                    {
                        int tripType = 0;
                        if (p1sensitivity > trip1threshold) tripType = 1;
                        if (p1sensitivity > trip2threshold) tripType = 2;
                        if (tripType > 0)
                        {
                            p1.TripMe((p1.GetMovement() * 0.1f + p2.GetMovement() * 0.06f + bounceVec * 1.0f).GetNormalized(bounceVec), tripType);
                            referee.TripNotice(p1, p2, tripType);
                        }
                    }
                    if (p2sensitivity > trip0threshold)
                    {
                        int tripType = 0;
                        if (p2sensitivity > trip1threshold) tripType = 1;
                        if (p2sensitivity > trip2threshold) tripType = 2;
                        if (tripType > 0)
                        {
                            p2.TripMe((p2.GetMovement() * 0.1f + p1.GetMovement() * 0.06f - bounceVec * 1.0f).GetNormalized(-bounceVec), tripType);
                            referee.TripNotice(p2, p1, tripType);
                        }
                    }
                } // within either bump, similar or trip range
            }

            // check for tackling collisions

            int tackle = 0;
            if ((p1.GetCurrentFunctionType() == e_FunctionType_Sliding || p1.GetCurrentFunctionType() == e_FunctionType_Interfere) && p1.GetFrameNum() > 5 && p1.GetFrameNum() < 28) tackle += 1;
            if ((p2.GetCurrentFunctionType() == e_FunctionType_Sliding || p2.GetCurrentFunctionType() == e_FunctionType_Interfere) && p2.GetFrameNum() > 5 && p2.GetFrameNum() < 28) tackle += 2;
            if (distance < 2.0f && tackle > 0 && tackle < 3)
            { // if tackle is 3, ignore both
                List<Geometry> tacklerObjectList = new List<Geometry>();
                List<Geometry> victimObjectList = new List<Geometry>();
                if (tackle == 1)
                {
                    p1.GetHumanoidNode().GetObjects(e_ObjectType.e_ObjectType_Geometry, tacklerObjectList);
                    p2.GetHumanoidNode().GetObjects(e_ObjectType.e_ObjectType_Geometry, victimObjectList);
                }
                if (tackle == 2)
                {
                    p2.GetHumanoidNode().GetObjects(e_ObjectType.e_ObjectType_Geometry, tacklerObjectList);
                    p1.GetHumanoidNode().GetObjects(e_ObjectType.e_ObjectType_Geometry, victimObjectList);
                }

                // iterate through all body parts of tackler
                for (int o = 0; o < tacklerObjectList.Count; o++)
                {
                    AABB objAABB = tacklerObjectList[o].GetAABB();

                    // make a tad smaller: AABBs are usually too large.
                    objAABB.minxyz += 0.1f;
                    objAABB.maxxyz -= 0.1f;

                    for (int v = 0; v < victimObjectList.Count; v++)
                    {
                        string bodyPartName = victimObjectList[v].GetName();
                        if (bodyPartName == "left_foot" || bodyPartName == "right_foot" ||
                            bodyPartName == "left_lowerleg" || bodyPartName == "right_lowerleg")
                        {
                            if (objAABB.Intersects(victimObjectList[v].GetAABB()))
                            {
                                if (tackle == 1)
                                {
                                    if (p1.GetFrameNum() > 10 && p1.GetFrameNum() < p1.GetFrameCount() - 6)
                                    {
                                        Vector3 tripVec = p2.GetDirectionVec();
                                        int tripType = 3; // sliding
                                        if (p1.GetCurrentFunctionType() == e_FunctionType_Interfere) tripType = 1; // was 2
                                        p2.TripMe(tripVec, tripType);
                                        referee.TripNotice(p2, p1, tripType);
                                    }
                                }
                                if (tackle == 2)
                                {
                                    if (p2.GetFrameNum() > 10 && p2.GetFrameNum() < p2.GetFrameCount() - 6)
                                    {
                                        Vector3 tripVec = p1.GetDirectionVec();
                                        int tripType = 3; // sliding
                                        if (p2.GetCurrentFunctionType() == e_FunctionType_Interfere) tripType = 1; // was 2
                                        p1.TripMe(tripVec, tripType);
                                        referee.TripNotice(p1, p2, tripType);
                                    }
                                }
                                break;
                            }
                        }
                    }
                }
            }
        }

        void CheckBallCollisions()
        {
            if (actualTime_ms <= lastBodyBallCollisionTime_ms + 150) return;

            List<Player> players = new List<Player>();
            GetTeam(0).GetActivePlayers(players);
            GetTeam(1).GetActivePlayers(players);

            // (the original declares this outside the player loop and never clears it: a player near the ball is also
            // tested against the body parts of earlier players near the ball - preserved)
            List<Geometry> objectList = new List<Geometry>();
            Vector3 bounceVec = new Vector3();
            float bias = 0.0f;
            int bounceCount = 0;

            for (int i = 0; i < players.Count; i++)
            {
                int teamID = players[i].GetTeam().GetID();

                int touchTimeThreshold_ms = 200;
                float oppLastTouchBias = GetTeam(Math.Abs(teamID - 1)).GetLastTouchBias(touchTimeThreshold_ms);
                float lastTouchBias = players[i].GetLastTouchBias(touchTimeThreshold_ms);
                float oppLastTouchBiasLong = GetTeam(Math.Abs(teamID - 1)).GetLastTouchBias(1600);

                if (lastTouchBias <= 0.01f && oppLastTouchBias > 0.01f)
                { // cannot collide if opp didn't recently touch ball, or if player itself already did

                    bool collisionAnim = false;
                    e_FunctionType functionType = players[i].GetCurrentFunctionType();
                    if (functionType == e_FunctionType_Movement || functionType == e_FunctionType_Trip || functionType == e_FunctionType_Sliding || functionType == e_FunctionType_Interfere || functionType == e_FunctionType_Deflect) collisionAnim = true;
                    bool onlyWhenDirectionChangedUnexpectedly = false;
                    if (functionType == e_FunctionType_Interfere || functionType == e_FunctionType_Deflect) onlyWhenDirectionChangedUnexpectedly = true;

                    bool directionChangedUnexpectedly = false;
                    if (onlyWhenDirectionChangedUnexpectedly)
                    {
                        float unexpectedDistance = (GetMentalImage(players[i].GetController().GetReactionTime_ms() + players[i].GetFrameNum() * 10).GetBallPrediction(1000) - GetBall().Predict(1000)).GetLength(); // mental image from when the anim began
                        if (unexpectedDistance > 0.5f) directionChangedUnexpectedly = true;
                    }

                    if (collisionAnim && !players[i].HasUniquePossession() && (onlyWhenDirectionChangedUnexpectedly == directionChangedUnexpectedly))
                    {
                        float boundingBoxSizeOffset = -0.1f; // fake a big AABB for more blocking fun, or a small one for less bouncy bounce
                        if (!players[i].HasPossession()) boundingBoxSizeOffset += 0.03f; else boundingBoxSizeOffset -= 0.03f;

                        if (functionType == e_FunctionType_Sliding || functionType == e_FunctionType_Interfere)
                        {
                            boundingBoxSizeOffset += 0.1f;
                        }
                        if (functionType == e_FunctionType_Deflect)
                        {
                            boundingBoxSizeOffset += 0.2f;
                        }

                        if (((players[i].GetPosition() + new Vector3(0, 0, 0.8f)) - ball.Predict(0)).GetLength() < 2.5f)
                        { // premature optimization is the root of all evil :D
                            players[i].GetHumanoidNode().GetObjects(e_ObjectType.e_ObjectType_Geometry, objectList);

                            for (int o = 0; o < objectList.Count; o++)
                            {
                                AABB objAABB = objectList[o].GetAABB();
                                float ballRadius = 0.11f + boundingBoxSizeOffset;
                                if (objAABB.Intersects(ball.Predict(0), ballRadius))
                                {
                                    if (players[i] == players[i].GetTeam().GetDesignatedTeamPossessionPlayer() && GetLastTouchBias(200) < 0.01f)
                                    { // todo: use reaction time stat
                                        players[i].TriggerControlledBallCollision();
                                    }
                                    else
                                    {
                                        float movementBias = oppLastTouchBias * 0.8f + 0.2f;
                                        bounceVec += (ball.Predict(0) - objectList[o].GetDerivedPosition()).GetNormalized(new Vector3(0)) * movementBias + players[i].GetMovement() * (1.0f - movementBias);
                                        bounceCount++;
                                        players[i].GetTeam().SetLastTouchPlayer(players[i], e_TouchType.e_TouchType_Accidental);
                                        objAABB.GetCenter(out Vector3 aabbCenter);
                                        bias += (1.0f - clamp(((ball.Predict(0) - aabbCenter).GetLength() - ballRadius) / objAABB.GetRadius(), 0.0f, 1.0f)) * 0.9f + 0.1f;
                                    }
                                }
                            }
                        }
                    }
                }
            }

            if (bias > 0.0f)
            {
                bounceVec /= (bounceCount * 1.0f);
                bounceVec.z *= 0.6f;
                bounceVec.Normalize();
                Vector3 currentMovement = ball.GetMovement();
                Vector3 fullCollisionVec = (bounceVec * 6.0f) + (bounceVec * currentMovement.GetLength() * 0.6f) + (currentMovement * -0.2f);
                bias = clamp(bias, 0.0f, 1.0f);
                bias = bias * 0.5f + 0.5f;
                Vector3 resultVector = fullCollisionVec * bias + currentMovement * (1.0f - bias);
                if (resultVector.GetLength() > currentMovement.GetLength()) resultVector = resultVector.GetNormalized(0) * currentMovement.GetLength();
                resultVector *= 0.7f;

                ball.Touch(resultVector);
                float rx = random(-30, 30);
                float ry = random(-30, 30);
                float rz = random(-30, 30);
                ball.SetRotation(rx, ry, rz, 0.5f * bias);
                ball.TriggerBallTouchSound(MathF.Pow(NormalizedClamp(resultVector.GetLength(), 4.0f, 40.0f), 0.7f));

                lastBodyBallCollisionTime_ms = actualTime_ms;
            }
        }

        // ------------------------------------------------------------------------------------------- IBallMatchContext
        void IBallMatchContext.OnBallTouched()
        {
            UpdateLatestMentalImageBallPredictions();
            teams[0].UpdatePossessionStats();
            teams[1].UpdatePossessionStats();
        }

        // ------------------------------------------------------------------------------------------- IHumanoidMatch
        IHumanoidTeam IHumanoidMatch.GetTeam(int id) { return teams[id]; }
        IHumanoidPlayer IHumanoidMatch.GetPlayer(int playerID) { return GetPlayer(playerID); }
        IHumanoidPlayer IHumanoidMatch.GetBallRetainer() { return ballRetainer; }
        void IHumanoidMatch.SetBallRetainer(IHumanoidPlayer retainer) { ballRetainer = (Player)retainer; }
        IHumanoidPlayer IHumanoidMatch.GetDesignatedPossessionPlayer() { return designatedPossessionPlayer; }
        void IHumanoidMatch.AddShot(int teamID) { matchData.AddShot(teamID); }

        void IHumanoidMatch.AI_GetPass(IHumanoidPlayer player, e_FunctionType passType, Vector3 inputDirection, float inputPower, float autoDirectionBias, float autoPowerBias,
                                       ref Vector3 resultingDirection, ref float resultingPower, ref IHumanoidPlayer targetPlayer, IHumanoidPlayer forcedTargetPlayer)
        {
            Player target = (Player)targetPlayer;
            AIfunctions.AI_GetPass((Player)player, passType, inputDirection, inputPower, autoDirectionBias, autoPowerBias, ref resultingDirection, ref resultingPower, ref target, (Player)forcedTargetPlayer);
            targetPlayer = target;
        }

        Vector3 IHumanoidMatch.AI_GetShotDirection(IHumanoidPlayer player, Vector3 inputDirection, float autoDirectionBias)
        {
            return AIfunctions.AI_GetShotDirection((Player)player, inputDirection, autoDirectionBias);
        }
    }

    /// <summary>blunted ValueHistory&lt;float&gt; (base/utils.hpp): the last maxTime_ms / 10 values.</summary>
    public sealed class ValueHistory
    {
        readonly uint maxTime_ms;
        readonly LinkedList<float> values = new LinkedList<float>();

        public ValueHistory(uint maxTime_ms = 10000) { this.maxTime_ms = maxTime_ms; }

        public void Insert(float value)
        {
            values.AddLast(value);
            if (values.Count > maxTime_ms / 10) values.RemoveFirst();
        }

        /// <summary>Average of the newest time_ms / 10 + 1 values, summed newest first. Empty: the original reads the
        /// list's sentinel (undefined; it holds the size, 0, on both libstdc++ and libc++), so 0.</summary>
        public float GetAverage(uint time_ms)
        {
            if (values.Count == 0) return 0.0f;
            float total = 0;
            uint count = 0;
            LinkedListNode<float> iter = values.Last;
            while (count <= time_ms / 10)
            {
                total += iter.Value;
                count++;
                if (iter == values.First) break; else iter = iter.Previous;
            }
            if (count > 0) total /= (float)count;
            return total;
        }

        public void Clear() { values.Clear(); }
    }
}
