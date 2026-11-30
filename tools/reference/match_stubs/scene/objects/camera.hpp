// full-match harness stub: the camera object is never created (the match keeps its camera values itself)
#ifndef _HPP_OBJECT_CAMERA
#define _HPP_OBJECT_CAMERA
#include "scene/object.hpp"
namespace blunted { class Camera : public Object { public: Camera(std::string name) : Object(name, e_ObjectType_Camera) {} }; }
#endif
