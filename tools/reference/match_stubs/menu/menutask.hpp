// full-match harness stub for src/menu/menutask.hpp
#ifndef _HPP_MENU_MENUTASK
#define _HPP_MENU_MENUTASK
#include "defines.hpp"
#include <vector>
class MatchData;
struct Gui2Image;
struct SideSelection {
  int controllerID;
  Gui2Image *controllerImage;
  int side; // -1, 0, 1
};
struct HarnessGuiRoot { template <typename T> void AddView(T) {} };
struct HarnessWindowManager {
  HarnessGuiRoot root;
  HarnessGuiRoot *GetRoot() { return &root; }
  void MarkForDeletion(void *) {}
  void GetCoordinates(float, float, float, float, int &, int &, int &, int &) {}
};
class MenuTask {
  public:
    int GetTeamKitNum(int teamID) { return teamID == 0 ? 1 : 2; }
    const std::vector<SideSelection> &GetControllerSetup() { return sides; }
    HarnessWindowManager *GetWindowManager() { return &windowManager; }
    void SetMatchData(MatchData *) {}
    std::vector<SideSelection> sides;
    HarnessWindowManager windowManager;
};
#endif
