package com.aura.core.widgets

import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.Rect
import android.net.Uri
import android.os.Process
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.action.QuickToolId
import com.aura.core.monitor.BatteryHealth
import com.aura.core.monitor.BatteryState
import com.aura.core.monitor.ChargeStatus
import com.aura.core.monitor.CoreSnapshot
import com.aura.core.monitor.CpuSnapshot
import com.aura.core.monitor.MemorySnapshot
import com.aura.core.monitor.NetworkSnapshot
import com.aura.core.monitor.PerformanceSnapshot
import com.aura.core.monitor.PowerSource
import com.aura.core.monitor.Sample
import com.aura.core.monitor.Source
import com.aura.core.monitor.VolumeSample
import com.aura.core.system.apps.AppCategory
import com.aura.core.system.apps.AppEntry
import com.aura.core.system.capability.Capability
import com.aura.core.system.content.AgendaEvent
import com.aura.core.system.content.ContactCard
import com.aura.core.system.content.MediaItem
import com.aura.core.system.device.BatterySummary
import com.aura.core.system.notify.MediaNow
import com.aura.core.system.notify.NotificationItem
import com.aura.core.system.weather.DayForecast
import com.aura.core.system.weather.WeatherReport
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.flowOf
import kotlin.math.sin

/** Test fixture: fixed sample data so widget layouts can be rendered and reviewed. Never shipped. */
class FakeWidgetEnvironment(
    private val now: Long = 1_766_052_000_000L,
    grantAll: Boolean = true,
) : WidgetEnvironment {
    val launched = mutableListOf<String>()
    val navigations = mutableListOf<Pair<AuraDestination, String?>>()
    val requested = mutableListOf<Capability>()
    val savedOptions = mutableMapOf<String, Map<String, String>>()

    override val use24Hour: Boolean = false
    override val battery = MutableStateFlow<BatterySummary?>(BatterySummary(76, true, 31.4f, true))
    override val performance = MutableStateFlow<PerformanceSnapshot?>(
        PerformanceSnapshot(
            atMs = now,
            cpu = CpuSnapshot(34f, (0 until 8).map { CoreSnapshot(it, 20f + it * 6, 1200f + it * 150, 300f, 3200f, true) }, Source.Shizuku, Source.Sysfs),
            gpu = null,
            memory = MemorySnapshot(12L shl 30, 5L shl 30, 2L shl 30, null, null, false),
            storage = null,
            network = NetworkSnapshot(1_250_000f, 84_000f, 0, 0),
            battery = BatteryState(76, ChargeStatus.Charging, PowerSource.Usb, BatteryHealth.Good, 31.4f, 4.21f, 1450f, 6.1f, 212, 4810, 96, 38, false),
            thermal = null,
            alerts = emptyList(),
        ),
    )
    override fun liveHistory(metric: String, windowMs: Long): List<Sample> =
        (0 until 60).map { i -> Sample(now - (60 - i) * 2000L, (45f + 22f * sin(i / 5f) + (i % 7) * 2f).coerceIn(0f, 100f)) }
    override fun monitorWhileVisible(): AutoCloseable = AutoCloseable { }

    override val media = MutableStateFlow<MediaNow?>(MediaNow("com.example.music", "Neon Tides", "Aurora Ensemble", "Night Lights", null, 245_000, 92_000, 0, 1f, true, true, true, true))
    override fun media(command: MediaCommand) = Unit

    override val notificationAccess = MutableStateFlow(grantAll)
    override val notifications = MutableStateFlow(
        listOf(
            note("1", "com.example.chat", "Maya", "Are we still on for dinner at 8?", 4),
            note("2", "com.example.mail", "Design review", "The new home screen deck is ready for comments.", 18),
            note("3", "com.example.cal", "Standup in 10 minutes", "Meeting room 4", 25),
        ),
    )
    private fun note(key: String, pkg: String, title: String, text: String, minutesAgo: Int) = NotificationItem(
        key, pkg, title, text, null, now - minutesAgo * 60_000L, null, ongoing = false, clearable = true,
        conversation = false, groupSummary = false, smallIcon = null, largeIcon = null, actions = emptyList(), contentIntent = null,
    )
    override fun openNotification(item: NotificationItem) = Unit
    override fun dismissNotification(item: NotificationItem) { notifications.value = notifications.value - item }

    private val user = Process.myUserHandle()
    private fun app(pkg: String, label: String, cat: AppCategory) = AppEntry(pkg, "$pkg.Main", label, user, 0, true, cat, 0, 0, false, false)
    override val apps = MutableStateFlow(
        listOf(
            app("com.example.chat", "Chat", AppCategory.Communication), app("com.example.mail", "Mail", AppCategory.Communication),
            app("com.example.social", "Circle", AppCategory.Social), app("com.example.photo", "Lens", AppCategory.Social),
            app("com.example.video", "Stream", AppCategory.Social), app("com.example.forum", "Forum", AppCategory.Social),
            app("com.example.music", "Tunes", AppCategory.Media), app("com.example.maps", "Atlas", AppCategory.Travel),
            app("com.example.notes", "Notebook", AppCategory.Productivity), app("com.example.bank", "Ledger", AppCategory.Finance),
        ),
    )
    override suspend fun appIcon(entry: AppEntry, sizePx: Int): ImageBitmap = icon(entry.label, sizePx)
    override fun appLabel(entry: AppEntry): String = entry.label
    override fun launch(entry: AppEntry, bounds: Rect?) { launched += entry.packageName }
    val appActions = mutableListOf<String>()
    override fun showAppActions(entry: AppEntry) { appActions += entry.packageName }
    override fun category(entry: AppEntry): AppCategory = entry.category
    override val dockApps: StateFlow<List<AppEntry>> = MutableStateFlow(apps.value.take(5))

    private val contacts = listOf("Maya Haddad", "Omar Khalil", "Lina Park", "Sam Rivera", "Noor Aziz", "Jon Bell").mapIndexed { i, n ->
        ContactCard(i.toLong(), "k$i", n, null, true, "+1555010$i")
    }
    private fun <T> gated(capability: Capability, value: T): Flow<WidgetData<T>> =
        flowOf(if (notificationAccess.value) WidgetData.Ready(value) else WidgetData.NeedsCapability(capability))
    override fun favoriteContacts() = gated(Capability.Contacts, contacts)
    override suspend fun contactPhoto(contact: ContactCard, sizePx: Int): ImageBitmap? = null
    override fun agenda(days: Int) = gated(Capability.Calendar, listOf(
        AgendaEvent(1, "Design review", now + 2 * 3_600_000L, now + 3 * 3_600_000L, false, "Studio", 0xFF7C5CFF.toInt()),
        AgendaEvent(2, "Lunch with Omar", now + 5 * 3_600_000L, now + 6 * 3_600_000L, false, null, 0xFF22D3EE.toInt()),
        AgendaEvent(3, "Gym", now + 26 * 3_600_000L, now + 27 * 3_600_000L, false, null, 0xFF34D399.toInt()),
    ))
    override fun busyDays(year: Int, month: Int) = gated(Capability.Calendar, setOf(3, 9, 12, 18, 22, 27))
    override fun weather(): Flow<WidgetData<WeatherReport>> = flowOf(
        WidgetData.Ready(WeatherReport(now - 600_000, "Lisbon", 18.4, 17.0, 64, 14.0, 2, true, (0 until 7).map { DayForecast("2026-12-${19 + it}", 11.0 + it % 3, 18.0 + it % 4, listOf(0, 2, 3, 61, 2, 0, 71)[it]) })),
    )
    override val weatherMetric = true
    private val files = listOf(
        MediaItem(Uri.parse("content://media/1"), "Quarterly plan.pdf", "application/pdf", 2_400_000, now - 3_600_000, "Documents/", 0, 0),
        MediaItem(Uri.parse("content://media/2"), "Beach.jpg", "image/jpeg", 3_100_000, now - 7_200_000, "DCIM/", 4000, 3000),
        MediaItem(Uri.parse("content://media/3"), "Voice memo.m4a", "audio/mp4", 820_000, now - 86_400_000, "Recordings/", 0, 0),
        MediaItem(Uri.parse("content://media/4"), "Backup.zip", "application/zip", 48_000_000, now - 2 * 86_400_000, "Download/", 0, 0),
    )
    override fun recentFiles(limit: Int) = gated(Capability.Media, files.take(limit))
    override fun recentPhotos(limit: Int) = gated(Capability.Media, (0 until 6).map { MediaItem(Uri.parse("content://media/p$it"), "Photo $it.jpg", "image/jpeg", 1, now, "DCIM/", 100, 100) })
    override suspend fun thumbnail(item: MediaItem, sizePx: Int): ImageBitmap = icon(item.name, sizePx, photo = true)
    override fun openFile(item: MediaItem) = Unit
    override val storage = MutableStateFlow(listOf(VolumeSample("primary", "Internal storage", 256L shl 30, 98L shl 30)))

    override val toggles = MutableStateFlow(
        listOf(QuickToolId.Flashlight, QuickToolId.DoNotDisturb, QuickToolId.InternetPanel, QuickToolId.Screenshot, QuickToolId.TaskManager)
            .mapIndexed { i, t -> ToggleState(t, if (t == QuickToolId.Flashlight || t == QuickToolId.DoNotDisturb) i == 1 else null, available = true) },
    )
    override fun tool(tool: QuickToolId) = Unit
    override val lumaLine = MutableStateFlow<String?>("Your design review starts in 2 hours.")
    override fun openLuma(prompt: String?) = Unit
    override fun navigate(destination: AuraDestination, argument: String?) { navigations += destination to argument }
    override fun requestCapability(capability: Capability) { requested += capability }
    override fun openContact(contact: ContactCard) = Unit
    override fun dial(number: String) = Unit
    override fun openClockApp() = Unit
    override fun openCalendarEvent(event: AgendaEvent?) = Unit
    override fun setSystemTimer(seconds: Int): Boolean = false
    override fun updateWidgetOptions(layerId: String, options: Map<String, String>) { savedOptions[layerId] = options }
    override fun notify(title: String, text: String) = Unit

    private fun icon(seed: String, sizePx: Int, photo: Boolean = false): ImageBitmap {
        val s = sizePx.coerceIn(8, 512)
        val bmp = Bitmap.createBitmap(s, s, Bitmap.Config.ARGB_8888)
        val c = Canvas(bmp)
        val hues = intArrayOf(0xFF22D3EE.toInt(), 0xFF7C5CFF.toInt(), 0xFF34D399.toInt(), 0xFFF472B6.toInt(), 0xFF3B82F6.toInt(), 0xFFF59E0B.toInt())
        val color = hues[(seed.hashCode() and 0x7fffffff) % hues.size]
        val p = Paint(Paint.ANTI_ALIAS_FLAG).apply { this.color = color }
        if (photo) {
            c.drawColor(color)
            p.color = 0x55FFFFFF
            c.drawCircle(s * 0.7f, s * 0.3f, s * 0.14f, p)
            p.color = 0x66000000
            c.drawRect(0f, s * 0.68f, s.toFloat(), s.toFloat(), p)
        } else {
            c.drawRoundRect(0f, 0f, s.toFloat(), s.toFloat(), s * 0.3f, s * 0.3f, p)
            p.color = 0xFFFFFFFF.toInt(); p.textSize = s * 0.48f; p.textAlign = Paint.Align.CENTER
            c.drawText(seed.take(1), s / 2f, s * 0.66f, p)
        }
        return bmp.asImageBitmap()
    }
}
