// harness stub (light objects only store their parameters)
#ifndef _HPP_OBJECT_LIGHT
#define _HPP_OBJECT_LIGHT
#include "scene/object.hpp"
namespace blunted {
  enum e_LightType { e_LightType_Directional, e_LightType_Point };
  class Light : public Object {
    public:
      Light(std::string name) : Object(name, e_ObjectType_Light), radius(0), type(e_LightType_Point), shadow(false) {}
      void SetColor(const Vector3 &color) { this->color = color; }
      void SetRadius(float radius) { this->radius = radius; }
      void SetType(e_LightType type) { this->type = type; }
      void SetShadow(bool shadow) { this->shadow = shadow; }
      virtual void RecursiveUpdateSpatialData(e_SpatialDataType spatialDataType, e_SystemType excludeSystem = e_SystemType_None) {
        InvalidateSpatialData();
        InvalidateBoundingVolume();
      }
      Vector3 color; float radius; e_LightType type; bool shadow;
  };
}
#endif
