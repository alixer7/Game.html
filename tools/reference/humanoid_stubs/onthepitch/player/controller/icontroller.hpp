// humanoid harness stub: the controller (AI or human) as far as the humanoid uses it
#ifndef _HPP_ICONTROLLER
#define _HPP_ICONTROLLER
#include "base/math/vector3.hpp"
using namespace blunted;
class IController {
  public:
    IController() : lastDesiredVelocity(0) {}
    Vector3 GetDirection() { return Vector3(0, -1, 0); }
    float GetFloatVelocity() { return lastDesiredVelocity; } // velocity of the last requested command
    int GetReactionTime_ms() { return 50; }
    float lastDesiredVelocity;
};
#endif
