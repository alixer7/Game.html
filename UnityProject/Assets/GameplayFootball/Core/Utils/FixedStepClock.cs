// Drives the simulation at exactly 100 Hz (10 ms per step), independent of the render frame rate,
// like the original "game" task sequence (physics_frametime_ms = 10). Rendering interpolates between
// the last two simulated states using Alpha.

namespace GameplayFootball.Utils
{
    public sealed class FixedStepClock
    {
        public const double StepSeconds = GameDefines.timeStep_ms / 1000.0;

        double accumulator;

        /// <summary>
        /// Upper bound of steps per render frame. When a device cannot keep up, the game slows down
        /// instead of skipping simulation steps: skipping would change the gameplay (anim frames,
        /// ball touches), slowing down does not.
        /// </summary>
        public int MaxStepsPerFrame = 10;

        /// <summary>0..1 position of the render time between the previous and the current step.</summary>
        public float Alpha { get; private set; }

        /// <summary>Total simulated time.</summary>
        public ulong SimulatedTime_ms { get; private set; }

        /// <summary>Adds real time; returns how many 10 ms steps must be simulated now.</summary>
        public int Advance(double deltaSeconds)
        {
            if (deltaSeconds < 0) deltaSeconds = 0;
            accumulator += deltaSeconds;
            int steps = 0;
            while (accumulator >= StepSeconds && steps < MaxStepsPerFrame)
            {
                accumulator -= StepSeconds;
                steps++;
            }
            if (steps == MaxStepsPerFrame && accumulator > StepSeconds) accumulator = StepSeconds; // drop the backlog
            SimulatedTime_ms += (ulong)(steps * GameDefines.timeStep_ms);
            Alpha = (float)(accumulator / StepSeconds);
            return steps;
        }

        public void Reset()
        {
            accumulator = 0;
            Alpha = 0;
            SimulatedTime_ms = 0;
        }
    }
}
