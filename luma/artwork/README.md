# Luma — character artwork

Luma is Aura's assistant: a luminous pearl spirit with petal fins, a floating halo ring, a
heart-core gem whose colour shows its mood, two floating mitten hands and a wisp tail.

All files here are **generated from the production rig** (`luma/rig`) by `tools/luma-export`,
so the artwork always matches what the launcher draws at runtime. Nothing is hand-drawn bitmap
art; the character is a procedural, spring-driven vector rig.

| Path | What |
|---|---|
| `luma_hero_dark.png`, `luma_hero_light.png` | 1024 px hero renders |
| `luma_transparent_512.png` | Transparent render (for docs and store assets) |
| `expressions_dark.png`, `expressions_light.png` | All 20 expressions |
| `svg/luma_master_*.svg` | Resolution-independent vector masters (dark / light) |
| `svg/expression_*.svg` | One vector file per expression (transparent background) |
| `animations/*.gif` | 20 fps previews of every behaviour, driven by the real state machine |
| `animations/*_strip.png` | 8-frame sprite strips of the same sequences |

Animated behaviours exported: idle, greeting (dark and light), speaking (English and Arabic
lip-sync), listening, thinking, working, celebrate, task failed, notification, warning,
sleep → wake, drag (secondary motion), pointing, tap reactions, emotion tour, disappear.

Regenerate everything:

```bash
./gradlew :tools:luma-export:run --args="$(pwd)/luma/artwork all"
# or: stills | svg | animations | preview
```

## Design notes

- **Silhouette**: rounded gumdrop body tapering into a wisp tail; petal fins that curl outward;
  a tilted halo ring that passes in front of and behind the body (true depth ordering).
- **Palette**: pearl white body (`#FFFFFF → #F3EEFF → #CFC2F3`), cool cyan rim (`#5FF2FF`) on the
  left and warm violet rim (`#B48CFF`) on the right, neon fin tips, mood-coloured heart core.
- **Light**: additive glow, rim light and subsurface core light on dark backgrounds; on light
  backgrounds glows become tinted haze and a soft violet contour keeps the silhouette readable.
- **Motion**: ~66 animated channels, each on a damped spring tuned per body part (floppy fins and
  tail overshoot and trail; eyes and mouth are fast). Breathing, hover, blinking, saccades, gaze
  and pointing are procedural; gestures are keyframed clips layered on the springs.
