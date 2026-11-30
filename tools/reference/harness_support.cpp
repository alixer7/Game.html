// Implementations behind the engine stubs (tools/reference/engine_stubs) plus game functions that are
// extracted VERBATIM from the original sources by build.sh (see the #include lines at the bottom).

#define HARNESS_SUPPORT_TU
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
#ifdef HARNESS_HAS_SOUND
#include "scene/objects/sound.hpp"
#endif
#include "loaders/aseloader.hpp"
#include "gamedefines.hpp"
#include "main.hpp"

#include <fstream>

namespace blunted {

  void HarnessLoader<GeometryData>::Load(const std::string &filename, boost::intrusive_ptr< Resource<GeometryData> > resource) {
    if (!boost::filesystem::exists(filename)) return; // assets the fixtures do not have (e.g. referee cards) stay empty
    ASELoader loader;
    loader.Load(filename, resource);
  }

  boost::intrusive_ptr<Object> ObjectFactory::CreateObject(const std::string &name, e_ObjectType objectType, std::string postfix) {
    switch (objectType) {
      case e_ObjectType_Geometry: return boost::intrusive_ptr<Object>(new Geometry(name, objectType));
      case e_ObjectType_Light: return boost::intrusive_ptr<Object>(new Light(name));
      case e_ObjectType_Joint: return boost::intrusive_ptr<Object>(new Joint(name));
#ifdef HARNESS_HAS_SOUND
      case e_ObjectType_Sound: return boost::intrusive_ptr<Object>(new Sound(name));
#endif
      default: Log(e_FatalError, "ObjectFactory", "CreateObject", "unsupported object type in harness"); return boost::intrusive_ptr<Object>();
    }
  }

  // same as the original ObjectFactory::CopyObject for the object types the game's .object files use
  boost::intrusive_ptr<Object> ObjectFactory::CopyObject(boost::intrusive_ptr<Object> source, std::string postfix) {
    boost::intrusive_ptr<Object> bla;
    switch (source->GetObjectType()) {
      case e_ObjectType_Geometry: bla = new Geometry(*static_cast<Geometry*>(source.get()), postfix); break;
      case e_ObjectType_Light: bla = new Light(*static_cast<Light*>(source.get())); break;
      case e_ObjectType_Joint: bla = new Joint(*static_cast<Joint*>(source.get())); break;
      default: Log(e_FatalError, "ObjectFactory", "CopyObject", "Object type not supported by the harness"); break;
    }
    return bla;
  }

  // ---- verbatim from blunted2/src/base/utils.cpp (extracted by build.sh)
#include "utils_extracted.inc"

}

// ---- verbatim from GameplayFootball/src/utils.cpp
#include "gpf_utils_extracted.inc"

// ---- verbatim from GameplayFootball/src/gamedefines.cpp
struct index3 { int index[3]; };
#include "gpf_gamedefines_extracted.inc"
