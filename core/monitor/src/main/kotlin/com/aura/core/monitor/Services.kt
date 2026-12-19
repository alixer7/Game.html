package com.aura.core.monitor

/**
 * A service the system reports as running for some user. [runningForMs] comes from the record's
 * creation time; [bindings] counts the intents other components are bound through.
 */
data class RunningService(
    val userId: Int,
    val packageName: String,
    val className: String,
    val processName: String?,
    val pid: Int?,
    val foreground: Boolean,
    val startRequested: Boolean,
    val bindings: Int,
    val runningForMs: Long?,
) {
    /** `package/class`, as `am stop-service` takes it. */
    val component: String get() = "$packageName/$className"

    /** The class name without the package prefix, for display. */
    val shortName: String get() = className.removePrefix("$packageName.").substringAfterLast('$')
}

/**
 * Reads `dumpsys activity services` (also the grep-reduced form [Shell.servicesDump] produces).
 * Only the "User N active services" sections count; pending, restarting and destroying services
 * are not running and are skipped.
 */
object ServiceDump {
    private val record = Regex("ServiceRecord\\{[0-9a-f]+ u(\\d+) ([A-Za-z][\\w.]*)/([\\w.$]+)")
    private val process = Regex("^app=ProcessRecord\\{[0-9a-f]+ (\\d+):([^/}\\s]+)")
    private val active = Regex("^User (\\d+) active services:$")
    private val duration = Regex("^([+-])?(?:(\\d+)d)?(?:(\\d+)h)?(?:(\\d+)m(?!s))?(?:(\\d+)s)?(?:(\\d+)ms)?$")

    fun parse(text: String): List<RunningService> {
        val out = ArrayList<RunningService>()
        var inActive = false
        var current: Builder? = null
        fun flush() { current?.let { out += it.build() }; current = null }
        for (raw in text.lineSequence()) {
            val line = raw.trim()
            if (line.isEmpty()) continue
            if (!line.startsWith("*") && line.endsWith("services:")) {
                flush()
                inActive = active.matches(line)
                continue
            }
            if (!inActive) continue
            if (line.startsWith("* ServiceRecord{")) {
                flush()
                val m = record.find(line) ?: continue
                val pkg = m.groupValues[2]
                val cls = m.groupValues[3].let { if (it.startsWith(".")) pkg + it else it }
                current = Builder(m.groupValues[1].toInt(), pkg, cls)
                continue
            }
            val b = current ?: continue
            when {
                line.startsWith("app=") -> process.find(line)?.let { b.pid = it.groupValues[1].toIntOrNull(); b.process = it.groupValues[2] }
                line.startsWith("isForeground=") -> b.foreground = line.removePrefix("isForeground=").substringBefore(' ') == "true"
                line.startsWith("createTime=") -> b.age = parseDuration(line.removePrefix("createTime=").substringBefore(' '))?.let { if (it <= 0) -it else null }
                line.startsWith("startRequested=") -> b.started = line.removePrefix("startRequested=").substringBefore(' ') == "true"
                line.startsWith("* IntentBindRecord{") -> b.bindings++
            }
        }
        flush()
        // A record can be listed twice when a service is both started and bound in some builds.
        return out.distinctBy { it.userId to it.component }
    }

    /**
     * Parses Android's `TimeUtils.formatDuration` text ("-1h2m3s4ms", "+5s", "-12ms") into
     * milliseconds; negative values lie in the past. Returns null for anything else ("--").
     */
    fun parseDuration(text: String): Long? {
        if (text.isEmpty() || text == "--") return null
        val m = duration.matchEntire(text) ?: return null
        val g = m.groupValues
        if ((2..6).all { g[it].isEmpty() }) return null
        fun n(i: Int) = g[i].toLongOrNull() ?: 0L
        val ms = n(2) * 86_400_000L + n(3) * 3_600_000L + n(4) * 60_000L + n(5) * 1_000L + n(6)
        return if (g[1] == "-") -ms else ms
    }

    private class Builder(val user: Int, val pkg: String, val cls: String) {
        var process: String? = null
        var pid: Int? = null
        var foreground = false
        var started = false
        var bindings = 0
        var age: Long? = null
        fun build() = RunningService(user, pkg, cls, process, pid, foreground, started, bindings, age)
    }
}

/** What Aura can say about an app that starts itself, without guessing at an "impact" score. */
data class StartupFacts(
    val bootReceivers: Int,
    val enabledBootReceivers: Int,
    /** RUN_ANY_IN_BACKGROUND, when a privileged shell could read it. */
    val backgroundAllowed: Boolean?,
    val standbyBucket: Shell.StandbyBucket?,
) {
    /** Starts by itself after the phone boots (as far as the manifest and component states show). */
    val startsAtBoot: Boolean get() = enabledBootReceivers > 0 && backgroundAllowed != false

    /** Android keeps it on a short leash already: restricted bucket or background denied. */
    val restricted: Boolean get() = backgroundAllowed == false || standbyBucket == Shell.StandbyBucket.Restricted
}

/** Apps with a foreground service that started and has not stopped, from usage events. */
object ForegroundServiceEvents {
    const val START = 19 // UsageEvents.Event.FOREGROUND_SERVICE_START
    const val STOP = 20 // UsageEvents.Event.FOREGROUND_SERVICE_STOP

    data class Event(val packageName: String, val className: String?, val type: Int, val timeMs: Long)

    data class Use(val packageName: String, val running: Set<String>, val starts: Int, val lastStartMs: Long, val lastStopMs: Long?) {
        val active: Boolean get() = running.isNotEmpty()
    }

    /** Folds events (oldest first) into per-app use; a stop without a matching start is ignored. */
    fun fold(events: Sequence<Event>): List<Use> {
        class Acc { val running = LinkedHashSet<String>(); var starts = 0; var lastStart = 0L; var lastStop: Long? = null }
        val byPkg = LinkedHashMap<String, Acc>()
        for (e in events) {
            val key = e.className ?: "?"
            when (e.type) {
                START -> byPkg.getOrPut(e.packageName) { Acc() }.apply { running += key; starts++; lastStart = maxOf(lastStart, e.timeMs) }
                STOP -> byPkg[e.packageName]?.apply { running -= key; lastStop = e.timeMs }
            }
        }
        return byPkg.map { (pkg, a) -> Use(pkg, a.running.toSet(), a.starts, a.lastStart, a.lastStop) }
            .sortedWith(compareByDescending<Use> { it.active }.thenByDescending { it.lastStartMs })
    }
}
