// Port of src/onthepitch/player/controller/icontroller.{hpp,cpp}: base of the player controllers (AI, human, referee).
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.

using System;
using GameplayFootball.Blunted;

namespace GameplayFootball
{
    public abstract class IController : IHumanoidController
    {
        protected PlayerBase player;
        protected Match match;
        protected IController fallbackController;

        protected IController(Match match)
        {
            this.match = match;
            fallbackController = null;
        }

        public abstract void RequestCommand(PlayerCommandQueue commandQueue);
        public virtual void Process() { }
        public abstract Vector3 GetDirection();
        public abstract float GetFloatVelocity();

        public virtual void SetPlayer(PlayerBase player)
        {
            this.player = player;
        }

        // for convenience
        public PlayerBase GetPlayer() { return player; }
        public Match GetMatch() { return match; }

        public virtual int GetReactionTime_ms()
        {
            return IControllerReactionTime_ms();
        }

        /// <summary>IController::GetReactionTime_ms, for derived classes that call it past an intermediate override
        /// (C++ IController::GetReactionTime_ms(); C# has no base.base).</summary>
        protected int IControllerReactionTime_ms()
        {
            return (int)MathF.Round(80.0f - player.GetStat("physical_reaction") * 40.0f, MidpointRounding.AwayFromZero);
        }

        public void SetFallbackController(IController controller) { fallbackController = controller; }
        public abstract void Reset();
    }
}
