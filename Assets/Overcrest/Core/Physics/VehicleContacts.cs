using System;

namespace Overcrest.Core
{
    /// <summary>
    /// What happens when the body touches something. The car is meant to feel like a tonne of steel, not like a ball, so
    /// walls are not solved as elastic rigid bodies. Each hit is taken apart instead:
    ///
    /// * The speed into the wall is absorbed. Only a few percent come back, fewer the harder the hit.
    /// * Friction takes a capped share of the speed along the wall.
    /// * Spin comes only from hard, off-centre hits and is limited. A frontal hit throws the car straight back.
    /// * A car that leans on a wall is led along it: the nose turns parallel, smoothly, and not further.
    /// * Clipping the edge of an obstacle costs speed according to the overlap and shoves the car past it. Only a real
    ///   overlap stops the car.
    /// * After a hit the engine needs a moment (Shock), so walls are never the faster way round.
    ///
    /// Ground, kerbs and roofs are solved physically, because a car that lands badly has to fall onto its wheels. The top of a
    /// border holds nobody: a car that comes down on it slides off to the side it leans to.
    /// </summary>
    public sealed partial class VehicleSim
    {
        private struct Touch { public V3 P, N; public double Depth; public Surf Surface; public bool Wall, Edge, Done, Slip; }
        private readonly Touch[] _touch = new Touch[40];
        private int _touches;

        private void BodyContacts()
        {
            if (S.Brush > 0 && S.BrushStep.LengthSq > 0) S.P += S.BrushStep;
            if (World.CandidateCount == 0) return;
            V3 up = S.Q.Up;
            Collect(up);
            if (World.Borders && S.Ground < 0.99) Shell(up);
            if (_touches == 0) return;
            Touching = true;
            PushOut();
            Scrape();
            for (int pass = 0; pass < 4; pass++)
            {
                // The hardest wall contact first, together with everything that belongs to the same face.
                int first = -1; double worst = 0;
                for (int i = 0; i < _touches; i++)
                {
                    if (!_touch[i].Wall || _touch[i].Done) continue;
                    double c = -V3.Dot(S.V + V3.Cross(S.W, _touch[i].P - S.P), _touch[i].N);
                    if (first < 0 || c > worst) { first = i; worst = c; }
                }
                if (first < 0) break;
                HitWall(first, up);
            }
        }

        /// <summary>
        /// All contacts of the body in its present pose. What counts as a wall depends on how the car lies. In a loop the floor can be one,
        /// but for a car that is not on its wheels the floor is always the floor.
        /// </summary>
        private void Collect(in V3 up)
        {
            _touches = 0;
            var body = T.Body;
            for (int b = 0; b < body.Length; b += 4)
            {
                V3 c = S.P + S.Q * new V3(body[b], body[b + 1], body[b + 2]);
                for (int k = 0; k < 3 && _touches < _touch.Length; k++)
                {
                    if (!World.SphereContact(c, body[b + 3], k, _foundN, _foundP, out V3 n, out double depth, out V3 point, out V3 face, out Surf surf)) break;
                    _foundN[k] = n; _foundP[k] = point;
                    // The face of an obstacle the car is just clipping past does not hold it.
                    if (S.Brush > 0 && (point - S.BrushP).LengthSq < 16 && V3.Dot(n, S.V) < -0.30 * S.V.Length) continue;
                    _touch[_touches++] = new Touch { P = point, N = n, Depth = depth, Surface = surf, Wall = Math.Abs(V3.Dot(n, up)) < 0.6 && !(n.y > 0.7 && S.Ground < 0.5), Edge = V3.Dot(n, face) < 0.985 };
                }
            }
        }

        private readonly CollisionWorld.Rim[] _rim = new CollisionWorld.Rim[6];

        /// <summary>
        /// The closed shell of the car. The spheres leave gaps, and a car that comes down on a fence would end up with the fence in
        /// between them. Planes through the body in all three directions find it, whichever way the car lies on it.
        /// </summary>
        private void Shell(in V3 up)
        {
            const double Side = 0.86, Floor = -0.16, Roof = 0.42, Tail = -2.0, Nose = 2.05; V3 f = S.Q.Forward, r = S.Q.Right;
            V3 e = new V3(Math.Abs(r.x) * Side + Math.Abs(up.x) * Roof + Math.Abs(f.x) * Nose, Math.Abs(r.y) * Side + Math.Abs(up.y) * Roof + Math.Abs(f.y) * Nose, Math.Abs(r.z) * Side + Math.Abs(up.z) * Roof + Math.Abs(f.z) * Nose);
            World.NearBorders(S.P - e, S.P + e); bool rims = false; int through = -1; V3 pt = V3.Zero, nt = V3.Zero;
            for (int k = 0; k < 12; k++)
            {
                // Seven slices from nose to tail, three from side to side, two from floor to roof.
                V3 o, a, b; double a0, a1, b0, b1;
                if (k < 7) { o = S.P + f * (1.9 - 0.61 * k); a = r; b = up; a0 = -Side; a1 = Side; b0 = Floor; b1 = Roof; }
                else if (k < 10) { o = S.P + r * ((k - 8) * 0.6); a = f; b = up; a0 = Tail; a1 = Nose; b0 = Floor; b1 = Roof; }
                else { o = S.P + up * (k == 10 ? 0.0 : 0.26); a = r; b = f; a0 = -Side; a1 = Side; b0 = Tail; b1 = Nose; }
                int n = World.Cut(o, a, b, a0, a1, b0, b1, _rim);
                for (int i = 0; i < n && _touches < _touch.Length; i++)
                {
                    ref CollisionWorld.Rim q = ref _rim[i]; V3 p = o + a * q.A + b * q.B;
                    if (q.Through) { if (k < 7 && through < 0) { through = k; pt = p; nt = q.N; } continue; }
                    // The car may slide along the rim, so the push must not have a part along it.
                    V3 push = a * q.PushA + b * q.PushB, away = V3.Reject(push, q.Along.Normalized).Normalized; double share = V3.Dot(away, push); if (share < 0.3) continue; rims = true;
                    _touch[_touches++] = new Touch { P = p, N = away, Depth = Math.Min(q.Depth / share, 0.06), Surface = Surf.Barrier, Edge = true, Slip = true };
                    if (away.y > 0.5) Slide(q.N, p);
                }
            }
            if (rims || through < 0 || _touches == _touch.Length) return;
            // It stands right through the car: the car belongs on the side where its middle is.
            V3 side = V3.Reject(nt, up).Normalized; if (V3.Dot(S.P - pt, side) < 0) side = side * -1;
            _touch[_touches++] = new Touch { P = pt, N = side, Depth = 0.02, Surface = Surf.Barrier, Wall = true };
        }

        /// <summary>Nudges a car off a border it lies on, to the side its middle is on.</summary>
        private void Slide(in V3 face, in V3 at)
        {
            V3 n = V3.Reject(face, V3.Up); double l = n.Length; if (l < 0.3) return; n = n / l; if (V3.Dot(S.P - at, n) < 0) n = n * -1;
            S.V += n * (T.BorderSlide * H);
        }

        /// <summary>Moves the car out of everything it overlaps, without giving it any speed.</summary>
        private void PushOut()
        {
            V3 d = V3.Zero;
            for (int it = 0; it < 4; it++)
                for (int i = 0; i < _touches; i++)
                {
                    double need = _touch[i].Depth - V3.Dot(d, _touch[i].N);
                    if (need > 0.0004) d += _touch[i].N * need;
                }
            double l = d.Length;
            if (l > 0.6) d = d * (0.6 / l);
            S.P += d;
        }

        /// <summary>Contacts with the floor or a ceiling: inelastic, with friction, solved together so the car settles.</summary>
        private void Scrape()
        {
            for (int it = 0; it < 4; it++)
                for (int i = 0; i < _touches; i++)
                {
                    ref Touch t = ref _touch[i];
                    if (t.Wall) continue;
                    V3 rr = t.P - S.P, n = t.N;
                    double vn = V3.Dot(S.V + V3.Cross(S.W, rr), n);
                    if (vn >= 0) continue;
                    var sp = Surfaces[(int)t.Surface];
                    V3 rn = S.Q.InverseRotate(V3.Cross(rr, n));
                    V3 turn = new V3(rn.x / T.InertiaPitch, rn.y / T.InertiaYaw, rn.z / T.InertiaRoll);
                    double j = -vn / (1 + rn.x * turn.x + rn.y * turn.y + rn.z * turn.z);
                    // Skimming over an edge may lift the car a little, it is not a ramp.
                    if (t.Edge) { double lift = V3.Dot(n, S.Q.Up), falling = -V3.Dot(S.V, S.Q.Up) * (lift < 0 ? -1 : 1); j = Math.Min(j, (2.5 + Math.Max(0, falling)) / Math.Max(0.25, Math.Abs(lift))); }
                    S.V += n * j;
                    V3 dw = S.Q * turn * j; double l = dw.Length; if (l > 4) dw = dw * (4 / l);
                    S.W += dw;
                    if (it == 0)
                    {
                        V3 tan = V3.Reject(S.V, n); double tl = tan.Length;
                        double mu = sp.BodyFriction * T.ScrapeFriction; if (t.Surface == Surf.Barrier) mu *= DM.SmoothStep(4, 14, tl);
                        if (tl > 0.01) S.V -= tan * (Math.Min(mu * j, tl * 0.25) / tl);
                        if (-vn > 1.0) Record(t.P, n, -vn, tl, t.Surface, false);
                    }
                }
        }

        private void HitWall(int first, in V3 up)
        {
            V3 n0 = _touch[first].N, sum = V3.Zero, point = V3.Zero; double w = 0, lo = 1e9, hi = -1e9; Surf surf = _touch[first].Surface;
            for (int i = 0; i < _touches; i++)
            {
                ref Touch t = ref _touch[i];
                if (!t.Wall || t.Done || V3.Dot(t.N, n0) < 0.9) continue;
                t.Done = true; double k = t.Depth + 1e-4; sum += t.N * k; point += t.P * k; w += k;
                double lever = V3.Dot(V3.Cross(t.P - S.P, t.N), up); lo = Math.Min(lo, lever); hi = Math.Max(hi, lever);
            }
            point = point / w;
            // Walls push in the plane of the car: they never lift it and never press it down.
            V3 n = V3.Reject(sum, up).Normalized;
            _wallThisTick = true;

            var sp = Surfaces[(int)surf];
            double cv = V3.Dot(S.V, n), yaw = V3.Dot(S.W, up);
            double closing = -cv - Math.Min(yaw * lo, yaw * hi);
            if (closing <= 0) { Lean(n); return; }

            V3 flat = V3.Reject(S.V, up); double speed = flat.Length;
            if (cv < -2.5 && speed > 7 && S.Brush == 0)
            {
                V3 dir = flat / speed; double over = Overlap(dir, up, n, point, out double side);
                if (over < T.BrushWidth) { Clip(dir, V3.Cross(up, dir) * side, up, over, speed, closing, point, n, surf); return; }
            }

            V3 along = V3.Reject(S.V, n); double slide = along.Length;
            if (closing > (S.WallHold > 0.5 ? 4.5 : 1.0)) Record(point, n, closing, slide, surf, true);
            double hit = Math.Max(0, -cv), hard = DM.InvLerp(T.BounceFrom, T.BounceFull, hit), j = 0;
            // A car that already leans on the wall stays on it when the wall bends towards it.
            if (S.WallHold > 0.5 && hit < 7) hard *= 0.1;
            if (hit > 0)
            {
                // Absorb, give a little back, and rub along.
                j = hit * (1 + sp.Bounce * hard / (1 + hit / T.BounceFade));
                S.V += n * j;
                if (slide > 0.01) S.V -= along * (Math.Min(sp.BodyFriction * j, T.WallDragMax * slide) / slide);
            }

            double near = lo <= 0 && hi >= 0 ? 0 : lo > 0 ? lo : hi;
            double into = -V3.Dot(S.Q.Forward, n), angle = DM.Asin(DM.Clamp(Math.Abs(into), 0, 1)) * DM.RAD2DEG;
            double straight = 1 - DM.SmoothStep(T.FrontalFrom, T.FrontalFull, angle);
            double kick = DM.Clamp(j * near / T.InertiaYaw * T.WallSpin, -T.WallSpinMax, T.WallSpinMax) * DM.SmoothStep(T.WallSpinFrom, T.WallSpinFull, hit) * straight;
            // What rotation there was goes into the crumpled corner.
            double was = yaw * (1 - 0.75 * hard * DM.Clamp01(hit / 12));
            double now = was + kick;
            // The corner may not swing on into the wall.
            double cv1 = V3.Dot(S.V, n);
            if (now * lo < -cv1 && lo > 0.1) now = -cv1 / lo;
            if (now * hi < -cv1 && hi < -0.1) now = -cv1 / hi;
            S.W += up * (now - yaw);

            // Weight: the nose dips, the body leans towards the wall, the springs bring it back.
            if (S.Ground > 0 && hard > 0)
            {
                V3 tilt = S.Q.InverseRotate(V3.Cross(up * -T.WallLever, n * j));
                S.W += S.Q * new V3(DM.Clamp(tilt.x / T.InertiaPitch * 0.35, -1.5, 1.5), 0, DM.Clamp(tilt.z / T.InertiaRoll * 0.25, -1.2, 1.2));
            }
            if (hit > T.BounceFrom) S.Shock = Math.Max(S.Shock, DM.Lerp(0.12, 1.0, DM.InvLerp(T.BounceFrom, T.ShockSpeed, hit)));
            Lean(n);
        }

        private void Lean(in V3 n) { S.WallN = n; S.WallHold = 1; }

        /// <summary>
        /// How far the body overlaps with an obstacle in its way, in metres across the direction of travel. Long walls and
        /// frontal hits count as a complete overlap. side is the direction that leads past it.
        /// </summary>
        private double Overlap(in V3 dir, in V3 up, in V3 n, in V3 point, out double side)
        {
            V3 across = V3.Cross(up, dir); side = V3.Dot(n, across) >= 0 ? 1 : -1;
            double front = -V3.Dot(dir, n);
            if (front < 0.94)
            {
                // Does the face go on? Then this is a wall, however shallow the angle.
                V3 along = (dir + n * front).Normalized;
                if (World.Raycast(point + along * 1.7 + n * 0.7, -n, 1.25, out RayHit go) && V3.Dot(go.FaceN, n) > 0.75) return 1e3;
            }
            double lo = 1e9, hi = -1e9, reach = 0; var body = T.Body;
            for (int b = 0; b < body.Length; b += 4)
            {
                V3 c = S.Q * new V3(body[b], body[b + 1], body[b + 2]); double x = V3.Dot(c, across), r = body[b + 3];
                lo = Math.Min(lo, x - r); hi = Math.Max(hi, x + r); reach = Math.Max(reach, V3.Dot(c, dir) + r);
            }
            V3 o = S.P + up * (V3.Dot(point - S.P, up) - 0.04); reach += 0.9;
            double mid = (lo + hi) * 0.5, half = (hi - lo) * 0.5 - 0.02; bool left = false, right = false; const int N = 5;
            if (Blocked(o + across * mid, dir, reach)) return 1e3;
            double fl = 0, fr = 0, bl = 1, br = 1;
            for (int i = 1; i <= N; i++) { double u = i / (double)N; if (!left && Blocked(o + across * (mid - half * u), dir, reach)) { left = true; bl = u; } else if (!left) fl = u; if (!right && Blocked(o + across * (mid + half * u), dir, reach)) { right = true; br = u; } else if (!right) fr = u; }
            if (left && right) return 1e3;
            if (!left && !right) return 0;
            double s = left ? -1 : 1, free = left ? fl : fr, stop = left ? bl : br;
            for (int i = 0; i < 5; i++) { double u = (free + stop) * 0.5; if (Blocked(o + across * (mid + s * half * u), dir, reach)) stop = u; else free = u; }
            side = -s; return half * (1 - free);
        }

        private bool Blocked(in V3 o, in V3 d, double l) { return World.Raycast(o, d, l, out RayHit h) && Math.Abs(V3.Dot(h.FaceN, S.Q.Up)) < 0.6; }

        /// <summary>Only the corner of the car is in the way: it is shoved aside, loses speed by the overlap and carries on.</summary>
        private void Clip(in V3 dir, in V3 away, in V3 up, double over, double speed, double closing, in V3 point, in V3 n, Surf surf)
        {
            double q = DM.Clamp01(over / T.BrushWidth), loss = 0.035 + 0.62 * q * Math.Sqrt(q);
            Record(point, n, Math.Max(2, closing * DM.Lerp(0.35, 1.0, q)), speed, surf, true);
            double sideways = V3.Dot(S.V, away);
            S.V -= dir * (speed * loss) + away * Math.Min(0, sideways);
            // The nose is knocked by the drag on that corner, a little, and only by a real overlap.
            double lever = V3.Dot(V3.Cross(point - S.P, dir * -1), up), yaw = V3.Dot(S.W, up);
            double kick = DM.Clamp(speed * loss * lever / T.InertiaYaw * 0.10, -0.9, 0.9) * DM.SmoothStep(0.15, 0.8, q);
            S.W += up * (yaw * -0.5 + kick);
            S.Shock = Math.Max(S.Shock, DM.Lerp(0.15, 0.8, q));
            S.Brush = 14; S.BrushP = point; S.BrushStep = away * ((over + 0.04) / (6 * Substeps));
        }

        /// <summary>
        /// Rate at which the car should turn while it leans on a wall: towards the direction of the wall when the nose
        /// points into it, never further into it, and freely away from it.
        /// </summary>
        private double AlongWall(double wanted, in V3 up)
        {
            V3 fwd = S.Q.Forward, along = V3.Reject(V3.Reject(S.V, S.WallN), up); double sp = along.Length;
            double into = -V3.Dot(fwd, S.WallN);
            if (into <= 0) return wanted;
            double angle = DM.Asin(DM.Clamp(into, 0, 1));
            // Which way is parallel: the shorter turn, or the direction of travel when it is clear.
            double s = V3.Dot(V3.Cross(fwd, sp > 3 && angle < 1.2 ? along : V3.Reject(fwd, S.WallN)), up);
            // Nose against the wall: the car keeps its heading, but a driver who steers can work it free.
            double frontal = DM.SmoothStep(T.FrontalFrom, T.FrontalFull, angle * DM.RAD2DEG), free = S.Steer * T.NoseSlip * (1 - S.Shock);
            if (frontal >= 1) return DM.Lerp(wanted, free, S.WallHold);
            double rate = Math.Min(angle * T.WallAlign, T.WallAlignMax) * DM.Clamp01((sp - 1.5) / 6) * (1 - frontal) + Math.Abs(free) * frontal * (free * s > 0 ? 1 : 0);
            if (s < 0) rate = -rate;
            // Steering away from the wall may be quicker, steering into it does nothing.
            double lead = rate >= 0 ? Math.Max(rate, wanted) : Math.Min(rate, wanted);
            return DM.Lerp(wanted, lead, S.WallHold);
        }

        private void Record(in V3 p, in V3 n, double speed, double slide, Surf s, bool wall)
        {
            var l = Events.Impacts;
            for (int i = 0; i < l.Count; i++)
            {
                if (V3.Dot(l[i].Normal, n) > 0.9)
                {
                    if (speed > l[i].Speed) l[i] = new Impact { Point = p, Normal = n, Speed = speed, Slide = slide, Surface = s, Wall = wall };
                    return;
                }
            }
            if (l.Count < 8) l.Add(new Impact { Point = p, Normal = n, Speed = speed, Slide = slide, Surface = s, Wall = wall });
        }
    }
}
