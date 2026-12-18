package com.aura.core.system.privileged

import android.content.ComponentName
import android.content.Context
import android.content.ServiceConnection
import android.content.pm.PackageManager
import android.os.IBinder
import android.util.Log
import com.aura.core.monitor.Source
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import rikka.shizuku.Shizuku

/**
 * Optional Shizuku integration. Shizuku (or Sui on rooted devices) lets Aura run shell commands as
 * the ADB shell user after the user grants permission in Shizuku's own prompt. Nothing here works or
 * is attempted unless Shizuku is installed and running.
 */
class ShizukuManager(private val context: Context) {
    sealed interface Status {
        /** Shizuku's app is not installed (and no Sui binder arrived). */
        data object NotInstalled : Status
        /** Installed but its service is not running (it must be started after each reboot). */
        data object NotRunning : Status
        data class PermissionRequired(val canAsk: Boolean) : Status
        data class Unsupported(val version: Int) : Status
        data class Ready(val uid: Int, val version: Int, val serviceBound: Boolean) : Status
    }

    private val _status = MutableStateFlow<Status>(Status.NotRunning)
    val status: StateFlow<Status> = _status.asStateFlow()
    private val _shell = MutableStateFlow<PrivilegedShell?>(null)
    /** Bound shell service while Shizuku is ready and permission is granted. */
    val shell: StateFlow<PrivilegedShell?> = _shell.asStateFlow()
    private var started = false
    private var bound = false

    private val binderReceived = Shizuku.OnBinderReceivedListener { refresh() }
    private val binderDead = Shizuku.OnBinderDeadListener { _shell.value = null; bound = false; refresh() }
    private val permissionResult = Shizuku.OnRequestPermissionResultListener { code, _ -> if (code == REQUEST_CODE) refresh() }

    private val args by lazy {
        Shizuku.UserServiceArgs(ComponentName(context.packageName, AuraShellService::class.java.name))
            .daemon(false)
            .processNameSuffix("shell")
            .debuggable(false)
            .version(SERVICE_VERSION)
            .tag("aura-shell")
    }

    private val connection = object : ServiceConnection {
        override fun onServiceConnected(name: ComponentName?, binder: IBinder?) {
            val iface = binder?.takeIf { it.pingBinder() }?.let { IAuraShell.Stub.asInterface(it) } ?: return
            val uid = runCatching { iface.uid() }.getOrDefault(-1)
            _shell.value = ShizukuShell(iface, uid)
            refresh()
        }

        override fun onServiceDisconnected(name: ComponentName?) {
            _shell.value = null
            bound = false
            refresh()
        }
    }

    fun start() {
        if (started) return
        started = true
        Shizuku.addBinderReceivedListenerSticky(binderReceived)
        Shizuku.addBinderDeadListener(binderDead)
        Shizuku.addRequestPermissionResultListener(permissionResult)
        refresh()
    }

    fun stop() {
        if (!started) return
        started = false
        Shizuku.removeBinderReceivedListener(binderReceived)
        Shizuku.removeBinderDeadListener(binderDead)
        Shizuku.removeRequestPermissionResultListener(permissionResult)
        unbind()
    }

    fun refresh() {
        val status = computeStatus()
        _status.value = status
        if (status is Status.Ready && !bound) bind()
        if (status !is Status.Ready && bound) unbind()
    }

    private fun computeStatus(): Status {
        val alive = runCatching { Shizuku.pingBinder() }.getOrDefault(false)
        if (!alive) return if (isInstalled()) Status.NotRunning else Status.NotInstalled
        if (runCatching { Shizuku.isPreV11() }.getOrDefault(true)) return Status.Unsupported(runCatching { Shizuku.getVersion() }.getOrDefault(0))
        val version = runCatching { Shizuku.getVersion() }.getOrDefault(0)
        if (version < MIN_VERSION) return Status.Unsupported(version)
        val granted = runCatching { Shizuku.checkSelfPermission() == PackageManager.PERMISSION_GRANTED }.getOrDefault(false)
        if (!granted) return Status.PermissionRequired(canAsk = !runCatching { Shizuku.shouldShowRequestPermissionRationale() }.getOrDefault(false))
        return Status.Ready(runCatching { Shizuku.getUid() }.getOrDefault(-1), version, _shell.value != null)
    }

    /** Shows Shizuku's permission prompt. Returns false when the prompt can't be shown. */
    fun requestPermission(): Boolean {
        val s = _status.value
        if (s !is Status.PermissionRequired || !s.canAsk) return false
        return runCatching { Shizuku.requestPermission(REQUEST_CODE); true }.getOrDefault(false)
    }

    private fun isInstalled(): Boolean = runCatching {
        context.packageManager.getPackageInfo(SHIZUKU_PACKAGE, 0); true
    }.getOrDefault(false)

    private fun bind() {
        bound = runCatching { Shizuku.bindUserService(args, connection); true }
            .onFailure { Log.w(TAG, "bindUserService failed", it) }
            .getOrDefault(false)
    }

    private fun unbind() {
        if (!bound) return
        runCatching { Shizuku.unbindUserService(args, connection, true) }
        bound = false
        _shell.value = null
    }

    private class ShizukuShell(private val iface: IAuraShell, override val uid: Int) : PrivilegedShell {
        override val source: Source get() = if (uid == 0) Source.Root else Source.Shizuku
        override val alive: Boolean get() = iface.asBinder().pingBinder()
        override fun run(command: String, timeoutMs: Long): ShellResult? = runCatching {
            val b = iface.run(command, timeoutMs)
            ShellResult(b.getInt("code", -1), b.getString("out").orEmpty(), b.getString("err").orEmpty())
        }.getOrNull()
    }

    companion object {
        const val SHIZUKU_PACKAGE = "moe.shizuku.privileged.api"
        private const val REQUEST_CODE = 4711
        private const val SERVICE_VERSION = 1
        private const val MIN_VERSION = 11
        private const val TAG = "AuraShizuku"
    }
}
