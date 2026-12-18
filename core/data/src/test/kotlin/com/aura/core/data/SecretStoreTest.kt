package com.aura.core.data

import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import java.io.File
import javax.crypto.KeyGenerator
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertNull
import kotlin.test.assertTrue

@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36])
class SecretStoreTest {
    @get:Rule val tmp = TemporaryFolder()
    private val key = KeyGenerator.getInstance("AES").apply { init(256) }.generateKey()

    @Test fun valuesRoundTripAndAreNotStoredInPlainText() {
        val f = File(tmp.root, "secrets/s.json")
        val s = SecretStore(f) { key }
        s.put("claude.apiKey", "sk-test-1234567890")
        assertEquals("sk-test-1234567890", s.get("claude.apiKey"))
        assertFalse(f.readText().contains("sk-test"))
        assertEquals(setOf("claude.apiKey"), s.names())
        s.remove("claude.apiKey")
        assertNull(s.get("claude.apiKey"))
    }

    @Test fun aLostKeyMeansTheValueIsAbsent() {
        val f = File(tmp.root, "s.json")
        SecretStore(f) { key }.put("k", "v")
        val other = KeyGenerator.getInstance("AES").apply { init(256) }.generateKey()
        val s = SecretStore(f) { other }
        assertNull(s.get("k"))
        assertFalse(s.contains("k"))
        s.put("k2", "v2")
        assertTrue(s.contains("k2"))
    }
}
