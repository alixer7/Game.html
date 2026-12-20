package com.aura.feature.studio

import android.net.Uri
import com.aura.core.design.scene.SceneContentProvider
import com.aura.core.design.scene.StaticSceneContent
import com.aura.core.system.apps.AppEntry
import kotlinx.coroutines.flow.MutableStateFlow

class FakeStudioHost(override val content: SceneContentProvider = StaticSceneContent) : StudioHost {
    override val apps = MutableStateFlow<List<AppEntry>>(emptyList())
    val documents = mutableMapOf<String, String>()
    var failWrites = false
    var imageResult: String? = "file:///data/studio/images/picked.jpg"
    val importedImages = mutableListOf<String>()
    var widgetPickerOpened = 0

    override suspend fun readText(uri: Uri): String? = documents[uri.toString()]

    override suspend fun writeText(uri: Uri, text: String): Boolean {
        if (failWrites) return false
        documents[uri.toString()] = text
        return true
    }

    override suspend fun importImage(uri: Uri): String? {
        importedImages += uri.toString()
        return imageResult
    }

    override fun addAndroidWidget() { widgetPickerOpened++ }
}
