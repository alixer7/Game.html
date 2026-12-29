package com.aura.core.system.agent

import android.accessibilityservice.AccessibilityService
import android.accessibilityservice.GestureDescription
import android.content.Context
import android.content.pm.PackageManager
import android.graphics.Path
import android.graphics.Rect
import android.os.Build
import android.os.Bundle
import android.view.accessibility.AccessibilityNodeInfo
import android.view.accessibility.AccessibilityNodeInfo.AccessibilityAction
import android.view.accessibility.AccessibilityWindowInfo
import com.aura.core.assistant.agent.ScreenDriver
import com.aura.core.assistant.agent.ScreenDriver.Outcome
import com.aura.core.assistant.agent.ScreenElement
import com.aura.core.assistant.agent.ScreenView
import com.aura.core.assistant.text.TextNormalizer
import com.aura.core.system.tasks.AuraAccessibilityService
import kotlinx.coroutines.delay
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlin.coroutines.resume

/**
 * The app on screen through [AuraAccessibilityService]: its elements as numbered lines a model can
 * read, and taps, typing and scrolling on them. Password fields are listed without their content
 * and never typed into, and nothing is read from apps the user blocked.
 *
 * Which element a call means, and what is asked about first, is decided in
 * [com.aura.core.assistant.agent.ScreenTools].
 */
class ScreenControl(
    private val context: Context,
    /** Apps (package names) the user keeps Luma out of: their screens are neither read nor operated. */
    private val blocked: () -> Collection<String> = { emptyList() },
) : ScreenDriver {

    /** One listed element. [node] is the live accessibility node from the reading. */
    class Element internal constructor(
        override val number: Int,
        override val role: String,
        override val label: String,
        override val editable: Boolean,
        override val scrollable: Boolean,
        override val password: Boolean,
        override val typed: String?,
        override val hint: String?,
        override val viewId: String?,
        override val state: List<String>,
        val bounds: Rect,
        internal val node: AccessibilityNodeInfo,
    ) : ScreenElement

    class Snapshot internal constructor(
        override val packageName: String?,
        override val app: String?,
        override val elements: List<Element>,
        override val title: String?,
        override val text: String,
    ) : ScreenView

    @Volatile private var last: Snapshot? = null

    override val available: Boolean get() = AuraAccessibilityService.service() != null

    override fun latest(): Snapshot? = last

    /** Reads the app on screen (not Aura's floating windows over it). Null while the service is off. */
    override fun read(): Snapshot? {
        val svc = AuraAccessibilityService.service() ?: return null
        // The nodes Android remembers may be behind the screen, and a tap must go by what is there.
        if (Build.VERSION.SDK_INT >= 33) svc.clearCache()
        val roots = appRoots(svc)
        if (roots.isEmpty()) return Snapshot(null, null, emptyList(), null, "The screen can't be read right now (it may be locked or showing a secure window).").also { last = it }
        val pkg = roots[0].packageName?.toString()
        val app = pkg?.let(::appLabel)
        if (pkg != null && pkg in blocked()) {
            return Snapshot(pkg, app, emptyList(), null, "The user has blocked Luma from working in ${app ?: pkg}.").also { last = it }
        }
        val elements = ArrayList<Element>()
        var visited = 0
        var truncated = false

        fun visit(n: AccessibilityNodeInfo, insideLabelled: Boolean) {
            if (++visited > MAX_NODES) { truncated = true; return }
            if (!n.isVisibleToUser) return
            val actionable = n.isClickable || n.isLongClickable || n.isEditable || n.isCheckable
            val own = ownText(n)
            val label = own.ifEmpty { if (actionable && !n.isEditable) childText(n) else "" }
            // Plain text inside a row already labelled by it is not repeated.
            if (actionable || n.isScrollable || (label.isNotEmpty() && !insideLabelled)) {
                if (elements.size >= MAX_ELEMENTS) { truncated = true; return }
                val r = Rect().also { n.getBoundsInScreen(it) }
                if (r.width() > 0 && r.height() > 0) {
                    elements += Element(
                        elements.size + 1, roleOf(n), label.take(LABEL_MAX), n.isEditable, n.isScrollable, n.isPassword,
                        typed = typed(n), hint = n.hintText?.toString()?.takeIf { n.isEditable }, viewId = n.viewIdResourceName, state = stateOf(n), bounds = r, node = n,
                    )
                }
            }
            for (i in 0 until n.childCount) {
                val c = n.getChild(i) ?: continue
                visit(c, insideLabelled || (own.isEmpty() && label.isNotEmpty()))
                if (truncated && elements.size >= MAX_ELEMENTS) return
            }
        }
        for (root in roots) visit(root, false)

        val window = Rect().also { roots[0].getBoundsInScreen(it) }
        return Snapshot(pkg, app, elements, titleOf(elements, window), ScreenView.listing(app, pkg, elements, truncated)).also { last = it }
    }

    override suspend fun settled(maxMs: Long): Snapshot? {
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

    override fun labelNow(e: ScreenElement): String? {
        val n = (e as Element).node
        if (!n.refresh() || !n.isVisibleToUser) return null
        // A list reuses its rows for other content: the text inside has to be asked for again too.
        return ownText(n).ifEmpty { if (n.isEditable) "" else childText(n, fresh = true) }.take(LABEL_MAX)
    }

    override suspend fun tap(e: ScreenElement, long: Boolean): Outcome {
        val svc = AuraAccessibilityService.service() ?: return OFF
        val element = e as Element
        val action = if (long) AccessibilityNodeInfo.ACTION_LONG_CLICK else AccessibilityNodeInfo.ACTION_CLICK
        var target: AccessibilityNodeInfo? = element.node
        var hops = 0
        // Labels are often on a child of the clickable row.
        while (target != null && hops < 5 && !(if (long) target.isLongClickable else target.isClickable)) { target = target.parent; hops++ }
        return if (target?.performAction(action) == true || gestureTap(svc, element.bounds, long)) Outcome.Done() else Outcome.Refused("the tap did not go through")
    }

    override suspend fun type(e: ScreenElement, text: String, submit: Boolean): Outcome {
        val node = (e as Element).node
        if (e.password) return Outcome.Refused("Luma does not type into password fields; ask the user to type it")
        if (!e.editable) return Outcome.Refused("element ${e.number} is not a text field")
        node.performAction(AccessibilityNodeInfo.ACTION_FOCUS)
        val args = Bundle().apply { putCharSequence(AccessibilityNodeInfo.ACTION_ARGUMENT_SET_TEXT_CHARSEQUENCE, text) }
        if (!node.performAction(AccessibilityNodeInfo.ACTION_SET_TEXT, args)) return Outcome.Refused("the field did not accept text")
        if (!submit) return Outcome.Done()
        delay(150)
        return Outcome.Done(if (node.performAction(AccessibilityAction.ACTION_IME_ENTER.id)) "Pressed the keyboard's action key." else "The keyboard's action key is not available here; tap the app's own button.")
    }

    override suspend fun scroll(direction: String, e: ScreenElement?): Outcome {
        val svc = AuraAccessibilityService.service() ?: return OFF
        val target = e as Element? ?: last?.elements?.filter { it.scrollable }?.maxByOrNull { it.bounds.width() * it.bounds.height() }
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
        return if (ok || gestureSwipe(svc, target?.bounds ?: screenBounds(), direction)) Outcome.Done() else Outcome.Refused("nothing here scrolls $direction")
    }

    override suspend fun back(): Outcome = global(AccessibilityService.GLOBAL_ACTION_BACK)
    override suspend fun home(): Outcome = global(AccessibilityService.GLOBAL_ACTION_HOME)

    private fun global(action: Int): Outcome {
        val svc = AuraAccessibilityService.service() ?: return OFF
        return if (svc.performGlobalAction(action)) Outcome.Done() else Outcome.Refused("Android did not do it")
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

    // ---- What an element says --------------------------------------------------------------------- //

    private fun ownText(n: AccessibilityNodeInfo): String {
        if (n.isPassword) return ""
        val t = n.text?.takeIf { it.isNotBlank() } ?: n.contentDescription?.takeIf { it.isNotBlank() } ?: n.hintText?.takeIf { it.isNotBlank() }
        return t?.toString()?.tidy().orEmpty()
    }

    private fun typed(n: AccessibilityNodeInfo): String? = if (!n.isEditable || n.isPassword || n.isShowingHintText) null else n.text?.toString()?.tidy()?.ifEmpty { null }

    private fun stateOf(n: AccessibilityNodeInfo): List<String> = listOfNotNull(
        if (!n.isCheckable) null else if (n.isChecked) "on" else "off", "selected".takeIf { n.isSelected }, "disabled".takeIf { !n.isEnabled },
    )

    /** Text of a clickable row's plain children, which become its label. */
    private fun childText(n: AccessibilityNodeInfo, fresh: Boolean = false): String {
        val out = StringBuilder()
        fun collect(n: AccessibilityNodeInfo, depth: Int) {
            if (depth > 4 || out.length > LABEL_MAX) return
            for (i in 0 until n.childCount) {
                val c = n.getChild(i) ?: continue
                if (fresh) c.refresh()
                if (!c.isVisibleToUser || c.isClickable || c.isEditable) continue
                val t = ownText(c)
                if (t.isNotEmpty()) { if (out.isNotEmpty()) out.append(" · "); out.append(t) }
                collect(c, depth + 1)
            }
        }
        collect(n, 0)
        return out.toString()
    }

    private fun String.tidy() = replace(Regex("\\s+"), " ").trim()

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

    /** The first written thing in the top bar that is no button: "Sara Ahmed" in a chat, "Display" in Settings. */
    private fun titleOf(elements: List<Element>, window: Rect): String? {
        val bar = window.top + minOf(window.height(), screenBounds().height()) * TITLE_BAR
        return elements.firstOrNull { (it.role == "Text" || it.role == "Item") && it.label.isNotEmpty() && it.bounds.exactCenterY() < bar }?.label?.substringBefore(" · ")
    }

    /**
     * The app in front, under any of Aura's own floating windows: a dialog or menu of it by itself,
     * as nothing else can be touched while it is open, otherwise its screen and what pops up over it.
     */
    private fun appRoots(svc: AccessibilityService): List<AccessibilityNodeInfo> {
        val windows = runCatching { svc.windows }.getOrNull().orEmpty().filter { it.type == AccessibilityWindowInfo.TYPE_APPLICATION }
            .mapNotNull { w -> w.root?.let { w to it } }
        val others = windows.filter { it.second.packageName?.toString() != context.packageName }.ifEmpty { windows }
        val front = others.filter { it.first.isFocused }.maxByOrNull { it.first.layer } ?: others.maxByOrNull { it.first.layer } ?: return listOfNotNull(svc.rootInActiveWindow)
        val above = others.filter { it.first.layer > front.first.layer && it.second.packageName == front.second.packageName }.sortedBy { it.first.layer }
        return listOf(front.second) + above.map { it.second }
    }

    private fun appLabel(pkg: String): String? = runCatching {
        val pm = context.packageManager
        pm.getApplicationLabel(pm.getApplicationInfo(pkg, PackageManager.ApplicationInfoFlags.of(0))).toString()
    }.getOrNull()

    private fun screenBounds(): Rect {
        val m = context.resources.displayMetrics
        return Rect(0, 0, m.widthPixels, m.heightPixels)
    }

    // ---- Fingers, for what offers no action of its own ------------------------------------------------ //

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

    private companion object {
        val OFF = Outcome.Refused("the accessibility service is off")
        val MAIN_SWITCH = Regex("^(?:on|off|use|تشغيل|ايقاف|متوقف|مفعل|معطل|استخدام|قيد التشغيل)(?=\\s|$)")
        const val MAX_ELEMENTS = 80
        const val MAX_NODES = 2500
        const val LABEL_MAX = 90
        const val SETTLE_MS = 900L
        /** How far down the screen its title is looked for. */
        const val TITLE_BAR = 0.16f
    }
}
