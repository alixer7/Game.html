# معاينات الأصول (Blender Cycles — ليست لقطات من اللعبة)

هذه الصور مُصيَّرة خارج Unity بسكربتات `Tools/ArtPipeline` للتحقق من الأصول المُصدَّرة نفسها التي يستوردها Unity.
**لم يُشغَّل المشروع داخل Unity بعد**؛ الإضاءة والخامات هنا ليست خامات URP النهائية.

| الملف | ما يُظهره | السكربت |
|---|---|---|
| `soldier_lineup_blender.jpg` | الجنود الثمانية (أزرق ACU / أحمر صحراوي، رقعة محايدة بدل العلم) على إطار من مقطع المشي | `lineup_render.py` |
| `weapons_blender.jpg` | الأسلحة الثمانية؛ الكرات الملونة = نقاط التثبيت (Muzzle أحمر، Grip_R/L، Sight، MagWell، Eject) | `weapon_check.py` |
| `anims_on_soldier_blender.jpg` | مقاطع Rocketbox وCMU والزحف الإجرائي على جندي حقيقي، بإعادة استهداف نسبةً لوضعية T في الإطار 0 (مبدأ Humanoid نفسه) | `anim_retarget_preview.py` |
