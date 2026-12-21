package com.aura.feature.edge

import android.annotation.SuppressLint
import android.graphics.Rect
import android.view.MotionEvent
import android.view.ViewConfiguration
import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.EnterTransition
import androidx.compose.animation.ExitTransition
import androidx.compose.animation.animateContentSize
import androidx.compose.animation.core.MutableTransitionState
import androidx.compose.animation.core.Spring
import androidx.compose.animation.core.spring
import androidx.compose.animation.core.tween
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.scaleIn
import androidx.compose.animation.scaleOut
import androidx.compose.animation.slideInHorizontally
import androidx.compose.animation.slideOutHorizontally
import androidx.compose.animation.togetherWith
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.AbsoluteRoundedCornerShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.ui.Alignment
import androidx.compose.ui.AbsoluteAlignment
import androidx.compose.ui.ExperimentalComposeUiApi
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.TransformOrigin
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.input.pointer.pointerInteropFilter
import androidx.compose.ui.layout.boundsInWindow
import androidx.compose.ui.layout.onGloballyPositioned
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.onClick
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.material.auraSurface
import com.aura.core.design.theme.Aura
import com.aura.core.model.config.EdgePanelPrefs
import com.aura.core.model.config.EdgeSide
import com.aura.core.model.config.PanelAnimation
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.model.theme.MotionCategory
import com.aura.core.system.capability.Capability
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlin.math.abs
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.Layout
import androidx.compose.ui.unit.Constraints
import kotlin.math.roundToInt
import androidx.compose.animation.slideInVertically
import androidx.compose.animation.slideOutVertically
import androidx.compose.runtime.setValue

/**
 * Width of the handle's touch area: wider than the visible pill and at least as wide as the edge
 * strip that gesture navigation watches for Back, so a swipe from the very edge lands on it.
 */
val HandleTouchWidth: Dp = 28.dp

/**
 * The always-there handle on the screen edge. Tap or pull it inwards to open the panel; hold and
 * drag to move it up or down. These are ordinary touch interactions on the handle itself.
 */
@OptIn(ExperimentalComposeUiApi::class)
@SuppressLint("ReturnFromAwaitPointerEventScope")
@Composable
fun EdgeHandle(
    prefs: EdgePanelPrefs,
    onOpen: () -> Unit,
    /** Raw screen Y of the finger while moving the handle. */
    onMove: (rawY: Float) -> Unit,
    onMoveEnd: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val colors = Aura.colors
    val view = LocalView.current
    val scope = rememberCoroutineScope()
    val slop = remember(view) { ViewConfiguration.get(view.context).scaledTouchSlop.toFloat() }
    val longPress = remember { ViewConfiguration.getLongPressTimeout().toLong() }
    val gesture = remember { HandleGesture() }
    val right = prefs.side == EdgeSide.Right
    val desc = stringResource(R.string.edge_handle)
    Box(
        modifier
            .width(maxOf(HandleTouchWidth, prefs.handleWidth.dp))
            .height(prefs.handleHeight.dp)
            .semantics { contentDescription = desc; onClick { onOpen(); true } }
            .pointerInteropFilter { e ->
                when (e.actionMasked) {
                    MotionEvent.ACTION_DOWN -> {
                        gesture.start(e.rawX, e.rawY)
                        gesture.timer = scope.launch {
                            delay(longPress)
                            if (gesture.mode == HandleGesture.Mode.Pending) {
                                gesture.mode = HandleGesture.Mode.Move
                                view.performHapticFeedback(android.view.HapticFeedbackConstants.LONG_PRESS)
                            }
                        }
                    }
                    MotionEvent.ACTION_MOVE -> {
                        val inward = if (right) gesture.downX - e.rawX else e.rawX - gesture.downX
                        when (gesture.mode) {
                            HandleGesture.Mode.Pending -> when {
                                inward > slop -> { gesture.mode = HandleGesture.Mode.Done; gesture.timer?.cancel(); onOpen() }
                                abs(e.rawY - gesture.downY) > slop -> { gesture.mode = HandleGesture.Mode.Done; gesture.timer?.cancel() }
                            }
                            HandleGesture.Mode.Move -> onMove(e.rawY)
                            HandleGesture.Mode.Done -> Unit
                        }
                    }
                    MotionEvent.ACTION_UP -> {
                        gesture.timer?.cancel()
                        when (gesture.mode) {
                            HandleGesture.Mode.Pending -> onOpen()
                            HandleGesture.Mode.Move -> onMoveEnd()
                            HandleGesture.Mode.Done -> Unit
                        }
                        gesture.mode = HandleGesture.Mode.Done
                    }
                    MotionEvent.ACTION_CANCEL -> {
                        gesture.timer?.cancel()
                        if (gesture.mode == HandleGesture.Mode.Move) onMoveEnd()
                        gesture.mode = HandleGesture.Mode.Done
                    }
                }
                true
            },
        // The screen edge is physical: Arabic and other right-to-left layouts must not flip it.
        contentAlignment = if (right) AbsoluteAlignment.CenterRight else AbsoluteAlignment.CenterLeft,
    ) {
        val pill = RoundedCornerShape(50)
        Box(
            Modifier
                .padding(horizontal = 2.dp)
                .width(prefs.handleWidth.dp)
                .fillMaxHeight()
                .alpha(prefs.handleOpacity.coerceIn(0.15f, 1f))
                .clip(pill)
                .background(Brush.verticalGradient(listOf(colors.primary, colors.secondary, colors.violet)))
                .border(1.dp, Color.White.copy(alpha = 0.35f), pill),
        )
    }
}

private class HandleGesture {
    enum class Mode { Pending, Move, Done }
    var mode = Mode.Done
    var downX = 0f
    var downY = 0f
    var timer: Job? = null
    fun start(x: Float, y: Float) { downX = x; downY = y; mode = Mode.Pending }
}

/**
 * What the panel's window shows: the panel at its edge, centred on the handle and kept clear of
 * the system bars, over a transparent layer that closes it on a tap anywhere else.
 */
@Composable
fun EdgePanelLayer(controller: EdgePanelController, modifier: Modifier = Modifier, onHidden: () -> Unit = {}) {
    val prefs by controller.prefs.collectAsState()
    val expanded by controller.expanded.collectAsState()
    val dragY by controller.dragY.collectAsState()
    val right = prefs.side == EdgeSide.Right
    val insets = WindowInsets.safeDrawing
    Box(modifier.fillMaxSize()) {
        if (expanded) Box(Modifier.fillMaxSize().pointerInput(Unit) { detectTapGestures { controller.close() } })
        Layout(content = { EdgePanel(controller, onHidden = onHidden) }, modifier = Modifier.fillMaxSize()) { measurables, constraints ->
            val margin = 12.dp.roundToPx()
            val top = insets.getTop(this) + margin
            val bottom = insets.getBottom(this) + margin
            // While hidden the panel emits nothing at all.
            val child = measurables.firstOrNull() ?: return@Layout layout(constraints.maxWidth, constraints.maxHeight) {}
            val panel = child.measure(Constraints(maxWidth = constraints.maxWidth, maxHeight = (constraints.maxHeight - top - bottom).coerceAtLeast(0)))
            val centre = ((dragY ?: prefs.handleY) * constraints.maxHeight).roundToInt()
            val y = (centre - panel.height / 2).coerceIn(top, (constraints.maxHeight - bottom - panel.height).coerceAtLeast(top))
            // place(), not placeRelative(): the screen edge does not flip in right-to-left layouts.
            layout(constraints.maxWidth, constraints.maxHeight) { panel.place(if (right) constraints.maxWidth - panel.width else 0, y) }
        }
    }
}

/**
 * The panel itself, sliding out of the chosen edge. Composed inside its overlay window: when it
 * finishes closing it calls [onHidden], so the window can go away.
 */
@Composable
fun EdgePanel(controller: EdgePanelController, modifier: Modifier = Modifier, onHidden: () -> Unit = {}) {
    val prefs by controller.prefs.collectAsState()
    val expanded by controller.expanded.collectAsState()
    val visible = remember { MutableTransitionState(false) }
    visible.targetState = expanded
    LaunchedEffect(visible.isIdle, visible.currentState) {
        if (visible.isIdle && !visible.currentState) onHidden()
    }
    val right = prefs.side == EdgeSide.Right
    AnimatedVisibility(visible, modifier, enter = enterFor(prefs, right), exit = exitFor(prefs, right)) {
        PanelBody(controller, prefs, right)
    }
}

@Composable
private fun enterFor(prefs: EdgePanelPrefs, right: Boolean): EnterTransition {
    val motion = Aura.motion
    if (!motion.enabled(MotionCategory.Menus)) return fadeIn(motion.fade())
    val speed = prefs.animationSpeed.coerceIn(0.25f, 3f)
    val ms = (260 / speed).toInt()
    val dir = if (right) 1 else -1
    val origin = TransformOrigin(if (right) 1f else 0f, 0.5f)
    return when (prefs.animation) {
        PanelAnimation.Slide -> slideInHorizontally(tween(ms)) { dir * it } + fadeIn(tween(ms / 2))
        PanelAnimation.Fade -> fadeIn(tween(ms))
        PanelAnimation.Elastic -> slideInHorizontally(spring(dampingRatio = 0.62f, stiffness = Spring.StiffnessMediumLow * speed * speed)) { dir * it } +
            scaleIn(spring(dampingRatio = 0.62f, stiffness = Spring.StiffnessMediumLow * speed * speed), initialScale = 0.9f, transformOrigin = origin) + fadeIn(tween(ms / 2))
        PanelAnimation.Scale -> scaleIn(tween(ms), initialScale = 0.6f, transformOrigin = origin) + fadeIn(tween(ms))
    }
}

@Composable
private fun exitFor(prefs: EdgePanelPrefs, right: Boolean): ExitTransition {
    val motion = Aura.motion
    if (!motion.enabled(MotionCategory.Menus)) return fadeOut(motion.fade())
    val ms = (180 / prefs.animationSpeed.coerceIn(0.25f, 3f)).toInt()
    val dir = if (right) 1 else -1
    val origin = TransformOrigin(if (right) 1f else 0f, 0.5f)
    return when (prefs.animation) {
        PanelAnimation.Slide, PanelAnimation.Elastic -> slideOutHorizontally(tween(ms)) { dir * it } + fadeOut(tween(ms))
        PanelAnimation.Fade -> fadeOut(tween(ms))
        PanelAnimation.Scale -> scaleOut(tween(ms), targetScale = 0.6f, transformOrigin = origin) + fadeOut(tween(ms))
    }
}

@Composable
private fun PanelBody(controller: EdgePanelController, prefs: EdgePanelPrefs, right: Boolean) {
    val theme = Aura.theme
    val base = theme.material(prefs.material.ifBlank { MaterialRoles.EDGE })
    val material = base.copy(opacity = (base.opacity * prefs.panelOpacity).coerceIn(0.2f, 1f))
    val corner = 28.dp
    // Round the inner side, whatever the layout direction: the outer side meets the screen edge.
    val shape = if (right) AbsoluteRoundedCornerShape(topLeft = corner, bottomLeft = corner, topRight = 12.dp, bottomRight = 12.dp)
    else AbsoluteRoundedCornerShape(topRight = corner, bottomRight = corner, topLeft = 12.dp, bottomLeft = 12.dp)
    val view by controller.view.collectAsState()
    val confirmation by controller.confirmation.collectAsState()
    val fadeInSpec = Aura.motion.fade<Float>(140)
    val fadeOutSpec = Aura.motion.fade<Float>(100)
    Column(
        Modifier
            .padding(vertical = 8.dp)
            .auraSurface(material, shape)
            // A tap on the panel's own background keeps it open instead of reaching the layer that closes it.
            .pointerInput(Unit) { detectTapGestures { controller.touch() } }
            .animateContentSize(Aura.motion.spring(MotionCategory.Menus))
            .heightIn(max = 640.dp),
    ) {
        AnimatedContent(
            // Weighted so the notice line below is measured first and always gets its room.
            modifier = Modifier.weight(1f, fill = false),
            targetState = confirmation?.let { "confirm" } ?: when (val v = view) { EdgeView.Main -> "main"; is EdgeView.App -> "app:" + v.packageName },
            label = "edge",
            transitionSpec = { fadeIn(fadeInSpec) togetherWith fadeOut(fadeOutSpec) },
        ) { key ->
            when {
                key == "confirm" -> confirmation?.let { ConfirmView(controller, it) }
                key.startsWith("app:") -> AppView(controller, key.removePrefix("app:"), prefs)
                else -> MainView(controller, prefs)
            }
        }
    }
}

private val AppViewWidth = 236.dp

@Composable
private fun MainView(controller: EdgePanelController, prefs: EdgePanelPrefs) {
    val state by controller.state.collectAsState()
    val width = prefs.panelWidth.coerceIn(72f, 160f).dp
    Column(Modifier.width(width).padding(vertical = 10.dp), horizontalAlignment = Alignment.CenterHorizontally) {
        val current = state.current
        if (prefs.showControls && current != null) {
            CurrentApp(controller, current)
            Divider()
        }
        Column(
            Modifier.weight(1f, fill = false).verticalScroll(rememberScrollState()),
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(4.dp),
        ) {
            if (state.pinned.isEmpty()) {
                Caption(stringResource(R.string.edge_pin_hint), Modifier.padding(horizontal = 8.dp, vertical = 6.dp))
            } else {
                state.pinned.forEach { AppTile(controller, it, width) }
            }
            if (prefs.showRecents) {
                Divider()
                when {
                    state.recentsAccess == RecentsAccess.None && state.loaded -> {
                        Caption(stringResource(R.string.edge_recents_locked), Modifier.padding(horizontal = 8.dp))
                        SmallAction(AuraIcons.Unlock, stringResource(R.string.edge_allow)) { controller.requestCapability(Capability.UsageAccess) }
                    }
                    state.recents.isEmpty() && state.loaded -> Caption(stringResource(R.string.edge_recents_none), Modifier.padding(horizontal = 8.dp))
                    else -> state.recents.forEach { AppTile(controller, it, width) }
                }
            }
        }
        Divider()
        Row(horizontalArrangement = Arrangement.spacedBy(4.dp)) {
            RoundButton(AuraIcons.Gauge, stringResource(R.string.edge_task_manager)) { controller.openTaskManager() }
            RoundButton(AuraIcons.Tune, stringResource(R.string.edge_settings)) { controller.openSettings() }
        }
    }
}

/** The app in front with its window controls: minimise, floating window and close, as on a desktop. */
@Composable
private fun CurrentApp(controller: EdgePanelController, app: EdgeApp) {
    val busy by controller.busy.collectAsState()
    Column(horizontalAlignment = Alignment.CenterHorizontally, modifier = Modifier.padding(bottom = 6.dp)) {
        AppIcon(controller, app.packageName, 44.dp, active = true, running = false, onClick = { controller.showApp(app.packageName) })
        Text(
            app.label, style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted, maxLines = 1, overflow = TextOverflow.Ellipsis,
            textAlign = TextAlign.Center, modifier = Modifier.padding(horizontal = 6.dp, vertical = 2.dp),
        )
        Column(Modifier.padding(horizontal = 8.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
            ControlButton(AuraIcons.Minimize, stringResource(R.string.edge_minimize, app.label), enabled = !busy) { controller.perform(EdgeAction.Minimize, app.packageName) }
            ControlButton(AuraIcons.Window, stringResource(R.string.edge_floating, app.label), enabled = !busy) { controller.perform(EdgeAction.Floating, app.packageName) }
            ControlButton(AuraIcons.Close, stringResource(R.string.edge_close, app.label), danger = true, enabled = !busy) { controller.perform(EdgeAction.Close, app.packageName) }
        }
    }
}

@Composable
private fun ControlButton(icon: ImageVector, description: String, danger: Boolean = false, enabled: Boolean = true, onClick: () -> Unit) {
    val colors = Aura.colors
    val tint = if (danger) colors.rose else colors.onSurface
    Box(
        Modifier
            .fillMaxWidth()
            .height(40.dp)
            .clip(RoundedCornerShape(50))
            .background((if (danger) colors.rose else colors.onSurface).copy(alpha = 0.1f))
            .combinedClickable(enabled = enabled, role = Role.Button, onClickLabel = description, onClick = onClick)
            .semantics { contentDescription = description },
        contentAlignment = Alignment.Center,
    ) {
        Icon(icon, null, tint = tint.copy(alpha = if (enabled) 1f else 0.4f), modifier = Modifier.size(20.dp))
    }
}

@Composable
private fun AppTile(controller: EdgePanelController, app: EdgeApp, width: Dp) {
    val view = LocalView.current
    val bounds = remember { mutableStateOf(Rect()) }
    Column(
        Modifier
            .width(width)
            .clip(RoundedCornerShape(18.dp))
            .combinedClickable(
                role = Role.Button,
                onClickLabel = stringResource(R.string.edge_open, app.label),
                onLongClickLabel = stringResource(R.string.edge_more, app.label),
                onLongClick = { controller.showApp(app.packageName) },
                onClick = { controller.launch(app.packageName, LaunchSource(view, Rect(bounds.value))) },
            )
            .padding(vertical = 6.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        Box(Modifier.onGloballyPositioned { c ->
            val b = c.boundsInWindow()
            bounds.value = Rect(b.left.toInt(), b.top.toInt(), b.right.toInt(), b.bottom.toInt())
        }) {
            AppIcon(controller, app.packageName, 48.dp, active = app.active, running = app.running, pinned = app.pinned, onClick = null)
        }
        Text(
            app.label, style = Aura.typography.caption, color = Aura.colors.onSurface, maxLines = 1, overflow = TextOverflow.Ellipsis,
            textAlign = TextAlign.Center, modifier = Modifier.padding(horizontal = 6.dp, vertical = 2.dp),
        )
    }
}

/** App icon with state marks: a lit ring for the app in front, a dot for a running task, a pin for pinned apps. */
@Composable
private fun AppIcon(
    controller: EdgePanelController,
    packageName: String,
    size: Dp,
    active: Boolean,
    running: Boolean,
    pinned: Boolean = false,
    onClick: (() -> Unit)?,
) {
    val colors = Aura.colors
    val px = with(LocalDensity.current) { size.roundToPx() }
    val icon by produceState<ImageBitmap?>(null, packageName, px) { value = controller.icon(packageName, px) }
    Box(contentAlignment = Alignment.Center) {
        val ring = if (active) Modifier.border(2.dp, Brush.sweepGradient(listOf(colors.primary, colors.violet, colors.primary)), CircleShape) else Modifier
        Box(
            Modifier
                .size(size + 8.dp)
                .then(ring)
                .padding(4.dp)
                .then(if (onClick != null) Modifier.clip(CircleShape).combinedClickable(role = Role.Button, onClick = onClick) else Modifier),
            contentAlignment = Alignment.Center,
        ) {
            val bmp = icon
            if (bmp != null) Image(bmp, null, Modifier.size(size))
            else Box(Modifier.size(size).clip(CircleShape).background(colors.onSurface.copy(alpha = 0.12f)))
        }
        if (running && !active) {
            Box(Modifier.align(Alignment.BottomCenter).size(6.dp).clip(CircleShape).background(colors.primary))
        }
        if (pinned) {
            Box(
                Modifier.align(Alignment.TopEnd).size(16.dp).clip(CircleShape).background(colors.secondary.copy(alpha = 0.9f)),
                contentAlignment = Alignment.Center,
            ) { Icon(AuraIcons.Pin, null, tint = Color.White, modifier = Modifier.size(10.dp)) }
        }
    }
}

/** Everything the panel can do with one app, each with what it means. */
@Composable
private fun AppView(controller: EdgePanelController, packageName: String, prefs: EdgePanelPrefs) {
    val label = controller.labelOf(packageName)
    val busy by controller.busy.collectAsState()
    // From the collected prefs, so Pin/Unpin updates this page at once.
    val pinned = packageName in prefs.pinned
    Column(Modifier.width(AppViewWidth).padding(10.dp), verticalArrangement = Arrangement.spacedBy(2.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            RoundButton(AuraIcons.Back, stringResource(R.string.edge_back), mirror = true) { controller.back() }
            Spacer(Modifier.width(6.dp))
            AppIcon(controller, packageName, 32.dp, active = false, running = false, onClick = null)
            Spacer(Modifier.width(8.dp))
            Text(label, style = Aura.typography.title, color = Aura.colors.onSurface, maxLines = 2, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f))
        }
        Spacer(Modifier.height(4.dp))
        ActionRow(AuraIcons.External, stringResource(R.string.edge_act_open), enabled = !busy) { controller.perform(EdgeAction.Open, packageName) }
        ActionRow(AuraIcons.Window, stringResource(R.string.edge_act_floating), enabled = !busy) { controller.perform(EdgeAction.Floating, packageName) }
        ActionRow(AuraIcons.Split, stringResource(R.string.edge_act_split), enabled = !busy) { controller.perform(EdgeAction.Split, packageName) }
        ActionRow(AuraIcons.Pin, stringResource(if (pinned) R.string.edge_act_unpin else R.string.edge_act_pin)) { controller.togglePin(packageName) }
        if (pinned) {
            Row(Modifier.padding(start = 44.dp), horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                RoundButton(AuraIcons.ChevronUp, stringResource(R.string.edge_move_up), size = 32.dp) { controller.movePinned(packageName, -1) }
                RoundButton(AuraIcons.ChevronDown, stringResource(R.string.edge_move_down), size = 32.dp) { controller.movePinned(packageName, +1) }
            }
        }
        Divider()
        ActionRow(AuraIcons.Close, stringResource(R.string.edge_act_close), sub = stringResource(R.string.edge_act_close_sub), enabled = !busy) { controller.perform(EdgeAction.Close, packageName) }
        ActionRow(AuraIcons.Minus, stringResource(R.string.edge_act_stop_bg), sub = stringResource(R.string.edge_act_stop_bg_sub), enabled = !busy) { controller.perform(EdgeAction.StopBackground, packageName) }
        ActionRow(AuraIcons.Power, stringResource(R.string.edge_act_force), sub = stringResource(R.string.edge_act_force_sub), danger = true, enabled = !busy) { controller.perform(EdgeAction.ForceStop, packageName) }
        ActionRow(AuraIcons.Info, stringResource(R.string.edge_act_info), enabled = !busy) { controller.perform(EdgeAction.AppInfo, packageName) }
    }
}

@Composable
private fun ActionRow(icon: ImageVector, title: String, sub: String? = null, danger: Boolean = false, enabled: Boolean = true, onClick: () -> Unit) {
    val colors = Aura.colors
    val tint = if (danger) colors.rose else colors.primary
    Row(
        Modifier
            .fillMaxWidth()
            .clip(RoundedCornerShape(14.dp))
            .combinedClickable(enabled = enabled, role = Role.Button, onClick = onClick)
            .heightIn(min = 44.dp)
            .padding(horizontal = 6.dp, vertical = 6.dp)
            .alpha(if (enabled) 1f else 0.45f),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Box(Modifier.size(30.dp).clip(CircleShape).background(tint.copy(alpha = 0.14f)), contentAlignment = Alignment.Center) {
            Icon(icon, null, tint = tint, modifier = Modifier.size(17.dp))
        }
        Spacer(Modifier.width(10.dp))
        Column(Modifier.weight(1f)) {
            Text(title, style = Aura.typography.body, color = if (danger) colors.rose else colors.onSurface, maxLines = 2)
            if (sub != null) Text(sub, style = Aura.typography.caption, color = colors.onSurfaceMuted, maxLines = 4)
        }
    }
}

@Composable
private fun ConfirmView(controller: EdgePanelController, c: EdgeConfirmation) {
    val title = when (c.action) {
        EdgeAction.ForceStop -> stringResource(R.string.edge_confirm_force, c.label)
        EdgeAction.StopBackground -> stringResource(R.string.edge_confirm_stop_bg, c.label)
        else -> stringResource(R.string.edge_confirm_generic, c.label)
    }
    val body = listOfNotNull(
        when (c.action) {
            EdgeAction.ForceStop -> stringResource(R.string.edge_act_force_sub)
            EdgeAction.StopBackground -> stringResource(R.string.edge_act_stop_bg_sub)
            else -> null
        },
        c.reason?.takeIf { it != "force_stop" }?.let { stringResource(reasonText(it)) },
    ).joinToString("\n\n")
    Column(Modifier.width(AppViewWidth).padding(14.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
        Text(title, style = Aura.typography.title, color = Aura.colors.onSurface)
        if (body.isNotEmpty()) Text(body, style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted)
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
            AuraButton(stringResource(R.string.edge_cancel), onClick = { controller.dismissConfirmation() }, style = AuraButtonStyle.Ghost, compact = true, modifier = Modifier.weight(1f))
            AuraButton(
                stringResource(if (c.action == EdgeAction.ForceStop) R.string.edge_act_force else R.string.edge_confirm_go),
                onClick = { controller.confirm() }, style = AuraButtonStyle.Danger, compact = true, modifier = Modifier.weight(1f),
            )
        }
    }
}

/**
 * The result of the last action, in a bubble of its own: the panel often folds away right after an
 * action (close, minimise, a system screen opened instead), and the user must still learn what
 * happened. Tap to dismiss; when access is missing, "Set up" leads to it.
 */
@Composable
fun EdgeNoticeBubble(controller: EdgePanelController, modifier: Modifier = Modifier, onHidden: () -> Unit = {}) {
    val notice by controller.notice.collectAsState()
    // The last notice stays composed while the bubble fades out.
    var shown by remember { mutableStateOf<EdgeNotice?>(null) }
    if (notice != null) shown = notice
    val visible = remember { MutableTransitionState(false) }
    visible.targetState = notice != null
    LaunchedEffect(visible.isIdle, visible.currentState) {
        if (visible.isIdle && !visible.currentState) onHidden()
    }
    val motion = Aura.motion
    val enter = if (motion.enabled(MotionCategory.Feedback)) slideInVertically(motion.spring()) { it / 2 } + fadeIn(motion.fade()) else fadeIn(motion.fade())
    val exit = fadeOut(motion.fade()) + if (motion.enabled(MotionCategory.Feedback)) slideOutVertically(motion.tween(MotionCategory.Feedback, 160)) { it / 3 } else ExitTransition.None
    AnimatedVisibility(visible, modifier, enter = enter, exit = exit) {
        val n = shown ?: return@AnimatedVisibility
        val colors = Aura.colors
        val (icon, tint) = when (n) {
            is EdgeNotice.Done -> AuraIcons.Check to colors.success
            is EdgeNotice.Opened -> AuraIcons.External to colors.primary
            is EdgeNotice.Needs -> AuraIcons.Key to colors.warning
            is EdgeNotice.Refused, EdgeNotice.NoFloating -> AuraIcons.Info to colors.warning
            is EdgeNotice.Failed -> AuraIcons.Warning to colors.rose
        }
        Row(
            Modifier
                .widthIn(max = 360.dp)
                .padding(horizontal = 16.dp, vertical = 8.dp)
                .auraSurface(Aura.theme.material(MaterialRoles.MENU), RoundedCornerShape(22.dp))
                .combinedClickable(onClick = { controller.dismissNotice() })
                .padding(start = 14.dp, end = 10.dp, top = 10.dp, bottom = 10.dp),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            Icon(icon, null, tint = tint, modifier = Modifier.size(20.dp))
            Text(noticeText(n), style = Aura.typography.bodySmall, color = colors.onSurface, modifier = Modifier.weight(1f, fill = false))
            if (n is EdgeNotice.Needs) {
                AuraButton(stringResource(R.string.edge_set_up), onClick = { controller.dismissNotice(); controller.requestCapability(n.capability) }, style = AuraButtonStyle.Tonal, compact = true)
            }
        }
    }
}

@Composable
private fun noticeText(n: EdgeNotice): String = when (n) {
    is EdgeNotice.Done -> stringResource(doneText(n.action), n.label)
    is EdgeNotice.Opened -> stringResource(screenText(n.screen))
    is EdgeNotice.Needs -> stringResource(needsText(n.capability))
    is EdgeNotice.Refused -> stringResource(reasonText(n.reason))
    is EdgeNotice.Failed -> stringResource(R.string.edge_failed, n.label)
    EdgeNotice.NoFloating -> stringResource(R.string.edge_no_floating)
}

@Composable
private fun RoundButton(icon: ImageVector, description: String, size: Dp = 40.dp, mirror: Boolean = false, onClick: () -> Unit) {
    val rtl = androidx.compose.ui.platform.LocalLayoutDirection.current == androidx.compose.ui.unit.LayoutDirection.Rtl
    Box(
        Modifier
            .size(size)
            .clip(CircleShape)
            .background(Aura.colors.onSurface.copy(alpha = 0.08f))
            .combinedClickable(role = Role.Button, onClickLabel = description, onClick = onClick)
            .semantics { contentDescription = description },
        contentAlignment = Alignment.Center,
    ) {
        Icon(
            icon, null, tint = Aura.colors.onSurface,
            modifier = Modifier.size(size * 0.48f).then(if (mirror && rtl) Modifier.graphicsLayer { scaleX = -1f } else Modifier),
        )
    }
}

@Composable
private fun SmallAction(icon: ImageVector, text: String, onClick: () -> Unit) {
    Row(
        Modifier
            .padding(4.dp)
            .clip(RoundedCornerShape(50))
            .background(Aura.colors.primary.copy(alpha = 0.16f))
            .combinedClickable(role = Role.Button, onClick = onClick)
            .padding(horizontal = 10.dp, vertical = 6.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Icon(icon, null, tint = Aura.colors.primary, modifier = Modifier.size(14.dp))
        Spacer(Modifier.width(4.dp))
        Text(text, style = Aura.typography.caption, color = Aura.colors.primary)
    }
}

@Composable
private fun Caption(text: String, modifier: Modifier = Modifier) {
    Text(text, style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted, textAlign = TextAlign.Center, modifier = modifier)
}

@Composable
private fun Divider() {
    Box(Modifier.padding(vertical = 6.dp, horizontal = 14.dp).fillMaxWidth().height(1.dp).background(Aura.colors.onSurface.copy(alpha = 0.1f)))
}
