# Aura Launcher — Roadmap

Status legend: ✅ implemented & verified · 🟡 partially implemented · 🧪 implemented, runtime-tested on JVM/Robolectric only · ⛔ blocked · ⬜ not started

The live per-module status table is in `docs/STATUS.md`. This file defines the phases, their
dependencies and the acceptance criteria used to mark work complete.

## Phase 1 — Foundation
Depends on: nothing.
* Gradle multi-module project, version catalog, wrapper.
* Pure-JVM core modules: `:core:model`, `:core:assistant`, `:luma:rig`.
* Android SDK provisioning, `:app` shell registered as HOME launcher.

Acceptance: `./gradlew build` succeeds; app installs, appears in the "default home app" chooser,
lists and launches apps.

## Phase 2 — Core functional systems
Depends on: Phase 1.
* Home screen pages, app library (cards/list/categories/spaces), universal search.
* Five-destination navigation bar (Library · Files · Home · Comms · Settings).
* File manager, phone/contacts, messaging, central settings.
* Config persistence with migrations and recovery.

Acceptance: each destination is functional against real platform data (LauncherApps, file system,
ContactsContract, CallLog, Telephony providers); settings survive process death; config migration
tests pass.

## Phase 3 — System utilities and multitasking
Depends on: Phase 2, capability registry.
* Edge panel overlay (pinned/recent apps, X/□/_ controls via supported APIs).
* Task manager (processes, performance pages, startup, services, history, alerts).
* Home long-press context menu, Quick Settings tiles.

Acceptance: every control either performs a real platform action or is shown as unavailable with
the reason and the supported alternative; statistics come from real measurements only.

## Phase 4 — Visual architecture
Depends on: Phase 2.
* Scene renderer, layered artwork, parallax, lighting, materials, motion engine, widget library.

Acceptance: Roborazzi screenshots of each theme render correctly; animations stop when the
launcher is not visible; profiles change blur/shader/frame-rate behaviour.

## Phase 5 — Design Studio and themes
Depends on: Phase 4.
* Canvas editor with layer hierarchy, direct manipulation, guides, grouping, locking, undo/redo,
  autosave, recovery, all studios, theme library with import/export.
* Six built-in themes.

Acceptance: edits persist and round-trip through export/import; undo/redo is exact; themes are
visually distinct compositions (not recolours).

## Phase 6 — Luma
Depends on: Phase 1 (rig/brain), Phase 3 (monitoring), Phase 2 (comms/files for actions).
* Original character, animation library, state machine, voice (TTS/STT), text chat,
  notifications, monitoring alerts, authorized actions, floating overlay.

Acceptance: every listed animation exists and transitions smoothly; EN/AR commands resolve to the
right actions in tests; sensitive actions always require confirmation.

## Phase 7 — Integration and optimisation
* Permission flows, rendering optimisation, startup time, localisation (EN/AR, RTL).

## Phase 8 — Testing and delivery
* Robolectric/Compose tests, screenshot tests, APK, ZIP archive, reports.

## Known environment constraints (development container)
* No KVM → no Android emulator. Runtime verification uses Robolectric (real Android framework
  code on the JVM) and Roborazzi screenshots. Device-only behaviour (telephony roles, overlays,
  sensors, thermal) is verified by code review and must be confirmed on a real device.
