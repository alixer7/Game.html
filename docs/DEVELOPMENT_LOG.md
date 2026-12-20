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
- Verification: `./gradlew :core:assistant:test` — 47 tests pass (parser 11, planner 9,
  authorization/runner 9, proactive policy 6, end-to-end assistant 12 incl. provider fakes).

### Session 1 (cont.) — File manager and Task Manager cores

- `:core:files` (pure JVM, `java.nio.file`; the Android layer adds MediaStore/SAF on top):
  - `FileOps` — list/sort/filter (folders first, Arabic-aware name filter), create, rename
    (incl. case-only renames), copy/move with conflict policy (skip / replace / keep both),
    progress and cancellation (partial files removed), same-volume atomic moves, move into
    itself refused, delete to trash or permanently.
  - `Trash` — Aura's own recycle bin (`files/` + JSON `info/`, `.nomedia`), restore with unique
    names, purge by age.
  - `Archives` — zip create/list/extract (UTF-8 with IBM437 fallback), tar / tar.gz / gzip
    reading (ustar, GNU long names, PAX paths); zip-slip and absolute paths blocked, symlinks and
    devices skipped, entry-count and total-size limits against archive bombs.
  - `FileSearch` (Flow, skips hidden files unless asked and Android/data + Android/obb) and
    `StorageAnalyzer` (usage by kind, largest files/folders, duplicates by size → partial hash →
    SHA-256 within a hashing budget, old downloads, installers, empty folders, thumbnail caches)
    with cleanup suggestions.
  - Test JVMs now run with UTF-8 file names (`LC_ALL=C.UTF-8`, `sun.jnu.encoding`) to match Android.
- `:core:monitor` (pure JVM; Android supplies `PlatformProbe` and kernel readers):
  - Parsers for `/proc/stat`, cpufreq, GPU load/clock files (Adreno kgsl, Samsung, Mali, MediaTek),
    thermal zones (m°C/d°C/°C), `/proc/meminfo`, `/proc/diskstats`, `ps`/toybox `top` tables
    (incl. the `S[%CPU]` header) and `/proc/<pid>/stat` (names with spaces/parentheses).
  - `KernelProbe` discovers once which files a reader can read (`KernelPlan`) and then samples
    them in one batched read; a privileged reader (Shizuku/ADB shell or root) only reads what the
    direct reader cannot. `BatchRead` builds/parses the one-process shell script.
  - `BatteryMath` — current normalised to mA with Android's sign convention, per-device unit
    detection (µA vs mA vendors), power = V × I, full-charge capacity estimate labelled as an
    estimate, health % only when the design capacity is known.
  - `MetricStore` — live ring buffers plus per-minute aggregates for the retention window,
    downsampling with explicit gaps, versioned binary persistence ("AURM" v1).
  - `AlertEngine` — sustained-threshold rules with hysteresis, cooldown and gap reset; defaults
    for CPU, memory, battery temperature and thermal headroom.
  - `CapabilityMatrix` — every statistic/control is Available(source) / NeedsAccess(options) /
    Unsupported, so the UI never shows invented numbers. `SamplingPolicy` never samples with the
    screen off, samples only while the Task Manager or live widgets are visible (or every 60 s
    with the explicit background opt-in), and slows down in Economy, power save or severe heat.
  - `MonitorEngine` merges direct, privileged and public-API readings into a
    `PerformanceSnapshot`, records history and evaluates alerts; `ProcessSampler` derives
    per-process CPU share from tick deltas and groups processes by app.
  - `Shell` — validated, quoted command builders (force-stop, stop background processes, remove a
    root task, enable/disable components, RUN_ANY_IN_BACKGROUND, standby buckets) so package
    names can never inject shell syntax; `StackList` parses `am stack list` (Android 10–15
    formats); `ControlPolicy` refuses Aura itself and system-critical packages and warns for
    system/default apps and force stops.
- Verification: `./gradlew test` — 122 tests pass across all JVM modules (files 11, monitor 20).
  The parsers are exercised with output captured in the formats Android prints; they still need
  confirmation on the reference device (see STATUS once the Android build exists).

### Session 1 (cont.) — Theme artwork

- `:core:artwork` (pure JVM, depends only on `:core:graphics`): the 18 procedural painters the six
  built-in themes reference — `pearl.silk`, `pearl.orbs`, `obsidian.lightlines`,
  `obsidian.horizon`, `sky.stars`, `aurora.ribbons`, `organic.blobs`, `noise.grain`,
  `crystal.rays`, `crystal.prisms`, `crystal.slab` and the Living World set (`world.sky`,
  `world.stars`, `world.celestial`, `world.clouds`, `world.mountains`, `world.lake`,
  `world.forest`). Painter space is the layer frame (width 1); colours, params and seed come from
  the layer, so the Design Studio can restyle the same artwork. Output is deterministic per seed
  (SplitMix64 + value/ridged noise), detail and blur scale with `ArtQuality` (Economy profile).
- `DayCycle`: interpolated keyframes (night, dawn, day, dusk) for sky, light, clouds, ridges,
  water and lamps; the sun and moon travel on arcs. Painters flagged `followsTimeOfDay` are the
  only ones the renderer must re-render as the local time changes.
- `LayerBlend.adaptedTo(dark)`: additive (Plus/Screen) layers are composited as translucent
  light on light palettes, where additive light would be invisible.
- `tools/luma-export themes` composites each theme's home page the way the layered renderer
  does (depth order, per-layer buffer, opacity and blend) and writes previews to
  `docs/images/themes/` (S24 Ultra aspect). Widgets are material placeholders there.
- Verification: `./gradlew :core:artwork:test` — 7 tests (every painter used by a built-in theme
  exists and vice versa; finite geometry and valid gradients for 3 heights × 3 qualities × 5 times
  of day × colour/param edge cases incl. NaN and huge counts; determinism; low quality draws less;
  day-cycle continuity and wrap at midnight; sun/moon arcs stay in the sky). Previews were
  inspected visually and led to three fixes (adaptive blend, night ridge contrast, organic layout).

### Session 1 (cont.) — Optional Claude provider for Luma

- `:core:assistant-claude` (pure JVM): `ClaudeProvider` implements `AssistantProvider` with the official
  Anthropic Java SDK (`com.anthropic:anthropic-java` 3.25.0, beta Messages endpoint).
  - Request: model from prefs (default `claude-opus-5-5`), `max_tokens` 16000, effort sent explicitly
    (Low/Medium/High → `output_config.effort`), thinking omitted (adaptive), no forced `tool_choice`,
    top-level `cache_control`, and **server-side refusal fallbacks on by default** (`fallbacks: "default"`
    + beta `server-side-fallback-2026-07-01`).
  - The system prompt is constant (better caching); time, reply language, speaking style and the data the
    user agreed to share go in a fenced `<device_context>` block in the user turn. Shared text is put on
    one line with angle brackets replaced, so it cannot close the block; notification text is marked as
    written by other apps.
  - Manual tool loop (decision D5): the model only proposes calls; the device maps each to a local intent,
    checks capabilities and asks for approval. The raw `BetaMessage` travels in `ExchangeItem.Calls.opaque`
    and is replayed unchanged (thinking blocks included). Without it, text and tool_use blocks are rebuilt.
  - Response: the stop reason is checked first: `refusal` → `Refused(explanation)`;
    `model_context_window_exceeded` → non-retryable failure; `max_tokens` drops any tool calls, because a
    cut-off proposal may be incomplete. HTTP errors map to short messages, and 408/409/429/5xx are marked
    retryable (the SDK has already retried them twice).
  - `ClaudeTransport` separates the network so tests never call the API. `AnthropicTransport` wraps
    `AnthropicOkHttpClient` (90 s timeout, 2 retries).
- `Assistant.converse` now fixes the shared context and past turns once per exchange, so every tool round
  resends exactly the same prefix. Otherwise a minute change in the local time during a long approval
  would look like an edited history to a provider that replays its thinking.
- Tests: `ClaudeProviderTest` (10). Request bodies are checked through the SDK's own JSON serialization,
  and canned responses are parsed by its own mapper. The assistant core still passes 47/47.
- Not verified: a real round trip to the API. That needs a user key, and this sandbox makes no calls.

### Session 2 — Android build infrastructure and the design system (`:core:design`)

- Android toolchain: Gradle 9.9.4, AGP 9.5.3 (built-in Kotlin), Kotlin 2.4.21, Compose BOM 2026.12.00
  (Compose 1.13), compileSdk 37.2 (Compose 1.13 requires ≥ 37.1), targetSdk 36, minSdk 31.
  Large Maven Central artifacts are fetched through Google's official Maven Central mirror
  (`maven-central.storage-download.googleapis.com`), also used by Robolectric for its runtime jars.
- `:core:design` (Android library) now contains:
  - `theme/` — `AuraTheme` resolves a `ThemeSpec` into colours, typography, shapes, motion tokens and
    render quality, bridges them into Material 3, and provides one ambient animation clock.
  - `quality/RenderQuality` — Economy / Balanced / Ultra budgets, thermal and battery-saver downgrades.
  - `motion/` — spring/tween/fade tokens honouring reduced motion and the system animator scale,
    press feedback (scale, tilt, light ripple), staggered entrances, the lifecycle-bound ambient clock.
  - `material/` — the material renderer (`Modifier.auraSurface`): glow, shadow, frosted backdrop
    sampling, per-kind bases (glass, liquid glass, pearl, ceramic, matte, metallic, titanium,
    holographic, iridescent, illuminated), AGSL sheen on API 33+, grain, reflection, lit borders.
  - `lighting/` — neon glow modifier, drifting ambient light pools (additive on dark palettes).
  - `scene/` — the layered compositor (`SceneRenderer`): one hardware layer per `LayerSpec`,
    page-unit layout with RTL mirroring, parallax from the game rotation vector (resumed only),
    ambient layer animations read in layer properties, blend modes, clipping, materials, tap /
    long-press / drag interactions, artwork regions; cached artwork rasterisation; blurred
    backdrop snapshots for glass; procedural particle effects; user picture layers decoded at
    display size; day-phase clock.
  - `components/` — cards, buttons, icon buttons, chips, toggle, slider, segmented control, text
    field, search bar, top bar, screen frame, list/toggle/slider/choice/nav rows, tabs, empty
    state, dialogs, bottom sheet, dropdown/overflow menus, progress ring, meters, loading dots.
  - `charts/` — line charts with gaps (never interpolated), sparklines, bar charts, stacked bars,
    rolling series.
  - `icons/AuraIcons` — 120+ original line icons drawn in code, with name lookup for config files.
  - `nav/AuraNavigator`, `util/Haptics` (platform haptic constants, no vibrate permission).
- Bug found by rendering on the Android graphics stack: Android's `BlurMaskFilter` converts radius
  to sigma as `0.577 r + 0.5` in *local* canvas units, so under the painter-unit scale every blurred
  stroke was blurred by ~half the page width. `AndroidVectorCanvas` now mirrors its transform and
  draws blurred shapes in pixel space with pixel radii (matches the JVM preview renderer).
  Regression test: `AndroidVectorCanvasTest`.
- Aurora ribbons: the curtain fade now starts below the lowest point of the wavy hem instead of at a
  straight line. Page-covering layers that drift are overscanned so their edges never show.

Verification:
- `ThemeGalleryTest` renders all six built-in themes (light and dark) through the real compositor,
  materials and components with Robolectric's native graphics and records frames with Roborazzi
  (`./gradlew :core:design:recordRoborazziDebug`); 24/24 pass. Selected frames: `docs/images/device/`.
- `AndroidVectorCanvasTest` 3/3, app `SmokeTest` 1/1 (the test drives the Compose clock manually
  because Aura's ambient clock animates continuously while resumed).

### Session 2 (cont.) — Data and system layers

- `:core:data` (Android library):
  - `ConfigStore`: debounced autosave with `AtomicFile`; snapshots before migrations, imports, resets and restores (8 kept, plus one hourly).
    Recovery: damaged file → newest readable backup → defaults; the damaged copy is kept. A file from a newer Aura is preserved as a backup.
  - `ThemeLibrary`: built-in themes plus user themes, stored as exported theme documents. Save (built-ins become copies), duplicate, rename, delete, import, export, "restore original".
  - `ThemeSanitizer`: bounds imported themes (12 pages, 120 layers per page, text lengths, numeric ranges). It removes hosted-widget layers, non-content image URIs, non-http links and assistant prompts embedded in taps.
  - `SecretStore`: AES-GCM under an Android Keystore key; values unreadable after a key loss are reported as absent.
- `:core:system` (Android library):
  - `AppCatalog` (LauncherApps across profiles, callbacks, badged icon cache, launch, app info, uninstall, shortcuts, usage stats) and `AppCategorizer` (manifest category → app-category intents → package hints).
  - `CapabilityRegistry`: 22 capabilities with real state and grant routes (runtime, role, system screen, Shizuku, root). It implements the assistant's `CapabilityChecker`.
  - `DeviceState`: screen, battery saver, thermal, battery and network, all event-driven.
  - Monitoring: `AndroidPlatformProbe`, `DirectKernelReader`, `ShellKernelReader` and `MonitorRepository`. Sampling runs only on demand and with the screen on; history is persisted to `monitor/history.aurm`.
  - Privileged access: `ShizukuManager` binds `AuraShellService` (AIDL `IAuraShell`) as a Shizuku UserService, because Shizuku 13 has no public `newProcess`. `RootShell` is a persistent `su` session, opt-in only. `PrivilegedAccess` picks between them (`AuraConfig.privileged`, new field with defaults, so no migration is needed).
  - `TaskController`: close task, floating window, split screen, minimize, stop background, force stop and background restriction. Each reports `ControlOutcome` honestly (done via which mechanism, system screen opened, capability needed, confirmation needed, refused).
  - `AuraAccessibilityService` (global actions and foreground package only; `canRetrieveWindowContent=false`).
  - `AuraNotificationListener` → `NotificationHub` (dismiss, open, actions, inline reply) and `MediaHub` (active media session, transport controls).
  - Capability strings in English and Arabic.
- Decision: Android 14+ limits `killBackgroundProcesses` to the caller's own package. Without Shizuku or root, stop/force-stop therefore open App info, and the result says so.
- Verification:
  - `:core:data:testDebugUnitTest` 16/16.
  - `:core:system:testDebugUnitTest` 12/12. These run the batch-read script and the persistent-session protocol against a real `/bin/sh`.

### Session 3 — Living widgets (`:core:widgets`)

- New Android library `:core:widgets` (depends on `:core:design`, `:core:system`). All 20 widget
  types the themes place are implemented, with the variants the six themes use:
  clock (digital / stacked / orbit / analog; neon-thin, aurora, crystal, pearl, world styles),
  greeting, calendar (busy dots), agenda, timer (state kept in widget options), weather
  (procedural animated scene, pebble, chip), media (art, progress or decorative playback bars,
  controls), battery (ring, neon bar, liquid drop), performance (ring, graph for CPU / memory /
  network), storage (ring, faceted), notifications (list, expandable card stack), favourite
  contacts (row, pebbles, orbiting orbs), recent files, photos (3D carousel, print stack, grid),
  app category (orbit of orbs, grid), dock (glow rail, organic pebbles, plain), search,
  quick toggles, sticky note (edited in place, saved into the theme), Luma card.
- `WidgetEnvironment` is the single interface widgets read from; the app implements it. Every
  source yields real data or an explicit reason (`WidgetData.NeedsCapability` / `Unavailable`);
  widgets then show a permission prompt or a message, never invented values. CPU load without a
  load source shows "needs Shizuku"; with frequency only, the card is titled "CPU frequency".
- `AuraSceneContent` plugs widgets, app tiles (orb / card / pill / glyph) and hosted Android
  widgets into the compositor. `ExpandedWidget` is the detailed view a card opens into
  (forecast, battery details, three live graphs, storage volumes, full category, ...).
- `host/AuraAppWidgetHost`: Android widget hosting — provider list across profiles, id
  allocation, bind-permission dialog, configuration activities, size reporting
  (`updateAppWidgetSize`), long press to edit, orphaned-id cleanup.
- Tests: `WidgetGalleryTest` renders every page of every theme in light and dark with sample
  data (12/12, frames in `docs/images/widgets/`); `WidgetBehaviorTest` (5/5) checks dock launch,
  in-place note editing persisted to options, the notification-access prompt, and that the CPU
  card never shows a percentage it cannot measure.
- Test harness note: with `mainClock.autoAdvance = false`, state written by an input handler is
  only seen after `Snapshot.sendApplyNotifications()`; `WidgetBehaviorTest.settle()` does this.
- Also in this step: `:core:system` gained `content/` (contacts favourites and search, calendar
  agenda and busy days, recent media) and `weather/` (Open-Meteo, consent-gated, coordinates
  rounded to ~1 km, 30-minute cache); `AuraConfig.weather` (`WeatherPrefs`, default not consented).

### Session 3 (cont.) — Home screen (`:feature:home`) and quick tools

- `:core:system` `tools/QuickTools`: runs every `QuickToolId` through real APIs — torch
  (`CameraManager.setTorchMode`, state from `TorchCallback`), lock/screenshot/recents/split/shades
  (accessibility global actions, else `NeedsCapability(Accessibility)`), Internet/NFC panels
  (`Settings.Panel`), volume (`adjustStreamVolume` with the system UI), timers (`AlarmClock`),
  Do Not Disturb (needs notification-policy access), App info (needs usage access), brightness
  (needs `WRITE_SETTINGS`). Outcomes are typed (`Done`, `OpenedSystemUi`, `Navigate`,
  `NeedsCapability`, `Unavailable`); nothing is simulated.
- Compositor: `SceneRenderer(safeArea = …)` lays live layers out between the status/search bar
  and the navigation bar while page-covering artwork stays full-bleed; `nudges` apply draw-time
  moves/scales to one layer during a drag (no recomposition).
- `:feature:home`:
  - `HomeController` edits the theme's pages through `ConfigStore` (autosaved): free-spot
    placement, clamped moves, corner-anchored proportional resize (RTL aware), restacking that
    never goes behind the background, moving between pages, removal (releases app-widget ids),
    orphaned app-widget cleanup.
  - `HomeScreen`: pager of theme pages, search pill, page dots, long press on empty space opens
    `HomeContextMenu` (Orbit, Bloom, Arc, Bubbles, Stack, List; staggered springs from the touch
    point, spotlight dim, background blur, Back closes, reduced motion fades), widget tap expands
    into `ExpandedWidget` with a container transform, long press on a widget/app/Android widget
    opens `LayerSheet`, arrange mode (drag to move with centre/margin snapping guides and haptic
    ticks, corner handle to resize, tap for options, lock layout).
  - `WidgetPicker`: Aura widgets shown live; Android widgets from all profiles with preview
    images, search, binding through `AppWidgetBinder` (bind permission + configuration via
    activity results; `ActivityAppWidgetBinder` for the activity).
  - The default context menu gained an "Arrange" entry (`Navigate(Home, "arrange")`).
- Expanded widgets got a close button and scroll.
- `FakeWidgetEnvironment` moved to `:core:widgets` test fixtures so feature tests share it.
- Verification: `HomeControllerTest` 8/8, `HomeScreenTest` 4/4 (long press → menu → navigate,
  arrange drag moves the widget in the stored theme, tap expands and Close collapses, long press
  opens the layer sheet), `HomeMenuGalleryTest` 6/6 (images in `docs/images/home/`). Affected
  modules re-run: model, data, system, design, widgets — 119 tests, 0 failures. Running every
  Robolectric native-graphics suite in parallel can abort a test JVM (exit 134, memory); use
  `--max-workers=2` for full runs.
- Not verified on a device yet: Android widget binding/configuration, haptics, blur cost.

### Session 3 (cont.) — Application library and universal search (`:feature:library`)

- `LibraryModel`: the user's labels, categories, favourites and hidden apps applied over the
  launcher catalogue; sort by name (locale collator), most used / recently used (real
  `UsageStatsManager` data through `LibraryHost`, nothing estimated) or recently installed;
  alphabetical sections ("#" last), category groups, spaces (an app may be in several; the rest
  are listed under "Everything else").
- `SearchText`: one matcher for Arabic and English: case, Latin accents, Arabic diacritics and
  tatweel are ignored and alef/hamza/taa marbuta/alef maqsura variants are unified. Ranking:
  exact, prefix, word prefix, initials ("gm" → Google Maps), substring, package name.
- `LibraryScreen`: five presentations the user picks (artwork cards in 1–3 columns, an
  alphabetical list with sticky letters, category carousels, personal spaces, a compact grid),
  favourites row, per-user card art (follow the theme, artwork, glass, minimal, poster), hidden
  apps view, weekly usage captions, usage-access banner when a usage sort needs it, instant
  filtering with a hand-over to universal search.
- Artwork cards take their light from the app's own icon: two dominant hues (saturation ×
  value weighted hue buckets) and a diffused copy of the icon (24 px, three premultiplied box
  blur passes, bilinear upscale) — the same soft glow on every device and quality profile, with
  no per-card blur pass.
- `AppActionsSheet` (shown by the app shell for `WidgetEnvironment.showAppActions`): open, add to
  home, the app's shortcuts, favourite, spaces, rename/restore, category override/automatic,
  hide, App info, and uninstall through Android's own confirmation (Aura never removes apps).
- `SearchScreen` (universal search, all local): apps, contacts and media/files (after a short
  typing pause; a missing permission shows an "Allow" row instead of silent emptiness), Aura
  tools and Android settings by name or keyword, and "Ask Luma". `MediaRepository.search`
  queries MediaStore by display name with escaped `LIKE` wildcards.
- Verification: `LibraryModelTest` 9/9, `LibraryControllerTest` 4/4, `LibraryScreenTest` 4/4
  (search filters and hands over, tap launches and long press opens options, the presentation
  menu switches layout, hidden apps view), `SearchScreenTest` 2/2 (people, missing-access row
  requests `Media`, settings by keyword), `LibraryGalleryTest` 8/8 (images in
  `docs/images/library/`). Widgets 17/17 and home 18/18 re-run after the shared fixture change.
- Visual review fixes: Minimal cards gained a quiet surface and hairline (they vanished on
  Pearl), space panels use a steady four-column grid, the artwork glow no longer depends on
  `Modifier.blur` (unblurred where RenderEffect is unavailable).

### Session 3 (cont.) — App shell (`:app`): the launcher becomes one application

- `AuraApp` + `AuraGraph`: manual dependency graph for the whole process (config store, theme
  library, device state, Shizuku/root access, app catalogue, capabilities, monitor, task
  controller, quick tools, weather, contacts, calendar, media, AppWidget host, home and library
  controllers). Foreground/background follow `ProcessLifecycleOwner`: quick-tool callbacks and
  monitoring stop and the config is flushed when Aura leaves the screen; `onTrimMemory` drops the
  icon cache.
- `MainActivity` is the HOME activity (singleTask, `clearTaskOnLaunch`, excluded from recents,
  config changes handled in place, edge-to-edge). The first frame waits for the stored config so
  the theme never flashes; a HOME intent while already home scrolls back to the main page; the
  window look follows the theme (light/dark bars, optional hidden status bar, show-wallpaper flag
  for themes that use the system wallpaper, preferred refresh rate from the render profile).
- `ShellState`: five tabs (Library · Files · Home · Phone · Settings) plus a page stack;
  destinations map onto tabs or pages (e.g. Dialer → Phone tab "dialer", Performance → Task
  Manager page, Widgets → Home with the picker open). Back: explanation dialog, app actions,
  page stack, then the Home tab; Home never finishes the activity.
- `AuraNavBar`: the theme's navigation spec — FloatingPill, Docked, Minimal (scrim), Orbital
  (raised luminous Home orb) — with Pill/Glow/Dot/Underline indicators springing between tabs,
  optional labels, emphasised Home, `Role.Tab` semantics. With labels the dot/underline sit on the
  top edge so they never collide with the text.
- `AndroidEnvironment` implements `WidgetEnvironment`, `LibraryHost` and `SearchSources` on the
  real services: capability-gated flows re-check when permissions change; weather only after the
  user's consent; dialing uses `ACTION_DIAL` (the user presses call); files open through the
  system chooser with a read grant; timers go to the clock app; notifications post only with
  permission (otherwise an in-app message).
- `CapabilityRequester`: runtime permissions (permanent refusal → explanation, then App info),
  roles through `RoleManager`, special access through an explanation dialog that names the
  Android 13+ restricted-settings step for sideloaded apps, Shizuku through its own prompt.
- Honest placeholders: Files, Phone and Settings tabs show "Not in this build yet" with the
  Android alternatives (system files app, dialer, messages, "Make Aura the home app") until
  their features land. `QuickToolsScreen` runs the quick tools, brightness (with WRITE_SETTINGS)
  and a quick note stored in the config.
- Scene fit (found in review): inside the shell the S24 Ultra leaves ~1.56 page widths between
  the search bar and the navigation bar, while built-in pages were authored for 1.9, so cards
  overlapped. `SceneGeometry.fit` now scales live layers uniformly (centred, not below 0.6) when
  the safe area is shorter than a page's `designHeight`; decorative layers (artwork, light,
  effects) bleed to the page edges. `PageSpec.designHeight` defaults to the reference height
  1.56 (configs store it explicitly, so pages authored for 1.9 keep it and scale down), all
  twelve built-in pages were re-laid out for it, and `BuiltInLayoutTest` fails if any built-in
  widget overlaps another or leaves the page at its design height.
- Verification: `:core:model:test` passes (incl. `BuiltInLayoutTest`); `:app` suite 13/13 under
  Robolectric with the real `AuraApp` graph: `ShellStateTest` 5, `SmokeTest` 2 (real activity
  boots, moves between the five destinations, back returns home and stays), `NavBarGalleryTest`
  6 (images in `docs/images/shell/`); `:feature:home` tests re-run after the geometry change.
  `:app:assembleDebug` builds `com.aura.launcher` 0.1.0 (debug, unshrunk 37 MB) with the HOME
  filter verified by `aapt2 dump`. Release shrinking rules in `app/proguard-rules.pro` (Shizuku
  service and AIDL kept); the release build itself is not yet verified.
- Not yet verified on hardware: AppWidget binding, haptics, blur cost, refresh-rate request,
  role dialogs. No physical device or emulator is available in this environment.

### Session 3 (cont.) — Integrated file manager (`:feature:files`)

- `FilesController` on top of `:core:files`: per-folder listing with the user's sort/filters,
  breadcrumbs, up/overview navigation, multi-selection, a copy/cut clipboard, paste with an
  explicit conflict question (keep both / replace / skip; pasting into the same folder makes a
  copy), rename and new folder with name validation, delete to a per-volume trash
  (`<volume>/.aura-trash`, same filesystem so it is a rename; restored or purged, 30-day
  retention) or permanently when the trash is off/unavailable, zip compression and extraction
  (zip/tar/tgz/gz, extraction limits from `Archives`), streaming name/kind search, storage
  analysis (kinds, largest files/folders, duplicates, cleanup suggestions deleted only after an
  explicit confirmation), favourites. Every operation reports progress, can be cancelled, and
  tells Android's media index about changed paths.
- `FilesScreen`: overview (volumes with usage and Analyze, shelves by kind from the media index,
  favourites, recent files), folder browsing in four views (list, grid, gallery, Miller
  columns), preview sheet (large thumbnail, text excerpt, archive listing, folder size, actions),
  selection/paste/progress bar above the navigation, search pane with kind chips, storage
  analysis and trash pages; Arabic and English strings with full Arabic plural forms.
- Without All files access the screen says why it is needed (with the restricted-settings note
  for sideloaded builds) and still works through the media index: shelves for images, videos,
  audio, documents, downloads, archives and APKs; open/share; deletion through
  `MediaStore.createDeleteRequest`, i.e. Android's own confirmation.
- `AndroidFilesHost` (app): volumes from `StorageManager`, FileProvider URIs with one-time read
  grants for open/open with/share, APK install through the system installer, thumbnails
  (`ThumbnailUtils` images/video/audio art, APK icons, first PDF page via `PdfRenderer`),
  `MediaScannerConnection` after changes. The Files tab now hosts the real file manager.
- Verification: `FilesControllerTest` 10/10 (navigation, sort direction, copy/duplicate/conflict
  policies, move, trash and restore, permanent delete with trash off, rename validation, zip
  round trip, search by name and kind, favourites, analysis), `FilesScreenTest` 3/3 (overview →
  volume → folder → back, long-press selection → delete confirmation → trash, no-access mode),
  `FilesGalleryTest` 7/7 (images in `docs/images/files/`). App suite 13/13 after wiring.

### Session 3 (cont.) — Phone, contacts and messages (`:core:comms`, `:feature:comms`)

- `:core:comms` (pure JVM): phone-number normalisation and comparison, T9 matching in Latin and
  Arabic letters, call grouping and day sections, contact search with accent/Arabic folding,
  SMS segment counting (GSM-7 / UCS-2), contact index letters, and an MMS PDU codec (WSP
  headers, multipart bodies, SMIL) used to build send requests and read notifications.
- `:core:system` comms layer: call log, contacts and SMS/MMS providers with change flows; SMS
  sending (multipart, sent/delivery status), MMS sending through `SmsManager.sendMultimediaMessage`
  with PDUs served by the FileProvider, SMS_DELIVER / WAP_PUSH_DELIVER receivers (incoming SMS
  and MMS stored in the providers while Aura is the default SMS app), MMS download,
  RESPOND_VIA_MESSAGE, message notifications with inline reply and mark-as-read, Telecom calls
  (place, voicemail, blocked numbers), an `InCallService` with call-style notifications, and
  `CallHub` (calls and audio route as flows, commands back to Telecom).
- `:feature:comms`: one screen for Calls, Messages, Contacts and Favorites with the dial pad
  (contact search by number and letters, DTMF tones, + and voicemail on long press, recall of
  the last number), call details, conversations (bubbles, attachments, MMS download, resend,
  copy, delete, subject, SMS counter), new messages with recipient chips, contact details and
  editing, favorites, message search, blocking, and the in-call screen (answer/decline/quick
  reply, mute, keypad, speaker and other audio routes, hold, add call, merge/swap). Calls,
  sends, deletes and blocks only ever follow a user action; deletes and blocks are confirmed.
- App wiring: `AndroidCommsHost`; the Phone tab hosts the real screen; `CommsActivity` is
  Phone & Messages as its own app — what Android opens for DIAL, tel:, sms:/smsto:/mms:/mmsto:
  and shared text/files (a new message; nothing is sent until the user chooses recipients and
  presses send); `InCallActivity` shows over the lock screen, answers from the notification,
  holds the proximity wake lock while a call is on the earpiece and closes when the calls end.
  The merged manifest satisfies the default dialer role (DIAL activities with and without tel:,
  an InCallService with `IN_CALL_SERVICE_UI`) and the default SMS role (SENDTO activity,
  SMS_DELIVER and WAP_PUSH_DELIVER receivers, RESPOND_VIA_MESSAGE service).
- Design system: `AuraTabs` gained full-width tabs and badges, and its indicator is now placed
  with absolute coordinates (it was misplaced in right-to-left layouts); `AuraIcons.Mail`.
- Verification: `:core:comms` 20/20; `CommsControllerTest` 20/20, `CommsScreenTest` 4/4
  (dial pad call, conversation send, permission request, contact delete confirmation),
  `CommsGalleryTest` 11/11, `CommsArabicGalleryTest` 3/3, `InCallGalleryTest` 3/3 (images in
  `docs/images/comms/`); app suite 16/16 (`CommsIntentsTest` for intent routing, `SmokeTest`
  now opens the Phone tab in the real activity); debug APK assembles. Not verifiable without a
  device: the telephony providers, carrier MMS, role dialogs and live calls.

### Session 3 (cont.) — Settings (`:feature:settings`)

- `:feature:settings` is the fifth tab. Its overview has a setup ring for the home role and permissions,
  live tiles (appearance, performance, Luma, permissions), grouped links and a search across all pages
  that folds accents and Arabic letter forms. Pages:
  - **Permissions:** every capability with what it enables, its status, and Allow or Manage, routed
    to the runtime prompt, the role dialog or the exact system page.
  - **App manager:** search, filters (user, system, work profile, suspended, hidden), hide and
    rename. App details show storage, 7-day screen time when usage access is granted, permissions,
    target SDK, installer and install date, with open, App info, uninstall, force stop and
    background restriction. The last two work only through Shizuku or root and report what
    actually happened.
  - **Appearance:** theme, light or dark, and keep-my-layout.
  - **Home & menu:** menu items enabled, reordered and styled, and the animation speed.
  - **Performance:** profiles and the refresh rates the display supports.
  - **Luma:** enable, voice, speaking style, speed and pitch, announcements, proactive help, and the
    provider. Local is the default; Claude needs explicit consent and a validated key, kept in the
    Keystore-backed `SecretStore`.
  - **Integrated apps, Weather, Language, Advanced, Backup & data, Android settings, About.**
    - Weather: device location or a searched city.
    - Language: per-app language on Android 13+.
    - Advanced: Shizuku and root. Root is turned on only after `su` agrees.
    - Backup & data: backups, restore, export and import through the document picker, and reset.
      Reset keeps the onboarding state and language.
    - Android settings: shortcuts to system pages, shown only for pages this device resolves.
  - Pages open from navigation arguments such as `permissions:<key>`, `apps:<package>` and `weather`.
- First-run onboarding is an overlay above the shell: welcome, make Aura home, pick a look, choose
  access, done. Skip is always available and system Back steps back.
- Changing theme with "keep my layout" on (`ThemeSwitch`, in `:core:model`) takes the new theme's
  artwork and keeps the user's widgets, interactive and group layers, pages and home page. Clashing
  ids are renamed. The previous theme is backed up first.
- App wiring: `AndroidSettingsHost` (role and settings intents with resolvable fallbacks,
  `StorageStatsManager`, usage stats, `LocaleManager`, document I/O capped at 4 MB, display modes);
  `AuraGraph.secrets`; `ShellState.tabArgumentSerial`, so the same argument can open its page again.
- Design system: `AuraListRow(maxTitleLines)`, used by `ToggleRow` and `NavRow`, so long titles
  (Arabic, large fonts) wrap instead of being cut. Number formatting follows the UI locale
  (Arabic-Indic digits in Arabic).
- Rendering fix: off-thread artwork and scene paints now run one at a time on
  `RenderWork.dispatcher`, a single-thread view of `Dispatchers.Default`. Concurrent first use of
  native graphics aborted the Robolectric JVM with "JniConstants: Class not found
  java/nio/ShortBuffer". The fix also caps peak bitmap memory on devices. `RenderWork.pending`
  lets tests wait for paints to finish.
- Verification:
  - `ThemeSwitchTest` 3/3.
  - `SettingsControllerTest` 11/11.
  - `SettingsScreenTest` 5/5: search, force stop, Claude consent, permission request, onboarding skip.
  - `SettingsGalleryTest` 19/19 and `SettingsArabicGalleryTest` 4/4. Images are in `docs/images/settings/`.
  - The other Android suites still pass after the design-system changes: app 16, design 27, home
    18, library 27, files 20, comms 41. `SmokeTest` now skips onboarding and opens the real
    Settings tab.
  - The debug APK assembles.
  - Still config-only until their features land: floating Luma, voice output, and the edge-panel
    page (its argument opens the Settings overview for now).

### Session 4 — Task Manager (`:feature:tasks`)

- `:feature:tasks` opens above the tabs (`AuraDestination.TaskManager`, also reached through
  `Performance` and `Startup`). Tabs: Processes, Performance, App history, Startup, Services, Alerts.
  It says what it can and cannot see, and why:
  - **Processes.** With Shizuku or root, the live process table comes from the privileged shell:
    per app CPU and memory, process details, sorting, filtering and search. With usage access only,
    it lists recently used apps from usage events, plus Aura's own memory (PSS), the one process
    Android always lets an app measure. Without either, a locked state offers both routes.
  - **Actions.** End task removes the task through the shell, or opens Recents through the
    accessibility service. Stop background, Force stop and Stop service each explain what they do,
    need a confirmation dialog, and report how they ran (public API, accessibility, Shizuku or
    root). Without a shell, Force stop opens App info.
  - **Performance.** A device card, then resource cards with sparklines. Each resource page has
    Live, 1 h and 24 h charts, details, per-core bars and frequencies, storage volumes and thermal
    zones. A metric Android does not expose shows the capability matrix's reason instead of a chart.
    Temperature axes fit the data. Charts stay left-to-right in Arabic, since time runs that way.
  - **App history.** Screen time (today or 7 days, folded from usage events), opens and network
    data per app from `NetworkStatsManager`.
  - **Startup.** Apps with boot receivers, standby bucket and background restriction. With a shell,
    toggles disable or enable the receivers (`pm disable`) and restrict background; without one,
    App info.
  - **Services.** Running services from `dumpsys` through the shell, stoppable. Without a shell,
    foreground-service starts and stops from usage events.
  - **Alerts.** CPU, memory and battery-temperature limits, sampling interval, history retention,
    background sampling, and the alert log.
- System side:
  - `SystemInsights` provides usage access, recent apps, startup apps, foreground-service use,
    screen time and data usage.
  - `TaskController` gained end task, stop service, startup toggles and standby buckets.
  - `:core:monitor` gained `ServiceDump`, `StartupFacts`, `ForegroundServiceEvents` and `ScreenTime`.
  - `AlertNotifier` posts performance alerts (channel `aura_performance_alerts`, only with the
    notification permission). Tapping one opens the matching page through `AuraLinks`
    (`com.aura.action.OPEN`). That link is navigation only: it can open a page but never act.
- Monitor fixes found while wiring:
  - Sampling now re-evaluates when the interval, background sampling or performance profile
    changes. It used to wait for the next screen or demand change.
  - History retention is applied live and when persisting. Older minutes are pruned.
  - The monitor starts only after the configuration has loaded, so restore, retention and alert
    limits use the user's values rather than the defaults.
  - `Series` buffers now grow with their data up to capacity, so a long retention costs memory
    only once used.
  - `history()` no longer copies the whole minute series on every chart query.
- App wiring:
  - `AndroidTaskManagerHost` connects the screen to `MonitorRepository`, `SystemInsights`,
    `TaskController`, the catalog and the capability requester. Labels and system flags are cached;
    PSS is read off the main thread.
  - The activity routes the page and handles `AuraLinks` in `onCreate` (fresh start only) and
    `onNewIntent`.
  - `ShellEntry.serial` lets a page receive the same argument twice.
- Verification:
  - `:core:monitor` 36/36, 5 of them new for retention (lazy growth, shrink and grow, age
    pruning, runtime retention, the open minute).
  - `:core:system` 12/12.
  - `TaskManagerControllerTest` 15/15.
  - `TaskManagerScreenTest` 5/5: long-press sheet and force-stop confirmation, resource page and
    back, startup without a shell, locked processes requesting usage access, alerts toggles and
    clearing the log.
  - `TaskManagerGalleryTest` 19 and `TaskManagerArabicGalleryTest` 5 renders (fake data, labelled
    "fake data"), in `docs/images/tasks/`.
  - App suite 17/17. The new `TaskManagerLinkTest` resolves the link through the merged manifest,
    launches the real activity with it, finds the Memory page served by the real host, then walks
    Back to the Task Manager and Home.
- Limits (in the final report):
  - The process list, services and startup toggles need Shizuku or root.
  - Screen time is approximate in split screen.
  - Per-app history is kept in memory for 6 h.
  - Alerts fire only while Aura is sampling. Background sampling runs only with the screen on and
    only while Aura's process lives.

### Session 4 (cont.) — Edge panel (`:feature:edge`) and Quick Settings tiles

- `:feature:edge` (new, Android library, no dependency on other features):
  - `EdgePanelController`: pinned apps (up to 12, reorderable), recent apps (most recent first, never
    Aura, a pinned app or the app in front), the app in front, window controls, a per-app page
    (open, floating, split, pin, move, close, stop background, force stop, app info), questions
    before stopping, notices, idle auto-collapse and the handle drag.
  - `EdgePanelHost` is implemented in the app over the graph (`AndroidEdgePanelHost`) and faked in
    tests (`FakeEdgePanelHost`).
  - UI:
    - `EdgeHandle`.
    - `EdgePanelLayer`: the panel placed beside the handle within the safe area. Tapping outside
      closes it; tapping the panel background does not.
    - `EdgeNoticeBubble`: notices outlive the panel, which folds away after Close, Minimize or an
      opened system screen. Needs notices carry a "Set up" button.
    - Edges are absolute, so the right edge stays right in Arabic.
- Hosting (`EdgePanelManager`, `EdgePanelHosting`), chosen in this order:
  1. Aura's accessibility service, through `TYPE_ACCESSIBILITY_OVERLAY` windows: no notification
     and no overlay permission, and the panel knows the app in front.
  2. An app overlay (`TYPE_APPLICATION_OVERLAY` with "Display over other apps"), kept alive by
     `EdgePanelService`. This is a `specialUse` foreground service with a quiet notification and
     a Turn off action. If Android refuses to start it from the background, it is retried when
     Aura returns to the front.
  3. Otherwise `NeedsPermission`, and Settings explains what to turn on.
- `OverlayWindow` (`:core:design`):
  - Compose in system windows: optional focus, Back through a key listener and
    `OnBackInvokedCallback`, outside touches, focus loss and status-bar visibility.
  - The panel window is focusable, so Back and Home fold it away.
  - Behind it the app blurs (`FLAG_BLUR_BEHIND` where cross-window blur is on) or dims.
  - In full-screen apps the handle turns transparent and untouchable rather than being removed,
    so inset updates keep arriving.
- Honesty fixes:
  - `TaskController.openFloating` used to report success on phones without freeform windows,
    where Android opens the app full screen. It now refuses with `no_freeform`, and the panel says
    floating windows are not offered here.
  - `floatingSupported` drives the □ button and the Settings explanation.
- Launch transitions (`LaunchAnimations`, 18 `res/anim` files):
  - Fade, slide and depth come in three prepared lengths chosen from the speed setting.
  - Zoom, card and reveal grow from the tapped view through `ActivityOptions` with Android's timing.
  - "System" leaves the transition to Android.
  - Reduced motion uses Android's default.
  - The home screen's style is now editable in Appearance › Motion ("Opening apps").
- Settings › Edge panel (`EdgePanelPage`):
  - Status and what to turn on (accessibility first).
  - "Show panel now".
  - X, □, _ and Stopping apps, each marked Works or Limited from the access the phone really has
    (shell, accessibility service, freeform).
  - Handle: side, position, length, thickness, opacity, hide in full-screen apps.
  - Panel: width, opacity, material, backdrop, controls, recents and how many, auto-collapse.
  - Pinned apps: reorder, remove, add from a searchable sheet; uninstalled ones are marked.
  - Motion: panel animation and speed, opening style and speed. The speed slider is disabled for
    styles that use Android's timing, and says so.
- Quick Settings (`app/tiles`):
  - Four tiles: "Aura Tools" and three "Aura shortcut" tiles. Each runs a tool chosen in Settings
    (`QuickTilePrefs.primaryAction`, `slots`); the main tile opens the tools panel by default.
  - Torch and Do Not Disturb switch inside the tile and show their real state. Without a flash
    the tile is unavailable, with "Not on this phone".
  - Everything else goes through `ToolsPanelActivity`, a translucent panel over the current app.
    Tools that act on the screen (screenshot, lock, recents, split screen, edge panel, volume)
    close the panel first, the screenshot after the shade is gone. When a tool cannot run, the
    panel says what it needs and offers the page that grants it.
  - Windows open only after unlocking (`unlockAndRun`). The torch works on the lock screen, like
    the system tile.
  - Android 14+ uses `startActivityAndCollapse(PendingIntent)`. Long-pressing a tile opens
    Settings › Quick Settings tiles (`TileSettingsActivity`, `QS_TILE_PREFERENCES`).
  - Tiles listen only while the shade shows them. The torch and DND listeners stop with the shade
    unless Aura is on screen.
  - `TileIcons` draws Aura's line icons into white alpha masks for the system to tint.
- Settings › Quick Settings tiles (`QuickTilesPage`):
  - What each tile runs, from a picker that says what each tool needs.
  - "Add" buttons on Android 13+ (`StatusBarManager.requestAddTileService`, Android's answer
    shown as is). Earlier versions explain the Quick Settings editor.
  - The tools panel's tools: order, add, remove. The in-app Quick Tools screen follows the same
    order.
- Test-harness fix: the Settings `scrollTo` now waits for the fling to end. A tap during a fling
  only stops the scroll, so the "Pin an app" button never received it.
- Verification (all on Robolectric):
  - 520 tests across 20 modules, 0 failures.
  - `:feature:edge` 44: controller 24, screen 10, gallery 8 + 2 Arabic, in `docs/images/edge/`.
  - `:feature:settings` 51, new:
    - The edge page's needs and controls with and without hosting.
    - Pinned apps added, reordered and removed.
    - Tiles assigned, added and the panel arranged.
    - `handle("edge")` and `handle("tiles")`.
    - Galleries of both pages, in English and Arabic.
  - App 23, of which 6 are new in `QuickTilesTest`, all against the real graph:
    - The merged manifest offers 4 tiles, bindable only by the system, plus the long-press page.
    - Tile icons are white outlines.
    - The main tile shows the panel, or "Not on this phone" for a missing flash.
    - A shortcut tile hands its tool to the panel.
    - The panel opens Aura for in-app tools and closes.
    - The panel explains a missing permission instead of failing.
  - Debug APK assembled (44 MB).
- Limits (in the final report):
  - Floating windows need a freeform-capable phone or Shizuku/root.
  - Closing another app's task needs Shizuku/root; otherwise Recents opens.
  - Launch transitions are requests, and some apps and skins replace them.
  - Full-screen detection relies on the status bar.
  - Blur needs cross-window blur.
  - The overlay mode needs its notification.
  - Quick Settings placement is up to the user, or Android 13's add prompt.

### Session 1 (cont.) — Luma on Android: engine, page and voice

- `:luma:ui` (Android): Luma's Compose side, shared by her page, the home widget and (next) the
  floating overlay.
  - `LumaPuppet` drives the `:luma:rig` controller. `LumaCharacter` draws the rig through the
    shared vector canvas, only while visible and started, capped for small renderings, and slower
    while she sleeps.
  - `LumaSession` is one conversation for the whole process. It turns assistant output into chat
    items (replies, questions, approvals, task progress, notices, permission cards), speaks one
    utterance at a time with lip-sync from the TTS range callbacks (or an estimate without them),
    and listens through `SpeechInput`. It reference-counts the surfaces that show Luma: voice only
    while a conversation or the floating figure is visible; everything stops when none is.
  - `LumaScreen`: the lit stage, the conversation (older messages fade under the character), the
    composer with the microphone, the approval cards with their expiry, and the voice errors with
    their fix.
- App engine (`app/luma`):
  - `AndroidActionHandler` carries out every planned action with public APIs and reports what
    really happened. A tool already in the requested state says so. A system screen opened in
    place of an action says so (Recents for End task, App info for Force stop). Files go to
    Aura's trash with Undo when the trash is on. A cleanup scan only measures. Theme, dark mode
    and performance changes can be undone.
  - `AndroidDeviceDirectory` resolves apps, contacts (with permission, 30 s cache), files (media
    index, needs media or all-files access) and themes, plus a device snapshot from real readings
    only.
  - `AndroidSpeech`: TextToSpeech with queued start-up and per-language availability checks;
    speech recognition preferring the on-device recognizer, then the system service with
    `EXTRA_PREFER_OFFLINE`. Privacy note for the final report: on phones without an on-device
    recognizer, the system's speech service may process audio according to its own policy.
  - `LumaEngine` wires it together: assistant, planner settings from the user's preferences,
    authorization ledger, the optional Claude provider (only with consent and a stored key), and
    proactive signals from events (battery, thermal status, notifications, the foreground app)
    plus a memory and storage check every 5 minutes while the screen is on. No continuous
    monitoring is requested for Luma.
- Files can open on search results: `find:<filter>` (category, name, modified window) shows the
  matching media-index entries; Luma's "find" requests use it.
- Fix: the all-files capability now uses `Environment.isExternalStorageManager(File)`, which reads
  the same app-op without first looking up the user's volumes.
- Verification (Robolectric):
  - 568 tests across 21 modules, 0 failures.
  - `:luma:ui` 29: session 18, screen 4, gallery 5 + Arabic 2.
  - App 40, of which 17 are new in `LumaActionsTest`, against the real graph:
    - Pages, Files search results, system panels (and "no screen for this"), timers with and
      without a clock app.
    - A missing flash, a tool already off, Do Not Disturb access asked for by name.
    - Delete: asks for all-files access first, trashes with Undo, deletes for good with the trash
      off, never empties a folder.
    - Cleanup scan: measured numbers only, nothing deleted.
    - Dark mode and themes with Undo; unknown themes list the real ones.
    - End task and Force stop without Shizuku say what they need or what opened.
    - End to end through the engine in English and Arabic: "turn on dark mode" changes the
      configuration, Luma replies in the request's language and Undo restores it.

### Session 1 (cont.) — Floating Luma

- `:luma:ui` `FloatingLuma.kt`:
  - `FloatingRules` (pure, JVM-tested) decides her mode from the switches, the app in front and
    the user's tuck: hidden over Aura (her page and widget are there), in full-screen apps and
    games when those switches are on, and per the app's rule. An explicit Show rule for an app
    outranks the full-screen and game switches. It also filters bubbles by mode (tucked away,
    only approvals and High or Critical notices peek out), times them (approvals 30 s, warnings
    12 s, the rest 7 s), picks the dock side from position or fling, and the resting height with
    a little momentum.
  - `FloatingFigure`: the character in her own window. Drag with raw screen coordinates, tap,
    long press to tuck her into the edge, puppet reactions (look, grab, drag, release), an unseen
    badge, and click and long-click semantics for TalkBack.
  - `FloatingBubbleCard` (a notice or an approval beside her, with Review and Close) and
    `FloatingChatPanel` (the compact conversation with Stop, Open page, Close and voice errors).
  - Her bubble and chat use an opacity floor of 0.97 over other apps: Aura cannot blur another
    app's pixels, so glass there needs a denser tint to stay readable.
- App (`app/luma`, `app/overlay`):
  - `FloatingLumaManager` hosts her like the edge panel: inside Aura's accessibility service when
    it is on (no notification), otherwise as an app overlay under the shared foreground service.
  - `FloatingLumaOverlay` has three windows. The figure window stays as an invisible, untouchable
    1 px sentinel while she is hidden, so full-screen changes keep being reported. The bubble
    window never takes focus. The chat window takes focus for typing, closes on an outside touch
    or Back, and sits above her when she is low and below her when she is high. Placement is in
    absolute pixels clear of system bars and cutouts; the settle animation follows the motion
    speed and is skipped with reduced motion or animator scale 0. Size, side, height and opacity
    follow Settings live, and a drag docks her to the nearer edge (or the fling's side) and is
    saved.
  - `OverlayService` replaces `EdgePanelService`: one `specialUse` foreground service and one
    notification for the edge panel and Luma, with an action to turn off each.
  - `AuraGraph.visible` is now a flow: Luma steps aside whenever any Aura screen is visible.
- Settings → Luma: where she runs (the same status and two ways to allow it as the edge panel),
  and per-app visibility (Show, Minimized, Hidden) with an app picker and a note when the rules
  cannot apply without the accessibility service.
- Limitations for the final report:
  - Per-app rules and game detection need the accessibility service: it is the only source of the
    app in front that does not poll usage statistics.
  - Full-screen detection reads whether the status bar is visible in her window's insets.
  - Accessibility overlays are drawn above the keyboard, so the chat is placed high while she
    sits low.
- Verification (Robolectric):
  - 589 tests across 21 modules, 0 failures (Gradle re-ran the changed modules: app 42,
    `:luma:ui` 47, Settings 52).
  - `FloatingRulesTest` (7): the switches, Aura in front, full screen and games, per-app rules
    and the tuck, Show outranking the full-screen and game switches, bubbles per mode and their
    durations, docking and momentum.
  - `FloatingLumaUiTest` (5): tap and drag deltas, long press, the unseen announcement, a bubble's
    Review, Close and timeout, and the compact chat sending and handing over to her page.
  - Galleries: notice (Obsidian), approval (Pearl), chat (Aurora), tucked (Crystal), and Arabic
    chat and bubble. Copies in `docs/images/luma/`.
  - `FloatingLumaOverlayTest` (2), against the real graph and Robolectric's window manager:
    - Without access she adds no window, holds no service and reports the missing permission.
    - With "Display over other apps" she gets a real overlay window of her size that never takes
      focus, under the shared service.
    - With Aura in front she becomes the invisible, untouchable 1 px sentinel, and a warning
      waits; back over another app the warning comes in a bubble window.
    - Switching her off removes every window and stops the service.
  - Settings: the floating status, its two ways to allow it, and per-app rules (change, remove,
    add through the picker).
  - Test note: her figure animates while on screen, so the looper is never idle. The app test
    pauses Robolectric's Choreographer at 16 ms frames and advances time a frame at a time.

### Session 1 (cont.) — Aura Design Studio (`:feature:studio`)

- `StudioController` edits the live `ThemeSpec`. Every change is an `EditHistory` step (slider
  steps with the same key within 700 ms merge) committed to the configuration 300 ms later.
  Undo and redo carry a label ("Undo: Glow").
- Recovery: checkpoints on opening, every three minutes while editing, before applying a theme
  or a page template, before any restore, and on request (newest 16 kept); "undo this session";
  restore the built-in original a theme came from.
- Canvas: the real `SceneRenderer` at phone proportions with a selection layer for moving,
  resizing and rotating, alignment guides, snapping, grouping, layout locking, light/dark
  preview, the interface ghost (status bar, search, navigation) and the time of day.
- Modules:
  - Layers: hierarchy, reorder, visibility, lock, duplicate, copy and paste, group, align and
    distribute, per-layer frame, depth, opacity, rotation, parallax, blend and clip.
  - Widgets: add and configure living widgets (variant, options, accent, shape); Android
    widgets through Home's picker.
  - Wallpaper: system wallpaper, page backgrounds, artwork with parameters, pictures, effects
    and parallax.
  - Color: appearance, light and dark palettes, accents and gradients.
  - Lighting: neon glow, saturation, brightness, ambient lights and the day cycle.
  - Material: every material role with opacity, blur, tint, reflection, roughness, refraction,
    highlight, border, shadow and glow, with a live sample.
  - Shapes: per-role and per-layer shapes (rounded, squircle, circle, ellipse, capsule,
    polygon, star, organic).
  - Motion: speed and intensity, categories, easing, and per-layer animation with a preview.
  - Interaction: tap, long press and drag for Aura's own elements, and tappable areas in
    artwork. No system-wide gestures (§19).
  - Themes: the library (save, save as, duplicate, rename, delete, preview, apply keeping or
    replacing the layout, import, export), recovery and templates (pages and selections,
    inserted as layers or as a page).
- `AndroidStudioHost` (app):
  - Pictures are decoded no larger than the screen's longest side (1080–3200 px) and copied
    into `files/studio/images/` as PNG when transparent, JPEG otherwise, through a temporary
    file.
  - Unreferenced pictures are deleted at most every six hours, only when older than six hours
    and only after every saved JSON file (configuration, backups, themes, checkpoints and
    templates) has been searched for their names.
  - Theme files go through the URIs the system picker grants.
- The canvas draws hosted Android widgets as still previews (`AuraEditorSceneContent`): Android
  delivers a widget's updates to one view only, and that view stays on Home.
- Theme export leaves private pictures and device-bound Android widgets out
  (`ThemeSanitizer.shareable`). Import stays sanitized.
- Built-in layer names: the internal keys built-in themes use as names ("AppDock",
  "world.forest", "Sparkles") read as unnamed, so the Studio and Home's arrange mode call those
  layers by what they show, in the user's language. Names the user gives are kept.
- The shell pauses the tabs' ambient clock and Luma's frame loop while an opaque page (Studio,
  Task Manager, Luma, Search) or the first-run setup covers them.
- Signing: debug and release builds use `keystore/aura-debug.keystore`, the one key
  `.gitignore` lets into git. It is the development key that signed the interim build, so new
  builds install over it and keep the user's settings. It is not a secret (standard debug
  credentials); published builds need their own key.
- Limitations for the final report:
  - Pictures are not part of exported themes; the receiver picks their own.
  - Android widgets are added through Home's picker and shown as still previews in the Studio.
  - Undo labels and built-in page names ("Today", "Core") are English.
- Verification (Robolectric):
  - 631 tests in 22 modules, 0 failures.
  - `StudioControllerTest` (16): history and merging, autosave into the live configuration,
    outside changes, arguments (modules, pages, layers in both Home's and the Studio's forms),
    page and Home locking, grouping, alignment, templates (now leaving a checkpoint when a page
    template replaces a page), checkpoints, the library, import and export, and hosted widgets
    never being copied.
  - `StudioStorageTest` (2): unused old pictures are removed; referenced, recent and unscanned
    ones are kept.
  - `StudioScreenTest` (4): module tabs (including bringing an off-screen tab into view), undo
    and redo from the top bar, Back clearing the selection first, and saving from the library.
  - Galleries: 13 screens across the six themes and 4 in Arabic. Copies in
    `docs/images/studio/`.
  - `ThemeLibraryTest`: export leaves pictures and Android widgets out and keeps the rest.

### Session 1 (cont.) — Release build, formats document, 0.2.0

- Release build (R8, resource shrinking) now completes:
  - `-dontwarn com.google.auto.value.AutoValue`: OpenTelemetry, pulled in by the Anthropic SDK,
    annotates internal classes with this compile-time-only annotation. It was the only missing
    class R8 reported. The SDK ships its own rules for its Jackson reflection.
  - `META-INF/native-image/**` is excluded from the APK. It is GraalVM configuration that
    nothing on Android reads; the SDK's reflection list alone is 4.9 MB uncompressed.
  - `lifecycle-viewmodel` is now declared by `:core:design`, whose overlay windows use
    `ViewModelStore`. Debug builds had it only by accident, through a test-manifest dependency.
- Version 0.2.0 (code 2). The release APK is 9.5 MB; the debug APK is 110 MB because nothing is
  shrunk. Both are signed with the development key, certificate SHA-256 `64a20129…7ecc5588`,
  the same as the interim build.
- `docs/CONFIG_FORMAT.md`, which `ARCHITECTURE.md` already linked to, now exists. It covers
  every stored file, the JSON conventions, `aura.json` and its migrations, theme and template
  documents, export and import rules, theme switching, Studio files and the binary history.
  Writing it from the code turned up stale facts in `ARCHITECTURE.md` §5, now corrected: the
  configuration file is `aura.json` (not `aura-config.json`), 8 snapshots are kept (not 5),
  history is a binary file (not a database) and secrets are a Keystore-sealed file.
- Backups: Studio templates are now in cloud backup and device transfer, and Studio pictures in
  device transfer. Before, a restored design pointed at pictures that did not come along.
  Pictures stay out of cloud backup because of its 25 MB limit per app; a larger backup fails
  entirely.
- Per-app memory in the Task Manager history no longer records 0 MB for an app whose processes
  report no memory figure. Unknown values are skipped, as CPU already was.
- Removed `ConfigCodec.compact`: it was unused, despite its comment.
- Known intermittent test failure: once, `CommsGalleryTest render[dialpad-aura.aurora]` threw a
  `NullPointerException` inside the Compose runtime
  (`CompositionImpl.addPendingInvalidationsLocked`, during the initial composition). There
  were no Aura frames in the stack. The same test passed in the run before and the run after.
  Aura's code writes no Compose state off the main thread, so the cause is not settled; the
  harness runs controllers on background dispatchers while composing. Watch for it again.
- Verification: 631 tests in 22 modules, 0 failures, on the final sources. Both APKs were then
  confirmed up to date with those sources. Checked with `apksigner` and `aapt2`: the APK
  signature verifies, the GraalVM files are gone, and the packaged backup rules include the
  Studio entries. The release build has not been run on a device yet; R8 behaviour at runtime
  is unverified.
