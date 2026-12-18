# Aura Launcher — Development Log

Chronological record of work, decisions and verification results. Newest entries at the bottom.

## 2026-12-18 — Session 1

### Environment findings
* JDK 21, Gradle 8.14.3 available. No Android SDK installed. No `/dev/kvm` (emulator impossible).
* Google Maven (`maven.google.com`) redirects every artifact to `dl.google.com`, which the session's
  network policy blocks → AGP, AndroidX and Compose cannot be resolved until that host is allowed.
* Maven Central and the Gradle plugin portal are reachable.

### Decisions
* D1 — Kotlin + Jetpack Compose, custom design system; AGSL shaders and RenderEffect for effects.
* D2 — Split platform-independent logic into pure-JVM modules (`:core:model`, `:core:assistant`,
  `:luma:rig`) so they can be built and tested without the Android SDK and reused by tools.
* D3 — Luma is a procedural, rigged 2D vector character drawn through an abstract canvas. The same
  painter renders in Compose (app) and Java2D/SVG (asset export), so artwork assets are generated
  from the production rig, not drawn separately.
* D4 — Manual DI (`AuraGraph`) instead of Hilt to avoid annotation processing and keep builds fast.
* D5 — Optional external AI provider uses the official Anthropic Java SDK on the Messages API with a
  manual tool loop, because every tool runs on the phone and sensitive actions need per-action user
  approval; personal data stays on device unless the user enables the provider.
* D6 — minSdk 31 to rely on RenderEffect/blur everywhere and reduce untestable code paths.

### Work log
* Created Gradle skeleton, version catalog, wrapper (8.14.3), architecture and roadmap docs.

### Session 1 (cont.) — Luma rig

- `:luma:rig` (pure JVM): 66 spring-driven channels (`Channel`, `SpringGroup`), `LumaPainter`
  (vector character over the `VectorCanvas` abstraction), 20 `Expression`s, 21 keyframed gesture
  `Clips`, English/Arabic lip-sync (`LipSync`, `VisemeTrack` with char-index resync for TTS range
  callbacks), `LumaAnimator` (mood/activity layering, clips, gaze, pointing, blinking, breathing,
  drag secondary motion, reduced motion) and `LumaController` (15-state behaviour machine with
  queued speech, timeouts, idle fidgets, dozing and waking).
- `:tools:luma-export`: Java2D and SVG back-ends; exports hero renders, expression sheets, SVG
  masters and 18 animated behaviour previews into `luma/artwork/`.
- Art iteration (reviewed renders each pass): fins reshaped from bunny-ear lobes into curled
  petals; eyelid model (upper lid sweeps over a round eye; smile lifts the lower edge); rounder
  "O" mouth; defined hands; light-mode treatment (tinted haze instead of additive glow, contour
  stroke, coloured sparkles).
- Verification: `./gradlew :luma:rig:test` — 21 tests pass (spring stability at 10–120 fps and
  5 s frame gaps, expression continuity, all expressions/clips render with finite geometry in
  three styles, spin never unwinds, blink cadence, determinism, pointing, hide, lip-sync EN/AR,
  controller flows). SVG masters verified by rendering in Chromium.

### Session 1 (cont.) — Shared graphics and assistant core

- `:core:graphics` (pure JVM): the vector canvas abstraction (`VectorCanvas`, `VPath`, `VPaint`,
  gradients, blend modes, blur) moved out of the rig so theme artwork can use the same painters.
- `:core:assistant` (pure JVM, no network, no Android):
  - `text/` — EN/AR normalisation with an index map back to the original text, number words,
    fuzzy matching with Arabic article stemming.
  - `nlu/` — deterministic `IntentParser` (32 intent types, compound commands, EN + Arabic
    dialect phrasing, durations, times of day, file kinds/date ranges). Message bodies are
    recovered from the original utterance so they are sent exactly as written (casing,
    punctuation, ة/أ spelling).
  - `device/` — `DeviceDirectory` (apps, contacts, files, themes, snapshot) and `DeviceSnapshot`
    with nullable fields: unavailable readings stay null and are reported as unavailable.
  - `plan/` — `Action` model with `Risk` (Safe / Undoable / Sensitive), SHA-256 parameter
    fingerprints, `Resolvers` (contacts incl. relation words "mom"/"أمي" and attached Arabic
    prepositions, phone choice, apps with Arabic/generic aliases, themes, date windows) and the
    `Planner`, which turns ambiguity into questions (`Clarify` + `Pending`) instead of guessing.
    Deletes must be narrowed (name/type/date) and are capped at 500 files per approval.
  - `auth/` — `AuthorizationLedger`: approvals bound to the action fingerprint, single use,
    request TTL 120 s, must be used within 30 s, audit trail. Voice "yes" may approve calls and
    messages only; deletions and force stops need a tap.
  - `exec/` — `TaskRunner` (Flow of task events; capability pre-checks; sensitive steps wait for
    approval and re-verify with the ledger right before the handler runs; failures stop the task).
  - `proactive/` — `ProactivePolicy` (battery low/critical/full, temperature and thermal with
    hysteresis, memory and storage with cooldowns, notification bursts) shaped by interruption
    level, quiet hours, fullscreen/game rules, per-app visibility and voice settings.
  - `reply/` — EN/AR phrase bank with speaking-style variants, localised names, status formatter.
  - `provider/` — provider-neutral interface for optional external AI, `ToolBridge` (16 tools that
    map back to intents; file deletion deliberately not exposed) and `ContextSharing` (only the
    data categories the user enabled; contacts/files/notifications off by default).
  - `Assistant` — conversation controller: approvals by voice or card, clarifications, compound
    commands, undo, proactive offers, and the consent-gated provider tool loop (max 4 rounds).
- Verification: `./gradlew :core:assistant:test` — 48 tests pass (parser 11, planner 9,
  authorization/runner 9, proactive policy 6, end-to-end assistant 12 incl. provider fakes).
