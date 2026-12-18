package com.aura.core.data

import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import android.util.AtomicFile
import android.util.Base64
import org.json.JSONObject
import java.io.File
import java.security.KeyStore
import javax.crypto.Cipher
import javax.crypto.KeyGenerator
import javax.crypto.SecretKey
import javax.crypto.spec.GCMParameterSpec

/** Supplies the key that protects stored secrets. */
fun interface KeyProvider {
    fun key(): SecretKey
}

/** A non-exportable AES-256 key held by the Android Keystore (hardware-backed where available). */
class AndroidKeystoreKeyProvider(private val alias: String = "aura.secrets.v1") : KeyProvider {
    override fun key(): SecretKey {
        val ks = KeyStore.getInstance("AndroidKeyStore").apply { load(null) }
        (ks.getEntry(alias, null) as? KeyStore.SecretKeyEntry)?.let { return it.secretKey }
        val gen = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore")
        gen.init(
            KeyGenParameterSpec.Builder(alias, KeyProperties.PURPOSE_ENCRYPT or KeyProperties.PURPOSE_DECRYPT)
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
                .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
                .setKeySize(256)
                .build(),
        )
        return gen.generateKey()
    }
}

/**
 * Small encrypted key-value store for credentials (for example an AI provider API key). Values are
 * sealed with AES-GCM under a Keystore key and never leave the device; the file is excluded from
 * cloud backup and device transfer. If the key is lost (app data restored elsewhere, Keystore
 * reset), unreadable values are reported as absent so the user is simply asked again.
 */
class SecretStore(private val file: File, private val keys: KeyProvider) {
    private val lock = Any()

    fun put(name: String, value: String) = synchronized(lock) {
        val all = readAll()
        all.put(name, seal(value))
        writeAll(all)
    }

    fun get(name: String): String? = synchronized(lock) {
        val sealed = readAll().optString(name, "").ifEmpty { return null }
        runCatching { open(sealed) }.getOrNull()
    }

    fun contains(name: String): Boolean = get(name) != null

    fun remove(name: String) = synchronized(lock) {
        val all = readAll()
        if (all.remove(name) != null) writeAll(all)
    }

    fun names(): Set<String> = synchronized(lock) { readAll().keys().asSequence().toSet() }

    private fun seal(value: String): String {
        val cipher = Cipher.getInstance(TRANSFORMATION)
        cipher.init(Cipher.ENCRYPT_MODE, keys.key())
        val iv = cipher.iv
        val ct = cipher.doFinal(value.toByteArray(Charsets.UTF_8))
        return Base64.encodeToString(byteArrayOf(VERSION) + iv + ct, Base64.NO_WRAP)
    }

    private fun open(sealed: String): String {
        val raw = Base64.decode(sealed, Base64.NO_WRAP)
        require(raw.isNotEmpty() && raw[0] == VERSION) { "unknown secret format" }
        val iv = raw.copyOfRange(1, 1 + IV_BYTES)
        val ct = raw.copyOfRange(1 + IV_BYTES, raw.size)
        val cipher = Cipher.getInstance(TRANSFORMATION)
        cipher.init(Cipher.DECRYPT_MODE, keys.key(), GCMParameterSpec(128, iv))
        return String(cipher.doFinal(ct), Charsets.UTF_8)
    }

    private fun readAll(): JSONObject = runCatching {
        JSONObject(String(AtomicFile(file).readFully(), Charsets.UTF_8))
    }.getOrElse { JSONObject() }

    private fun writeAll(obj: JSONObject) {
        file.parentFile?.mkdirs()
        val af = AtomicFile(file)
        val out = af.startWrite()
        try {
            out.write(obj.toString().toByteArray(Charsets.UTF_8))
            af.finishWrite(out)
        } catch (t: Throwable) {
            af.failWrite(out); throw t
        }
    }

    private companion object {
        const val TRANSFORMATION = "AES/GCM/NoPadding"
        const val IV_BYTES = 12
        const val VERSION: Byte = 1
    }
}
