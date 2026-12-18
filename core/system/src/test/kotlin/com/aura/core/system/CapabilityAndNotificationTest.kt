package com.aura.core.system

import android.Manifest
import android.app.Application
import android.app.Notification
import android.content.ComponentName
import android.os.Process
import android.service.notification.StatusBarNotification
import androidx.test.core.app.ApplicationProvider
import com.aura.core.assistant.exec.CapabilityState
import com.aura.core.system.capability.CapStatus
import com.aura.core.system.capability.Capability
import com.aura.core.system.capability.CapabilityRegistry
import com.aura.core.system.capability.GrantRoute
import com.aura.core.system.notify.NotificationHub
import com.aura.core.system.privileged.ShizukuManager
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.launch
import kotlinx.coroutines.test.UnconfinedTestDispatcher
import kotlinx.coroutines.test.runTest
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.Shadows.shadowOf
import org.robolectric.annotation.Config
import kotlin.test.assertEquals
import kotlin.test.assertIs
import kotlin.test.assertNotNull
import kotlin.test.assertTrue

@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36])
class CapabilityAndNotificationTest {
    private val app = ApplicationProvider.getApplicationContext<Application>()

    private fun registry() = CapabilityRegistry(
        app, ShizukuManager(app), rootEnabled = { false }, rootGranted = { false },
        accessibilityService = ComponentName(app, "com.aura.core.system.tasks.AuraAccessibilityService"),
        notificationListener = ComponentName(app, "com.aura.core.system.notify.AuraNotificationListener"),
    )

    @Test fun runtimePermissionsAreReportedTruthfully() {
        val r = registry()
        assertIs<CapStatus.Missing>(r.info(Capability.Contacts).status)
        assertEquals(CapabilityState.NeedsPermission, r.check("contacts.read"))
        shadowOf(app).grantPermissions(Manifest.permission.READ_CONTACTS)
        assertEquals(listOf(Manifest.permission.WRITE_CONTACTS), r.missingPermissions(Capability.Contacts))
        shadowOf(app).grantPermissions(Manifest.permission.WRITE_CONTACTS)
        r.refresh()
        assertEquals(CapStatus.Granted, r.info(Capability.Contacts).status)
        assertEquals(CapabilityState.Available, r.check("contacts.read"))
    }

    @Test fun settingsCapabilitiesPointToTheirSystemScreens() {
        val r = registry()
        val route = r.info(Capability.Overlay).route
        assertIs<GrantRoute.SystemSettings>(route)
        assertEquals("package:${app.packageName}", route.intent.dataString)
        val shizuku = r.info(Capability.Shizuku).status
        assertTrue(shizuku is CapStatus.Unavailable || shizuku is CapStatus.Missing)
        assertIs<GrantRoute.SystemSettings>(r.info(Capability.NotificationAccess).route).also { assertTrue(it.restrictedSettingHint) }
    }

    @Test fun notificationsArePublishedUpdatedAndRemoved() = runTest(UnconfinedTestDispatcher()) {
        val posted = mutableListOf<String>()
        val job = launch { NotificationHub.posted.collect { posted += it.title } }
        fun sbn(id: Int, title: String, text: String) = StatusBarNotification(
            "com.example.chat", "com.example.chat", id, null, 10123, 0, 0,
            Notification.Builder(app, "c").setContentTitle(title).setContentText(text).setSmallIcon(android.R.drawable.ic_dialog_info).build(),
            Process.myUserHandle(), 1_000L + id,
        )
        NotificationHub.replaceAll(emptyList())
        NotificationHub.posted(sbn(1, "Sara", "Are you coming?"))
        NotificationHub.posted(sbn(1, "Sara", "Are you coming? (2)"))
        NotificationHub.posted(sbn(2, "Omar", "Call me"))
        val items = NotificationHub.items.first()
        assertEquals(listOf("Omar", "Sara"), items.map { it.title })
        assertEquals("Are you coming? (2)", items.first { it.title == "Sara" }.text)
        assertEquals(listOf("Sara", "Omar"), posted, "an update is not announced again")
        NotificationHub.removed(items.first().key)
        assertNotNull(NotificationHub.items.value.singleOrNull())
        job.cancel()
    }
}
