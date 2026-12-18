package com.aura.core.system

import android.app.Application
import android.content.Intent
import android.provider.Settings
import androidx.test.core.app.ApplicationProvider
import com.aura.core.monitor.Source
import com.aura.core.system.apps.AppCatalog
import com.aura.core.system.privileged.PrivilegedShell
import com.aura.core.system.privileged.ShellResult
import com.aura.core.system.tasks.ControlOutcome
import com.aura.core.system.tasks.SystemScreen
import com.aura.core.system.tasks.TaskController
import com.aura.core.system.tasks.Via
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.test.TestScope
import kotlinx.coroutines.test.runTest
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.Shadows.shadowOf
import org.robolectric.annotation.Config
import kotlin.test.assertEquals
import kotlin.test.assertIs
import kotlin.test.assertTrue

@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36])
class TaskControllerTest {
    private val app = ApplicationProvider.getApplicationContext<Application>()

    private class FakeShell(private val responses: Map<String, ShellResult>) : PrivilegedShell {
        val commands = mutableListOf<String>()
        override val source = Source.Shizuku
        override val uid = 2000
        override val alive = true
        override fun run(command: String, timeoutMs: Long): ShellResult? {
            commands += command
            return responses.entries.firstOrNull { command.startsWith(it.key) }?.value ?: ShellResult(0, "", "")
        }
    }

    private val stackList = """
        RootTask id=12 bounds=[0,0][1440,3120] displayId=0 userId=0
         configuration={...}
          taskId=12: com.example.mail/com.example.mail.Main bounds=[0,0][1440,3120] userId=0 visible=true
        RootTask id=1 bounds=[0,0][1440,3120] displayId=0 userId=0
          taskId=3: com.aura.app/com.aura.app.MainActivity bounds=[0,0][1440,3120] userId=0 visible=false
    """.trimIndent()

    private fun controller(shell: PrivilegedShell?) =
        TaskController(app, AppCatalog(app, TestScope()), MutableStateFlow(shell), accessibilityOn = { false })

    @Test fun closeTaskRemovesTheAppsRootTaskThroughTheShell() = runTest {
        val shell = FakeShell(mapOf("am stack list" to ShellResult(0, stackList, "")))
        val r = controller(shell).closeTask("com.example.mail")
        assertEquals(ControlOutcome.Done(Via.Shizuku), r)
        assertEquals(listOf("am stack list", "am stack remove 12"), shell.commands)
    }

    @Test fun withoutShizukuForceStopOpensAppInfo() = runTest {
        val r = controller(null).forceStop("com.example.mail", confirmed = true)
        assertEquals(ControlOutcome.OpenedSystemScreen(SystemScreen.AppInfo), r)
        val started: Intent = shadowOf(app).nextStartedActivity
        assertEquals(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, started.action)
        assertEquals("package:com.example.mail", started.dataString)
    }

    @Test fun forceStopNeedsConfirmationAndIsRefusedForCriticalApps() = runTest {
        val shell = FakeShell(emptyMap())
        val c = controller(shell)
        assertIs<ControlOutcome.NeedsConfirmation>(c.forceStop("com.example.mail"))
        assertEquals(ControlOutcome.Done(Via.Shizuku), c.forceStop("com.example.mail", confirmed = true))
        assertTrue(shell.commands.single().startsWith("am force-stop --user 0 'com.example.mail'"))
        assertIs<ControlOutcome.Refused>(c.forceStop("com.android.systemui", confirmed = true))
        assertIs<ControlOutcome.Refused>(c.closeTask(app.packageName))
    }

    @Test fun closeTaskWithoutAnyMechanismAsksForShizuku() = runTest {
        val r = controller(null).closeTask("com.example.mail")
        assertIs<ControlOutcome.NeedsCapability>(r)
    }

    @Test fun minimizeBringsAurasHomeForward() {
        val r = controller(null).minimize()
        assertEquals(ControlOutcome.Done(Via.PublicApi), r)
        val started = shadowOf(app).nextStartedActivity
        assertTrue(started.hasCategory(Intent.CATEGORY_HOME))
        assertEquals(app.packageName, started.`package`)
    }
}
