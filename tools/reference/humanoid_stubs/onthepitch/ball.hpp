// humanoid harness: the ball. CalculatePrediction() and SetRotation() are the ORIGINAL functions (extracted
// verbatim by build.sh, as for ball_ref); Process/Touch/SetPosition/TriggerBallTouchSound/GetPredictionArray are
// reproduced from the original ball.cpp in humanoid_world.cpp (minus the debug key and the position history).
#ifndef _HPP_FOOTBALL_ONTHEPITCH_BALL
#define _HPP_FOOTBALL_ONTHEPITCH_BALL
#include "defines.hpp"
#include "base/math/vector3.hpp"
#include "base/math/quaternion.hpp"
#include "base/math/bluntmath.hpp"
#include "systems/isystem.hpp"
#include "../gamedefines.hpp"
using namespace blunted;
class Match;
struct BallStubSound {
  BallStubSound() : pokes(0), gain(0), pitch(1) {}
  int pokes; float gain; float pitch;
  void SetGain(float g) { gain = g; }
  void SetPitch(float p) { pitch = p; }
  void Poke(e_SystemType) { pokes++; }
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
    Ball(Match *match);
    inline Vector3 Predict(int predictTime_ms) const {
      unsigned int index = predictTime_ms;
      if (index >= ballPredictionSize_ms) index = ballPredictionSize_ms - 10;
      index = index / 10;
      if (index < 0) index = 0;
      return predictions[index];
    }
    void GetPredictionArray(Vector3 *target);
    Vector3 GetMovement();
    void Touch(const Vector3 &target);
    void SetPosition(const Vector3 &target);
    void SetMomentum(const Vector3 &target);
    void SetRotation(radian x, radian y, radian z, float bias = 1.0);
    BallSpatialInfo CalculatePrediction();
    void TriggerBallTouchSound(float gain);
    void Process();
    Vector3 momentum;
    Quaternion rotation_ms;
    Vector3 predictions[ballPredictionSize_ms / 10];
    Quaternion orientPrediction;
    Vector3 previousMomentum;
    Vector3 previousPosition;
    Vector3 positionBuffer;
    Quaternion orientationBuffer;
    Match *match;
    BallStubSound goalpostsoundObj, soundObj;
    BallStubSound *goalpostsound, *sound;
    float bounce, linearBounce, drag, friction, linearFriction, gravity, grassHeight;
    bool ballTouchesNet;
};
#endif
