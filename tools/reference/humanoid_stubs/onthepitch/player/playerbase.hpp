// humanoid harness stub for PlayerBase: the members the humanoid uses, with the ORIGINAL GetLastTouchBias.
// Behaviour is mirrored by the C# test world (tests: HumanoidTestWorld.cs).
#ifndef _HPP_PLAYERBASE
#define _HPP_PLAYERBASE
#include "../../gamedefines.hpp"
#include "humanoid/humanoid.hpp"
#include "controller/icontroller.hpp"
class Match;
class PlayerData {
  public:
    PlayerData() : height(1.85f) {}
    float GetHeight() const { return height; }
    int GetSkinColor() const { return 1; }
    std::string GetHairStyle() const { return "short01"; }
    std::string GetHairColor() const { return "darkblonde"; }
    float height;
};
class PlayerBase {
  public:
    PlayerBase(Match *match, int id) : match(match), id(id), humanoid(0), lastTouchTime_ms(0), lastTouchType(e_TouchType_None), fixedPosition(0) {}
    virtual ~PlayerBase() {}
    int GetID() const { return id; }
    PlayerData *GetPlayerData() { return &playerData; }
    // a player without humanoid is the opponent dummy: fixed position, facing +x, standing still
    inline Vector3 GetPosition() const { return humanoid ? humanoid->GetPosition() : fixedPosition; }
    inline Vector3 GetDirectionVec() const { return humanoid ? humanoid->GetDirectionVec() : Vector3(1, 0, 0); }
    inline Vector3 GetBodyDirectionVec() const { return humanoid ? humanoid->GetBodyDirectionVec() : Vector3(1, 0, 0); }
    inline Vector3 GetMovement() const { return humanoid ? humanoid->GetMovement() : Vector3(0); }
    void RequestCommand(PlayerCommandQueue &commandQueue);
    IController *GetController() { return &controller; }
    IController *GetExternalController() { return 0; }
    bool GetDebug() const { return false; }
    virtual float GetStat(const char *name) const { return 0.4f + 0.05f * (strlen(name) % 9); }
    float GetMaxVelocity() const { return 8.32f; }
    unsigned long GetLastTouchTime_ms() { return lastTouchTime_ms; }
    void SetLastTouchTime_ms(unsigned long t) { lastTouchTime_ms = t; }
    e_TouchType GetLastTouchType() { return lastTouchType; }
    void SetLastTouchType(e_TouchType t) { lastTouchType = t; }
    float GetLastTouchBias(int decay_ms, unsigned long time_ms = 0); // original (humanoid_world.cpp)
    Match *match;
    int id;
    HumanoidBase *humanoid;
    PlayerData playerData;
    IController controller;
    unsigned long lastTouchTime_ms;
    e_TouchType lastTouchType;
    Vector3 fixedPosition;
};
#endif
