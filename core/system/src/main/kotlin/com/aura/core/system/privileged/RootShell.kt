package com.aura.core.system.privileged

import com.aura.core.monitor.Source
import java.io.BufferedReader
import java.io.File
import java.io.InputStreamReader
import java.io.OutputStreamWriter
import java.util.UUID
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.TimeUnit

/**
 * Optional root shell, used only when the user turns on root mode. One `su` session is kept open
 * so the root manager is asked once rather than on every sample.
 */
class RootShell(
    private val command: List<String> = listOf("su"),
    /** Tests run the session protocol against a plain shell. */
    private val requireUid0: Boolean = true,
) : PrivilegedShell {
    override val source = Source.Root
    override val uid = 0
    private val lock = Any()
    private var process: Process? = null
    private var writer: OutputStreamWriter? = null
    private val lines = LinkedBlockingQueue<String>()

    override val alive: Boolean get() = process?.isAlive == true

    /** Starts the session (this is what shows the root manager's prompt). True if uid 0 was confirmed. */
    fun open(timeoutMs: Long = 15_000): Boolean = synchronized(lock) {
        if (alive) return true
        val p = runCatching { ProcessBuilder(command).redirectErrorStream(true).start() }.getOrNull() ?: return false
        process = p
        writer = OutputStreamWriter(p.outputStream, Charsets.UTF_8)
        lines.clear()
        Thread({
            val r = BufferedReader(InputStreamReader(p.inputStream, Charsets.UTF_8))
            try { while (true) lines.put(r.readLine() ?: break) } catch (_: Exception) {}
        }, "aura-root-reader").apply { isDaemon = true }.start()
        val id = runLocked("id -u", timeoutMs)
        if (id == null || (requireUid0 && id.out.trim() != "0")) { closeLocked(); return false }
        true
    }

    override fun run(command: String, timeoutMs: Long): ShellResult? = synchronized(lock) {
        if (!alive) return null
        runLocked(command, timeoutMs)
    }

    private fun runLocked(command: String, timeoutMs: Long): ShellResult? {
        val w = writer ?: return null
        val marker = "@@AURA_DONE_" + UUID.randomUUID().toString().replace("-", "") + "@@"
        return try {
            w.write("{ $command\n} 2>&1; printf '\\n%s %d\\n' '$marker' \$?\n")
            w.flush()
            val out = ArrayList<String>()
            var size = 0
            val deadline = System.nanoTime() + timeoutMs * 1_000_000
            while (true) {
                val left = (deadline - System.nanoTime()) / 1_000_000
                if (left <= 0) { closeLocked(); return null }
                val line = lines.poll(left, TimeUnit.MILLISECONDS) ?: continue
                if (line.startsWith(marker)) {
                    val code = line.removePrefix(marker).trim().toIntOrNull() ?: -1
                    // The marker is printed after a newline so it always starts a line; drop that blank line.
                    if (out.lastOrNull() == "") out.removeAt(out.size - 1)
                    return ShellResult(code, out.joinToString("\n"), "")
                }
                if (size < ProcessRunner.MAX_OUTPUT) { out += line; size += line.length + 1 }
            }
            null
        } catch (_: Exception) {
            closeLocked(); null
        }
    }

    fun close() = synchronized(lock) { closeLocked() }

    private fun closeLocked() {
        runCatching { writer?.write("exit\n"); writer?.flush() }
        process?.destroy()
        process = null
        writer = null
    }

    companion object {
        private val SU_PATHS = listOf("/system/bin/su", "/system/xbin/su", "/sbin/su", "/su/bin/su", "/debug_ramdisk/su", "/system_ext/bin/su")

        /** Whether an `su` binary appears to exist (does not run it, so no prompt is shown). */
        fun suPresent(): Boolean = SU_PATHS.any { runCatching { File(it).exists() }.getOrDefault(false) } ||
            (System.getenv("PATH") ?: "").split(':').any { dir -> runCatching { File(dir, "su").exists() }.getOrDefault(false) }
    }
}
