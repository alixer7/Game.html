// humanoid harness stub for Match: ball, two teams, mental images (original GetMentalImage logic),
// animation position cache (original), put timing. Mirrored by the C# test world.
#ifndef _HPP_FOOTBALL_MATCH
#define _HPP_FOOTBALL_MATCH
#include "../gamedefines.hpp"
#include "ball.hpp"
#include "team.hpp"
#include "AIsupport/mentalimage.hpp"
#include "player/humanoid/animcollection.hpp"
class MatchData {
  public:
    MatchData() { shots[0] = 0; shots[1] = 0; }
    void AddShot(int teamID) { shots[teamID] += 1; }
    int shots[2];
};
class Match {
  public:
    Match();
    Ball *GetBall() { return ball; }
    Team *GetTeam(int id) { return teams[id]; }
    Player *GetPlayer(int playerID);
    const MentalImage *GetMentalImage(int history_ms);
    void UpdateLatestMentalImageBallPredictions();
    void TakeMentalImageSnapshot();
    bool GetPause() { return false; }
    bool IsInPlay() const { return true; }
    bool IsInSetPiece() const { return false; }
    int GetLastTouchTeamID() const { return lastTouchTeamID; }
    void SetLastTouchTeamID(int id, e_TouchType touchType) { lastTouchTeamID = id; }
    Player *GetDesignatedPossessionPlayer() { return designatedPossessionPlayer; }
    Player *GetBallRetainer() { return ballRetainer; }
    void SetBallRetainer(Player *retainer) { ballRetainer = retainer; }
    unsigned long GetActualTime_ms() const { return actualTime_ms; }
    unsigned long GetPreviousPutTime_ms() { return previousPutTime_ms; }
    MatchData *GetMatchData() { return &matchData; }
    std::vector<Vector3> &GetAnimPositionCache(Animation *anim) { return animPositionCache.find(anim)->second; }
    void CacheAnimPositions(boost::shared_ptr<AnimCollection> anims);
    bool IsBallInGoal() const { return false; }
    Ball *ball;
    Team *teams[2];
    Player *players[2];
    Player *designatedPossessionPlayer;
    Player *ballRetainer;
    int lastTouchTeamID;
    unsigned long actualTime_ms;
    unsigned long previousPutTime_ms;
    MatchData matchData;
    std::vector<MentalImage*> mentalImages;
    std::map < Animation*, std::vector<Vector3> > animPositionCache;
};
#endif
