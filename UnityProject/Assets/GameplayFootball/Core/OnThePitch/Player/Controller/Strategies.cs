// Port of src/onthepitch/player/controller/strategies/*: off-the-ball positioning of AI players.
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.
//
// Not ported: CelebrationStrategy (never instantiated by the original) and CalculateBestAchievableTarget (only
// referenced from disabled code).

using System;
using GameplayFootball.Blunted;
using static GameplayFootball.Blunted.BluntMath;
using static GameplayFootball.GameDefines;
using static GameplayFootball.AIfunctions;
using Vector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball
{
    public abstract class Strategy
    {
        protected ElizaController controller;
        protected string name = "";

        // for convenience
        protected PlayerBase player;
        protected Team team;
        protected Match match;

        protected Strategy(ElizaController controller)
        {
            this.controller = controller;
            player = controller.GetPlayer();
            team = controller.GetTeam();
            match = controller.GetMatch();
        }

        public Player CastPlayer() { return (Player)player; }
        public abstract void RequestInput(MentalImage mentalImage, ref Vector3 direction, ref float velocity);
        public string GetName() { return name; }

        /// <summary>Shared tail of the three field strategies (identical in the original).</summary>
        protected void SetInputTowards(Vector3 desiredPosition, bool laziness, ref Vector3 direction, ref float velocity)
        {
            direction = (desiredPosition - player.GetPosition()).GetNormalized(player.GetDirectionVec());
            float desiredVelocity = (desiredPosition - player.GetPosition()).GetLength() * distanceToVelocityMultiplier;
            if (laziness) desiredVelocity = controller.GetLazyVelocity(desiredVelocity);
            desiredVelocity = clamp(desiredVelocity, 0, sprintVelocity);
            velocity = desiredVelocity;
        }
    }

    public sealed class DefaultDefenseStrategy : Strategy
    {
        public DefaultDefenseStrategy(ElizaController controller) : base(controller) { name = "default defense"; }

        public override void RequestInput(MentalImage mentalImage, ref Vector3 direction, ref float velocity)
        {
            bool offensiveComponents = true;
            bool defensiveComponents = true;
            bool laziness = true;

            Vector3 desiredPosition_static = team.GetController().GetAdaptedFormationPosition(CastPlayer(), false);
            Vector3 desiredPosition_dynamic = team.GetController().GetAdaptedFormationPosition(CastPlayer(), true);
            float actionDistance = NormalizedClamp(player.GetPosition().GetDistance(match.GetDesignatedPossessionPlayer().GetPosition()), 15.0f, 20.0f);
            float staticPositionBias = curve(1.0f * actionDistance, 1.0f); // lower values = swap position with other players' formation positions more easily
            Vector3 desiredPosition = desiredPosition_static * staticPositionBias + desiredPosition_dynamic * (1.0f - staticPositionBias);

            if (offensiveComponents)
            {
                float attackBias = NormalizedClamp((controller.GetFadingTeamPossessionAmount() - 0.5f) * 1.0f, 0.2f, 0.9f);
                Vector3 supportPosition = controller.GetSupportPosition_ForceField(mentalImage, desiredPosition);
                desiredPosition = desiredPosition * (1.0f - attackBias) + supportPosition * attackBias;
            }

            if (defensiveComponents)
            {
                float mindset = AI_GetMindSet(CastPlayer().GetDynamicFormationEntry().role);
                controller.AddDefensiveComponent(ref desiredPosition, MathF.Pow(clamp(1.9f - mindset - controller.GetFadingTeamPossessionAmount(), 0.0f, 1.0f), 0.7f));
                team.GetController().ApplyOffsideTrap(ref desiredPosition);
            }

            SetInputTowards(desiredPosition, laziness, ref direction, ref velocity);
        }
    }

    public sealed class DefaultMidfieldStrategy : Strategy
    {
        public DefaultMidfieldStrategy(ElizaController controller) : base(controller) { name = "default midfield"; }

        public override void RequestInput(MentalImage mentalImage, ref Vector3 direction, ref float velocity)
        {
            bool offensiveComponents = true;
            bool defensiveComponents = true;
            bool laziness = true;

            Vector3 desiredPosition_static = team.GetController().GetAdaptedFormationPosition(CastPlayer(), false);
            Vector3 desiredPosition_dynamic = team.GetController().GetAdaptedFormationPosition(CastPlayer(), true);
            float actionDistance = NormalizedClamp(player.GetPosition().GetDistance(match.GetDesignatedPossessionPlayer().GetPosition()), 15.0f, 20.0f);
            float staticPositionBias = curve(0.9f * actionDistance, 1.0f);
            Vector3 desiredPosition = desiredPosition_static * staticPositionBias + desiredPosition_dynamic * (1.0f - staticPositionBias);

            if (offensiveComponents)
            {
                float attackBias = NormalizedClamp((controller.GetFadingTeamPossessionAmount() - 0.5f) * 1.0f, 0.1f, 0.7f);
                bool makeRun = false;
                if (attackBias > 0.9f)
                {
                    if (team.GetController().GetEndApplyAttackingRun_ms() > match.GetActualTime_ms() && team.GetController().GetAttackingRunPlayer() == player)
                    {
                        makeRun = true;
                    }
                }
                Vector3 supportPosition = controller.GetSupportPosition_ForceField(mentalImage, desiredPosition, makeRun);
                desiredPosition = desiredPosition * (1.0f - attackBias) + supportPosition * attackBias;
            }

            if (defensiveComponents)
            {
                float mindset = AI_GetMindSet(CastPlayer().GetDynamicFormationEntry().role);
                controller.AddDefensiveComponent(ref desiredPosition, MathF.Pow(clamp(1.5f - mindset - controller.GetFadingTeamPossessionAmount(), 0.0f, 1.0f), 0.7f));
                team.GetController().ApplyOffsideTrap(ref desiredPosition);
            }

            SetInputTowards(desiredPosition, laziness, ref direction, ref velocity);
        }
    }

    public sealed class DefaultOffenseStrategy : Strategy
    {
        public DefaultOffenseStrategy(ElizaController controller) : base(controller) { name = "default offense"; }

        public override void RequestInput(MentalImage mentalImage, ref Vector3 direction, ref float velocity)
        {
            bool offensiveComponents = true;
            bool defensiveComponents = true;
            bool laziness = true;

            Vector3 desiredPosition_static = team.GetController().GetAdaptedFormationPosition(CastPlayer(), false);
            Vector3 desiredPosition_dynamic = team.GetController().GetAdaptedFormationPosition(CastPlayer(), true);
            float actionDistance = NormalizedClamp(player.GetPosition().GetDistance(match.GetDesignatedPossessionPlayer().GetPosition()), 15.0f, 20.0f);
            float staticPositionBias = curve(0.8f * actionDistance, 1.0f);
            Vector3 desiredPosition = desiredPosition_static * staticPositionBias + desiredPosition_dynamic * (1.0f - staticPositionBias);

            if (offensiveComponents)
            {
                float attackBias = NormalizedClamp((controller.GetFadingTeamPossessionAmount() - 0.5f) * 1.0f, 0.1f, 0.6f);
                bool makeRun = false;
                if (attackBias > 0.7f)
                {
                    if (team.GetController().GetEndApplyAttackingRun_ms() > match.GetActualTime_ms() && team.GetController().GetAttackingRunPlayer() == player)
                    {
                        makeRun = true;
                    }
                }
                Vector3 supportPosition = controller.GetSupportPosition_ForceField(mentalImage, desiredPosition, makeRun);
                desiredPosition = desiredPosition * (1.0f - attackBias) + supportPosition * attackBias;
            }

            if (defensiveComponents)
            {
                float mindset = AI_GetMindSet(CastPlayer().GetDynamicFormationEntry().role);
                controller.AddDefensiveComponent(ref desiredPosition, MathF.Pow(clamp(1.3f - mindset - controller.GetFadingTeamPossessionAmount(), 0.0f, 1.0f), 0.7f));
            }

            SetInputTowards(desiredPosition, laziness, ref direction, ref velocity);
        }
    }

    public sealed class GoalieDefaultStrategy : Strategy
    {
        bool ballBoundForGoal;
        float ballBoundForGoal_ycoord;

        public GoalieDefaultStrategy(ElizaController controller) : base(controller)
        {
            name = "goalie default";
            ballBoundForGoal_ycoord = 0.0f;
        }

        public bool IsBallBoundForGoal() { return ballBoundForGoal; }

        public override void RequestInput(MentalImage mentalImage, ref Vector3 direction, ref float velocity)
        {
            float lineDistance = 10.0f; // default distance keeper stays in front of goal line

            Vector3 ballPos = mentalImage.GetBallPrediction((uint)(600 + CastPlayer().GetTimeNeededToGetToBall_ms() * 0.2f)).Get2D();

            Vector3 targetPos = new Vector3((pitchHalfW - lineDistance) * team.GetSide(), 0, 0);
            Vector3 goalPos = new Vector3(pitchHalfW * team.GetSide(), 0, 0);

            float maxVelocity = sprintVelocity;

            if (ballPos.x * team.GetSide() > 0)
            { // optimization
                CalculateIfBallIsBoundForGoal(mentalImage);

                if (!IsBallBoundForGoal())
                {
                    maxVelocity = sprintVelocity;

                    // stand between ball and the middle of the goal
                    Vector3 toPost1 = new Vector3(pitchHalfW * team.GetSide(), 3.7f, 0) - ballPos;
                    Vector3 toPost2 = new Vector3(pitchHalfW * team.GetSide(), -3.7f, 0) - ballPos;
                    float angle = toPost2.GetAngle2D(toPost1);
                    Vector3 middle = toPost1.GetRotated2D(angle * 0.5f).GetNormalized(new Vector3(team.GetSide(), 0, 0));

                    Line ballToGoal = new Line();
                    ballToGoal.SetVertex(0, ballPos);
                    ballToGoal.SetVertex(1, ballPos + middle);
                    Line backLine = new Line();
                    backLine.SetVertex(0, new Vector3((pitchHalfW - 0.7f) * team.GetSide(), -pitchHalfH, 0));
                    backLine.SetVertex(1, new Vector3((pitchHalfW - 0.7f) * team.GetSide(), pitchHalfH, 0));
                    Vector3 intersect = ballToGoal.GetIntersectionPoint(backLine).Get2D();
                    intersect.y = clamp(intersect.y, -3.7f, 3.7f);
                    ballToGoal.SetVertex(1, intersect);

                    float awayFromGoalOffset_m = 0.7f; // meters away from goal line (over the ballToGoal line, not straight forward)
                    float awayFromGoalBias = 0.3f; // factor between goal and ball
                    awayFromGoalBias *= NormalizedClamp(controller.GetFadingTeamPossessionAmount(), 1.0f, 1.5f);

                    if (controller.GetFadingTeamPossessionAmount() < 1.0f)
                    {
                        Player opp = controller.GetOppTeam().GetDesignatedTeamPossessionPlayer();
                        Vector3 oppPos = opp.GetPosition() + opp.GetMovement() * 0.32f;
                        if (opp.HasPossession() == false)
                        {
                            ballToGoal.SetVertex(0, oppPos * 0.6f + ballPos * 0.4f);
                        }
                        else
                        {
                            ballToGoal.SetVertex(0, oppPos * 0.4f + ballPos * 0.6f);
                        }

                        float shootThreshold = 20.0f; // average/base value; this distance is dynamic
                        float oppToGoalDistance = (goalPos - oppPos).GetLength();
                        float oppToThresholdDistance = clamp(oppToGoalDistance - shootThreshold * NormalizedClamp(oppToGoalDistance, 0.0f, shootThreshold * 2.0f), 0.0f, pitchHalfW); // variable threshold distance
                        Vector3 shootingPoint = oppPos + (goalPos - oppPos).GetNormalized(0) * oppToThresholdDistance;
                        Player mate = AI_GetClosestPlayer(team, shootingPoint, false, CastPlayer());
                        float mateToThresholdDistance = 99999;
                        if (mate != null)
                        {
                            Vector3 matePos = mate.GetPosition() + mate.GetMovement() * 0.24f;
                            mateToThresholdDistance = (shootingPoint - matePos).GetLength();
                        }
                        if (mateToThresholdDistance > oppToThresholdDistance + 1.0f)
                        { // come out, brave keeper!
                            awayFromGoalBias = 1.0f;
                            Player oppHelper = AI_GetClosestPlayer(controller.GetOppTeam(), goalPos, false, opp);
                            if (oppHelper != null)
                            {
                                Vector3 oppHelperPosition = oppHelper.GetPosition() + oppHelper.GetMovement() * 0.32f;
                                float helperShootThreshold = 24.0f;
                                float oppHelperToGoalDistance = (goalPos - oppHelperPosition).GetLength();
                                float oppHelperToThresholdDistance = clamp(oppHelperToGoalDistance - helperShootThreshold * NormalizedClamp(oppHelperToGoalDistance, 0.0f, helperShootThreshold * 2.0f), 0.0f, pitchHalfW);
                                Vector3 helperShootingPoint = oppHelperPosition + (goalPos - oppHelperPosition).GetNormalized(0) * oppHelperToThresholdDistance;
                                Player mateHelper = AI_GetClosestPlayer(team, helperShootingPoint, false, CastPlayer());
                                float mateHelperToThresholdDistance = 99999;
                                if (mateHelper != null) mateHelperToThresholdDistance = (helperShootingPoint - (mateHelper.GetPosition() + mateHelper.GetMovement() * 0.24f)).GetLength();
                                float secondaryDistanceDiff = 0.0f;
                                if (mateHelperToThresholdDistance > oppHelperToThresholdDistance) secondaryDistanceDiff = NormalizedClamp(mateHelperToThresholdDistance - oppHelperToThresholdDistance, 0.0f, 2.0f);
                                float helperVSPrimaryDistanceRatio = 1.0f - NormalizedClamp(oppHelperToThresholdDistance / (oppToThresholdDistance + 0.0001f), 1.0f, 1.5f);
                                helperVSPrimaryDistanceRatio *= 0.7f; // always allow some coming out despite opp mate danger
                                awayFromGoalBias = clamp(1.0f - (secondaryDistanceDiff * helperVSPrimaryDistanceRatio), 0.0f, 1.0f);
                            }
                        }
                    } // end keeper come out code

                    bool applyRushOut = team.GetController().GetEndApplyKeeperRush_ms() > match.GetActualTime_ms();
                    if (applyRushOut) awayFromGoalBias = 1.0f;

                    float distance = Math.Max(ballToGoal.GetLength() - 0.5f, 0.0f); // keep distance from target, we don't want to overshoot
                    awayFromGoalOffset_m = clamp(distance * awayFromGoalBias, awayFromGoalOffset_m, pitchHalfW);
                    targetPos = ballToGoal.GetVertex(1) + (ballToGoal.GetVertex(0) - ballToGoal.GetVertex(1)).GetNormalized(0) * awayFromGoalOffset_m;

                    float distanceToBallToGoalLine = ballToGoal.GetDistanceToPoint(player.GetPosition(), out float u);
                    if ((targetPos - goalPos).GetLength() < (player.GetPosition() - goalPos).GetLength() &&
                        distanceToBallToGoalLine < 1.0f && u > 0.0f) maxVelocity = walkVelocity;

                    targetPos.x = clamp(targetPos.x, -pitchHalfW + 0.2f, pitchHalfW - 0.2f); // not very useful to stand behind backline
                }
                else
                {
                    maxVelocity = sprintVelocity;
                    Line ballToGoal = new Line();
                    ballToGoal.SetVertex(0, mentalImage.GetBallPrediction(10).Get2D());
                    float minGoalLineDist = 0.4f;
                    Vector3 ballOverGoalLinePos = new Vector3(pitchHalfW * team.GetSide(), ballBoundForGoal_ycoord, 0);
                    ballOverGoalLinePos += (ballToGoal.GetVertex(0) - ballOverGoalLinePos).GetNormalized(0) * minGoalLineDist;
                    ballToGoal.SetVertex(1, ballOverGoalLinePos);
                    ballToGoal.GetDistanceToPoint(player.GetPosition() + player.GetMovement() * 0.05f, out float u);
                    u = clamp(u, 0.0f, 1.0f);
                    targetPos = ballToGoal.GetVertex(0) + (ballToGoal.GetVertex(1) - ballToGoal.GetVertex(0)) * u;
                    targetPos.z = (float)0.0;
                    targetPos.x = clamp(targetPos.x, -pitchHalfW + 0.2f, pitchHalfW - 0.2f); // not very useful to stand behind line
                }
            }

            direction = targetPos - player.GetPosition();
            velocity = clamp(direction.GetLength() * distanceToVelocityMultiplier, idleVelocity, maxVelocity);
            direction.Normalize(player.GetDirectionVec());
        }

        public void CalculateIfBallIsBoundForGoal(MentalImage mentalImage)
        {
            ballBoundForGoal = false;
            bool intersect = false;
            ballBoundForGoal_ycoord = 0;
            int side = team.GetSide();

            float panic = 1.02f + (1.0f - (CastPlayer().GetStat("mental_defensivepositioning") * 0.6f + CastPlayer().GetStat("mental_vision") * 0.4f)) * 0.5f;

            if (mentalImage.GetBallPrediction(4000).x * side > pitchHalfW && (player.GetPosition() - mentalImage.GetBallPrediction(250)).GetLength() < 32.0f)
            { // only if ball is close enough (cpu optimization)
                Line ballToGoal = new Line();
                ballToGoal.SetVertex(0, mentalImage.GetBallPrediction(0).Get2D());
                ballToGoal.SetVertex(1, mentalImage.GetBallPrediction(800).Get2D());
                Line goalLine = new Line();
                goalLine.SetVertex(0, new Vector3(pitchHalfW * side, -pitchHalfH, 0));
                goalLine.SetVertex(1, new Vector3(pitchHalfW * side, pitchHalfH, 0));
                Vector3 intersectPoint = ballToGoal.GetIntersectionPoint(goalLine).Get2D();
                if (Math.Abs(intersectPoint.y) > 3.7 * panic) intersect = false; else intersect = true;

                if (intersect)
                {
                    ballBoundForGoal_ycoord = intersectPoint.y;
                    ballBoundForGoal = true;
                }
            }
        }
    }
}
