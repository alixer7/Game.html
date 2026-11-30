// full-match harness stub: no keys are pressed
#ifndef _HPP_MANAGERS_USEREVENT
#define _HPP_MANAGERS_USEREVENT
enum SDLKey { SDLK_BACKSPACE = 8, SDLK_F1 = 282 };
class UserEventManager {
  public:
    static UserEventManager &GetInstance() { static UserEventManager m; return m; }
    bool GetKeyboardState(SDLKey) const { return false; }
    void SetKeyboardState(SDLKey, bool) {}
};
#endif
