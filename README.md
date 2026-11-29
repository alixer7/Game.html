# ATTRITION — استنزاف

لعبة حرب واقعية للهواتف (Unity 6 LTS · URP · DOTS/ECS · Burst): **500 جندي مستقل (250 ضد 250)، بلا إعادة إحياء، ينتقل اللاعب إلى جندي آخر عند موته، وتنتهي المعركة عند فناء أحد الفريقين.**

| الوثيقة | المحتوى |
|---|---|
| [GAME_DESIGN.md](GAME_DESIGN.md) | الرؤية، القواعد، الجندي، الأسلحة الثمانية، الخريطة، الذكاء الاصطناعي، الواجهة |
| [ARCHITECTURE.md](ARCHITECTURE.md) | الطبقات، نموذج البيانات، خط معالجة الـ Tick، الخريطة والملاحة، LOD، العرض |
| [DEVELOPMENT_PROGRESS.md](DEVELOPMENT_PROGRESS.md) | ما اكتمل وما تحقق منه وما لم يبدأ |
| [PERFORMANCE_REPORT.md](PERFORMANCE_REPORT.md) | القياسات الفعلية (المحاكاة خارج Unity) ومنهجية القياس على الهاتف |
| [KNOWN_ISSUES.md](KNOWN_ISSUES.md) | القيود والمشكلات المعروفة |
| [NEXT_STEPS.md](NEXT_STEPS.md) | الخطوات التالية بالتفصيل |

## هيكل المستودع
```
Assets/_Project/Scripts/
  Core/          نواة المحاكاة (Burst-compatible، بلا UnityEngine API) — المصدر الوحيد لحالة المعركة
  ECS/           أنظمة Unity.Entities: Fixed Step 30 Hz، التزامن، جدولة الـ Jobs
  Presentation/  الجنود المرئيون، اللاعب، التحكم اللمسي، HUD، المؤثرات، الصوت، الأداء التكيفي، البث
  Editor/        إعداد المشروع لـ Android، توليد مشهد المعركة من المخطط، بناء APK
Packages/manifest.json, ProjectSettings/ProjectVersion.txt
Tools/
  HeadlessSim/        تشغيل المحاكاة الحقيقية خارج Unity: مباريات كاملة، قياسات، 44 اختباراً، تسجيل Replay
  UnityCompileCheck/  ترجمة Core + Presentation ضد مكتبات UnityEngine المرجعية
  ReplayViewer/       عارض HTML لتسجيلات المعارك
```

## البدء السريع

### في Unity
1. افتح المجلد الجذري بـ **Unity 6000.0 LTS** (يُنصح بأحدث تحديث أمني).
2. القائمة: `Attrition → Configure Project (Android + URP)` ثم `Attrition → Build Battlefield Scene` — يبني آلياً كل الأصول الحقيقية (مواد، أسلحة، جنود بنسخهم، Ragdolls، Animator، حشود VAT، مؤثرات، أصوات + Mixer) والمشهد الكامل بمنظور الشخص الأول. (يمكن تشغيل `Attrition → Art → Build Art Assets` وحده.)
3. افتح `Assets/_Project/Scenes/Battlefield.unity` واضغط Play: اختر السلاح والجانب ثم **DEPLOY**.
4. البناء: `Attrition → Build Android APK` أو سطر الأوامر:
   `Unity -batchmode -quit -projectPath . -executeMethod Attrition.EditorTools.AndroidBuild.Build`

> المشروع لم يُفتح في Unity بعد (لم يكن المحرر متاحاً في بيئة التطوير). انظر KNOWN_ISSUES.md.

### المحاكاة خارج Unity (.NET 8)
```bash
cd Tools/HeadlessSim
dotnet run -c Release -- --selftest                       # 44 اختباراً للقواعد والعدالة والحتمية
dotnet run -c Release -- --matches 4 --seed 7             # مباريات 500 جندي كاملة + زمن كل مرحلة
dotnet run -c Release -- --matches 20 --quiet --json out.json
dotnet run -c Release -- --matches 1 --seed 1212 --replay ../ReplayViewer/replay.json
dotnet run -c Release -- --per-team 50                    # اختبار 100 جندي
```
لعرض تسجيل: ضع `replay.json` بجانب `Tools/ReplayViewer/index.html` وافتحه عبر خادم محلي (`python3 -m http.server`).

### فحص الترجمة ضد UnityEngine
```bash
Tools/fetch-unity-refs.sh
dotnet build Tools/UnityCompileCheck
```

### أصول الفن (إعادة الإنتاج)
`Tools/ArtPipeline/` — سكربتات Blender/Python لكل أصل (الجنود، الحركة، الأسلحة، البيئة، الصوت، VAT). المصادر والتراخيص: [ASSET_LICENSES.md](ASSET_LICENSES.md). ملخص آخر جلسة: [SESSION_HANDOFF.md](SESSION_HANDOFF.md).

## الحالة باختصار
- ✅ محاكاة 500 جندي كاملة: الإدراك، القرار، الملاحة، القتال، الجروح، العلاج، اللياقة، المعنويات، الفرق، القادة، LOD، القواعد، انتقال التحكم — **تعمل وتُختبر فعلياً**.
- ✅ خريطة متماثلة تماماً بين الفريقين؛ متوسط مدة المباراة في المحاكاة 11.2 دقيقة (الوسيط 10.6) على 32 مباراة — قريب من هدف 10 دقائق.
- 🟨 طبقة Unity (ECS، العرض، الواجهة، المحرر) مكتوبة؛ العرض والواجهة يُترجمان ضد UnityEngine، ولم تُشغّل داخل المحرر بعد.
- ✅ (الجلسة 2) أصول حقيقية مدمجة: 8 جنود بشريين واقعيين (فريقان، LOD)، 26 مقطع Mocap، 8 أسلحة بـ PBR، بيئة PBR وسماء، 174 ملفاً صوتياً، مؤثرات؛ منظور شخص أول بيدين وسلاح وحركة مصقولة؛ IK للجنود؛ حشود VAT؛ شاشة إعدادات.
- 🟨 كل ما سبق مكتوب ومُتحقق بالترجمة وبالمعاينة في Blender (صور في [Docs/Previews](Docs/Previews) — تصيير Blender وليست لقطات من اللعبة)، **لم يُشغَّل داخل Unity بعد**.
- ❌ لا APK، لا قياسات على هاتف بعد.
