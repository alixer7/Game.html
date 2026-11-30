// Reference-harness replacement for blunted2/src/defines.hpp (engine mirror build).
// Same as the original minus the long-removed Boost.Signals v1 headers.
#ifndef _HPP_DEFINES
#define _HPP_DEFINES

#include <cstdio>
#include <cstdlib>
#include <cassert>
#include <cstring>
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
#include <boost/thread/mutex.hpp>
#include <boost/thread/condition.hpp>
#define BOOST_BIND_GLOBAL_PLACEHOLDERS
#include <boost/bind.hpp>

namespace blunted {

  using namespace boost;
  typedef float real;

}

#endif
