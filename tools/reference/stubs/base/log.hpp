// Reference-harness replacement for blunted2/src/base/log.hpp (no Boost.Signals).
#ifndef _HPP_LOG
#define _HPP_LOG

#include "defines.hpp"

namespace blunted {

  enum e_LogType {
    e_Notice,
    e_Warning,
    e_Error,
    e_FatalError
  };

  void Log(e_LogType logType, std::string className, std::string methodName, std::string message);

}

#endif
