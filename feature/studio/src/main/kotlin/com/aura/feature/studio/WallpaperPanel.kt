package com.aura.feature.studio

import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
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
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.aura.core.artwork.ArtPainters
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.ToggleRow
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura
import com.aura.core.model.scene.EffectKind
import com.aura.core.model.scene.PageSpec

/**
 * Wallpaper Studio: the system wallpaper or the theme's own background, this page's background
 * layers (a multilayer wallpaper: each layer has its own depth and parallax), gradients, pictures,
 * procedural artwork, environmental effects, parallax and time-of-day lighting.
 */
@Composable
internal fun WallpaperPanel(controller: StudioController, dayPhase: Float?, onDayPhase: (Float?) -> Unit) {
    val draft by controller.draft.collectAsState()
    val pageId by controller.pageId.collectAsState()
    val page = remember(draft, pageId) { StudioController.pageOf(draft, pageId) }
    var asBackground by rememberSaveable { mutableStateOf(true) }
    val picture = rememberLauncherForActivityResult(ActivityResultContracts.PickVisualMedia()) { uri ->
        uri?.let { controller.addImage(it, background = true) }
    }
    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState())) {
        PanelSection(stringResource(R.string.studio_wallpaper_source)) {
            ToggleRow(
                stringResource(R.string.studio_use_system_wallpaper), draft.useSystemWallpaper,
                { v -> controller.editTheme("System wallpaper") { it.copy(useSystemWallpaper = v) } },
                subtitle = stringResource(R.string.studio_use_system_wallpaper_note),
            )
        }
        PanelSection(stringResource(R.string.studio_page_background)) {
            val stack = page.drawOrder().asReversed().filter { it.isDecorative }
            if (stack.isEmpty()) PanelNote(stringResource(R.string.studio_background_empty))
            stack.forEach { l ->
                AuraListRow(
                    layerTitle(l),
                    subtitle = kindLabel(l.kind) + " · " + stringResource(R.string.studio_parallax_value, (l.parallax * 100).toInt()),
                    leading = { IconBadge(layerIcon(l), Aura.colors.violet) },
                    trailing = {
                        AuraIconButton(
                            if (l.visible) AuraIcons.Eye else AuraIcons.EyeOff, stringResource(if (l.visible) R.string.studio_hide else R.string.studio_show),
                            { controller.setVisible(l.id, !l.visible) }, size = 40.dp, iconSize = 20.dp,
                        )
                    },
                    onClick = { controller.select(l.id); controller.showModule(StudioModule.Layers) },
                )
            }
            PanelNote(stringResource(R.string.studio_background_layers_note))
            Row(Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 6.dp), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                AuraButton(stringResource(R.string.studio_add_gradient), { controller.addElement(NewElement.Gradient) }, icon = AuraIcons.Image, style = AuraButtonStyle.Tonal, compact = true)
                AuraButton(stringResource(R.string.studio_add_picture), { picture.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageOnly)) }, icon = AuraIcons.Camera, style = AuraButtonStyle.Tonal, compact = true)
            }
            PanelNote(stringResource(R.string.studio_picture_note))
        }
        PanelSection(stringResource(R.string.studio_artwork_gallery)) {
            SegmentedChoice(
                stringResource(R.string.studio_add_as), listOf(true, false), asBackground,
                { stringResource(if (it) R.string.studio_add_as_background else R.string.studio_add_as_decoration) },
            ) { asBackground = it }
            LazyRow(contentPadding = PaddingValues(horizontal = 16.dp, vertical = 8.dp), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                items(ArtPainters.all.keys.toList(), key = { it }) { id ->
                    val preview = remember(id) { PageSpec("art-$id", "", listOf(LayerFactory.artwork("art", id, -100f, seed = 3))) }
                    Column(
                        Modifier.width(96.dp).clip(RoundedCornerShape(16.dp))
                            .clickable(role = Role.Button) { controller.addArtwork(id, asBackground) }.padding(4.dp),
                        horizontalAlignment = Alignment.CenterHorizontally,
                    ) {
                        ScenePreview(draft, preview, Modifier.size(84.dp, 150.dp), safeArea = PaddingValues(0.dp))
                        Text(painterLabel(id), style = Aura.typography.caption, color = Aura.colors.onSurface, maxLines = 2, overflow = TextOverflow.Ellipsis, textAlign = TextAlign.Center, modifier = Modifier.padding(top = 4.dp))
                    }
                }
            }
        }
        PanelSection(stringResource(R.string.studio_effects)) {
            ChoiceChips(null, EffectKind.entries, null, { effectLabel(it) }, { controller.addEffect(it) })
            PanelNote(stringResource(R.string.studio_effects_note))
        }
        PanelSection(stringResource(R.string.studio_depth)) {
            ToggleRow(
                stringResource(R.string.studio_page_parallax), page.parallax,
                { v -> controller.editPage("Page parallax") { it.copy(parallax = v) } },
                subtitle = stringResource(R.string.studio_page_parallax_note),
            )
            ToggleRow(stringResource(R.string.studio_parallax_tilt), draft.motion.parallax, { v -> controller.editTheme("Parallax") { it.copy(motion = it.motion.copy(parallax = v)) } })
            if (draft.motion.parallax) {
                StudioSlider(controller, stringResource(R.string.studio_parallax_strength), draft.motion.parallaxStrength, { v -> controller.editTheme("Parallax strength", "motion.parallaxStrength") { it.copy(motion = it.motion.copy(parallaxStrength = v)) } }, 0f..2f)
            }
        }
        PanelSection(stringResource(R.string.studio_time_of_day)) {
            ToggleRow(
                stringResource(R.string.studio_time_of_day_follow), draft.lighting.timeOfDay,
                { v -> controller.editTheme("Time of day") { it.copy(lighting = it.lighting.copy(timeOfDay = v)) } },
                subtitle = stringResource(R.string.studio_time_of_day_note),
            )
            DayPhaseScrubber(controller, dayPhase, onDayPhase)
        }
        Spacer(Modifier.height(24.dp))
    }
}
