package com.aura.app

import android.app.Application
import android.content.Context
import androidx.lifecycle.DefaultLifecycleObserver
import androidx.lifecycle.LifecycleOwner
import androidx.lifecycle.ProcessLifecycleOwner
import com.aura.app.comms.CommsIntents
import com.aura.core.system.comms.CommsRouting

/** Aura's process: owns the [AuraGraph] and starts or quiets shared services with the app's visibility. */
class AuraApp : Application() {
    val graph: AuraGraph by lazy { AuraGraph(this) }

    override fun onCreate() {
        super.onCreate()
        CommsRouting.intents = CommsIntents
        graph.start()
        ProcessLifecycleOwner.get().lifecycle.addObserver(object : DefaultLifecycleObserver {
            override fun onStart(owner: LifecycleOwner) = graph.onForeground()
            override fun onStop(owner: LifecycleOwner) = graph.onBackground()
        })
    }

    override fun onTrimMemory(level: Int) {
        super.onTrimMemory(level)
        graph.trimMemory(level)
    }
}

val Context.auraGraph: AuraGraph get() = (applicationContext as AuraApp).graph
