package com.aura.feature.home

import androidx.activity.compose.BackHandler
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.animateDpAsState
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.asPaddingValues
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBars
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.wrapContentSize
import androidx.compose.foundation.pager.HorizontalPager
import androidx.compose.foundation.pager.rememberPagerState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.runtime.snapshotFlow
import androidx.compose.runtime.snapshots.SnapshotStateMap
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Rect
import androidx.compose.ui.geometry.lerp
import androidx.compose.ui.graphics.BlurEffect
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.TileMode
import androidx.compose.ui.graphics.PathEffect
import androidx.compose.ui.graphics.TransformOrigin
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.IntSize
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.lerp
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraDialog
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.material.auraSurface
import com.aura.core.design.nav.LocalAuraNavigator
import com.aura.core.design.scene.LayerNudge
import com.aura.core.design.scene.SceneGeometry
import com.aura.core.design.scene.SceneRenderer
import com.aura.core.design.scene.rememberDayPhase
import com.aura.core.design.scene.rememberParallax
import com.aura.core.design.theme.Aura
import com.aura.core.design.util.HapticKind
import com.aura.core.design.util.rememberHaptics
import com.aura.core.model.action.AuraAction
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.config.ContextMenuPrefs
import com.aura.core.model.scene.LayerContent
import com.aura.core.model.scene.LayerKind
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.PageSpec
import com.aura.core.model.scene.WidgetType
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.model.theme.MotionCategory
import com.aura.core.widgets.AuraSceneContent
import com.aura.core.widgets.ExpandedWidget
import com.aura.core.widgets.LivingWidget
import com.aura.core.widgets.LocalAppTileLongPress
import com.aura.core.widgets.LocalAppWidgetLongPress
import com.aura.core.widgets.expands
import com.aura.core.widgets.press
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlin.math.abs
import kotlin.math.roundToInt

private data class LayerRef(val pageId: String, val layerId: String)
private data class ExpandRequest(val pageId: String, val layerId: String, val from: Rect)

/** Widgets, app tiles and hosted Android widgets: what the user places, moves and removes. */
internal val LayerSpec.isLive: Boolean
    get() = content is LayerContent.Widget || content is LayerContent.App || content is LayerContent.AppWidget

/** Live layers that do not say what a long press does get the layer's actions sheet. */
internal fun PageSpec.withHomeInteractions(): PageSpec = copy(layers = layers.map { l ->
    if (!l.isLive || l.interaction.longPress != null) l else l.copy(interaction = l.interaction.copy(longPress = AuraAction.ContextMenu))
})

/**
 * The launcher's home: the theme's pages drawn by the compositor with live widgets, the long-press
 * menu, widgets that expand into detail views, and an arrange mode for moving and resizing what is
 * on a page. Page-covering artwork stays full-bleed; everything else is laid out between the status
 * bar (and search bar) and [bottomInset], so nothing sits under the navigation bar.
 *
 * [homeSignal] is increased by the activity when Home is pressed while the launcher is showing:
 * overlays close and the pager returns to the theme's home page. [arrangeSignal] and
 * [pickerSignal] open arrange mode and the widget picker when another screen asks for them.
 */
@Composable
fun HomeScreen(
    controller: HomeController,
    modifier: Modifier = Modifier,
    bottomInset: Dp = 0.dp,
    homeSignal: Int = 0,
    arrangeSignal: Int = 0,
    pickerSignal: Int = 0,
) {
    val config by controller.config.collectAsState()
    val theme = Aura.theme
    val navigator = LocalAuraNavigator.current
    val haptics = rememberHaptics()
    val scope = rememberCoroutineScope()
    val density = LocalDensity.current
    val rtl = LocalLayoutDirection.current == LayoutDirection.Rtl
    val scene = config.theme.scene
    val pages = scene.pages
    val home = config.home
    val pagerState = rememberPagerState(initialPage = home.pageIndex.coerceIn(0, pages.lastIndex)) { pages.size }
    var pageSize by remember { mutableStateOf(IntSize.Zero) }
    var menuAnchor by remember { mutableStateOf<Offset?>(null) }
    var expanded by remember { mutableStateOf<ExpandRequest?>(null) }
    var sheet by remember { mutableStateOf<LayerRef?>(null) }
    var arranging by rememberSaveable { mutableStateOf(false) }
    var picker by rememberSaveable { mutableStateOf(false) }
    var lockNotice by remember { mutableStateOf(false) }
    var selected by remember { mutableStateOf<String?>(null) }
    val nudges = remember { mutableStateMapOf<String, LayerNudge>() }

    val statusTop = WindowInsets.statusBars.asPaddingValues().calculateTopPadding()
    val safeTop = statusTop + if (home.showSearchBar) 68.dp else 12.dp
    val safeBottom = bottomInset + if (home.showPageIndicator && pages.size > 1) 30.dp else 12.dp
    val safeArea = PaddingValues(top = safeTop, bottom = safeBottom)
    val safeTopPx = with(density) { safeTop.toPx() }
    val safeBottomPx = with(density) { safeBottom.toPx() }
    val current = pages.getOrNull(pagerState.currentPage) ?: pages.first()
    val pageHeight = SceneGeometry.layoutHeight(pageSize, current.designHeight, safeTopPx, safeBottomPx)
    val menuItems = rememberMenuItems(config.contextMenu)

    val parallax = rememberParallax(enabled = theme.quality.parallax && theme.motion.enabled(MotionCategory.Ambient) && !arranging)
    val dayPhase by rememberDayPhase()
    val content = remember(controller.appWidgetHost) { AuraSceneContent(controller.appWidgetHost) }

    LaunchedEffect(pagerState) { snapshotFlow { pagerState.settledPage }.collect { controller.setPage(it) } }
    LaunchedEffect(homeSignal) {
        if (homeSignal == 0) return@LaunchedEffect
        menuAnchor = null; expanded = null; sheet = null; picker = false; arranging = false
        val target = scene.homePage.coerceIn(0, pages.lastIndex)
        if (pagerState.currentPage != target) pagerState.animateScrollToPage(target)
    }
    LaunchedEffect(home.lockLayout) { if (home.lockLayout) arranging = false }
    LaunchedEffect(arrangeSignal) { if (arrangeSignal != 0) { menuAnchor = null; if (home.lockLayout) lockNotice = true else arranging = true } }
    LaunchedEffect(pickerSignal) { if (pickerSignal != 0) { menuAnchor = null; if (home.lockLayout) lockNotice = true else picker = true } }
    BackHandler(enabled = arranging && sheet == null && !picker) { arranging = false }

    fun rectOf(layer: LayerSpec, page: PageSpec = current) = SceneGeometry.rect(layer, pageSize, rtl, safeTopPx, safeBottomPx, page.designHeight)
    fun openSheet(layer: LayerSpec) {
        pages.firstOrNull { it.layer(layer.id) != null }?.let { sheet = LayerRef(it.id, layer.id) }
    }
    fun startArranging() { if (home.lockLayout) lockNotice = true else arranging = true }

    fun handle(action: AuraAction, layer: LayerSpec?, page: PageSpec?) {
        when {
            action == AuraAction.Expand && layer != null && page != null -> {
                val w = (layer.content as? LayerContent.Widget)?.widget ?: return
                when {
                    w.type.expands() -> expanded = ExpandRequest(page.id, layer.id, rectOf(layer, page))
                    w.type == WidgetType.Assistant -> navigator.perform(AuraAction.AskLuma())
                    else -> navigator.navigate(AuraDestination.Search)
                }
            }
            action == AuraAction.ContextMenu && layer != null && page != null ->
                if (layer.isLive) sheet = LayerRef(page.id, layer.id) else menuAnchor = rectOf(layer, page).center
            action is AuraAction.Navigate && action.destination == AuraDestination.Home && action.argument == ContextMenuPrefs.ARRANGE -> startArranging()
            action is AuraAction.Navigate && action.destination == AuraDestination.Widgets -> picker = true
            action == AuraAction.None -> Unit
            else -> navigator.perform(action)
        }
    }

    CompositionLocalProvider(
        LocalAppTileLongPress provides { layer: LayerSpec -> if (!arranging) { haptics.perform(HapticKind.LongPress); openSheet(layer) } },
        LocalAppWidgetLongPress provides { layer: LayerSpec -> if (!arranging) { haptics.perform(HapticKind.LongPress); openSheet(layer) } },
    ) {
        Box(modifier.fillMaxSize().onSizeChanged { pageSize = it }) {
            val hidden = expanded?.layerId
            val filter = remember(hidden) { { l: LayerSpec -> l.id != hidden } }
            // The page softens behind the menu and expanded cards (light diffusion, not just a dim).
            val blurTarget = if (theme.quality.blur && (menuAnchor != null || expanded != null)) 16.dp else 0.dp
            val blur by animateDpAsState(blurTarget, theme.motion.fade(200), label = "homeBlur")
            HorizontalPager(
                state = pagerState,
                modifier = Modifier.fillMaxSize().graphicsLayer {
                    val r = blur.toPx()
                    renderEffect = if (r > 0.5f) BlurEffect(r, r, TileMode.Decal) else null
                },
                userScrollEnabled = !arranging && expanded == null,
                key = { pages.getOrNull(it)?.id ?: it },
            ) { index ->
                val page = pages.getOrNull(index) ?: return@HorizontalPager
                val shown = remember(page) { page.withHomeInteractions() }
                Box(
                    Modifier.fillMaxSize().pointerInput(arranging) {
                        if (!arranging) detectTapGestures(onLongPress = { menuAnchor = it })
                    },
                ) {
                    SceneRenderer(
                        page = shown,
                        modifier = Modifier.fillMaxSize(),
                        content = content,
                        parallax = parallax,
                        dayPhase = dayPhase,
                        editing = arranging,
                        filter = filter,
                        onAction = { a, l -> handle(a, l, page) },
                        safeArea = safeArea,
                        nudges = if (page.id == current.id) nudges else emptyMap(),
                    )
                }
            }

            // Top: search, or the arrange controls.
            Box(Modifier.fillMaxWidth().padding(top = statusTop + 10.dp, start = 18.dp, end = 18.dp)) {
                AnimatedVisibility(home.showSearchBar && !arranging, enter = fadeIn(theme.motion.fade()), exit = fadeOut(theme.motion.fade())) {
                    SearchPill(onSearch = { navigator.navigate(AuraDestination.Search) }, onVoice = { navigator.perform(AuraAction.AskLuma()) })
                }
                AnimatedVisibility(arranging, enter = fadeIn(theme.motion.fade()), exit = fadeOut(theme.motion.fade())) {
                    ArrangeBar(
                        onDone = { arranging = false; selected = null },
                        onAdd = { picker = true },
                        onLock = { arranging = false; controller.setLocked(true) },
                    )
                }
            }

            if (arranging) {
                ArrangeOverlay(
                    page = current, size = pageSize, rtl = rtl, top = safeTopPx, bottom = safeBottomPx, nudges = nudges, selected = selected,
                    onSelect = { selected = it.id },
                    onOpen = { selected = it.id; sheet = LayerRef(current.id, it.id) },
                    onMoved = { layer, delta -> controller.moveLayer(current.id, layer.id, delta.x, delta.y, pageHeight) },
                    onResized = { layer, factor -> controller.resizeLayer(current.id, layer.id, factor, pageHeight, keepRight = rtl && !layer.mirrorInRtl) },
                )
                Text(
                    stringResource(R.string.arrange_hint), style = Aura.typography.caption, color = Color.White,
                    modifier = Modifier.align(Alignment.BottomCenter).padding(bottom = bottomInset + 34.dp)
                        .background(Color.Black.copy(alpha = 0.45f), RoundedCornerShape(50)).padding(horizontal = 14.dp, vertical = 6.dp),
                )
            }

            if (home.showPageIndicator && pages.size > 1) {
                PageDots(
                    count = pages.size, current = pagerState.currentPage, fraction = pagerState.currentPageOffsetFraction,
                    onSelect = { i -> menuAnchor = null; scope.launch { pagerState.animateScrollToPage(i) } },
                    modifier = Modifier.align(Alignment.BottomCenter).padding(bottom = bottomInset + 8.dp),
                )
            }

            expanded?.let { req ->
                val layer = pages.firstOrNull { it.id == req.pageId }?.layer(req.layerId)
                if (layer != null && layer.content is LayerContent.Widget) {
                    ExpandedCard(layer, req.from, topInset = statusTop + 24.dp, bottomInset = bottomInset + 16.dp, onClosed = { expanded = null })
                } else LaunchedEffect(req) { expanded = null }
            }

            menuAnchor?.let { anchor ->
                HomeContextMenu(
                    anchor = anchor,
                    items = menuItems,
                    style = config.contextMenu.styleOverride ?: config.theme.menu.style,
                    spec = config.theme.menu,
                    speed = config.contextMenu.speedOverride ?: config.theme.menu.animationSpeed,
                    onSelect = { handle(it.action, null, null) },
                    onDismissed = { menuAnchor = null },
                )
            }
        }

        sheet?.let { ref ->
            val page = pages.firstOrNull { it.id == ref.pageId }
            val layer = page?.layer(ref.layerId)
            if (page != null && layer != null) {
                LayerSheet(
                    controller = controller, page = page, layer = layer, pages = pages, pageHeight = pageHeight, locked = home.lockLayout,
                    onDismiss = { sheet = null },
                    onExpand = { sheet = null; handle(AuraAction.Expand, layer, page) },
                    onArrange = { sheet = null; selected = layer.id; startArranging() },
                )
            } else LaunchedEffect(ref) { sheet = null }
        }

        if (picker) {
            WidgetPicker(
                controller = controller, page = current, pageHeight = pageHeight, locked = home.lockLayout,
                onDismiss = { picker = false },
                onAdded = { id -> picker = false; selected = id },
            )
        }

        if (lockNotice) {
            AuraDialog(
                onDismissRequest = { lockNotice = false },
                title = stringResource(R.string.home_locked_title),
                icon = AuraIcons.Lock,
                message = stringResource(R.string.home_locked_message),
                confirmText = stringResource(R.string.home_unlock),
                onConfirm = { lockNotice = false; controller.setLocked(false); arranging = true },
            )
        }
    }
}

@Composable
internal fun rememberMenuItems(prefs: ContextMenuPrefs): List<HomeMenuItem> {
    val labels = mapOf(
        "task_manager" to stringResource(R.string.home_menu_task_manager),
        "studio" to stringResource(R.string.home_menu_studio),
        "widgets" to stringResource(R.string.home_menu_widgets),
        "arrange" to stringResource(R.string.home_menu_arrange),
        "wallpaper" to stringResource(R.string.home_menu_wallpaper),
        "tools" to stringResource(R.string.home_menu_tools),
        "luma" to stringResource(R.string.home_menu_luma),
        "settings" to stringResource(R.string.home_menu_settings),
        "themes" to stringResource(R.string.home_menu_themes),
    )
    return remember(prefs, labels) {
        prefs.items.filter { it.enabled }.map { item ->
            HomeMenuItem(item.id, item.label?.takeIf { it.isNotBlank() } ?: labels[item.id] ?: item.id, AuraIcons.named(item.icon), item.action)
        }
    }
}

@Composable
private fun SearchPill(onSearch: () -> Unit, onVoice: () -> Unit) {
    val theme = Aura.theme
    val label = stringResource(R.string.home_search)
    Row(
        Modifier.fillMaxWidth().height(48.dp)
            .auraSurface(theme.material(MaterialRoles.INPUT), RoundedCornerShape(50))
            .press(onClick = onSearch)
            .semantics(mergeDescendants = true) { contentDescription = label }
            .padding(start = 18.dp, end = 4.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Icon(AuraIcons.Search, null, Modifier.size(20.dp), tint = theme.colors.primary)
        Spacer(Modifier.width(12.dp))
        Text(label, style = Aura.typography.body, color = theme.colors.onSurfaceMuted, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f))
        AuraIconButton(AuraIcons.Mic, stringResource(R.string.home_voice), onVoice, size = 40.dp, iconSize = 20.dp, tint = theme.colors.primary)
    }
}

@Composable
private fun ArrangeBar(onDone: () -> Unit, onAdd: () -> Unit, onLock: () -> Unit) {
    val theme = Aura.theme
    Row(
        Modifier.fillMaxWidth().auraSurface(theme.material(MaterialRoles.PANEL), RoundedCornerShape(28.dp)).padding(6.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(6.dp),
    ) {
        AuraButton(stringResource(R.string.arrange_add), onAdd, icon = AuraIcons.Plus, style = AuraButtonStyle.Tonal, compact = true)
        AuraIconButton(AuraIcons.Lock, stringResource(R.string.arrange_lock), onLock, size = 44.dp, iconSize = 20.dp)
        Spacer(Modifier.weight(1f))
        AuraButton(stringResource(R.string.arrange_done), onDone, icon = AuraIcons.Check, compact = true)
    }
}

@Composable
private fun PageDots(count: Int, current: Int, fraction: Float, onSelect: (Int) -> Unit, modifier: Modifier = Modifier) {
    val theme = Aura.theme
    val description = stringResource(R.string.home_page, current + 1, count)
    Row(
        modifier.background(Color.Black.copy(alpha = if (theme.isDark) 0.25f else 0.12f), RoundedCornerShape(50)).padding(horizontal = 6.dp, vertical = 2.dp)
            .semantics { contentDescription = description },
        horizontalArrangement = Arrangement.spacedBy(2.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        repeat(count) { i ->
            // The active dot stretches toward the page being swiped to.
            val nearness = (1f - abs(i - (current + fraction))).coerceIn(0f, 1f)
            Box(
                Modifier.size(20.dp).press(feedback = com.aura.core.model.scene.PressFeedback.None, onClick = { onSelect(i) }),
                contentAlignment = Alignment.Center,
            ) {
                Box(
                    Modifier.height(6.dp).width(lerp(6.dp, 16.dp, nearness))
                        .background((if (nearness > 0.5f) theme.colors.primary else Color.White).copy(alpha = 0.55f + 0.45f * nearness), CircleShape),
                )
            }
        }
    }
}

/**
 * A widget growing out of its place on the page into its detail view (a container transform):
 * the card's bounds move from the widget's rectangle to a large panel while the widget fades out
 * and the detail view, laid out at its final size, is revealed by the growing card.
 */
@Composable
private fun ExpandedCard(layer: LayerSpec, from: Rect, topInset: Dp, bottomInset: Dp, onClosed: () -> Unit) {
    val theme = Aura.theme
    val motion = theme.motion
    val spec = (layer.content as LayerContent.Widget).widget
    val progress = remember { Animatable(0f) }
    val scope = rememberCoroutineScope()
    var closing by remember { mutableStateOf(false) }
    val animated = motion.enabled(MotionCategory.Cards)
    LaunchedEffect(Unit) { progress.animateTo(1f, if (animated) motion.spring(MotionCategory.Cards) else motion.fade(160)) }
    fun close() {
        if (closing) return
        closing = true
        scope.launch {
            progress.animateTo(0f, if (animated) motion.tween(MotionCategory.Cards, 240) else motion.fade(120))
            onClosed()
        }
    }
    BackHandler { close() }
    val material = layer.materialOverride ?: layer.material?.let { theme.material(it) } ?: theme.material(MaterialRoles.SHEET)
    BoxWithConstraints(Modifier.fillMaxSize()) {
        val density = LocalDensity.current
        val w = constraints.maxWidth.toFloat()
        val h = constraints.maxHeight.toFloat()
        val margin = with(density) { 14.dp.toPx() }
        val top = with(density) { topInset.toPx() }
        val bottom = h - with(density) { bottomInset.toPx() }
        val targetH = (bottom - top).coerceAtMost(with(density) { 760.dp.toPx() })
        // Open toward the side of the screen the widget is on.
        val targetTop = if (from.center.y < h / 2f) top else bottom - targetH
        val target = Rect(margin, targetTop, w - margin, targetTop + targetH)
        val p = progress.value
        Box(
            Modifier.fillMaxSize()
                .graphicsLayer { alpha = progress.value.coerceIn(0f, 1f) }
                .background(Color.Black.copy(alpha = if (theme.isDark) 0.5f else 0.3f))
                .pointerInput(Unit) { detectTapGestures { close() } },
        )
        val r = lerp(from, target, p)
        val corner = lerp(24.dp, 32.dp, p.coerceIn(0f, 1f))
        with(density) {
            Box(
                Modifier
                    .offset { IntOffset(r.left.roundToInt(), r.top.roundToInt()) }
                    .size(r.width.coerceAtLeast(1f).toDp(), r.height.coerceAtLeast(1f).toDp())
                    .auraSurface(material, RoundedCornerShape(corner)),
            ) {
                val widgetAlpha = (1f - p * 2.2f).coerceIn(0f, 1f)
                if (widgetAlpha > 0f) {
                    Box(Modifier.wrapContentSize(Alignment.TopStart, unbounded = true).size(from.width.toDp(), from.height.toDp()).graphicsLayer { alpha = widgetAlpha }) {
                        LivingWidget(spec, layer, Modifier.fillMaxSize())
                    }
                }
                val detailAlpha = ((p - 0.3f) / 0.7f).coerceIn(0f, 1f)
                if (detailAlpha > 0f) {
                    Box(Modifier.wrapContentSize(Alignment.TopStart, unbounded = true).size(target.width.toDp(), target.height.toDp()).graphicsLayer { alpha = detailAlpha }) {
                        ExpandedWidget(spec, layer, onClose = ::close, modifier = Modifier.fillMaxSize())
                    }
                }
            }
        }
    }
}

/**
 * Arrange mode: every live layer of the page gets a frame that moves it when dragged, a corner
 * handle that resizes it, and a tap target for its actions. Drags are applied as draw-time nudges
 * and written to the theme once, when the finger lifts. Centres and page margins snap, with a
 * guide line while snapped.
 */
@Composable
private fun ArrangeOverlay(
    page: PageSpec,
    size: IntSize,
    rtl: Boolean,
    top: Float,
    bottom: Float,
    nudges: SnapshotStateMap<String, LayerNudge>,
    selected: String?,
    onSelect: (LayerSpec) -> Unit,
    onOpen: (LayerSpec) -> Unit,
    onMoved: (LayerSpec, Offset) -> Unit,
    onResized: (LayerSpec, Float) -> Unit,
) {
    val theme = Aura.theme
    val density = LocalDensity.current
    val haptics = rememberHaptics()
    val scope = rememberCoroutineScope()
    val primary = theme.colors.primary
    val layers = remember(page) { page.drawOrder().filter { it.isLive && it.visible && !it.frame.coversPage && it.kind != LayerKind.Group } }
    var guideX by remember { mutableStateOf<Float?>(null) }
    var guideY by remember { mutableStateOf<Float?>(null) }
    val snap = with(density) { 10.dp.toPx() }
    val handle = with(density) { 44.dp.toPx() }
    val w = size.width.toFloat()
    val origin = TransformOrigin(if (rtl) 1f else 0f, 0f)

    // A nudge is dropped once the theme holds the new frame (or shortly after, if nothing changed).
    fun settle(id: String, ended: LayerNudge) = scope.launch { delay(300); if (nudges[id] === ended) nudges.remove(id) }

    Box(Modifier.fillMaxSize().background(Color.Black.copy(alpha = 0.12f)))
    Canvas(Modifier.fillMaxSize()) {
        val effect = PathEffect.dashPathEffect(floatArrayOf(10f, 10f))
        guideX?.let { drawLine(primary, Offset(it, top), Offset(it, this.size.height - bottom), 2f, pathEffect = effect) }
        guideY?.let { drawLine(primary, Offset(0f, it), Offset(this.size.width, it), 2f, pathEffect = effect) }
    }
    for (layer in layers) {
        val label = homeLayerLabel(layer)
        val r = SceneGeometry.rect(layer, size, rtl, top, bottom, page.designHeight)
        LaunchedEffect(layer.frame) { nudges.remove(layer.id) }
        val isSelected = layer.id == selected
        val shape = RoundedCornerShape(20.dp)
        with(density) {
            Box(
                Modifier
                    .offset { IntOffset(r.left.roundToInt(), r.top.roundToInt()) }
                    .size(r.width.toDp(), r.height.toDp())
                    .graphicsLayer {
                        val n = nudges[layer.id]
                        translationX = n?.offset?.x ?: 0f
                        translationY = n?.offset?.y ?: 0f
                        scaleX = n?.scale ?: 1f; scaleY = n?.scale ?: 1f
                        transformOrigin = origin
                    }
                    .border(if (isSelected) 2.dp else 1.dp, primary.copy(alpha = if (isSelected) 0.95f else 0.55f), shape)
                    .background(primary.copy(alpha = if (isSelected) 0.10f else 0.04f), shape)
                    .pointerInput(layer.id, layer.locked, layer.frame, size) {
                        if (layer.locked) return@pointerInput
                        var wasSnapped = false
                        detectDragGestures(
                            onDragStart = { onSelect(layer); haptics.perform(HapticKind.Drag) },
                            onDragEnd = {
                                guideX = null; guideY = null
                                val n = nudges[layer.id]
                                if (n != null && n.offset != Offset.Zero) {
                                    onMoved(layer, SceneGeometry.deltaUnits(layer, n.offset.x, n.offset.y, size, rtl, top, bottom, page.designHeight))
                                    settle(layer.id, n)
                                }
                            },
                            onDragCancel = { guideX = null; guideY = null; nudges.remove(layer.id) },
                        ) { change, amount ->
                            change.consume()
                            val n = nudges[layer.id] ?: LayerNudge()
                            var o = n.offset + amount
                            // Snap the centre to the page's centre lines and the edges to its margins.
                            val cx = r.center.x + o.x; val cy = r.center.y + o.y
                            val margin = w * 0.06f
                            guideX = null; guideY = null
                            when {
                                abs(cx - w / 2f) < snap -> { o = o.copy(x = w / 2f - r.center.x); guideX = w / 2f }
                                abs(r.left + o.x - margin) < snap -> { o = o.copy(x = margin - r.left); guideX = margin }
                                abs(r.right + o.x - (w - margin)) < snap -> { o = o.copy(x = w - margin - r.right); guideX = w - margin }
                            }
                            val midY = top + (size.height - top - bottom) / 2f
                            if (abs(cy - midY) < snap) { o = o.copy(y = midY - r.center.y); guideY = midY }
                            val snapped = guideX != null || guideY != null
                            if (snapped && !wasSnapped) haptics.perform(HapticKind.Tick)
                            wasSnapped = snapped
                            nudges[layer.id] = n.copy(offset = o)
                        }
                    }
                    .pointerInput(layer.id) { detectTapGestures(onTap = { onOpen(layer) }) }
                    .semantics { contentDescription = label; role = Role.Button },
            ) {
                if (layer.locked) Icon(AuraIcons.Lock, null, Modifier.align(Alignment.TopEnd).padding(8.dp).size(16.dp), tint = primary)
            }
            if (!layer.locked) {
                val cornerX = if (rtl) r.left else r.right
                Box(
                    Modifier
                        .offset { IntOffset((cornerX - handle / 2f).roundToInt(), (r.bottom - handle / 2f).roundToInt()) }
                        .size(44.dp)
                        .graphicsLayer {
                            val n = nudges[layer.id]
                            val f = n?.scale ?: 1f
                            translationX = (n?.offset?.x ?: 0f) + (f - 1f) * r.width * (if (rtl) -1f else 1f)
                            translationY = (n?.offset?.y ?: 0f) + (f - 1f) * r.height
                        }
                        .pointerInput(layer.id, layer.frame, size) {
                            var acc = Offset.Zero
                            detectDragGestures(
                                onDragStart = { acc = Offset.Zero; onSelect(layer); haptics.perform(HapticKind.Drag) },
                                onDragEnd = {
                                    val n = nudges[layer.id]
                                    if (n != null && n.scale != 1f) { onResized(layer, n.scale); settle(layer.id, n) }
                                },
                                onDragCancel = { nudges.remove(layer.id) },
                            ) { change, amount ->
                                change.consume()
                                acc += amount
                                val dx = if (rtl) -acc.x else acc.x
                                val f = (1f + (dx + acc.y) / (r.width + r.height)).coerceIn(0.4f, 2.5f)
                                nudges[layer.id] = (nudges[layer.id] ?: LayerNudge()).copy(scale = f, origin = origin)
                            }
                        }
                        .semantics { contentDescription = label; role = Role.Button },
                    contentAlignment = Alignment.Center,
                ) {
                    Box(Modifier.size(if (isSelected) 22.dp else 16.dp).background(primary, CircleShape).border(2.dp, Color.White.copy(alpha = 0.9f), CircleShape))
                }
            }
        }
    }
}
