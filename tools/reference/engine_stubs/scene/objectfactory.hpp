// harness stub: creates the object types the loaders need
#ifndef _HPP_OBJECTFACTORY
#define _HPP_OBJECTFACTORY
#include "defines.hpp"
#include "scene/object.hpp"
namespace blunted {
  class ObjectFactory {
    public:
      static ObjectFactory &GetInstance() { static ObjectFactory factory; return factory; }
      boost::intrusive_ptr<Object> CreateObject(const std::string &name, e_ObjectType objectType, std::string postfix = "_copy");
      boost::intrusive_ptr<Object> CopyObject(boost::intrusive_ptr<Object> source, std::string postfix = "_copy");
  };
}
#endif
