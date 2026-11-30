// full-match harness stub (engine_stubs version plus sound buffers)
#ifndef _HPP_MANAGERS_RESOURCEPOOL
#define _HPP_MANAGERS_RESOURCEPOOL
#include "managers/resourcemanager.hpp"
#include "types/resource.hpp"
namespace blunted {
  class GeometryData;
  class Surface;
  class SoundBuffer;
  template <> struct HarnessLoader<GeometryData> { static void Load(const std::string &filename, boost::intrusive_ptr< Resource<GeometryData> > resource); };
  template <> struct HarnessLoader<Surface> { static void Load(const std::string &, boost::intrusive_ptr< Resource<Surface> >) {} };
  template <> struct HarnessLoader<SoundBuffer> { static void Load(const std::string &, boost::intrusive_ptr< Resource<SoundBuffer> >) {} };
  class ResourceManagerPool {
    public:
      static ResourceManagerPool &GetInstance() { static ResourceManagerPool pool; return pool; }
      template <typename T> ResourceManager<T> *GetManager(e_ResourceType) {
        static ResourceManager<T> manager;
        return &manager;
      }
  };
}
#endif
