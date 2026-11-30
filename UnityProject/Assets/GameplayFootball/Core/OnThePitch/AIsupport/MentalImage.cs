// Port of src/onthepitch/AIsupport/mentalimage.{hpp,cpp} - ball part.
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.
//
// A mental image is a snapshot of the match the AI 'sees' (players + ball predictions). The match takes one
// every step and keeps the last 30; a player looks at the one that is (reaction time) old.
//
// Phase 3 ports the ball part (all the humanoid uses). The player snapshot (PlayerImage list,
// GetPlayerImage, GetTeamPlayerImages) is ported with Player/Team (phase 4): TakeSnapshot() will then
// gather the active players first, exactly like the original.

using GameplayFootball.Blunted;
using static GameplayFootball.GameDefines;

namespace GameplayFootball
{
    public sealed class MentalImage
    {
        private readonly IHumanoidMatch match;
        private readonly Vector3[] ballPredictions = new Vector3[ballPredictionSize_ms / 10];
        private uint timeStampNeg_ms;
        private readonly float maxDistanceDeviation;
        private readonly float maxMovementDeviation;

        public MentalImage(IHumanoidMatch match)
        {
            this.match = match;
            timeStampNeg_ms = 0;
            maxDistanceDeviation = 2.5f; // if reality is this much (or more) off from mental image, enforce as maximum offset
            maxMovementDeviation = walkVelocity;
        }

        public void TakeSnapshot()
        {
            // players.clear(); gather active players of both teams ... (phase 4)
            UpdateBallPredictions();
        }

        public void UpdateBallPredictions()
        {
            match.GetBall().GetPredictionArray(ballPredictions);
        }

        public Vector3 GetBallPrediction(uint time_ms)
        {
            uint index = time_ms + timeStampNeg_ms;
            if (index >= ballPredictionSize_ms) index = ballPredictionSize_ms - 10;
            index = index / 10;

            Vector3 mentalResult = ballPredictions[index];
            Vector3 realResult = match.GetBall().Predict((int)time_ms);

            // let there be a maximum difference between the two (original comment): when a ball gets a wholly new
            // movement, this prediction is obviously far off reality, while some variables are not, like
            // player->GetTimeNeededToGetToBall, since that is based on non-delayed vars.
            return mentalResult.EnforceMaximumDeviation(realResult, maxDistanceDeviation);
        }

        public void SetTimeStampNeg_ms(uint history_ms) { timeStampNeg_ms = history_ms; }
        public int GetTimeStampNeg_ms() { return (int)timeStampNeg_ms; }

        public float GetMaxMovementDeviation() { return maxMovementDeviation; }
    }

    /// <summary>
    /// The match's list of mental images (Match::mentalImages + GetMentalImage + UpdateLatestMentalImageBallPredictions).
    /// Newest first, at most 30.
    /// </summary>
    public sealed class MentalImageHistory
    {
        public const int MaxImages = 30;
        private readonly System.Collections.Generic.List<MentalImage> mentalImages = new System.Collections.Generic.List<MentalImage>(MaxImages + 1);

        /// <summary>Match::Process: create a mental image for the AI to use (after ball->Process()).</summary>
        public void TakeSnapshot(IHumanoidMatch match)
        {
            MentalImage mentalImage = new MentalImage(match);
            mentalImage.TakeSnapshot();
            mentalImages.Insert(0, mentalImage);
            if (mentalImages.Count > MaxImages) mentalImages.RemoveAt(mentalImages.Count - 1);
        }

        /// <summary>Match::GetMentalImage</summary>
        public MentalImage GetMentalImage(int history_ms)
        {
            int index = (int)System.Math.Round((float)history_ms / 10.0, System.MidpointRounding.AwayFromZero); // C round()
            if (index >= mentalImages.Count) index = mentalImages.Count - 1;
            if (index < 0) index = 0;
            mentalImages[index].SetTimeStampNeg_ms((uint)(index * 10.0f));
            return mentalImages[index];
        }

        /// <summary>Match::UpdateLatestMentalImageBallPredictions (called by Ball::Touch through the match)</summary>
        public void UpdateLatestMentalImageBallPredictions()
        {
            if (mentalImages.Count > 0) mentalImages[0].UpdateBallPredictions();
        }

        public void Clear()
        {
            mentalImages.Clear();
        }

        public int Count => mentalImages.Count;
    }
}
