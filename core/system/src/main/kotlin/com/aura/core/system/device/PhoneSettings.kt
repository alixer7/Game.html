package com.aura.core.system.device

import android.annotation.SuppressLint
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.PackageManager
import android.location.LocationManager
import android.media.AudioManager
import android.net.wifi.WifiManager
import android.nfc.NfcAdapter
import android.os.PowerManager
import android.provider.Settings
import android.telephony.TelephonyManager
import com.aura.core.assistant.agent.ScreenDriver
import com.aura.core.assistant.nlu.DeviceSwitch
import com.aura.core.assistant.nlu.RingerMode
import com.aura.core.assistant.nlu.VolumeStream
import com.aura.core.system.agent.ScreenControl
import com.aura.core.system.apps.AppOpener
import com.aura.core.system.capability.Capability
import com.aura.core.system.privileged.PrivilegedShell
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.withContext
import kotlin.math.roundToInt
import kotlin.math.sign

/** A change that was made: what the phone reads back now, and how to put it as it was. */
class Changed<out T>(val value: T, val undo: suspend () -> Boolean)

/**
 * The phone's levels and on/off settings: volume, ringer, brightness, screen timeout, and the
 * switches Android keeps apps from flipping (Wi-Fi, Bluetooth, airplane mode…).
 *
 * Those switches are changed the strongest way the user has set up: a shell command through Shizuku
 * or root; else by flipping the switch on its settings screen through the accessibility service;
 * else the screen is opened for the user to do it. [switch] reads the setting back before it calls
 * it done, so Luma never claims a switch that did not move.
 */
class PhoneSettings(
    context: Context,
    private val shell: StateFlow<PrivilegedShell?>,
    private val screen: ScreenControl,
    private val opener: AppOpener,
    /** Whether the user lets Luma operate other apps' screens, Android's settings among them. */
    private val mayTap: () -> Boolean,
) {
    private val app = context.applicationContext
    private val audio = app.getSystemService(AudioManager::class.java)
    private val resolver get() = app.contentResolver

    // ---- Sound -------------------------------------------------------------------------------- //

    private fun stream(s: VolumeStream) = when (s) {
        VolumeStream.Media -> AudioManager.STREAM_MUSIC
        VolumeStream.Ring -> AudioManager.STREAM_RING
        VolumeStream.Notification -> AudioManager.STREAM_NOTIFICATION
        VolumeStream.Alarm -> AudioManager.STREAM_ALARM
    }

    /** The level of [s] now, in percent. */
    fun volume(s: VolumeStream): Int = stream(s).let { (audio.getStreamVolume(it) * 100f / audio.getStreamMaxVolume(it).coerceAtLeast(1)).roundToInt() }

    /**
     * Sets [s] to [percent], or moves it by [change] points and at least one notch, showing the
     * volume slider. Null when Android wants Do Not Disturb access for it: silencing the ringer
     * counts as that.
     */
    fun setVolume(s: VolumeStream, percent: Int?, change: Int = 0): Changed<Int>? {
        val stream = stream(s)
        val max = audio.getStreamMaxVolume(stream).coerceAtLeast(1)
        val before = audio.getStreamVolume(stream)
        val level = if (percent != null) (percent * max / 100f).roundToInt().coerceAtLeast(if (percent > 0) 1 else 0)
        else (before + change * max / 100f).roundToInt().let { if (it == before) before + change.sign else it }
        return try {
            audio.setStreamVolume(stream, level.coerceIn(audio.getStreamMinVolume(stream), max), AudioManager.FLAG_SHOW_UI)
            Changed(volume(s)) { runCatching { audio.setStreamVolume(stream, before, 0) }.isSuccess }
        } catch (_: SecurityException) {
            null
        }
    }

    /** Null when Android wants Do Not Disturb access for it. */
    fun setRinger(mode: RingerMode): Changed<RingerMode>? {
        val before = audio.ringerMode
        return try {
            audio.ringerMode = when (mode) {
                RingerMode.Normal -> AudioManager.RINGER_MODE_NORMAL
                RingerMode.Vibrate -> AudioManager.RINGER_MODE_VIBRATE
                RingerMode.Silent -> AudioManager.RINGER_MODE_SILENT
            }
            val now = when (audio.ringerMode) {
                AudioManager.RINGER_MODE_SILENT -> RingerMode.Silent
                AudioManager.RINGER_MODE_VIBRATE -> RingerMode.Vibrate
                else -> RingerMode.Normal
            }
            Changed(now) { runCatching { audio.ringerMode = before }.isSuccess }
        } catch (_: SecurityException) {
            null
        }
    }

    // ---- The screen --------------------------------------------------------------------------- //

    data class Brightness(val percent: Int, val autoTurnedOff: Boolean)

    fun brightness(): Int? = runCatching { (Settings.System.getInt(resolver, Settings.System.SCREEN_BRIGHTNESS) * 100f / MAX_BRIGHTNESS).roundToInt().coerceIn(0, 100) }.getOrNull()

    /** To [percent], or by [change] points. Turns adaptive brightness off, which would undo it. Null without "Modify system settings". */
    fun setBrightness(percent: Int?, change: Int = 0): Changed<Brightness>? {
        if (!Settings.System.canWrite(app)) return null
        val mode = Settings.System.getInt(resolver, Settings.System.SCREEN_BRIGHTNESS_MODE, Settings.System.SCREEN_BRIGHTNESS_MODE_MANUAL)
        val before = Settings.System.getInt(resolver, Settings.System.SCREEN_BRIGHTNESS, MAX_BRIGHTNESS / 2)
        // Never quite dark: the user has to see the screen to turn it up again.
        val target = (percent ?: ((brightness() ?: 50) + change)).coerceIn(1, 100)
        Settings.System.putInt(resolver, Settings.System.SCREEN_BRIGHTNESS_MODE, Settings.System.SCREEN_BRIGHTNESS_MODE_MANUAL)
        Settings.System.putInt(resolver, Settings.System.SCREEN_BRIGHTNESS, (target * MAX_BRIGHTNESS / 100f).roundToInt().coerceIn(1, MAX_BRIGHTNESS))
        return Changed(Brightness(brightness() ?: target, mode == Settings.System.SCREEN_BRIGHTNESS_MODE_AUTOMATIC)) {
            Settings.System.putInt(resolver, Settings.System.SCREEN_BRIGHTNESS, before) and
                Settings.System.putInt(resolver, Settings.System.SCREEN_BRIGHTNESS_MODE, mode)
        }
    }

    /** Null without "Modify system settings". */
    fun setScreenTimeout(seconds: Int): Changed<Int>? {
        if (!Settings.System.canWrite(app)) return null
        val before = Settings.System.getInt(resolver, Settings.System.SCREEN_OFF_TIMEOUT, 30_000)
        Settings.System.putInt(resolver, Settings.System.SCREEN_OFF_TIMEOUT, seconds * 1000)
        return Changed(Settings.System.getInt(resolver, Settings.System.SCREEN_OFF_TIMEOUT, before) / 1000) {
            Settings.System.putInt(resolver, Settings.System.SCREEN_OFF_TIMEOUT, before)
        }
    }

    // ---- Switches ------------------------------------------------------------------------------ //

    sealed interface SwitchResult {
        /** The setting reads as asked; [changed] is false when it did already. */
        data class Done(val changed: Boolean) : SwitchResult
        /** Its settings screen is in front for the user to flip it there. */
        data object Opened : SwitchResult
        data class Needs(val capability: Capability) : SwitchResult
        /** This phone doesn't have it. */
        data object Missing : SwitchResult
        data object Failed : SwitchResult
    }

    /** Whether [s] is on, as Android reports it; null when it doesn't say. */
    @SuppressLint("MissingPermission")
    fun state(s: DeviceSwitch): Boolean? = runCatching {
        when (s) {
            DeviceSwitch.Wifi -> app.getSystemService(WifiManager::class.java)?.isWifiEnabled
            DeviceSwitch.Bluetooth -> Settings.Global.getInt(resolver, Settings.Global.BLUETOOTH_ON) != 0
            DeviceSwitch.MobileData -> app.getSystemService(TelephonyManager::class.java)?.isDataEnabled
            DeviceSwitch.AirplaneMode -> Settings.Global.getInt(resolver, Settings.Global.AIRPLANE_MODE_ON, 0) != 0
            DeviceSwitch.Location -> app.getSystemService(LocationManager::class.java)?.isLocationEnabled
            DeviceSwitch.AutoRotate -> Settings.System.getInt(resolver, Settings.System.ACCELEROMETER_ROTATION, 0) != 0
            DeviceSwitch.BatterySaver -> app.getSystemService(PowerManager::class.java)?.isPowerSaveMode
            // No public API tells; some Android versions keep the last announcement of it.
            DeviceSwitch.Hotspot -> app.registerReceiver(null, IntentFilter(AP_STATE_CHANGED), Context.RECEIVER_EXPORTED)
                ?.getIntExtra("wifi_state", -1)?.takeIf { it in 10..14 }?.let { it == AP_ENABLED }
            DeviceSwitch.Nfc -> NfcAdapter.getDefaultAdapter(app)?.isEnabled
        }
    }.getOrNull()

    private fun has(s: DeviceSwitch): Boolean = when (s) {
        DeviceSwitch.Wifi -> PackageManager.FEATURE_WIFI
        DeviceSwitch.Bluetooth -> PackageManager.FEATURE_BLUETOOTH
        DeviceSwitch.MobileData -> PackageManager.FEATURE_TELEPHONY
        DeviceSwitch.Nfc -> PackageManager.FEATURE_NFC
        else -> null
    }?.let(app.packageManager::hasSystemFeature) ?: true

    suspend fun switch(s: DeviceSwitch, on: Boolean): SwitchResult {
        if (!has(s)) return SwitchResult.Missing
        if (state(s) == on) return SwitchResult.Done(changed = false)
        if (s == DeviceSwitch.AutoRotate) {
            if (!Settings.System.canWrite(app)) return SwitchResult.Needs(Capability.WriteSettings)
            Settings.System.putInt(resolver, Settings.System.ACCELEROMETER_ROTATION, if (on) 1 else 0)
            return if (state(s) == on) SwitchResult.Done(changed = true) else SwitchResult.Failed
        }
        shell.value?.let { sh ->
            for (command in commands(s, on)) {
                val r = withContext(Dispatchers.IO) { runCatching { sh.run(command, 8_000) }.getOrNull() }
                if (r?.ok == true && settles(s, on)) return SwitchResult.Done(changed = true)
            }
        }
        if (mayTap() && screen.available && flip(s, on)) return SwitchResult.Done(changed = true)
        for (i in userScreens(s)) when (opener.start(i, s.name)) {
            AppOpener.Outcome.Failed -> continue
            else -> return SwitchResult.Opened
        }
        return SwitchResult.Failed
    }

    private suspend fun settles(s: DeviceSwitch, on: Boolean, timeoutMs: Long = 5_000): Boolean {
        val until = System.currentTimeMillis() + timeoutMs
        while (state(s) != on) {
            if (System.currentTimeMillis() >= until) return false
            delay(250)
        }
        return true
    }

    /** Commands the ADB shell user may run; each is Android's own tool for the setting. */
    private fun commands(s: DeviceSwitch, on: Boolean): List<String> {
        val enable = if (on) "enable" else "disable"
        return when (s) {
            DeviceSwitch.Wifi -> listOf("svc wifi $enable")
            DeviceSwitch.Bluetooth -> listOf("svc bluetooth $enable")
            DeviceSwitch.MobileData -> listOf("svc data $enable")
            DeviceSwitch.AirplaneMode -> listOf("cmd connectivity airplane-mode $enable")
            DeviceSwitch.Location -> listOf("cmd location set-location-enabled $on", "settings put secure location_mode ${if (on) 3 else 0}")
            DeviceSwitch.BatterySaver -> listOf("cmd power set-mode ${if (on) 1 else 0}")
            DeviceSwitch.Nfc -> listOf("svc nfc $enable")
            DeviceSwitch.Hotspot, DeviceSwitch.AutoRotate -> emptyList()
        }
    }

    /**
     * Flips the switch on its settings screen the way the user would, then checks that the setting
     * followed and leaves the screen again. The screen stays open when it did not work.
     */
    private suspend fun flip(s: DeviceSwitch, on: Boolean): Boolean {
        for (i in switchScreens(s)) {
            if (opener.start(i, s.name) == AppOpener.Outcome.Failed) continue
            val e = screen.findSwitch(NAMES.getValue(s)) ?: continue
            if (screen.isOn(e) == on) continue
            if (screen.tap(e) !is ScreenDriver.Outcome.Done) continue
            delay(SWITCH_MS)
            val done = if (state(s) == null) screen.isOn(e) == on else settles(s, on)
            if (done) {
                screen.back()
                return true
            }
            // It moved but the setting did not follow, so it was a switch for something else.
            if (state(s) != null && screen.isOn(e) == on) screen.tap(e)
            return false
        }
        return false
    }

    /** Full settings screens that show the switch; panels are drawn by the system and can't be operated. */
    private fun switchScreens(s: DeviceSwitch): List<Intent> = when (s) {
        DeviceSwitch.Wifi -> listOf(Settings.ACTION_WIFI_SETTINGS)
        DeviceSwitch.Bluetooth -> listOf(Settings.ACTION_BLUETOOTH_SETTINGS)
        DeviceSwitch.MobileData -> listOf(Settings.ACTION_DATA_USAGE_SETTINGS, Settings.ACTION_NETWORK_OPERATOR_SETTINGS)
        DeviceSwitch.AirplaneMode -> listOf(Settings.ACTION_AIRPLANE_MODE_SETTINGS, Settings.ACTION_WIRELESS_SETTINGS)
        DeviceSwitch.Location -> listOf(Settings.ACTION_LOCATION_SOURCE_SETTINGS)
        DeviceSwitch.BatterySaver -> listOf(Settings.ACTION_BATTERY_SAVER_SETTINGS)
        DeviceSwitch.Hotspot -> listOf(TETHER_SETTINGS, Settings.ACTION_WIRELESS_SETTINGS)
        DeviceSwitch.Nfc -> listOf(Settings.ACTION_NFC_SETTINGS)
        DeviceSwitch.AutoRotate -> listOf(Settings.ACTION_DISPLAY_SETTINGS)
    }.map(::Intent)

    /** Where the user flips it: a panel over the app they are in where Android has one. */
    private fun userScreens(s: DeviceSwitch): List<Intent> = when (s) {
        DeviceSwitch.Wifi -> listOf(Intent(Settings.Panel.ACTION_WIFI))
        DeviceSwitch.MobileData -> listOf(Intent(Settings.Panel.ACTION_INTERNET_CONNECTIVITY))
        DeviceSwitch.Nfc -> listOf(Intent(Settings.Panel.ACTION_NFC))
        else -> emptyList()
    } + switchScreens(s) + Intent(Settings.ACTION_SETTINGS)

    private companion object {
        const val MAX_BRIGHTNESS = 255
        /** A tapped switch takes this long to show it. */
        const val SWITCH_MS = 900L
        const val AP_STATE_CHANGED = "android.net.wifi.WIFI_AP_STATE_CHANGED"
        const val AP_ENABLED = 13
        const val TETHER_SETTINGS = "android.settings.TETHER_SETTINGS"

        /** What the settings app calls each of them, in normalised English and Arabic. */
        val NAMES = mapOf(
            DeviceSwitch.Wifi to Regex("wi-?\\s?fi|wlan|واي\\s?فاي"),
            DeviceSwitch.Bluetooth to Regex("bluetooth|بلوتوث"),
            DeviceSwitch.MobileData to Regex("(?:mobile|cellular) data(?! usage| limit)|بيانات (?:الجوال|الهاتف|المحمول|الجهاز المحمول|الموبايل)"),
            DeviceSwitch.AirplaneMode to Regex("(?:airplane|aeroplane|flight) mode|وضع (?:الطيران|الطايره)"),
            DeviceSwitch.Location to Regex("location(?! services| accuracy)|الموقع"),
            DeviceSwitch.BatterySaver to Regex("battery saver|power saving|موفر (?:البطاريه|الطاقه)|توفير (?:الطاقه|البطاريه|شحن البطاريه)"),
            DeviceSwitch.Hotspot to Regex("hotspot|نقطه (?:ال)?اتصال"),
            DeviceSwitch.Nfc to Regex("nfc"),
            DeviceSwitch.AutoRotate to Regex("auto-?\\s?rotate|تدوير"),
        )
    }
}
