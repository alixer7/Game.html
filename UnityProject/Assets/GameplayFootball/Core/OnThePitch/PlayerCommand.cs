// Port of TouchInfo / PlayerCommand from src/gamedefines.hpp.
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.
//
// C++ copies these structs by value (a command is copied into Anim::originatingCommand, previousAnim is
// a copy of currentAnim...). They are classes here, so every C++ value copy is an explicit Clone() / CopyFrom().
// The constructors set exactly the defaults of the C++ constructors.

using System.Collections.Generic;
using GameplayFootball.Blunted;
using static GameplayFootball.GameDefines;

namespace GameplayFootball
{
    public sealed class TouchInfo
    {
        public Vector3 inputDirection;
        public float inputPower = 0;

        public float autoDirectionBias = 0;
        public float autoPowerBias = 0;

        /// <summary>inputdirection after pass function</summary>
        public Vector3 desiredDirection;
        public float desiredPower = 0;
        /// <summary>null == do not use</summary>
        public IHumanoidPlayer targetPlayer = null;
        /// <summary>null == do not use</summary>
        public IHumanoidPlayer forcedTargetPlayer = null;

        public TouchInfo Clone()
        {
            return (TouchInfo)MemberwiseClone(); // all fields are values or (non-owned) references
        }
    }

    public sealed class PlayerCommand
    {
        /* specialVar1:
          1: happy celebration
          2: inverse celebration (feeling bad)
          3: referee showing card
        */

        public e_FunctionType desiredFunctionType = e_FunctionType.e_FunctionType_Movement;

        public bool useDesiredMovement = false;
        public Vector3 desiredDirection;
        public e_StrictMovement strictMovement = e_StrictMovement.e_StrictMovement_Dynamic;

        public float desiredVelocityFloat = idleVelocity;

        public bool useDesiredLookAt = false;
        /// <summary>absolute 'look at' position on pitch</summary>
        public Vector3 desiredLookAt;

        /// <summary>Not initialised by the C++ constructor (indeterminate); every code path that builds a
        /// command with touch info sets it explicitly.</summary>
        public bool useTouchInfo = false;
        public TouchInfo touchInfo = new TouchInfo();

        public bool onlyDeflectAnimsThatPickupBall = false;

        public bool useTripType = false;
        /// <summary>only applicable for trip anims</summary>
        public int tripType = 1;

        public bool useDesiredTripDirection = false;
        public Vector3 desiredTripDirection;

        public bool useSpecialVar1 = false;
        public int specialVar1 = 0;
        public bool useSpecialVar2 = false;
        public int specialVar2 = 0;

        public int modifier = 0;

        public PlayerCommand Clone()
        {
            PlayerCommand copy = (PlayerCommand)MemberwiseClone();
            copy.touchInfo = touchInfo.Clone();
            return copy;
        }
    }

    /// <summary>typedef std::vector&lt;PlayerCommand&gt; PlayerCommandQueue;</summary>
    public sealed class PlayerCommandQueue : List<PlayerCommand>
    {
    }
}
