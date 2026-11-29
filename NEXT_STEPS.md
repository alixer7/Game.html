# NEXT_STEPS — الخطوات التالية بالتفصيل

مرتبة حسب الأولوية. كل خطوة قابلة للتنفيذ باستقلالية، مع معيار إنجاز واضح.

## 1. أول فتح في Unity (يوم واحد)
1. افتح المجلد الجذري بـ **Unity 6000.0 LTS** (أحدث تحديث أمني). اقبل تحديث الحزم إن طُلب.
2. أصلح أي خطأ ترجمة في `Attrition.ECS` و`Attrition.Editor` (لم يُترجما خارج Unity). المرشحون: توقيعات `IRateManager`، `SystemAPI.SetSingleton`، خصائص `UniversalRenderPipelineAsset`.
3. نفّذ `Attrition → Configure Project (Android + URP)` ثم `Attrition → Build Battlefield Scene (greybox)`.
4. شغّل المشهد `Assets/_Project/Scenes/Battlefield.unity` في المحرر: اختر سلاحاً → DEPLOY. **معيار الإنجاز**: 500 جندي يتحركون ويتقاتلون، اللاعب يتحرك ويطلق، HUD يعمل، المعركة تنتهي.
5. فعّل `Jobs → Burst → Safety Checks` و`Leak Detection` وشغّل `Window → General → Test Runner → EditMode` (اختبارات `Attrition.Tests.EditMode`): يجب أن تنجح الخمسة، وتأكد من غياب أخطاء الأمان (KNOWN_ISSUES #6).

## 2. أول بناء Android وقياس حقيقي (2–3 أيام)
1. `Attrition → Build Android APK` (أو `-executeMethod Attrition.EditorTools.AndroidBuild.Build -development`).
2. على Galaxy S24 Ultra + جهاز متوسط (Snapdragon 7-series): سجّل بـ Unity Profiler + Android GPU Inspector:
   - زمن الإطار المتوسط وP95 وP99 و1% Low، CPU وGPU منفصلين.
   - زمن كل مرحلة من مراحل `SimulationPipeline` (علامات الـ Jobs).
   - الحرارة على 30 و60 دقيقة (`ThermalMonitor`).
3. املأ PERFORMANCE_REPORT.md بالنتائج الفعلية. **لا تُعلن 60 FPS قبل ذلك.**

## 3. تحسينات أداء معروفة مسبقاً
1. تحويل بناء الملاحة وحقول التدفق إلى `IJob` + Burst، أو خبزها إلى أصل ثنائي عند البناء.
2. حقول التدفق بدقة `half` (−50% ذاكرة)، والخريطة بضغط بلاطات 8×8 للأعمدة الفارغة.
3. سقف لعدد عمليات الإدراك لكل Tick (مثلاً 120) مع أولوية للمستوى 0، لإزالة القفزات.
4. تقسيم `PerceptionJob` إلى مرحلتين: جمع المرشحين (Parallel) ثم خطوط الرؤية المجمعة (Batched).
5. التحقق من أن الـ Jobs المتوازية تُوزّع فعلاً على الأنوية الكبيرة/المتوسطة (Job Worker Count).
6. Shader للـ VAT + LOD Cross-fade بالـ Dithering، ثم تقييم Entities Graphics / GPU Resident Drawer مقابل `RenderMeshInstanced`.

## 4. الفن والأنيميشن (فريق فني)
1. جنود حسب مواصفات ARCHITECTURE.md §8 (3 LOD، هيكلان، PBR، تنويع)، مطابقة لكبسولات `BodyModel`.
2. Animator Controller وفق العقد الموثق في `SoldierVisual`، وVAT مخبوزة للبعيد.
3. وحدات مبانٍ معيارية على شبكة 1 م تطابق `SarvanValleyMap`، مع HLOD لكل قطاع 125 م وتقسيمها إلى مشاهد `Sector_x_z` لتفعيل `WorldStreamingManager`.
4. أسلحة (Viewmodel + World + LOD)، مؤثرات (Muzzle، دخان، أغلفة، دم، غبار حسب المادة)، أصوات (قريب/بعيد/ذيل داخلي وخارجي، تلقيم، خطوات حسب السطح، تنفس، إصابات، طبقة معركة بعيدة).
5. إضاءة مخبوزة + Light/Reflection Probes.

## 5. الموازنة والعدالة
1. اختبار عدالة واسع: `dotnet run -c Release -- --matches 100 --quiet --json fairness.json` (يُفضّل في CI ليلياً). الهدف: نسبة فوز 50% ± 10% بثقة 95%.
2. جعل ترتيب المعالجة في الـ Jobs أحادية الخيط متناوباً كل Tick (Blue أولاً ثم Red أولاً) لإزالة آخر مصدر لعدم التماثل.
3. ضبط شدة الذروة الأولى (KNOWN_ISSUES #13) وتقليل تباين المدة (الهدف: 80% من المباريات بين 8 و13 دقيقة).
4. **خفض المتوسط من 11.2–11.6 إلى 10 دقائق**: الرافعات المرشحة بالترتيب: (أ) تمشيط أكثر منهجية للناجين الأخيرين (تقسيم القطاعات بين الفرق بدلاً من آخر مشاهدة فقط)، (ب) بدء التمشيط عند ≤ 100 جندي، (ج) تقليل `ContactForgetTime` لتجنب ملاحقة معلومات قديمة، (د) نشر أقرب قليلاً. قِس كل تغيير بـ 12+ مباراة.
4. اختبار اللعب مع لاعب حقيقي: هل يشعر اللاعب بقيمة حياته؟ هل الانتقال بعد الموت مفهوم؟ هل التحكم دقيق بالإبهام؟

## 6. ميزات ناقصة صغيرة
1. قائمة إعدادات داخل اللعبة (الواجهة البرمجية `GameSettings` جاهزة، تنقصها الشاشة) + وضع تحرير الأزرار (`TouchControls.SetEditMode`).
2. اختيار سلاح من الصندوق للاعب (الحقل `RequestSwapWeaponFromCrate` جاهز في المحاكاة).
3. كاميرا الموت المؤقتة (حالياً تثبيت 1.2 ث ثم الانتقال) وتلاشٍ بصري.
4. الصعود إلى أسطح المباني ذات الطابقين (طبقة ملاحة ثالثة) إن رغب المصمم.
5. اختبارات PlayMode داخل Unity تعيد استخدام `SelfTests`.

## 7. أداة عرض المعارك
`Tools/HeadlessSim --replay out.json` يسجل المعركة. يمكن بناء عارض HTML أو أداة Editor لعرض التسجيل لمراجعة سلوك الذكاء الاصطناعي بصرياً.
