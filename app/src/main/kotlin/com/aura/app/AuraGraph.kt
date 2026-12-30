package com.aura.app

import android.app.Application
import android.content.ComponentName
import com.aura.app.edge.EdgePanelManager
import com.aura.app.luma.FloatingLumaManager
import com.aura.app.luma.LumaEngine
import com.aura.core.data.AndroidKeystoreKeyProvider
import com.aura.core.data.ConfigStore
import com.aura.core.data.SecretStore
import com.aura.core.data.ThemeLibrary
import com.aura.core.model.config.AuraConfig
import com.aura.core.model.config.ProviderKind
import com.aura.core.system.apps.AppCatalog
import com.aura.core.system.apps.AppOpener
import com.aura.core.system.apps.ForegroundWatcher
import com.aura.core.system.capability.CapabilityRegistry
import com.aura.core.system.comms.CommsSystem
import com.aura.core.system.content.CalendarRepository
import com.aura.core.system.content.ContactsRepository
import com.aura.core.system.content.MediaRepository
import com.aura.core.system.device.DeviceState
import com.aura.core.system.monitor.AlertNotifier
import com.aura.core.system.monitor.MonitorRepository
import com.aura.core.system.notify.AuraNotificationListener
import com.aura.core.system.privileged.PrivilegedAccess
import com.aura.core.system.tasks.AuraAccessibilityService
import com.aura.core.system.tasks.SystemInsights
import com.aura.core.system.tasks.TaskController
import com.aura.core.system.tools.QuickTools
import com.aura.core.system.weather.WeatherService
import com.aura.core.widgets.host.AuraAppWidgetHost
import com.aura.feature.home.HomeController
import com.aura.feature.library.LibraryController
import com.aura.luma.llm.LocalBrain
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch
import java.io.File

/**
 * Aura's services, wired by hand: one instance of each for the whole process. Features receive
 * what they need through constructors or composition locals; none of them reaches into this
 * class.
 */
class AuraGraph(private val app: Application) {
    val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)

    val config = ConfigStore(File(app.filesDir, "config"), scope)
    val themes = ThemeLibrary(File(app.filesDir, "themes"))
    /** API keys and other secrets, sealed with a Keystore key that never leaves the device. */
    val secrets = SecretStore(File(app.filesDir, "secrets"), AndroidKeystoreKeyProvider())

    private fun <T> slice(pick: (AuraConfig) -> T): StateFlow<T> = config.state.map(pick).stateIn(scope, SharingStarted.Eagerly, pick(config.current))

    val device = DeviceState(app)
    val privileged = PrivilegedAccess(app, scope, slice { it.privileged })
    val catalog = AppCatalog(app, scope)
    val foregroundWatcher = ForegroundWatcher(app)
    /** Opens apps for Luma and checks they really came up. */
    val opener = AppOpener(app, catalog, foregroundWatcher)
    val capabilities = CapabilityRegistry(
        context = app,
        shizuku = privileged.shizuku,
        rootEnabled = { config.current.privileged.useRoot },
        rootGranted = { privileged.rootGranted },
        accessibilityService = ComponentName(app, AuraAccessibilityService::class.java),
        notificationListener = ComponentName(app, AuraNotificationListener::class.java),
    )
    val monitor = MonitorRepository(app, scope, device, privileged.shell, slice { it.taskManager }, slice { it.performance.profile })
    val tasks = TaskController(app, catalog, privileged.shell) { AuraAccessibilityService.connected.value }
    /** Usage history, boot receivers and network statistics for the Task Manager. */
    val insights = SystemInsights(app)
    private val alertNotifier = AlertNotifier(app)
    val tools = QuickTools(app, tasks)
    val weather = WeatherService(app)
    val contacts = ContactsRepository(app)
    val calendar = CalendarRepository(app)
    val media = MediaRepository(app)
    val appWidgetHost = AuraAppWidgetHost(app)

    /** The edge panel above other apps (accessibility overlay or app overlay). */
    val edge = EdgePanelManager(app, this, scope)

    val home = HomeController(config, appWidgetHost)
    val library = LibraryController(config)

    /** The language model Luma can run on this phone, and the models the user has added for it. */
    val brain = LocalBrain(app, scope, slice { it.luma.localModel }, ::chooseModel, tools = { luma.brainTools() })

    /** Luma: one conversation, character and voice for her page, the floating assistant and widgets. */
    val luma = LumaEngine(app, this)

    /** Luma floating above other apps (accessibility overlay or app overlay). */
    val floatingLuma = FloatingLumaManager(app, this, scope)

    /** The first model is added to be used; without any, Luma is left with her built-in commands. */
    private fun chooseModel(file: String?) = config.update { c ->
        val kind = c.luma.provider.kind
        val next = when {
            file == null && kind == ProviderKind.OnDevice -> ProviderKind.Local
            file != null && kind == ProviderKind.Local -> ProviderKind.OnDevice
            else -> kind
        }
        c.copy(luma = c.luma.copy(localModel = c.luma.localModel.copy(file = file), provider = c.luma.provider.copy(kind = next)))
    }

    private var started = false

    fun start() {
        if (started) return
        started = true
        scope.launch {
            config.load()
            themes.refresh()
            home.releaseOrphanedAppWidgets()
        }
        // The SMS/MMS senders and receivers read this synchronously, outside any screen.
        scope.launch {
            config.awaitLoaded()
            val comms = CommsSystem.get(app).settings
            config.state.map { it.comms.deliveryReports }.distinctUntilChanged().collect { comms.deliveryReports = it }
        }
        catalog.start()
        device.start()
        privileged.start()
        scope.launch {
            // Retention, sampling and alert limits come from the configuration.
            config.awaitLoaded()
            monitor.start()
        }
        scope.launch { monitor.alerts.collect { alertNotifier.handle(it) } }
        edge.start()
        scope.launch {
            config.awaitLoaded()
            luma.start()
        }
        floatingLuma.start()
    }

    private val _visible = MutableStateFlow(false)

    /** Whether any of Aura's screens is visible (the launcher, its apps or the tools panel). */
    val visible: StateFlow<Boolean> = _visible.asStateFlow()
    val inForeground: Boolean get() = _visible.value

    /** Aura (any of its screens) became visible. */
    fun onForeground() {
        _visible.value = true
        capabilities.refresh()
        tools.start()
        edge.onForeground()
        floatingLuma.onForeground()
    }

    /** Nothing of Aura is visible: stop listeners and write pending changes. */
    fun onBackground() {
        _visible.value = false
        tools.stop()
        monitor.setLauncherVisible(false)
        scope.launch { config.flush() }
    }

    fun trimMemory(level: Int) {
        if (level >= android.content.ComponentCallbacks2.TRIM_MEMORY_BACKGROUND) catalog.trimMemory()
    }
}
