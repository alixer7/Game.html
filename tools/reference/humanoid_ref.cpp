// Golden-data generator for the humanoid (phase 3).
//
// Compiles the ORIGINAL humanoidbase.cpp, humanoid.cpp, humanoid_utils.cpp, animcollection.cpp, mentalimage.cpp
// (and the engine: scene graph, animation, loaders) verbatim. Only the surroundings are stubs
// (tools/reference/humanoid_stubs): a match with one ball, two teams, the player under test and a static opponent
// dummy, a scripted controller per scenario, and deterministic stand-ins for AI_GetPass / AI_GetShotDirection.
// The C# test (HumanoidGoldenTests + HumanoidTestWorld) implements exactly the same world and compares every step.
//
// Step order (Match::Process, then the put cycle once per step - see MIGRATION_PLAN decision D7):
//   ball->Process(); mental image snapshot; humanoid->Process(); actualTime += 10;
//   PreparePutBuffers(snapshot); previousPutTime = snapshot; FetchPutBuffers(snapshot); Put();
//
// Records:
//   h;<scenario>;<step>;animID;frame;touchFrame;functionType;pos xyz;angle;movement xyz;bodyDir xyz;ball pos xyz;
//     ball momentum xyz;actionSmuggleOffset xyz;rotationSmuggleOffset;retained;lastTouchTime;lastTouchType;nodeHash
//   end;<scenario>;random(0,1);shots;touches

#include "onthepitch/player/humanoid/humanoid.hpp"
#include "onthepitch/player/player.hpp"
#include "onthepitch/team.hpp"
#include "onthepitch/match.hpp"
#include "onthepitch/AIsupport/AIfunctions.hpp"
#include "utils/objectloader.hpp"
#include "scene/scene3d/scene3d.hpp"
#include "main.hpp"
#include "libs/fastapprox.h"
#include <cstdio>
#include <cstdint>
#include <boost/random.hpp>

using namespace blunted;

// bluntmath.cpp keeps its generator in a namespace-scope global; redeclare its type to seed it
// deterministically per scenario (randomseed() would seed it with the current time). C#: randomseed(seed).
namespace blunted {
  typedef boost::mt19937 BaseGenerator;
  typedef boost::uniform_real<float> Distribution;
  typedef boost::variate_generator<BaseGenerator, Distribution> Generator;
  extern Generator rng;
}

// ---- verbatim from GameplayFootball/src/utils.cpp (TemporalSmoother) and gamedefines.cpp (StringToFunctionType)
#include "gpf_humanoid_extracted.inc"

// ------------------------------------------------------------------ main.hpp stubs

static boost::shared_ptr<Scene3D> g_scene3D(new Scene3D());
boost::shared_ptr<Scene3D> GetScene3D() { return g_scene3D; }
Properties *GetConfiguration() { static Properties config; return &config; }

// ------------------------------------------------------------------ ball (original functions)

Ball::Ball(Match *match) : match(match) {
  // values from Ball::Ball
  bounce = 0.62f;
  linearBounce = 0.06f;
  drag = 0.015f;
  friction = 0.04f;
  linearFriction = 1.6f;
  gravity = -9.81f;
  grassHeight = 0.025f;
  ballTouchesNet = false;
  goalpostsound = &goalpostsoundObj;
  sound = &soundObj;
  CalculatePrediction();
}

void Ball::GetPredictionArray(Vector3 *target) {
  memcpy(target, predictions, sizeof(Vector3) * ballPredictionSize_ms / 10);
}

Vector3 Ball::GetMovement() {
  return momentum;
}

void Ball::Touch(const Vector3 &target) {
  if (positionBuffer.coords[2] < 0.11f) positionBuffer.coords[2] = 0.11f;
  SetMomentum(target);
  CalculatePrediction();
  match->UpdateLatestMentalImageBallPredictions();
  match->GetTeam(0)->UpdatePossessionStats();
  match->GetTeam(1)->UpdatePossessionStats();
}

void Ball::SetPosition(const Vector3 &target) {
  positionBuffer.Set(target);
  momentum.Set(0);
  SetRotation(0, 0, 0, 1.0);
  previousMomentum = momentum;
  previousPosition = positionBuffer;
}

void Ball::SetMomentum(const Vector3 &target) {
  momentum.Set(target);
  CalculatePrediction();
}

void Ball::TriggerBallTouchSound(float gain) {
  float finalGain = gain * 0.6f * GetConfiguration()->GetReal("audio_volume", 0.5f);
  if (finalGain > 0.01f) {
    sound->SetPitch(0.9f + blunted::random(0.0f, 0.2f));
    sound->SetGain(finalGain);
    sound->Poke(e_SystemType_Audio);
  }
}

void Ball::Process() {
  BallSpatialInfo spatialInfo = CalculatePrediction();
  momentum = spatialInfo.momentum;
  rotation_ms = spatialInfo.rotation_ms;
  positionBuffer = Predict(10);
  orientationBuffer = orientPrediction;
  previousMomentum = momentum;
  previousPosition = positionBuffer;
}

#include "ball_extracted.inc"

// ------------------------------------------------------------------ player / team / match

#include "playerbase_extracted.inc" // PlayerBase::GetLastTouchBias, verbatim

int Player::GetTeamID() const { return team->GetID(); }

bool Player::HasPossession() const {
  return (match->GetBall()->Predict(0).Get2D() - GetPosition()).GetLength() < 1.5f;
}

float Player::GetClosestOpponentDistance() const {
  Player *opp = match->GetTeam(1 - team->GetID())->GetDesignatedTeamPossessionPlayer();
  return (opp->GetPosition() - GetPosition()).GetLength();
}

int Player::GetTimeNeededToGetToBall_ms() const {
  return (int)((match->GetBall()->Predict(0).Get2D() - GetPosition()).GetLength() * 150.0f);
}

void Team::SetLastTouchPlayer(Player *player, e_TouchType touchType) {
  lastTouchPlayer = player;
  player->SetLastTouchTime_ms(match->GetActualTime_ms());
  player->SetLastTouchType(touchType);
  match->SetLastTouchTeamID(GetID(), touchType);
}

Match::Match() : designatedPossessionPlayer(0), ballRetainer(0), lastTouchTeamID(-1), actualTime_ms(0), previousPutTime_ms(0) {
  ball = new Ball(this);
  teams[0] = new Team(this, 0, -1);
  teams[1] = new Team(this, 1, 1);
}

Player *Match::GetPlayer(int playerID) {
  for (int i = 0; i < 2; i++) if (players[i]->GetID() == playerID) return players[i];
  return 0;
}

void Match::TakeMentalImageSnapshot() {
  MentalImage *mentalImage = new MentalImage(this);
  mentalImage->TakeSnapshot();
  mentalImages.insert(mentalImages.begin(), mentalImage);
  if (mentalImages.size() > 30) {
    MentalImage *mentalImageToDelete = mentalImages.back();
    mentalImages.pop_back();
    delete mentalImageToDelete;
  }
}

#include "match_extracted.inc" // Match::GetMentalImage, Match::UpdateLatestMentalImageBallPredictions, verbatim

void Match::CacheAnimPositions(boost::shared_ptr<AnimCollection> anims) {
  // verbatim loop from Match::Match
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
}

// ------------------------------------------------------------------ AI stand-ins

void AI_GetPass(Player *player, e_FunctionType passType, const Vector3 &inputDirection, float inputPower, float autoDirectionBias, float autoPowerBias, Vector3 &resultingDirection, float &resultingPower, Player *&targetPlayer, Player *forcedTargetPlayer) {
  resultingDirection = inputDirection.Get2D().GetNormalized(Vector3(0, -1, 0));
  resultingPower = inputPower;
  targetPlayer = 0;
}

Vector3 AI_GetShotDirection(Player *player, const Vector3 &inputDirection, float autoDirectionBias) {
  return inputDirection.Get2D().GetNormalized(Vector3(1, 0, 0));
}

// ------------------------------------------------------------------ scenarios (scripted controller)

struct Scenario {
  const char *name;
  Vector3 playerPos, focusPos;
  Vector3 ballPos, ballMomentum;
  Vector3 oppPos;
  e_PlayerRole role;
  int steps;
};

static const Scenario *g_scenario = 0;

static PlayerCommand Action(e_FunctionType type, const Vector3 &pos, const Vector3 &dir, float velocity) {
  PlayerCommand command;
  command.desiredFunctionType = type;
  command.useDesiredMovement = true;
  command.desiredDirection = dir;
  command.desiredVelocityFloat = velocity;
  command.useDesiredLookAt = true;
  command.desiredLookAt = pos + dir * 10.0f;
  command.useTouchInfo = false;
  return command;
}

static PlayerCommand WithTouch(PlayerCommand command, const Vector3 &touchDirection, float power, float autoDirectionBias) {
  command.useTouchInfo = true;
  command.touchInfo.inputDirection = touchDirection;
  command.touchInfo.inputPower = power;
  command.touchInfo.autoDirectionBias = autoDirectionBias;
  command.touchInfo.autoPowerBias = 0.7f;
  command.touchInfo.desiredDirection = touchDirection;
  command.touchInfo.desiredPower = power;
  return command;
}

void PlayerBase::RequestCommand(PlayerCommandQueue &commandQueue) {
  const Scenario &sc = *g_scenario;
  std::string name = sc.name;
  Player *me = static_cast<Player*>(this);
  Vector3 pos = GetPosition();
  Vector3 ball2D = match->GetBall()->Predict(0).Get2D();
  float ballDistance = (ball2D - pos).GetLength();
  unsigned long t = match->GetActualTime_ms();

  if (name == "run") {
    if (t < 1500) commandQueue.push_back(Action(e_FunctionType_Movement, pos, Vector3(1, 0.3f, 0).GetNormalized(), sprintVelocity));
    else if (t < 3000) commandQueue.push_back(Action(e_FunctionType_Movement, pos, Vector3(-0.5f, 1, 0).GetNormalized(), walkVelocity));
    else commandQueue.push_back(Action(e_FunctionType_Movement, pos, Vector3(1, 0, 0), idleVelocity));
  } else if (name == "dribble") {
    Vector3 dir = (t < 2500) ? Vector3(1, 0.2f, 0).GetNormalized() : Vector3(0.3f, -1, 0).GetNormalized();
    if (me->HasPossession()) {
      commandQueue.push_back(Action(e_FunctionType_BallControl, pos, dir, walkVelocity));
      commandQueue.push_back(Action(e_FunctionType_Movement, pos, dir, walkVelocity));
    } else {
      commandQueue.push_back(Action(e_FunctionType_Movement, pos, (ball2D - pos).GetNormalized(dir), sprintVelocity));
    }
  } else if (name == "trap") {
    if (GetLastTouchTime_ms() == 0) {
      if (ballDistance < 8.0f) commandQueue.push_back(Action(e_FunctionType_Trap, pos, Vector3(0, 1, 0), dribbleVelocity));
      commandQueue.push_back(Action(e_FunctionType_Movement, pos, (ball2D - pos).GetNormalized(Vector3(1, 0, 0)), idleVelocity));
    } else {
      commandQueue.push_back(Action(e_FunctionType_BallControl, pos, Vector3(0, 1, 0), dribbleVelocity));
      commandQueue.push_back(Action(e_FunctionType_Movement, pos, Vector3(0, 1, 0), dribbleVelocity));
    }
  } else if (name == "shortpass" || name == "highpass" || name == "shot") {
    if (GetLastTouchTime_ms() == 0) {
      if (name == "shortpass") commandQueue.push_back(WithTouch(Action(e_FunctionType_ShortPass, pos, Vector3(1, 0, 0), idleVelocity), Vector3(0.6f, 0.8f, 0).GetNormalized(), 0.6f, 0.4f));
      if (name == "highpass") commandQueue.push_back(WithTouch(Action(e_FunctionType_HighPass, pos, Vector3(1, 0, 0), idleVelocity), Vector3(-0.3f, 1, 0).GetNormalized(), 0.7f, 0.2f));
      if (name == "shot") commandQueue.push_back(WithTouch(Action(e_FunctionType_Shot, pos, Vector3(1, 0, 0), idleVelocity), Vector3(1, -0.2f, 0).GetNormalized(), 0.9f, 0.2f));
    }
    commandQueue.push_back(Action(e_FunctionType_Movement, pos, Vector3(1, 0, 0), idleVelocity));
  } else if (name == "deflect_gk") {
    if (match->GetBallRetainer() == me) {
      commandQueue.push_back(Action(e_FunctionType_Movement, pos, Vector3(1, 0, 0), idleVelocity));
    } else {
      if (ballDistance < 9.0f) commandQueue.push_back(Action(e_FunctionType_Deflect, pos, (match->GetBall()->Predict(300).Get2D() - pos).GetNormalized(Vector3(1, 0, 0)), dribbleVelocity));
      commandQueue.push_back(Action(e_FunctionType_Movement, pos, (ball2D - pos).GetNormalized(Vector3(1, 0, 0)), idleVelocity));
    }
  }

  if (!commandQueue.empty()) controller.lastDesiredVelocity = commandQueue.front().desiredVelocityFloat;
}

// ------------------------------------------------------------------ output

static uint64_t fnvf(uint64_t h, float f) { uint32_t b; memcpy(&b, &f, 4); for (int i = 0; i < 4; i++) { h ^= (b >> (i * 8)) & 0xff; h *= 1099511628211ULL; } return h; }
static void F(float f) { printf(";%.9g", f); }
static void V(const Vector3 &v) { F(v.coords[0]); F(v.coords[1]); F(v.coords[2]); }

int main() {
  boost::shared_ptr<AnimCollection> anims(new AnimCollection(g_scene3D));
  anims->Load("media/animations");

  ObjectLoader loader;
  boost::intrusive_ptr<Node> playerNode = loader.LoadObject(g_scene3D, "media/objects/players/player.object");
  playerNode->SetName("player");
  playerNode->SetLocalMode(e_LocalMode_Absolute);
  boost::intrusive_ptr<Node> fullbodySource = loader.LoadObject(g_scene3D, "media/objects/players/fullbody.object");
  std::map<Vector3, Vector3> colorCoords;
  GetVertexColors(colorCoords);

  Match positionCacheMatch;
  positionCacheMatch.CacheAnimPositions(anims);

  const Scenario scenarios[] = {
    // name          player pos          focus              ball pos                     ball momentum              opponent              role             steps
    { "run",         Vector3(0, 0, 0),   Vector3(10, 0, 0), Vector3(30, -20, 0.11f),     Vector3(0),                Vector3(40, 25, 0),   e_PlayerRole_CM, 450 },
    { "dribble",     Vector3(0, 0, 0),   Vector3(10, 0, 0), Vector3(0.5f, 0, 0.11f),     Vector3(0),                Vector3(3, 0.9f, 0),  e_PlayerRole_CM, 500 },
    { "trap",        Vector3(0, 0, 0),   Vector3(10, 0, 0), Vector3(14, 1, 0.11f),       Vector3(-11, -0.6f, 0),    Vector3(40, 25, 0),   e_PlayerRole_CM, 400 },
    { "shortpass",   Vector3(0, 0, 0),   Vector3(10, 0, 0), Vector3(0.45f, 0.05f, 0.11f), Vector3(0),               Vector3(40, 25, 0),   e_PlayerRole_CM, 300 },
    { "highpass",    Vector3(0, 0, 0),   Vector3(10, 0, 0), Vector3(0.45f, -0.05f, 0.11f), Vector3(0),              Vector3(40, 25, 0),   e_PlayerRole_CM, 300 },
    { "shot",        Vector3(30, 5, 0),  Vector3(40, 5, 0), Vector3(30.45f, 5, 0.11f),   Vector3(0),                Vector3(40, 25, 0),   e_PlayerRole_CM, 300 },
    { "deflect_gk",  Vector3(-50, 0, 0), Vector3(0, 0, 0),  Vector3(-40, 0.8f, 0.6f),    Vector3(-18, -0.5f, 1.5f), Vector3(40, 25, 0),   e_PlayerRole_GK, 400 },
  };

  for (unsigned int s = 0; s < sizeof(scenarios) / sizeof(scenarios[0]); s++) {
    const Scenario &sc = scenarios[s];
    g_scenario = &sc;
    rng.engine().seed(s + 1);

    Match match;
    match.animPositionCache = positionCacheMatch.animPositionCache;
    Player *home = new Player(&match, match.teams[0], 0);
    Player *opp = new Player(&match, match.teams[1], 100);
    opp->fixedPosition = sc.oppPos;
    home->role = sc.role;
    match.players[0] = home;
    match.players[1] = opp;
    match.teams[0]->designatedPlayer = home;
    match.teams[1]->designatedPlayer = opp;
    match.teams[0]->bestPossessionPlayerID = 0;
    match.teams[1]->bestPossessionPlayerID = 100;
    match.designatedPossessionPlayer = home;

    boost::intrusive_ptr<Node> fullbodyTargetNode(new Node("fullbody target"));
    Humanoid *humanoid = new Humanoid(home, playerNode, fullbodySource, colorCoords, anims, fullbodyTargetNode, boost::intrusive_ptr < Resource<Surface> >(), 0);
    home->humanoid = humanoid;
    humanoid->ResetPosition(sc.playerPos, sc.focusPos);

    match.ball->SetPosition(sc.ballPos);
    match.ball->SetMomentum(sc.ballMomentum);

    int touches = 0;
    unsigned long previousTouchTime = 0;
    for (int step = 0; step < sc.steps; step++) {
      match.ball->Process();
      match.TakeMentalImageSnapshot();
      humanoid->Process();
      match.actualTime_ms += 10;

      unsigned long snapshotTime_ms = (step + 1) * 10;
      humanoid->PreparePutBuffers(snapshotTime_ms);
      match.previousPutTime_ms = snapshotTime_ms;
      humanoid->FetchPutBuffers(snapshotTime_ms);
      humanoid->Put();

      if (home->GetLastTouchTime_ms() != previousTouchTime) { touches++; previousTouchTime = home->GetLastTouchTime_ms(); }

      const Anim *anim = humanoid->GetCurrentAnim();
      printf("h;%s;%i;%i;%i;%i;%i", sc.name, step, anim->id, anim->frameNum, anim->touchFrame, (int)anim->functionType);
      V(humanoid->GetPosition()); F(humanoid->GetAngle()); V(humanoid->GetMovement()); V(humanoid->GetBodyDirectionVec());
      V(match.ball->Predict(0)); V(match.ball->GetMovement());
      V(anim->actionSmuggleOffset); F(anim->rotationSmuggleOffset);
      uint64_t hash = 1469598103934665603ULL;
      const NodeMap &nodeMap = humanoid->GetNodeMap();
      for (NodeMap::const_iterator iter = nodeMap.begin(); iter != nodeMap.end(); iter++) {
        Vector3 p = iter->second->GetDerivedPosition();
        Quaternion q = iter->second->GetDerivedRotation();
        for (int c = 0; c < 3; c++) hash = fnvf(hash, p.coords[c]);
        for (int c = 0; c < 4; c++) hash = fnvf(hash, q.elements[c]);
      }
      printf(";%i;%lu;%i;%llu\n", match.GetBallRetainer() == home ? 1 : 0, home->GetLastTouchTime_ms(), (int)home->GetLastTouchType(), (unsigned long long)hash);
    }
    printf("end;%s;%.9g;%i;%i\n", sc.name, blunted::random(0.0f, 1.0f), match.matchData.shots[0], touches);
  }
  return 0;
}
