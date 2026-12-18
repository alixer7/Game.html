package com.aura.core.system

import com.aura.core.monitor.Source
import com.aura.core.system.monitor.ShellKernelReader
import com.aura.core.system.privileged.PrivilegedShell
import com.aura.core.system.privileged.ProcessRunner
import com.aura.core.system.privileged.RootShell
import com.aura.core.system.privileged.ShellResult
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import java.io.File
import kotlin.test.assertEquals
import kotlin.test.assertNull
import kotlin.test.assertTrue

/** Runs the real shell protocols against the host's /bin/sh. */
class ShellTest {
    @get:Rule val tmp = TemporaryFolder()

    /** A privileged shell stand-in that executes commands with the host shell. */
    private class HostShell : PrivilegedShell {
        val commands = mutableListOf<String>()
        override val source = Source.Shizuku
        override val uid = 2000
        override val alive = true
        override fun run(command: String, timeoutMs: Long): ShellResult {
            commands += command
            return ProcessRunner.run(arrayOf("sh", "-c", command), timeoutMs)
        }
    }

    @Test fun processRunnerCapturesBothStreamsAndExitCode() {
        val r = ProcessRunner.run(arrayOf("sh", "-c", "echo out; echo err 1>&2; exit 3"), 5_000)
        assertEquals(3, r.code)
        assertEquals("out\n", r.out)
        assertEquals("err\n", r.err)
    }

    @Test fun processRunnerTimesOut() {
        val r = ProcessRunner.run(arrayOf("sh", "-c", "sleep 5"), 200)
        assertEquals(ProcessRunner.TIMEOUT, r.code)
    }

    @Test fun batchedReadsReturnEachFileAndNullForMissingOnes() {
        val a = File(tmp.root, "a").apply { writeText("123\n") }
        val b = File(tmp.root, "b b").apply { writeText("x\ny") } // no trailing newline, space in name
        val missing = File(tmp.root, "nope").path
        val shell = HostShell()
        val reader = ShellKernelReader(shell)
        val r = reader.readMany(listOf(a.path, b.path, missing))
        assertEquals("123", r[a.path])
        assertEquals("x\ny", r[b.path])
        assertNull(r[missing])
        assertEquals(1, shell.commands.size, "one shell invocation for the batch")
        assertEquals(listOf("a", "b b"), reader.list(tmp.root.path)?.sorted())
    }

    @Test fun persistentSessionRunsSequentialCommands() {
        val s = RootShell(listOf("sh"), requireUid0 = false)
        assertTrue(s.open(5_000))
        try {
            assertEquals("hello", s.run("echo hello")!!.out)
            val r = s.run("echo bad 1>&2; false")!!
            assertEquals(1, r.code)
            assertEquals("bad", r.out)
            assertEquals("a\nb", s.run("printf 'a\\nb'")!!.out)
        } finally {
            s.close()
        }
    }
}
