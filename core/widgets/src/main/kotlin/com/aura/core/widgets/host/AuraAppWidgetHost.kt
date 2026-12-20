package com.aura.core.widgets.host

import android.app.Activity
import android.appwidget.AppWidgetHost
import android.appwidget.AppWidgetHostView
import android.appwidget.AppWidgetManager
import android.appwidget.AppWidgetProviderInfo
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.pm.LauncherApps
import android.graphics.Bitmap
import android.graphics.Canvas
import android.os.Bundle
import android.os.UserHandle
import android.util.SizeF
import android.view.MotionEvent
import android.view.ViewConfiguration
import kotlin.math.abs
import kotlin.math.roundToInt

/** One installed widget provider, as offered in the widget picker. */
data class WidgetProvider(val info: AppWidgetProviderInfo, val label: String, val user: UserHandle) {
    val component: ComponentName get() = info.provider
}

/**
 * Hosts Android home-screen widgets (AppWidgets) on Aura's pages. IDs are allocated per widget
 * placed; binding needs the user's one-time permission (the system dialog), and providers that
 * declare a configuration activity are configured before the widget is added.
 */
class AuraAppWidgetHost(context: Context, hostId: Int = HOST_ID) {
    private val app = context.applicationContext
    val manager: AppWidgetManager = AppWidgetManager.getInstance(app)
    private val host = object : AppWidgetHost(app, hostId) {
        override fun onCreateView(context: Context, appWidgetId: Int, appWidget: AppWidgetProviderInfo?): AppWidgetHostView = AuraHostView(context)
    }
    private var listening = false

    fun startListening() {
        if (listening) return
        // Throws if the system's widget service is unavailable (rare, e.g. during boot).
        listening = runCatching { host.startListening() }.isSuccess
    }

    fun stopListening() {
        if (!listening) return
        runCatching { host.stopListening() }
        listening = false
    }

    fun providers(): List<WidgetProvider> {
        val launcher = app.getSystemService(LauncherApps::class.java)
        val users = runCatching { launcher.profiles }.getOrDefault(listOf(android.os.Process.myUserHandle()))
        val pm = app.packageManager
        return users.flatMap { user ->
            runCatching { manager.getInstalledProvidersForProfile(user) }.getOrDefault(emptyList()).map { info ->
                WidgetProvider(info, runCatching { info.loadLabel(pm) }.getOrNull() ?: info.provider.className, user)
            }
        }.sortedBy { it.label.lowercase() }
    }

    fun allocateId(): Int = host.allocateAppWidgetId()

    fun deleteId(id: Int) { runCatching { host.deleteAppWidgetId(id) } }

    /** Binds directly when the user already allowed Aura to add widgets; otherwise returns false. */
    fun bindIfAllowed(id: Int, provider: WidgetProvider, options: Bundle? = null): Boolean =
        runCatching { manager.bindAppWidgetIdIfAllowed(id, provider.user, provider.component, options) }.getOrDefault(false)

    /** The system dialog asking the user to allow Aura to add this widget. */
    fun bindPermissionIntent(id: Int, provider: WidgetProvider): Intent =
        Intent(AppWidgetManager.ACTION_APPWIDGET_BIND)
            .putExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, id)
            .putExtra(AppWidgetManager.EXTRA_APPWIDGET_PROVIDER, provider.component)
            .putExtra(AppWidgetManager.EXTRA_APPWIDGET_PROVIDER_PROFILE, provider.user)

    fun info(id: Int): AppWidgetProviderInfo? = runCatching { manager.getAppWidgetInfo(id) }.getOrNull()

    fun needsConfiguration(id: Int): Boolean {
        val info = info(id) ?: return false
        if (info.configure == null) return false
        return info.widgetFeatures and AppWidgetProviderInfo.WIDGET_FEATURE_CONFIGURATION_OPTIONAL == 0
    }

    /** Starts the provider's configuration screen; the result arrives in [Activity.onActivityResult]. */
    fun startConfiguration(activity: Activity, id: Int, requestCode: Int): Boolean =
        runCatching { host.startAppWidgetConfigureActivityForResult(activity, id, 0, requestCode, null) }.isSuccess

    /** Reconfiguration of a placed widget, for providers that support it. */
    fun canReconfigure(id: Int): Boolean {
        val info = info(id) ?: return false
        return info.configure != null && info.widgetFeatures and AppWidgetProviderInfo.WIDGET_FEATURE_RECONFIGURABLE != 0
    }

    fun createView(context: Context, id: Int): AuraHostView? {
        val info = info(id) ?: return null
        return runCatching { host.createView(context, id, info) as? AuraHostView }.getOrNull()
    }

    /**
     * The provider's preview picture (or its icon when it has none), drawn no larger than [maxPx]
     * on its longest side. For editors: Android sends a widget's updates to one view only, so a
     * second live view would leave the one on Home frozen. Call off the main thread.
     */
    fun previewBitmap(context: Context, id: Int, maxPx: Int): Bitmap? {
        val info = info(id) ?: return null
        val dpi = context.resources.displayMetrics.densityDpi
        val drawable = runCatching { info.loadPreviewImage(context, dpi) }.getOrNull()
            ?: runCatching { info.loadIcon(context, dpi) }.getOrNull()
            ?: return null
        val w = drawable.intrinsicWidth.takeIf { it > 0 } ?: maxPx
        val h = drawable.intrinsicHeight.takeIf { it > 0 } ?: maxPx
        val k = minOf(1f, maxPx.toFloat() / maxOf(w, h))
        val bw = (w * k).roundToInt().coerceAtLeast(1)
        val bh = (h * k).roundToInt().coerceAtLeast(1)
        return runCatching {
            Bitmap.createBitmap(bw, bh, Bitmap.Config.ARGB_8888).also { bmp ->
                drawable.setBounds(0, 0, bw, bh)
                drawable.draw(Canvas(bmp))
            }
        }.getOrNull()
    }

    /** IDs bound to this host that are not on any page any more (left by crashes or old themes). */
    fun orphanedIds(placed: Set<Int>): List<Int> = runCatching { host.appWidgetIds.filter { it !in placed } }.getOrDefault(emptyList())

    companion object {
        const val HOST_ID = 0x41555241 // "AURA"
    }
}

/**
 * The view a hosted widget draws into. It reports its size to the provider (so responsive widgets
 * pick the right layout) and turns a long press anywhere on the widget into [onLongPress], the
 * same way any launcher lets a widget be moved or removed.
 */
class AuraHostView(context: Context) : AppWidgetHostView(context) {
    var onLongPress: (() -> Unit)? = null
    private var lastSize: Pair<Int, Int>? = null
    private val slop = ViewConfiguration.get(context).scaledTouchSlop
    private var downX = 0f
    private var downY = 0f
    private var longPressed = false
    private val longPressRunnable = Runnable {
        if (parent != null && onLongPress != null) {
            longPressed = true
            performHapticFeedback(android.view.HapticFeedbackConstants.LONG_PRESS)
            onLongPress?.invoke()
        }
    }

    override fun onInterceptTouchEvent(ev: MotionEvent): Boolean {
        when (ev.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                longPressed = false
                downX = ev.x; downY = ev.y
                postDelayed(longPressRunnable, ViewConfiguration.getLongPressTimeout().toLong())
            }
            MotionEvent.ACTION_MOVE -> if (abs(ev.x - downX) > slop || abs(ev.y - downY) > slop) removeCallbacks(longPressRunnable)
            MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> removeCallbacks(longPressRunnable)
        }
        // Once the long press fired, the widget's own views get a cancel instead of a click.
        return longPressed
    }

    override fun onTouchEvent(event: MotionEvent): Boolean {
        if (event.actionMasked == MotionEvent.ACTION_UP || event.actionMasked == MotionEvent.ACTION_CANCEL) {
            removeCallbacks(longPressRunnable)
            val handled = longPressed
            longPressed = false
            if (handled) return true
        }
        return longPressed || super.onTouchEvent(event)
    }

    override fun onSizeChanged(w: Int, h: Int, oldw: Int, oldh: Int) {
        super.onSizeChanged(w, h, oldw, oldh)
        if (w <= 0 || h <= 0) return
        val d = resources.displayMetrics.density
        val dp = (w / d).roundToInt() to (h / d).roundToInt()
        val last = lastSize
        if (last != null && abs(last.first - dp.first) < 8 && abs(last.second - dp.second) < 8) return
        lastSize = dp
        runCatching { updateAppWidgetSize(Bundle(), listOf(SizeF(dp.first.toFloat(), dp.second.toFloat()))) }
    }

    override fun onDetachedFromWindow() {
        removeCallbacks(longPressRunnable)
        super.onDetachedFromWindow()
    }
}
