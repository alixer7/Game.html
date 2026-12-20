package com.aura.core.widgets

import android.view.ViewGroup
import androidx.compose.foundation.Image
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.runtime.getValue
import androidx.compose.runtime.produceState
import androidx.compose.ui.Alignment
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.aura.core.design.theme.Aura
import androidx.compose.material3.Text
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.runtime.Composable
import androidx.compose.runtime.Stable
import androidx.compose.runtime.remember
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.viewinterop.AndroidView
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.scene.SceneContentProvider
import com.aura.core.model.scene.LayerContent
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.WidgetSpec
import com.aura.core.model.scene.WidgetType
import com.aura.core.widgets.host.AuraAppWidgetHost

/** Called when a hosted Android widget is long-pressed (to move, resize or remove it). */
val LocalAppWidgetLongPress = staticCompositionLocalOf<(LayerSpec) -> Unit> { {} }

/**
 * When set (the home screen sets it), long-pressing an app tile layer opens that layer's actions
 * (move, resize, remove, app actions) instead of going straight to the app's own actions.
 */
val LocalAppTileLongPress = staticCompositionLocalOf<((LayerSpec) -> Unit)?> { null }

/** Live content for the compositor: Aura's living widgets, app tiles and hosted Android widgets. */
@Stable
class AuraSceneContent(private val appWidgetHost: AuraAppWidgetHost?) : SceneContentProvider {
    @Composable override fun Widget(layer: LayerSpec, content: LayerContent.Widget, modifier: Modifier) = LivingWidget(content.widget, layer, modifier)
    @Composable override fun App(layer: LayerSpec, content: LayerContent.App, modifier: Modifier) = AppTile(layer, content, modifier)
    @Composable override fun AppWidget(layer: LayerSpec, content: LayerContent.AppWidget, modifier: Modifier) = HostedAppWidget(appWidgetHost, layer, content, modifier)
}

/**
 * Content for editors such as the Design Studio: the same living widgets and app tiles, but hosted
 * Android widgets as still pictures ([AppWidgetPreview]), because the live view stays on Home.
 */
@Stable
class AuraEditorSceneContent(private val appWidgetHost: AuraAppWidgetHost?) : SceneContentProvider {
    @Composable override fun Widget(layer: LayerSpec, content: LayerContent.Widget, modifier: Modifier) = LivingWidget(content.widget, layer, modifier)
    @Composable override fun App(layer: LayerSpec, content: LayerContent.App, modifier: Modifier) = AppTile(layer, content, modifier)
    @Composable override fun AppWidget(layer: LayerSpec, content: LayerContent.AppWidget, modifier: Modifier) = AppWidgetPreview(appWidgetHost, layer, content, modifier)
}

@Composable
fun LivingWidget(spec: WidgetSpec, layer: LayerSpec?, modifier: Modifier = Modifier) {
    when (spec.type) {
        WidgetType.Clock -> ClockWidget(spec, layer, modifier)
        WidgetType.Greeting -> GreetingWidget(spec, layer, modifier)
        WidgetType.Calendar -> CalendarWidget(spec, layer, modifier)
        WidgetType.Agenda -> AgendaWidget(spec, layer, modifier)
        WidgetType.Weather -> WeatherWidget(spec, layer, modifier)
        WidgetType.Media -> MediaWidget(spec, layer, modifier)
        WidgetType.Battery -> BatteryWidget(spec, layer, modifier)
        WidgetType.Performance -> PerformanceWidget(spec, layer, modifier)
        WidgetType.Notifications -> NotificationsWidget(spec, layer, modifier)
        WidgetType.Contacts -> ContactsWidget(spec, layer, modifier)
        WidgetType.RecentFiles -> RecentFilesWidget(spec, layer, modifier)
        WidgetType.Storage -> StorageWidget(spec, layer, modifier)
        WidgetType.Photos -> PhotosWidget(spec, layer, modifier)
        WidgetType.AppCategory -> AppCategoryWidget(spec, layer, modifier)
        WidgetType.AppDock -> AppDockWidget(spec, layer, modifier)
        WidgetType.Assistant -> AssistantWidget(spec, layer, modifier)
        WidgetType.Notes -> NotesWidget(spec, layer, modifier)
        WidgetType.Timer -> TimerWidget(spec, layer, modifier)
        WidgetType.QuickToggles -> QuickTogglesWidget(spec, layer, modifier)
        WidgetType.Search -> SearchWidget(spec, layer, modifier)
    }
}

@Composable
fun widgetTypeLabel(type: WidgetType): String = stringResource(
    when (type) {
        WidgetType.Clock -> R.string.widget_clock
        WidgetType.Greeting -> R.string.widget_greeting
        WidgetType.Calendar -> R.string.widget_calendar
        WidgetType.Agenda -> R.string.widget_agenda
        WidgetType.Weather -> R.string.widget_weather
        WidgetType.Media -> R.string.widget_media
        WidgetType.Battery -> R.string.widget_battery
        WidgetType.Performance -> R.string.widget_performance
        WidgetType.Notifications -> R.string.widget_notifications
        WidgetType.Contacts -> R.string.widget_contacts
        WidgetType.RecentFiles -> R.string.widget_recent_files
        WidgetType.Storage -> R.string.widget_storage
        WidgetType.Photos -> R.string.widget_photos
        WidgetType.AppCategory -> R.string.widget_app_category
        WidgetType.AppDock -> R.string.widget_app_dock
        WidgetType.Assistant -> R.string.widget_assistant
        WidgetType.Notes -> R.string.widget_notes
        WidgetType.Timer -> R.string.widget_timer
        WidgetType.QuickToggles -> R.string.widget_quick_toggles
        WidgetType.Search -> R.string.widget_search
    },
)

fun widgetTypeIcon(type: WidgetType) = when (type) {
    WidgetType.Clock -> AuraIcons.Clock
    WidgetType.Greeting -> AuraIcons.Sun
    WidgetType.Calendar -> AuraIcons.Calendar
    WidgetType.Agenda -> AuraIcons.ViewList
    WidgetType.Weather -> AuraIcons.Cloud
    WidgetType.Media -> AuraIcons.Music
    WidgetType.Battery -> AuraIcons.Battery
    WidgetType.Performance -> AuraIcons.Pulse
    WidgetType.Notifications -> AuraIcons.Bell
    WidgetType.Contacts -> AuraIcons.People
    WidgetType.RecentFiles -> AuraIcons.History
    WidgetType.Storage -> AuraIcons.Storage
    WidgetType.Photos -> AuraIcons.Image
    WidgetType.AppCategory -> AuraIcons.ViewGrid
    WidgetType.AppDock -> AuraIcons.Apps
    WidgetType.Assistant -> AuraIcons.Luma
    WidgetType.Notes -> AuraIcons.Note
    WidgetType.Timer -> AuraIcons.Timer
    WidgetType.QuickToggles -> AuraIcons.Sliders
    WidgetType.Search -> AuraIcons.Search
}

/** An Android home-screen widget hosted inside a page layer. */
@Composable
fun HostedAppWidget(host: AuraAppWidgetHost?, layer: LayerSpec, content: LayerContent.AppWidget, modifier: Modifier = Modifier) {
    val context = LocalContext.current
    val onLongPress = LocalAppWidgetLongPress.current
    val ink = widgetInk(layer)
    val view = remember(host, content.appWidgetId) { host?.createView(context, content.appWidgetId) }
    if (view == null) {
        // The provider app was removed or the widget id is gone: keep the slot visible and explain.
        WidgetMessage(AuraIcons.Widgets, stringResource(R.string.appwidget_missing, content.label.ifBlank { content.provider.substringAfterLast('.') }), ink, modifier)
        return
    }
    Box(modifier.fillMaxSize()) {
        AndroidView(
            factory = { (view.parent as? ViewGroup)?.removeView(view); view },
            modifier = Modifier.fillMaxSize(),
            update = { it.onLongPress = { onLongPress(layer) } },
        )
    }
}

/**
 * A still picture of a hosted Android widget: the provider's preview image (or icon) under its
 * name. Editors show this instead of [HostedAppWidget], which keeps the one live view on Home.
 */
@Composable
fun AppWidgetPreview(host: AuraAppWidgetHost?, layer: LayerSpec, content: LayerContent.AppWidget, modifier: Modifier = Modifier) {
    val context = LocalContext.current
    val ink = widgetInk(layer)
    val maxPx = with(LocalDensity.current) { 280.dp.roundToPx() }
    val label = content.label.ifBlank { content.provider.substringAfterLast('.') }
    val image by produceState<ImageBitmap?>(null, host, content.appWidgetId, maxPx) {
        value = withContext(Dispatchers.IO) { host?.previewBitmap(context, content.appWidgetId, maxPx)?.asImageBitmap() }
    }
    val picture = image
    if (picture == null) {
        WidgetMessage(AuraIcons.Widgets, stringResource(R.string.appwidget_still, label), ink, modifier)
        return
    }
    Column(modifier.fillMaxSize().padding(8.dp), horizontalAlignment = Alignment.CenterHorizontally) {
        Image(picture, contentDescription = null, modifier = Modifier.weight(1f).fillMaxWidth(), contentScale = ContentScale.Fit)
        Text(
            stringResource(R.string.appwidget_still, label), style = Aura.typography.caption, color = ink.muted,
            maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.padding(top = 4.dp),
        )
    }
}
