// harness stub: a name -> resource cache. Fetch() loads GeometryData with the ORIGINAL ASELoader.
#ifndef _HPP_MANAGERS_RESOURCE
#define _HPP_MANAGERS_RESOURCE
#include "defines.hpp"
#include "base/log.hpp"
#include "base/utils.hpp"
#include "types/loader.hpp"
namespace blunted {
  template <typename T> class Resource;
  template <typename T> struct HarnessLoader; // specialised in managers/resourcemanagerpool.hpp
  template <typename T>
  class ResourceManager {
    public:
      boost::intrusive_ptr< Resource<T> > Fetch(const std::string &filename, bool load = true, bool useExisting = true) {
        typename std::map< std::string, boost::intrusive_ptr< Resource<T> > >::iterator iter = resources.find(filename);
        if (iter != resources.end() && useExisting) return iter->second;
        boost::intrusive_ptr< Resource<T> > resource(new Resource<T>(filename));
        if (load) HarnessLoader<T>::Load(filename, resource);
        resources[filename] = resource;
        return resource;
      }
      boost::intrusive_ptr< Resource<T> > FetchCopy(const std::string &srcName, const std::string &destName, bool &alreadyThere) {
        alreadyThere = false;
        boost::intrusive_ptr< Resource<T> > src = Fetch(srcName, true, true);
        boost::intrusive_ptr< Resource<T> > copy(new Resource<T>(*src, destName));
        resources[destName] = copy;
        return copy;
      }
      std::map< std::string, boost::intrusive_ptr< Resource<T> > > resources;
  };
}
#endif
