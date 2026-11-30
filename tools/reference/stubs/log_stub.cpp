#include "base/log.hpp"
namespace blunted {
  void Log(e_LogType logType, std::string className, std::string methodName, std::string message) {
    if (logType == e_FatalError) { fprintf(stderr, "FATAL %s::%s: %s\n", className.c_str(), methodName.c_str(), message.c_str()); exit(1); }
  }
}
