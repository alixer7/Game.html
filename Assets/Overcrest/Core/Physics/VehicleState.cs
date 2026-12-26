using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>One tick of player input, quantised so that a replay stores exactly what the simulation used.</summary>
    [Serializable]
    public struct VehicleInput : IEquatable<VehicleInput>
    {
        /// <summary>-32767 (full left) .. 32767 (full right).</summary>
        public short Steer;
        public bool Gas;
        public bool Brake;

        public VehicleInput(double steer, bool gas, bool brake)
        {
            Steer = (short)Math.Round(DM.Clamp(steer, -1, 1) * 32767.0);
            Gas = gas; Brake = brake;
        }

        public double SteerF { get { return Steer / 32767.0; } }
        public bool Equals(VehicleInput o) { return Steer == o.Steer && Gas == o.Gas && Brake == o.Brake; }
        public override bool Equals(object o) { return o is VehicleInput && Equals((VehicleInput)o); }
        public override int GetHashCode() { return Steer * 4 + (Gas ? 2 : 0) + (Brake ? 1 : 0); }
    }

    [Serializable]
    public struct WheelState
    {
        /// <summary>Spring length measured from the top mount (m).</summary>
        public double Length;
        /// <summary>Normal load in multiples of the static wheel load. 0 = not touching.</summary>
        public double Load;
        /// <summary>Visual rotation (radians).</summary>
        public double Spin;
        public Surf Surface;
        public bool Contact;
        public V3 ContactP;
        public V3 ContactN;
    }

    /// <summary>
    /// Complete dynamic state of the car. A plain value: copying it is a snapshot, assigning it back is a perfect
    /// restore. Restart, checkpoint recovery and the line optimiser are all built on that.
    /// </summary>
    [Serializable]
    public struct VehicleState
    {
        public int Tick;
        public V3 P, V, W;
        public Qd Q;
        /// <summary>Filtered steering, -1..1.</summary>
        public double Steer;
        /// <summary>0 = tyres gripping, 1 = tyres sliding.</summary>
        public double Slide;
        public double BoostTime, BoostAccel;
        /// <summary>Seconds of engine cut remaining.</summary>
        public double EngineCut;
        public int Gear;
        public double Rpm;
        public double Shift;
        public int AirTicks, GroundTicks, WallTicks;
        public V3 GroundN;
        /// <summary>Fraction of full ground contact, 0..1.</summary>
        public double Ground;
        /// <summary>Signed angle between heading and travel (radians, positive when travelling to the right of the nose).</summary>
        public double Slip;
        public double LatAcc, LongAcc;
        /// <summary>0..1 while high speed slip is adding thrust.</summary>
        public double Slipdrive;
        public double Roughness;
        /// <summary>Tyre condition: 0 = clean and dry, 1 = just off the ice or out of the water. Fades with time.</summary>
        public double Icy, Wet;
        /// <summary>Aftermath of an impact, 0..1. While it lasts the engine is weak and the tyres are slow to correct the heading.</summary>
        public double Shock;
        /// <summary>1 after a real flight, fading within a fraction of a second on the ground.</summary>
        public double Landing;
        /// <summary>Wall the car is leaning on, and how firmly (0..1, fades within a few ticks of the last touch).</summary>
        public V3 WallN;
        public double WallHold;
        /// <summary>Clipping past an obstacle: ticks left, where it was, and the sidestep per substep.</summary>
        public int Brush;
        public V3 BrushP, BrushStep;
        public WheelState W0, W1, W2, W3;

        public double Speed { get { return V.Length; } }
        public double Kmh { get { return V.Length * 3.6; } }
        public bool Airborne { get { return Ground <= 0; } }

        public WheelState Wheel(int i) { return i == 0 ? W0 : i == 1 ? W1 : i == 2 ? W2 : W3; }

        public static ref WheelState WheelRef(ref VehicleState s, int i)
        {
            switch (i)
            {
                case 0: return ref s.W0;
                case 1: return ref s.W1;
                case 2: return ref s.W2;
                default: return ref s.W3;
            }
        }

        /// <summary>Order sensitive hash of the exact bit pattern, used to prove determinism.</summary>
        public ulong Hash()
        {
            ulong h = 1469598103934665603UL;
            Mix(ref h, P.x); Mix(ref h, P.y); Mix(ref h, P.z);
            Mix(ref h, V.x); Mix(ref h, V.y); Mix(ref h, V.z);
            Mix(ref h, W.x); Mix(ref h, W.y); Mix(ref h, W.z);
            Mix(ref h, Q.x); Mix(ref h, Q.y); Mix(ref h, Q.z); Mix(ref h, Q.w);
            Mix(ref h, Steer); Mix(ref h, Slide); Mix(ref h, BoostTime); Mix(ref h, EngineCut); Mix(ref h, Shift); Mix(ref h, Gear);
            Mix(ref h, Icy); Mix(ref h, Wet); Mix(ref h, Shock); Mix(ref h, Landing); Mix(ref h, WallHold); Mix(ref h, Brush);
            return h;
        }

        private static void Mix(ref ulong h, double v)
        {
            h ^= (ulong)BitConverter.DoubleToInt64Bits(v);
            h *= 1099511628211UL;
            h ^= h >> 29;
        }
    }

    public struct Impact
    {
        public V3 Point, Normal;
        /// <summary>Closing speed (m/s).</summary>
        public double Speed;
        /// <summary>Speed along the surface (m/s).</summary>
        public double Slide;
        public Surf Surface;
        public bool Wall;
    }

    /// <summary>What happened during the last tick. Drives effects, sound and haptics; never read by the simulation.</summary>
    public sealed class VehicleEvents
    {
        public readonly List<Impact> Impacts = new List<Impact>(8);
        public bool BoostStart, SuperBoost, ShiftUp, ShiftDown, DriftStart, DriftEnd, Landed;
        public double LandSpeed;
        public int LandAirTicks;

        public void Clear()
        {
            Impacts.Clear();
            BoostStart = SuperBoost = ShiftUp = ShiftDown = DriftStart = DriftEnd = Landed = false;
            LandSpeed = 0; LandAirTicks = 0;
        }
    }
}
