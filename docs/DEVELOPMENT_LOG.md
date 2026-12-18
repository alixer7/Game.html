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
