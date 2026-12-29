package com.aura.core.system.agent

import android.accessibilityservice.AccessibilityService
import android.accessibilityservice.GestureDescription
import android.content.Context
import android.content.pm.PackageManager
import android.graphics.Path
import android.graphics.Rect
import android.os.Bundle
import android.view.accessibility.AccessibilityNodeInfo
import android.view.accessibility.AccessibilityNodeInfo.AccessibilityAction
import android.view.accessibility.AccessibilityWindowInfo
import com.aura.core.assistant.text.Fuzzy
import com.aura.core.assistant.text.TextNormalizer
import com.aura.core.system.tasks.AuraAccessibilityService
import kotlinx.coroutines.delay
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlin.coroutines.resume

/**
 * Luma's eyes and hands inside other apps, through [AuraAccessibilityService]: lists the elements
 * of the app on screen as numbered lines a model can read, and taps, types and scrolls them.
 *
 * Elements are numbered per reading. A tap names the number *and* the label the model saw; if the
 * screen changed since, the element is found again by its label, and the tap is refused when that
 * is not possible rather than landing on whatever now has that number. Password fields are listed
 * without their content and never typed into, and nothing is read from apps the user blocked.
 */
class ScreenControl(
    private val context: Context,
    /** Apps (package names) the user keeps Luma out of: their screens are neither read nor operated. */
    private val blocked: () -> Collection<String> = { emptyList() },
) {

    /** One listed element. [node] is the live accessibility node from the reading. */
    class Element internal constructor(
        val number: Int,
        val role: String,
        val label: String,
        val editable: Boolean,
        val scrollable: Boolean,
        val password: Boolean,
        val bounds: Rect,
        /** The app's own id for the view ("com.whatsapp:id/send"), when it reports one. */
        val viewId: String?,
        internal val node: AccessibilityNodeInfo,
    )

    class Snapshot internal constructor(
        val packageName: String?,
        val appLabel: String?,
        val elements: List<Element>,
        /** The listing a model reads. */
        val text: String,
    )

    sealed interface Outcome {
        data class Done(val text: String) : Outcome
        data class Refused(val reason: String) : Outcome
    }

    @Volatile private var last: Snapshot? = null

    val available: Boolean get() = AuraAccessibilityService.service() != null

    /** The latest reading, if any (used to preview taps without reading again). */
    fun latest(): Snapshot? = last

    /** Reads the app on screen (not Aura's floating windows over it). Null while the service is off. */
    fun read(maxElements: Int = MAX_ELEMENTS): Snapshot? {
        val svc = AuraAccessibilityService.service() ?: return null
        val root = appRoot(svc) ?: return Snapshot(null, null, emptyList(), "The screen can't be read right now (it may be locked or showing a secure window).").also { last = it }
        val pkg = root.packageName?.toString()
        if (pkg != null && pkg in blocked()) {
            return Snapshot(pkg, appLabel(pkg), emptyList(), "The user has blocked Luma from working in ${appLabel(pkg) ?: pkg}.").also { last = it }
        }
        val elements = ArrayList<Element>()
        var visited = 0
        var truncated = false

        fun textOf(n: AccessibilityNodeInfo): String {
            if (n.isPassword) return ""
            val t = n.text?.toString()?.takeIf { it.isNotBlank() }
                ?: n.contentDescription?.toString()?.takeIf { it.isNotBlank() }
                ?: n.hintText?.toString()?.takeIf { it.isNotBlank() }
                ?: ""
            return t.replace(Regex("\\s+"), " ").trim()
        }

        // Text of a clickable row's plain children, which become its label.
        fun childText(n: AccessibilityNodeInfo, depth: Int, out: StringBuilder) {
            if (depth > 4 || out.length > LABEL_MAX) return
            for (i in 0 until n.childCount) {
                val c = n.getChild(i) ?: continue
                if (!c.isVisibleToUser || c.isClickable || c.isEditable) continue
                val t = textOf(c)
                if (t.isNotEmpty()) { if (out.isNotEmpty()) out.append(" · "); out.append(t) }
                childText(c, depth + 1, out)
            }
        }

        fun visit(n: AccessibilityNodeInfo, insideLabelled: Boolean) {
            if (++visited > MAX_NODES) { truncated = true; return }
            if (!n.isVisibleToUser) return
            val actionable = n.isClickable || n.isLongClickable || n.isEditable || n.isCheckable
            val scrollable = n.isScrollable
            var label = textOf(n)
            var labelsChildren = false
            if (actionable && label.isEmpty() && !n.isEditable) {
                val sb = StringBuilder()
                childText(n, 0, sb)
                label = sb.toString()
                labelsChildren = label.isNotEmpty()
            }
            val listed = when {
                actionable || scrollable -> true
                // Plain text inside a row already labelled by it is not repeated.
                label.isNotEmpty() -> !insideLabelled
                else -> false
            }
            if (listed) {
                if (elements.size >= maxElements) { truncated = true; return }
                val r = Rect().also { n.getBoundsInScreen(it) }
                if (r.width() > 0 && r.height() > 0) {
                    elements += Element(elements.size + 1, roleOf(n), label.take(LABEL_MAX), n.isEditable, scrollable, n.isPassword, r, n.viewIdResourceName, n)
                }
            }
            for (i in 0 until n.childCount) {
                val c = n.getChild(i) ?: continue
                visit(c, insideLabelled || labelsChildren)
                if (truncated && elements.size >= maxElements) return
            }
        }
        visit(root, false)

        val app = pkg?.let { appLabel(it) }
        val text = buildString {
            append("App: ").append(app ?: "?").append(" (").append(pkg ?: "?").append(")\n")
            if (elements.isEmpty()) append("Nothing readable on screen.")
            for (e in elements) {
                append('[').append(e.number).append("] ").append(e.role)
                if (e.label.isNotEmpty()) append(" \"").append(e.label).append('"')
                val flags = buildList {
                    if (e.password) add("password, hidden")
                    else if (e.editable) add("text field")
                    if (e.node.isCheckable) add(if (e.node.isChecked) "on" else "off")
                    if (e.node.isSelected) add("selected")
                    if (e.scrollable) add("scrollable")
                    if (!e.node.isEnabled) add("disabled")
                }
                if (flags.isNotEmpty()) append(" (").append(flags.joinToString(", ")).append(')')
                append('\n')
            }
            if (truncated) append("(more on screen than listed; scroll to see the rest)")
        }.trimEnd()
        return Snapshot(pkg, app, elements, text).also { last = it }
    }

    /**
     * The element a call means: number [number] of the latest reading if it still shows [label],
     * otherwise the one element now showing [label]. Null with the reason when neither holds.
     */
    fun resolve(number: Int, label: String?): Pair<Element?, String?> {
        val snap = last ?: read() ?: return null to "the screen can't be read: the accessibility service is off"
        val byNumber = snap.elements.getOrNull(number - 1)
        if (byNumber != null && byNumber.node.refresh() && (label.isNullOrBlank() || sameLabel(currentLabel(byNumber), label))) return byNumber to null
        if (label.isNullOrBlank()) return null to "element $number is not on screen any more; read the screen again"
        // The screen moved on: find the label again in a fresh reading.
        val fresh = read() ?: return null to "the screen can't be read"
        val matches = fresh.elements.filter { sameLabel(it.label, label) }
        return when (matches.size) {
            1 -> matches[0] to null
            0 -> null to "no element shows \"$label\" now; read the screen again"
            else -> (matches.firstOrNull { it.number == number } ?: matches.first().takeIf { m -> matches.all { it.role == m.role && it.label == m.label } })
                ?.let { it to null } ?: (null to "several elements show \"$label\"; read the screen and use the number")
        }
    }

    suspend fun tap(e: Element, long: Boolean = false): Outcome {
        val svc = AuraAccessibilityService.service() ?: return Outcome.Refused("the accessibility service is off")
        val action = if (long) AccessibilityNodeInfo.ACTION_LONG_CLICK else AccessibilityNodeInfo.ACTION_CLICK
        var target: AccessibilityNodeInfo? = e.node
        var hops = 0
        // Labels are often on a child of the clickable row.
        while (target != null && hops < 5 && !(if (long) target.isLongClickable else target.isClickable)) { target = target.parent; hops++ }
        val ok = target?.performAction(action) == true || gestureTap(svc, e.bounds, long)
        return if (ok) settled("${if (long) "Long-pressed" else "Tapped"} [${e.number}] ${describe(e)}.") else Outcome.Refused("the tap did not go through")
    }

    suspend fun type(e: Element, text: String, submit: Boolean): Outcome {
        if (e.password) return Outcome.Refused("Luma does not type into password fields; ask the user to type it")
        if (!e.editable) return Outcome.Refused("element ${e.number} is not a text field")
        e.node.performAction(AccessibilityNodeInfo.ACTION_FOCUS)
        val args = Bundle().apply { putCharSequence(AccessibilityNodeInfo.ACTION_ARGUMENT_SET_TEXT_CHARSEQUENCE, text) }
        if (!e.node.performAction(AccessibilityNodeInfo.ACTION_SET_TEXT, args)) return Outcome.Refused("the field did not accept text")
        var note = "Typed into [${e.number}] ${describe(e)}."
        if (submit) {
            delay(150)
            note += if (e.node.performAction(AccessibilityAction.ACTION_IME_ENTER.id)) " Pressed the keyboard's action key." else " The keyboard's action key is not available here; tap the app's own button."
        }
        return settled(note)
    }

    suspend fun scroll(direction: String, e: Element?): Outcome {
        val svc = AuraAccessibilityService.service() ?: return Outcome.Refused("the accessibility service is off")
        val target = e ?: last?.elements?.filter { it.scrollable }?.maxByOrNull { it.bounds.width() * it.bounds.height() }
        val node = target?.node
        val ok = if (node != null && node.refresh()) {
            val directional = when (direction) {
                "up" -> AccessibilityAction.ACTION_SCROLL_UP
                "left" -> AccessibilityAction.ACTION_SCROLL_LEFT
                "right" -> AccessibilityAction.ACTION_SCROLL_RIGHT
                else -> AccessibilityAction.ACTION_SCROLL_DOWN
            }
            val forward = direction == "down" || direction == "right"
            (node.actionList.any { it.id == directional.id } && node.performAction(directional.id)) ||
                node.performAction(if (forward) AccessibilityNodeInfo.ACTION_SCROLL_FORWARD else AccessibilityNodeInfo.ACTION_SCROLL_BACKWARD)
        } else false
        val done = ok || gestureSwipe(svc, target?.bounds ?: screenBounds(), direction)
        return if (done) settled("Scrolled $direction.") else Outcome.Refused("nothing here scrolls $direction")
    }

    suspend fun global(action: Int, what: String): Outcome {
        val svc = AuraAccessibilityService.service() ?: return Outcome.Refused("the accessibility service is off")
        return if (svc.performGlobalAction(action)) Outcome.Done("$what.") else Outcome.Refused("Android did not do it")
    }

    /**
     * Reads the screen once it stops changing: an app that was just opened shows a splash or an
     * empty frame first. Gives up waiting after [maxMs] and returns what is there.
     */
    suspend fun readSettled(maxMs: Long = 4_000): Snapshot? {
        delay(SETTLE_MS)
        val until = System.currentTimeMillis() + maxMs
        var before = read() ?: return null
        while (System.currentTimeMillis() < until) {
            delay(350)
            val now = read() ?: return before
            if (now.elements.isNotEmpty() && now.packageName == before.packageName && now.elements.size == before.elements.size) return now
            before = now
        }
        return before
    }

    /** Waits for the screen to settle after an action, then reports it together with the new screen. */
    private suspend fun settled(what: String): Outcome {
        delay(SETTLE_MS)
        val snap = read()
        return Outcome.Done(if (snap == null) what else "$what\nNow on screen:\n${snap.text}")
    }

    /** Polls the screen until an element of [packageName] matches [predicate], for up to [timeoutMs]. */
    suspend fun waitFor(packageName: String, timeoutMs: Long, predicate: (Element) -> Boolean): Element? {
        val until = System.currentTimeMillis() + timeoutMs
        while (System.currentTimeMillis() < until) {
            val snap = read() ?: return null
            if (snap.packageName == packageName) snap.elements.firstOrNull(predicate)?.let { return it }
            delay(400)
        }
        return null
    }

    /**
     * The switch for the setting called [names] on the settings screen in front, once it is there:
     * one so labelled, the one on the row so labelled, or, on a screen about that one setting, its
     * main switch ("On", "Off", "Use location"). Null when none can be told for certain.
     */
    internal suspend fun findSwitch(names: Regex, timeoutMs: Long = 4_000): Element? {
        val until = System.currentTimeMillis() + timeoutMs
        while (true) {
            read()?.let { switchFor(it.elements, names) }?.let { return it }
            if (System.currentTimeMillis() >= until) return null
            delay(400)
        }
    }

    private fun switchFor(all: List<Element>, names: Regex): Element? {
        val switches = all.filter { it.node.isCheckable && it.node.isEnabled }
        fun named(e: Element) = names.containsMatchIn(TextNormalizer.normalize(e.label))
        switches.firstOrNull(::named)?.let { return it }
        for (row in all) if (!row.node.isCheckable && named(row)) {
            switches.firstOrNull { it.bounds.centerY() in row.bounds.top..row.bounds.bottom }?.let { return it }
        }
        return switches.singleOrNull() ?: switches.minByOrNull { it.bounds.top }?.takeIf { MAIN_SWITCH.containsMatchIn(TextNormalizer.normalize(it.label)) }
    }

    /** Whether a switch is on now. */
    internal fun isOn(e: Element): Boolean {
        e.node.refresh()
        return e.node.isChecked
    }

    fun describe(e: Element): String = if (e.label.isEmpty()) e.role else "${e.role} \"${e.label}\""

    private fun currentLabel(e: Element): String {
        val n = e.node
        if (n.isPassword) return ""
        return (n.text ?: n.contentDescription ?: n.hintText)?.toString()?.replace(Regex("\\s+"), " ")?.trim()?.ifEmpty { null } ?: e.label
    }

    private fun sameLabel(a: String, b: String): Boolean {
        val x = TextNormalizer.normalize(a)
        val y = TextNormalizer.normalize(b)
        if (x.isEmpty() || y.isEmpty()) return x == y
        return x == y || x.startsWith(y) || y.startsWith(x) || Fuzzy.score(y, x) >= 0.85f
    }

    private fun roleOf(n: AccessibilityNodeInfo): String {
        val cls = n.className?.toString()?.substringAfterLast('.') ?: ""
        return when {
            n.isEditable -> "Field"
            n.isCheckable && ("Switch" in cls || "Toggle" in cls) -> "Switch"
            n.isCheckable -> "Checkbox"
            "Button" in cls -> "Button"
            "Image" in cls && n.isClickable -> "Button"
            "Image" in cls -> "Image"
            "Tab" in cls -> "Tab"
            n.isScrollable && ("List" in cls || "Recycler" in cls || "Scroll" in cls || "Pager" in cls || cls.isEmpty()) -> "List"
            n.isClickable -> "Item"
            else -> "Text"
        }
    }

    /** The topmost app window under any of Aura's own floating windows. */
    private fun appRoot(svc: AccessibilityService): AccessibilityNodeInfo? {
        val own = context.packageName
        val windows = runCatching { svc.windows }.getOrNull().orEmpty()
        val app = windows.filter { it.type == AccessibilityWindowInfo.TYPE_APPLICATION }
            .sortedByDescending { it.layer }
            .firstNotNullOfOrNull { w -> w.root?.takeIf { it.packageName?.toString() != own || windows.none { o -> o.type == AccessibilityWindowInfo.TYPE_APPLICATION && o.root?.packageName?.toString() != own } } }
        return app ?: svc.rootInActiveWindow
    }

    private fun appLabel(pkg: String): String? = runCatching {
        val pm = context.packageManager
        pm.getApplicationLabel(pm.getApplicationInfo(pkg, PackageManager.ApplicationInfoFlags.of(0))).toString()
    }.getOrNull()

    private fun screenBounds(): Rect {
        val m = context.resources.displayMetrics
        return Rect(0, 0, m.widthPixels, m.heightPixels)
    }

    private suspend fun gestureTap(svc: AccessibilityService, r: Rect, long: Boolean): Boolean {
        val p = Path().apply { moveTo(r.exactCenterX(), r.exactCenterY()) }
        return dispatch(svc, GestureDescription.StrokeDescription(p, 0, if (long) 700 else 60))
    }

    private suspend fun gestureSwipe(svc: AccessibilityService, r: Rect, direction: String): Boolean {
        val cx = r.exactCenterX()
        val cy = r.exactCenterY()
        val dx = r.width() * 0.3f
        val dy = r.height() * 0.3f
        val p = Path()
        // Content moves opposite to the finger: scrolling down swipes up.
        when (direction) {
            "up" -> { p.moveTo(cx, cy - dy); p.lineTo(cx, cy + dy) }
            "left" -> { p.moveTo(cx - dx, cy); p.lineTo(cx + dx, cy) }
            "right" -> { p.moveTo(cx + dx, cy); p.lineTo(cx - dx, cy) }
            else -> { p.moveTo(cx, cy + dy); p.lineTo(cx, cy - dy) }
        }
        return dispatch(svc, GestureDescription.StrokeDescription(p, 0, 300))
    }

    private suspend fun dispatch(svc: AccessibilityService, stroke: GestureDescription.StrokeDescription): Boolean = suspendCancellableCoroutine { cont ->
        val sent = svc.dispatchGesture(
            GestureDescription.Builder().addStroke(stroke).build(),
            object : AccessibilityService.GestureResultCallback() {
                override fun onCompleted(gestureDescription: GestureDescription?) { if (cont.isActive) cont.resume(true) }
                override fun onCancelled(gestureDescription: GestureDescription?) { if (cont.isActive) cont.resume(false) }
            },
            null,
        )
        if (!sent && cont.isActive) cont.resume(false)
    }

    companion object {
        private val MAIN_SWITCH = Regex("^(?:on|off|use|تشغيل|ايقاف|متوقف|مفعل|معطل|استخدام|قيد التشغيل)(?=\\s|$)")
        private const val MAX_ELEMENTS = 80
        private const val MAX_NODES = 2500
        private const val LABEL_MAX = 90
        private const val SETTLE_MS = 900L
    }
}
