// Reference-harness replacement for blunted2/src/defines.hpp.
// Identical to the original except that the long-removed Boost.Signals v1 headers are not included
// (they are only needed by the engine's logging/GUI, not by the code under test).
#ifndef _HPP_DEFINES
#define _HPP_DEFINES

#include <cstdio>
#include <cstdlib>
#include <cassert>
#include <ctime>

#include <fstream>
#include <cmath>

#include <algorithm>
#include <string>
#include <list>
#include <vector>
#include <map>
#include <deque>

#include <boost/shared_ptr.hpp>
#include <boost/intrusive_ptr.hpp>

namespace blunted {

  using namespace boost;
  typedef float real;

}

#endif
