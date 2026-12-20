package com.aura.app.env

import android.app.Activity
import android.graphics.Bitmap
import android.graphics.ImageDecoder
import android.net.Uri
import com.aura.app.AuraGraph
import com.aura.core.design.scene.SceneContentProvider
import com.aura.core.model.action.AuraDestination
import com.aura.core.system.apps.AppEntry
import com.aura.core.widgets.AuraEditorSceneContent
import com.aura.feature.studio.StudioHost
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.withContext
import java.io.File
import java.util.UUID
import kotlin.math.roundToInt

/**
 * The Design Studio over Android: live widgets on the canvas (hosted Android widgets as still
 * pictures, because their one live view stays on Home), the app catalog, theme files through the
 * URIs the system picker grants, and pictures copied into [imagesDir] so that they stay readable
 * after the picker's permission ends.
 */
class AndroidStudioHost(
    private val activity: Activity,
    private val graph: AuraGraph,
    private val imagesDir: File,
    private val navigate: (AuraDestination, String?) -> Unit,
) : StudioHost {
    private val app = activity.applicationContext

    override val content: SceneContentProvider = AuraEditorSceneContent(graph.appWidgetHost)

    override val apps: StateFlow<List<AppEntry>> get() = graph.catalog.apps

    /** Everything Aura saves lives under its private files folder. */
    override val savedDataRoots: List<File> get() = listOf(app.filesDir)

    override suspend fun readText(uri: Uri): String? = withContext(Dispatchers.IO) {
        runCatching {
            app.contentResolver.openInputStream(uri)?.use { input ->
                val bytes = input.readNBytes(MAX_TEXT_BYTES + 1)
                if (bytes.size > MAX_TEXT_BYTES) null else String(bytes, Charsets.UTF_8)
            }
        }.getOrNull()
    }

    override suspend fun writeText(uri: Uri, text: String): Boolean = withContext(Dispatchers.IO) {
        runCatching {
            app.contentResolver.openOutputStream(uri, "wt")?.use { it.write(text.toByteArray(Charsets.UTF_8)) } != null
        }.getOrDefault(false)
    }

    /**
     * Decodes the picture no larger than the screen's longest side (within 1080–3200 px, so a
     * 200 MP photo does not become a 200 MP file), keeps transparency as PNG and stores photos as
     * JPEG. The file is written under a temporary name and renamed, so a failure never leaves a
     * half-written picture behind.
     */
    override suspend fun importImage(uri: Uri): String? = withContext(Dispatchers.IO) {
        val bounds = activity.windowManager.maximumWindowMetrics.bounds
        val longest = maxOf(bounds.width(), bounds.height()).coerceIn(MIN_SIDE_PX, MAX_SIDE_PX)
        runCatching {
            val bitmap = ImageDecoder.decodeBitmap(ImageDecoder.createSource(app.contentResolver, uri)) { decoder, info, _ ->
                val w = info.size.width
                val h = info.size.height
                val k = minOf(1f, longest.toFloat() / maxOf(w, h))
                decoder.setTargetSize(maxOf(1, (w * k).roundToInt()), maxOf(1, (h * k).roundToInt()))
                decoder.allocator = ImageDecoder.ALLOCATOR_SOFTWARE
            }
            val png = bitmap.hasAlpha()
            val name = "img-" + UUID.randomUUID().toString().replace("-", "").take(12) + if (png) ".png" else ".jpg"
            imagesDir.mkdirs()
            val target = File(imagesDir, name)
            val temp = File(imagesDir, "$name.part")
            try {
                temp.outputStream().use { out ->
                    check(bitmap.compress(if (png) Bitmap.CompressFormat.PNG else Bitmap.CompressFormat.JPEG, JPEG_QUALITY, out))
                }
                check(temp.renameTo(target))
            } finally {
                temp.delete()
                bitmap.recycle()
            }
            Uri.fromFile(target).toString()
        }.getOrNull()
    }

    /** Home's widget picker handles binding, permission and configuration; the Studio closes for it. */
    override fun addAndroidWidget() = navigate(AuraDestination.Widgets, null)

    private companion object {
        const val MAX_TEXT_BYTES = 4 * 1024 * 1024
        const val MIN_SIDE_PX = 1080
        const val MAX_SIDE_PX = 3200
        const val JPEG_QUALITY = 90
    }
}
