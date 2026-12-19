package com.aura.feature.edge

import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.LinearGradient
import android.graphics.Paint
import android.graphics.RectF
import android.graphics.Shader
import android.graphics.Typeface
import android.os.Process
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import com.aura.core.system.apps.AppCategory
import com.aura.core.system.apps.AppEntry
import com.aura.core.system.capability.CapStatus
import com.aura.core.system.capability.Capability
import com.aura.core.system.capability.CapabilityInfo
import com.aura.core.system.capability.GrantRoute
import com.aura.core.system.tasks.ControlOutcome
import com.aura.core.system.tasks.Via
import kotlinx.coroutines.flow.MutableStateFlow

/** An in-memory Android for the edge panel: a few apps, the one in front, recents and task control. */
class FakeEdgePanelHost(
    var current: String? = MAPS,
    var running: Set<String>? = setOf(MAPS, CHAT, MUSIC, NOTES),
    var recent: List<String>? = listOf(MAPS, CHAT, OWN, MUSIC, CAMERA, NOTES, MAIL, GONE),
    var floating: Boolean = true,
) : EdgePanelHost {
    companion object {
        const val OWN = "com.aura.launcher"
        const val MAPS = "com.example.maps"
        const val CHAT = "com.example.chat"
        const val MUSIC = "com.example.music"
        const val NOTES = "com.example.notes"
        const val CAMERA = "com.example.camera"
        const val MAIL = "com.example.mail"
        const val QURAN = "com.example.quran"
        /** In usage history but no longer installed. */
        const val GONE = "com.example.gone"
    }

    /** Everything the panel asked Android to do, in order ("force:pkg:confirmed", "minimize", …). */
    val actions = mutableListOf<String>()
    /** What each action answers, by name ("close", "floating", "split", "minimize", "stop_bg", "force"); Done(Shizuku) otherwise. */
    val outcomes = mutableMapOf<String, ControlOutcome>()
    var launchSucceeds = true
    var loads = 0
    var lastRecentLimit = -1

    override val ownPackage = OWN

    private val user = Process.myUserHandle()
    private fun app(pkg: String, label: String, cat: AppCategory = AppCategory.Other) =
        AppEntry(pkg, "$pkg.Main", label, user, 0, true, cat, installedMs = 1_700_000_000_000, updatedMs = 1_700_000_000_000, system = false, suspended = false)

    override val apps = MutableStateFlow(
        listOf(
            app(MAPS, "Maps", AppCategory.Travel),
            app(CHAT, "Chat", AppCategory.Communication),
            app(MUSIC, "Music", AppCategory.Media),
            app(NOTES, "Notes", AppCategory.Productivity),
            app(CAMERA, "Camera", AppCategory.Photos),
            app(MAIL, "Mail", AppCategory.Communication),
            app(QURAN, "قارئ القرآن", AppCategory.Education),
        ),
    )

    private val palette = mapOf(
        MAPS to (0xFF34D399.toInt() to 0xFF0EA5E9.toInt()),
        CHAT to (0xFF60A5FA.toInt() to 0xFF7C3AED.toInt()),
        MUSIC to (0xFFF472B6.toInt() to 0xFFF97316.toInt()),
        NOTES to (0xFFFBBF24.toInt() to 0xFFF59E0B.toInt()),
        CAMERA to (0xFF94A3B8.toInt() to 0xFF334155.toInt()),
        MAIL to (0xFF22D3EE.toInt() to 0xFF2563EB.toInt()),
        QURAN to (0xFF10B981.toInt() to 0xFF065F46.toInt()),
    )

    /** A rounded square with the app's initial: enough to tell apps apart in screenshots. */
    override suspend fun icon(packageName: String, sizePx: Int): ImageBitmap? {
        val (a, b) = palette[packageName] ?: return null
        val bmp = Bitmap.createBitmap(sizePx, sizePx, Bitmap.Config.ARGB_8888)
        val c = Canvas(bmp)
        val p = Paint(Paint.ANTI_ALIAS_FLAG)
        p.shader = LinearGradient(0f, 0f, sizePx.toFloat(), sizePx.toFloat(), a, b, Shader.TileMode.CLAMP)
        val r = sizePx * 0.3f
        c.drawRoundRect(RectF(0f, 0f, sizePx.toFloat(), sizePx.toFloat()), r, r, p)
        p.shader = null
        p.color = 0xFFFFFFFF.toInt()
        p.textSize = sizePx * 0.46f
        p.typeface = Typeface.DEFAULT_BOLD
        p.textAlign = Paint.Align.CENTER
        val label = apps.value.first { it.packageName == packageName }.label
        val y = sizePx / 2f - (p.descent() + p.ascent()) / 2f
        c.drawText(label.take(1), sizePx / 2f, y, p)
        return bmp.asImageBitmap()
    }

    override fun label(packageName: String): String? = null

    override suspend fun currentApp(): String? { loads++; return current }
    override suspend fun recentApps(limit: Int): List<String>? { lastRecentLimit = limit; return recent?.take(limit) }
    override suspend fun runningTasks(): Set<String>? = running

    override fun launch(packageName: String, source: LaunchSource?): Boolean {
        actions += "launch:$packageName"
        return launchSucceeds
    }

    override val floatingSupported: Boolean get() = floating

    private fun record(name: String, packageName: String?, confirmed: Boolean): ControlOutcome {
        actions += listOfNotNull(name, packageName, if (confirmed) "confirmed" else null).joinToString(":")
        return outcomes[name] ?: ControlOutcome.Done(Via.Shizuku)
    }

    override suspend fun openFloating(packageName: String) = record("floating", packageName, false)
    override fun openSplit(packageName: String) = record("split", packageName, false)
    override suspend fun closeTask(packageName: String, confirmed: Boolean) = record("close", packageName, confirmed)
    override fun minimize() = record("minimize", null, false)
    override suspend fun stopBackground(packageName: String, confirmed: Boolean) = record("stop_bg", packageName, confirmed)
    override suspend fun forceStop(packageName: String, confirmed: Boolean) = record("force", packageName, confirmed)
    override fun openAppInfo(packageName: String) { actions += "info:$packageName" }

    override val capabilities = MutableStateFlow(
        Capability.entries.associateWith { CapabilityInfo(it, CapStatus.Missing(), GrantRoute.Runtime(emptyList())) },
    )

    override fun openTaskManager() { actions += "task_manager" }
    override fun openSettings() { actions += "settings" }
    override fun requestCapability(capability: Capability) { actions += "request:${capability.name}" }
}
