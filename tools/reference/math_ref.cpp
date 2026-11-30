// Golden-data generator for the Blunted math port.
// Compiles the ORIGINAL blunted2 math sources (vector3/quaternion/matrix3/bluntmath + fastapprox)
// and prints input/output records that tests/Core.Tests replays against the C# port.
//
// Record format (one per line):  op;in0;in1;...;=;out0;out1;...
// Floats are printed with %.9g, which round-trips IEEE-754 single precision exactly.

#include "base/math/vector3.hpp"
#include "base/math/quaternion.hpp"
#include "base/math/bluntmath.hpp"
#include "libs/fastapprox.h"

#include <cstdio>
#include <cstdint>
#include <vector>
#include <string>

#include <boost/random.hpp>

using namespace blunted;

// bluntmath.cpp keeps its generator in a namespace-scope global; redeclare its type to seed it
// deterministically (randomseed() would seed it with the current time).
namespace blunted {
  typedef boost::mt19937 BaseGenerator;
  typedef boost::uniform_real<float> Distribution;
  typedef boost::variate_generator<BaseGenerator, Distribution> Generator;
  extern Generator rng;
}

static uint32_t s = 0x12345678u;
static uint32_t next_u32() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return s; }
static float rnd(float lo, float hi) { return lo + (next_u32() / 4294967296.0f) * (hi - lo); }

static void rec(const char *op, const std::vector<float> &in, const std::vector<float> &out) {
  printf("%s", op);
  for (size_t i = 0; i < in.size(); i++) printf(";%.9g", in[i]);
  printf(";=");
  for (size_t i = 0; i < out.size(); i++) printf(";%.9g", out[i]);
  printf("\n");
}

static Vector3 rv(float r) { return Vector3(rnd(-r, r), rnd(-r, r), rnd(-r, r)); }
static Quaternion rq() {
  Quaternion q(rnd(-1, 1), rnd(-1, 1), rnd(-1, 1), rnd(-1, 1));
  return q;
}
static std::vector<float> V(const Vector3 &v) { return { v.coords[0], v.coords[1], v.coords[2] }; }
static std::vector<float> Q(const Quaternion &q) { return { q.elements[0], q.elements[1], q.elements[2], q.elements[3] }; }
static std::vector<float> cat(std::vector<float> a, const std::vector<float> &b) { a.insert(a.end(), b.begin(), b.end()); return a; }

int main() {
  const int N = 400;

  for (int i = 0; i < N; i++) {
    Vector3 a = rv(50.0f), b = rv(50.0f);
    float ang = rnd(-10.0f, 10.0f);
    rec("v_length", V(a), { a.GetLength() });
    rec("v_distance", cat(V(a), V(b)), { a.GetDistance(b) });
    rec("v_normalized", V(a), V(a.GetNormalized(Vector3(0))));
    rec("v_cross", cat(V(a), V(b)), V(a.GetCrossProduct(b)));
    rec("v_dot", cat(V(a), V(b)), { a.GetDotProduct(b) });
    rec("v_angle2d", V(a), { a.GetAngle2D() });
    Vector3 an = a.Get2D().GetNormalized(Vector3(0)), bn = b.Get2D().GetNormalized(Vector3(0));
    rec("v_angle2d_rel", cat(V(an), V(bn)), { an.GetAngle2D(bn) });
    rec("v_rotated2d", cat(V(a), { ang }), V(a.GetRotated2D(ang)));
    Quaternion q = rq(); q.Normalize();
    Vector3 c = a; c.Rotate(q);
    rec("v_rotate_quat", cat(V(a), Q(q)), V(c));
    rec("q_mul_vec", cat(Q(q), V(a)), V(q * a));
    Vector3 fromq; fromq = q;
    rec("v_from_quat", Q(q), V(fromq));
    float dev = rnd(0.0f, 30.0f);
    rec("v_enforce_maxdev", cat(cat(V(a), V(b)), { dev }), V(a.EnforceMaximumDeviation(b, dev)));
    Vector3 c1 = Vector3(rnd(-1, 1), rnd(-1, 1), 0).GetNormalized(Vector3(1, 0, 0));
    Vector3 c2 = Vector3(rnd(-1, 1), rnd(-1, 1), 0).GetNormalized(Vector3(0, 1, 0));
    rec("v_clamped2d", cat(cat(V(an), V(c1)), V(c2)), V(an.GetClamped2D(c1, c2)));
    rec("v_normalized_max", cat(V(a), { dev }), V(a.GetNormalizedMax(dev)));
  }

  for (int i = 0; i < N; i++) {
    Quaternion a = rq(), b = rq();
    Quaternion an = a; an.Normalize();
    Quaternion bn = b; bn.Normalize();
    float bias = rnd(-0.2f, 1.2f);
    float x, y, z;

    rec("q_normalize", Q(a), Q(a.GetNormalized()));
    // near-unit quaternion: exercises the Pade branch of Normalize
    Quaternion nu = an; nu.elements[0] += 1e-9f;
    rec("q_normalize", Q(nu), Q(nu.GetNormalized()));
    rec("q_mul", cat(Q(a), Q(b)), Q(a * b));
    rec("q_inverse", Q(a), Q(a.GetInverse()));
    an.GetAngles(x, y, z);
    rec("q_getangles", Q(an), { x, y, z });
    Quaternion sa; sa.SetAngles(rnd(-3, 3), rnd(-1.5f, 1.5f), rnd(-3, 3));
    an.GetAngles(x, y, z);
    Quaternion sb; sb.SetAngles(x, y, z);
    rec("q_setangles", { x, y, z }, Q(sb));
    radian angle; Vector3 axis;
    an.GetAngleAxis(angle, axis);
    rec("q_getangleaxis", Q(an), cat({ angle }, V(axis)));
    Vector3 ax = rv(1.0f).GetNormalized(Vector3(0, 0, 1));
    float aa = rnd(-7.0f, 7.0f);
    Quaternion saa; saa.SetAngleAxis(aa, ax);
    rec("q_setangleaxis", cat({ aa }, V(ax)), Q(saa));
    rec("q_slerp", cat(cat(Q(an), Q(bn)), { bias }), Q(an.GetSlerped(bias, bn)));
    rec("q_lerp", cat(cat(Q(an), Q(bn)), { bias }), Q(an.GetLerped(bias, bn)));
    rec("q_rotationto", cat(Q(an), Q(bn)), Q(an.GetRotationTo(bn)));
    float factor = rnd(0.0f, 1.0f);
    rec("q_rotationmult", cat(Q(an), { factor }), Q(an.GetRotationMultipliedBy(factor)));
    rec("q_rotationangle", cat(Q(an), Q(bn)), { an.GetRotationAngle(bn) });
    Vector3 dir = rv(10.0f);
    Quaternion fv; fv = dir;
    rec("q_from_vec", V(dir), Q(fv));
  }

  for (int i = 0; i < N; i++) {
    float xx = rnd(0.0001f, 5.0f), p = rnd(-3.0f, 3.0f);
    rec("fastpow", { xx, p }, { fastpow(xx, p) });
    float p2 = rnd(-130.0f, 20.0f);
    rec("fastpow2", { p2 }, { fastpow2(p2) });
    rec("fastlog2", { xx }, { fastlog2(xx) });
    float src = rnd(-0.5f, 1.5f), cb = rnd(0.0f, 1.0f);
    rec("curve", { src, cb }, { curve(src, cb) });
    float mv = rnd(-40.0f, 40.0f);
    rec("modulate", { mv }, { ModulateIntoRange(-pi, pi, mv) });
    float nc = rnd(-5.0f, 20.0f);
    rec("normclamp", { nc }, { NormalizedClamp(nc, 0.0f, 12.0f) });
  }

  // boost::mt19937 + uniform_real<float> via the original random() (seeded explicitly)
  blunted::rng.engine().seed(12345u);
  for (int i = 0; i < 2000; i++) {
    float r = blunted::random(-3.0f, 5.0f);
    rec("random", { (float)i }, { r });
  }

  return 0;
}
