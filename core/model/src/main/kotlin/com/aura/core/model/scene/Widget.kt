package com.aura.core.model.scene

import com.aura.core.model.theme.ColorRef
import com.aura.core.model.theme.ShapeSpec
import kotlinx.serialization.Serializable

/** Aura's native living widgets. Each reads real data through `:core:system` providers. */
enum class WidgetType(val defaultWidth: Float, val defaultHeight: Float) {
    Clock(1f, 0.42f),
    Greeting(1f, 0.22f),
    Calendar(0.48f, 0.48f),
    Agenda(1f, 0.46f),
    Weather(0.48f, 0.48f),
    Media(1f, 0.36f),
    Battery(0.48f, 0.48f),
    Performance(0.48f, 0.48f),
    Notifications(1f, 0.5f),
    Contacts(1f, 0.28f),
    RecentFiles(1f, 0.4f),
    Storage(0.48f, 0.48f),
    Photos(1f, 0.5f),
    AppCategory(0.48f, 0.48f),
    AppDock(1f, 0.2f),
    Assistant(1f, 0.3f),
    Notes(0.48f, 0.48f),
    Timer(0.48f, 0.48f),
    QuickToggles(1f, 0.22f),
    Search(1f, 0.14f),
}

/**
 * Widget instance configuration. `options` is a flat string map so new options never break older
 * configuration files; each widget documents and validates its own keys.
 */
@Serializable
data class WidgetSpec(
    val type: WidgetType,
    val variant: String = "default",
    val options: Map<String, String> = emptyMap(),
    val shape: ShapeSpec? = null,
    val accent: ColorRef? = null,
) {
    fun option(key: String): String? = options[key]
    fun bool(key: String, default: Boolean) = options[key]?.toBooleanStrictOrNull() ?: default
    fun int(key: String, default: Int) = options[key]?.toIntOrNull() ?: default
    fun float(key: String, default: Float) = options[key]?.toFloatOrNull() ?: default
}

/** Documented option keys used by the widget implementations and the Widget Studio editor. */
object WidgetOptions {
    const val CLOCK_24H = "use24h"
    const val CLOCK_SECONDS = "seconds"
    const val CLOCK_STYLE = "style" // digital | analog | orbit | stacked
    const val SHOW_DATE = "date"
    const val CATEGORY = "category"
    const val APPS = "apps" // comma-separated package names
    const val MAX_ITEMS = "max"
    const val NOTE_TEXT = "text"
    const val TIMER_SECONDS = "seconds"
    const val UNITS = "units" // metric | imperial
    const val GRAPH = "graph" // cpu | memory | network | battery
    const val FOLDER = "folder"
}
