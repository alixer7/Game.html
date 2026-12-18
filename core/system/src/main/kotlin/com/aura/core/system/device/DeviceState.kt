package com.aura.core.system.device

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.net.ConnectivityManager
import android.net.Network
import android.net.NetworkCapabilities
import android.os.BatteryManager
import android.os.PowerManager
import androidx.core.content.ContextCompat
import com.aura.core.assistant.device.NetworkKind
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

data class BatterySummary(val percent: Int?, val charging: Boolean, val temperatureC: Float?, val plugged: Boolean)

/**
 * Event-driven device conditions (no polling): screen state, battery saver, thermal status,
 * battery level and the active network. Each value updates from a system callback.
 */
class DeviceState(context: Context) {
    private val app = context.applicationContext
    private val pm = app.getSystemService(PowerManager::class.java)
    private val cm = app.getSystemService(ConnectivityManager::class.java)

    private val _screenOn = MutableStateFlow(pm.isInteractive)
    val screenOn: StateFlow<Boolean> = _screenOn.asStateFlow()
    private val _powerSave = MutableStateFlow(pm.isPowerSaveMode)
    val powerSave: StateFlow<Boolean> = _powerSave.asStateFlow()
    private val _thermal = MutableStateFlow(runCatching { pm.currentThermalStatus }.getOrDefault(PowerManager.THERMAL_STATUS_NONE))
    /** PowerManager.THERMAL_STATUS_* (0 none … 6 shutdown). */
    val thermalStatus: StateFlow<Int> = _thermal.asStateFlow()
    private val _battery = MutableStateFlow<BatterySummary?>(null)
    val battery: StateFlow<BatterySummary?> = _battery.asStateFlow()
    private val _network = MutableStateFlow(NetworkKind.None)
    val network: StateFlow<NetworkKind> = _network.asStateFlow()

    private var started = false

    private val receiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) {
            when (intent.action) {
                Intent.ACTION_SCREEN_ON -> _screenOn.value = true
                Intent.ACTION_SCREEN_OFF -> _screenOn.value = false
                PowerManager.ACTION_POWER_SAVE_MODE_CHANGED -> _powerSave.value = pm.isPowerSaveMode
                Intent.ACTION_BATTERY_CHANGED -> _battery.value = summarize(intent)
            }
        }
    }

    private val thermalListener = PowerManager.OnThermalStatusChangedListener { _thermal.value = it }

    private val networkCallback = object : ConnectivityManager.NetworkCallback() {
        override fun onCapabilitiesChanged(network: Network, caps: NetworkCapabilities) {
            _network.value = kind(caps)
        }
        override fun onLost(network: Network) {
            _network.value = NetworkKind.None
        }
    }

    fun start() {
        if (started) return
        started = true
        val filter = IntentFilter().apply {
            addAction(Intent.ACTION_SCREEN_ON)
            addAction(Intent.ACTION_SCREEN_OFF)
            addAction(PowerManager.ACTION_POWER_SAVE_MODE_CHANGED)
            addAction(Intent.ACTION_BATTERY_CHANGED)
        }
        ContextCompat.registerReceiver(app, receiver, filter, ContextCompat.RECEIVER_NOT_EXPORTED)
        runCatching { pm.addThermalStatusListener(ContextCompat.getMainExecutor(app), thermalListener) }
        runCatching { cm.registerDefaultNetworkCallback(networkCallback) }
        cm.activeNetwork?.let { cm.getNetworkCapabilities(it) }?.let { _network.value = kind(it) }
    }

    fun stop() {
        if (!started) return
        started = false
        runCatching { app.unregisterReceiver(receiver) }
        runCatching { pm.removeThermalStatusListener(thermalListener) }
        runCatching { cm.unregisterNetworkCallback(networkCallback) }
    }

    private fun summarize(i: Intent): BatterySummary {
        val level = i.getIntExtra(BatteryManager.EXTRA_LEVEL, -1)
        val scale = i.getIntExtra(BatteryManager.EXTRA_SCALE, -1)
        val status = i.getIntExtra(BatteryManager.EXTRA_STATUS, -1)
        val temp = i.getIntExtra(BatteryManager.EXTRA_TEMPERATURE, Int.MIN_VALUE)
        return BatterySummary(
            percent = if (level >= 0 && scale > 0) level * 100 / scale else null,
            charging = status == BatteryManager.BATTERY_STATUS_CHARGING || status == BatteryManager.BATTERY_STATUS_FULL,
            temperatureC = if (temp != Int.MIN_VALUE) temp / 10f else null,
            plugged = i.getIntExtra(BatteryManager.EXTRA_PLUGGED, 0) != 0,
        )
    }

    private fun kind(c: NetworkCapabilities): NetworkKind = when {
        c.hasTransport(NetworkCapabilities.TRANSPORT_VPN) -> NetworkKind.Vpn
        c.hasTransport(NetworkCapabilities.TRANSPORT_WIFI) -> NetworkKind.Wifi
        c.hasTransport(NetworkCapabilities.TRANSPORT_CELLULAR) -> NetworkKind.Cellular
        c.hasTransport(NetworkCapabilities.TRANSPORT_ETHERNET) -> NetworkKind.Ethernet
        else -> NetworkKind.Other
    }
}
