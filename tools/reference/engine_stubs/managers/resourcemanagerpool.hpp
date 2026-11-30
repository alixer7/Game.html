// harness stub
#ifndef _HPP_MANAGERS_RESOURCEPOOL
#define _HPP_MANAGERS_RESOURCEPOOL
#include "managers/resourcemanager.hpp"
#include "types/resource.hpp"
namespace blunted {
  class GeometryData;
  class Surface;
  // GeometryData is loaded with the ORIGINAL ASELoader (harness_support.cpp); textures are not loaded.
  template <> struct HarnessLoader<GeometryData> { static void Load(const std::string &filename, boost::intrusive_ptr< Resource<GeometryData> > resource); };
  template <> struct HarnessLoader<Surface> { static void Load(const std::string &filename, boost::intrusive_ptr< Resource<Surface> > resource) {} };
  class ResourceManagerPool {
    public:
      static ResourceManagerPool &GetInstance() { static ResourceManagerPool pool; return pool; }
      template <typename T> ResourceManager<T> *GetManager(e_ResourceType resourceType) {
        static ResourceManager<T> manager;
        return &manager;
      }
  };
}
#endif
