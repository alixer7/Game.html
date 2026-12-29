package com.aura.app.luma

import android.content.Context
import android.icu.util.Calendar
import android.telephony.TelephonyManager
import android.text.format.DateFormat
import com.aura.app.AuraGraph
import com.aura.core.assistant.agent.DeskTools
import com.aura.core.assistant.agent.ScreenTools
import com.aura.core.assistant.text.Lang
import com.aura.core.model.config.LumaPrefs
import com.aura.core.system.agent.LumaNotebook
import com.aura.core.system.agent.ScreenControl
import com.aura.core.system.device.PhoneSettings
import java.time.DayOfWeek
import java.util.Locale

/**
 * Everything Luma can see and do on this phone, put together from Aura's services: what she looks
 * things up in ([directory]), her tools ([host]) and what carries out her commands ([handler]).
 */
class LumaPhone(
    context: Context,
    graph: AuraGraph,
    private val prefs: () -> LumaPrefs,
    /** The language of the request being carried out. */
    lang: () -> Lang,
    /** The visible Aura activity, if any: system screens open on top of it. */
    activity: () -> Context? = { null },
    now: () -> Long = System::currentTimeMillis,
) {
    private val app = context.applicationContext
    private val agent get() = prefs().agent

    /** Her own notes and reminders. */
    val notebook = LumaNotebook(app, now)

    val directory = AndroidDeviceDirectory(
        app, graph.config, graph.catalog, graph.capabilities, graph.contacts, graph.media, graph.themes, graph.device, graph.monitor, notebook, graph.calendar, now,
    )

    /** Reading and operating other apps on screen (needs the accessibility service). */
    val screen = ScreenControl(app) { agent.blockedApps }

    private val inApp = InAppActions(app, graph.opener, screen, graph.contacts) { pkg -> agent.screenControl && pkg !in agent.blockedApps }

    val use24h: Boolean get() = DateFormat.is24HourFormat(app)

    val host = AndroidAgentHost(
        desk = DeskTools(
            AndroidDesk(app, directory, notebook, graph.calendar, graph.weather, graph.config, graph.capabilities, lang), directory, { time(now()) }, lang,
            use24h = { use24h }, can = { key -> LumaCapabilities.forKey(key)?.let(graph.capabilities::has) ?: true },
        ),
        screen = ScreenTools(screen, { agent }, lang),
        phone = PhoneTools(
            app, inApp, graph.opener, PhoneSettings(app, graph.privileged.shell, screen, graph.opener) { agent.screenControl }, directory, graph.contacts,
            { time(now()) }, lang, use24h = { use24h },
        ),
    )

    val handler = AndroidActionHandler(
        app, graph.config, graph.themes, graph.catalog, graph.opener, graph.capabilities, graph.tasks, graph.tools, inApp, host, lang, activity, now,
    )

    /** The days off where the user lives, which "on weekdays" and "at the weekend" go by. */
    fun weekend(): Set<DayOfWeek> {
        val sim = app.getSystemService(TelephonyManager::class.java)?.simCountryIso?.takeIf { it.isNotBlank() }
        val week = Calendar.getWeekDataForRegion((sim ?: app.resources.configuration.locales[0].country).uppercase(Locale.ROOT))
        // The calendar counts days from Sunday as 1.
        var day = DayOfWeek.SUNDAY.plus(week.weekendOnset - 1L)
        val last = DayOfWeek.SUNDAY.plus(week.weekendCease - 1L)
        return buildSet { add(day); while (day != last) { day = day.plus(1); add(day) } }
    }
}
