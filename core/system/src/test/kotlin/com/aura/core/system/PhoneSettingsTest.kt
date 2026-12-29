package com.aura.core.system

import android.app.AppOpsManager
import android.app.Application
import android.app.NotificationManager
import android.content.pm.PackageManager
import android.media.AudioManager
import android.net.wifi.WifiManager
import android.os.Process
import android.provider.Settings
import androidx.test.core.app.ApplicationProvider
import com.aura.core.assistant.nlu.DeviceSwitch
import com.aura.core.assistant.nlu.RingerMode
import com.aura.core.assistant.nlu.VolumeStream
import com.aura.core.monitor.Source
import com.aura.core.system.agent.ScreenControl
import com.aura.core.system.apps.AppCatalog
import com.aura.core.system.apps.AppOpener
import com.aura.core.system.apps.ForegroundWatcher
import com.aura.core.system.capability.Capability
import com.aura.core.system.device.PhoneSettings
import com.aura.core.system.device.PhoneSettings.SwitchResult
import com.aura.core.system.privileged.PrivilegedShell
import com.aura.core.system.privileged.ShellResult
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.runBlocking
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.Shadows.shadowOf
import org.robolectric.annotation.Config
import org.robolectric.annotation.Implementation
import org.robolectric.annotation.Implements
import org.robolectric.shadows.ShadowAudioManager
import kotlin.test.assertEquals
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue

/** Levels and switches: what is reported is what the phone reads back. */
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36])
class PhoneSettingsTest {
    private val app = ApplicationProvider.getApplicationContext<Application>()
    private val audio = app.getSystemService(AudioManager::class.java)
    private val shell = MutableStateFlow<PrivilegedShell?>(null)
    private val settings = PhoneSettings(
        app, shell, ScreenControl(app) { emptyList() },
        AppOpener(app, AppCatalog(app, CoroutineScope(Dispatchers.Unconfined)), ForegroundWatcher(app)),
    ) { true }

    private fun mayWrite(yes: Boolean) = shadowOf(app.getSystemService(AppOpsManager::class.java)).setMode(
        AppOpsManager.OPSTR_WRITE_SETTINGS, Process.myUid(), app.packageName, if (yes) AppOpsManager.MODE_ALLOWED else AppOpsManager.MODE_IGNORED,
    )

    @Before fun phone() {
        shadowOf(audio).setStreamMaxVolume(15)
        shadowOf(app.getSystemService(NotificationManager::class.java)).setNotificationPolicyAccessGranted(true)
        shadowOf(app.packageManager).setSystemFeature(PackageManager.FEATURE_WIFI, true)
    }

    @Test fun volumeGoesToALevelOrMovesAtLeastANotchAndBack() = runBlocking {
        audio.setStreamVolume(AudioManager.STREAM_MUSIC, 6, 0)
        val half = assertNotNull(settings.setVolume(VolumeStream.Media, 50))
        assertEquals(8, audio.getStreamVolume(AudioManager.STREAM_MUSIC))
        assertEquals(53, half.value, "what was reached, not what was asked for")
        settings.setVolume(VolumeStream.Media, null, change = 2)
        assertEquals(9, audio.getStreamVolume(AudioManager.STREAM_MUSIC), "a small step still moves it")
        settings.setVolume(VolumeStream.Media, 1)
        assertEquals(1, audio.getStreamVolume(AudioManager.STREAM_MUSIC), "one percent is not silence")
        assertEquals(100, settings.setVolume(VolumeStream.Media, null, change = 500)?.value)
        assertTrue(half.undo())
        assertEquals(6, audio.getStreamVolume(AudioManager.STREAM_MUSIC))
    }

    @Test fun theRingerIsChangedAndPutBack() = runBlocking {
        audio.ringerMode = AudioManager.RINGER_MODE_NORMAL
        val r = assertNotNull(settings.setRinger(RingerMode.Vibrate))
        assertEquals(RingerMode.Vibrate, r.value)
        assertEquals(AudioManager.RINGER_MODE_VIBRATE, audio.ringerMode)
        assertTrue(r.undo())
        assertEquals(AudioManager.RINGER_MODE_NORMAL, audio.ringerMode)
    }

    /** Android lets only apps with Do Not Disturb access silence the phone. */
    @Implements(AudioManager::class)
    class GuardedAudio : ShadowAudioManager() {
        @Implementation override fun setRingerMode(mode: Int) {
            if (mode == AudioManager.RINGER_MODE_SILENT) throw SecurityException("Not allowed to change Do Not Disturb state")
            super.setRingerMode(mode)
        }
    }

    @Config(shadows = [GuardedAudio::class])
    @Test fun silenceAndroidRefusesIsNotClaimed() {
        audio.ringerMode = AudioManager.RINGER_MODE_NORMAL
        assertNull(settings.setRinger(RingerMode.Silent))
        assertEquals(RingerMode.Vibrate, settings.setRinger(RingerMode.Vibrate)?.value)
    }

    @Test fun brightnessAndTimeoutNeedTheUsersPermission() = runBlocking {
        mayWrite(false)
        assertNull(settings.setBrightness(70))
        assertNull(settings.setScreenTimeout(120))
        assertEquals(SwitchResult.Needs(Capability.WriteSettings), settings.switch(DeviceSwitch.AutoRotate, on = true))

        mayWrite(true)
        val cr = app.contentResolver
        Settings.System.putInt(cr, Settings.System.SCREEN_BRIGHTNESS, 51)
        Settings.System.putInt(cr, Settings.System.SCREEN_BRIGHTNESS_MODE, Settings.System.SCREEN_BRIGHTNESS_MODE_AUTOMATIC)
        val b = assertNotNull(settings.setBrightness(null, change = 30))
        assertEquals(PhoneSettings.Brightness(50, autoTurnedOff = true), b.value)
        assertEquals(1, settings.setBrightness(0)?.value?.percent, "never quite dark")
        assertTrue(b.undo())
        assertEquals(20, settings.brightness())
        assertEquals(Settings.System.SCREEN_BRIGHTNESS_MODE_AUTOMATIC, Settings.System.getInt(cr, Settings.System.SCREEN_BRIGHTNESS_MODE))

        Settings.System.putInt(cr, Settings.System.SCREEN_OFF_TIMEOUT, 30_000)
        val t = assertNotNull(settings.setScreenTimeout(120))
        assertEquals(120, t.value)
        assertTrue(t.undo())
        assertEquals(30_000, Settings.System.getInt(cr, Settings.System.SCREEN_OFF_TIMEOUT))

        assertEquals(SwitchResult.Done(changed = true), settings.switch(DeviceSwitch.AutoRotate, on = true))
        assertEquals(SwitchResult.Done(changed = false), settings.switch(DeviceSwitch.AutoRotate, on = true))
    }

    @Suppress("DEPRECATION")
    @Test fun aSwitchThatMovesWithShizukuIsDoneAndOneThatDoesNotIsOpened() = runBlocking {
        val wifi = app.getSystemService(WifiManager::class.java)
        wifi.isWifiEnabled = true
        val ran = ArrayList<String>()
        var works = true
        shell.value = object : PrivilegedShell {
            override val source = Source.Shizuku
            override val uid = 2000
            override val alive = true
            override fun run(command: String, timeoutMs: Long): ShellResult {
                ran += command
                if (works) wifi.isWifiEnabled = command.endsWith("enable")
                return ShellResult(0, "", "")
            }
        }
        assertEquals(SwitchResult.Done(changed = true), settings.switch(DeviceSwitch.Wifi, on = false))
        assertEquals(listOf("svc wifi disable"), ran)
        assertEquals(false, settings.state(DeviceSwitch.Wifi))

        // The command says it went well, but the phone did not follow: the user gets the panel.
        works = false
        assertEquals(SwitchResult.Opened, settings.switch(DeviceSwitch.Wifi, on = true))
        assertEquals(Settings.Panel.ACTION_WIFI, shadowOf(app).nextStartedActivity.action)
    }

    @Test fun withoutSpecialAccessTheSwitchIsShownToTheUser() = runBlocking {
        Settings.Global.putInt(app.contentResolver, Settings.Global.AIRPLANE_MODE_ON, 0)
        assertEquals(SwitchResult.Opened, settings.switch(DeviceSwitch.AirplaneMode, on = true))
        assertEquals(Settings.ACTION_AIRPLANE_MODE_SETTINGS, shadowOf(app).nextStartedActivity.action)
        assertEquals(SwitchResult.Missing, settings.switch(DeviceSwitch.Nfc, on = true))
    }
}
