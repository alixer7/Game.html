package com.aura.feature.home

import android.app.Activity
import androidx.compose.foundation.Image
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.GridItemSpan
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.core.graphics.drawable.toBitmap
import com.aura.core.design.components.AuraBottomSheet
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.AuraSearchBar
import com.aura.core.design.components.AuraSegmented
import com.aura.core.design.components.EmptyState
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.LoadingDots
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.material.auraSurface
import com.aura.core.design.theme.Aura
import com.aura.core.model.scene.PageSpec
import com.aura.core.model.scene.PressFeedback
import com.aura.core.model.scene.WidgetSpec
import com.aura.core.model.scene.WidgetType
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.widgets.LivingWidget
import com.aura.core.widgets.host.AuraAppWidgetHost
import com.aura.core.widgets.host.WidgetProvider
import com.aura.core.widgets.press
import com.aura.core.widgets.widgetTypeLabel
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlin.math.max

/**
 * Binds and configures Android home-screen widgets. Both steps can need an activity result (the
 * user's permission to bind, the widget's configuration screen), so the activity provides it.
 */
interface AppWidgetBinder {
    /** Allocates an id, binds [provider] (asking the user when Android requires it) and runs its configuration. Null when cancelled or refused. */
    suspend fun bind(provider: WidgetProvider): Int?

    /** Opens a placed widget's configuration again, for widgets that allow it. */
    suspend fun reconfigure(appWidgetId: Int): Boolean
}

val LocalAppWidgetBinder = staticCompositionLocalOf<AppWidgetBinder?> { null }

/**
 * [AppWidgetBinder] for an activity. The activity forwards `onActivityResult` to [onActivityResult];
 * the widget configuration screen can only report back that way, because Android starts it for the
 * host through an intent sender.
 */
class ActivityAppWidgetBinder(private val activity: Activity, private val host: AuraAppWidgetHost) : AppWidgetBinder {
    private val pending = mutableMapOf<Int, CompletableDeferred<Int>>()
    private var nextRequest = REQUEST_BASE

    override suspend fun bind(provider: WidgetProvider): Int? {
        val id = host.allocateId()
        val bound = host.bindIfAllowed(id, provider) || awaitResult { code ->
            @Suppress("DEPRECATION")
            activity.startActivityForResult(host.bindPermissionIntent(id, provider), code)
            true
        } == Activity.RESULT_OK
        if (!bound) { host.deleteId(id); return null }
        if (host.needsConfiguration(id)) {
            val result = awaitResult { code -> host.startConfiguration(activity, id, code) }
            if (result != Activity.RESULT_OK) { host.deleteId(id); return null }
        }
        return id
    }

    override suspend fun reconfigure(appWidgetId: Int): Boolean =
        awaitResult { code -> host.startConfiguration(activity, appWidgetId, code) } == Activity.RESULT_OK

    /** Returns true when the result belonged to a widget request. */
    fun onActivityResult(requestCode: Int, resultCode: Int): Boolean {
        val waiting = pending[requestCode] ?: return false
        waiting.complete(resultCode)
        return true
    }

    private suspend fun awaitResult(start: (Int) -> Boolean): Int? {
        val code = nextRequest
        nextRequest = if (nextRequest >= REQUEST_BASE + 255) REQUEST_BASE else nextRequest + 1
        val deferred = CompletableDeferred<Int>()
        pending[code] = deferred
        val started = runCatching { start(code) }.getOrDefault(false)
        if (!started) { pending.remove(code); return null }
        return try { deferred.await() } finally { pending.remove(code) }
    }

    private companion object { const val REQUEST_BASE = 0x5A00 }
}

/** Adds Aura's living widgets (shown live) and the Android widgets installed apps provide. */
@Composable
internal fun WidgetPicker(
    controller: HomeController,
    page: PageSpec,
    pageHeight: Float,
    locked: Boolean,
    onDismiss: () -> Unit,
    onAdded: (String) -> Unit,
) {
    val c = Aura.colors
    var tab by rememberSaveable { mutableIntStateOf(0) }
    AuraBottomSheet(onDismissRequest = onDismiss) {
        Column(Modifier.fillMaxWidth().fillMaxHeight(0.88f).navigationBarsPadding()) {
            Text(
                stringResource(R.string.picker_title), style = Aura.typography.headline, color = c.onSurface,
                modifier = Modifier.padding(start = 20.dp, end = 20.dp, top = 20.dp, bottom = 12.dp).semantics { heading() },
            )
            if (locked) {
                AuraListRow(
                    title = stringResource(R.string.home_locked_title),
                    subtitle = stringResource(R.string.home_locked_message),
                    leading = { IconBadge(AuraIcons.Lock, c.onSurfaceMuted) },
                    trailing = { AuraButton(stringResource(R.string.home_unlock), { controller.setLocked(false) }, style = AuraButtonStyle.Tonal, compact = true) },
                    maxSubtitleLines = 2,
                )
            }
            AuraSegmented(
                listOf(stringResource(R.string.picker_aura), stringResource(R.string.picker_android)), tab, { tab = it },
                Modifier.fillMaxWidth().padding(horizontal = 20.dp),
            )
            Spacer(Modifier.height(12.dp))
            when (tab) {
                0 -> AuraWidgetGrid(enabled = !locked) { type -> onAdded(controller.addWidget(page.id, type, pageHeight)) }
                else -> AndroidWidgetList(controller, page, pageHeight, enabled = !locked, onAdded = onAdded)
            }
        }
    }
}

@Composable
private fun AuraWidgetGrid(enabled: Boolean, onAdd: (WidgetType) -> Unit) {
    val theme = Aura.theme
    LazyVerticalGrid(
        columns = GridCells.Fixed(2),
        modifier = Modifier.fillMaxSize(),
        contentPadding = PaddingValues(start = 16.dp, end = 16.dp, bottom = 24.dp),
        horizontalArrangement = Arrangement.spacedBy(12.dp),
        verticalArrangement = Arrangement.spacedBy(16.dp),
    ) {
        items(WidgetType.entries, key = { it.name }, span = { GridItemSpan(if (it.defaultWidth > 0.6f) 2 else 1) }) { type ->
            val label = widgetTypeLabel(type)
            val ratio = (type.defaultWidth / type.defaultHeight).coerceIn(0.8f, 3.2f)
            Column {
                Box(Modifier.fillMaxWidth().aspectRatio(ratio).auraSurface(theme.material(MaterialRoles.WIDGET), theme.widgetShape)) {
                    LivingWidget(WidgetSpec(type), null, Modifier.fillMaxSize())
                    // The preview is live but not interactive: a tap anywhere adds the widget.
                    Box(Modifier.matchParentSize().press(feedback = PressFeedback.Scale, enabled = enabled) { onAdd(type) }.semantics { contentDescription = label })
                }
                Text(label, style = Aura.typography.label, color = theme.colors.onSurface, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.padding(start = 6.dp, top = 6.dp))
            }
        }
    }
}

@Composable
private fun AndroidWidgetList(controller: HomeController, page: PageSpec, pageHeight: Float, enabled: Boolean, onAdded: (String) -> Unit) {
    val c = Aura.colors
    val context = LocalContext.current
    val host = controller.appWidgetHost
    val binder = LocalAppWidgetBinder.current
    val scope = rememberCoroutineScope()
    var query by rememberSaveable { mutableStateOf("") }
    var failed by remember { mutableStateOf(false) }
    if (host == null || binder == null) {
        EmptyState(AuraIcons.Widgets, stringResource(R.string.picker_android_unavailable))
        return
    }
    val providers by produceState<List<WidgetProvider>?>(null, host) { value = withContext(Dispatchers.IO) { host.providers() } }
    val list = providers
    when {
        list == null -> Box(Modifier.fillMaxWidth().padding(32.dp), contentAlignment = Alignment.Center) { LoadingDots() }
        list.isEmpty() -> EmptyState(AuraIcons.Widgets, stringResource(R.string.picker_android_empty))
        else -> Column(Modifier.fillMaxSize()) {
            AuraSearchBar(query, { query = it }, Modifier.fillMaxWidth().padding(horizontal = 16.dp), placeholder = stringResource(R.string.picker_search))
            if (failed) Text(stringResource(R.string.picker_bind_failed), style = Aura.typography.caption, color = c.danger, modifier = Modifier.padding(horizontal = 20.dp, vertical = 6.dp))
            val pm = context.packageManager
            val shown = remember(list, query) {
                list.map { it to (runCatching { pm.getApplicationLabel(pm.getApplicationInfo(it.info.provider.packageName, 0)).toString() }.getOrDefault(it.info.provider.packageName)) }
                    .filter { (p, app) -> query.isBlank() || p.label.contains(query, true) || app.contains(query, true) }
                    .sortedWith(compareBy({ it.second.lowercase() }, { it.first.label.lowercase() }))
            }
            LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(bottom = 24.dp)) {
                items(shown, key = { (p, _) -> p.info.provider.flattenToString() + "/" + p.user.hashCode() }) { (provider, app) ->
                    val dm = context.resources.displayMetrics
                    val wDp = widgetWidthDp(provider, dm.density)
                    val hDp = widgetHeightDp(provider, dm.density)
                    AuraListRow(
                        title = provider.label,
                        subtitle = "$app · ${wDp.toInt()}×${hDp.toInt()} dp",
                        leading = { ProviderPreview(provider, Modifier.size(width = 72.dp, height = 56.dp)) },
                        enabled = enabled,
                        onClick = {
                            failed = false
                            scope.launch {
                                val id = binder.bind(provider)
                                if (id == null) { failed = true; return@launch }
                                val layerId = controller.addAppWidget(
                                    page.id, id, provider.info.provider.flattenToString(), provider.label,
                                    wDp, hDp, dm.widthPixels / dm.density, pageHeight,
                                )
                                onAdded(layerId)
                            }
                        },
                    )
                }
            }
        }
    }
}

/** Widget sizes: the provider's target cells when it gives them (Android 12+), else its minimum size. */
private const val CELL_DP = 84f
private fun widgetWidthDp(p: WidgetProvider, density: Float): Float =
    max(p.info.minWidth / density, if (p.info.targetCellWidth > 0) p.info.targetCellWidth * CELL_DP else 0f).coerceAtLeast(110f)
private fun widgetHeightDp(p: WidgetProvider, density: Float): Float =
    max(p.info.minHeight / density, if (p.info.targetCellHeight > 0) p.info.targetCellHeight * CELL_DP else 0f).coerceAtLeast(56f)

@Composable
private fun ProviderPreview(provider: WidgetProvider, modifier: Modifier) {
    val context = LocalContext.current
    val image by produceState<ImageBitmap?>(null, provider) {
        value = withContext(Dispatchers.IO) {
            runCatching {
                val dpi = context.resources.displayMetrics.densityDpi
                val d = provider.info.loadPreviewImage(context, dpi) ?: provider.info.loadIcon(context, dpi) ?: return@runCatching null
                val iw = d.intrinsicWidth.coerceAtLeast(1); val ih = d.intrinsicHeight.coerceAtLeast(1)
                val scale = minOf(1f, 360f / max(iw, ih))
                d.toBitmap((iw * scale).toInt().coerceAtLeast(1), (ih * scale).toInt().coerceAtLeast(1)).asImageBitmap()
            }.getOrNull()
        }
    }
    Box(modifier.auraSurface(Aura.theme.material(MaterialRoles.CHIP), RoundedCornerShape(12.dp)), contentAlignment = Alignment.Center) {
        val img = image
        if (img != null) Image(img, null, Modifier.fillMaxSize().padding(4.dp), contentScale = ContentScale.Fit)
        else Icon(AuraIcons.Widgets, null, Modifier.size(24.dp), tint = Aura.colors.onSurfaceMuted)
    }
}
