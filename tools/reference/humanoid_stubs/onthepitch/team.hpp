// humanoid harness stub for Team (see playerbase.hpp)
#ifndef _HPP_TEAM
#define _HPP_TEAM
#include "player/player.hpp"
class Team {
  public:
    Team(Match *match, int id, int side) : match(match), id(id), side(side), lastTouchPlayer(0), designatedPlayer(0), bestPossessionPlayerID(-1) {}
    Match *GetMatch() { return match; }
    int GetID() const { return id; }
    signed int GetSide() { return side; }
    void SetLastTouchPlayer(Player *player, e_TouchType touchType = e_TouchType_Intentional_Kicked);
    Player *GetLastTouchPlayer() const { return lastTouchPlayer; }
    float GetLastTouchBias(int decay_ms, unsigned long time_ms = 0) { return lastTouchPlayer ? lastTouchPlayer->GetLastTouchBias(decay_ms, time_ms) : 0; }
    void SelectPlayer(Player *player) {}
    float GetTeamPossessionAmount() const { return 1.0f; }
    Player *GetDesignatedTeamPossessionPlayer() { return designatedPlayer; }
    signed int GetBestPossessionPlayerID() { return bestPossessionPlayerID; }
    void UpdatePossessionStats() {}
    void GetActivePlayers(std::vector<Player*> &activePlayers) {} // no player images in the harness (the humanoid only reads the ball part)
    Match *match;
    int id;
    int side;
    Player *lastTouchPlayer;
    Player *designatedPlayer;
    int bestPossessionPlayerID;
};
#endif
