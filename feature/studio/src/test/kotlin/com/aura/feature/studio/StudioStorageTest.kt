package com.aura.feature.studio

import kotlinx.coroutines.test.StandardTestDispatcher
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
import kotlin.test.assertTrue

@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36])
class StudioStorageTest {
    @get:Rule val tmp = TemporaryFolder()
    private val now = 1_766_000_000_000L
    private val hour = 60 * 60_000L

    private fun picture(storage: StudioStorage, name: String, ageMs: Long): File =
        File(storage.imagesDir.apply { mkdirs() }, name).apply {
            writeBytes(byteArrayOf(1, 2, 3))
            setLastModified(now - ageMs)
        }

    @Test fun unusedOldPicturesAreRemovedAndEverythingStillSavedIsKept() = runTest {
        val root = tmp.newFolder("files")
        val storage = StudioStorage(File(root, "studio"), io = StandardTestDispatcher(testScheduler), clock = { now })
        val inConfig = picture(storage, "img-config.jpg", 10 * hour)
        val inBackup = picture(storage, "img-backup.png", 10 * hour)
        val inTemplate = picture(storage, "img-template.jpg", 10 * hour)
        val justAdded = picture(storage, "img-new.jpg", hour)
        val unused = picture(storage, "img-unused.jpg", 10 * hour)
        File(root, "config/backups").mkdirs()
        File(root, "config/aura.json").writeText("""{"uri":"file:///data/files/studio/images/img-config.jpg"}""")
        File(root, "config/backups/aura-1.json").writeText("""{"uri":"file:///data/files/studio/images/img-backup.png"}""")
        File(root, "studio/templates").mkdirs()
        File(root, "studio/templates/t1.json").writeText("""{"uri":"file:///data/files/studio/images/img-template.jpg"}""")
        // Only saved designs count: a note that happens to mention a picture does not keep it.
        File(root, "notes.txt").writeText("img-unused.jpg")

        assertEquals(1, storage.pruneImages(listOf(root)))
        assertTrue(inConfig.exists())
        assertTrue(inBackup.exists())
        assertTrue(inTemplate.exists())
        assertTrue(justAdded.exists())
        assertFalse(unused.exists())
    }

    @Test fun withoutKnownSaveLocationsNothingIsRemoved() = runTest {
        val root = tmp.newFolder("files")
        val storage = StudioStorage(File(root, "studio"), io = StandardTestDispatcher(testScheduler), clock = { now })
        val old = picture(storage, "img-old.jpg", 100 * hour)
        assertEquals(0, storage.pruneImages(emptyList()))
        assertTrue(old.exists())
    }
}
