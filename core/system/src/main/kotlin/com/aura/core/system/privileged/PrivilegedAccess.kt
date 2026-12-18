package com.aura.core.system.privileged

import android.content.Context
import com.aura.core.model.config.PrivilegedPrefs
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

/** Chooses the privileged shell to use: Shizuku when ready, otherwise root if the user turned it on. */
class PrivilegedAccess(context: Context, private val scope: CoroutineScope, private val prefs: StateFlow<PrivilegedPrefs>) {
    val shizuku = ShizukuManager(context)
    private val root = RootShell()
    private val _rootShell = MutableStateFlow<PrivilegedShell?>(null)
    val rootGranted: Boolean get() = _rootShell.value?.alive == true

    val shell: StateFlow<PrivilegedShell?> = combine(shizuku.shell, _rootShell, prefs) { s, r, p ->
        when {
            p.useShizuku && s != null -> s
            p.useRoot && r != null -> r
            else -> null
        }
    }.stateIn(scope, SharingStarted.Eagerly, null)

    fun start() {
        shizuku.start()
        scope.launch {
            prefs.collect { p -> if (p.useRoot && _rootShell.value == null) openRoot() else if (!p.useRoot) closeRoot() }
        }
    }

    /** Opens the root session (shows the root manager's prompt). */
    suspend fun openRoot(): Boolean = withContext(Dispatchers.IO) {
        val ok = root.open()
        _rootShell.value = if (ok) root else null
        ok
    }

    fun closeRoot() {
        root.close()
        _rootShell.value = null
    }

    val rootSession: StateFlow<PrivilegedShell?> get() = _rootShell.asStateFlow()
}
