package com.aura.core.system.monitor

import com.aura.core.monitor.BatchRead
import com.aura.core.monitor.KernelReader
import com.aura.core.monitor.Shell
import com.aura.core.monitor.Source
import com.aura.core.system.privileged.PrivilegedShell
import java.io.File
import java.io.FileInputStream

/**
 * Reads kernel files with Aura's own permissions. On current Android most of /proc is closed to
 * apps (SELinux), so this typically finds CPU frequencies and some thermal zones; whatever is
 * unreadable stays unavailable rather than being estimated.
 */
class DirectKernelReader : KernelReader {
    override val source = Source.Sysfs

    override fun read(path: String): String? = try {
        FileInputStream(path).use { String(it.readBytes(), Charsets.UTF_8) }.takeIf { it.isNotEmpty() }
    } catch (_: Exception) {
        null
    }

    override fun list(dir: String): List<String>? = try {
        File(dir).list()?.toList()
    } catch (_: Exception) {
        null
    }
}

/** Reads through a privileged shell, batching many files into one command. */
class ShellKernelReader(private val shell: PrivilegedShell) : KernelReader {
    override val source: Source get() = shell.source

    override fun read(path: String): String? = readMany(listOf(path))[path]

    override fun readMany(paths: List<String>): Map<String, String?> {
        if (paths.isEmpty()) return emptyMap()
        val out = paths.chunked(160).flatMap { chunk ->
            val r = shell.run(BatchRead.script(chunk), 8_000)?.out ?: return@flatMap chunk.map { it to null }
            BatchRead.parse(r, chunk).entries.map { it.key to it.value }
        }
        return out.toMap()
    }

    override fun list(dir: String): List<String>? =
        shell.run("ls -1 ${Shell.quote(dir)} 2>/dev/null", 4_000)?.takeIf { it.ok }?.out?.lines()?.filter { it.isNotBlank() }

    override fun exec(command: String): String? = shell.run(command, 10_000)?.takeIf { it.ok || it.out.isNotEmpty() }?.out
}
