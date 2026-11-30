// humanoid harness stub: AI_GetPass / AI_GetShotDirection (the real ones need the whole match); deterministic
// stand-ins, mirrored by the C# test world (HumanoidTestWorld)
#ifndef _HPP_AIFUNCTIONS
#define _HPP_AIFUNCTIONS
#include "../../gamedefines.hpp"
class Player;
void AI_GetPass(Player *player, e_FunctionType passType, const Vector3 &inputDirection, float inputPower, float autoDirectionBias, float autoPowerBias, Vector3 &resultingDirection, float &resultingPower, Player *&targetPlayer, Player *forcedTargetPlayer = 0);
Vector3 AI_GetShotDirection(Player *player, const Vector3 &inputDirection, float autoDirectionBias = 1.0f);
#endif
