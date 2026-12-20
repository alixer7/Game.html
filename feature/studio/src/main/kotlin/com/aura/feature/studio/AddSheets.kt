package com.aura.feature.studio

import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.requiredSize
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraBottomSheet
import com.aura.core.design.components.AuraDropdown
import com.aura.core.design.components.MenuEntry
import com.aura.core.design.components.SectionHeader
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.quality.RenderQuality
import com.aura.core.design.scene.SceneContentProvider
import com.aura.core.design.scene.SceneRenderer
import com.aura.core.design.theme.Aura
import com.aura.core.design.theme.AuraTheme
import com.aura.core.model.config.PerformanceProfile
import com.aura.core.model.scene.LayerContent
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.PageSpec
import com.aura.core.model.scene.WidgetType
import com.aura.core.model.theme.ThemeSpec
import com.aura.core.widgets.widgetTypeIcon
import com.aura.core.widgets.widgetTypeLabel
import kotlin.math.min

/** What can be added to a page: elements, Aura's widgets, an Android widget, and element templates. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
internal fun AddElementSheet(controller: StudioController, onDismiss: () -> Unit) {
    val draft by controller.draft.collectAsState()
    val userTemplates by controller.userTemplates.collectAsState()
    var pickingApp by rememberSaveable { mutableStateOf(false) }
    val picture = rememberLauncherForActivityResult(ActivityResultContracts.PickVisualMedia()) { uri ->
        uri?.let { controller.addImage(it, background = false) }
        onDismiss()
    }
    if (pickingApp) {
        AppPickerSheet(controller, onDismiss) { app -> controller.addApp(app.packageName, app.activity, app.label) }
        return
    }
    fun then(action: () -> Unit): () -> Unit = { action(); onDismiss() }
    AuraBottomSheet(onDismissRequest = onDismiss) {
        Column(Modifier.fillMaxWidth().heightIn(max = 640.dp).verticalScroll(rememberScrollState())) {
            Text(stringResource(R.string.studio_add_title), style = Aura.typography.title, color = Aura.colors.onSurface, modifier = Modifier.padding(horizontal = 20.dp))
            SectionHeader(stringResource(R.string.studio_add_elements))
            FlowRow(Modifier.fillMaxWidth().padding(horizontal = 16.dp), horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                AddTile(AuraIcons.Text, stringResource(R.string.studio_add_text), then { controller.addElement(NewElement.Text, "Aura") })
                AddTile(AuraIcons.Shapes, stringResource(R.string.studio_add_shape), then { controller.addElement(NewElement.Shape) })
                AddTile(AuraIcons.Bulb, stringResource(R.string.studio_add_light), then { controller.addElement(NewElement.Light) })
                AddTile(AuraIcons.Image, stringResource(R.string.studio_add_gradient), then { controller.addElement(NewElement.Gradient) })
                AddTile(AuraIcons.Particles, stringResource(R.string.studio_add_effect), then { controller.addElement(NewElement.Effect) })
                AddTile(AuraIcons.Palette, stringResource(R.string.studio_add_artwork), then { controller.addElement(NewElement.Artwork) })
                AddTile(AuraIcons.Camera, stringResource(R.string.studio_add_picture), { picture.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageOnly)) })
                AddTile(AuraIcons.Apps, stringResource(R.string.studio_add_app), { pickingApp = true })
            }
            SectionHeader(stringResource(R.string.studio_add_widgets))
            FlowRow(Modifier.fillMaxWidth().padding(horizontal = 16.dp), horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                WidgetType.entries.forEach { type -> AddTile(widgetTypeIcon(type), widgetTypeLabel(type), then { controller.addWidget(type) }) }
                AddTile(AuraIcons.Widgets, stringResource(R.string.studio_add_android_widget), then { controller.studioHost.addAndroidWidget() })
            }
            val templates = controller.builtInTemplates.filter { it.kind == TemplateKind.Element } + userTemplates.filter { it.kind == TemplateKind.Element }
            SectionHeader(stringResource(R.string.studio_add_templates))
            TemplateRow(controller, draft, templates, onPick = { t -> controller.insertTemplate(t); onDismiss() })
            Box(Modifier.height(16.dp))
        }
    }
}

/** A new page: blank (keeping the current background) or from a page template. */
@Composable
internal fun AddPageSheet(controller: StudioController, onDismiss: () -> Unit) {
    val draft by controller.draft.collectAsState()
    val pageId by controller.pageId.collectAsState()
    val userTemplates by controller.userTemplates.collectAsState()
    val current = remember(draft, pageId) { StudioController.pageOf(draft, pageId) }
    val blank = remember(current) { current.copy(id = "blank", layers = current.layers.filter { it.frame.coversPage && it.isDecorative }) }
    val byTheme = remember { controller.builtInTemplates.filter { it.kind == TemplateKind.Page }.groupBy { it.source } }
    AuraBottomSheet(onDismissRequest = onDismiss) {
        Column(Modifier.fillMaxWidth().heightIn(max = 640.dp).verticalScroll(rememberScrollState())) {
            Text(stringResource(R.string.studio_add_page_title), style = Aura.typography.title, color = Aura.colors.onSurface, modifier = Modifier.padding(horizontal = 20.dp))
            LazyRow(contentPadding = PaddingValues(horizontal = 16.dp, vertical = 10.dp), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                item {
                    PreviewCard(stringResource(R.string.studio_page_blank), stringResource(R.string.studio_page_blank_note), onClick = { controller.addPage(); onDismiss() }) {
                        ScenePreview(draft, blank, Modifier.size(PageCardWidth, PageCardHeight))
                    }
                }
            }
            val mine = userTemplates.filter { it.kind == TemplateKind.Page }
            if (mine.isNotEmpty()) {
                SectionHeader(stringResource(R.string.studio_my_templates))
                TemplateRow(controller, draft, mine) { t -> controller.addPage(t); onDismiss() }
            }
            byTheme.forEach { (themeName, templates) ->
                SectionHeader(themeName)
                // A built-in page previews in the theme it belongs to.
                val source = remember(themeName) { com.aura.core.model.theme.BuiltInThemes.all().firstOrNull { it.name == themeName } ?: draft }
                TemplateRow(controller, source, templates, addAsName = true) { t, name -> controller.addPage(t, name); onDismiss() }
            }
            Box(Modifier.height(16.dp))
        }
    }
}

@Composable
private fun TemplateRow(controller: StudioController, theme: ThemeSpec, templates: List<StudioTemplate>, onPick: (StudioTemplate) -> Unit) =
    TemplateRow(controller, theme, templates, addAsName = false) { t, _ -> onPick(t) }

/** Template cards in a row, each with a live preview; long-press a saved one to delete it. */
@Composable
private fun TemplateRow(controller: StudioController, theme: ThemeSpec, templates: List<StudioTemplate>, addAsName: Boolean, onPick: (StudioTemplate, String?) -> Unit) {
    if (templates.isEmpty()) {
        PanelNote(stringResource(R.string.studio_templates_none))
        return
    }
    LazyRow(contentPadding = PaddingValues(horizontal = 16.dp, vertical = 10.dp), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
        items(templates, key = { it.id }) { t ->
            var menu by remember { mutableStateOf(false) }
            val name = templateName(t)
            Box {
                PreviewCard(
                    name, null,
                    onClick = { onPick(t, if (addAsName) name else null) },
                    onLongClick = if (!t.builtIn) ({ menu = true }) else null,
                ) { TemplatePreview(theme, t) }
                AuraDropdown(menu, { menu = false }, listOf(MenuEntry(stringResource(R.string.studio_template_delete), AuraIcons.Trash, danger = true) { controller.deleteTemplate(t.id) }))
            }
        }
    }
}

private val PageCardWidth: Dp = 96.dp
private val PageCardHeight: Dp = 196.dp

@OptIn(ExperimentalFoundationApi::class)
@Composable
private fun PreviewCard(title: String, subtitle: String?, onClick: () -> Unit, onLongClick: (() -> Unit)? = null, preview: @Composable () -> Unit) {
    Column(
        Modifier
            .width(148.dp)
            .clip(RoundedCornerShape(20.dp))
            .combinedClickable(onClick = onClick, onLongClick = onLongClick)
            .semantics { role = Role.Button }
            .padding(6.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        Box(Modifier.height(PageCardHeight).fillMaxWidth(), contentAlignment = Alignment.Center) { preview() }
        Text(title, style = Aura.typography.label, color = Aura.colors.onSurface, maxLines = 2, overflow = TextOverflow.Ellipsis, textAlign = TextAlign.Center, modifier = Modifier.padding(top = 6.dp))
        if (subtitle != null) Text(subtitle, style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted, maxLines = 2, textAlign = TextAlign.Center)
    }
}

@Composable
private fun TemplatePreview(theme: ThemeSpec, template: StudioTemplate) {
    val page = remember(template) { previewPage(template) }
    if (template.kind == TemplateKind.Page) {
        ScenePreview(theme, page, Modifier.size(PageCardWidth, PageCardHeight))
    } else {
        val ratio = (page.designHeight).coerceIn(0.25f, 1.4f)
        ScenePreview(theme, page, Modifier.size(136.dp, (136.dp * ratio).coerceAtMost(PageCardHeight)), referenceHeightRatio = page.designHeight, safeArea = PaddingValues(0.dp))
    }
}

/** A page that shows a template on its own: page templates as they are, elements with a margin around them. */
internal fun previewPage(template: StudioTemplate): PageSpec {
    var n = 0
    return if (template.kind == TemplateKind.Page) {
        Templates.page(template, "preview", template.name) { "p${n++}" }
    } else {
        val (w, h) = template.size
        val margin = 0.06f
        val empty = PageSpec("preview", template.name, emptyList(), designHeight = h + margin * 2)
        val (page, _) = Templates.insert(empty, template, (1f - w).coerceAtLeast(0f) / 2f, margin) { "p${n++}" }
        page.copy(designHeight = h + margin * 2)
    }
}

/**
 * A still, inexpensive picture of a page in a theme: the scene drawn at phone size with motion
 * off and economy quality, then scaled down. Live widgets are shown as their icons.
 */
@Composable
internal fun ScenePreview(
    theme: ThemeSpec,
    page: PageSpec,
    modifier: Modifier,
    referenceHeightRatio: Float = 2.17f,
    safeArea: PaddingValues = PaddingValues(top = 64.dp, bottom = 104.dp),
) {
    val shape = RoundedCornerShape(14.dp)
    BoxWithConstraints(modifier.clip(shape).border(1.dp, Aura.colors.outline.copy(alpha = 0.6f), shape), contentAlignment = Alignment.Center) {
        val refW = 360.dp
        val refH = refW * referenceHeightRatio
        val scale = min(maxWidth / refW, maxHeight / refH)
        Box(Modifier.requiredSize(refW, refH).graphicsLayer { scaleX = scale; scaleY = scale }) {
            AuraTheme(theme, quality = PreviewQuality, reduceMotion = true) {
                Box(Modifier.fillMaxSize().background(Aura.colors.background)) {
                    SceneRenderer(page, Modifier.fillMaxSize(), content = PreviewContent, editing = true, provideBackdrop = false, safeArea = safeArea)
                }
            }
        }
    }
}

private val PreviewQuality = RenderQuality.forProfile(PerformanceProfile.Economy)

/** Widgets and apps in previews: their icon on the layer's own surface, so nothing live runs. */
private object PreviewContent : SceneContentProvider {
    @Composable override fun Widget(layer: LayerSpec, content: LayerContent.Widget, modifier: Modifier) = PreviewGlyph(widgetTypeIcon(content.widget.type), modifier)
    @Composable override fun App(layer: LayerSpec, content: LayerContent.App, modifier: Modifier) = PreviewGlyph(AuraIcons.Apps, modifier)
    @Composable override fun AppWidget(layer: LayerSpec, content: LayerContent.AppWidget, modifier: Modifier) = PreviewGlyph(AuraIcons.Widgets, modifier)
}

@Composable
private fun PreviewGlyph(icon: ImageVector, modifier: Modifier) {
    Box(modifier.background(Aura.colors.surface.copy(alpha = 0.55f), RoundedCornerShape(24.dp)), contentAlignment = Alignment.Center) {
        Icon(icon, null, Modifier.size(48.dp), tint = Aura.colors.primary)
    }
}

@Composable
private fun AddTile(icon: ImageVector, label: String, onClick: () -> Unit) {
    Column(
        Modifier
            .width(92.dp)
            .clip(RoundedCornerShape(20.dp))
            .background(Aura.colors.surface.copy(alpha = 0.55f))
            .clickable(role = Role.Button, onClick = onClick)
            .padding(vertical = 12.dp, horizontal = 6.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        Icon(icon, null, Modifier.size(26.dp), tint = Aura.colors.primary)
        Text(label, style = Aura.typography.caption, color = Aura.colors.onSurface, maxLines = 2, overflow = TextOverflow.Ellipsis, textAlign = TextAlign.Center, modifier = Modifier.padding(top = 6.dp))
    }
}

/** A built-in template's name in the user's language; saved templates keep the name they were given. */
@Composable
internal fun templateName(t: StudioTemplate): String {
    if (!t.builtIn) return t.name
    val res = when (t.id.removePrefix("builtin.element.").removePrefix("builtin.page.")) {
        "hero-clock" -> R.string.studio_tpl_hero_clock
        "greeting-weather" -> R.string.studio_tpl_greeting_weather
        "media-battery" -> R.string.studio_tpl_media_battery
        "glass-dock" -> R.string.studio_tpl_glass_dock
        "search-capsule" -> R.string.studio_tpl_search_capsule
        "people" -> R.string.studio_tpl_people
        "focus" -> R.string.studio_tpl_focus
        "storage" -> R.string.studio_tpl_storage
        "photo-blob" -> R.string.studio_tpl_photo_blob
        "assistant" -> R.string.studio_tpl_assistant
        "neon-title" -> R.string.studio_tpl_neon_title
        "light-pool" -> R.string.studio_tpl_light_pool
        "fireflies" -> R.string.studio_tpl_fireflies
        "pearl.today" -> R.string.studio_tpl_page_today
        "pearl.flow" -> R.string.studio_tpl_page_flow
        "obsidian.core" -> R.string.studio_tpl_page_core
        "obsidian.grid" -> R.string.studio_tpl_page_grid
        "aurora.sky" -> R.string.studio_tpl_page_aurora
        "aurora.constellation" -> R.string.studio_tpl_page_constellation
        "organic.garden" -> R.string.studio_tpl_page_garden
        "organic.pebbles" -> R.string.studio_tpl_page_pebbles
        "crystal.prism" -> R.string.studio_tpl_page_prism
        "crystal.facets" -> R.string.studio_tpl_page_facets
        "world.valley" -> R.string.studio_tpl_page_valley
        "world.shore" -> R.string.studio_tpl_page_shore
        else -> null
    }
    return res?.let { stringResource(it) } ?: t.name
}
