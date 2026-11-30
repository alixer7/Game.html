// full-match harness stub: no systems, so creating system objects is a no-op; the scene keeps no objects.
// (Also pulls in what the original scene3d.hpp brought along: Node and the engine clock.)
#ifndef _HPP_SCENE3D
#define _HPP_SCENE3D
#include "defines.hpp"
#include "scene/object.hpp"
#include "scene/scene3d/node.hpp"
#include "managers/environmentmanager.hpp"
namespace blunted {
  class Scene3D {
    public:
      void CreateSystemObjects(boost::intrusive_ptr<Object> object) {}
      void AddObject(boost::intrusive_ptr<Object> object) {}
      void DeleteObject(boost::intrusive_ptr<Object> object) {}
      void AddNode(boost::intrusive_ptr<Node> node) {}
      void DeleteNode(boost::intrusive_ptr<Node> node) {}
  };
}
#endif
