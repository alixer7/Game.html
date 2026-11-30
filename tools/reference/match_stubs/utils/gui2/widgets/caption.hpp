// full-match harness stub: GUI captions do nothing
#ifndef _HPP_GUI2_VIEW_CAPTION
#define _HPP_GUI2_VIEW_CAPTION
#include "base/math/vector3.hpp"
#include <string>
using namespace blunted;
class Gui2Caption {
  public:
    template <typename... Args> Gui2Caption(Args...) {}
    void GetSize(float &w, float &h) const { w = 0; h = 0; }
    void SetColor(const Vector3 &) {}
    void SetOutlineColor(const Vector3 &) {}
    void SetPosition(float, float) {}
    void SetCaption(const std::string &) {}
    float GetTextWidthPercent() { return 0; }
    void SetTransparency(float) {}
    void Show() {}
    void Hide() {}
};
#endif
