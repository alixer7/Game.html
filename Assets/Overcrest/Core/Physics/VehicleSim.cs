using System;

namespace Overcrest.Core
{
    /// <summary>
    /// Arcade vehicle model on a fixed 100 Hz tick, integrated in five substeps.
    ///
    /// Vertical motion is physical: four ray-cast wheels on progressive springs carry a rigid body, so weight transfer,
    /// crests, compressions and landings come out of the simulation. Horizontal motion is table driven: full lock always
    /// gives a known radius for a given speed, and each surface has a known lateral limit. That split is what makes the
    /// car predictable enough to shave hundredths, and it lets track design work from numbers.
    ///
    /// Two regimes share the tyres. While gripping, steering asks for a curvature and costs a little speed. While sliding,
    /// steering asks for a slip angle: the path is bent by friction instead, which is tighter but burns speed. Braking
    /// while turning (or a loose surface) starts a slide; straightening the car ends it.
    ///
    /// What the body does when it touches something is in VehicleContacts.cs.
    /// </summary>
    public sealed partial class VehicleSim
    {
        public const int TickRate = 100;
        public const double Dt = 0.01;
        public const int Substeps = 5;
        private const double H = Dt / Substeps;
        private const double CastUp = 0.40;

        public VehicleState S;
        public readonly CollisionWorld World;
        public readonly VehicleTuning T;
        public readonly SurfaceParams[] Surfaces;
        public readonly VehicleEvents Events = new VehicleEvents();

        private readonly V3[] _foundN = new V3[3], _foundP = new V3[3];
        private readonly V3[] _mount = new V3[4];
        private readonly double _kGripRise, _angDamp, _landCos, _landSin;
        private readonly double[] _comp = new double[4];
        private bool _wallThisTick;

        public VehicleSim(CollisionWorld world, VehicleTuning tuning, SurfaceParams[] surfaces)
        {
            World = world; T = tuning; Surfaces = surfaces;
            for (int i = 0; i < 4; i++) _mount[i] = T.Mount(i);
            _kGripRise = DM.Damp(T.DriftEngage, H);
            _angDamp = DM.Damp(T.GroundAngularDamp, H);
            _landCos = DM.Cos(T.LandAngle * DM.DEG); _landSin = DM.Sin(T.LandAngle * DM.DEG);
        }

        public void Reset(in Pose pose, double speed)
        {
            S = default(VehicleState);
            S.P = pose.p; S.Q = pose.q; S.V = pose.q.Forward * speed;
            S.GroundN = pose.q.Up;
            S.Ground = 1;
            double len = T.SpringMax - T.Gravity / T.Spring;
            for (int i = 0; i < 4; i++) VehicleState.WheelRef(ref S, i).Length = len;
        }

        /// <summary>Did the body, not only the wheels, touch something during the last tick?</summary>
        public bool Touching { get; private set; }

        /// <summary>Advances one tick.</summary>
        public void Step(in VehicleInput input)
        {
            Events.Clear();

            double target = input.SteerF;
            double rate = Math.Abs(target) > Math.Abs(S.Steer) && target * S.Steer >= 0 ? T.SteerIn : T.SteerOut;
            S.Steer = DM.MoveTowards(S.Steer, target, rate * Dt);

            V3 travel = S.V * Dt;
            V3 ext = new V3(2.45, 2.45, 2.45);
            World.Gather(V3.Min(S.P, S.P + travel) - ext, V3.Max(S.P, S.P + travel) + ext);

            // Only a landing after a real flight can be crooked. Driving onto a slope is not one, however steep it is.
            S.Landing = S.Ground <= 0 ? Math.Max(S.Landing, DM.InvLerp(8, 28, S.AirTicks)) : (S.GroundTicks < 12 ? S.Landing : Math.Max(0, S.Landing - Dt / T.LandTime));
            bool wasAir = S.Ground <= 0;
            int airTicks = S.AirTicks;
            V3 before = S.V;
            bool wasSliding = S.Slide > 0.5;
            _wallThisTick = false; Touching = false;

            for (int k = 0; k < Substeps; k++) Substep(input);

            if (S.Ground > 0) { S.GroundTicks++; S.AirTicks = 0; } else { S.AirTicks++; S.GroundTicks = 0; }
            if (wasAir && S.Ground > 0 && airTicks > 8)
            {
                Events.Landed = true; Events.LandAirTicks = airTicks;
                Events.LandSpeed = Math.Max(0, -V3.Dot(before, S.GroundN));
            }
            S.WallTicks = _wallThisTick ? S.WallTicks + 1 : 0;
            bool sliding = S.Slide > 0.5;
            if (sliding && !wasSliding) Events.DriftStart = true;
            if (!sliding && wasSliding) Events.DriftEnd = true;

            S.BoostTime = Math.Max(0, S.BoostTime - Dt);
            S.EngineCut = Math.Max(0, S.EngineCut - Dt);
            S.Shock = Math.Max(0, S.Shock - Dt / T.ShockTime);
            S.WallHold = _wallThisTick ? 1 : Math.Max(0, S.WallHold - Dt * 12);
            if (S.Brush > 0) { S.Brush--; if (S.Brush <= 8) S.BrushStep = V3.Zero; }
            Tyres();
            UpdateGear();
            S.Tick++;
        }

        /// <summary>
        /// Tyres remember: they come off the ice icy and out of the water wet, and need a moment to recover. The first corner
        /// after such a surface still belongs to it.
        /// </summary>
        private void Tyres()
        {
            double ice = 0, wet = 0, dry = 1, touching = 0;
            for (int i = 0; i < 4; i++)
            {
                ref WheelState w = ref VehicleState.WheelRef(ref S, i);
                if (!w.Contact) continue;
                touching++;
                if (w.Surface == Surf.Ice) ice++;
                else if (w.Surface == Surf.Wet || w.Surface == Surf.Water || w.Surface == Surf.Deep) wet++;
                else if (w.Surface == Surf.Dirt || w.Surface == Surf.Sand) dry = 3;
            }
            ice *= 0.25; wet *= 0.25;
            S.Icy = ice > 0 ? DM.MoveTowards(S.Icy, Math.Max(S.Icy, ice), Dt * 5) : Math.Max(0, S.Icy - Dt / T.IcyTime);
            S.Wet = wet > 0 ? DM.MoveTowards(S.Wet, Math.Max(S.Wet, wet), Dt * 8) : Math.Max(0, S.Wet - Dt * dry / T.WetTime);
        }

        public void Boost(bool super)
        {
            if (S.BoostTime <= 0.02) { Events.BoostStart = true; Events.SuperBoost = super; }
            S.BoostTime = super ? T.SuperTime : T.BoostTime;
            S.BoostAccel = super ? T.SuperAccel : T.BoostAccel;
        }

        private void UpdateGear()
        {
            double v = Math.Abs(V3.Dot(S.V, S.Q.Forward));
            S.Shift = Math.Max(0, S.Shift - Dt);
            var up = T.GearUp;
            if (S.Shift <= 0)
            {
                if (S.Gear < up.Length && v > up[S.Gear]) { S.Gear++; S.Shift = T.ShiftTime; Events.ShiftUp = true; }
                else if (S.Gear > 0 && v < up[S.Gear - 1] * 0.84) { S.Gear--; Events.ShiftDown = true; }
            }
            double lo = S.Gear == 0 ? 0 : up[S.Gear - 1] * 0.62;
            double hi = S.Gear < up.Length ? up[S.Gear] : 185;
            double r = DM.Clamp((v - lo) / (hi - lo), 0, 1.05);
            double target = 0.18 + 0.82 * r;
            if (S.Ground <= 0) target = Math.Min(1.05, target + 0.1);
            S.Rpm += (target - S.Rpm) * 0.28;
        }

        private void Substep(in VehicleInput input)
        {
            V3 up = S.Q.Up, fwd = S.Q.Forward;
            V3 acc = new V3(0, -T.Gravity, 0);
            V3 tau = V3.Zero;

            // ------------------------------------------------------------ suspension
            double load = 0, wSum = 0, contactAmount = 0, near = 0, level = -1;
            V3 nSum = V3.Zero;
            double drive = 0, brake = 0, grip = 0, slideLat = 0, stiff = 0, sStiff = 0, steerK = 0, yawG = 0, yawS = 0, swing = 0, edge = 0, sAngle = 0, sLoss = 0;
            double regA = 0, regR = 0, roll = 0, drag = 0, scrub = 0, adhesion = 0, loose = 0, rough = 0, sdFrom = 0, sdGain = 0, dryer = 0;
            double v0 = S.V.Length;
            double staticLoad = T.Gravity * 0.25;
            double kw = T.Spring * 0.25;
            double range = T.SpringMax - T.SpringMin;

            for (int i = 0; i < 4; i++)
            {
                ref WheelState w = ref VehicleState.WheelRef(ref S, i);
                V3 mount = S.P + S.Q * _mount[i];
                V3 o = mount + up * CastUp;
                w.Contact = false; w.Load = 0; _comp[i] = 0;
                if (!World.Raycast(o, -up, CastUp + T.SpringMax + T.WheelRadius + T.DownReach, out RayHit hit) || V3.Dot(hit.N, up) < 0.35)
                {
                    w.Length = DM.MoveTowards(w.Length, T.SpringMax, 2.6 * H);
                    continue;
                }
                var sp = Surfaces[(int)hit.Surface];
                double bump = 0;
                if (sp.Rough > 0 && v0 > 1)
                {
                    bump = sp.Rough * DM.InvLerp(1, 20, v0) * (DM.Sin(hit.P.x * 1.31 + hit.P.z * 0.67) + DM.Sin(hit.P.z * 1.73 - hit.P.x * 0.41 + 1.3));
                }
                double len = hit.T - CastUp - T.WheelRadius - bump;
                double comp = T.SpringMax - len;
                near += comp >= 0 ? 0.25 : 0.25 * Math.Max(0, 1 + comp / T.DownReach);
                if (comp <= 0) { w.Length = T.SpringMax; continue; }
                V3 r = hit.P - S.P;
                V3 vp = S.V + V3.Cross(S.W, r) ;
                double closing = -V3.Dot(vp, hit.N);
                double c = (closing > 0 ? T.DampBump : T.DampRebound) * 0.25 * sp.Damping;
                double f = kw * comp + c * closing;
                if (comp > range)
                {
                    // The bump stop swallows a landing: it pushes back hard on the way in and hardly at all on the way out.
                    f += T.StopSpring * 0.25 * (comp - range) * (closing > 0 ? 1.0 : T.StopReturn);
                    if (closing > 0) f += T.StopDamp * 0.25 * closing;
                }
                _comp[i] = comp;
                if (f <= 0) { w.Length = DM.Clamp(len, T.SpringMin, T.SpringMax); w.Contact = true; w.Surface = hit.Surface; w.ContactP = hit.P; w.ContactN = hit.N; continue; }
                if (f > T.MaxLoad * 0.25) f = T.MaxLoad * 0.25;

                acc += hit.N * f;
                tau += V3.Cross(r, hit.N * f);
                double askew = V3.Dot(hit.N, up);
                if (S.Landing > 0 && f > staticLoad * 2.5 && askew < _landCos && v0 > 5)
                {
                    V3 slip = V3.Reject(S.V, hit.N); double ls = slip.Length;
                    if (ls > 5) acc -= slip * (Math.Min(f * T.LandDrag * S.Landing * (Math.Sqrt(1 - askew * askew) - _landSin), ls * 12) / ls);
                }

                w.Length = DM.Clamp(len, T.SpringMin, T.SpringMax);
                w.Load = f / staticLoad;
                w.Contact = true; w.Surface = hit.Surface; w.ContactP = hit.P; w.ContactN = hit.N;

                double k = Math.Min(w.Load, 3.0) + 0.05;
                wSum += k; load += f;
                contactAmount += Math.Min(1.0, w.Load / 0.30);
                nSum += hit.N * k; level = Math.Max(level, hit.N.y);
                drive += sp.Drive * k; brake += sp.Brake * k; grip += sp.GripLat.Eval(v0) * k; slideLat += sp.SlideLat.Eval(v0) * k;
                stiff += sp.Stiffness * k; sStiff += sp.SlideStiffness * k; steerK += sp.Steer * k; yawG += sp.YawGrip * k; yawS += sp.YawSlide * k; swing += sp.Swing * k; edge += sp.Edge * k;
                sAngle += sp.SlideAngle.Eval(v0) * k; sLoss += sp.SlideLoss * k; regA += sp.RegripAngle * k; regR += sp.RegripRate * k;
                double skim = sp.SkimTo > 0 ? 1 - (1 - sp.SkimLeft) * DM.SmoothStep(sp.SkimFrom, sp.SkimTo, v0) : 1; roll += sp.Roll * k * skim * (sp.WadeTo > 0 ? 0.2 + 0.8 * DM.SmoothStep(5, sp.WadeTo, v0) : 1); drag += sp.Drag * k * skim; scrub += sp.Scrub * k; adhesion += sp.Adhesion * k; loose += (sp.Loose ? 1 : 0) * k; rough += sp.Rough * k;
                sdFrom += sp.SlipFrom * k; sdGain += sp.SlipGain * k; dryer += (hit.Surface == Surf.Ice || hit.Surface == Surf.Wet || hit.Surface == Surf.Water || hit.Surface == Surf.Deep ? 0 : 1) * k;
            }

            // Anti-roll bars keep the body flat without stiffening the ride.
            if (T.AntiRoll > 0)
            {
                for (int a = 0; a < 4; a += 2)
                {
                    if (_comp[a] <= 0 && _comp[a + 1] <= 0) continue;
                    double f = (_comp[a] - _comp[a + 1]) * T.AntiRoll * 0.5;
                    tau += V3.Cross(S.Q * new V3(-T.WheelX, 0, 0), up * f) + V3.Cross(S.Q * new V3(T.WheelX, 0, 0), up * -f);
                }
            }

            double ground = wSum > 0 ? DM.Clamp01(contactAmount / 3.0) : 0;
            S.Ground = ground;
            bool yawControl = false;
            double yawDelta = 0;
            V3 n = S.GroundN;

            if (ground > 0)
            {
                double inv = 1.0 / wSum;
                n = nSum.Normalized;
                drive *= inv; brake *= inv; grip *= inv; slideLat *= inv; stiff *= inv; sStiff *= inv; steerK *= inv; yawG *= inv; yawS *= inv; swing *= inv; edge *= inv;
                sAngle *= inv; sLoss *= inv; regA *= inv; regR *= inv; roll *= inv; drag *= inv; scrub *= inv; adhesion *= inv; loose *= inv; rough *= inv; sdFrom *= inv; sdGain *= inv; dryer *= inv;
                S.GroundN = n; S.Roughness = rough;

                V3 f = V3.Reject(fwd, n).Normalized;
                V3 s = V3.Cross(n, f);
                V3 vr = V3.Reject(S.V, n);
                double vl = V3.Dot(vr, f), vt = V3.Dot(vr, s);
                double sp = Math.Sqrt(vl * vl + vt * vt);
                double beta = sp > 1.5 ? DM.Atan2(vt, Math.Abs(vl) + 0.01) : 0;
                double absBeta = Math.Abs(beta);
                S.Slip = beta;
                double st = S.Steer;

                // Load sensitivity: compressions grip harder, crests go light.
                double lf = DM.Clamp(Math.Sqrt(load / T.Gravity), 0.25, 1.45);
                grip *= lf; slideLat *= Math.Min(lf, 1.2);

                // Tyres that are still icy or wet from the last surface bring some of it along.
                if (dryer > 0 && (S.Icy > 0 || S.Wet > 0))
                {
                    double keep = (1 - T.IcyGrip * S.Icy * dryer) * (1 - T.WetGrip * S.Wet * dryer * DM.InvLerp(25, 80, sp));
                    grip *= keep; slideLat *= keep; brake *= keep; drive *= (1 - T.IcyDrive * S.Icy * dryer) * (1 - T.WetDrive * S.Wet * dryer);
                }

                // Speed holds a car on a wall. Once it is gone neither tyres nor engine can carry the weight, and the car comes down.
                double hang = adhesion > 0 ? 0 : DM.InvLerp(0.62, 0.30, level) * DM.InvLerp(T.HangFrom, T.HangFull, sp) * DM.InvLerp(0.7, 1.0, ground);
                if (hang > 0) { double keep = 1 - T.HangLoss * hang; grip *= keep; slideLat *= keep; brake *= keep; drive *= keep; }

                // ---------------------------------------------------- slide state
                double swift = sdGain > 0 ? (1.0 - loose) * DM.InvLerp(sdFrom * 0.9, sdFrom * 1.1, vl) : 0;
                double speedGate = DM.InvLerp(T.DriftMinSpeed, T.DriftFullSpeed, vl);
                double demand = Math.Abs(vt) * stiff;
                double want = 0;
                if (input.Brake && vl > 0) want = speedGate * DM.InvLerp(T.DriftSteerMin, T.DriftSteerFull, Math.Abs(st));
                double thrown = Math.Max(want, S.Slide);
                double over = demand / Math.Max(grip, 1.0);
                if (over > 1.0 && sp > 9) want = Math.Max(want, DM.Clamp01((over - 1.0) * (1.6 + 2.4 * loose)));
                if (want > S.Slide) S.Slide += (want - S.Slide) * _kGripRise;
                else
                {
                    double regrip = absBeta * DM.RAD2DEG < regA ? 1.0 : DM.Clamp01(1.0 - (absBeta * DM.RAD2DEG - regA) / 14.0) * 0.35;
                    // A driver who keeps asking for angle keeps the slide alive.
                    double hold = DM.InvLerp(0.12, 0.45, Math.Abs(st)) * (st * vt < 0 ? 1.0 : 0.0);
                    S.Slide = Math.Max(0, S.Slide - regR * regrip * (1.0 - 0.92 * hold) * H);
                    // At very high speed on firm ground a slide that has begun lives on for as long as it is steered.
                    if (S.Slide > 0.35 && st * vt < 0) S.Slide += (1.0 - S.Slide) * swift * DM.InvLerp(0.20, 0.32, Math.Abs(st)) * T.SwiftHold * H;
                }
                if (sp < 7) S.Slide = Math.Max(0, S.Slide - 6 * H);
                double sl = S.Slide;
                double asking = DM.InvLerp(0.10, 0.40, Math.Abs(st)) * (st * vt <= 0 ? 1.0 : 0.0);

                // ---------------------------------------------------- lateral force
                // How tight a fast slide runs is a question of lock: less of it lets the car run wide and saves speed.
                if (swift > 0) slideLat *= 1.0 - swift * asking * (1.0 - T.SwiftWide) * (1.0 - DM.InvLerp(0.30, 0.85, Math.Abs(st)));
                double limit = DM.Lerp(grip, slideLat, sl);
                double k = DM.Lerp(stiff, sStiff, sl);
                if (sp < 6) k = Math.Max(k, 30);
                double aLat = -DM.Clamp(vt * k, -limit, limit) * Math.Min(1.0, ground * 1.15);
                // A wall carries the car: the tyres do not press it in any further.
                if (S.WallHold > 0 && aLat * V3.Dot(s, S.WallN) < 0) aLat *= 1 - 0.8 * S.WallHold;

                // ---------------------------------------------------- longitudinal force
                double aLong = 0;
                double eng = 0;
                if (input.Gas && S.EngineCut <= 0)
                {
                    eng = T.Engine.Eval(Math.Max(0, vl)) * drive * ground;
                    // The brake beats the throttle, which many players never let go of. In a slide a little thrust remains.
                    if (input.Brake) eng *= T.DriftThrottle * thrown;
                    if (S.Shift > 0) eng *= T.ShiftCut;
                    // Slipdrive: a small, held slip angle at very high speed is worth extra thrust.
                    double deg = absBeta * DM.RAD2DEG;
                    double window = deg < T.SlipdrivePeakA ? DM.InvLerp(T.SlipdriveMin, T.SlipdrivePeakA, deg)
                                                         : 1.0 - DM.InvLerp(T.SlipdrivePeakB, T.SlipdriveMax, deg);
                    double sd = sdGain > 0 ? window * DM.InvLerp(sdFrom, sdFrom * 1.2, vl) * DM.InvLerp(0.15, 0.6, sl) * DM.Lerp(1.0, DM.InvLerp(0.12, 0.66, Math.Abs(st)), swift) : 0;
                    S.Slipdrive += (sd - S.Slipdrive) * 0.04;
                    eng *= 1.0 + sdGain * S.Slipdrive;
                    eng *= 1.0 - T.ShockDrive * S.Shock;
                    aLong += eng;
                }
                else S.Slipdrive *= 0.96;

                if (S.BoostTime > 0) aLong += S.BoostAccel * ground * Math.Min(1.0, S.BoostTime * 12.0);

                if (input.Brake)
                {
                    if (vl > 0.5) aLong -= Math.Min((brake + T.BrakeSpeed * vl * drive) * DM.Lerp(1.0, T.DriftBrake, thrown) * ground * Math.Min(1.0, lf), vl / H);
                    else if (S.EngineCut <= 0) aLong -= T.ReverseAccel * drive * ground * DM.Clamp01(1.0 + vl / T.ReverseMax);
                }
                else if (!input.Gas && S.EngineCut <= 0 && Math.Abs(vl) > 0.02) aLong -= DM.Sign(vl) * Math.Min((T.CoastBase + T.CoastSpeed * Math.Abs(vl)) * drive * ground, Math.Abs(vl) / H);

                double resist = (roll + drag * Math.Abs(vl) + scrub * Math.Abs(aLat) * (1.0 - sl)) * ground;
                if (!input.Gas || input.Brake || vl > 1.0) aLong -= DM.Sign(vl) * Math.Min(resist, Math.Abs(vl) / H);

                V3 force = f * aLong + s * aLat;

                // The tyres push along the axles, and a part of that works against the direction of travel. Give most of it back.
                if (sp > 3)
                {
                    V3 dir = vr / sp;
                    double along = V3.Dot(s, dir) * aLat;
                    if (along < 0) force -= dir * (along * (1.0 - DM.Lerp(T.GripLoss, sLoss, sl)));
                    // On ice it is the edge of the tyre that holds: broadside it pushes just as hard across the path.
                    if (edge > 0 && sl > 0) { V3 across = V3.Cross(n, dir); force += across * (aLat * (1.0 - V3.Dot(s, across)) * edge * sl); }
                }
                acc += force;
                S.LatAcc = aLat; S.LongAcc = aLong;

                // ---------------------------------------------------- yaw
                double radius = T.TurnRadius.Eval(Math.Abs(vl));
                double yawRateNow = V3.Dot(S.W, n);
                // Lifting or braking loads the front wheels: the car turns in tighter.
                double rGrip = st * vl * steerK / radius * (1 + T.TrailSteer * DM.Clamp01(-aLong / T.TrailFull) * (1 - sl));
                double rSlide = rGrip;
                if (sl > 0)
                {
                    double perp = sp > 3 ? aLat * DM.Cos(beta) / sp : 0;
                    double maxB = sAngle * DM.DEG;
                    double betaTarget = -st * maxB;
                    rSlide = perp + swing * DM.Lerp(T.DriftExit, T.DriftHold, asking) * DM.Clamp(beta - betaTarget, -T.DriftReach, T.DriftReach) * (1 - 0.85 * S.Shock);
                    if (vl < 0) rSlide = rGrip;
                }
                double rTarget = DM.Lerp(rGrip, rSlide, sl);
                double ky = DM.Lerp(yawG, yawS, sl) * (1 - T.ShockYaw * S.Shock);
                if (S.WallHold > 0) { rTarget = AlongWall(rTarget, n); ky = DM.Lerp(ky, yawG, S.WallHold); }
                yawDelta = (rTarget - yawRateNow) * Math.Min(1.0, ky * H) * DM.Clamp01(ground * 1.1);
                yawControl = true;

                // ---------------------------------------------------- downforce and surface attraction
                // On a wall or a ceiling only speed holds the car.
                // It depends on being near the road, not on the load, so a car that goes light is drawn back rather than let go.
                double down = Math.Min(T.DownBase * DM.Clamp01(n.y * 2) + T.DownSpeed * sp * sp, T.DownMax) * near;
                if (adhesion > 0) down += adhesion * (1.0 - 0.62 * Math.Max(0, n.y)) * near;
                acc -= n * down;

                // ---------------------------------------------------- weight transfer
                tau += V3.Cross(up * -T.PitchLever, f * aLong) + V3.Cross(up * -T.RollLever, s * aLat);
            }
            else
            {
                S.LatAcc = 0; S.LongAcc = 0; S.Slip = 0; S.Slipdrive *= 0.99;
                S.Slide = Math.Max(0, S.Slide - 0.8 * H);
            }

            acc -= S.V * (S.V.Length * T.AeroDrag);

            // ------------------------------------------------------------ integrate
            S.V += acc * H;
            V3 lt = S.Q.InverseRotate(tau);
            S.W += S.Q * new V3(lt.x / T.InertiaPitch * H, lt.y / T.InertiaYaw * H, lt.z / T.InertiaRoll * H);

            if (yawControl)
            {
                double yn = V3.Dot(S.W, n);
                V3 tilt = S.W - n * yn;
                S.W = tilt * (1.0 - _angDamp * ground) + n * (yn + yawDelta);
            }
            else AirControl(input, up, fwd);

            double wl = S.W.Length;
            if (wl > 14) S.W = S.W * (14 / wl);

            S.P += S.V * H;
            S.Q = Qd.Integrate(S.Q, S.W, H);

            // ------------------------------------------------------------ wheels (visual)
            double vf = V3.Dot(S.V, S.Q.Forward);
            for (int i = 0; i < 4; i++)
            {
                ref WheelState w = ref VehicleState.WheelRef(ref S, i);
                double wheelSpeed = vf;
                if (input.Brake && i >= 2 && S.Slide > 0.4) wheelSpeed *= 0.25;
                w.Spin += wheelSpeed / T.WheelRadius * H;
                if (w.Spin > DM.TAU * 64) w.Spin -= DM.TAU * 64;
                else if (w.Spin < -DM.TAU * 64) w.Spin += DM.TAU * 64;
            }

            BodyContacts();
        }

        /// <summary>
        /// In the air the car keeps its rotation. The brake kills it, steering trims yaw and roll, and the nose slowly
        /// follows the flight path so a clean take-off gives a clean landing.
        /// </summary>
        private void AirControl(in VehicleInput input, in V3 up, in V3 fwd)
        {
            double speed = S.V.Length;
            double damp = (input.Brake ? T.AirBrakeDamp : T.AirDamp) + T.AirShockDamp * S.Shock;
            S.W = S.W * (1.0 - damp * H);
            double roll = V3.Dot(S.W, fwd), over = Math.Abs(roll) - T.AirRollMax; if (over > 0) S.W -= fwd * (DM.Sign(roll) * over * Math.Min(1, T.AirRollDamp * H));
            if (S.WallHold > 0) { double yaw = V3.Dot(S.W, up); S.W += up * ((AlongWall(yaw, up) - yaw) * 6 * H); }
            if (S.Steer != 0) S.W += up * (S.Steer * T.AirYaw * H) - fwd * (S.Steer * T.AirRoll * H);
            if (!input.Brake && speed > 10)
            {
                V3 axis = V3.Cross(fwd, S.V / speed);
                S.W += axis * (T.AirAlign * Math.Min(1.0, speed / T.AirAlignSpeed) * H);
            }
        }
    }
}
