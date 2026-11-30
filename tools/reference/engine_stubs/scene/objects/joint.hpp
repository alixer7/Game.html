// harness stub (physics joints are not used by the football game)
#ifndef _HPP_OBJECT_JOINT
#define _HPP_OBJECT_JOINT
#include "scene/object.hpp"
#include "scene/objects/geometry.hpp"
namespace blunted {
  class Joint : public Object {
    public:
      Joint(std::string name) : Object(name, e_ObjectType_Joint) {}
      void Connect(boost::intrusive_ptr<Geometry> a, boost::intrusive_ptr<Geometry> b, const Vector3 &anchor, const Vector3 &axis1, const Vector3 &axis2) {}
  };
}
#endif
