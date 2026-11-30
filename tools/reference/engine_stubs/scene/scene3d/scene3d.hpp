// harness stub: no systems, so creating system objects is a no-op
#ifndef _HPP_SCENE3D
#define _HPP_SCENE3D
#include "defines.hpp"
#include "scene/object.hpp"
namespace blunted {
  class Scene3D {
    public:
      void CreateSystemObjects(boost::intrusive_ptr<Object> object) {}
  };
}
#endif
