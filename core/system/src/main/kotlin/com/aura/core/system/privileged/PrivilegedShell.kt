package com.aura.core.system.privileged

import com.aura.core.monitor.Source
import java.io.InputStream
import java.util.concurrent.TimeUnit

data class ShellResult(val code: Int, val out: String, val err: String) {
    val ok: Boolean get() = code == 0
}

/**
 * A shell with more privileges than Aura's own process: the ADB shell user through Shizuku, or root.
 * Calls block; run them off the main thread.
 */
interface PrivilegedShell {
    val source: Source
    /** 2000 for the ADB shell user, 0 for root. */
    val uid: Int
    val alive: Boolean
    fun run(command: String, timeoutMs: Long = 8_000): ShellResult?
}

/** Runs a process with both streams drained concurrently (so neither pipe can fill up and block). */
object ProcessRunner {
    const val MAX_OUTPUT = 900 * 1024

    fun run(argv: Array<String>, timeoutMs: Long): ShellResult {
        val process = Runtime.getRuntime().exec(argv)
        process.outputStream.close()
        val out = StreamPump(process.inputStream).also { it.start() }
        val err = StreamPump(process.errorStream).also { it.start() }
        val finished = process.waitFor(timeoutMs, TimeUnit.MILLISECONDS)
        if (!finished) process.destroyForcibly()
        out.join(500); err.join(500)
        return ShellResult(if (finished) process.exitValue() else TIMEOUT, out.text(), err.text())
    }

    const val TIMEOUT = -9

    private class StreamPump(private val input: InputStream) : Thread("aura-shell-pump") {
        private val buf = java.io.ByteArrayOutputStream()
        init { isDaemon = true }
        override fun run() {
            val chunk = ByteArray(16 * 1024)
            try {
                while (true) {
                    val n = input.read(chunk)
                    if (n < 0) break
                    if (buf.size() < MAX_OUTPUT) buf.write(chunk, 0, minOf(n, MAX_OUTPUT - buf.size()))
                }
            } catch (_: java.io.IOException) {
            }
        }
        fun text(): String = synchronized(buf) { buf.toString(Charsets.UTF_8.name()) }
    }
}
