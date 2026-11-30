// full-match harness stub: the task scheduler (only its timing info is read) and boost::signal (Boost.Signals v1,
// removed from Boost; the match's signals are not connected in the harness)
#ifndef _HPP_FRAMEWORK_SCHEDULER
#define _HPP_FRAMEWORK_SCHEDULER
#include "defines.hpp"
namespace blunted {
  struct TaskSequenceInfo {
    TaskSequenceInfo() : startTime_ms(0), timesRan(0), sequenceTime_ms(10) {}
    unsigned long startTime_ms;
    unsigned long timesRan;
    int sequenceTime_ms;
  };
}
namespace boost {
  template <typename Signature> struct signal {
    template <typename... Args> void operator()(Args...) {}
  };
}
#endif
