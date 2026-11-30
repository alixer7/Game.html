// full-match harness stub: the engine clock. The original creates the players before the game clock is reset to 0,
// so their creation time is later than the first snapshot times (C#: HumanoidBase.DefaultCreationTime_ms).
#ifndef _HPP_MANAGERS_ENVIRONMENT
#define _HPP_MANAGERS_ENVIRONMENT
class EnvironmentManager {
  public:
    static EnvironmentManager &GetInstance() { static EnvironmentManager e; return e; }
    unsigned long GetTime_ms() { return time_ms; }
    unsigned long time_ms = 1000000000UL;
};
#endif
