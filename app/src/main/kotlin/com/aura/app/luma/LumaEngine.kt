package com.aura.app.luma

import android.app.Application
import android.app.Notification
import android.content.Context
import android.content.pm.ApplicationInfo
import android.os.PowerManager
import com.aura.app.AuraGraph
import com.aura.core.assistant.Assistant
import com.aura.core.assistant.plan.PlannerSettings
import com.aura.core.assistant.auth.ApprovalChannel
import com.aura.core.assistant.auth.AuthorizationLedger
import com.aura.core.assistant.claude.AnthropicTransport
import com.aura.core.assistant.claude.ClaudeProvider
import com.aura.core.assistant.device.DeviceSnapshot
import com.aura.core.assistant.device.ThermalLevel
import com.aura.core.assistant.exec.TaskRunner
import com.aura.core.assistant.nlu.IntentParser
import com.aura.core.assistant.plan.Planner
import com.aura.core.assistant.proactive.DeviceSignal
import com.aura.core.assistant.proactive.ProactivePolicy
import com.aura.core.assistant.provider.AssistantProvider
import com.aura.core.assistant.provider.ContextSharing
import com.aura.core.assistant.provider.SharedContext
import com.aura.core.assistant.provider.ToolSpec
import com.aura.core.assistant.text.Lang
import com.aura.core.data.SecretKeys
import com.aura.core.model.config.LumaPrefs
import com.aura.core.model.config.ProviderKind
import com.aura.core.system.agent.LumaNotebook
import com.aura.core.system.notify.NotificationHub
import com.aura.core.system.notify.NotificationItem
import com.aura.core.system.tasks.AuraAccessibilityService
import com.aura.luma.ui.LumaBrain
import com.aura.luma.ui.LumaPuppet
import com.aura.luma.ui.LumaSession
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.filterNotNull
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.lang.ref.WeakReference
import java.time.Clock
import java.time.ZonedDateTime
import java.time.format.DateTimeFormatter
import java.time.format.FormatStyle
import java.util.concurrent.ConcurrentHashMap

/** The app in front of the user, as far as Aura can tell. */
data class ForegroundApp(val packageName: String?, val fullscreen: Boolean, val isGame: Boolean)

/**
 * Luma for the whole process: one conversation, one character, one voice, shared by her page, the
 * floating assistant and the home-screen widget.
 *
 * The assistant runs on a background thread (the planner reads contacts and the media index); its
 * replies are moved to the main thread by the session. Proactive notices come from event-driven
 * sources (battery, thermal status, notifications, the foreground app) plus a light memory and
 * storage check every few minutes while the screen is on; nothing runs while it is off.
 */
class LumaEngine(private val app: Application, private val graph: AuraGraph) {
    private val clock: Clock = Clock.systemDefaultZone()
    private val power = app.getSystemService(PowerManager::class.java)
    private val work = CoroutineScope(SupervisorJob() + Dispatchers.IO)

    private fun prefs(): LumaPrefs = graph.config.current.luma

    val voice = AndroidSpeechOutput(app)
    val ears = AndroidSpeechInput(app)
    val puppet = LumaPuppet()
    val session = LumaSession(graph.scope, puppet, voice, ears, ::prefs)

    private var activityRef: WeakReference<Context>? = null

    /** The visible Aura activity: system screens Luma opens go on top of it. */
    fun attach(activity: Context?) {
        activityRef = activity?.let { WeakReference(it) }
    }

    private val phone = LumaPhone(app, graph, ::prefs, lang = { currentLang() }, activity = { activityRef?.get() })
    private val directory = phone.directory
    private val ledger = AuthorizationLedger(clock)
    private val planner = Planner(directory, clock) {
        val p = prefs()
        PlannerSettings(style = p.style, use24h = phone.use24h, temperatureWarnC = p.temperatureWarnC, weekend = phone.weekend())
    }
    private val assistant = Assistant(
        parser = IntentParser(),
        planner = planner,
        runner = TaskRunner(phone.handler, ledger, graph.capabilities),
        ledger = ledger,
        scope = work,
        clock = clock,
        prefs = ::prefs,
        providerFor = ::providerFor,
        contextFor = ::contextFor,
        agentHost = phone.host,
        appNames = { directory.apps().map { it.label } },
        weekend = phone::weekend,
        listener = session::onOutput,
    )
    private val policy = ProactivePolicy(clock, prefs())

    /** Whether the user has talked to Luma in this process (her language then follows theirs). */
    @Volatile private var conversed = false

    private val _foreground = MutableStateFlow(ForegroundApp(null, fullscreen = false, isGame = false))
    val foreground: StateFlow<ForegroundApp> = _foreground.asStateFlow()
    private val gameCache = ConcurrentHashMap<String, Boolean>()

    init {
        session.brain = object : LumaBrain {
            override fun submit(text: String) {
                conversed = true
                assistant.submit(text)
            }
            override fun choose(index: Int) { assistant.choose(index) }
            override fun approve(requestId: String) = assistant.approve(requestId, ApprovalChannel.Tap)
            override fun deny(requestId: String) = assistant.deny(requestId)
            override fun acceptOffer() { assistant.acceptOffer() }
            override fun undo() { assistant.undo() }
            override fun cancel() = assistant.cancel()
        }
        session.brainState = graph.brain.state
    }

    private var started = false

    fun start() {
        if (started) return
        started = true
        val scope = graph.scope
        scope.launch {
            graph.config.state.map { it.luma }.distinctUntilChanged().collect { p ->
                policy.prefs = p
                puppet.controller.sleepAfterSeconds = p.idleSleepMinutes * 60f
                if (!p.enabled || !p.voice) voice.shutdown()
            }
        }
        scope.launch {
            graph.device.battery.filterNotNull().distinctUntilChanged().collect { b ->
                b.percent?.let { signal(DeviceSignal.Battery(it, b.charging, b.temperatureC)) }
            }
        }
        scope.launch {
            graph.device.thermalStatus.collect { s ->
                signal(DeviceSignal.Thermal(ThermalLevel.entries.getOrElse(s) { ThermalLevel.None }))
            }
        }
        scope.launch { NotificationHub.posted.collect { notification(it) } }
        scope.launch { LumaNotebook.fired.collect { signal(DeviceSignal.Reminder(it.text)) } }
        scope.launch { AuraAccessibilityService.foreground.collect { pkg -> setForeground(pkg, _foreground.value.fullscreen) } }
        // Memory and storage change slowly: a cheap check every few minutes, only with the screen on.
        scope.launch {
            graph.device.screenOn.collectLatest { on ->
                while (on) {
                    if (prefs().enabled && prefs().proactiveMonitoring) checkResources()
                    delay(RESOURCE_CHECK_MS)
                }
            }
        }
    }

    /** Starts the voice and the language model ahead of the first request (a conversation with Luma opened). */
    fun warmUp() {
        val p = prefs()
        if (!p.enabled) return
        if (p.voice) voice.warmUp()
        // Loading a model takes some seconds and quite some power: with little left, not on suspicion.
        if (p.provider.kind == ProviderKind.OnDevice && graph.brain.hasModel && !power.isPowerSaveMode) graph.brain.wake()
    }

    /** The tools her language model works with, as the user's settings allow. */
    fun brainTools(): List<ToolSpec> = assistant.toolsFor(onDevice = true)

    /**
     * The floating assistant reports whether the app in front hides the status bar (its window
     * insets show it); the package comes from the accessibility service when it is on.
     */
    fun reportFullscreen(fullscreen: Boolean) = setForeground(_foreground.value.packageName, fullscreen)

    private fun setForeground(pkg: String?, fullscreen: Boolean) {
        val next = ForegroundApp(pkg, fullscreen, pkg?.let(::isGame) ?: false)
        if (next == _foreground.value) return
        _foreground.value = next
        signal(DeviceSignal.Foreground(next.packageName, next.fullscreen, next.isGame))
    }

    private fun isGame(pkg: String): Boolean = gameCache.getOrPut(pkg) {
        runCatching { app.packageManager.getApplicationInfo(pkg, 0).category == ApplicationInfo.CATEGORY_GAME }.getOrDefault(false)
    }

    // ---- Proactive notices ------------------------------------------------------------------ //

    /** Main thread: the policy keeps hysteresis and cooldown state between signals. */
    private fun signal(s: DeviceSignal) {
        if (!prefs().enabled) return
        policy.lang = currentLang()
        val decision = policy.onSignal(s) ?: return
        assistant.present(decision)
    }

    private fun notification(n: NotificationItem) {
        if (n.ongoing || n.groupSummary || n.packageName == app.packageName) return
        val title = n.title.ifBlank { n.text }.take(120)
        if (title.isBlank()) return
        // Only apps the user can open: system plumbing (USB, sync) is not worth a word.
        val label = graph.catalog.forPackage(n.packageName).firstOrNull()?.label ?: return
        val message = n.conversation || n.category == Notification.CATEGORY_MESSAGE
        val important = message || n.category == Notification.CATEGORY_CALL || n.category == Notification.CATEGORY_ALARM ||
            n.category == Notification.CATEGORY_REMINDER
        signal(DeviceSignal.Notification(label, title, message, important))
    }

    private suspend fun checkResources() {
        val snap: DeviceSnapshot = withContext(Dispatchers.IO) { directory.snapshot() }
        snap.memUsedPercent?.let { signal(DeviceSignal.Memory(it)) }
        val used = snap.storageUsedPercent
        val free = snap.storageFreeBytes
        if (used != null && free != null) signal(DeviceSignal.Storage(used, free))
    }

    // ---- Her brain: a model on the phone, or a service (with the user's consent and their own key) -------- //

    private var provider: Pair<Int, AssistantProvider>? = null

    private fun providerFor(kind: ProviderKind): AssistantProvider? = when (kind) {
        ProviderKind.Local -> null
        ProviderKind.OnDevice -> graph.brain.provider.takeIf { graph.brain.hasModel }
        ProviderKind.Claude -> claude()
    }

    private fun claude(): AssistantProvider? {
        if (!prefs().provider.consentGiven) return null
        val key = runCatching { graph.secrets.get(SecretKeys.CLAUDE_API_KEY) }.getOrNull()?.trim()?.takeIf { it.isNotEmpty() } ?: return null
        provider?.takeIf { it.first == key.hashCode() }?.let { return it.second }
        return ClaudeProvider(AnthropicTransport(key)).also { provider = key.hashCode() to it }
    }

    /** What the brain is told with a request. A service gets only what the user allowed in Luma › Privacy. */
    private fun contextFor(lang: Lang): SharedContext {
        val p = prefs().provider
        if (p.kind == ProviderKind.OnDevice) {
            val battery = graph.device.battery.value
            val front = _foreground.value.packageName?.takeUnless { it == app.packageName || it in prefs().agent.blockedApps }
            return ContextSharing.onDevice(
                ZonedDateTime.now(clock), lang, battery?.percent, battery?.charging == true,
                foregroundApp = front?.let { graph.catalog.forPackage(it).firstOrNull()?.label },
            )
        }
        val time = DateTimeFormatter.ofLocalizedDateTime(FormatStyle.FULL, FormatStyle.SHORT)
            .withLocale(localeFor(lang)).format(ZonedDateTime.now(clock))
        val notifications = if (p.shareNotifications) {
            NotificationHub.items.value.asSequence().filter { !it.ongoing && !it.groupSummary }.take(10).map { n ->
                val label = graph.catalog.forPackage(n.packageName).firstOrNull()?.label ?: n.packageName
                "$label: ${n.title.ifBlank { n.text }}".take(160)
            }.toList()
        } else emptyList()
        return ContextSharing.build(
            prefs = p, lang = lang, localTime = time,
            snapshot = if (p.shareDeviceStatus) directory.snapshot() else null,
            apps = if (p.shareAppNames) directory.apps() else emptyList(),
            notifications = notifications,
        )
    }

    /** The user's language once they talked to Luma; before that, Aura's display language. */
    private fun currentLang(): Lang =
        if (conversed) assistant.language
        else if (app.resources.configuration.locales[0].language == "ar") Lang.Ar else Lang.En

    private companion object {
        const val RESOURCE_CHECK_MS = 5 * 60_000L
    }
}
