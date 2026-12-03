# Kora Pro · كورة برو

لعبة كرة قدم واقعية للهواتف مبنية بمحرك **Godot 4.7** (العارض Mobile / Vulkan).
A realistic football game for phones, built with **Godot 4.7** (Mobile renderer / Vulkan).

---

## العربية

### التثبيت على الهاتف (أندرويد)
1. حمّل الملف `release/KoraPro.apk` من هذا الفرع (الحجم نحو 69 ميغابايت).
2. افتحه على الهاتف واسمح بـ«التثبيت من مصادر غير معروفة» عندما يطلب النظام ذلك.
3. المتطلبات: أندرويد 7.0 أو أحدث بمعالج 64 بت (arm64). تعمل اللعبة بـ Vulkan، وتنتقل تلقائياً إلى OpenGL ES 3 على الأجهزة الأقدم.

### طريقة اللعب
- **الإبهام الأيسر:** عصا تناظرية عائمة في أي مكان من النصف الأيسر من الشاشة. الحركة حرة 360 درجة، وكلما دفعت العصا أكثر زادت السرعة، واسحب خارج الدائرة للركض السريع.
- **الهجوم:** تمرير، تسديد، بينية، عالية (عرضية من الأطراف). كل ركلة تُنفَّذ لحظة رفع إصبعك عن الزر، ومدة الضغط تحدد القوة (يظهر شريط القوة تحت اللاعب).
- **التمرير والتسديد المباشر:** اضغط قبل وصول الكرة.
- **الدفاع:** تبديل اللاعب، افتكاك، زحلقة، والضغط المطوّل على «ضغط» لمراقبة المهاجم.
- **المؤشرات:** المؤشر الأصفر فوق رأس لاعبك مع اسمه ورقمه، والسهم عند قدميه يوضح اتجاه العصا بدقة. وعند تجهيز تمريرة تظهر دائرة تحت زميلك المستهدف.
- يعمل أيضاً بلوحة المفاتيح ويد التحكم: الأسهم أو WASD للحركة، J/Space تمرير، K تسديد، L بينية، I عالية، Shift ركض، Esc إيقاف.

### المميزات
- **قوانين حقيقية:** التسلل، والأخطاء والبطاقات (منها الطرد بسبب حرمان فرصة هدف محققة)، وضربات الجزاء، والركلات الحرة مع الحائط، والركنيات، ورميات التماس، وركلات المرمى، والوقت بدل الضائع، والشوطان.
- **فيزياء الكرة:** مقاومة الهواء مع ظاهرة «أزمة السحب»، وتأثير ماغنوس (الكرات المقوسة)، والارتداد والدوران والاحتكاك بالعشب، والقائمان والعارضة والشباك.
- **حركات حقيقية:** حركات ملتقطة بالتقاط الحركة (Rocketbox) ونحو 290 حركة كرة قدم (تمرير، تسديد، رأسيات، استلام، تدخلات، تصديات حراس). كل ركلة تُخطَّط بحيث تلتقي القدم بالكرة في لحظة التماس.
- **ذكاء جماعي:** شكل الفريق في الهجوم والدفاع، والمراقبة والضغط والتغطية، وتحركات الدعم والجري خلف الدفاع، وقرارات مبنية على تقدير المخاطرة والقيمة لكل تمريرة ومراوغة وتسديدة وعرضية. وحارس مرمى بزمن استجابة وتمركز وخروج وتوزيع.
- **ملعب كامل:** مدرجان بشكل وعاء، وجمهور متحرك يتفاعل مع اللعب، وسقف وإضاءة كاشفة، ولوحات إعلانية LED، ووضع نهاري وليلي.
- **كاميرا البث التلفزيوني** بثلاثة أوضاع، وكاميرا خاصة لضربات الجزاء والاحتفالات.
- **واجهة عربية وإنجليزية،** ولوحة نتيجة، وخريطة مصغرة، وإحصاءات المباراة.

---

## English

### Install (Android)
1. Download `release/KoraPro.apk` from this branch (about 69 MB).
2. Open it on the phone and allow "install from unknown sources" when asked.
3. Requires Android 7.0+ on a 64-bit (arm64) device. The game runs on Vulkan and falls back to OpenGL ES 3 on older GPUs.

### Controls
- **Left thumb:** a floating analog stick anywhere on the left half of the screen. Movement is fully 360°, pushing further runs faster, and sliding past the ring sprints.
- **Attack:** PASS, SHOOT, THROUGH, LOB (a cross from wide areas). Every kick is played the moment you lift your finger; how long you hold sets the power (shown in the bar under the player). Press just before the ball arrives for a first-time pass or shot.
- **Defence:** SWITCH, TACKLE, SLIDE, and hold PRESS to jockey.
- **Indicators:** a yellow marker with name and number above your player, an arrow at his feet pointing exactly where the stick points, and a ring under the team-mate a charged pass will go to.
- **Keyboard / gamepad also work:** arrows or WASD to move, J/Space pass, K shoot, L through ball, I lob, Shift sprint, Esc pause.

### Building from source
- Godot **4.7.2** with the Android export templates and an Android SDK (build-tools 36, platform 36).
- Export: `godot --headless --path . --export-release "Android" build/KoraPro.apk`. The release keystore is supplied through the `GODOT_ANDROID_KEYSTORE_RELEASE_*` environment variables.
- Character pipeline (only needed to rebuild the models / animations): `tools/blender/build_characters.py` (Blender 5 / bpy).
- Audio: `python tools/audio/synth_sfx.py assets/audio`.

### Tests
`tools/run_tests.sh` runs the headless suite:
- script compile check;
- deterministic controls test (aimed passes reach the team-mate, aimed shots are on target, 360° analog movement);
- every kind of restart taken in time;
- an end-to-end test of the real match screen driven by a scripted thumb;
- AI-vs-AI matches with sanity checks.

`tools/run_sims.sh 4` plays four full AI matches in parallel. `tools/render.sh res://tests/screens_test.gd <dir>` renders screenshots with a software Vulkan driver.

### Project layout
- `scripts/match/`: the match engine:
  - rules and clock (`match.gd`);
  - ball physics (`ball.gd`, `kick_solver.gd`);
  - players and animation (`footballer.gd`, `anim_lib.gd`);
  - actions (`actions.gd`), set pieces (`set_piece.gd`), the human controller (`human_controller.gd`).
- `scripts/ai/`: team AI and goalkeeper AI.
- `scripts/gfx/`: stadium and bowl, camera, indicators, audio.
- `scripts/ui/`: HUD, touch controls, menus.
- `scripts/core/`: settings and localisation (`game.gd`), the teams database, the match scene.

Asset licences: see [ASSET_LICENSES.md](ASSET_LICENSES.md).
