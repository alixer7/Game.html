// Port of src/onthepitch/player/playerbase.{hpp,cpp}: what field players and officials share (humanoid, controller,
// stats, last touch, fatigue).
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.

using System.Collections.Generic;
using GameplayFootball.Blunted;
using static GameplayFootball.Blunted.BluntMath;
using static GameplayFootball.GameDefines;
using static GameplayFootball.AnimUtils;
using Vector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball
{
    public abstract class PlayerBase
    {
        protected Match match;
        protected PlayerData playerData;
        protected readonly int id;
        protected bool debug;

        protected HumanoidBase humanoid;
        protected IController controller;
        protected IController externalController;

        protected bool isActive;

        protected ulong lastTouchTime_ms;
        protected e_TouchType lastTouchType;

        /// <summary>C++ static: ids are unique over the whole program run (also across matches).</summary>
        static int playerCount = 0;
        /// <summary>Tests / replays start counting from 0 again.</summary>
        public static void ResetPlayerCount() { playerCount = 0; }

        protected float fatigueFactorInv;
        protected float confidenceFactor;
        protected float averageStat;

        /// <summary>resets too (on ResetSituation() calls)</summary>
        protected readonly List<Vector3> positionHistoryPerSecond = new List<Vector3>();

        protected PlayerBase(Match match, PlayerData playerData)
        {
            this.match = match;
            this.playerData = playerData;
            id = playerCount++;
            humanoid = null;
            controller = null;
            externalController = null;
            isActive = false;

            debug = false;
            lastTouchTime_ms = 0;
            lastTouchType = e_TouchType.e_TouchType_None;
            fatigueFactorInv = 1.0f;
            confidenceFactor = 1.0f;

            // C++ calls the virtual GetStat from the constructor, which dispatches to PlayerBase::GetStat there
            // (the derived part does not exist yet); C# would dispatch to Player.GetStat, so call it directly.
            float sum = 0;
            foreach (string stat in PlayerData.AllStatNames) sum += playerData.GetStat(stat); // (C++: a left-to-right sum of the 22 stats)
            averageStat = sum;
            averageStat = (float)(averageStat / 22.0);
        }

        public int GetID() { return id; }
        public PlayerData GetPlayerData() { return playerData; }
        public bool IsActive() { return isActive; }

        /// <summary>get ready for some action</summary>
        public abstract void Activate(Node humanoidSourceNode, Node fullbodySourceNode, SortedDictionary<Vector3, Vector3> colorCoords, AnimCollection animCollection);

        /// <summary>go back to bench/take a shower</summary>
        public virtual void Deactivate()
        {
            ResetSituation(GetPosition());
            isActive = false;
            // (humanoid->Hide(): the view hides inactive players)
            if (externalController != null) externalController = null;
            controller = null;
        }

        public void ResetPosition(Vector3 newPos, Vector3 focusPos) { humanoid.ResetPosition(newPos, focusPos); }
        public void OffsetPosition(Vector3 offset) { humanoid.OffsetPosition(offset); }
        public int GetFrameNum() { return humanoid.GetFrameNum(); }
        public int GetFrameCount() { return humanoid.GetFrameCount(); }

        public Vector3 GetPosition() { return humanoid.GetPosition(); }
        public Vector3 GetGeomPosition() { return humanoid.GetGeomPosition(); }
        public Vector3 GetDirectionVec() { return humanoid.GetDirectionVec(); }
        public Vector3 GetBodyDirectionVec() { return humanoid.GetBodyDirectionVec(); }
        public Vector3 GetMovement() { return humanoid.GetMovement(); }
        public float GetAngle() { return humanoid.GetAngle(); }
        public float GetRelBodyAngle() { return humanoid.GetRelBodyAngle(); }
        public e_Velocity GetEnumVelocity() { return humanoid.GetEnumVelocity(); }
        public float GetFloatVelocity() { return EnumToFloatVelocity(humanoid.GetEnumVelocity()); }
        public virtual e_FunctionType GetCurrentFunctionType() { return humanoid.GetCurrentFunctionType(); }
        public e_FunctionType GetPreviousFunctionType() { return humanoid.GetPreviousFunctionType(); }
        public void TripMe(Vector3 tripVector, int tripType) { humanoid.TripMe(tripVector, tripType); }

        public void RequestCommand(PlayerCommandQueue commandQueue)
        {
            if (externalController != null) externalController.RequestCommand(commandQueue);
            else controller.RequestCommand(commandQueue);
        }

        public IController GetController()
        {
            if (externalController != null) return externalController;
            else return controller;
        }

        public void SetExternalController(IController externalController)
        {
            this.externalController = externalController;
            if (this.externalController != null)
            {
                this.externalController.Reset();
                this.externalController.SetPlayer(this);
                this.externalController.SetFallbackController(controller);
            }
            else
            {
                controller.Reset();
            }
        }

        public IController GetExternalController() { return externalController; }

        public void SetDebug(bool state) { debug = state; }
        public bool GetDebug() { if (GameGlobals.IsReleaseVersion()) return false; else return debug; }

        public Node GetHumanoidNode() { return humanoid.GetHumanoidNode(); }
        public Node GetFullbodyNode() { return humanoid.GetFullbodyNode(); }
        public HumanoidBase GetHumanoid() { return humanoid; }
        public float GetDecayingPositionOffsetLength() { return humanoid.GetDecayingPositionOffsetLength(); }

        public virtual void Process()
        {
            if (isActive)
            {
                if (externalController != null) externalController.Process(); else controller.Process();
                humanoid.Process();
            }
        }

        public virtual void PreparePutBuffers(ulong snapshotTime_ms) { humanoid.PreparePutBuffers(snapshotTime_ms); }
        public virtual void FetchPutBuffers(ulong putTime_ms) { humanoid.FetchPutBuffers(putTime_ms); }
        public void Put() { humanoid.Put(); }
        public void UpdateFullbodyNodes() { humanoid.UpdateFullbodyNodes(); }
        public bool NeedsModelUpdate() { return humanoid.NeedsModelUpdate(); }
        public void UpdateFullbodyModel() { humanoid.UpdateFullbodyModel(); }

        public virtual float GetStat(string name) { return playerData.GetStat(name); }

        public Match GetMatch() { return match; }

        /// <summary>see humanoidbase's physics function (original comment)</summary>
        public float GetMaxVelocity() { return sprintVelocity * GetVelocityMultiplier(); }

        /// <summary>see humanoid_utils' physics function (original comment)</summary>
        public float GetVelocityMultiplier()
        {
            GameplayProfile profile = match.GetGameplayProfile();
            if (!profile.IsModern) return 0.9f + GetStat("physical_velocity") * 0.1f;
            return profile.VelocityBase + GetStat("physical_velocity") * profile.VelocityStatRange;
        }

        /// <summary>Body mass (kg) from the height with a footballer's build (not in the original).</summary>
        public float GetMass() { return GameplayProfile.MassFromHeight(playerData.GetHeight()); }

        public Anim GetCurrentAnim() { return humanoid.GetCurrentAnim(); }
        public Anim GetPreviousAnim() { return humanoid.GetPreviousAnim(); }

        public void SetLastTouchTime_ms(ulong touchTime_ms) { lastTouchTime_ms = touchTime_ms; }
        public ulong GetLastTouchTime_ms() { return lastTouchTime_ms; }
        public void SetLastTouchType(e_TouchType touchType) { lastTouchType = touchType; }
        public e_TouchType GetLastTouchType() { return lastTouchType; }

        public float GetLastTouchBias(int decay_ms, ulong time_ms = 0)
        {
            ulong adaptedTime_ms = time_ms;
            if (time_ms == 0) adaptedTime_ms = match.GetActualTime_ms();
            if (decay_ms > 0) return 1.0f - clamp(unchecked(adaptedTime_ms - GetLastTouchTime_ms()) / (float)decay_ms, 0.0f, 1.0f);
            return 0.0f;
        }

        public Dictionary<string, Node> GetNodeMap() { return humanoid.GetNodeMap(); }

        public float GetFatigueFactorInv() { return fatigueFactorInv; }
        public void RelaxFatigue(float howMuch) { fatigueFactorInv += howMuch; fatigueFactorInv = clamp(fatigueFactorInv, 0.01f, 1.0f); }
        public float GetConfidenceFactor() { return confidenceFactor; }
        public float GetAverageStat() { return averageStat; }

        public virtual void ResetSituation(Vector3 focusPos)
        {
            positionHistoryPerSecond.Clear();
            lastTouchTime_ms = 0;
            lastTouchType = e_TouchType.e_TouchType_None;
            if (IsActive()) humanoid.ResetSituation(focusPos);
            if (GetController() != null) GetController().Reset();
        }
    }
}
