# Aura Launcher — Status

Live status by specification section and by module. Updated at the end of every work session;
details and verification history are in [`DEVELOPMENT_LOG.md`](DEVELOPMENT_LOG.md).

Legend: ✅ implemented and verified · 🧪 implemented, runtime-tested on Robolectric only (needs a
device check) · 🟡 partially implemented · ⛔ blocked · ⬜ not started

There is no emulator in the development container (no KVM). "Tested" means real Android framework
code running under Robolectric, with Roborazzi screenshots. It never means compiled only.
Behaviour that only a device shows (roles, overlays, sensors, thermal, telephony) is marked 🧪
until it is checked on the reference device.

Last full run: **520 tests in 20 modules, 0 failures**, debug APK assembled (2026-12-19).

## By specification section

| § | Feature | Status | Notes |
|---|---------|--------|-------|
| 2 | File manager | 🧪 | Browse, copy, move, rename, delete (trash), share, search, sort, filter, previews, favorites, recents, storage analysis, multi-select, archives, view modes. |
| 2 | Phone and contacts | 🧪 | Dialer, call log, contacts, favorites, search, in-call screen (`InCallService`), default dialer role. |
| 2 | Messaging | 🧪 | SMS and MMS threads, attachments, notifications, search, default SMS role. |
| 2 | Settings | 🧪 | Appearance, home and menu, performance, assistant, integrated apps, apps, permissions, advanced (Shizuku/root), Android pages, data (backup, restore, import, export), edge panel, Quick Settings tiles. |
| 3 | Five-destination navigation | 🧪 | Library · Files · Home · Phone · Settings, with several bar styles. |
| 3 | App library | 🧪 | Cards, lists, categories, spaces, universal search. No small-icon grid. |
| 4 | Edge panel | 🧪 | Pinned, recent and active apps; X, □ and _; per-app page; the three ways of stopping kept separate and confirmed; position, size, look, backdrop and motion settings. |
| 5 | Task Manager | 🧪 | Processes, performance pages with history, startup, services, app history, alerts. Real measurements only. |
| 6 | Home context menu | 🧪 | Configurable items, order and styles. |
| 7 | Luma: character, rig, animation and behaviour | 🧪 | `:luma:rig`, with exported artwork in `luma/artwork/`. |
| 7 | Luma: understanding, planning, authorization, providers | 🧪 | `:core:assistant` (English and Arabic, deterministic, local) and optional Claude (`:core:assistant-claude`, consent first). |
| 7 | Luma on Android: renderer, chat, voice, floating overlay | 🧪 | `:luma:ui` (renderer, page, chat, approvals, voice, floating figure, bubbles, compact chat) and the app's engine and overlay (actions, speech, proactive signals, accessibility or app-overlay hosting) are done and tested in Robolectric. Not yet run on a device. |
| 8 | Quick Settings tiles | 🧪 | "Aura Tools" plus three shortcut tiles, a tools panel over the current app, and an Android 13+ add prompt. |
| 9–13 | Visual system | 🧪 | Layered scenes, lighting, materials, motion, living widgets, AppWidget hosting. |
| 14 | Design Studio | ⬜ | Home arrange mode and the layer sheet exist (`:feature:home`); the studio itself is next. |
| 15 | Six built-in themes | 🧪 | Pearl, Obsidian, Aurora, Organic, Crystal and Living World, each with its own artwork and composition. |
| 16 | Performance profiles | 🟡 | Economy, Balanced and Ultra, adaptive quality, thermal downgrade, rendering stops while hidden. Not yet profiled on a device. |
| 17 | Capabilities and onboarding | 🧪 | Status of every capability, with the reason when unavailable and the supported alternative. |
| 18 | English and Arabic, RTL | 🧪 | Arabic screenshots for every built screen. |
| 19 | Gesture system | — | Intentionally not implemented (out of scope). |
| 21 | Deliverables | 🟡 | Debug APK builds. The final APK, ZIP and reports come after Luma UI and Design Studio. |

## By module

| Module | Kind | Status | Tests |
|--------|------|--------|-------|
| `:core:model` | JVM | ✅ | 27 |
| `:core:graphics` | JVM | ✅ | (covered by `:luma:rig` and `:core:artwork`) |
| `:core:assistant` | JVM | ✅ | 48 |
| `:core:assistant-claude` | JVM | ✅ | 10 |
| `:core:files` | JVM | ✅ | 11 |
| `:core:monitor` | JVM | ✅ | 37 |
| `:core:artwork` | JVM | ✅ | 7 |
| `:core:comms` | JVM | ✅ | 20 |
| `:luma:rig` | JVM | ✅ | 22 |
| `:tools:luma-export` | JVM tool | ✅ | — |
| `:core:design` | Android | 🧪 | 27 |
| `:core:data` | Android | 🧪 | 16 |
| `:core:system` | Android | 🧪 | 12 |
| `:core:widgets` | Android | 🧪 | 17 |
| `:feature:home` | Android | 🧪 | 18 |
| `:feature:library` | Android | 🧪 | 27 |
| `:feature:files` | Android | 🧪 | 20 |
| `:feature:comms` | Android | 🧪 | 41 |
| `:feature:settings` | Android | 🧪 | 51 |
| `:feature:tasks` | Android | 🧪 | 44 |
| `:feature:edge` | Android | 🧪 | 44 |
| `:luma:ui` | Android | 🧪 | 29 |
| `:app` | Android app | 🧪 | 40 |

## Resuming development

1. Prerequisites:
   - JDK 21.
   - Android SDK with platform 37.2 (`compileSdk`) and build tools. Its path goes in
     `local.properties` as `sdk.dir`.
   - The Gradle wrapper downloads Gradle 9.9.4.
2. Build the app: `./gradlew :app:assembleDebug` writes `app/build/outputs/apk/debug/app-debug.apk`.
3. Tests:
   - JVM modules: `./gradlew :core:model:test`, and so on.
   - Android modules: `./gradlew :feature:edge:testDebugUnitTest`, and so on.
   - Run one Gradle invocation at a time.
4. Screenshots: `./gradlew :feature:settings:recordRoborazziDebug` writes
   `build/outputs/roborazzi/*.png`. Images are only written in record mode. Copies for the docs
   are half-size JPEGs in `docs/images/`.
5. Next work, in order:
   - Design Studio.
   - Final integration, device profiling, release APK, ZIP and reports.
