// humanoid harness stub for src/main.hpp: configuration, scene, debug pilons, engine clock
#ifndef _HPP_MAIN
#define _HPP_MAIN
#include "defines.hpp"
#include "base/math/vector3.hpp"
#include "base/properties.hpp"
#include "scene/scene3d/scene3d.hpp"
#include "base/geometry/trianglemeshutils.hpp"
using namespace blunted;
inline bool Verbose() { return false; }
inline bool IsReleaseVersion() { return true; }
boost::shared_ptr<Scene3D> GetScene3D();
Properties *GetConfiguration();
inline void SetRedDebugPilon(const Vector3 &) {}
inline void SetGreenDebugPilon(const Vector3 &) {}
inline void SetBlueDebugPilon(const Vector3 &) {}
inline void SetYellowDebugPilon(const Vector3 &) {}
// engine clock at humanoid creation; the original creates the players before the game clock is reset to 0,
// so this is later than the first snapshot times (C#: HumanoidBase.DefaultCreationTime_ms)
class EnvironmentManager {
  public:
    static EnvironmentManager &GetInstance() { static EnvironmentManager e; return e; }
    unsigned long GetTime_ms() { return 1000000000UL; }
};
#endif
