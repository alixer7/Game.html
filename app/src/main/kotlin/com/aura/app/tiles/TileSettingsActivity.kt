package com.aura.app.tiles

import android.app.Activity
import android.os.Bundle
import com.aura.core.model.action.AuraDestination
import com.aura.core.system.AuraLinks

/**
 * Long-pressing an Aura tile in Quick Settings opens its settings: this forwards to Aura's tile
 * page and closes. It only navigates, so starting it from elsewhere can do nothing more.
 */
class TileSettingsActivity : Activity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        runCatching { startActivity(AuraLinks.intent(this, AuraDestination.Settings, "tiles")) }
        finish()
    }
}
