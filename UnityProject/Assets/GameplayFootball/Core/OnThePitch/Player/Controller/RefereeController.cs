// Port of src/onthepitch/player/controller/refereecontroller.{hpp,cpp}: movement of the referee and the linesmen.
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.

using System.Collections.Generic;
using GameplayFootball.Blunted;
using static GameplayFootball.Blunted.BluntMath;
using static GameplayFootball.GameDefines;
using static GameplayFootball.AnimUtils;
using static GameplayFootball.AIfunctions;
using Vector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball
{
    public sealed class RefereeController : IController
    {
        public RefereeController(Match match) : base(match)
        {
        }

        public PlayerOfficial CastPlayer() { return (PlayerOfficial)player; }

        public void GetForceField(List<ForceSpot> forceField)
        {
            {
                ForceSpot forceSpot = ForceSpot.Create();
                forceSpot.origin = match.GetBall().GetAveragePosition(2000).Get2D() * 0.6f;
                forceSpot.magnetType = e_MagnetType.e_MagnetType_Attract;
                forceSpot.decayType = e_DecayType.e_DecayType_Constant;
                forceSpot.power = 0.5f;
                forceField.Add(forceSpot);
            }

            {
                ForceSpot forceSpot = ForceSpot.Create();
                forceSpot.origin = match.GetBall().Predict(200).Get2D();
                forceSpot.magnetType = e_MagnetType.e_MagnetType_Repel;
                forceSpot.decayType = e_DecayType.e_DecayType_Variable;
                forceSpot.power = 0.5f;
                forceSpot.scale = 10.0f;
                forceField.Add(forceSpot);
            }

            List<Player> players = new List<Player>();
            match.GetActiveTeamPlayers(0, players); // todo: only closest players will do
            match.GetActiveTeamPlayers(1, players);
            for (int i = 0; i < players.Count; i++)
            {
                ForceSpot forceSpot = ForceSpot.Create();
                forceSpot.origin = players[i].GetPosition() + players[i].GetMovement() * 0.4f;
                forceSpot.magnetType = e_MagnetType.e_MagnetType_Repel;
                forceSpot.decayType = e_DecayType.e_DecayType_Variable;
                forceSpot.power = 0.5f;
                forceSpot.scale = 10.0f;
                forceField.Add(forceSpot);
            }
        }

        public override void RequestCommand(PlayerCommandQueue commandQueue)
        {
            switch (CastPlayer().GetOfficialType())
            {
                case e_OfficialType.e_OfficialType_Referee:
                    if (match.GetReferee().GetBuffer().active == true &&
                        (match.GetReferee().GetCurrentFoulType() == 2 || match.GetReferee().GetCurrentFoulType() == 3) &&
                        match.GetReferee().GetBuffer().prepareTime > match.GetActualTime_ms() + 5000)
                    { // FOUL, walk towards offender

                        Vector3 desiredPosition = match.GetReferee().GetCurrentFoulPlayer().GetPosition() + (CastPlayer().GetPosition() - match.GetReferee().GetCurrentFoulPlayer().GetPosition()).GetNormalized(0) * (float)2.0;

                        if ((CastPlayer().GetPosition() - desiredPosition).GetLength() > 2.0)
                        {
                            PlayerCommand command = new PlayerCommand();
                            command.desiredFunctionType = e_FunctionType.e_FunctionType_Movement;
                            command.useDesiredMovement = true;
                            command.useDesiredLookAt = true;
                            command.desiredDirection = (desiredPosition - CastPlayer().GetPosition()).GetNormalized(CastPlayer().GetDirectionVec());
                            command.desiredVelocityFloat = RangeVelocity((desiredPosition - CastPlayer().GetPosition()).GetLength() * 1.0f);
                            command.desiredLookAt = match.GetReferee().GetCurrentFoulPlayer().GetPosition();
                            commandQueue.Add(command);
                        }
                        else
                        {
                            {
                                PlayerCommand command = new PlayerCommand();
                                command.desiredFunctionType = e_FunctionType.e_FunctionType_Special;
                                command.useDesiredMovement = false;
                                command.useDesiredLookAt = false;
                                command.useSpecialVar1 = true;
                                command.specialVar1 = 3;
                                commandQueue.Add(command);
                            }

                            {
                                PlayerCommand command = new PlayerCommand();
                                command.desiredFunctionType = e_FunctionType.e_FunctionType_Movement;
                                command.useDesiredMovement = true;
                                command.useDesiredLookAt = true;
                                command.desiredDirection = (desiredPosition - CastPlayer().GetPosition()).GetNormalized(CastPlayer().GetDirectionVec());
                                command.desiredVelocityFloat = idleVelocity;
                                command.desiredLookAt = match.GetReferee().GetCurrentFoulPlayer().GetPosition();
                                commandQueue.Add(command);
                            }
                        }
                    }
                    else
                    { // NORMAL
                        PlayerCommand command = new PlayerCommand();
                        command.desiredFunctionType = e_FunctionType.e_FunctionType_Movement;
                        command.useDesiredMovement = true;
                        command.useDesiredLookAt = true;

                        List<ForceSpot> forceField = new List<ForceSpot>();
                        GetForceField(forceField);
                        Vector3 desiredPosition = CastPlayer().GetPosition() + AI_GetForceFieldMovement(forceField, CastPlayer().GetPosition());

                        command.desiredDirection = (desiredPosition - CastPlayer().GetPosition()).GetNormalized(CastPlayer().GetDirectionVec());
                        command.desiredVelocityFloat = clamp((desiredPosition - CastPlayer().GetPosition()).GetLength() * distanceToVelocityMultiplier * 0.5f, idleVelocity, sprintVelocity); // take it easy, we are the ref
                        command.desiredLookAt = match.GetBall().Predict(60).Get2D();

                        commandQueue.Add(command);
                    }
                    break;

                case e_OfficialType.e_OfficialType_Linesman:
                    {
                        PlayerCommand command = new PlayerCommand();
                        command.desiredFunctionType = e_FunctionType.e_FunctionType_Movement;
                        command.useDesiredMovement = true;
                        command.useDesiredLookAt = true;

                        float offside;
                        Vector3 desiredPosition;
                        if (player.GetPosition().y < 0)
                        {
                            offside = AI_GetOffsideLine(match, match.GetMentalImage(0), 1);
                            desiredPosition = new Vector3(offside, -(pitchHalfH + 0.8f), 0);
                        }
                        else
                        {
                            offside = AI_GetOffsideLine(match, match.GetMentalImage(0), 0);
                            desiredPosition = new Vector3(offside, pitchHalfH + 0.8f, 0);
                        }

                        command.desiredDirection = (desiredPosition - CastPlayer().GetPosition()).GetNormalized(CastPlayer().GetDirectionVec());
                        command.desiredVelocityFloat = RangeVelocity((desiredPosition - CastPlayer().GetPosition()).GetLength() * distanceToVelocityMultiplier);
                        command.desiredLookAt = new Vector3(desiredPosition.x, 0, 0);

                        commandQueue.Add(command);
                    }
                    break;
            }
        }

        public override void Process()
        {
        }

        public override Vector3 GetDirection()
        {
            return player.GetDirectionVec();
        }

        public override float GetFloatVelocity()
        {
            return player.GetFloatVelocity();
        }

        public override int GetReactionTime_ms()
        {
            return 60;
        }

        public override void Reset()
        {
        }
    }
}
