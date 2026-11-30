// harness stub: only the system type enum is needed (no rendering/physics/audio systems)
#ifndef _HPP_ISYSTEM
#define _HPP_ISYSTEM
#include "defines.hpp"
namespace blunted {
  enum e_SystemType {
    e_SystemType_None = 0,
    e_SystemType_Graphics = 1,
    e_SystemType_Physics = 2,
    e_SystemType_Audio = 3,
    e_SystemType_UserStart = 4
  };
}
#endif
