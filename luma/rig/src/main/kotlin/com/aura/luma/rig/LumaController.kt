package com.aura.luma.rig

import kotlin.random.Random

/** Behavioural states of Luma. */
enum class LumaState {
    Hidden, Appearing, Idle, Listening, Thinking, Speaking, Working, Notifying,
    Celebrating, Failing, Warning, Sleeping, Waking, Dragged, Disappearing,
}

/** Everything that can happen to Luma: conversation, system events, touch and task execution. */
sealed interface LumaEvent {
    data object Show : LumaEvent
    data object Hide : LumaEvent

    /** Tap on the character; coordinates in character units relative to the body centre. */
    data class Tap(val x: Float = 0f, val y: Float = 0f) : LumaEvent
    data object DragStart : LumaEvent
    /** Window velocity while dragged, in character units per second. */
    data class DragMove(val vx: Float, val vy: Float) : LumaEvent
    data object DragEnd : LumaEvent

    /** Gaze target (character units relative to the body centre), e.g. the user's finger. */
    data class LookAt(val x: Float, val y: Float) : LumaEvent
    data object LookAway : LumaEvent

    data object ListenStart : LumaEvent
    /** The user finished speaking; Luma thinks about it. */
    data object ListenEnd : LumaEvent
    /** Listening stopped without anything to think about (cancelled, nothing heard). */
    data object ListenCancel : LumaEvent
    data object ThinkStart : LumaEvent
    /** Thinking finished without a reply to speak (e.g. the answer is a card). */
    data object ThinkEnd : LumaEvent

    /**
     * Starts speaking. [voiced] = a TTS engine will report [SpeechAt] / [SpeechDone]; otherwise the
     * mouth follows the estimated timeline (text-only replies) and ends on its own.
     */
    data class Speak(val text: String, val mood: Expression = Expression.Neutral, val rate: Float = 1f, val voiced: Boolean = true) : LumaEvent
    data class SpeechAt(val charIndex: Int) : LumaEvent
    data object SpeechDone : LumaEvent

    data class TaskStart(val label: String = "") : LumaEvent
    data class TaskEnd(val success: Boolean) : LumaEvent

    data class Notify(val urgent: Boolean = false) : LumaEvent
    data object NotifyDone : LumaEvent

    data class Warn(val critical: Boolean = false) : LumaEvent
    data object WarnDone : LumaEvent

    data class Emote(val expression: Expression, val seconds: Float = 2.5f) : LumaEvent
    data class Gesture(val clip: Clip) : LumaEvent
    data class PointAt(val dx: Float, val dy: Float, val seconds: Float = 2.5f) : LumaEvent
    data object PointDone : LumaEvent

    data object Sleep : LumaEvent
    data object Wake : LumaEvent
}

/**
 * Luma's behaviour state machine. Maps events to moods, activities and gestures on the
 * [LumaAnimator], handles timeouts, queued speech, idle behaviours, dozing off and waking up.
 */
class LumaController(
    val animator: LumaAnimator = LumaAnimator(),
    private val random: Random = Random(11),
) {
    var state: LumaState = LumaState.Hidden
        private set
    private var stateTime = 0f
    private var clock = 0f

    /** Seconds of inactivity before Luma dozes off (≤ 0 disables). */
    var sleepAfterSeconds = 180f
    /** Idle fidgets (look around, stretch…). Disabled when the user prefers a calmer assistant. */
    var idleBehaviours = true
    var listener: ((from: LumaState, to: LumaState) -> Unit)? = null

    private var taskActive = false
    private var speechVoiced = true
    private var speechDeadline = 0f
    private var pendingSpeech: LumaEvent.Speak? = null
    private var lingerMood: Expression = Expression.Neutral
    private var lingerUntil = 0f
    private var emoteUntil = 0f
    private var pointUntil = 0f
    private var idleSince = 0f
    private var nextFidget = 7f
    private var tapTimes = ArrayDeque<Float>()
    private var lastTalkLength = 0

    val isVisible: Boolean get() = state != LumaState.Hidden

    init {
        animator.hidden = true
        animator.collapse()
    }

    fun handle(event: LumaEvent) {
        when (event) {
            LumaEvent.Show -> if (state == LumaState.Hidden || state == LumaState.Disappearing) {
                animator.hidden = false
                if (state == LumaState.Hidden) animator.collapse()
                enter(LumaState.Appearing)
            }
            LumaEvent.Hide -> if (state != LumaState.Hidden && state != LumaState.Disappearing) enter(LumaState.Disappearing)

            is LumaEvent.Tap -> onTap(event)
            LumaEvent.DragStart -> if (isVisible && state != LumaState.Disappearing) enter(LumaState.Dragged)
            is LumaEvent.DragMove -> if (state == LumaState.Dragged) animator.setExternalVelocity(event.vx, event.vy)
            LumaEvent.DragEnd -> if (state == LumaState.Dragged) {
                animator.setExternalVelocity(0f, 0f)
                animator.play(Clips.Settle)
                linger(Expression.Happy, 1.6f)
                settle()
            }

            is LumaEvent.LookAt -> animator.lookAt(event.x, event.y)
            LumaEvent.LookAway -> animator.clearLook()

            LumaEvent.ListenStart -> if (canInterrupt()) { wakeIfNeeded(); enter(LumaState.Listening) }
            LumaEvent.ListenEnd -> if (state == LumaState.Listening) enter(LumaState.Thinking)
            LumaEvent.ListenCancel -> if (state == LumaState.Listening) settle()
            LumaEvent.ThinkStart -> if (canInterrupt()) { wakeIfNeeded(); enter(LumaState.Thinking) }
            LumaEvent.ThinkEnd -> if (state == LumaState.Thinking) settle()

            is LumaEvent.Speak -> speak(event)
            is LumaEvent.SpeechAt -> if (state == LumaState.Speaking) animator.syncSpeech(event.charIndex)
            LumaEvent.SpeechDone -> if (state == LumaState.Speaking) finishSpeech()

            is LumaEvent.TaskStart -> {
                taskActive = true
                if (canInterrupt() && state != LumaState.Speaking) { wakeIfNeeded(); enter(LumaState.Working) }
            }
            is LumaEvent.TaskEnd -> {
                taskActive = false
                if (state == LumaState.Hidden || state == LumaState.Disappearing) return
                if (state == LumaState.Speaking) {
                    linger(if (event.success) Expression.Proud else Expression.Sheepish, 3f)
                } else {
                    enter(if (event.success) LumaState.Celebrating else LumaState.Failing)
                }
            }

            is LumaEvent.Notify -> if (canInterrupt() && state != LumaState.Speaking) {
                wakeIfNeeded()
                if (event.urgent) animator.play(Clips.Hop)
                enter(LumaState.Notifying)
            }
            LumaEvent.NotifyDone -> if (state == LumaState.Notifying) settle()

            is LumaEvent.Warn -> if (canInterrupt()) {
                wakeIfNeeded()
                if (event.critical) animator.play(Clips.Shiver)
                enter(LumaState.Warning)
            }
            LumaEvent.WarnDone -> if (state == LumaState.Warning) { linger(Expression.Concerned, 3f); settle() }

            is LumaEvent.Emote -> if (isVisible) {
                lingerMood = event.expression
                lingerUntil = clock + event.seconds
                emoteUntil = lingerUntil
                applyMood()
            }
            is LumaEvent.Gesture -> if (isVisible) animator.play(event.clip)
            is LumaEvent.PointAt -> if (isVisible) {
                animator.pointAt(event.dx, event.dy)
                pointUntil = clock + event.seconds
            }
            LumaEvent.PointDone -> { animator.stopPointing(); pointUntil = 0f }

            LumaEvent.Sleep -> if (state == LumaState.Idle) enter(LumaState.Sleeping)
            LumaEvent.Wake -> if (state == LumaState.Sleeping) enter(LumaState.Waking)
        }
        if (event !is LumaEvent.DragMove && event !is LumaEvent.LookAt && event !is LumaEvent.SpeechAt) idleSince = clock
    }

    fun update(deltaSeconds: Float): LumaPose {
        val dt = deltaSeconds.coerceIn(0f, 0.1f)
        clock += dt
        stateTime += dt
        if (pointUntil in 0.0001f..clock) { animator.stopPointing(); pointUntil = 0f }
        when (state) {
            LumaState.Appearing -> if (stateTime > 0.9f) {
                animator.play(Clips.Wave)
                linger(Expression.Happy, 2.2f)
                settle()
            }
            LumaState.Idle -> idle()
            LumaState.Speaking -> {
                if (!speechVoiced && animator.speechEstimateFinished) finishSpeech()
                else if (speechVoiced && clock > speechDeadline) finishSpeech()
            }
            LumaState.Notifying -> if (stateTime > 7f) settle()
            LumaState.Warning -> if (stateTime > 5f) { linger(Expression.Concerned, 3f); settle() }
            LumaState.Celebrating -> if (stateTime > 2.3f) { linger(Expression.Happy, 4f); settle() }
            LumaState.Failing -> {
                if (stateTime > 0.5f && stateTime - 0.5f < 0.05f && !animator.isPlaying(Clips.Droop)) animator.play(Clips.Droop)
                if (stateTime > 2.6f) { linger(Expression.Sheepish, 3f); settle() }
            }
            LumaState.Waking -> if (stateTime > 1.8f) { linger(Expression.Sleepy, 2.5f); settle() }
            LumaState.Disappearing -> if (stateTime > 0.6f) enter(LumaState.Hidden)
            else -> Unit
        }
        if (lingerUntil > 0f && clock > lingerUntil) {
            lingerUntil = 0f
            lingerMood = Expression.Neutral
            applyMood()
        }
        return animator.update(dt)
    }

    // ---------------------------------------------------------------------------------------- //

    private fun canInterrupt() = state != LumaState.Hidden && state != LumaState.Disappearing && state != LumaState.Dragged

    private fun wakeIfNeeded() {
        if (state == LumaState.Sleeping) animator.play(Clips.Wake, speed = 1.6f)
    }

    private fun onTap(e: LumaEvent.Tap) {
        if (!isVisible || state == LumaState.Disappearing) return
        tapTimes.addLast(clock)
        while (tapTimes.isNotEmpty() && clock - tapTimes.first() > 1.6f) tapTimes.removeFirst()
        when (state) {
            LumaState.Sleeping -> enter(LumaState.Waking)
            LumaState.Idle, LumaState.Thinking, LumaState.Listening -> {
                animator.lookAt(e.x, e.y)
                when {
                    tapTimes.size >= 3 -> { tapTimes.clear(); animator.play(Clips.Hop); emote(Expression.Love, 2.4f) }
                    e.y < -0.42f -> { animator.play(Clips.FinTwitch); emote(Expression.Curious, 1.6f) }
                    else -> { animator.play(Clips.Giggle); emote(Expression.Happy, 1.8f) }
                }
            }
            else -> animator.play(Clips.FinTwitch)
        }
    }

    private fun emote(e: Expression, seconds: Float) {
        lingerMood = e
        lingerUntil = clock + seconds
        emoteUntil = lingerUntil
        applyMood()
    }

    private fun speak(e: LumaEvent.Speak) {
        if (state == LumaState.Hidden || state == LumaState.Disappearing || state == LumaState.Dragged || state == LumaState.Appearing) {
            pendingSpeech = e
            return
        }
        wakeIfNeeded()
        val track = LipSync.build(e.text, e.rate)
        animator.startSpeech(track)
        speechVoiced = e.voiced
        speechDeadline = clock + track.duration * 2f + 4f
        lastTalkLength = e.text.length
        if (e.mood != Expression.Neutral) {
            lingerMood = e.mood
            lingerUntil = clock + track.duration + 2.5f
        }
        enter(LumaState.Speaking)
    }

    private fun finishSpeech() {
        animator.endSpeech()
        animator.stop(Clips.TalkGestures)
        if (lingerMood != Expression.Neutral) lingerUntil = maxOf(lingerUntil, clock + 2f)
        settle()
    }

    private fun linger(e: Expression, seconds: Float) {
        lingerMood = e
        lingerUntil = clock + seconds
    }

    /** Returns to the resting state for the current situation. */
    private fun settle() {
        val next = pendingSpeech
        if (next != null) {
            pendingSpeech = null
            enter(if (taskActive) LumaState.Working else LumaState.Idle)
            speak(next)
            return
        }
        enter(if (taskActive) LumaState.Working else LumaState.Idle)
    }

    private fun idle() {
        if (idleBehaviours && clock >= nextFidget && animator.activeClipNames.isEmpty()) {
            val roll = random.nextFloat()
            val idleFor = clock - idleSince
            val clip = when {
                idleFor > 60f && roll < 0.35f -> Clips.Yawn
                roll < 0.4f -> Clips.LookAround
                roll < 0.7f -> Clips.FinTwitch
                roll < 0.85f -> Clips.Stretch
                roll < 0.95f -> Clips.Nod
                else -> if (animator.reducedMotion) Clips.FinTwitch else Clips.Spin
            }
            animator.play(clip)
            nextFidget = clock + 7f + random.nextFloat() * 9f
        }
        if (sleepAfterSeconds > 0f && clock - idleSince > sleepAfterSeconds) enter(LumaState.Sleeping)
    }

    private fun applyMood() {
        val base = when (state) {
            LumaState.Celebrating -> Expression.Proud
            LumaState.Failing -> Expression.Sad
            LumaState.Warning -> Expression.Warning
            LumaState.Sleeping -> Expression.Asleep
            LumaState.Dragged -> Expression.Excited
            else -> null
        }
        if (base != null && clock >= emoteUntil) animator.setMood(base) else animator.setMood(lingerMood, if (lingerMood == Expression.Neutral) 1f else 0.9f)
    }

    private fun enter(next: LumaState) {
        val prev = state
        if (prev == LumaState.Speaking && next != LumaState.Speaking) {
            animator.endSpeech()
            animator.stop(Clips.TalkGestures)
        }
        if (prev == LumaState.Working && next != LumaState.Working) animator.stop(Clips.Typing)
        state = next
        stateTime = 0f
        animator.activity = when (next) {
            LumaState.Listening -> Expression.Listening
            LumaState.Thinking -> Expression.Thinking
            LumaState.Speaking -> Expression.Speaking
            LumaState.Working -> Expression.Focused
            LumaState.Notifying -> Expression.Presenting
            LumaState.Warning -> Expression.Warning
            LumaState.Sleeping -> Expression.Asleep
            else -> null
        }
        animator.floating = next != LumaState.Sleeping
        when (next) {
            LumaState.Hidden -> { animator.hidden = true; animator.collapse(); animator.stopAllClips() }
            LumaState.Appearing -> { animator.play(Clips.Appear); animator.snapGaze() }
            LumaState.Disappearing -> { animator.hidden = true; animator.play(Clips.Vanish) }
            LumaState.Speaking -> if (lastTalkLength > 40) animator.play(Clips.TalkGestures)
            LumaState.Working -> animator.play(Clips.Typing)
            LumaState.Notifying -> animator.play(Clips.PresentCard)
            LumaState.Celebrating -> animator.play(Clips.Celebrate)
            LumaState.Waking -> animator.play(Clips.Wake)
            LumaState.Dragged -> { animator.stopAllClips(); emoteUntil = 0f }
            LumaState.Idle -> nextFidget = clock + 6f + random.nextFloat() * 6f
            else -> Unit
        }
        if (next == LumaState.Sleeping) { lingerMood = Expression.Neutral; lingerUntil = 0f }
        applyMood()
        if (prev != next) listener?.invoke(prev, next)
    }
}
