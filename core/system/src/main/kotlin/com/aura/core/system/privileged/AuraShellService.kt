package com.aura.core.system.privileged

import android.content.Context
import android.os.Bundle
import android.os.Process
import kotlin.system.exitProcess

/**
 * Runs in a separate process that Shizuku starts with the ADB shell identity (or root, when Shizuku
 * itself runs as root). It only executes commands Aura's own process sends over this binder; Aura
 * builds those commands from validated arguments (see [com.aura.core.monitor.Shell]).
 */
class AuraShellService() : IAuraShell.Stub() {
    @Suppress("unused")
    constructor(context: Context) : this()

    override fun destroy() = exitProcess(0)

    override fun exit() = exitProcess(0)

    override fun uid(): Int = Process.myUid()

    override fun run(command: String, timeoutMs: Long): Bundle {
        val r = runCatching { ProcessRunner.run(arrayOf("sh", "-c", command), timeoutMs.coerceIn(100, 60_000)) }
            .getOrElse { ShellResult(-1, "", it.message ?: it.javaClass.simpleName) }
        return Bundle().apply {
            putInt("code", r.code)
            putString("out", r.out)
            putString("err", r.err)
        }
    }
}
