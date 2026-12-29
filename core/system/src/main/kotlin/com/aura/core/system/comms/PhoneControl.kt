package com.aura.core.system.comms

import android.Manifest
import android.annotation.SuppressLint
import android.content.ContentValues
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Bundle
import android.provider.BlockedNumberContract
import android.telecom.PhoneAccountHandle
import android.telecom.TelecomManager
import android.telephony.TelephonyManager
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

/** A SIM / calling account the user can choose for a call. */
data class CallAccount(val handle: PhoneAccountHandle, val label: String)

/** Placing calls the user starts, call blocking and voicemail, through Telecom. */
class PhoneControl(context: Context) {
    private val app = context.applicationContext
    private val telecom = app.getSystemService(TelecomManager::class.java)

    val isDefaultDialer: Boolean get() = runCatching { telecom?.defaultDialerPackage == app.packageName }.getOrDefault(false)

    private fun has(permission: String) = app.checkSelfPermission(permission) == PackageManager.PERMISSION_GRANTED

    /**
     * Places a call to [number] (the user pressed call), on the loudspeaker if [speaker]. Returns
     * false without CALL_PHONE; the caller then asks for the permission or offers the system dialer.
     */
    @SuppressLint("MissingPermission")
    fun placeCall(number: String, account: PhoneAccountHandle? = null, speaker: Boolean = false): Boolean {
        if (number.isBlank() || !has(Manifest.permission.CALL_PHONE) || telecom == null) return false
        val extras = Bundle().apply {
            account?.let { putParcelable(TelecomManager.EXTRA_PHONE_ACCOUNT_HANDLE, it) }
            if (speaker) putBoolean(TelecomManager.EXTRA_START_CALL_WITH_SPEAKERPHONE, true)
        }
        return runCatching { telecom.placeCall(Uri.fromParts("tel", number, null), extras) }.isSuccess
    }

    /** The system dialer pre-filled with [number], for when Aura may not place the call itself. */
    fun dialIntent(number: String): Intent = Intent(Intent.ACTION_DIAL, Uri.fromParts("tel", number, null))

    @SuppressLint("MissingPermission")
    fun accounts(): List<CallAccount> {
        if (!has(Manifest.permission.READ_PHONE_STATE) || telecom == null) return emptyList()
        return runCatching {
            telecom.callCapablePhoneAccounts.mapNotNull { h -> telecom.getPhoneAccount(h)?.let { CallAccount(h, it.label?.toString().orEmpty()) } }
        }.getOrDefault(emptyList())
    }

    @SuppressLint("MissingPermission")
    fun voicemailNumber(): String? {
        if (!has(Manifest.permission.READ_PHONE_STATE)) return null
        return runCatching { app.getSystemService(TelephonyManager::class.java)?.voiceMailNumber }.getOrNull()?.takeIf { it.isNotBlank() }
    }

    /** True when Aura may manage the blocked-numbers list (it is the default phone or messaging app). */
    fun canBlock(): Boolean = runCatching { BlockedNumberContract.canCurrentUserBlockNumbers(app) }.getOrDefault(false) &&
        (isDefaultDialer || CommsSystem.get(app).messages.isDefaultApp)

    suspend fun isBlocked(number: String): Boolean = withContext(Dispatchers.IO) {
        canBlock() && runCatching { BlockedNumberContract.isBlocked(app, number) }.getOrDefault(false)
    }

    suspend fun block(number: String): Boolean = withContext(Dispatchers.IO) {
        if (!canBlock() || number.isBlank()) return@withContext false
        runCatching {
            app.contentResolver.insert(BlockedNumberContract.BlockedNumbers.CONTENT_URI, ContentValues().apply {
                put(BlockedNumberContract.BlockedNumbers.COLUMN_ORIGINAL_NUMBER, number)
            }) != null
        }.getOrDefault(false)
    }

    suspend fun unblock(number: String): Boolean = withContext(Dispatchers.IO) {
        if (!canBlock()) return@withContext false
        runCatching { BlockedNumberContract.unblock(app, number) > 0 }.getOrDefault(false)
    }

    suspend fun blocked(): List<String> = withContext(Dispatchers.IO) {
        if (!canBlock()) return@withContext emptyList()
        runCatching {
            app.contentResolver.query(BlockedNumberContract.BlockedNumbers.CONTENT_URI, arrayOf(BlockedNumberContract.BlockedNumbers.COLUMN_ORIGINAL_NUMBER), null, null, null)
                ?.use { c -> buildList { while (c.moveToNext()) c.getString(0)?.let(::add) } }.orEmpty()
        }.getOrDefault(emptyList())
    }

    /** Android's own call settings (ringtone, call forwarding, SIM options). */
    fun callSettingsIntent(): Intent = Intent(TelecomManager.ACTION_SHOW_CALL_SETTINGS)
}
