package com.aura.app

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.material3.Text
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraBackground
import com.aura.core.design.scene.SceneRenderer
import com.aura.core.design.scene.rememberDayPhase
import com.aura.core.design.scene.rememberParallax
import com.aura.core.design.theme.Aura
import com.aura.core.design.theme.AuraTheme
import com.aura.core.model.theme.BuiltInThemes

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        enableEdgeToEdge()
        super.onCreate(savedInstanceState)
        setContent {
            val theme = remember { BuiltInThemes.default() }
            AuraTheme(theme) {
                val dayPhase by rememberDayPhase()
                AuraBackground(Modifier.fillMaxSize()) {
                    SceneRenderer(theme.scene.pages[theme.scene.homePage], Modifier.fillMaxSize(), parallax = rememberParallax(Aura.quality.parallax), dayPhase = dayPhase)
                    Box(Modifier.statusBarsPadding().padding(24.dp)) { Text("Aura", style = Aura.typography.display) }
                }
            }
        }
    }
}
