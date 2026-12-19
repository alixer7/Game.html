package com.aura.core.monitor

/**
 * Shell commands for the optional privileged mode (Shizuku/ADB shell or root). Every argument is
 * validated and quoted, so package and component names can never inject shell syntax.
 */
object Shell {
    private val packageName = Regex("^[A-Za-z][A-Za-z0-9_]*(\\.[A-Za-z0-9_]+)+$")
    private val className = Regex("^[A-Za-z_$][A-Za-z0-9_$]*(\\.[A-Za-z_$][A-Za-z0-9_$]*)*$")
    private const val SECTION = "@@AURA_SECTION@@"

    fun isPackageName(s: String) = s.length <= 255 && packageName.matches(s)

    fun quote(arg: String): String = "'" + arg.replace("'", "'\\''") + "'"

    private fun pkg(p: String): String {
        require(isPackageName(p)) { "invalid package name" }
        return quote(p)
    }

    private fun user(u: Int): Int {
        require(u in 0..9999) { "invalid user id" }
        return u
    }

    /** Stops every process and service of the app and cancels its alarms and jobs (like Settings › Force stop). */
    fun forceStop(packageName: String, userId: Int = 0) = "am force-stop --user ${user(userId)} ${pkg(packageName)}"

    /** Kills only the app's cached background processes; running foreground work is left alone. */
    fun stopBackground(packageName: String, userId: Int = 0) = "am kill --user ${user(userId)} ${pkg(packageName)}"

    /** Lists root tasks and their child tasks (parsed by [StackList]). */
    fun listTasks() = "am stack list"

    /** Removes a root task (an app's task in fullscreen) from Recents without force-stopping its services. */
    fun removeRootTask(rootTaskId: Int): String {
        require(rootTaskId >= 0) { "invalid task id" }
        return "am stack remove $rootTaskId"
    }

    fun setComponentEnabled(packageName: String, component: String, enabled: Boolean, userId: Int = 0): String {
        require(isPackageName(packageName)) { "invalid package name" }
        val cls = if (component.startsWith(".")) packageName + component else component
        require(className.matches(cls) && cls.length <= 512) { "invalid component name" }
        return "pm ${if (enabled) "enable" else "disable"} --user ${user(userId)} ${quote("$packageName/$cls")}"
    }

    /** RUN_ANY_IN_BACKGROUND=ignore matches Settings › Battery › Restricted. */
    fun setBackgroundAllowed(packageName: String, allowed: Boolean, userId: Int = 0) =
        "cmd appops set --user ${user(userId)} ${pkg(packageName)} RUN_ANY_IN_BACKGROUND ${if (allowed) "allow" else "ignore"}"

    fun backgroundMode(packageName: String, userId: Int = 0) =
        "cmd appops get --user ${user(userId)} ${pkg(packageName)} RUN_ANY_IN_BACKGROUND"

    /**
     * App standby buckets with the numbers `am get-standby-bucket` prints. [Exempted] (system and
     * allow-listed apps) and [Never] (never used) can be read but not set.
     */
    enum class StandbyBucket(val arg: String, val code: Int, val settable: Boolean = true) {
        Exempted("exempted", 5, settable = false),
        Active("active", 10),
        WorkingSet("working_set", 20),
        Frequent("frequent", 30),
        Rare("rare", 40),
        Restricted("restricted", 45),
        Never("never", 50, settable = false),
    }

    fun setStandbyBucket(packageName: String, bucket: StandbyBucket, userId: Int = 0): String {
        require(bucket.settable) { "bucket cannot be set" }
        return "am set-standby-bucket --user ${user(userId)} ${pkg(packageName)} ${bucket.arg}"
    }

    fun getStandbyBucket(packageName: String, userId: Int = 0) = "am get-standby-bucket --user ${user(userId)} ${pkg(packageName)}"

    /** Parses the number (or, on some builds, the name) printed by `am get-standby-bucket`. */
    fun parseStandbyBucket(output: String?): StandbyBucket? {
        val text = output?.trim()?.lineSequence()?.firstOrNull { it.isNotBlank() }?.trim() ?: return null
        text.toIntOrNull()?.let { code -> return StandbyBucket.entries.firstOrNull { it.code == code } }
        return StandbyBucket.entries.firstOrNull { it.arg.equals(text, ignoreCase = true) || it.name.equals(text, ignoreCase = true) }
    }

    /**
     * Background mode and standby bucket for many apps in one shell call (one process per app
     * would take seconds on a phone with many apps). Read with [parseStartupFacts].
     */
    fun startupFacts(packages: List<String>, userId: Int = 0): String {
        val u = user(userId)
        return packages.distinct().joinToString("; ") { p ->
            val q = pkg(p)
            "echo '${SECTION}$p'; cmd appops get --user $u $q RUN_ANY_IN_BACKGROUND; am get-standby-bucket --user $u $q"
        }
    }

    /** Package → (background allowed, standby bucket); "No operations." means the default (allowed). */
    fun parseStartupFacts(output: String): Map<String, Pair<Boolean?, StandbyBucket?>> =
        splitSections(output).mapValues { (_, body) ->
            val lines = body.lines().map { it.trim() }.filter { it.isNotEmpty() }
            val mode = lines.firstOrNull { it.startsWith("RUN_ANY_IN_BACKGROUND:") }?.let { parseBackgroundMode(it) }
                ?: if (lines.any { it.startsWith("No operations") }) true else null
            val bucket = lines.lastOrNull { line -> line.toIntOrNull() != null || StandbyBucket.entries.any { it.arg == line } }?.let { parseStandbyBucket(it) }
            mode to bucket
        }

    /**
     * Running services, reduced to the lines [ServiceDump] reads so a busy phone's dump stays well
     * under the output cap.
     */
    fun servicesDump() =
        "dumpsys activity services | grep -E 'services:\$|ServiceRecord\\{|isForeground=|app=|createTime=|startRequested=|IntentBindRecord\\{'"

    /** Stops one service (`package/class`), like an app calling stopService on it. */
    fun stopService(component: String, userId: Int = 0): String {
        val pkgName = component.substringBefore('/', "")
        val cls = component.substringAfter('/', "").let { if (it.startsWith(".")) pkgName + it else it }
        require(isPackageName(pkgName)) { "invalid package name" }
        require(className.matches(cls) && cls.length <= 512) { "invalid component name" }
        return "am stop-service --user ${user(userId)} ${quote("$pkgName/$cls")}"
    }

    /** Parses `cmd appops get … RUN_ANY_IN_BACKGROUND` ("RUN_ANY_IN_BACKGROUND: ignore; time=…"). */
    fun parseBackgroundMode(output: String?): Boolean? {
        val mode = output?.substringAfter("RUN_ANY_IN_BACKGROUND:", "")?.trim()?.substringBefore(';')?.trim()?.lowercase() ?: return null
        return when (mode) {
            "allow", "default" -> true
            "ignore", "deny" -> false
            else -> null
        }
    }

    /** /proc/stat, the process table and per-process tick counters in one invocation. */
    fun processSnapshot(): String = listOf(
        "echo '${SECTION}STAT'", "head -n 1 /proc/stat",
        "echo '${SECTION}PS'", "ps -A -o PID,PPID,USER,RSS,S,NAME",
        "echo '${SECTION}PIDS'", "cat /proc/[0-9]*/stat 2>/dev/null",
    ).joinToString("; ")

    fun splitSections(output: String): Map<String, String> {
        val result = LinkedHashMap<String, String>()
        var name: String? = null
        val buf = StringBuilder()
        for (line in output.lineSequence()) {
            if (line.startsWith(SECTION)) {
                name?.let { result[it] = buf.toString() }
                buf.setLength(0)
                name = line.removePrefix(SECTION).trim()
            } else if (name != null) buf.append(line).append('\n')
        }
        name?.let { result[it] = buf.toString() }
        return result
    }
}

enum class ControlAction { EndTask, StopBackground, StopService, ForceStop, DisableStartup, RestrictBackground }

sealed interface ControlVerdict {
    data object Allowed : ControlVerdict
    data class Warn(val reason: String) : ControlVerdict
    data class Refused(val reason: String) : ControlVerdict
}

/** Guards against actions that would break the phone or Aura itself. */
object ControlPolicy {
    private val critical = setOf(
        "android", "com.android.systemui", "com.android.phone", "com.android.server.telecom",
        "com.android.shell", "com.android.settings", "com.android.permissioncontroller",
        "com.google.android.permissioncontroller", "com.android.networkstack", "com.google.android.networkstack",
        "com.android.bluetooth", "com.android.nfc", "com.android.se", "com.samsung.android.providers.context",
        "moe.shizuku.privileged.api",
    )

    fun check(action: ControlAction, packageName: String, ownPackage: String, isSystemApp: Boolean, defaultApps: Set<String> = emptySet()): ControlVerdict = when {
        !Shell.isPackageName(packageName) -> ControlVerdict.Refused("invalid")
        packageName == ownPackage -> ControlVerdict.Refused("self")
        packageName in critical || packageName.startsWith("com.android.providers.") -> ControlVerdict.Refused("critical")
        packageName in defaultApps && action != ControlAction.EndTask -> ControlVerdict.Warn("default_app")
        isSystemApp && action != ControlAction.EndTask -> ControlVerdict.Warn("system_app")
        action == ControlAction.ForceStop -> ControlVerdict.Warn("force_stop")
        else -> ControlVerdict.Allowed
    }
}

/** Parses `am stack list` (Android 10–11 "Stack id=", Android 12+ "RootTask id="). */
object StackList {
    data class TaskEntry(val rootId: Int, val taskId: Int, val packageName: String, val visible: Boolean?, val tasksInRoot: Int)

    private val root = Regex("^\\s*(?:RootTask|Stack) id=(\\d+)")
    private val task = Regex("^\\s*taskId=(\\d+): ([A-Za-z][\\w.]*)/")
    private val visible = Regex("visible=(true|false)")

    fun parse(text: String): List<TaskEntry> {
        val raw = ArrayList<Triple<Int, Int, Pair<String, Boolean?>>>()
        var current: Int? = null
        for (line in text.lineSequence()) {
            root.find(line)?.let { current = it.groupValues[1].toInt(); return@let }
            val m = task.find(line) ?: continue
            val r = current ?: continue
            raw += Triple(r, m.groupValues[1].toInt(), m.groupValues[2] to visible.find(line)?.groupValues?.get(1)?.toBooleanStrictOrNull())
        }
        val perRoot = raw.groupingBy { it.first }.eachCount()
        return raw.map { (r, t, pv) -> TaskEntry(r, t, pv.first, pv.second, perRoot.getValue(r)) }
    }

    /** The root task to remove for [packageName], only when that root holds nothing else. */
    fun removableRoot(entries: List<TaskEntry>, packageName: String): Int? =
        entries.firstOrNull { it.packageName == packageName && it.tasksInRoot == 1 }?.rootId
}
