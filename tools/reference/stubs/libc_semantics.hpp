// Forced include (-include) for every translation unit of the reference harness.
//
// The game is shipped for Android, i.e. built against libc++. With libc++, <cmath> always exposes the
// float overloads of the C math functions in the global namespace, so an unqualified call such as
// sqrt(x), sin(x) or pow(x, y) with float arguments runs the FLOAT function (sqrtf, sinf, powf...).
// With libstdc++ that only happens in translation units that (indirectly) include <math.h> - in the
// original code that is every file including libs/fastapprox.h (vector3.cpp, ball.cpp, humanoid*.cpp,
// AIfunctions.cpp, ...), but not e.g. quaternion.cpp.
//
// Including libstdc++'s <math.h> wrapper here (it does `using std::sqrt;` etc. at global scope) gives
// every translation unit the libc++ behaviour. It also makes the unqualified abs(double) in
// Quaternion::Normalize bind to the double overload, as it does with libc++ (and MSVC).
//
// The C# port follows exactly these semantics (see Core/PORTING_NOTES.md).
#include <cmath>
#include <cstdlib>
#include <math.h>
#include <stdlib.h>
namespace blunted { using std::abs; }
