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

**قواعد الخيوط**: الـ Jobs المتوازية لا تكتب إلا سجل الجندي الذي تعالجه، وتقرأ الآخرين من `Snapshot`. كل كتابة على حالة مشتركة تحدث في Jobs أحادية الخيط وبترتيب ثابت → **المحاكاة حتمية** (Deterministic) لأي بذرة، ومُختبرة آلياً.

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

## 8. خط إنتاج الفن (المطلوب لاستبدال العناصر المؤقتة)
- **الجنود**: 3 مستويات LOD (≈18k / 6k / 1.5k مثلث)، هيكل كامل (~65 عظمة) + هيكل مخفف (~30)، خامات PBR بدقة 2K/1K بضغط ASTC 6×6، تنويع عبر `_VariationSeed` (وجه، تجهيزات، تمويه). يجب أن تطابق الأبعاد كبسولات `BodyModel`.
- **الأنيميشن**: Locomotion Blend Trees (Speed/Strafe لكل وضعية)، انتقالات الوضعيات، التلقيم لكل سلاح، العلاج، الاجتياز (Vault/Climb/Ladder/Stairs/Drop)، الإصابة والعرج، الموت؛ وVAT مخبوزة للحالات البعيدة (Idle, Walk, Run, Sprint, Crouch, Prone, Down, Dead).
- **البيئة**: وحدات معيارية (Modular) للمباني على شبكة 1 م تطابق المخطط، HLOD لكل قطاع، إضاءة مخبوزة + Light Probes + Reflection Probes.
