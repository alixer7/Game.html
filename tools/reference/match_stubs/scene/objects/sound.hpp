// full-match harness stub: sounds record nothing
#ifndef _HPP_OBJECT_SOUND
#define _HPP_OBJECT_SOUND
#include "scene/object.hpp"
#include "systems/isystem.hpp"
#include "types/resource.hpp"
namespace blunted {
  class SoundBuffer {};
  class Sound : public Object {
    public:
      Sound(std::string name) : Object(name, e_ObjectType_Sound) {}
      virtual ~Sound() {}
      void SetSoundBuffer(boost::intrusive_ptr < Resource<SoundBuffer> >) {}
      void SetGain(float) {}
      void SetPitch(float) {}
      void SetLoop(bool) {}
      void Poke(e_SystemType) {}
  };
}
#endif
