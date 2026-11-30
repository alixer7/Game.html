// humanoid harness stub for Player (see playerbase.hpp)
#ifndef _HPP_PLAYER
#define _HPP_PLAYER
#include "playerbase.hpp"
class Team;
class Player : public PlayerBase {
  public:
    Player(Match *match, Team *team, int id) : PlayerBase(match, id), team(team), triggerControlledBallCollision(false), role(e_PlayerRole_CM) {}
    Team *GetTeam() { return team; }
    int GetTeamID() const;
    bool HasPossession() const;
    bool AllowLastDitch(bool includingPossessionAmount = true) const { return false; }
    void UpdatePossessionStats(bool onInterval = true) {}
    float GetClosestOpponentDistance() const;
    FormationEntry GetFormationEntry() { FormationEntry e; e.role = role; return e; }
    FormationEntry GetDynamicFormationEntry() { return GetFormationEntry(); }
    int GetTimeNeededToGetToBall_ms() const;
    int GetTimeNeededToGetToBall_optimistic_ms() const { return GetTimeNeededToGetToBall_ms(); }
    int GetDesiredTimeToBall_ms() const { return GetTimeNeededToGetToBall_ms(); }
    void TriggerControlledBallCollision() { triggerControlledBallCollision = true; }
    bool IsControlledBallCollisionTriggered() { return triggerControlledBallCollision; }
    void ResetControlledBallCollisionTrigger() { triggerControlledBallCollision = false; }
    bool IsActive() { return true; }
    float GetFloatVelocity() { return GetMovement().GetLength(); }
    Team *team;
    bool triggerControlledBallCollision;
    e_PlayerRole role;
};
#endif
