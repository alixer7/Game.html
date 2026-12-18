package com.aura.core.design.nav

import androidx.compose.runtime.Stable
import androidx.compose.runtime.staticCompositionLocalOf
import com.aura.core.model.action.AuraAction
import com.aura.core.model.action.AuraDestination

/**
 * How features reach each other without depending on each other: every feature asks the
 * navigator, which the app shell implements. Actions configured in themes, menus and widgets
 * ([AuraAction]) are performed here too.
 */
@Stable
interface AuraNavigator {
    fun navigate(destination: AuraDestination, argument: String? = null)

    /** Returns false when there is nothing to go back to. */
    fun back(): Boolean

    fun perform(action: AuraAction)
}

object NoopNavigator : AuraNavigator {
    override fun navigate(destination: AuraDestination, argument: String?) = Unit
    override fun back(): Boolean = false
    override fun perform(action: AuraAction) = Unit
}

val LocalAuraNavigator = staticCompositionLocalOf<AuraNavigator> { NoopNavigator }
