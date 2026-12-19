# Aura Launcher

A next-generation Android home launcher: layered neon-glass visual system, Design Studio, desktop-style
edge panel and task manager, integrated files / phone / messaging / settings, and **Luma**, an original
animated personal assistant.

* Architecture: [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md)
* Roadmap & acceptance criteria: [`docs/ROADMAP.md`](docs/ROADMAP.md)
* Status by feature and module, and how to resume: [`docs/STATUS.md`](docs/STATUS.md)
* Development log (decisions, verification): [`docs/DEVELOPMENT_LOG.md`](docs/DEVELOPMENT_LOG.md)

Build the app (needs the Android SDK, see `docs/STATUS.md`):

```bash
./gradlew :app:assembleDebug          # app/build/outputs/apk/debug/app-debug.apk
./gradlew :core:model:test            # a pure-JVM module's tests
./gradlew :feature:edge:testDebugUnitTest   # an Android module's tests (Robolectric)
```
