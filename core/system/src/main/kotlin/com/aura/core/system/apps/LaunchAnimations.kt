package com.aura.core.system.apps

import android.app.ActivityOptions
import android.content.Context
import android.graphics.Rect
import android.os.Bundle
import android.view.View
import com.aura.core.model.theme.AppLaunchStyle
import com.aura.core.system.R

/**
 * How an app opens from Aura (home screen, library, edge panel), using only what Android honours
 * for a launcher:
 *
 *  - Zoom, scale from card and clip reveal grow the app out of the tapped element through
 *    `ActivityOptions.makeScaleUpAnimation` / `makeClipRevealAnimation` (Android's own timing);
 *    without an element on screen they fall back to Aura's zoom animation.
 *  - Fade, slide up and depth are Aura's own window animations in three speeds, since Android
 *    gives no way to stretch an animation's duration at launch time.
 *
 * Android may still draw its own transition (gesture navigation, some manufacturer skins), and
 * system-wide animation scale applies on top: these are requests, which the user is told.
 */
object LaunchAnimations {
    enum class Speed { Fast, Normal, Slow }

    fun speed(multiplier: Float): Speed = when {
        multiplier >= 1.35f -> Speed.Fast
        multiplier <= 0.75f -> Speed.Slow
        else -> Speed.Normal
    }

    /** True when [style]'s timing follows the speed setting (the others use Android's timing). */
    fun followsSpeed(style: AppLaunchStyle): Boolean = style in setOf(AppLaunchStyle.Fade, AppLaunchStyle.SlideUp, AppLaunchStyle.Depth)

    /**
     * Options for `startActivity` / `LauncherApps.startMainActivity`, or null for the system's own
     * transition ([AppLaunchStyle.System], reduced motion). [bounds] are in [source]'s coordinates.
     */
    fun options(
        context: Context,
        style: AppLaunchStyle,
        speedMultiplier: Float = 1f,
        source: View? = null,
        bounds: Rect? = null,
        reduceMotion: Boolean = false,
    ): Bundle? {
        if (reduceMotion || style == AppLaunchStyle.System) return null
        val s = speed(speedMultiplier)
        val from = bounds?.takeIf { source != null && it.width() > 0 && it.height() > 0 }
        fun custom(enter: Int, exit: Int) = ActivityOptions.makeCustomAnimation(context, enter, exit).toBundle()
        return when (style) {
            AppLaunchStyle.System -> null
            AppLaunchStyle.Fade -> custom(fade(s), hold(s))
            AppLaunchStyle.SlideUp -> custom(slide(s), hold(s))
            AppLaunchStyle.Depth -> custom(depthIn(s), depthOut(s))
            // Zoom grows from the touch point (the element's centre), scale-from-card from its whole shape.
            AppLaunchStyle.Zoom -> if (from != null) {
                ActivityOptions.makeScaleUpAnimation(source, from.centerX(), from.centerY(), 1, 1).toBundle()
            } else custom(zoom(s), hold(s))
            AppLaunchStyle.ScaleFromCard -> if (from != null) {
                ActivityOptions.makeScaleUpAnimation(source, from.left, from.top, from.width(), from.height()).toBundle()
            } else custom(zoom(s), hold(s))
            AppLaunchStyle.ClipReveal -> if (from != null) {
                ActivityOptions.makeClipRevealAnimation(source, from.left, from.top, from.width(), from.height()).toBundle()
            } else custom(zoom(s), hold(s))
        }
    }

    private fun fade(s: Speed) = when (s) { Speed.Fast -> R.anim.aura_launch_fade_fast; Speed.Normal -> R.anim.aura_launch_fade_normal; Speed.Slow -> R.anim.aura_launch_fade_slow }
    private fun hold(s: Speed) = when (s) { Speed.Fast -> R.anim.aura_launch_hold_fast; Speed.Normal -> R.anim.aura_launch_hold_normal; Speed.Slow -> R.anim.aura_launch_hold_slow }
    private fun slide(s: Speed) = when (s) { Speed.Fast -> R.anim.aura_launch_slide_fast; Speed.Normal -> R.anim.aura_launch_slide_normal; Speed.Slow -> R.anim.aura_launch_slide_slow }
    private fun zoom(s: Speed) = when (s) { Speed.Fast -> R.anim.aura_launch_zoom_fast; Speed.Normal -> R.anim.aura_launch_zoom_normal; Speed.Slow -> R.anim.aura_launch_zoom_slow }
    private fun depthIn(s: Speed) = when (s) { Speed.Fast -> R.anim.aura_launch_depth_in_fast; Speed.Normal -> R.anim.aura_launch_depth_in_normal; Speed.Slow -> R.anim.aura_launch_depth_in_slow }
    private fun depthOut(s: Speed) = when (s) { Speed.Fast -> R.anim.aura_launch_depth_out_fast; Speed.Normal -> R.anim.aura_launch_depth_out_normal; Speed.Slow -> R.anim.aura_launch_depth_out_slow }
}
