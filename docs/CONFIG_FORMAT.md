# Aura configuration and file formats

What Aura stores, where, and in which format. The Kotlin sources named here are authoritative:
every field, its type and its default are declared in `:core:model` (configuration and themes)
and `:feature:studio` (templates). This document explains the structure and the rules around it.

## 1. Files at a glance

All paths are inside the app's private storage (`/data/data/com.aura.launcher/`).

| Path | Format | Written by | Backed up |
|---|---|---|---|
| `files/config/aura.json` | `AuraConfig` JSON, `schemaVersion` | `ConfigStore` | cloud + transfer |
| `files/config/backups/aura-<time>_<reason>.json` | `AuraConfig` JSON | `ConfigStore` | cloud + transfer |
| `files/config/backups/damaged-<time>.json` | the unreadable file, kept as found | `ConfigStore` | cloud + transfer |
| `files/themes/<id>.json` | theme document (`aura-theme`) | `ThemeLibrary` | cloud + transfer |
| `files/studio/checkpoints/cp-<time>_<reason>.json` | theme document (`aura-theme`) | `StudioStorage` | no |
| `files/studio/templates/<id>.json` | template document (`aura-template`) | `StudioStorage` | cloud + transfer |
| `files/studio/images/img-<id>.jpg` or `.png` | picture copied in for an image layer | `AndroidStudioHost` | transfer only |
| `files/monitor/history.aurm` | binary metric history | `MonitorRepository` | no |
| `files/monitor/alerts.tsv` | tab-separated alert log | `MonitorRepository` | no |
| `files/weather/last.json` | last weather response | `WeatherService` | no |
| `files/secrets` | JSON map of sealed values | `SecretStore` | no |
| `shared_prefs/aura_comms.xml` | small Android preferences | `CommsSystem` | no |
| `<volume>/.aura-trash/` | files moved to Aura's trash | `:core:files` `Trash` | no |

"Cloud" is Android's cloud backup and "transfer" is device-to-device transfer, as set in
`app/src/main/res/xml/data_extraction_rules.xml`. Pictures go with a device transfer only,
because cloud backup has a 25 MB limit per app and a backup that exceeds it fails entirely.
After a cloud restore, image layers keep their place and the user picks the pictures again.

## 2. JSON conventions

All JSON files are written by kotlinx.serialization with the settings in `ConfigCodec.json`:

- UTF-8, pretty-printed with a two-space indent.
- **Defaults are written** (`encodeDefaults`), so a file shows every setting it relies on.
  Null values are left out (`explicitNulls = false`).
- **Reading is forgiving.** Unknown keys are ignored, missing keys take their defaults, and an
  unknown enum value or a `null` for a non-null field falls back to the field's default
  (`coerceInputValues`). Files written by newer or older versions therefore still load.
- **Enums** are written by their Kotlin name: `"Balanced"`, `"FrostedGlass"`, `"Top"`.
- **Polymorphic values** (layer content, shapes, actions) carry a `"type"` discriminator holding
  the `@SerialName`, for example `{"type": "navigate", "destination": "TaskManager"}`.
- **Fixed colours** (`ArgbColor`) are written as `"#AARRGGBB"`. Reading also accepts `"#RGB"`
  and `"#RRGGBB"`, with the leading `#` optional.
- **Colour references** (`ColorRef`) are either a palette role, optionally with an alpha
  multiplier, or a fixed colour: `"cyan"`, `"surface@0.4"`, `"#FF22E4F0"`. Roles follow the
  active palette, so they stay correct when light and dark mode switch. The roles are
  `background`, `backgroundAlt`, `surface`, `surfaceElevated`, `onBackground`, `onSurface`,
  `onSurfaceMuted`, `outline`, `primary`, `secondary`, `tertiary`, `cyan`, `blue`, `violet`,
  `emerald`, `rose`, `warm`, `success`, `warning` and `danger`.

## 3. The configuration file: `aura.json`

Root object `AuraConfig` (`core/model/.../config/AuraConfig.kt`):

| Key | Type | Holds |
|---|---|---|
| `schemaVersion` | int | Version of this structure (currently `1`, see §4) |
| `theme` | `ThemeSpec` | The theme in use, with the user's home pages (§5) |
| `navigation` | `NavigationPrefs` | Bottom bar labels, haptics, emphasized Home |
| `home` | `HomePrefs` | Layout lock, page indicator, current page, search bar |
| `contextMenu` | `ContextMenuPrefs` | Long-press menu items (each an `AuraAction`), style and speed overrides |
| `library` | `LibraryPrefs` | Presentation (`Cards`, `List`, `Categories`, `Spaces`, `Compact`), sort, spaces, hidden apps, renamed labels, favourites |
| `edgePanel` | `EdgePanelPrefs` | Side, handle geometry and opacity, panel width, pinned apps, recents, controls, animation, backdrop, auto-collapse |
| `luma` | `LumaPrefs` | Floating assistant, size, docking, interruption level, voice, speaking style, per-app visibility rules, quiet hours, warning thresholds, AI provider |
| `performance` | `PerformancePrefs` | Profile (`Economy`, `Balanced`, `Ultra`), thermal awareness, blur, shader and parallax overrides |
| `files` | `FilesPrefs` | View mode, sort, hidden files, favourites, delete confirmation, trash |
| `comms` | `CommsPrefs` | Default tab, photos, call-log grouping, delivery reports, dial tones |
| `taskManager` | `TaskManagerPrefs` | Sample interval, history retention, background sampling, alert thresholds |
| `quickTiles` | `QuickTilePrefs` | Aura Tools tile action, tools list, the three shortcut tiles, the quick note |
| `general` | `GeneralPrefs` | Language (`System`, `English`, `Arabic`), onboarding, haptics, 24-hour clock, keep layout on theme change |
| `privileged` | `PrivilegedPrefs` | Whether to use Shizuku (when set up) and root (off by default) |
| `weather` | `WeatherPrefs` | Consent, device location or a city, units |

Privacy-relevant fields:

- `luma.provider.kind` is `Local` unless the user picks `Claude`. The external provider is used
  only when `luma.provider.consentGiven` is `true`. The `share*` flags list what may be sent;
  notifications, contact names and file names are off by default.
- `weather.consented` must be `true` before any weather request. Requests carry only
  coordinates rounded to about 1 km.
- The API key is never in this file. It is sealed in `files/secrets` (§8).

### Saving and loading

- **Saving.** A change applies in memory at once and is saved 400 ms after the last change,
  through Android's `AtomicFile`: a crash leaves either the old file or the new one, never a
  partial file.
- **Snapshots** go to `config/backups/` before a migration, an import, a reset or a restore,
  and at most once an hour during normal use. The newest 8 are kept.
- **Loading** parses the JSON and reads `schemaVersion` (a missing value means version 0).
  Migrations then run (§4) and the result is decoded.
  - **From a newer Aura:** the file is decoded as far as the current schema allows, with
    unknown fields dropped. A snapshot named `newer-version` keeps the original.
  - **Unreadable:** the file is kept as `damaged-<time>.json`. The newest backup that decodes
    is restored; if none does, defaults are used. Settings then shows a notice saying which
    happened.

## 4. Schema versions and migrations

`ConfigCodec.CURRENT_SCHEMA` is the version this build writes. Migrations work on raw JSON
(`JsonObject`), so they can rename or move fields the current classes no longer know about.
They form a chain keyed by the version they upgrade *from* (`ConfigMigrations`). Each step
also sets `schemaVersion` to the next number.

| From | To | Change |
|---|---|---|
| 0 (no `schemaVersion`) | 1 | Renames the top-level keys `assistant` to `luma` and `edge` to `edgePanel` |

To change the structure:

1. Increase `CURRENT_SCHEMA`.
2. Add a `JsonMigration` keyed by the old version to `ConfigMigrations.Default`.
3. Add a test that decodes a file in the old shape.

Adding a field with a default needs no migration, and neither does removing one, because
unknown keys are ignored.

## 5. Theme documents (`aura-theme`)

Saved themes, exported theme files and Studio checkpoints share one envelope:

```json
{
  "format": "aura-theme",
  "formatVersion": 1,
  "theme": { "id": "…", "name": "…", "light": { … }, "dark": { … }, "scene": { … } }
}
```

`ConfigCodec.decodeTheme` also accepts a bare theme object without the envelope. A
`formatVersion` up to 10 versions newer is read as far as possible; anything newer is refused.

### `ThemeSpec`

| Key | Holds |
|---|---|
| `id`, `name`, `description`, `author` | Identity. Imported themes get a fresh `id`. |
| `builtIn`, `baseId`, `revision` | Whether this is one of Aura's own themes (never true for saved, exported or imported themes), the theme it was derived from (for "restore original") and an edit counter |
| `mode` | `System`, `Light` or `Dark` |
| `light`, `dark` | `Palette`: eight base colours, a `neon` set (`cyan`, `blue`, `violet`, `emerald`, `rose`, `warm`), which neon colours act as `primary`, `secondary` and `tertiary`, and the `success`, `warning` and `danger` colours |
| `lighting` | `LightingSpec`: glow, ambient, edge light, reflection, shadow, colour bleed, key-light angle, neon saturation and brightness, time-of-day shift, and `ambientLights` |
| `materials` | Map from a material role to a `MaterialSpec`. Roles: `card`, `widget`, `panel`, `nav`, `chip`, `sheet`, `dialog`, `menu`, `edge`, `input`, `bubble`, `accent`; themes may add their own. A missing role falls back to `card`. |
| `motion` | `MotionSpec`: speed, intensity, spring stiffness and damping, page transition, app-launch style and speed, easing (with custom cubic points), parallax, magnetic pull, ripples, stagger, disabled categories, per-category speed scale, reduce-motion mode |
| `typography` | Font family, clock font, scale, weights, letter spacing |
| `shapes` | Default `ShapeSpec` for cards, widgets, buttons, chips, sheets, dialogs and icons |
| `scene` | `SceneSpec`: the pages (below) and the index of the home page |
| `menu`, `nav` | Look of the long-press menu (`Orbit`, `Bloom`, `Stack`, `Arc`, `Bubbles`, `List`) and of the bottom bar |
| `cardArt` | How the Library draws app cards (`Artwork`, `Glass`, `Minimal`, `Poster`) |
| `useSystemWallpaper` | Show the system wallpaper instead of the theme's own backgrounds |

`MaterialSpec` describes a surface: `kind` (`FrostedGlass`, `LiquidGlass`, `Pearl`, `Ceramic`,
`Matte`, `Metallic`, `Titanium`, `Holographic`, `Iridescent`, `Transparent`, `Illuminated`),
`opacity`, `blur` (dp), `tint`, `tintStrength`, `reflection`, `roughness`, `refraction`,
`highlight`, `border`, `shadow` and `glow`.

### Pages and layers

A page (`PageSpec`) has an `id`, a `name`, a `parallax` switch, a `designHeight` and its
`layers`. Layers are drawn by increasing `depth`; equal depths keep list order.

**Coordinates.** Positions and sizes use *page-width units*: 1.0 is the width of the page.

- A `Frame` is `x`, `y`, `width`, `height` and an `anchor` (`Top`, `Center` or `Bottom`).
- `y` is measured from the anchor line: down from the top edge, from the vertical centre, or up
  from the bottom edge to the frame's bottom.
- A negative `height` means "cover the whole page", as background layers do.
- `designHeight` is the page height the composition was made for. The default, 1.56, is the
  launcher's safe area on a Galaxy S24 Ultra. Taller screens spread anchored frames apart;
  shorter screens scale the page down.

`LayerSpec` fields:

| Key | Holds |
|---|---|
| `id`, `name` | Identity. An empty name makes the editors show a translated name for the content. |
| `kind` | `Background`, `Artwork`, `Light`, `Widget`, `Interactive`, `Effect` or `Group` |
| `frame`, `rotation`, `depth`, `opacity`, `visible`, `locked` | Placement and state |
| `clip` | Optional `ShapeSpec` outline |
| `material`, `materialOverride` | A material role from the theme, or a material of its own |
| `lighting` | Per-layer glow (colour, intensity), edge light, shadow |
| `animation` | `None`, `Float`, `Pulse`, `Rotate`, `Drift`, `Shimmer`, `Breathe`, `Sway` or `Orbit`, with amplitude, period and phase |
| `parallax` | Tilt parallax factor; 0 keeps the layer fixed |
| `blend` | Blend mode with the layers below |
| `content` | What the layer shows (below) |
| `interaction` | Tap and long-press actions, drag behaviour (`None`, `Move`, `Elastic`), press feedback, haptics |
| `groupId` | The group layer this layer belongs to |
| `mirrorInRtl` | Mirror the horizontal position in Arabic and other right-to-left layouts |

`content` types:

| `type` | Fields | Shows |
|---|---|---|
| `artwork` | `painter`, `params`, `colors`, `seed`, `regions` | Procedural art drawn in code by a named painter in `:core:artwork`. `regions` are tappable areas with actions. |
| `gradient` | `gradient` (`Linear`, `Radial` or `Sweep`, with stops, angle, centre, radius) | A gradient |
| `solid` | `color` | A flat colour |
| `image` | `uri`, `scale` (`Crop`, `Fit`, `Fill`), `blur`, `dim`, `tint` | A picture. Studio pictures are `file:` URIs into `files/studio/images/`. |
| `light` | `color`, `intensity`, `falloff` | A soft light |
| `widget` | `widget`: `type`, `variant`, `options`, `shape`, `accent` | One of Aura's living widgets |
| `app_widget` | `appWidgetId`, `provider`, `label` | A hosted Android widget. The id belongs to this device's widget host. |
| `app` | `packageName`, `activity`, `label`, `style` (`Orb`, `Card`, `Pill`, `Glyph`) | An app tile |
| `text` | `text`, `role`, `color`, `align` | Text |
| `effect` | `effect` (`Particles`, `Fireflies`, `Rain`, `Snow`, `Sparkles`, `Bubbles`, `Stars`, `Dust`), `density`, `color`, `speed` | Animated particles |
| `group` | none | A container for grouped layers |

The widget types are `Clock`, `Greeting`, `Calendar`, `Agenda`, `Weather`, `Media`, `Battery`,
`Performance`, `Notifications`, `Contacts`, `RecentFiles`, `Storage`, `Photos`, `AppCategory`,
`AppDock`, `Assistant`, `Notes`, `Timer`, `QuickToggles` and `Search`.

Widget `options` are a flat string map, so new options never break older files. The documented
keys are listed in `WidgetOptions`. Examples: `style` (`digital`, `analog`, `orbit`,
`stacked`), `use24h`, `seconds`, `date`, `apps` (comma-separated packages), `max`, `units`,
`graph` (`cpu`, `memory`, `network`, `battery`).

`ShapeSpec` types:

| `type` | Fields |
|---|---|
| `rounded` | `radius`, optional per-corner radii, `smoothing` |
| `circle`, `ellipse`, `capsule` | none |
| `polygon` | `sides`, `rounding`, `rotation` |
| `star` | `points`, `innerRatio`, `rounding`, `rotation` |
| `blob` | `seed`, `lobes`, `wobble`, `animate` |
| `cut` | `cut` |
| `squircle` | `exponent` |
| `path` | `svg`: SVG path data in a 0..1 square |

Sizes in shapes, materials and shadows are in dp.

### Actions

Taps, long presses, menu items and interactive regions hold an `AuraAction`:

| `type` | Fields | Does |
|---|---|---|
| `open_app` | `packageName`, `activity`, `userSerial` | Opens an app; `userSerial` picks another profile, such as a work profile |
| `navigate` | `destination`, `argument` | Opens a place in Aura (`TaskManager`, `DesignStudio`, `Files`, …) |
| `shortcut` | `packageName`, `shortcutId` | Opens an app shortcut |
| `url` | `url` | Opens a web link |
| `dial` | `number` | Opens the dialer with the number filled in; never places the call |
| `tool` | `tool` | Runs a quick tool (flashlight, screenshot, split screen, …) |
| `ask_luma` | `prompt` | Opens Luma, optionally with a prompt |
| `context_menu`, `expand`, `none` | none | Opens the home menu, expands a card, does nothing |

Sensitive operations, such as sending a message, calling or deleting, cannot be written as an
action. They exist only as assistant actions, which always ask the user first.

## 6. Exporting, importing and switching themes

**Export** (`ThemeLibrary.export`, `ThemeSanitizer.shareable`) writes a theme document with
`builtIn` set to false. Two things stay behind:

- Hosted Android widgets are removed. Their ids mean nothing on another device.
- Image layers keep their place, but their pictures are emptied. Pictures are private copies or
  picker permissions that do not travel. `android.resource:` pictures stay.

**Import** (`ThemeLibrary.import`, `ThemeSanitizer.sanitize`) treats the file as untrusted:

- Files over 4 MiB are refused.
- At most 12 pages and 120 layers per page are kept. Names are cut to 80 characters and texts
  to 400.
- Hosted Android widgets are removed.
- Image layers may only use `content:` or `android.resource:` URIs; any other picture is
  emptied.
- Link actions may only open `http` and `https` URLs. Prompts in `ask_luma` actions are dropped,
  so a theme can open Luma but never speak for the user.
- Numbers are clamped to the ranges the renderer supports.
- The theme gets a fresh id. The import reports how many layers were removed and how many
  values were changed.

**Switching themes** (`ThemeSwitch`) with `general.keepLayoutOnThemeChange` on (the default)
splits layers in two:

- Art layers (`Background`, `Artwork`, `Light`, `Effect`) come from the new theme.
- Everything else (widgets, app tiles, hosted widgets, interactive elements, groups) stays.
  These belong to the user.

Pages pair up by position. Extra user pages reuse the new theme's last page of art. With the
setting off, the new theme is applied exactly as designed.

## 7. Design Studio files

- **Checkpoints** are theme documents, one per recovery point. They are named
  `cp-<yyyyMMdd-HHmmss-SSS>_<reason>.json`. The reasons are `session-start`, `autosave`,
  `before-apply` (a template), `before-import`, `before-restore`, `before-reset` and `manual`.
  A checkpoint identical to the newest one is not written again. The newest 16 are kept.
- **Templates** are user-made page or element templates:

  ```json
  {
    "format": "aura-template",
    "formatVersion": 1,
    "template": {
      "id": "…", "name": "…", "kind": "Page",
      "layers": [ … ], "designHeight": 1.56, "parallax": true,
      "createdMs": 0, "source": ""
    }
  }
  ```

  `layers` uses the `LayerSpec` format from §5. `kind` is `Element` or `Page`:
  - An element template is a group of layers added to the current page. Its frames are relative
    to the template's top-left corner.
  - A page template is a whole page. It is added as a new page or replaces a page's layout.

  Built-in templates live in code and are never written to storage.
- **Pictures** are re-encoded on import:
  - The longest side is capped at the screen's longest side, kept between 1080 and 3200 px.
  - Pictures with transparency are stored as PNG; the rest as JPEG at quality 90.
  - A picture is written to a `.part` file and then renamed, so a half-written picture never
    appears.
  - The Studio deletes a picture once no JSON file in the app's storage refers to it, whether
    the configuration, a backup, a saved theme, a checkpoint or a template. Pictures less than
    6 hours old are always kept, because one just added may not be saved anywhere yet. If any
    file can't be read, nothing is deleted.

## 8. Other files

- **`monitor/history.aurm`** holds performance history in a compact binary format:
  - It starts with the magic number `AURM` and a 16-bit format version (currently 1). A newer
    version is refused rather than misread.
  - Each series is named by a key such as `cpu.total`, `mem.used`, `gpu.load`, `net.rx`,
    `battery.temp` or `battery.current`. The keys are listed in `core/monitor/.../History.kt`.
  - Samples older than `taskManager.historyRetentionHours` are dropped.
  - Only real measurements are stored. A metric the device does not expose has no series at all,
    so it is never recorded as zero.
- **`monitor/alerts.tsv`** is the performance alert log, one tab-separated line per alert.
- **`weather/last.json`** caches the last weather report. It is reused for 30 minutes, shown
  while a fresh report loads, and shown when a request fails.
- **`secrets`** holds a JSON object of values sealed with AES-256-GCM under a non-exportable
  Android Keystore key, which is hardware-backed where the device supports it. A sealed value
  is a version byte, the IV and the ciphertext, in Base64. The file is excluded from backups:
  its key cannot leave the device, so a copy elsewhere could never be opened.
- **`.aura-trash/`** sits at the root of each storage volume. Each file moved to the trash is
  stored under `files/<id>`, with a JSON record of its original location. A `.nomedia` file
  keeps the trash out of the gallery.
