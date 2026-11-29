# ASSET_LICENSES — مصادر الأصول وتراخيصها

> كل أصل خارجي في المستودع مذكور هنا مع مصدره وترخيصه وأي شرط لإعادة التوزيع. لم يُستخدم أي أصل من لعبة تجارية ولم يُشترَ أي أصل.
> البيانات الوصفية الأصلية (المؤلف، الرابط) لكل أصل من Poly Haven محفوظة في `Assets/_Project/Art/Environment/_Sources/*.source.json`.
> خط الإنتاج القابل لإعادة التنفيذ موجود في `Tools/ArtPipeline/` (انظر ARCHITECTURE.md §9).

## ملخص الالتزامات عند التوزيع (متجر / APK)
1. **MIT (Microsoft Rocketbox)**: يجب تضمين نص ترخيص MIT (موجود في `Assets/_Project/Art/Characters/LICENSE_Rocketbox_MIT.txt`) في شاشة الاعتمادات/الترخيصات داخل اللعبة أو مع الحزمة.
2. **CC-BY 3.0 (بعض الأصوات)**: ذِكر المؤلفين الواردين في قسم «الأصوات» أدناه في شاشة الاعتمادات.
3. **CMU Motion Capture Database**: مسموح الاستخدام في منتجات تجارية؛ **ممنوع بيع البيانات نفسها** كحزمة بيانات حركة. الشكر المقترح: "The data used in this project was obtained from mocap.cs.cmu.edu. The database was created with funding from NSF EIA-0196217."
4. **CC0 (Poly Haven، ambientCG، معظم أصوات OpenGameArt، AKM)**: لا شروط. الذِكر اختياري ومُستحب.
5. الأصول الإجرائية التي أنتجها هذا المشروع (الأسلحة الستة، الأشجار، مؤثرات الجسيمات، الطبقات الصوتية المُركّبة): ملك للمشروع، تُعامل كـ CC0 داخلياً.

## 1. الجنود (Microsoft Rocketbox — MIT)
| الأصل | المصدر | الترخيص | ما عُدّل |
|---|---|---|---|
| Military_Male_01..06، Military_Female_01..02 (8 مجسمات بشرية مع خامات Color/Normal/Specular) | https://github.com/microsoft/Microsoft-Rocketbox (Copyright (c) 2020 Microsoft) | MIT | إزالة 26 عظمة وجه، إصلاح التسلسل لـ Humanoid، T-pose، دمج الخامات في أطلس 2048، نسخة تمويه صحراوي للفريق الأحمر، استبدال رقعة العلم الوطني برقعة محايدة، LOD0-2، ذراعا منظور الشخص الأول |
| حركات Mocap: idle، look، walk، fast walk، jog، run، sprint، walk/run injured، crouch idle | نفس المستودع (`Assets/Animations`) | MIT | إعادة الهيكل، T-pose مرجعية، تحويل للأمام، كشف الحلقات |

## 2. الحركة (CMU Graphics Lab Motion Capture Database)
| المقطع | الملف المصدر (cgspeed BVH) | الاستخدام |
|---|---|---|
| A_WalkBack | 136_25 | المشي للخلف |
| A_StrafeLeft / Right (مرآة) | 141_33 | الحركة الجانبية |
| A_CrouchWalk / A_CrouchWalkBack | 136_09 / 136_11 | المشي منحنياً أمام/خلف |
| A_CrouchStrafeRight / Left (مرآة) | 139_14 | التسلل جانبياً منحنياً |
| A_Jump / A_JumpInPlace | 16_05 / 13_39 | القفز |
| A_Vault | 127_25 | تجاوز العوائق |
| A_Climb | 141_07 | التسلق |
| A_Ladder | 13_33 | السلم |
| A_DeathForward / A_DeathBackward (+مرآة) | 90_16 / 90_18 | السقوط والموت |
| A_ProneIdle / A_ProneToStand | 140_01 | الانبطاح والنهوض |
| A_ProneCrawl | مشتق إجرائياً من 140_01 (هذا المشروع) | الزحف العسكري |

المصدر: http://mocap.cs.cmu.edu — تحويل BVH: Bruce Hahne (cgspeed)، نسخة GitHub: https://github.com/una-dinosauria/cmu-mocap .
الشروط: الاستخدام مجاني بما فيه المنتجات التجارية؛ لا يجوز إعادة بيع البيانات ذاتها.

## 3. الأسلحة
| السلاح | المصدر | الترخيص | ملاحظات |
|---|---|---|---|
| AR-5 Warden | "AKM" — LonesomeDucky — https://opengameart.org/content/akm | CC0 | فصل المخزن وحامل الترباس، نقاط التثبيت، خامات 2K مضغوطة، LOD |
| SR-3 Sentinel | "Bolt Action Rifle 7.62" — Mateusz Sadek — https://polyhaven.com/a/bolt_action_rifle_7_62 | CC0 | الترباس والطلقة كأجزاء متحركة، LOD |
| BR-7, SMG-9, CB-4, DMR-8, LMG-6, SG-12 | نمذجة إجرائية لهذا المشروع (`Tools/ArtPipeline/weapon_kit.py`) | ملك المشروع | خامات PBR مخبوزة (Cycles) |

## 4. البيئة — Poly Haven (CC0 1.0)
| الأصل | المعرّف | المؤلفون | الرابط | الترخيص |
|---|---|---|---|---|
| Ammo Box | `ammo_box` | DanKit (All) | https://polyhaven.com/a/ammo_box | CC0 1.0 |
| Barrel 03 | `barrel_03` | Serhii Khromov (All) | https://polyhaven.com/a/barrel_03 | CC0 1.0 |
| Belfast Open Field | `belfast_open_field` | Dimitrios Savva (Photography), Jarod Guest (Processing) | https://polyhaven.com/a/belfast_open_field | CC0 1.0 |
| Boulder 01 | `boulder_01` | Rico Cilliers (All) | https://polyhaven.com/a/boulder_01 | CC0 1.0 |
| Brick Pavement | `brick_pavement` | Charlotte Baglioni (All) | https://polyhaven.com/a/brick_pavement | CC0 1.0 |
| Brown Mud 02 | `brown_mud_02` | Rob Tuytel (All) | https://polyhaven.com/a/brown_mud_02 | CC0 1.0 |
| Brown Planks 05 | `brown_planks_05` | Rob Tuytel (All) | https://polyhaven.com/a/brown_planks_05 | CC0 1.0 |
| Castle Brick 07 | `castle_brick_07` | Rob Tuytel (All) | https://polyhaven.com/a/castle_brick_07 | CC0 1.0 |
| Cement Bag | `cement_bag` | PierreB3D (All) | https://polyhaven.com/a/cement_bag | CC0 1.0 |
| Chipped Concrete | `chipped_concrete` | Amal Kumar (All) | https://polyhaven.com/a/chipped_concrete | CC0 1.0 |
| Concrete Block Wall | `concrete_block_wall` | Charlotte Baglioni (All) | https://polyhaven.com/a/concrete_block_wall | CC0 1.0 |
| Covered Car | `covered_car` | MP (All) | https://polyhaven.com/a/covered_car | CC0 1.0 |
| Damaged Plaster | `damaged_plaster` | Amal Kumar (All) | https://polyhaven.com/a/damaged_plaster | CC0 1.0 |
| Dead Tree Trunk | `dead_tree_trunk` | Rob Tuytel (All) | https://polyhaven.com/a/dead_tree_trunk | CC0 1.0 |
| Dirt | `dirt` | Charlotte Baglioni (All) | https://polyhaven.com/a/dirt | CC0 1.0 |
| Dry Ground 01 | `dry_ground_01` | Rob Tuytel (All) | https://polyhaven.com/a/dry_ground_01 | CC0 1.0 |
| Fern 02 | `fern_02` | Rob Tuytel (scanning), Rico Cilliers (modeling) | https://polyhaven.com/a/fern_02 | CC0 1.0 |
| Forest Ground 01 | `forrest_ground_01` | Rob Tuytel (All) | https://polyhaven.com/a/forrest_ground_01 | CC0 1.0 |
| Gravel | `gravel` | Dimitrios Savva (All) | https://polyhaven.com/a/gravel | CC0 1.0 |
| Grey Roof Tiles | `grey_roof_tiles` | Rob Tuytel (All) | https://polyhaven.com/a/grey_roof_tiles | CC0 1.0 |
| Leafy Grass | `leafy_grass` | Charlotte Baglioni (All) | https://polyhaven.com/a/leafy_grass | CC0 1.0 |
| Metal Jerrycan Green | `metal_jerrycan_green` | Ulan Cabanilla (All) | https://polyhaven.com/a/metal_jerrycan_green | CC0 1.0 |
| Namaqualand Boulder 02 | `namaqualand_boulder_02` | Greg Zaal (Photography), Rico Cilliers (modeling) | https://polyhaven.com/a/namaqualand_boulder_02 | CC0 1.0 |
| Old Military Crate | `old_military_crate` | Jack Mava (All) | https://polyhaven.com/a/old_military_crate | CC0 1.0 |
| Old Tyre | `old_tyre` | MP (All) | https://polyhaven.com/a/old_tyre | CC0 1.0 |
| Plaster Brick 01 | `plaster_brick_01` | Rob Tuytel (All) | https://polyhaven.com/a/plaster_brick_01 | CC0 1.0 |
| Rock 07 | `rock_07` | Jenelle van Heerden (All) | https://polyhaven.com/a/rock_07 | CC0 1.0 |
| Rock 09 | `rock_09` | Jenelle van Heerden (All) | https://polyhaven.com/a/rock_09 | CC0 1.0 |
| Rock Face | `rock_face` | Greg Zaal (Photography), Dario Barresi (Processing) | https://polyhaven.com/a/rock_face | CC0 1.0 |
| Rusty Corrugated Iron | `rusty_corrugated_iron` | Charlotte Baglioni (All) | https://polyhaven.com/a/rusty_corrugated_iron | CC0 1.0 |
| Shrub 03 | `shrub_03` | Rico Cilliers (All) | https://polyhaven.com/a/shrub_03 | CC0 1.0 |
| Stone 01 | `stone_01` | Dario Barresi (Photography), Rico Cilliers (photography, processing) | https://polyhaven.com/a/stone_01 | CC0 1.0 |
| Tree Stump 01 | `tree_stump_01` | Rob Tuytel (All) | https://polyhaven.com/a/tree_stump_01 | CC0 1.0 |
| Utility Box 01 | `utility_box_01` | James Ray Cock (All) | https://polyhaven.com/a/utility_box_01 | CC0 1.0 |
| Weed Plant 02 | `weed_plant_02` | Rob Tuytel (Photography), Rico Cilliers (Modeling) | https://polyhaven.com/a/weed_plant_02 | CC0 1.0 |
| Wooden Crate 01 | `wooden_crate_01` | James Ray Cock (All) | https://polyhaven.com/a/wooden_crate_01 | CC0 1.0 |
| Wooden Military Crate | `wooden_military_crate` | Prabhjinder Singh (All) | https://polyhaven.com/a/wooden_military_crate | CC0 1.0 |
| السماء HDRI: Belfast Open Field | `belfast_open_field` | انظر `_Sources/belfast_open_field.source.json` | https://polyhaven.com/a/belfast_open_field | CC0 1.0 |

## 5. البيئة — ambientCG (CC0 1.0)
| الأصل | الاستخدام | الرابط |
|---|---|---|
| LeafSet010 | أوراق (أطلس) → بطاقات أوراق الأشجار والسياجات | https://ambientcg.com/view?id=LeafSet010 |
| LeafSet009 | أوراق (احتياطي) | https://ambientcg.com/view?id=LeafSet009 |
| Bark012 | لحاء الأشجار | https://ambientcg.com/view?id=Bark012 |
| Fabric045 | قماش أكياس الرمل | https://ambientcg.com/view?id=Fabric045 |
| Foliage001 | أطلس نباتات (احتياطي) | https://ambientcg.com/view?id=Foliage001 |

## 6. الأصوات (OpenGameArt) — مُعالَجة بـ `Tools/ArtPipeline/audio_build.py`
| الحزمة | المؤلف | الترخيص | الاستخدام | شرط الذكر |
|---|---|---|---|---|
| Gunshot Sounds (SKS, Mosin, CZ, shotgun) — https://opengameart.org/content/gunshot-sounds | Tabasco | CC0 | طلقات AR-5/CB-4 (SKS)، BR-7/DMR-8/SR-3 (Mosin)، SMG-9 (CZ)، SG-12 | لا |
| Gunshots — https://opengameart.org/content/gunshots | kurt | CC0 | (احتياطي) | لا |
| Gunshots! — https://opengameart.org/content/gunshots-0 | dklon | CC-BY 3.0 | طلقات LMG-6 | **"Gunshot sounds by dklon"** |
| Chaingun, pistol, rifle, shotgun shots — https://opengameart.org/content/chaingun-pistol-rifle-shotgun-shots | Michel Baradari (apollo-music.de)، نشر qubodup | CC-BY 3.0 | طبقات BR-7 و SG-12 | **"Sounds (c) by Michel Baradari apollo-music.de"** |
| 2 High Quality Explosions — https://opengameart.org/content/2-high-quality-explosions | Michel Baradari، نشر qubodup | CC-BY 3.0 | انفجار بعيد في الخلفية | **"Sounds (c) by Michel Baradari apollo-music.de"** |
| Gun reload sounds | SpringySpringo | CC0 | إخراج المخزن، الشد | لا |
| Gun Reload Sound Effects | BMacZero | CC0 | إدخال المخزن والطلقة | لا |
| 2 Gun Reloads | StarNinjas | CC0 | بدائل التلقيم | لا |
| Shotgun Reload Sound effects | zer0_sol | CC0 | إدخال الخرطوش | لا |
| Equipment Clicks II | LFA | CC0 | نقرات التجهيز/الفراغ | لا |
| Footsteps on different surfaces — https://opengameart.org/content/footsteps-on-different-surfaces | congusbongus (مُشتق من Freesound) | CC-BY 3.0 (حصى: CC0) | الخطوات حسب السطح | **swuing (freesound 38873, 38874)، Eelke (462598)، ceberation (235524)، EminYILDIRIM (608663)**؛ الخشب: Derived from footstep-wood.wav by swuing https://freesound.org/people/swuing/sounds/38876/  http://creativecommons.org/licenses/by/3.0/ |
| Fantozzi's Footsteps (Grass/Sand & Stone) | qubodup (تسجيل Fantozzi) | CC0 | رمل/حجر/عشب | لا |
| 42 Snow and Gravel Footsteps | qubodup (Corsica_S) | CC0 | حصى، هبوط | لا |
| Footsteps Leather, Cloth, Armor | HaelDB | CC0 | حفيف التجهيزات | لا |
| Ambient Mountain, River, Wind and Forest and Waterfall — https://opengameart.org/content/ambient-mountain-river-wind-and-forest-and-waterfall | Lamoot (من لعبة Yo Frankie!) | CC-BY 3.0 | الرياح/الغابة | **"Ambient sounds by Lamoot (Yo Frankie!)"** |
| Breathing Tired | mikeask | CC0 | تنفس الإرهاق | لا |
| 100 CC0 SFX | rubberduck | CC0 | ارتطامات الجسد/الخشب/المعدن/الماء | لا |
| فرقعة الطلقات القريبة، ارتطام التراب/الخرسانة، طبقة المعركة البعيدة، الطلقات البعيدة والذيول | مُركّبة/مشتقة في هذا المشروع | ملك المشروع (والمشتقات ترث ترخيص مصدرها) | | |

## 7. أصول أنتجها المشروع
- خامات المؤثرات (`Art/Effects/Textures`): `Tools/ArtPipeline/fx_textures.py`.
- الأشجار وبطاقات الأوراق والصور البديلة: `Tools/ArtPipeline/env_models.py` (من خامات ambientCG CC0).
- الأسلحة الستة: `Tools/ArtPipeline/weapon_kit.py`.
- زحف الانبطاح: `Tools/ArtPipeline/prone_crawl.py`.
- خامات VAT للحشود: `Tools/ArtPipeline/crowd_vat.py`.

## 8. أصول لم يُمكن الحصول عليها أو لم تُستخدم
- **Mixamo**: يتطلب تسجيل دخول Adobe؛ غير متاح من البيئة ولم يُستخدم.
- **Sketchfab / Freesound (التحميل الأصلي)**: يتطلبان حساباً/مفتاح API؛ لم يُستخدما.
- **Kenney**: الموقع يرفض الطلبات الآلية من البيئة (403)؛ لم يُستخدم.
- أشجار Poly Haven الفوتوغرامترية (ملايين المضلعات) غير مناسبة للهاتف؛ استُبدلت بأشجار إجرائية.
