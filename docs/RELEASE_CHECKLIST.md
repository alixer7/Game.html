# Release checklist (phone build)

What has been checked in the repository, and what only you can do before publishing.

## Checked here

* **Classic gameplay is the original, bit for bit**: 3 full matches x 18000 steps against the original C++
  (`tests/Core.Tests`, `MatchGoldenTests`), plus animation, ball, humanoid, skinning goldens. 24/24 tests pass.
* **Modern gameplay** (the default): measured in live matches (`ModernControlTests`): free 360-degree control,
  turn latency, pass assist <= 10%, realistic speeds and masses, a 90 s match with a scripted human runs.
* **The Unity layer compiles** (Runtime + Editor) with the Input System and with the legacy input manager
  (`tests/UnityCompileCheck`, against Unity's API reference assemblies; Unity itself is not available here).
* **No real brands by default**: fictional teams / players / kits, generated pitch-side boards; the importer skips
  real club logos / kits and the original sponsor boards ("Skip real brands", on by default).
* **No third-party trademarks** of football games or federations in the game or its texts.
* **Licences**: everything in the game is public domain or BSD (fastapprox); the notices are shown in the game
  (menu > Licences) and listed in `THIRD_PARTY_NOTICES.md`.
* **No data collection** by the game code: no network access, no analytics, no ads, no accounts.

## Not checked here (needs Unity or a phone)

* Building and running in Unity 6 / on an Android phone: the code is compile-checked, not run. Try it in the editor
  first (Game view with the Device Simulator, e.g. a 3120 x 1440 phone), then on the phone.
* Frame rate on the phone (target 120 fps, render scale ~0.75 on 1440p panels, `DeviceLayout`).
* The feel of the controls: the numbers above are measured, the feel is yours to judge. Every value is in
  `Core/GameplayProfile.cs` (`Modern`).

## Before publishing (your part)

1. **Your League Soccer data**: if you import it, make sure its teams, players, kits and logos are fictional or that
   you have the rights. Real club / player names and kits need licences.
2. **Name and icon**: check that "League Soccer" and your icon are not someone else's trademark in your stores'
   countries.
3. **Player settings**: menu *Gameplay Football > Configure Android Phone Build* (landscape, IL2CPP ARM64, frame
   pacing, full screen), then set your company name, package name, icon and signing key.
4. **Store forms**: Google Play's Data safety form (the game code collects nothing; check what your Unity services
   settings add), content rating questionnaire, privacy policy (required by Google Play for every app).
5. **Unity licence**: publishing with Unity requires a Unity plan that matches your revenue.
