# ARCHITECTURE — البنية الهندسية

## 1. نظرة عامة على الطبقات

```
┌─────────────────────────────────────────────────────────────────────────────┐
│ Attrition.Editor (Editor only)  ProjectConfigurator · BattlefieldBuilder ·   │
│                                 AndroidBuild                                 │
├─────────────────────────────────────────────────────────────────────────────┤
│ Attrition.Presentation (MonoBehaviours, UnityEngine فقط + Core)              │
│  Bootstrap · SoldierPresentationManager · InstancedCrowdRenderer · Player*   │
│  TouchControls · BattleHud · LoadoutMenu · ImpactEffects · BattleAudio       │
│  AdaptivePerformance · WorldStreaming · DroppedWeapons · Pools · Settings    │
│        ▲ يقرأ BattleView (نسخ)        │ يرسل PlayerInput / Fire / ViewContext │
├────────┼──────────────────────────────┼──────────────────────────────────────┤
│        │      BattleBridge (Core)  — نقطة التزامن الوحيدة                    │
├────────┼──────────────────────────────▼──────────────────────────────────────┤
│ Attrition.ECS (Unity.Entities)  BattleFixedStepGroup (30 Hz, محدود بخطوتين)  │
│   BattleSyncSystem → BattleSimulationSystem → SimulationPipeline.Schedule    │
│   BattleWorldSingleton (IComponentData يحمل جداول BattleWorld)              │
├─────────────────────────────────────────────────────────────────────────────┤
│ Attrition.Core  (Burst-compatible، بدون UnityEngine API)                     │
│  BattleWorld: جداول الجنود + الخريطة + الملاحة + الحالة المشتركة             │
│  SimulationPipeline: سلسلة Burst Jobs لكل Tick                               │
│  TacticalMap · NavGraph · FlowFields · Cover · SpatialGrid · AI · Combat ·   │
│  Medical · Stamina · Morale · LOD · MatchRules · MapBlueprint/Rasterizer     │
└─────────────────────────────────────────────────────────────────────────────┘
              ▲ نفس ملفات المصدر تُترجم أيضاً في Tools/HeadlessSim (dotnet)
```

**القاعدة الذهبية**: المحاكاة لا تعرف شيئاً عن الرسوميات. الرسوميات لا تملك أي حالة لعب. وجود الجندي = سجله في الجداول، وليس مجسمه.

| Assembly | المراجع | ملاحظة |
|---|---|---|
| `Attrition.Core` | Unity.Mathematics, Unity.Collections, Unity.Burst | لا يستخدم أي API من UnityEngine (سوى NativeArray/Jobs) — لذلك يُترجم ويُختبر خارج Unity |
| `Attrition.ECS` | Core + Unity.Entities | طبقة رفيعة: الجدولة فقط |
| `Attrition.Presentation` | Core + UnityEngine + (URP/InputSystem اختيارياً عبر versionDefines) | لا يعتمد على Entities، فيمكن التحقق من ترجمته خارج Unity |
| `Attrition.Editor` | Core + Presentation + UnityEditor | أدوات توليد المشهد والإعداد والبناء |

---

## 2. نموذج البيانات (ECS/DOTS)

### 2.1 سجل الجندي
كل جندي صف واحد (index == Id) في جداول كثيفة (Struct-of-Arrays) داخل `BattleWorld`:

| الجدول | المحتوى |
|---|---|
| `SoldierIdentity` | الفريق، الفرقة، الدور، ملف المهارات، علم اللاعب، بذرة المظهر |
| `SoldierKinematics` | الموقع، السرعة، الاتجاه، التصويب، الوضعية والانتقال بينها، نمط الحركة، الطبقة (0 أرض / 1 علوية)، حالة الاجتياز، الضوضاء |
| `SoldierHealth` + `Wound[9]` | الحالة، الدم، النزيف، الألم، الصدمة، الحركة، الذراعان، الدروع، الإمدادات الطبية، المعالِج، التثبيت |
| `SoldierStamina` | اللياقة، الإرهاق، التنفس، الحمولة |
| `SoldierMorale` | المعنويات، الثقة، الخوف، التركيز، الضغط، الإخماد، Pinned |
| `SoldierCombat` | السلاح، المخزن، الاحتياط، دورة الإطلاق، ADS، الارتداد، الحرارة، الفعل الجاري ومؤقته |
| `SoldierBrain` | النية، الهدف، رد الفعل، خطأ التصويب، الرشقات، هدف الحركة، الغطاء، مولّد عشوائي خاص |
| `SoldierNav` + `PathPoint[24]` | نمط الملاحة (حقل تدفق / مسار)، طلبات المسار |
| `Contact[6]` | الذاكرة الإدراكية |
| `SoldierLod` | مستوى المحاكاة ومستوى التصيير والأولوية |

**لماذا جداول داخل Singleton وليس Entity لكل جندي؟** عدد الجنود ثابت (لا تغييرات هيكلية)، والوصول العشوائي بين الجنود هو النمط الغالب (الإدراك، الرصاص، الإسعاف)، والجداول الكثيفة تجعل `Burst` يعمل على ذاكرة متجاورة، وتسمح بتشغيل **نفس** خط المعالجة خارج Unity للاختبار والموازنة. الجداول موجودة داخل عالم ECS عبر `BattleWorldSingleton` وتُعالج بأنظمة ECS (`ISystem/SystemBase`) تجدول Burst Jobs — وهي المصدر الوحيد لحالة الجندي. لا توجد نسخة ثانية في GameObjects.

### 2.2 الحالة المشتركة
`SpatialGrid` (16 م، Counting Sort كل Tick)، `Squads` + `SquadContacts`، `Teams`، `Intel` (قطاعات 100 م)، `Noise` (خلايا 50 م لكل فريق)، `Drops` (512 سلاحاً)، `Projectiles` (4096)، `Events`، `Match`، `View`، `Player`، `Timeline`، `Render`.

---

## 3. خط المعالجة لكل Tick (30 Hz)

`SimulationPipeline.Schedule()` — نفس الدالة في Unity وفي الأداة الخارجية:

| # | Job | النوع | يكتب |
|---|---|---|---|
| 1 | `PlayerSyncJob` | IJob | سجل اللاعب (تحقق من السرعة القصوى) + طلباته |
| 2 | `PrepareTickJob` | IJob | `Snapshot` للقراءة + إعادة بناء الشبكة المكانية + مسح الأحداث |
| 3 | `LodJob` | IJobParallelFor | `Lod[i]` |
| 4 | `PerceptionJob` | IJobParallelFor | `Brain[i]`, `Contacts[i*6..]` |
| 5 | `CommandJob` | IJob | الفرق، القادة، المعلومات الاستخبارية، طلبات حقول التدفق |
| 6 | `IncrementalFlowJob` | IJob | حقل تدفق ديناميكي (9000 توسعة/Tick كحد أقصى) |
| 7 | `DecisionJob` | IJobParallelFor | `Brain[i]`, `Nav[i]` |
| 8 | `CoverClaimJob` | IJob | ملكية نقاط الغطاء |
| 9 | `PathJob` | IJob | مسارات A* (10 طلبات/Tick، 6000 عقدة/طلب) |
| 10 | `ActionJob` | IJobParallelFor | حركة/تصويب/إطلاق/أفعال الجندي `i` فقط |
| 11 | `InteractionJob` | IJob | الالتقاط، الصناديق، الإسعاف (موارد مشتركة) |
| 12 | `CombatJob` | IJob | المقذوفات، الإصابات، الإخماد، الضوضاء، الأحداث |
| 13 | `PhysiologyJob` | IJobParallelFor | النزيف، اللياقة، المعنويات (للجندي `i`) |
| 14 | `MatchRulesJob` | IJob | آثار الموت، إسقاط السلاح، انتقال التحكم، العدادات، النصر |
| 15 | `RenderSnapshotJob` | IJobParallelFor | `Render[i]` |

**قواعد الخيوط**: الـ Jobs المتوازية لا تكتب إلا سجل الجندي الذي تعالجه، وتقرأ الآخرين من `Snapshot`. كل كتابة على حالة مشتركة تحدث في Jobs أحادية الخيط وبترتيب ثابت (مع تبديل أولوية الفريقين كل Tick في الموارد المشتركة) → **المحاكاة حتمية** (Deterministic) لأي بذرة، ومُختبرة آلياً.

**نموذج الأمان مع نظام Jobs في Unity**:
- البيانات الثابتة بعد التحميل (`TacticalMap.Cells`، كل مصفوفات `NavGraph`، نقاط الغطاء، `Weapons`) معلَّمة `[ReadOnly]` في كل الـ Jobs، فيجوز للعرض قراءتها من الخيط الرئيسي أثناء تنفيذ الـ Tick.
- البيانات المتغيرة لا يقرؤها العرض إلا عبر `BattleView` (نسخ تُنشر عند نقطة التزامن)، ولا يكتب فيها إلا عبر طوابير `BattleBridge`.
- لا يحتوي أي Job على الحاوية نفسها مرتين (Aliasing).

### 3.1 الحدود الأدنى لعدالة LOD
- الحركة والقتال والفسيولوجيا والأفعال: **كل Tick لكل الجنود** بلا استثناء.
- فقط الإدراك والقرار يتغير ترددهما مع المستوى (25 / 12 / 4 / 1.5 Hz) بتوزيع زمني (Staggering) وإيقاظ فوري للأحداث المهمة (إصابة، رصاص قريب، هدف جديد).
- Engagement Coupling: يأخذ الجندي المستوى الأسرع بينه وبين هدفه.

---

## 4. العالم

### 4.1 TacticalMap (2.5D متعددة الطبقات)
خلية 1×1 م: ارتفاع الأرض + حتى **مقطعين صلبين** (Spans) + مادة + كثافة نباتات وارتفاعها + أعلام (ماء، داخلي، طريق، وعر، منصة، قابل للتسلق، سلم، درج، باب، نافذة...). يكفي هذا لتمثيل: جدار بنافذة (مقطع تحت + مقطع فوق)، باب، طابق ثانٍ + سقف، حاوية يمكن الوقوف فوقها، برج بمنصة.

- `Visibility()`: DDA ثلاثي الأبعاد عبر الأعمدة؛ يحجبه أي مقطع أو الأرض، والنباتات تخفف الرؤية (Beer–Lambert).
- `TraceBullet()`: نفس العبور مع **اختراق** حسب المادة (خشب < معدن رقيق < طوب < خرسانة < أكياس رمل < صخر/تراب) وفقدان طاقة لكل اختراق.
- الذاكرة: 16 بايت × مليون خلية = 16 MB.

### 4.2 الخريطة كبيانات (MapBlueprint)
`SarvanValleyMap.Create()` يصف كل شيء (تلال، تسوية، ماء، طرق، حقول، غابات، سياجات، جدران، صخور، صناديق، مبانٍ بفتحاتها وسلالمها، أهداف، صناديق إمداد، مناطق انتشار) مع دوال إضافة متناظرة تولد النسخة المعكوسة تلقائياً. **نفس المخطط** يولّد:
1. `TacticalMap` للمحاكاة (`MapRasterizer`).
2. المشهد المرئي والتصادمات في Unity (`BattlefieldBuilder`).
فلا يمكن أن يختلف ما يراه اللاعب عما تفهمه المحاكاة.

### 4.3 الملاحة الهرمية
- **NavRegions**: مكونات متصلة من الخلايا القابلة للمشي داخل كل خلية خشنة 4×4 م، لكل طبقة (≈66 ألف منطقة).
- **Edges**: عبور مشي بين المناطق المتجاورة + روابط اجتياز (Vault، Climb، Drop، Ladder، Stairs، تغيير طبقة) لها تكلفة زمنية.
- **Flow Fields** مشتركة لكل هدف استراتيجي وصندوق (33 حقلاً ثابتاً تُبنى عند التحميل) + 8 حقول ديناميكية للقادة تُبنى **تدريجياً** على عدة Ticks.
- **A\*** على المناطق مع ميزانية عقد وطلبات، ومسارات جزئية عند تجاوز الميزانية.
- **التوجيه الدقيق**: إذا انسد الخط المستقيم داخل منطقة غير محدبة، BFS صغير (14×14 خلية) على الشبكة الدقيقة.

### 4.4 الغطاء
~20 ألف نقطة غطاء محسوبة مسبقاً بجانب العوائق الصلبة (منخفض/مرتفع، حماية المادة، الاتجاه)، مفهرسة بشبكة 8 م، بملكية حصرية. اختيار الغطاء: اختبار زاوي رخيص ثم تأكيد بخط رؤية من موقع التهديد.

---

## 5. القتال
- **المقذوفات**: سرعة فوهة، جاذبية، فقدان سرعة خطي، مدى أقصى؛ كل Tick قطعة واحدة (≤ 30 م) تُختبر ضد الخريطة ثم ضد الجنود القريبين من الشبكة المكانية.
- **مناطق الإصابة التحليلية**: 11 كبسولة لكل وضعية (واقف/منحنٍ/منبطح) في فضاء الجندي (`BodyModel`). كل رصاصة — من اللاعب أو من أي جندي في أي مكان — تختبر ضد النموذج نفسه، سواء كان للجندي مجسم مرئي أم لا. المجسمات المرئية يجب أن تُصمم لتطابق هذه الكبسولات (المجسم المؤقت في المشهد مبني منها مباشرة).
- **الإخماد**: كل رصاصة تمر على بعد ≤ 2.5 م من رأس عدو ترفع الضغط والإخماد وقد تسبب Pinned.
- **إطلاق اللاعب**: يُقرر على الخيط الرئيسي كل إطار (استجابة فورية للمؤثرات)، ويُطبق بقواعد `WeaponRules` نفسها عند نقطة التزامن.

---

## 6. طبقة العرض

### 6.1 BattleBridge
- **Sync()** (عند `BattleSyncSystem` في بداية SimulationSystemGroup كل إطار): يُكمل Tick السابق، ينسخ `Render`/`Drops`/الأحداث/حالة اللاعب إلى `BattleView` (نسخة مملوكة للعرض)، ويطبق المدخلات وطلبات الإطلاق المتراكمة.
- بعد ذلك تُجدول `BattleFixedStepGroup` Tick جديداً يعمل على خيوط العمل أثناء `LateUpdate` والتصيير → **تداخل كامل بلا سباقات**.
- العرض يتأخر Tick واحداً ويستوفي (Interpolation) بين آخر لقطتين.

### 6.2 تمثيل الجنود (Render LOD)
`LodJob` يحسب مستوى التصيير من **الحجم الظاهر بالبكسل** (مع التكبير)، ومجال الرؤية، والأهمية، مع Hysteresis:

| المستوى | الحجم الظاهر | التمثيل |
|---|---|---|
| R0 | ≥ 140 px | GameObject مجمّع بهيكل كامل + IK للجذع + Animator كل إطار (ميزانية 24) |
| R1 | ≥ 50 px | GameObject بهيكل مخفف، Animator كل إطارين (ميزانية 64) |
| R2 | ≥ 14 px | GPU Instancing (`Graphics.RenderMeshInstanced`) + Vertex Animation Texture |
| R3 | ≥ 2.5 px | Instancing بمجسم أبسط |
| R4 | غير مرئي | لا شيء (المحاكاة مستمرة كاملة) |

- انتقال سلس: Cross-fade قصير عبر `_Fade`، تجميع (Pooling) كامل بلا Instantiate/Destroy.
- الموت القريب: Ragdoll مجمّع ومحدود (8) يتجمد بعد الاستقرار (Kinematic) ← جثة منخفضة التكلفة.
- عقد Animator موثق في `SoldierVisual` (Speed, Strafe, AimPitch, StanceValue, Ads, Breath, Mobility, Action, Traversal, HealthState, Fire, Hit, Die).

### 6.3 المؤثرات والصوت
- `ImpactEffectsManager`: جسيمات حسب المادة، رذاذ دم باتجاه الرصاصة، Decals على الجدار خلف الضحية أو الأرض تحتها، بقعة دم تحت الجثة، Tracers، ومضات بعيدة — كلها Ring Pools بميزانيات، وتفاصيل حسب المسافة/الرؤية/التكبير.
- `BattleAudioDirector`: 24 صوتاً مع أولوية، **تأخير سرعة الصوت**، تخميد عند الحجب (من خريطة المحاكاة)، صدى داخلي/خارجي، وأربع طبقات معركة بعيدة اتجاهية تتبع معدل الأحداث الحقيقي، وتنفس اللاعب حسب اللياقة.

### 6.4 الأداء التكيفي
`AdaptivePerformanceManager`: FrameTimingManager (CPU/GPU)، P95، حرارة Android عبر JNI (`getThermalHeadroom`, `getCurrentThermalStatus`)، سلم جودة من 5 درجات (Render Scale، الظلال، LOD Bias، ميزانيات الجسيمات والصوت، ضغط LOD للمحاكاة) مع Hysteresis وفترات تبريد. لا يغيّر أي قاعدة لعب.

### 6.5 البث (Streaming)
`WorldStreamingManager`: مشاهد قطاعات إضافية (125 م) غير متزامنة، مع تنبؤ بالحركة وتوسيع عند التكبير، وتحميل مسبق قبل انتقال التحكم لمكان بعيد. يبث **الجزء الرسومي فقط** — المحاكاة لا تُفرَّغ أبداً. (معطل في مشهد Greybox الحالي لأنه مشهد واحد.)

---

## 7. الاختبار والتحقق
- `Tools/HeadlessSim`: يترجم ملفات Core نفسها مع Shims بسيطة لـ Unity.Mathematics/Collections/Jobs/Burst. يشغل مباريات 500 جندي كاملة، ويقيس كل مرحلة، ويصدر JSON، ويشغل **44 اختباراً آلياً** (`--selftest`).
- `Tools/UnityCompileCheck`: يترجم Core + Presentation ضد مكتبات UnityEngine المرجعية الحقيقية (2021.3) مع NativeArray/Jobs الحقيقية من CoreModule.
- ما لا يمكن التحقق منه خارج Unity: طبقة ECS، أدوات المحرر، مسارات `#if UNITY_2022_1_OR_NEWER`، URP API، وسلوك Burst نفسه.

---

## 8. خط إنتاج الفن (المواصفات الأصلية — نُفذت في الجلسة 2، انظر §9)
- **الجنود**: 3 مستويات LOD (≈18k / 6k / 1.5k مثلث)، هيكل كامل (~65 عظمة) + هيكل مخفف (~30)، خامات PBR بدقة 2K/1K بضغط ASTC 6×6، تنويع عبر `_VariationSeed` (وجه، تجهيزات، تمويه). يجب أن تطابق الأبعاد كبسولات `BodyModel`.
- **الأنيميشن**: Locomotion Blend Trees (Speed/Strafe لكل وضعية)، انتقالات الوضعيات، التلقيم لكل سلاح، العلاج، الاجتياز (Vault/Climb/Ladder/Stairs/Drop)، الإصابة والعرج، الموت؛ وVAT مخبوزة للحالات البعيدة (Idle, Walk, Run, Sprint, Crouch, Prone, Down, Dead).
- **البيئة**: وحدات معيارية (Modular) للمباني على شبكة 1 م تطابق المخطط، HLOD لكل قطاع، إضاءة مخبوزة + Light Probes + Reflection Probes.


---

## 9. خط إنتاج الأصول (الجلسة 2) — `Tools/ArtPipeline`
كل أصل في `Assets/_Project/Art` يُعاد إنتاجه بسكربت (Blender 4 في وضع الخلفية + Python/Pillow/ffmpeg):

| السكربت | الدخل | الخرج |
|---|---|---|
| `soldier_textures.py` | خامات Rocketbox 2048 TGA | أطلس 2048 لكل جندي: BaseColor (Blue=ACU، Red=صحراوي)، Normal، MetalSmooth؛ رقعة محايدة بدل العلم |
| `soldier_blender.py` | FBX Rocketbox (3ds Max Biped) | FBX: هيكل 54 عظمة، تسلسل Humanoid (الفخذان→الحوض، الترقوتان→Spine2)، **T-pose كوضعية راحة**، مادة واحدة، `_LOD0/1/2`؛ `FP_Arms.fbx` |
| `anim_blender.py` + `build_anims.sh` | Mocap Rocketbox / CMU BVH | FBX لكل مقطع: هيكل بـ T-pose في الإطار 0 (مرجع الـ Avatar)، 30 fps، متر، اتجاه موحد للأمام، كشف حلقة بلا قطع، `<clip>.json` بالسرعة الأرضية |
| `prone_crawl.py` | وضعية الانبطاح CMU | زحف عسكري إجرائي |
| `weapon_kit.py` | — | 6 أسلحة إجرائية + خبز PBR |
| `import_weapon.py` | AKM (OGA)، بندقية Poly Haven | نفس اصطلاحات الأسلحة |
| `crowd_vat.py` | جندي + المقاطع | `CrowdHigh/Low.bytes` + `crowd_vat.json` (VAT) |
| `env_models.py` / `env_textures.py` / `polyhaven_fetch.py` | Poly Haven، ambientCG | صخور/معدات بـ LOD، أشجار إجرائية، خامات PBR |
| `fx_textures.py` / `audio_build.py` | — / أصوات OGA | خامات المؤثرات / 174 ملفاً صوتياً |
| `verify_render.py`, `anim_preview.py`, `anim_on_soldier.py`, `weapon_check.py` | — | تحقق بصري (Cycles) |

### 9.1 اصطلاحات المحاور
- Blender: الشخصية تواجه −Y، اليسار +X، الأعلى +Z. تصدير FBX (−Z forward, Y up) ثم قلب X في Unity → الشخصية تواجه **+Z** في Unity.
- **الأسلحة**: جذر الـ Prefab = إطار السلاح: +Z سبطانة، +Y أعلى، +X يمين؛ الأصل عند الزناد. نقاط فارغة: `Muzzle`, `Grip_R`, `Grip_L`, `Sight` (خط التصويب)، `MagWell`, `Eject`؛ أجزاء `<ID>_Mag` و`<ID>_Bolt` تُحرَّك في إطار الجذر (لا تعتمد على اتجاهات عقد FBX).
- **الميل**: المحاكاة موجبة للأعلى (`MathX.YawPitchToDir`)، كاميرا Unity موجبة للأسفل.

## 10. منظور الشخص الأول (`FirstPersonViewmodel`)
```
Eyes (PlayerCameraRig.Pivot) ─┬─ Camera (العالم، يستثني طبقة Viewmodel=9)
                              ├─ ViewmodelCamera (Overlay URP، FOV مستقل، near 0.01)
                              └─ FirstPerson (FirstPersonViewmodel)
                                   ├─ FP_Arms (هيكل Biped، بلا Animator، IK)
                                   ├─ FP_<ID> × 8 (WeaponModel + وميض/دخان/أغلفة/ضوء)
                                   └─ BandageRoll
```
كل إطار (LateUpdate، ترتيب 200): وضعية السلاح في فضاء العين = موضع نقطة `Sight` (Hip ↔ ADS بـ `EyeRelief`) + الركض/الإنزال + **خطوط زمنية للأفعال** (تقدم `ActionTimer/ActionDuration` من المحاكاة: تلقيم مخزن/حزام/خراطيش/طلقات، ترباس، مضخة، تبديل، التقاط، علاج، صندوق) + نوابض حرجة (Sway من دلتا النظر، Inertia من تسارع الجسم، Bob متزامن مع طول الخطوة، تنفس حسب اللياقة، ارتعاش الإصابة، Recoil مرئي، هبوط/وضعيات) + سحب السلاح بـ SphereCast قرب الجدران. ثم `ArmRig.Reach` لكل يد (IK ثنائي العظم + دوران اليد من إطار تشريحي يُقاس من وضعية الربط) و`Curl` للأصابع. لا يغير أي شيء من قواعد الإطلاق (المحاكاة تبقى المرجع).

## 11. الجنود بضمير الغائب
- `SoldierVisual` (لكل نسخة مُجمّعة): معاملات Animator من اللقطات المستوفاة + أسلحة World (لكل معرف، تُنشأ عند الحاجة) + تغذية `SoldierAimRig`.
- `AC_Soldier` (يُولَّد بـ `SoldierAnimatorBuilder`): Locomotion = 1D على `StanceValue` → (وقوف: 1D على `Mobility` → شجرتان 2D [Strafe, Speed] عادية/مصابة) | (انحناء 2D) | (انبطاح 2D)؛ حالات Vault/Climb/Ladder/Drop (`Traversal`)، Downed (`HealthState` 4/5)، Dead (1D على `DeathVariant`). العتبات = السرعات المقاسة للمقاطع.
- `SoldierAimRig` (LateUpdate، ترتيب 100، فقط عند تقييم الـ Animator في نفس الإطار وظهور المجسم): توزيع ميل/انحراف التصويب على العمود الفقري والرأس، السلاح على جيب الكتف (Low-ready ↔ Shouldered، Port-arms عند الركض، معلّق عند الاجتياز/العلاج)، IK لليدين، خطوط زمنية للتلقيم/العلاج، ارتداد، أصابع + تأريض القدمين (Raycast) للقريبين فقط (`FullRigDistance`، يتحكم بها الأداء التكيفي).
- النسخ: 8 مجسمات × فريقان، يختار `SoldierPresentationManager` النسخة من `VisualSeed` (ثابتة عند تبديل المستوى)؛ مجمّعات لكل نسخة بميزانيات Tier0/Tier1 مشتركة؛ Ragdoll لكل نسخة (نسخ الوضعية بالأسماء).

## 12. الحشود البعيدة (VAT)
`InstancedCrowdRenderer` يرسم Tier2 (مجسم ~640 مثلثاً) وTier3 (~400) لكل فريق بـ `Graphics.RenderMeshInstanced`. `Attrition/CrowdVAT` يقرأ موضع/ناظم كل رأس من خامتي RGBAHalf (عمود = رأس عبر UV2، صف = إطار) ويستوفي بين إطارين؛ المقطع (`_AnimClip` = idle/walk/run/sprint/crouch/crouch-walk/prone/crawl/down/dead) وطوره (`_AnimFrame` بمعدل يطابق السرعة الأرضية) لكل نسخة. 90 صفاً × 851 رأساً.

## 13. الصوت
`BattleAudioDirector` (24 صوتاً بأولوية، تأخير سرعة الصوت، حجب من الخريطة، طبقات معركة بعيدة اتجاهية) + الجديد: خطوات الجنود القريبين حسب سطح الخلية، طبقة رياح، مجموعات Mixer. `PlayerFoley`: خطوات اللاعب حسب السطح (مادة المقطع/الأرض)، حفيف التجهيزات، الهبوط، أصوات التلقيم/الترباس/المضخة عند نفس عتبات الخطوط الزمنية للـ Viewmodel. `PlayerWeaponController`: طلقة قريبة + ذيل داخلي/خارجي حسب علم `Interior`.

## 14. توليد المشهد (`BattlefieldBuilder` + `EnvironmentArt`)
المرئي والتصادم يُبنيان من **نفس** المقاطع الحسابية: شبكات لكل قطاع 125 م بإسقاط UV عالمي (2.5 م/تكرار)، مادة جدران لكل مبنى (بذرة الزوج المتماثل → نفس المظهر في النصفين)، أسطح علوية خرسانية، الصخور الحسابية تصبح **تصادماً غير مرئي** وتُوضع فوقها مجسمات صخور مقاسة على `RockDef`. الأشجار = مجسمات Terrain (نسختان، اختيار حتمي متماثل) مع كبسولة جذع تطابق خلية الجذع الحسابية (9 م). النباتات الأرضية فقط حيث المحاكاة تعتبر المكان نباتاً قابلاً للعبور.

## 15. أدوات المحرر (تُشغَّل كلها من `Attrition → Build Battlefield Scene`)
`ArtImportRules` (AssetPostprocessor) · `SoldierAnimatorBuilder` · `ArtAssetBuilder` · `CrowdAssets` · `AudioAssets` · `EnvironmentArt` · `ProjectConfigurator` (+ طبقة Viewmodel). كلها قابلة لإعادة التشغيل (Idempotent). التحقق خارج Unity: `Tools/UnityCompileCheck` و`Tools/EditorCompileCheck`.
