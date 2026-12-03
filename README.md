# Kora Pro · كورة برو

لعبة كرة قدم واقعية للهواتف مبنية بمحرك **Godot 4.7** (العارض Mobile / Vulkan).
A realistic football game for phones, built with **Godot 4.7** (Mobile renderer / Vulkan).

---

## العربية

### التثبيت على الهاتف (أندرويد)
1. حمّل الملف `release/KoraPro.apk` من هذا الفرع (الحجم نحو 69 ميغابايت).
2. افتحه على الهاتف واسمح بـ«التثبيت من مصادر غير معروفة» عندما يطلب النظام ذلك.
3. المتطلبات: أندرويد 7.0 أو أحدث بمعالج 64 بت (arm64). تعمل اللعبة بـ Vulkan، وتنتقل تلقائياً إلى OpenGL ES 3 على الأجهزة الأقدم.
4. ملاحظة: ملف `release/KoraPro.apk` مبني من إصدار سابق للشيفرة؛ أعد تصديره (انظر «Building from source») ليتضمن آخر التحسينات.

### طريقة اللعب
تحكم لمسي على طريقة eFootball للهواتف: عصا تناظرية على اليسار، وأزرار زجاجية متعددة الوظائف على اليمين يحمل كل منها رمزاً واسماً يتغيران بين الهجوم والدفاع. انقر الزر أو اضغط عليه مطولاً لتنفيذ وظيفته، أو **اسحب إصبعك عنه** لحظة رفعه لتنفيذ حركة بديلة.
- **الإبهام الأيسر:** عصا تناظرية عائمة في أي مكان من النصف الأيسر. ادفع قليلاً للهرولة وأكثر للجري، واسحب خارج الحلقة أو اضغط «انطلاق» للركض السريع.
- **تمرير:** التمرير يدوي: العصا تحدد الاتجاه ومدة الضغط تحدد المسافة (العلامة البيضاء على المقياس هي القوة المثالية للزميل المستهدف)، والمساعدة الآلية لا تتجاوز 10%. اسحب للأعلى أو للأسفل = تمريرة عالية (عرضية من الأطراف)، لليمين = عالية سريعة.
- **بينية:** اسحب للأعلى أو للأسفل = بينية عالية، لليسار = بينية سريعة.
- **تسديد:** اضغط مطولاً للقوة. اسحب للأعلى = تسديدة مقوّسة، للأسفل = لوب.
- **عالية / عرضية:** كرة مرفوعة، وعرضية من الأطراف.
- ينتقل التحكم إلى المستلم فور خروج الكرة من قدم الممرر، واضغط قبل وصول الكرة لتمريرة أو تسديدة مباشرة.
- **الدفاع:** «تبديل» (اسحبه نحو زميل لاختياره)، «ضغط» مطوّل للاقتراب من حامل الكرة وافتكاكها (اسحب للأعلى = ضغط جماعي، للأسفل = خروج الحارس)، «مراقبة» مطوّل لمجاراة المهاجم، «زحلقة» التي تصبح «تشتيت» عندما تكون الكرة الحرة عند قدميك.
- **لوحة المفاتيح ويد التحكم:** WASD أو الأسهم للحركة، J/Space تمرير، K تسديد، L بينية، I عالية، Shift انطلاق، Esc إيقاف؛ واضغط E أو Q أو F أثناء ترك الزر للسحب للأعلى أو للأسفل أو جانباً (LB وLT في يد التحكم).

### المميزات
- **قوانين حقيقية:** التسلل، والأخطاء والبطاقات (منها الطرد بسبب حرمان فرصة هدف محققة)، وضربات الجزاء، والركلات الحرة مع الحائط، والركنيات، ورميات التماس، وركلات المرمى، والوقت بدل الضائع، والشوطان.
- **فيزياء الكرة:** كرة بوزن 430 غ وقطر 22 سم، مع مقاومة الهواء و«أزمة السحب»، وتأثير ماغنوس (الكرات المقوسة)، والانزلاق ثم التدحرج على العشب، والارتداد مع الدوران الخلفي والأمامي، والقائمين والعارضة والشباك.
- **التحكم بالكرة:** كل لمسة أثناء المراوغة ركلة محسوبة تصل إلى قدم اللاعب في خطوته التالية، فلا تفلت الكرة منه عند الركض أو التوقف أو الالتفاف.
- **ثقل اللاعبين:** تسارع وكبح وتغيير اتجاه بحسب كتلة اللاعب وسرعته (التفاف حاد بتثبيت القدم)، فيشعر اللاعب بجسد حقيقي في الملعب.
- **الحراس:** لا يمسك الحارس الكرة بيديه إلا داخل منطقة جزائه، وخارجها يتعامل معها بقدمه أو جسده فقط.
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
4. Note: `release/KoraPro.apk` was built from an earlier version of the source; export it again (see "Building from source") to get the latest changes.

### Controls
eFootball-style touch controls: an analog stick on the left and frosted-glass multi-buttons on the right, each with an icon and a name that change between attack and defence. Tap or hold a button for its action, or **flick your finger off it** as you let go for a variant.
- **Left thumb:** a floating analog stick anywhere on the left half of the screen. Push gently to jog, further to run; slide past the ring or hold DASH to sprint.
- **PASS:** passing is manual: the stick aims, how long you hold sets the distance (the white mark on the gauge is the ideal weight for the team-mate aimed at), and the game assists by at most 10%. Flick up / down = lofted pass (a cross from wide), right = driven lofted pass.
- **THROUGH:** flick up / down = lofted through ball, left = driven through ball.
- **SHOOT:** hold for power. Flick up = finesse shot, down = chip.
- **LOFTED / CROSS:** a high ball; a cross from wide areas.
- Control switches to the receiver the moment the ball leaves the passer's foot; press just before the ball arrives for a first-time pass or shot.
- **Defence:** SWITCH (flick it towards a team-mate to pick him), hold PRESS to close the carrier down and win the ball (flick up = team pressure, down = keeper charges out), hold MATCH-UP to jockey, SLIDE (becomes CLEAR with a loose ball at your feet).
- **Keyboard / gamepad:** arrows or WASD to move, J/Space pass, K shoot, L through, I lofted, Shift dash, Esc pause; hold E, Q or F while letting go to flick up, down or sideways (LB / LT on a gamepad).

### Building from source
- Godot **4.7.2** with the Android export templates and an Android SDK (build-tools 36, platform 36).
- Export: `godot --headless --path . --export-release "Android" build/KoraPro.apk`. The release keystore is supplied through the `GODOT_ANDROID_KEYSTORE_RELEASE_*` environment variables.
- Character pipeline (only needed to rebuild the models / animations): `tools/blender/build_characters.py` (Blender 5 / bpy).
- Audio: `python tools/audio/synth_sfx.py assets/audio`.

### Tests
`tools/run_tests.sh` runs the headless suite:
- script compile check;
- ball physics (flight, drag crisis, Magnus curl, bounce, skid-to-roll), close control and body inertia (sprint, braking and cutting times; the ball is never lost in dribbling drills), manual passing (the stick decides, at most 10% assist, switch at the kick), goalkeepers handling only in their area;
- every touch gesture (taps and flicks in attack and defence) through the real touch controls;
- deterministic controls test (aimed passes reach the team-mate, aimed shots are on target, 360° analog movement);
- every kind of restart taken in time;
- an end-to-end test of the real match screen driven by a scripted thumb;
- AI-vs-AI matches with sanity checks.

`tools/run_sims.sh 4` plays four full AI matches in parallel. `tools/render.sh res://tests/screens_test.gd <dir>` renders screenshots with a software Vulkan driver (`tests/screens_controls.gd` for the touch controls).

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
