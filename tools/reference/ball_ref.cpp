// Golden-data generator for the ball physics port.
//
// Ball::CalculatePrediction() and Ball::SetRotation() are NOT re-typed here: build.sh extracts them
// verbatim from the original src/onthepitch/ball.cpp into build/ball_extracted.inc, and this file
// only provides the minimal surroundings (members, a stub match, stub sounds).
// Process(), Touch(), SetMomentum(), SetPosition() and Predict() are short; they are reproduced
// here exactly as in the original (minus the debug-only BACKSPACE block in Process()).
//
// Output (one line per simulation step):
//   step;<scenario>;<frame>;px;py;pz;mx;my;mz;rx;ry;rz;rw;ox;oy;oz;ow;net;goalpost_pokes
// plus one "pred" line with the full 300-entry prediction array at selected frames.

#include "base/math/vector3.hpp"
#include "base/math/quaternion.hpp"
#include "base/math/bluntmath.hpp"
#include "libs/fastapprox.h"

#include <cstdio>
#include <string>

using namespace blunted;

// ---- constants from src/gamedefines.hpp (values identical)
const unsigned int ballPredictionSize_ms = 3000;
const unsigned int ballHistorySize_ms = 4000;
const float pitchHalfW = 55;
const float pitchHalfH = 36;
const float goalDepth = 2.55f;
const float goalHeight = 2.5f;
const float goalHalfWidth = 3.7f;

// ---- stubs for what CalculatePrediction touches
enum e_SystemType { e_SystemType_Audio };
struct StubSound {
  int pokes = 0;
  float lastGain = 0;
  void SetGain(float g) { lastGain = g; }
  void Poke(e_SystemType) { pokes++; }
};
struct StubConfig { float GetReal(const char *, float def) { return def; } };
static StubConfig config;
static StubConfig *GetConfiguration() { return &config; }

struct StubMatch {
  bool ballIsInGoal = false;
  bool IsBallInGoal() { return ballIsInGoal; }
};

struct BallSpatialInfo {
  BallSpatialInfo(const Vector3 &momentum, const Quaternion &rotation_ms) {
    this->momentum = momentum;
    this->rotation_ms = rotation_ms;
  }
  Vector3 momentum;
  Quaternion rotation_ms;
};

class Ball {
  public:
    Ball(StubMatch *match) : match(match) {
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
      CalculatePrediction();
    }

    inline Vector3 Predict(int predictTime_ms) const {
      unsigned int index = predictTime_ms;
      if (index >= ballPredictionSize_ms) index = ballPredictionSize_ms - 10;
      index = index / 10;
      if (index < 0) index = 0;
      return predictions[index];
    }

    void Touch(const Vector3 &target) {
      if (positionBuffer.coords[2] < 0.11f) positionBuffer.coords[2] = 0.11f;
      SetMomentum(target);
      CalculatePrediction();
    }

    void SetPosition(const Vector3 &target) {
      positionBuffer.Set(target);
      momentum.Set(0);
      SetRotation(0, 0, 0, 1.0);
      previousMomentum = momentum;
      previousPosition = positionBuffer;
    }

    void SetMomentum(const Vector3 &target) {
      momentum.Set(target);
      CalculatePrediction();
    }

    void SetRotation(radian x, radian y, radian z, float bias = 1.0);
    BallSpatialInfo CalculatePrediction();

    void Process() {
      BallSpatialInfo spatialInfo = CalculatePrediction();
      momentum = spatialInfo.momentum;
      rotation_ms = spatialInfo.rotation_ms;
      positionBuffer = Predict(10);
      orientationBuffer = orientPrediction;
      previousMomentum = momentum;
      previousPosition = positionBuffer;
    }

    Vector3 momentum;
    Quaternion rotation_ms;
    Vector3 predictions[ballPredictionSize_ms / 10];
    Quaternion orientPrediction;
    Vector3 previousMomentum;
    Vector3 previousPosition;
    Vector3 positionBuffer;
    Quaternion orientationBuffer;

    StubMatch *match;
    StubSound goalpostsoundObj;
    StubSound *goalpostsound;

    float bounce, linearBounce, drag, friction, linearFriction, gravity, grassHeight;
    bool ballTouchesNet;
};

#include "ball_extracted.inc"

// ------------------------------------------------------------------ scenarios

struct Scenario {
  const char *name;
  Vector3 pos;
  Vector3 momentum;
  Vector3 rot; float rotBias;
  int frames;
  int touchFrame; Vector3 touchVec; Vector3 touchRot; float touchRotBias;
  bool inGoalWhenBehindLine;
};

static void dumpPred(const char *name, int frame, const Ball &ball) {
  printf("pred;%s;%i", name, frame);
  for (unsigned int i = 0; i < ballPredictionSize_ms / 10; i++) {
    printf(";%.9g;%.9g;%.9g", ball.predictions[i].coords[0], ball.predictions[i].coords[1], ball.predictions[i].coords[2]);
  }
  printf("\n");
}

int main() {
  Scenario scenarios[] = {
    // name            pos                      momentum               rot                 bias  frames touchF touchVec               touchRot             tbias  inGoal
    { "groundpass",    Vector3(0, 0, 0.11f),    Vector3(15, 2, 0),     Vector3(0, 0, 0),    1.0f, 400,   -1,  Vector3(0),            Vector3(0),           0.0f,  false },
    { "lob_backspin",  Vector3(-10, 5, 0.11f),  Vector3(18, -2, 11),   Vector3(-40, 0, 0),  0.9f, 500,   -1,  Vector3(0),            Vector3(0),           0.0f,  false },
    { "curler",        Vector3(20, -15, 0.3f),  Vector3(26, 9, 4),     Vector3(5, 3, -60),  0.9f, 300,   -1,  Vector3(0),            Vector3(0),           0.0f,  false },
    { "post",          Vector3(45, 3.6f, 0.4f), Vector3(28, 0.2f, 1),  Vector3(0, 0, 0),    1.0f, 150,   -1,  Vector3(0),            Vector3(0),           0.0f,  false },
    { "crossbar",      Vector3(46, 0.5f, 2.4f), Vector3(30, 0, 2.4f),  Vector3(0, 10, 0),   1.0f, 150,   -1,  Vector3(0),            Vector3(0),           0.0f,  false },
    { "intonet",       Vector3(48, 1, 0.5f),    Vector3(26, 1.5f, 1),  Vector3(0, 0, 10),   0.9f, 250,   -1,  Vector3(0),            Vector3(0),           0.0f,  true  },
    { "highbounce",    Vector3(0, 0, 9),        Vector3(6, -1, -4),    Vector3(20, -10, 5), 1.0f, 600,   -1,  Vector3(0),            Vector3(0),           0.0f,  false },
    { "touched",       Vector3(-30, 10, 0.11f), Vector3(8, 0, 0),      Vector3(0, 0, 0),    1.0f, 400,   120, Vector3(-12, 6, 3.5f), Vector3(5, -3, 20),   0.6f,  false },
  };

  for (const Scenario &sc : scenarios) {
    StubMatch match;
    Ball ball(&match);
    ball.SetPosition(sc.pos);
    ball.SetMomentum(sc.momentum);
    ball.SetRotation(sc.rot.coords[0], sc.rot.coords[1], sc.rot.coords[2], sc.rotBias);
    dumpPred(sc.name, -1, ball);

    for (int frame = 0; frame < sc.frames; frame++) {
      if (sc.inGoalWhenBehindLine) {
        Vector3 p = ball.Predict(0);
        match.ballIsInGoal = fabs(p.coords[0]) > pitchHalfW + 0.11f && fabs(p.coords[1]) < goalHalfWidth && p.coords[2] < goalHeight;
      }
      if (frame == sc.touchFrame) {
        ball.Touch(sc.touchVec);
        ball.SetRotation(sc.touchRot.coords[0], sc.touchRot.coords[1], sc.touchRot.coords[2], sc.touchRotBias);
        dumpPred(sc.name, frame, ball);
      }
      ball.Process();
      const Vector3 &p = ball.positionBuffer;
      const Vector3 &m = ball.momentum;
      const Quaternion &r = ball.rotation_ms;
      const Quaternion &o = ball.orientationBuffer;
      printf("step;%s;%i;%.9g;%.9g;%.9g;%.9g;%.9g;%.9g;%.9g;%.9g;%.9g;%.9g;%.9g;%.9g;%.9g;%.9g;%i;%i\n",
             sc.name, frame, p.coords[0], p.coords[1], p.coords[2], m.coords[0], m.coords[1], m.coords[2],
             r.elements[0], r.elements[1], r.elements[2], r.elements[3],
             o.elements[0], o.elements[1], o.elements[2], o.elements[3],
             ball.ballTouchesNet ? 1 : 0, ball.goalpostsound->pokes);
    }
  }
  return 0;
}
