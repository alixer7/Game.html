// Implementations behind the engine stubs (tools/reference/engine_stubs) plus game functions that are
// extracted VERBATIM from the original sources by build.sh (see the #include lines at the bottom).

#include "defines.hpp"
#include "base/log.hpp"
#include "base/utils.hpp"
#include "base/math/vector3.hpp"
#include "managers/resourcemanagerpool.hpp"
#include "scene/resources/geometrydata.hpp"
#include "scene/objects/geometry.hpp"
#include "scene/objects/light.hpp"
#include "scene/objects/joint.hpp"
#include "scene/objectfactory.hpp"
#include "loaders/aseloader.hpp"
#include "gamedefines.hpp"
#include "main.hpp"

#include <fstream>

namespace blunted {

  void HarnessLoader<GeometryData>::Load(const std::string &filename, boost::intrusive_ptr< Resource<GeometryData> > resource) {
    ASELoader loader;
    loader.Load(filename, resource);
  }

  boost::intrusive_ptr<Object> ObjectFactory::CreateObject(const std::string &name, e_ObjectType objectType, std::string postfix) {
    switch (objectType) {
      case e_ObjectType_Geometry: return boost::intrusive_ptr<Object>(new Geometry(name, objectType));
      case e_ObjectType_Light: return boost::intrusive_ptr<Object>(new Light(name));
      case e_ObjectType_Joint: return boost::intrusive_ptr<Object>(new Joint(name));
      default: Log(e_FatalError, "ObjectFactory", "CreateObject", "unsupported object type in harness"); return boost::intrusive_ptr<Object>();
    }
  }

  boost::intrusive_ptr<Object> ObjectFactory::CopyObject(boost::intrusive_ptr<Object> source, std::string postfix) {
    Log(e_FatalError, "ObjectFactory", "CopyObject", "not needed by the harness");
    return boost::intrusive_ptr<Object>();
  }

  // ---- verbatim from blunted2/src/base/utils.cpp (extracted by build.sh)
#include "utils_extracted.inc"

}

// ---- verbatim from GameplayFootball/src/utils.cpp
#include "gpf_utils_extracted.inc"

// ---- verbatim from GameplayFootball/src/gamedefines.cpp
struct index3 { int index[3]; };
#include "gpf_gamedefines_extracted.inc"
