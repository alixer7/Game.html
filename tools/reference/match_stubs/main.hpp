// full-match harness stub for src/main.hpp: the globals the gameplay code uses (configuration, database, menu task,
// debug switches, scene) and an engine clock. Graphics, GUI and sound are stand-ins without behaviour.
#ifndef _HPP_MAIN
#define _HPP_MAIN
#include "defines.hpp"
#include "base/math/vector3.hpp"
#include "base/properties.hpp"
#include "base/geometry/line.hpp"
#include "scene/scene3d/scene3d.hpp"
#include "scene/objects/geometry.hpp"
#include "base/geometry/trianglemeshutils.hpp"
#include "utils/database.hpp"
#include "utils/xmlloader.hpp"
#include "menu/menutask.hpp"
#include "hid/ihidevice.hpp"
using namespace blunted;
enum e_DebugMode {
  e_DebugMode_Off,
  e_DebugMode_Tactical,
  e_DebugMode_AI
};
class Match;
inline bool Verbose() { return false; }
inline bool IsReleaseVersion() { return true; }
inline bool SuperDebug() { return false; }
inline e_DebugMode GetDebugMode() { return e_DebugMode_Off; }
boost::shared_ptr<Scene3D> GetScene3D();
Properties *GetConfiguration();
Database *GetDB();
boost::shared_ptr<MenuTask> GetMenuTask();
inline std::string GetConfigFilename() { return "football.config"; }
inline void SetRedDebugPilon(const Vector3 &) {}
inline void SetGreenDebugPilon(const Vector3 &) {}
inline void SetBlueDebugPilon(const Vector3 &) {}
inline void SetYellowDebugPilon(const Vector3 &) {}
inline void SetSmallDebugCircle1(const Vector3 &) {}
inline void SetSmallDebugCircle2(const Vector3 &) {}
inline void SetLargeDebugCircle(const Vector3 &) {}
struct HarnessDebugOverlay {
  void DrawLine(const Line &, const Vector3 &, int) {}
  void SetAlpha(float) {}
  void DrawRectangle(int, int, int, int, const Vector3 &, int = 255) {}
  void OnChange() {}
  HarnessDebugOverlay *operator->() { return this; }
};
inline HarnessDebugOverlay GetDebugOverlay() { return HarnessDebugOverlay(); }
inline void GetDebugOverlayCoord(Match *, const Vector3 &, int &x, int &y) { x = 0; y = 0; }
#include "managers/environmentmanager.hpp"
// the original main.hpp includes gametask.hpp, which includes the match (not in harness_support.cpp: it also
// includes the engine's Joint, which clashes with the humanoid's struct Joint under "using namespace blunted")
#ifndef HARNESS_SUPPORT_TU
#include "onthepitch/match.hpp"
#endif
#endif
