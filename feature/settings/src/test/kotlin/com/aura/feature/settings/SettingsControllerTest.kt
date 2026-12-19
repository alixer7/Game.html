package com.aura.feature.settings

import android.net.Uri
import com.aura.core.data.ConfigStore
import com.aura.core.data.ThemeLibrary
import com.aura.core.model.config.AuraConfig
import com.aura.core.model.config.GeneralPrefs
import com.aura.core.model.config.LanguagePref
import com.aura.core.model.config.PerformanceProfile
import com.aura.core.model.config.ProviderKind
import com.aura.core.model.config.WeatherSource
import com.aura.core.model.scene.LayerKind
import com.aura.core.model.theme.BuiltInThemes
import com.aura.core.system.capability.Capability
import com.aura.core.system.tasks.ControlOutcome
import com.aura.core.system.tasks.Via
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.launch
import kotlinx.coroutines.test.StandardTestDispatcher
import kotlinx.coroutines.test.TestScope
import kotlinx.coroutines.test.advanceTimeBy
import kotlinx.coroutines.test.advanceUntilIdle
import kotlinx.coroutines.test.runTest
import com.aura.core.system.edge.EdgePanelHosting
import org.junit.After
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertIs
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue

@OptIn(ExperimentalCoroutinesApi::class)
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36])
@GraphicsMode(GraphicsMode.Mode.NATIVE)
class SettingsControllerTest {
    @get:Rule val tmp = TemporaryFolder()
    private var scope: CoroutineScope? = null
    @After fun tearDown() { scope?.cancel() }

    private lateinit var host: FakeSettingsHost
    private lateinit var store: ConfigStore

    private fun TestScope.controller(config: AuraConfig = AuraConfig()): SettingsController {
        host = FakeSettingsHost()
        val dispatcher = StandardTestDispatcher(testScheduler)
        val s = CoroutineScope(SupervisorJob() + dispatcher).also { scope = it }
        var now = 1_766_000_000_000L
        store = ConfigStore(tmp.newFolder("config"), s, io = dispatcher, clock = { now += 1_000; now }, defaults = { config })
        return SettingsController(store, ThemeLibrary(tmp.newFolder("themes")), host, s)
    }

    private fun TestScope.events(c: SettingsController): MutableList<SettingsMessage> {
        val list = mutableListOf<SettingsMessage>()
        scope!!.launch { c.messages.collect { list += it } }
        testScheduler.runCurrent()
        return list
    }

    @Test fun argumentsOpenTheMatchingPage() = runTest {
        val c = controller()
        val events = events(c)
        c.handle("permissions:contacts")
        assertEquals(listOf<SettingsPage>(SettingsPage.Permissions(Capability.Contacts)), c.pages.value)

        c.handle("apps:com.example.maps"); advanceUntilIdle()
        val maps = host.apps.value.first { it.packageName == "com.example.maps" }
        assertEquals(listOf(SettingsPage.Apps, SettingsPage.AppDetail(maps.key)), c.pages.value)
        assertEquals("4.2.1", c.details.value?.versionName, "the detail page loads the app's details")

        c.handle("system:wifi")
        assertEquals(listOf<SettingsPage>(SettingsPage.System), c.pages.value)
        assertEquals(listOf(SystemPage.Wifi), host.openedPages)
        c.handle("system:developer"); advanceUntilIdle()
        assertEquals(SettingsMessage.PageUnavailable, events.last(), "a page the phone lacks is reported, not faked")

        c.handle("luma"); assertEquals(SettingsPage.Assistant, c.page)
        c.handle("weather"); assertEquals(SettingsPage.Weather, c.page)
        c.handle("something-else"); assertNull(c.page)

        c.open(SettingsPage.Appearance); c.open(SettingsPage.Performance)
        assertTrue(c.back()); assertEquals(SettingsPage.Appearance, c.page)
        assertTrue(c.back()); assertNull(c.page)
        c.setQuery("wifi")
        assertTrue(c.back(), "Back first clears the search")
        assertEquals("", c.query.value)
        assertFalse(c.back(), "then leaves Settings")
    }

    @Test fun edgePanelPageAndPinnedAppLookups() = runTest {
        val c = controller(); advanceUntilIdle()
        c.handle("edge")
        assertEquals(listOf<SettingsPage>(SettingsPage.EdgePanel), c.pages.value)

        val maps = assertNotNull(c.appForPackage("com.example.maps"))
        assertTrue(maps.mainProfile)
        assertNull(c.appForPackage("com.example.uninstalled"), "a pinned package that is gone has no entry")
        assertEquals("Work Mail", c.appForPackage("com.example.work")?.label, "a work-only app is still found")

        c.rename(maps, "Atlas"); advanceUntilIdle()
        assertEquals("Atlas", c.labelOf(maps), "the panel's pins use the user's own names")

        assertFalse(c.showEdgePanel(), "nothing to show while the panel is off")
        host.edgePanel.value = EdgePanelHosting.Overlay
        assertTrue(c.showEdgePanel())
        assertEquals(1, host.edgeShown)
    }

    @Test fun tilePageAndAddingTiles() = runTest {
        val c = controller()
        val events = events(c)
        c.handle("tiles")
        assertEquals(listOf<SettingsPage>(SettingsPage.QuickTiles), c.pages.value)
        assertTrue(c.tileRequestSupported)
        c.addTile(2); advanceUntilIdle()
        assertEquals(listOf(2), host.tileRequests)
        assertEquals(SettingsMessage.Tile(TileAddResult.Added), events.last())
        host.tileResult = TileAddResult.AlreadyAdded
        c.addTile(0); advanceUntilIdle()
        assertEquals(SettingsMessage.Tile(TileAddResult.AlreadyAdded), events.last(), "Android's answer is passed on as it is")
    }

    @Test fun searchIgnoresCaseAccentsAndArabicLetterForms() = runTest {
        assertTrue(TextFold.matches("ecole", "École"))
        assertTrue(TextFold.matches("احمد", "أحمد"))
        assertTrue(TextFold.matches("مدرسه", "مدرسة"))
        assertTrue(TextFold.matches("القران", "قارئ القرآن"))
        assertTrue(TextFold.matches("dark mode", "Light or dark · dark mode, night"))
        assertFalse(TextFold.matches("dark wifi", "Light or dark"))

        val c = controller(); advanceUntilIdle()
        c.setAppQuery("ecole"); advanceUntilIdle()
        assertEquals(listOf("École"), c.appList.value.map { it.label })
        c.setAppQuery("القران"); advanceUntilIdle()
        assertEquals(listOf("قارئ القرآن"), c.appList.value.map { it.label })
    }

    @Test fun appFiltersHidingAndRenaming() = runTest {
        val c = controller(); advanceUntilIdle()
        val user = c.appList.value.map { it.label }
        assertFalse("Camera" in user || "Clock" in user, "system apps are not in Your apps")
        assertTrue("Work Mail" in user, "work-profile apps are listed with their own row")

        c.setAppFilter(AppFilter.System); advanceUntilIdle()
        assertEquals(listOf("Camera", "Clock"), c.appList.value.map { it.label })

        val chat = host.apps.value.first { it.label == "Chat" }
        c.update { it.copy(library = it.library.copy(favorites = listOf(chat.key))) }
        c.setHidden(chat, true)
        assertTrue(chat.key in store.current.library.hidden)
        assertTrue(store.current.library.favorites.isEmpty(), "a hidden app leaves the favorites")
        c.setAppFilter(AppFilter.Hidden); advanceUntilIdle()
        assertEquals(listOf("Chat"), c.appList.value.map { it.label })
        c.setHidden(chat, false); advanceUntilIdle()
        assertTrue(c.appList.value.isEmpty())

        c.rename(chat, "  Zebra talk "); c.setAppFilter(AppFilter.User); advanceUntilIdle()
        assertEquals("Zebra talk", store.current.library.labels[chat.key])
        val order = c.appList.value.map { it.label }
        assertTrue(order.indexOf("Chat") > order.indexOf("Work Mail"), "sorted by the name the user gave it: $order")
        c.rename(chat, "Chat")
        assertFalse(chat.key in store.current.library.labels, "renaming back to the real name drops the override")
    }

    @Test fun switchingThemesKeepsTheLayoutUnlessAskedOtherwise() = runTest {
        val start = AuraConfig(theme = BuiltInThemes.pearl())
        val userWidgets = start.theme.scene.pages.flatMap { p -> p.layers.filter { it.kind == LayerKind.Widget }.map { it.id } }
        assertTrue(userWidgets.isNotEmpty())

        val c = controller(start)
        c.applyTheme(BuiltInThemes.OBSIDIAN); advanceUntilIdle()
        val kept = store.current.theme
        assertEquals(BuiltInThemes.OBSIDIAN, kept.id)
        val keptWidgets = kept.scene.pages.flatMap { p -> p.layers.filter { it.kind == LayerKind.Widget }.map { it.id } }
        assertEquals(userWidgets.sorted(), keptWidgets.sorted(), "the user's widgets stay")
        assertTrue(kept.scene.pages.flatMap { it.layers }.any { it.id == "obsidian.bg" }, "the new theme's art comes in")
        assertTrue(c.backups.value.none { it.reason == "before-theme" } && store.backups().none { it.reason == "before-theme" })

        c.update { it.copy(general = it.general.copy(keepLayoutOnThemeChange = false)) }
        c.applyTheme(BuiltInThemes.AURORA); advanceUntilIdle()
        assertEquals(BuiltInThemes.AURORA, store.current.theme.id)
        assertEquals(BuiltInThemes.aurora().scene, store.current.theme.scene, "the theme's own layout replaces it")
        assertTrue(store.backups().any { it.reason == "before-theme" }, "and a backup was kept first")
    }

    @Test fun menuItemsReorderAndOneAlwaysStays() = runTest {
        val c = controller()
        val ids = store.current.contextMenu.items.map { it.id }
        c.moveMenuItem(ids[0], +1)
        assertEquals(listOf(ids[1], ids[0]) + ids.drop(2), store.current.contextMenu.items.map { it.id })
        c.moveMenuItem(ids[1], -5)
        assertEquals(ids[1], store.current.contextMenu.items.first().id, "moves stop at the ends")

        ids.forEach { c.setMenuItemEnabled(it, false) }
        assertEquals(1, store.current.contextMenu.items.count { it.enabled }, "a long press always leads somewhere")
        c.setMenuSpeed(1.5f); assertEquals(1.5f, store.current.contextMenu.speedOverride)
        c.resetMenu(); assertNull(store.current.contextMenu.speedOverride)
        assertEquals(ids, store.current.contextMenu.items.map { it.id })
    }

    @Test fun claudeNeedsConsentAndAPlausibleKey() = runTest {
        val c = controller()
        val events = events(c)
        c.setProvider(ProviderKind.Claude); advanceUntilIdle()
        assertEquals(ProviderKind.Local, store.current.luma.provider.kind, "no Claude without consent")
        c.setProvider(ProviderKind.Claude, consent = true)
        assertEquals(ProviderKind.Claude, store.current.luma.provider.kind)
        assertTrue(store.current.luma.provider.consentGiven)

        c.saveApiKey("too short"); advanceUntilIdle()
        assertNull(host.savedKey); assertEquals(SettingsMessage.KeyInvalid, events.last())
        c.saveApiKey("  sk-ant-api03-abcdefghijklmnopqrstuvwxyz0123456789  "); advanceUntilIdle()
        assertEquals("sk-ant-api03-abcdefghijklmnopqrstuvwxyz0123456789", host.savedKey, "trimmed before saving")
        assertTrue(c.hasApiKey.value); assertEquals(SettingsMessage.KeySaved, events.last())
        c.clearApiKey(); advanceUntilIdle()
        assertNull(host.savedKey); assertFalse(c.hasApiKey.value)

        c.revokeProviderConsent()
        assertEquals(ProviderKind.Local, store.current.luma.provider.kind)
        assertFalse(store.current.luma.provider.consentGiven)
    }

    @Test fun placeSearchWaitsForThePauseAndSavesTheChoice() = runTest {
        val c = controller()
        val events = events(c)
        c.handle("weather")
        c.searchPlaces("A"); advanceUntilIdle()
        assertTrue(host.searches.isEmpty(), "one letter is not searched")
        c.searchPlaces("Am"); advanceTimeBy(200)
        c.searchPlaces("Amm"); advanceTimeBy(SettingsController.PLACE_DEBOUNCE_MS + 10)
        assertEquals(listOf("Amm"), host.searches, "only the last text after the pause is sent")
        val results = assertIs<PlaceSearch.Results>(c.places.value)
        c.choosePlace(results.places.first()); advanceUntilIdle()
        val w = store.current.weather
        assertEquals("Amman, Jordan", w.city); assertEquals(31.95, w.latitude); assertEquals(WeatherSource.City, w.source)
        assertEquals(SettingsMessage.PlaceSaved, events.last())

        host.placeResult = Result.failure(java.io.IOException("offline"))
        c.searchPlaces("Paris"); advanceUntilIdle()
        assertEquals(PlaceSearch.Failed, c.places.value)

        c.useDeviceLocation()
        assertEquals(WeatherSource.Device, store.current.weather.source)
        assertEquals(listOf(Capability.Location), host.requested, "the location permission is asked for")
    }

    @Test fun backupsRestoreExportImportAndReset() = runTest {
        val c = controller(AuraConfig(general = GeneralPrefs(onboardingDone = true, language = LanguagePref.Arabic)))
        val events = events(c)
        c.createBackup(); advanceUntilIdle()
        assertEquals(SettingsMessage.BackupCreated, events.last())
        val manual = c.backups.value.single { it.reason == "manual" }

        c.setProfile(PerformanceProfile.Ultra)
        c.restore(manual); advanceUntilIdle()
        assertEquals(SettingsMessage.Restored, events.last())
        assertEquals(PerformanceProfile.Balanced, store.current.performance.profile)
        assertTrue(c.backups.value.any { it.reason == "before-restore" })

        val uri = Uri.parse("content://test/aura-settings.json")
        c.setProfile(PerformanceProfile.Economy)
        c.export(uri); advanceUntilIdle()
        assertEquals(SettingsMessage.Exported, events.last())
        c.setProfile(PerformanceProfile.Ultra)
        c.import(uri); advanceUntilIdle()
        assertEquals(SettingsMessage.Imported, events.last())
        assertEquals(PerformanceProfile.Economy, store.current.performance.profile)

        host.files[uri.toString()] = "{ not json"
        c.import(uri); advanceUntilIdle()
        assertEquals(SettingsMessage.ImportFailed, events.last())
        assertEquals(PerformanceProfile.Economy, store.current.performance.profile, "a bad file changes nothing")

        c.setProfile(PerformanceProfile.Ultra)
        c.resetAll(); advanceUntilIdle()
        assertEquals(SettingsMessage.ResetDone, events.last())
        assertTrue(store.current.general.onboardingDone, "reset does not repeat the first-run setup")
        assertEquals(LanguagePref.Arabic, store.current.general.language)
        assertTrue(store.backups().any { it.reason == "before-reset" })
        assertFalse(c.busy.value)
    }

    @Test fun rootIsOnlyTurnedOnWhenSuAgrees() = runTest {
        val c = controller()
        val events = events(c)
        c.setRoot(true); advanceUntilIdle()
        assertFalse(store.current.privileged.useRoot)
        assertEquals(SettingsMessage.RootDenied, events.last())
        host.rootAnswer = true
        c.setRoot(true); advanceUntilIdle()
        assertTrue(store.current.privileged.useRoot)
        c.setRoot(false); advanceUntilIdle()
        assertFalse(store.current.privileged.useRoot)
        assertEquals(3, host.rootCalls)
    }

    @Test fun appControlsReportWhatActuallyHappened() = runTest {
        val c = controller()
        val events = events(c)
        val notes = host.apps.value.first { it.label == "Notes" }
        c.openApp(notes); advanceUntilIdle()
        assertEquals(true, c.details.value?.backgroundAllowed)

        c.forceStop(notes); advanceUntilIdle()
        assertEquals(listOf("com.example.notes" to true), host.stops, "the dialog's confirmation is passed on")
        assertEquals(SettingsMessage.Control("Notes", AppControl.ForceStop, ControlOutcome.Done(Via.Shizuku)), events.last())

        c.setBackgroundAllowed(notes, false); advanceUntilIdle()
        assertEquals(false, c.details.value?.backgroundAllowed)

        host.controlOutcome = ControlOutcome.NeedsCapability(Capability.Shizuku)
        c.setBackgroundAllowed(notes, true); advanceUntilIdle()
        assertEquals(false, c.details.value?.backgroundAllowed, "nothing changed, so the switch stays")
        val last = assertIs<SettingsMessage.Control>(events.last())
        assertEquals(ControlOutcome.NeedsCapability(Capability.Shizuku), last.outcome)

        c.launch(notes); c.openAppInfo(notes); c.uninstall(notes)
        assertEquals(listOf("com.example.notes"), host.launched)
        assertEquals(listOf("com.example.notes"), host.uninstalled, "uninstalling goes through Android's own confirmation")
    }

    @Test fun languageAndOnboarding() = runTest {
        val c = controller()
        c.setLanguage(LanguagePref.Arabic)
        assertEquals(LanguagePref.Arabic, store.current.general.language)
        assertEquals(listOf(LanguagePref.Arabic), host.languages)
        assertFalse(store.current.general.onboardingDone)
        c.finishOnboarding()
        assertTrue(store.current.general.onboardingDone)
        assertNotNull(c.about.versionName)
    }
}
