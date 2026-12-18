package com.aura.core.system.privileged;

import android.os.Bundle;

/** Shell bridge served by AuraShellService inside the Shizuku-started process. */
interface IAuraShell {
    /** Called by Shizuku when the service is unbound (reserved transaction code). */
    void destroy() = 16777114;
    void exit() = 1;
    int uid() = 2;
    /** Runs `sh -c command`; returns a Bundle with "code" (int), "out" and "err" (String). */
    Bundle run(String command, long timeoutMs) = 3;
}
