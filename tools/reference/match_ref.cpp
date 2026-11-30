// Golden-data generator for a full match (phases 4 + 5).
//
// Compiles the ORIGINAL gameplay sources verbatim: ball, team, teamAIcontroller, referee, officials, humangamer,
// player, playerbase, playerofficial, all controllers and strategies, AIfunctions, mentalimage, the humanoid,
// teamdata/playerdata/matchdata, the Blunted2 database wrapper over the bundled SQLite 3.7.3, libhungarian. Match
// functions are extracted verbatim from match.cpp by build.sh (match_extracted.inc); what is written here is only
// what the original does with graphics, GUI, sound and the scheduler:
//   - the constructor (same order of creation and of random() calls as the original; no stadium, camera object,
//     GUI widgets or replay buffers),
//   - PreparePutBuffers / FetchPutBuffers / Put, run once per step with snapshot time = put time = iterations * 10
//     (MIGRATION_PLAN.md §3.12; the original takes these times from the scheduler and the wall clock),
//   - main(): the menu's part (database, match data, configuration) and the step loop.
// Graphics, GUI and sound classes are stand-ins without behaviour (tools/reference/match_stubs). The C# test
// (MatchGoldenTests) builds the same match and compares every step.
//
// usage: match_ref <team1 id> <team2 id> <seed> <steps> [<full dump interval> [<human side: -1, 0, 1>]]
// Records:
//   t;<step>;actualTime;matchTime;phase;inPlay;inSetPiece;goalScored;designatedID;bestTeamID;retainerID;
//     score0;score1;refActive;refSetPiece;refTeam;ball pos xyz;ball momentum xyz;fading0;fading1;camera xyz;
//     players hash
//   p;<step>;id;animID;frame;functionType;pos xyz;movement xyz;dir xyz;bodyDir xyz;timeNeeded;possession;marking;
//     dynamicRole      (every <full dump interval> steps, for every active player and official)
//   end;random(0,1)

// the records read some protected state (camera, possession amounts); access specifiers do not change the layout
#define protected public
#include "onthepitch/match.hpp"
#include "onthepitch/player/playerofficial.hpp"
#include "data/matchdata.hpp"
#include "utils/objectloader.hpp"
#include "scene/scene3d/scene3d.hpp"
#include "scene/objects/light.hpp"
#include "main.hpp"
#include "managers/resourcemanagerpool.hpp"
#include "libs/fastapprox.h"
#include "onthepitch/AIsupport/AIfunctions.hpp"
#include <cstdio>
#include <cstdint>
#include <cstring>
#include <boost/random.hpp>

using namespace blunted;

namespace blunted {
  typedef boost::mt19937 BaseGenerator;
  typedef boost::uniform_real<float> Distribution;
  typedef boost::variate_generator<BaseGenerator, Distribution> Generator;
  extern Generator rng;
}

// ---- verbatim from GameplayFootball/src/utils.cpp (TemporalSmoother) and gamedefines.cpp (StringToFunctionType)
#include "gpf_humanoid_extracted.inc"
// ---- verbatim from GameplayFootball/src/utils.cpp (direction quantization, stats) and gamedefines.cpp (roles)
#include "gpf_match_extracted.inc"

// ------------------------------------------------------------------ main.hpp

static boost::shared_ptr<Scene3D> g_scene3D(new Scene3D());
boost::shared_ptr<Scene3D> GetScene3D() { return g_scene3D; }
Properties *GetConfiguration() { static Properties config; return &config; }
static Database *g_db = 0;
Database *GetDB() { return g_db; }
boost::shared_ptr<MenuTask> GetMenuTask() { static boost::shared_ptr<MenuTask> task(new MenuTask()); return task; }

// GameplayFootball/src/utils.cpp: only used by Player::Put2D (never called by the harness)
Vector3 GetProjectedCoord(const Vector3 &pos3D, boost::intrusive_ptr<Camera> camera) { return pos3D; }

static boost::shared_ptr<AnimCollection> g_anims;

// ------------------------------------------------------------------ Match: the parts that are not extracted

Match::Match(MatchData *matchData, const std::vector<IHIDevice*> &controllers) : matchData(matchData), controllers(controllers) {

  _positionLogging = false;
  menuTask = GetMenuTask();

  iterations.SetData(0);
  actualTime_ms = 0;
  buf_matchTime_ms = 0;
  buf_actualTime_ms = 0;
  goalScoredTimer = 0;

  replayState->dirty = false;
  resetNetting = false;
  nettingHasChanged = false;

  matchDurationFactor = GetConfiguration()->GetReal("match_duration", 1.0) * 0.2f + 0.05f;
  matchDifficulty = GetConfiguration()->GetReal("match_difficulty", 0.8f);

  dynamicNode = boost::intrusive_ptr<Node>(new Node("dynamicNode"));

  // ball
  ball = new Ball(this);

  // animation database (loaded once by main)
  anims = g_anims;

  // cache animation positions (verbatim)
  const std::vector < Animation* > &animationsTmp = anims->GetAnimations();
  for (unsigned int i = 0; i < animationsTmp.size(); i++) {
    std::vector<Vector3> positions;
    Animation *someAnim = animationsTmp.at(i);
    Quaternion dud;
    Vector3 position;
    for (int frame = 0; frame < someAnim->GetFrameCount(); frame++) {
      someAnim->GetKeyFrame("player", frame, dud, position, false, true);
      position.coords[2] = 0.0f;
      positions.push_back(position);
    }
    animPositionCache.insert(std::pair < Animation*, std::vector<Vector3> >(someAnim, positions));
  }

  // full body model template
  ObjectLoader loader;
  fullbodyNode = loader.LoadObject(GetScene3D(), "media/objects/players/fullbody.object");
  GetVertexColors(colorCoords);

  designatedPossessionPlayer = 0;

  // teams
  teams[0] = 0;
  teams[1] = 0;
  teams[0] = new Team(0, this, matchData->GetTeamData(0));
  teams[1] = new Team(1, this, matchData->GetTeamData(1));
  teams[0]->InitPlayers(fullbodyNode, colorCoords);
  teams[1]->InitPlayers(fullbodyNode, colorCoords);

  std::vector<Player*> activePlayers;
  teams[0]->GetActivePlayers(activePlayers);
  designatedPossessionPlayer = activePlayers.at(0);
  ballRetainer = 0;

  // officials
  std::string kitFilename = "media/objects/players/textures/referee_kit.png";
  boost::intrusive_ptr < Resource<Surface> > kit = ResourceManagerPool::GetInstance().GetManager<Surface>(e_ResourceType_Surface)->Fetch(kitFilename);
  officials = new Officials(this, fullbodyNode, colorCoords, kit, anims);

  // camera (values only; the camera object belongs to the renderer)
  cameraUserZoom = GetConfiguration()->GetReal("camera_zoom", _default_CameraZoom);
  cameraUserHeight = GetConfiguration()->GetReal("camera_height", _default_CameraHeight);
  cameraUserFOV = GetConfiguration()->GetReal("camera_fov", _default_CameraFOV);
  cameraUserAngleFactor = GetConfiguration()->GetReal("camera_anglefactor", _default_CameraAngleFactor);
  cameraNodePosition = Vector3(40, 0, 100);
  autoUpdateIngameCamera = true;

  // stadium: not loaded (no adboards to randomize; C#: MatchAssets.stadiumNode == null)

  // pitch: GeneratePitch (proceduralpitch.cpp) only touches the gameplay generator for the mowing stripe width;
  // the textures are not generated here (the original line, with blunted:: since this file includes boost/random)
  float grassNormalRepeatMultiplier = (blunted::random(0, 1) > 0.5f) ? 1.0f : 0.5f;
  (void)grassNormalRepeatMultiplier;

  // sun
  sunNode = boost::intrusive_ptr<Node>(new Node("sun node"));
  sunNode->AddObject(boost::intrusive_ptr<Object>(new Light("sun")));
  SetRandomSunParams();

  // human gamers
  UpdateControllerSetup();

  // 12th man sound
  crowd01 = boost::intrusive_ptr<Sound>(new Sound("crowd01sound"));
  crowd02 = boost::intrusive_ptr<Sound>(new Sound("crowd02sound"));

  // match params
  matchTime_ms = 0;
  pause = false;
  inPlay = false;
  inSetPiece = false;
  goalScored = false;
  ballIsInGoal = false;
  lastGoalTeamID = 0;
  for (unsigned int i = 0; i < e_TouchType_SIZE; i++) {
    lastTouchTeamIDs[i] = -1;
  }
  lastTouchTeamID = -1;
  lastGoalScorer = 0;
  bestPossessionTeamID = -1;
  SetMatchPhase(e_MatchPhase_PreMatch);

  previousProcessTime_ms = 0;
  previousPutTime_ms = 0;
  timeSincePreviousProcess_ms = 0;
  timeSincePreviousPut_ms = 0;

  // everybody hates him, this poor bloke
  referee = new Referee(this);

  // GUI
  radar = new Gui2Radar();
  tacticsDebug = 0;
  scoreboard = new Gui2ScoreBoard();
  messageCaption = new Gui2Caption();
  messageCaptionRemoveTime_ms = actualTime_ms + 5000;

  scene3D = GetScene3D();

  excitement = 0.0f;
  lastBodyBallCollisionTime_ms = 0;
  gameOver = false;
  possessionSideHistory = new ValueHistory<float>(6000);
}

Match::~Match() {
}

void Match::PreparePutBuffers() {
  unsigned long snapshotTime_ms = GetIterations() * 10;
  if (!GetPause()) {
    ball->PreparePutBuffers(snapshotTime_ms);
    teams[0]->PreparePutBuffers(snapshotTime_ms);
    teams[1]->PreparePutBuffers(snapshotTime_ms);
    officials->PreparePutBuffers(snapshotTime_ms);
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

void Match::FetchPutBuffers() {
  if (GetIterations() < 1) return; // no processes done yet
  unsigned long putTime_ms = GetIterations() * 10;
  previousPutTime_ms = putTime_ms;
  fetchedbuf_matchTime_ms = buf_matchTime_ms;
  fetchedbuf_actualTime_ms = buf_actualTime_ms;
  fetchedbuf_cameraOrientation = buf_cameraOrientation.GetValue(putTime_ms);
  fetchedbuf_cameraNodeOrientation = buf_cameraNodeOrientation.GetValue(putTime_ms);
  fetchedbuf_cameraNodePosition = buf_cameraNodePosition.GetValue(putTime_ms);
  fetchedbuf_cameraFOV = buf_cameraFOV.GetValue(putTime_ms);
  fetchedbuf_cameraNearCap = buf_cameraNearCap;
  fetchedbuf_cameraFarCap = buf_cameraFarCap;
  if (!GetPause()) {
    ball->FetchPutBuffers(putTime_ms);
    teams[0]->FetchPutBuffers(putTime_ms);
    teams[1]->FetchPutBuffers(putTime_ms);
    officials->FetchPutBuffers(putTime_ms);
  }
}

void Match::Put() {
  if (GetIterations() < 2) return; // no processes done yet
  if (!GetPause()) {
    ball->Put();
    teams[0]->Put();
    teams[1]->Put();
    officials->Put();
  }
}

// (the functions extracted verbatim from match.cpp are compiled in match_extracted.cpp, a translation unit
// without boost/random.hpp: its boost::random namespace makes the unqualified random() calls ambiguous)


// ------------------------------------------------------------------ scripted human controller
// A gamepad whose buttons follow a fixed schedule (C#: ScriptedHIDevice in MatchGoldenTests), so that the human
// player path (HumanController, human gamer switching, team pressure, keeper rush) is compared as well.

static const float k_dirs[8][2] = { { 1, 0 }, { 0.70710677f, 0.70710677f }, { 0, 1 }, { -0.70710677f, 0.70710677f },
                                    { -1, 0 }, { -0.70710677f, -0.70710677f }, { 0, -1 }, { 0.70710677f, -0.70710677f } };

static bool ScriptButton(int step, int b) {
  switch (b) {
    case e_ButtonFunction_Sprint: return (step / 300) % 3 == 1;
    case e_ButtonFunction_Dribble: return (step / 700) % 5 == 2;
    case e_ButtonFunction_ShortPass: return step % 230 < 6;
    case e_ButtonFunction_LongPass: return step % 610 < 25;
    case e_ButtonFunction_HighPass: return step % 870 >= 100 && step % 870 < 140;
    case e_ButtonFunction_Shot: return step % 1130 < 45;
    case e_ButtonFunction_Switch: return step % 410 >= 5 && step % 410 < 8;
    case e_ButtonFunction_Pressure: return (step / 150) % 4 == 3;
    case e_ButtonFunction_Sliding: return step % 1500 >= 700 && step % 1500 < 706;
    case e_ButtonFunction_TeamPressure: return step % 2000 >= 1000 && step % 2000 < 1100;
    case e_ButtonFunction_KeeperRush: return step % 2500 >= 1200 && step % 2500 < 1220;
    default: return false;
  }
}

class ScriptedHIDevice : public IHIDevice {
  public:
    ScriptedHIDevice() : step(0) {
      deviceType = e_HIDeviceType_Gamepad;
      identifier = "scripted";
      for (int i = 0; i < e_ButtonFunction_Size; i++) { state[i] = false; previous[i] = false; }
    }
    virtual void LoadConfig() {}
    virtual void SaveConfig() {}
    virtual void Process() {
      step++;
      for (int i = 0; i < e_ButtonFunction_Size; i++) { previous[i] = state[i]; state[i] = ScriptButton(step, i); }
      if ((step / 500) % 4 == 0) direction = Vector3(0); else { int d = (step / 250) % 8; direction = Vector3(k_dirs[d][0], k_dirs[d][1], 0); }
    }
    virtual bool GetButton(e_ButtonFunction buttonFunction) { return state[buttonFunction]; }
    virtual float GetButtonValue(e_ButtonFunction buttonFunction) { return state[buttonFunction] ? 1.0f : 0.0f; }
    virtual void SetButton(e_ButtonFunction buttonFunction, bool newState) { state[buttonFunction] = newState; }
    virtual bool GetPreviousButtonState(e_ButtonFunction buttonFunction) { return previous[buttonFunction]; }
    virtual Vector3 GetDirection() { return direction; }
  protected:
    int step;
    bool state[e_ButtonFunction_Size];
    bool previous[e_ButtonFunction_Size];
    Vector3 direction;
};

// ------------------------------------------------------------------ output

static uint64_t g_hash;
static void H(uint32_t v) {
  for (int i = 0; i < 4; i++) { g_hash ^= (v >> (i * 8)) & 0xff; g_hash *= 1099511628211ULL; }
}
static void HF(float f) { uint32_t u; memcpy(&u, &f, 4); H(u); }
static void HV(const Vector3 &v) { HF(v.coords[0]); HF(v.coords[1]); HF(v.coords[2]); }
static void F(float f) { printf(";%.9g", f); }
static void V(const Vector3 &v) { F(v.coords[0]); F(v.coords[1]); F(v.coords[2]); }

static void HashPlayer(PlayerBase *p) {
  H(p->GetID());
  H(p->GetCurrentAnim()->id);
  H(p->GetFrameNum());
  H((uint32_t)p->GetCurrentFunctionType());
  HV(p->GetPosition());
  HV(p->GetMovement());
  HV(p->GetDirectionVec());
  HV(p->GetBodyDirectionVec());
}

static void DumpPlayer(int step, PlayerBase *p, Player *player) {
  printf("p;%i;%i;%i;%i;%i", step, p->GetID(), p->GetCurrentAnim()->id, p->GetFrameNum(), (int)p->GetCurrentFunctionType());
  V(p->GetPosition()); V(p->GetMovement()); V(p->GetDirectionVec()); V(p->GetBodyDirectionVec());
  if (player) {
    printf(";%i;%i;%i;%i", player->GetTimeNeededToGetToBall_ms(), player->HasPossession() ? 1 : 0, player->GetManMarkingID(), (int)player->GetDynamicFormationEntry().role);
  } else {
    printf(";0;0;-1;-1");
  }
  printf("\n");
}

int main(int argc, char **argv) {
  if (argc < 5) { fprintf(stderr, "usage: match_ref <team1 id> <team2 id> <seed> <steps> [<full dump interval>]\n"); return 1; }
  int team1 = atoi(argv[1]);
  int team2 = atoi(argv[2]);
  unsigned int seed = (unsigned int)strtoul(argv[3], 0, 10);
  int steps = atoi(argv[4]);
  int dumpInterval = argc > 5 ? atoi(argv[5]) : 100;
  int humanSide = argc > 6 ? atoi(argv[6]) : 0;

  g_anims = boost::shared_ptr<AnimCollection>(new AnimCollection(GetScene3D()));
  g_anims->Load("media/animations");

  g_db = new Database();
  if (!g_db->Load("databases/default/database.sqlite")) { fprintf(stderr, "cannot open database\n"); return 1; }

  rng.engine().seed(seed);

  MatchData *matchData = new MatchData(team1, team2);
  std::vector<IHIDevice*> controllers;
  controllers.push_back(new ScriptedHIDevice());
  if (humanSide != 0) {
    SideSelection selection;
    selection.controllerID = 0;
    selection.controllerImage = 0;
    selection.side = humanSide;
    GetMenuTask()->sides.push_back(selection);
  }
  Match *match = new Match(matchData, controllers);

  for (int step = 1; step <= steps; step++) {
    // GameTask::ProcessPhase: the controllers, then the match
    for (unsigned int i = 0; i < controllers.size(); i++) controllers[i]->Process();
    match->Process();
    match->PreparePutBuffers();
    match->FetchPutBuffers();
    match->Put();
    // the menu shows the replay of a goal, then unpauses (C#: OnExtendedReplayMoment handler)
    if (match->GetPause()) match->Pause(false);

    std::vector<Player*> players;
    match->GetActiveTeamPlayers(0, players);
    match->GetActiveTeamPlayers(1, players);
    std::vector<PlayerBase*> officials;
    match->GetOfficialPlayers(officials);

    g_hash = 14695981039346656037ULL;
    for (unsigned int i = 0; i < players.size(); i++) {
      HashPlayer(players[i]);
      H(players[i]->GetTimeNeededToGetToBall_ms());
      H(players[i]->HasPossession() ? 1 : 0);
      H(players[i]->GetManMarkingID());
      H((uint32_t)players[i]->GetDynamicFormationEntry().role);
    }
    for (unsigned int i = 0; i < officials.size(); i++) HashPlayer(officials[i]);

    const RefereeBuffer &buffer = match->GetReferee()->GetBuffer();
    Player *designated = match->GetDesignatedPossessionPlayer();
    Player *retainer = match->GetBallRetainer();
    printf("t;%i;%lu;%lu;%i;%i;%i;%i;%i;%i;%i;%i;%i;%i;%i;%i", step, match->GetActualTime_ms(), match->GetMatchTime_ms(), (int)match->GetMatchPhase(),
           match->IsInPlay() ? 1 : 0, match->IsInSetPiece() ? 1 : 0, match->IsGoalScored() ? 1 : 0, designated ? designated->GetID() : -1,
           match->GetBestPossessionTeamID(), retainer ? retainer->GetID() : -1, match->GetScore(0), match->GetScore(1),
           buffer.active ? 1 : 0, (int)buffer.desiredSetPiece, buffer.teamID);
    V(match->GetBall()->Predict(0)); V(match->GetBall()->GetMovement());
    F(match->GetTeam(0)->GetFadingTeamPossessionAmount()); F(match->GetTeam(1)->GetFadingTeamPossessionAmount());
    V(match->fetchedbuf_cameraNodePosition);
    printf(";%016llx\n", (unsigned long long)g_hash);

    if (dumpInterval > 0 && step % dumpInterval == 0) {
      for (unsigned int i = 0; i < players.size(); i++) DumpPlayer(step, players[i], players[i]);
      for (unsigned int i = 0; i < officials.size(); i++) DumpPlayer(step, officials[i], 0);
    }
  }

  printf("end;%.9g\n", blunted::random(0.0f, 1.0f));
  return 0;
}
