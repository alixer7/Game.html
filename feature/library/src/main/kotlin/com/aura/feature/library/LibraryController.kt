package com.aura.feature.library

import android.content.pm.ShortcutInfo
import android.graphics.Rect
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.graphics.ImageBitmap
import com.aura.core.data.ConfigStore
import com.aura.core.model.action.AuraAction
import com.aura.core.model.config.AppSpace
import com.aura.core.model.config.LibraryPresentation
import com.aura.core.model.config.LibraryPrefs
import com.aura.core.model.config.LibrarySort
import com.aura.core.model.theme.CardArtStyle
import com.aura.core.model.theme.ColorRef
import com.aura.core.system.apps.AppCategory
import com.aura.core.system.apps.AppEntry
import com.aura.core.system.apps.AppUsage
import com.aura.core.system.content.ContactCard
import com.aura.core.system.content.MediaItem
import java.util.UUID

/** What the library needs from Android beyond the shared widget environment (provided by the app). */
interface LibraryHost {
    /** Foreground time per package over the last week; null when usage access is not granted. */
    suspend fun usage(): Map<String, AppUsage>?
    fun requestUsageAccess()
    fun shortcuts(entry: AppEntry): List<ShortcutInfo>
    suspend fun shortcutIcon(shortcut: ShortcutInfo, sizePx: Int): ImageBitmap?
    fun startShortcut(shortcut: ShortcutInfo, bounds: Rect?)
    fun openAppInfo(entry: AppEntry)
    /** Opens the system uninstall confirmation; Android asks the user, Aura never removes apps itself. */
    fun uninstall(entry: AppEntry)
    fun addToHome(entry: AppEntry)
}

/** A setting or Aura tool that search can open. */
data class SettingHit(val title: String, val subtitle: String?, val icon: String, val action: AuraAction)

/** Local sources for universal search; null results mean the permission is missing. */
interface SearchSources {
    suspend fun contacts(query: String, limit: Int): List<ContactCard>?
    suspend fun files(query: String, limit: Int): List<MediaItem>?
}

val LocalLibraryHost = staticCompositionLocalOf<LibraryHost?> { null }
val LocalSearchSources = staticCompositionLocalOf<SearchSources?> { null }

/** Edits the library preferences (autosaved through [ConfigStore]). Keys are [AppEntry.key]. */
class LibraryController(private val store: ConfigStore) {
    val config: kotlinx.coroutines.flow.StateFlow<com.aura.core.model.config.AuraConfig> get() = store.state
    val prefs: LibraryPrefs get() = store.state.value.library
    private fun edit(transform: (LibraryPrefs) -> LibraryPrefs) = store.update { it.copy(library = transform(it.library)) }

    fun setPresentation(p: LibraryPresentation) = edit { it.copy(presentation = p) }
    fun setSort(s: LibrarySort) = edit { it.copy(sort = s) }
    fun setColumns(n: Int) = edit { it.copy(columns = n.coerceIn(1, 3)) }
    fun setShowUsage(show: Boolean) = edit { it.copy(showUsage = show) }
    fun setCardArt(style: CardArtStyle?) = edit { it.copy(cardArt = style) }

    fun toggleFavorite(key: String) = edit { p ->
        p.copy(favorites = if (key in p.favorites) p.favorites - key else p.favorites + key)
    }

    fun moveFavorite(key: String, toIndex: Int) = edit { p ->
        val l = p.favorites.toMutableList()
        if (l.remove(key)) l.add(toIndex.coerceIn(0, l.size), key)
        p.copy(favorites = l)
    }

    fun setHidden(key: String, hidden: Boolean) = edit { p ->
        p.copy(hidden = if (hidden) p.hidden + key else p.hidden - key, favorites = if (hidden) p.favorites - key else p.favorites)
    }

    /** A blank label restores the app's own name. */
    fun rename(key: String, label: String?) = edit { p ->
        p.copy(labels = if (label.isNullOrBlank()) p.labels - key else p.labels + (key to label.trim()))
    }

    /** Null restores the automatic category. */
    fun setCategory(key: String, category: AppCategory?) = edit { p ->
        p.copy(categoryOverrides = if (category == null) p.categoryOverrides - key else p.categoryOverrides + (key to category.name))
    }

    fun addToSpace(spaceId: String, key: String) = edit { p ->
        p.copy(spaces = p.spaces.map { if (it.id == spaceId && key !in it.apps) it.copy(apps = it.apps + key) else it })
    }

    fun removeFromSpace(spaceId: String, key: String) = edit { p ->
        p.copy(spaces = p.spaces.map { if (it.id == spaceId) it.copy(apps = it.apps - key) else it })
    }

    fun createSpace(name: String, icon: String = "spark", accent: ColorRef = ColorRef.Primary): String {
        val id = "s-" + UUID.randomUUID().toString().take(8)
        edit { it.copy(spaces = it.spaces + AppSpace(id, name.trim().ifBlank { "Space" }, icon, accent)) }
        return id
    }

    fun renameSpace(id: String, name: String) = edit { p -> p.copy(spaces = p.spaces.map { if (it.id == id && name.isNotBlank()) it.copy(name = name.trim()) else it }) }
    fun setSpaceStyle(id: String, icon: String, accent: ColorRef) = edit { p -> p.copy(spaces = p.spaces.map { if (it.id == id) it.copy(icon = icon, accent = accent) else it }) }
    fun deleteSpace(id: String) = edit { p -> p.copy(spaces = p.spaces.filterNot { it.id == id }) }
}
