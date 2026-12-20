package com.aura.feature.studio

import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.ToggleRow
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura
import com.aura.core.model.scene.LayerContent
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.WidgetOptions
import com.aura.core.model.scene.WidgetSpec
import com.aura.core.model.scene.WidgetType
import com.aura.core.model.theme.ColorRef
import com.aura.core.model.theme.ColorRole
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.system.apps.AppCategory
import com.aura.core.widgets.widgetTypeIcon
import com.aura.core.widgets.widgetTypeLabel
import kotlin.math.roundToInt

/**
 * The options a widget reads, so the editor offers only choices that change something. Variants
 * are the looks a widget draws; "default" is each widget's standard look.
 */
internal object WidgetChoices {
    val variants: Map<WidgetType, List<String>> = mapOf(
        WidgetType.Clock to listOf("default", "neon-thin", "aurora", "crystal", "pearl", "world"),
        WidgetType.Weather to listOf("default", "animated", "soft", "chip", "pebble"),
        WidgetType.Media to listOf("default", "chip", "waveform"),
        WidgetType.Battery to listOf("default", "neon-bar", "drop"),
        WidgetType.Performance to listOf("default", "ring"),
        WidgetType.Notifications to listOf("default", "stack"),
        WidgetType.Contacts to listOf("default", "orbs", "pebbles"),
        WidgetType.Storage to listOf("default", "facet"),
        WidgetType.Photos to listOf("default", "carousel", "stack"),
        WidgetType.AppCategory to listOf("default", "orbs"),
        WidgetType.AppDock to listOf("default", "glow", "pebbles"),
        WidgetType.Notes to listOf("default", "pebble"),
        WidgetType.Timer to listOf("default", "compact"),
    )

    /** How many items a list widget shows: the range it accepts and its default. */
    val maxItems: Map<WidgetType, Triple<Int, Int, Int>> = mapOf(
        WidgetType.Agenda to Triple(1, 8, 4),
        WidgetType.Notifications to Triple(1, 12, 4),
        WidgetType.Contacts to Triple(1, 10, 6),
        WidgetType.RecentFiles to Triple(1, 12, 4),
        WidgetType.Photos to Triple(3, 30, 12),
        WidgetType.AppCategory to Triple(1, 12, 6),
        WidgetType.AppDock to Triple(1, 8, 5),
        WidgetType.QuickToggles to Triple(1, 8, 5),
    )

    val clockStyles = listOf("digital", "stacked", "orbit", "analog")
    val graphs = listOf("cpu", "memory", "network")
}

/**
 * Widget Studio: the selected widget's look, options, accent, shape and surface; with nothing
 * selected, the page's widgets and every widget that can be added.
 */
@Composable
internal fun WidgetsPanel(controller: StudioController) {
    val draft by controller.draft.collectAsState()
    val pageId by controller.pageId.collectAsState()
    val selection by controller.selection.collectAsState()
    val page = remember(draft, pageId) { StudioController.pageOf(draft, pageId) }
    val widget = selection.singleOrNull()?.let { page.layer(it) }?.takeIf { it.content is LayerContent.Widget }
    var adding by rememberSaveable { mutableStateOf(false) }
    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState())) {
        if (widget != null) {
            WidgetEditor(controller, draft.activePalette(), widget, (widget.content as LayerContent.Widget).widget)
        } else {
            val widgets = page.drawOrder().asReversed().filter { it.content is LayerContent.Widget || it.content is LayerContent.AppWidget }
            PanelSection(stringResource(R.string.studio_widgets_on_page)) {
                if (widgets.isEmpty()) PanelNote(stringResource(R.string.studio_widgets_none))
                widgets.forEach { l ->
                    AuraListRow(
                        layerTitle(l), subtitle = kindLabel(l.kind),
                        leading = { IconBadge(layerIcon(l), Aura.colors.primary) },
                        onClick = { controller.select(l.id) },
                    )
                }
            }
            Column(Modifier.padding(horizontal = 20.dp, vertical = 8.dp)) {
                AuraButton(stringResource(R.string.studio_add_widget), { adding = true }, icon = AuraIcons.Plus, style = AuraButtonStyle.Tonal)
            }
            PanelNote(stringResource(R.string.studio_widgets_note))
        }
        Spacer(Modifier.height(24.dp))
    }
    if (adding) AddElementSheet(controller) { adding = false }
}

@Composable
private fun WidgetEditor(controller: StudioController, palette: com.aura.core.model.theme.Palette, layer: LayerSpec, spec: WidgetSpec) {
    val context = LocalContext.current
    fun update(label: String, key: String, change: (WidgetSpec) -> WidgetSpec) =
        controller.updateContent<LayerContent.Widget>(layer, label, key) { it.copy(widget = change(it.widget)) }
    fun option(label: String, key: String, value: String?) = update(label, "option.$key") { w ->
        w.copy(options = if (value == null) w.options - key else w.options + (key to value))
    }
    AuraListRow(
        widgetTypeLabel(spec.type), subtitle = layerTitle(layer).takeIf { it != widgetTypeLabel(spec.type) },
        leading = { IconBadge(widgetTypeIcon(spec.type), Aura.colors.primary) },
    )
    PanelSection(stringResource(R.string.studio_widget_look)) {
        if (spec.type == WidgetType.Clock) {
            ChoiceChips(
                stringResource(R.string.studio_clock_style), WidgetChoices.clockStyles, spec.option(WidgetOptions.CLOCK_STYLE) ?: "digital",
                { clockStyleLabel(it) }, { option("Clock style", WidgetOptions.CLOCK_STYLE, it) },
            )
        }
        WidgetChoices.variants[spec.type]?.let { variants ->
            ChoiceChips(stringResource(R.string.studio_widget_variant), variants, spec.variant.takeIf { it in variants } ?: "default", { variantLabel(it) }, { v -> update("Widget look", "variant") { it.copy(variant = v) } })
        }
        if (WidgetChoices.variants[spec.type] == null && spec.type != WidgetType.Clock) PanelNote(stringResource(R.string.studio_widget_one_look))
    }
    PanelSection(stringResource(R.string.studio_widget_options)) {
        when (spec.type) {
            WidgetType.Clock -> {
                val h24 = spec.option(WidgetOptions.CLOCK_24H)?.toBooleanStrictOrNull()
                ChoiceChips(
                    stringResource(R.string.studio_clock_format), listOf<Boolean?>(null, true, false), h24,
                    { stringResource(when (it) { null -> R.string.studio_clock_system; true -> R.string.studio_clock_24; false -> R.string.studio_clock_12 }) },
                    { option("Clock format", WidgetOptions.CLOCK_24H, it?.toString()) },
                )
                ToggleRow(stringResource(R.string.studio_clock_seconds), spec.bool(WidgetOptions.CLOCK_SECONDS, false), { option("Seconds", WidgetOptions.CLOCK_SECONDS, it.toString()) })
                ToggleRow(stringResource(R.string.studio_clock_date), spec.bool(WidgetOptions.SHOW_DATE, true), { option("Date", WidgetOptions.SHOW_DATE, it.toString()) })
            }
            WidgetType.Performance -> ChoiceChips(
                stringResource(R.string.studio_perf_graph), WidgetChoices.graphs, spec.option(WidgetOptions.GRAPH) ?: "cpu",
                { stringResource(when (it) { "memory" -> R.string.studio_perf_memory; "network" -> R.string.studio_perf_network; else -> R.string.studio_perf_cpu }) },
                { option("Graph", WidgetOptions.GRAPH, it) },
            )
            WidgetType.AppCategory -> ChoiceChips(
                stringResource(R.string.studio_app_category), AppCategory.entries.filter { it != AppCategory.Other },
                AppCategory.entries.firstOrNull { it.name.equals(spec.option(WidgetOptions.CATEGORY), ignoreCase = true) } ?: AppCategory.Social,
                { categoryLabel(it) }, { option("Category", WidgetOptions.CATEGORY, it.name.lowercase()) },
            )
            WidgetType.Timer -> {
                val minutes = spec.int(WidgetOptions.TIMER_SECONDS, 300) / 60f
                StudioSlider(
                    controller, stringResource(R.string.studio_timer_length), minutes,
                    { m -> option("Timer length", WidgetOptions.TIMER_SECONDS, (m.roundToInt().coerceAtLeast(1) * 60).toString()) },
                    1f..120f, { context.getString(R.string.studio_minutes, it.roundToInt()) },
                )
            }
            else -> Unit
        }
        WidgetChoices.maxItems[spec.type]?.let { (min, max, default) ->
            StudioSlider(
                controller, stringResource(R.string.studio_widget_items), spec.int(WidgetOptions.MAX_ITEMS, default).coerceIn(min, max).toFloat(),
                { v -> option("Items", WidgetOptions.MAX_ITEMS, v.roundToInt().toString()) },
                min.toFloat()..max.toFloat(), { it.roundToInt().toString() }, steps = (max - min - 1).coerceAtLeast(0),
            )
        }
        if (spec.type !in OptionTypes) PanelNote(stringResource(R.string.studio_widget_no_options))
    }
    PanelSection(stringResource(R.string.studio_widget_accent)) {
        ToggleRow(
            stringResource(R.string.studio_widget_own_accent), spec.accent != null,
            { on -> update("Accent", "accent.on") { it.copy(accent = if (on) ColorRef.of(ColorRole.Secondary) else null) } },
            subtitle = stringResource(R.string.studio_widget_accent_note),
        )
        spec.accent?.let { accent ->
            ColorRefRow(stringResource(R.string.studio_widget_accent), accent, palette, { ref -> update("Accent", "accent") { it.copy(accent = ref) } }, onDone = controller::seal, allowAlpha = false)
        }
    }
    PanelSection(stringResource(R.string.studio_widget_shape)) {
        ShapeEditor(
            controller, spec.shape, allowNone = true, noneLabel = stringResource(R.string.studio_shape_theme_default),
            onChange = { s -> update("Widget shape", "shape") { it.copy(shape = s) } },
        )
    }
    PanelSection(stringResource(R.string.studio_widget_surface)) {
        ChoiceChips(
            null, listOf(null) + MaterialRoles.ALL, layer.material,
            { it?.let { r -> materialRoleLabel(r) } ?: stringResource(R.string.studio_material_default) },
            { role -> controller.updateLayer(layer.id, "Widget surface") { it.copy(material = role) } },
        )
        PanelNote(stringResource(R.string.studio_widget_surface_note))
    }
}

private val OptionTypes = setOf(WidgetType.Clock, WidgetType.Performance, WidgetType.AppCategory, WidgetType.Timer) + WidgetChoices.maxItems.keys

@Composable
private fun clockStyleLabel(style: String): String = stringResource(
    when (style) {
        "stacked" -> R.string.studio_clock_stacked
        "orbit" -> R.string.studio_clock_orbit
        "analog" -> R.string.studio_clock_analog
        else -> R.string.studio_clock_digital
    },
)

@Composable
internal fun variantLabel(variant: String): String = stringResource(
    when (variant) {
        "neon-thin" -> R.string.studio_variant_neon_thin
        "aurora" -> R.string.studio_variant_aurora
        "crystal" -> R.string.studio_variant_crystal
        "pearl" -> R.string.studio_variant_pearl
        "world" -> R.string.studio_variant_world
        "animated" -> R.string.studio_variant_animated
        "soft" -> R.string.studio_variant_soft
        "chip" -> R.string.studio_variant_chip
        "pebble" -> R.string.studio_variant_pebble
        "waveform" -> R.string.studio_variant_waveform
        "neon-bar" -> R.string.studio_variant_neon_bar
        "drop" -> R.string.studio_variant_drop
        "ring" -> R.string.studio_variant_ring
        "stack" -> R.string.studio_variant_stack
        "orbs" -> R.string.studio_variant_orbs
        "pebbles" -> R.string.studio_variant_pebbles
        "facet" -> R.string.studio_variant_facet
        "carousel" -> R.string.studio_variant_carousel
        "glow" -> R.string.studio_variant_glow
        "compact" -> R.string.studio_variant_compact
        else -> R.string.studio_variant_standard
    },
)

@Composable
private fun categoryLabel(c: AppCategory): String = stringResource(
    when (c) {
        AppCategory.Communication -> R.string.studio_cat_communication
        AppCategory.Social -> R.string.studio_cat_social
        AppCategory.Media -> R.string.studio_cat_media
        AppCategory.Photos -> R.string.studio_cat_photos
        AppCategory.Games -> R.string.studio_cat_games
        AppCategory.Productivity -> R.string.studio_cat_productivity
        AppCategory.Tools -> R.string.studio_cat_tools
        AppCategory.Travel -> R.string.studio_cat_travel
        AppCategory.News -> R.string.studio_cat_news
        AppCategory.Shopping -> R.string.studio_cat_shopping
        AppCategory.Finance -> R.string.studio_cat_finance
        AppCategory.Health -> R.string.studio_cat_health
        AppCategory.Education -> R.string.studio_cat_education
        AppCategory.System -> R.string.studio_cat_system
        AppCategory.Other -> R.string.studio_cat_other
    },
)

@Composable
internal fun materialRoleLabel(role: String): String = when (role) {
    MaterialRoles.CARD -> stringResource(R.string.studio_mat_role_card)
    MaterialRoles.WIDGET -> stringResource(R.string.studio_mat_role_widget)
    MaterialRoles.PANEL -> stringResource(R.string.studio_mat_role_panel)
    MaterialRoles.NAV -> stringResource(R.string.studio_mat_role_nav)
    MaterialRoles.CHIP -> stringResource(R.string.studio_mat_role_chip)
    MaterialRoles.SHEET -> stringResource(R.string.studio_mat_role_sheet)
    MaterialRoles.DIALOG -> stringResource(R.string.studio_mat_role_dialog)
    MaterialRoles.MENU -> stringResource(R.string.studio_mat_role_menu)
    MaterialRoles.EDGE -> stringResource(R.string.studio_mat_role_edge)
    MaterialRoles.INPUT -> stringResource(R.string.studio_mat_role_input)
    MaterialRoles.BUBBLE -> stringResource(R.string.studio_mat_role_bubble)
    MaterialRoles.ACCENT -> stringResource(R.string.studio_mat_role_accent)
    else -> role
}
