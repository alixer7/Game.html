package com.aura.app

import com.aura.app.shell.ShellState
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.config.ContextMenuPrefs
import org.junit.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertNull
import kotlin.test.assertTrue

class ShellStateTest {
    @Test fun pagesStackAboveTabsAndBackUnwindsToHome() {
        val s = ShellState()
        s.navigate(AuraDestination.Library)
        s.navigate(AuraDestination.Search, "maps")
        assertEquals(AuraDestination.Library, s.tab)
        assertEquals(AuraDestination.Search, s.top?.destination)
        assertEquals("maps", s.top?.argument)
        assertTrue(s.back())
        assertNull(s.top)
        assertEquals(AuraDestination.Library, s.tab)
        assertTrue(s.back())
        assertEquals(AuraDestination.Home, s.tab)
        assertFalse(s.back(), "Back at Home does nothing: a launcher never closes")
    }

    @Test fun subDestinationsOpenTheirTabWithASection() {
        val s = ShellState()
        s.navigate(AuraDestination.Dialer, "+15550100")
        assertEquals(AuraDestination.Comms, s.tab)
        assertEquals("dialer:+15550100", s.tabArgument)
        s.navigate(AuraDestination.Permissions)
        assertEquals(AuraDestination.Settings, s.tab)
        assertEquals("permissions", s.tabArgument)
        s.navigate(AuraDestination.Performance)
        assertEquals(AuraDestination.TaskManager, s.top?.destination)
        assertEquals("performance", s.top?.argument)
        s.navigate(AuraDestination.ThemeLibrary)
        assertEquals(AuraDestination.DesignStudio, s.top?.destination)
        assertEquals(2, s.stack.size)
    }

    @Test fun reopeningTheTopPageUpdatesItInsteadOfStacking() {
        val s = ShellState()
        s.navigate(AuraDestination.Search, "a")
        s.navigate(AuraDestination.Search, "ab")
        assertEquals(1, s.stack.size)
        assertEquals("ab", s.top?.argument)
    }

    @Test fun homeSignalsReachTheHomeScreen() {
        val s = ShellState()
        s.navigate(AuraDestination.Home, ContextMenuPrefs.ARRANGE)
        assertEquals(1, s.arrangeSignal)
        s.navigate(AuraDestination.Library)
        s.navigate(AuraDestination.Widgets)
        assertEquals(AuraDestination.Home, s.tab)
        assertEquals(1, s.pickerSignal)
    }

    @Test fun pressingHomeClosesEverythingAndOnlyThenResetsTheHomePage() {
        val s = ShellState()
        s.navigate(AuraDestination.Library)
        s.navigate(AuraDestination.TaskManager)
        s.pressHome()
        assertEquals(AuraDestination.Home, s.tab)
        assertTrue(s.stack.isEmpty())
        assertEquals(0, s.homeSignal, "coming back to Home keeps the page")
        s.pressHome()
        assertEquals(1, s.homeSignal, "Home while at Home returns to the home page")
        s.selectTab(AuraDestination.Home)
        assertEquals(2, s.homeSignal)
    }
}
