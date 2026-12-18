# Aura Launcher — Architecture

Aura is a native Android home launcher written in Kotlin with Jetpack Compose.
This document describes the module layout, the shared visual architecture, the
assistant system and the persistence formats. It is the primary reference for
anyone resuming development.

## 1. Technology stack

| Concern | Choice | Why |
|---|---|---|
| Language | Kotlin 2.4 | Modern, null-safe, coroutines, first-class on Android |
| UI | Jetpack Compose (custom Aura design system on top of foundation) | GPU-accelerated RenderNode pipeline, fine-grained recomposition, easy custom drawing |
| Advanced effects | AGSL `RuntimeShader` (API 33+), `RenderEffect` blur (API 31+) | Shader-based lighting/material effects without a game engine |
| Concurrency | kotlinx.coroutines + Flow | Structured concurrency, lifecycle-aware collection |
| Serialization | kotlinx.serialization JSON | Versioned, human-readable configs, import/export |
| DI | Manual constructor injection through an `AuraGraph` | No annotation processing, fast builds, explicit wiring |
| Persistence | Atomic JSON files + rotating backups (configs), SQLite (time-series history) | Full control over migrations, recovery and export |
| Optional privileged access | Shizuku (ADB-level), root detection | Never required; every feature has a non-root path |
| External AI (optional) | Official Anthropic Java SDK, user-supplied key, explicit consent | Local deterministic engine is the default |
| Testing | JUnit, Robolectric, Compose UI tests, Roborazzi screenshots | Runtime verification of UI and logic on the JVM |

`minSdk 31` (Android 12), `targetSdk 35`. Reference device: Samsung Galaxy S24 Ultra.

## 2. Module layout

```
:app                      Application, HOME activity, navigation shell, DI graph, manifest wiring
:core:model     (JVM)     Versioned config schema, scene graph, themes, materials, lighting,
                          motion, widgets, interactions, migrations, edit history
:core:assistant (JVM)     Luma's brain: EN/AR NLU, dialogue, plans, authorization policy,
                          proactive alert policy, AI provider interface
:core:assistant-claude    Optional external provider (Anthropic Messages API, manual tool loop)
:luma:rig       (JVM)     Luma character rig, expressions, clips, springs, state machine,
                          lip-sync visemes, renderer written against an abstract canvas
:tools:luma-export (JVM)  Renders Luma artwork (PNG/SVG/GIF) from the same painter code
:core:design              Aura design system: theme locals, material system, lighting, motion
                          engine, layer compositor, procedural artwork, components, charts
:core:data                Config repository (atomic store, migrations, backups, autosave),
                          theme library, import/export
:core:system              Apps (LauncherApps), capabilities/permissions, system monitor,
                          process inspection, task/window control, Shizuku/root bridges,
                          notification + media hub
:feature:home             Home pages, living widgets, AppWidget hosting, context menu
:feature:library          App library: cards, lists, categories, spaces, universal search
:feature:files            File manager
:feature:comms            Dialer, call log, contacts, SMS/MMS, in-call UI, telecom/SMS services
:feature:settings         Central settings, permission onboarding, capability center, app manager
:feature:system           Task manager, performance pages, startup manager, edge panel, quick tools,
                          Quick Settings tiles
:feature:studio           Aura Design Studio
:luma:ui                  Compose renderer for the rig, chat UI, floating assistant overlay, voice I/O
```

Dependency rules:

* `:core:model`, `:core:assistant`, `:luma:rig` are pure Kotlin — no Android types. They are unit
  tested on the JVM and reusable by tools.
* Feature modules depend on `:core:*` and `:luma:*`, never on each other. Cross-feature navigation
  goes through `AuraDestination` (in `:core:model`) and the navigator in `:app`.
* Platform services are exposed through interfaces in `:core:system` so features and the assistant
  can be tested with fakes.

## 3. Unified visual architecture

All visual systems share one rendering path: Compose's RenderNode tree, drawn by the hardware
renderer. There is no second engine.

```
Theme (ThemeSpec) ─┬─ Palette (light/dark, neon accents, gradients)
                   ├─ Lighting (glow, ambient lights, edge light, bleed, time-of-day)
                   ├─ Material library (named MaterialSpec roles)
                   ├─ Motion (springs, speed, intensity, categories, transitions)
                   ├─ Typography + default shapes
                   ├─ Scene (pages → layers)
                   └─ Context menu / navigation styles
```

### 3.1 Scene graph (`com.aura.core.model.scene`)

A page is an ordered list of layers. Each layer has kind (background, artwork, light, widget,
interactive, effect, group), a frame (in page-width units, anchored top/center/bottom so layouts
adapt to aspect ratio), rotation, depth (z order and parallax factor), opacity, clip shape,
material reference/override, lighting overrides, animation, interaction and content.
Widgets live *between* artwork layers because ordering is by depth, not by type.

### 3.2 Layer compositor (`:core:design`)

`SceneRenderer` renders a `PageSpec`:
* each layer is a composable positioned absolutely with `graphicsLayer` (translation, rotation,
  alpha, clip) — each becomes a cached RenderNode;
* static procedural artwork is rasterised once per size into a cached `ImageBitmap`;
* parallax offsets come from the rotation-vector sensor, scaled by layer depth; the sensor is only
  registered while the page is visible and motion is allowed;
* animated layers read a shared frame clock that only ticks while the launcher is resumed.

### 3.3 Material system

`Modifier.auraSurface(material, shape)` draws, in order: glow (blurred tinted shape), shadow,
backdrop (frosted glass samples the blurred background layer through a shared `GraphicsLayer`),
base fill (pearl/ceramic/matte/metal gradients), roughness grain, reflection band, iridescence,
lit border, top highlight. Expensive parts (blur, shaders) are gated by the performance profile.

### 3.4 Lighting

Ambient lights are additive radial gradients in a dedicated layer. Neon edges are drawn as a
blurred gradient stroke behind surfaces (light that "bleeds" onto the background) plus a crisp
inner stroke. Time-of-day lighting shifts ambient hue/intensity.

### 3.5 Motion engine

Central motion tokens scaled by user speed/intensity and the system animator scale. Provides
springs, interruptible `Animatable`s, press/magnetic/ripple modifiers, staggered entrances,
shared-element card expansion, shape morphing, parallax. Reduced motion (animator scale 0 or
user setting) replaces motion with fades.

### 3.6 Performance profiles

| Profile | Frame rate | Blur | Shaders | Ambient animation | Particles |
|---|---|---|---|---|---|
| Economy | 60 Hz | off | off | paused | off |
| Balanced | adaptive | on | on (API 33+) | low rate | few |
| Ultra | up to 120 Hz | on | on | full | full |

The thermal listener downgrades one level at `THERMAL_STATUS_MODERATE` and to Economy at
`SEVERE`. Nothing animates while the launcher is stopped or the screen is off.

## 4. Luma

* **Rig** (`:luma:rig`): ~60 float channels (body, face, eyes, lids, brows, mouth, fins, hands, tail,
  halo, core colour, effects). Expressions are partial targets; clips are keyframed additive tracks;
  every channel is driven by a critically-tuned spring so transitions are continuous and
  interruptible. Procedural layers add breathing, floating, blinking, saccades, eye tracking and
  secondary motion (fins/tail lag body velocity).
* **State machine**: Hidden → Appearing → Idle ↔ Listening/Thinking/Speaking/Working/Notifying/
  Celebrating/Failing/Warning/Sleeping, driven by `LumaEvent`s from conversation, system monitor,
  notifications, touch and task execution.
* **Renderer**: `LumaPainter` draws against `VectorCanvas`; Compose and Java2D/SVG back-ends share it.
* **Brain** (`:core:assistant`): deterministic EN/AR intent parser, entity resolution through
  injected resolvers, dialogue context, multi-step plans, authorization policy (sensitive actions
  always ask), proactive alert policy with interruption levels, quiet periods and app rules.
* **Providers**: `LocalProvider` (default, offline). `ClaudeProvider` (optional) — only after
  explicit consent, key stored with Android Keystore encryption, launcher actions exposed as tools,
  every sensitive tool call routed through the same authorization gate.

## 5. Persistence formats

* `files/config/aura-config.json` — `AuraConfig` (`schemaVersion`), written atomically; the last
  5 good versions are kept in `files/config/backups/`. Loading runs JSON-level migrations, then
  decodes; failure falls back to the newest valid backup, then to defaults.
* `files/themes/<id>.json` — saved themes (`format: "aura-theme"`), importable/exportable.
* `databases/aura-history.db` — performance samples and alerts (ring-buffered).
* Secrets (AI key) never enter exported JSON; they live in an encrypted preference file.

See `docs/CONFIG_FORMAT.md` for the schema.

## 6. Android capability model

Every feature declares the capabilities it needs. `CapabilityRegistry` reports live status
(granted / missing / unsupported / needs-privileged) and the intent that resolves it. Optional
capabilities: default home, default dialer, default SMS, notification access, usage access,
overlay, accessibility service, all-files access, calendar, location, microphone, Shizuku, root.
Features degrade gracefully and the UI says why.

## 7. Scope exclusion

No custom global gesture system is implemented in this phase (requirement §19). Interaction is
limited to standard taps, long presses, drags, scrolling and the edge-panel handle. Gesture-related
extension points are left as interfaces only.
