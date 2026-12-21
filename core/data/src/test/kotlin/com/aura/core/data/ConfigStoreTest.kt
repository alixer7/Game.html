package com.aura.core.data

import com.aura.core.model.config.ConfigCodec
import com.aura.core.model.config.LanguagePref
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.test.StandardTestDispatcher
import kotlinx.coroutines.test.TestScope
import kotlinx.coroutines.test.advanceTimeBy
import kotlinx.coroutines.test.runCurrent
import kotlinx.coroutines.test.runTest
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import java.io.File
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertIs
import kotlin.test.assertTrue

@OptIn(ExperimentalCoroutinesApi::class)
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36])
class ConfigStoreTest {
    @get:Rule val tmp = TemporaryFolder()

    private var now = 1_700_000_000_000L
    private fun TestScope.store(dir: File) = ConfigStore(
        dir = dir, scope = backgroundScope, io = StandardTestDispatcher(testScheduler),
        clock = { now }, autosaveDelayMs = 400,
    )

    @Test fun firstRunUsesDefaults() = runTest {
        val s = store(tmp.root)
        assertEquals(LoadReport.Fresh, s.load())
        assertEquals(ConfigCodec.CURRENT_SCHEMA, s.current.schemaVersion)
    }

    @Test fun changesAreSavedAfterTheDebounceAndSurviveARestart() = runTest {
        val s = store(tmp.root)
        s.load()
        s.update { it.copy(general = it.general.copy(language = LanguagePref.Arabic)) }
        advanceTimeBy(200); runCurrent()
        assertFalse(File(tmp.root, ConfigStore.FILE_NAME).exists(), "saved before the debounce elapsed")
        s.update { it.copy(general = it.general.copy(haptics = false)) }
        advanceTimeBy(450); runCurrent()
        assertTrue(File(tmp.root, ConfigStore.FILE_NAME).exists())

        val reopened = store(tmp.root)
        assertEquals(LoadReport.Loaded(1, migrated = false), reopened.load())
        assertEquals(LanguagePref.Arabic, reopened.current.general.language)
        assertFalse(reopened.current.general.haptics)
    }

    @Test fun flushWritesImmediately() = runTest {
        val s = store(tmp.root)
        s.load()
        s.update { it.copy(general = it.general.copy(onboardingDone = true)) }
        s.flush()
        assertTrue(File(tmp.root, ConfigStore.FILE_NAME).readText().contains("\"onboardingDone\": true"))
    }

    @Test fun unversionedFilesAreMigratedWithABackup() = runTest {
        File(tmp.root, ConfigStore.FILE_NAME).writeText("""{"assistant":{"enabled":false,"floating":true},"general":{"haptics":false}}""")
        val s = store(tmp.root)
        val r = s.load()
        assertEquals(LoadReport.Loaded(0, migrated = true), r)
        assertFalse(s.current.luma.enabled)
        assertTrue(s.current.luma.floating)
        assertTrue(s.backups().any { it.reason == "before-migration-v0" })
        assertTrue(File(tmp.root, ConfigStore.FILE_NAME).readText().contains("\"schemaVersion\": ${ConfigCodec.CURRENT_SCHEMA}"))
    }

    @Test fun aDamagedFileIsRecoveredFromTheNewestReadableBackup() = runTest {
        val s = store(tmp.root)
        s.load()
        s.update { it.copy(general = it.general.copy(language = LanguagePref.English)) }
        s.flush()
        s.createBackup("manual")
        File(tmp.root, ConfigStore.FILE_NAME).writeText("{ this is not json")

        val reopened = store(tmp.root)
        val r = reopened.load()
        assertIs<LoadReport.Recovered>(r)
        assertEquals(LanguagePref.English, reopened.current.general.language)
        assertTrue(File(tmp.root, "backups").listFiles()!!.any { it.name.startsWith("damaged-") })
    }

    @Test fun withNoBackupDefaultsAreUsedAndTheDamagedFileIsKept() = runTest {
        File(tmp.root, ConfigStore.FILE_NAME).writeText("[1,2,3]")
        val s = store(tmp.root)
        val r = s.load()
        assertIs<LoadReport.Reset>(r)
        assertTrue(r.damagedCopy!!.readText() == "[1,2,3]")
    }

    @Test fun filesFromANewerAuraAreKept() = runTest {
        File(tmp.root, ConfigStore.FILE_NAME).writeText("""{"schemaVersion":99,"general":{"haptics":false},"futureThing":{"x":1}}""")
        val s = store(tmp.root)
        val r = s.load()
        assertIs<LoadReport.FromNewerVersion>(r)
        assertTrue(r.backup!!.file.readText().contains("futureThing"))
        assertFalse(s.current.general.haptics)
    }

    @Test fun importRestoreAndResetKeepBackups() = runTest {
        val s = store(tmp.root)
        s.load()
        val exported = ConfigCodec.encode(s.current.copy(general = s.current.general.copy(language = LanguagePref.Arabic)))
        assertTrue(s.importJson(exported).isSuccess)
        assertEquals(LanguagePref.Arabic, s.current.general.language)
        assertTrue(s.importJson("not json").isFailure)
        now += 1000
        s.resetToDefaults()
        assertEquals(LanguagePref.System, s.current.general.language)
        val beforeReset = s.backups().first { it.reason == "before-reset" }
        now += 1000
        assertTrue(s.restore(beforeReset))
        assertEquals(LanguagePref.Arabic, s.current.general.language)
    }

    @Test fun backupsArePruned() = runTest {
        val s = store(tmp.root)
        s.load()
        repeat(12) { now += 1000; s.createBackup("b$it") }
        val list = s.backups()
        assertEquals(8, list.size)
        assertEquals("b11", list.first().reason)
    }
}
