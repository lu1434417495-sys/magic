# 女妖哀嚎表现素材

`apparition.png` 使用内置 image_gen 生成，保留原始透明 PNG，直接复制到本目录，没有图像后处理。角色本体、长发和衣摆由正式播放器分行轻微变形；身下魂丝始终悬于施法者之上。地图范围与命中不由贴图定义。

`charge.wav` / `flight.wav` / `impact.wav` / `blocked.wav` / `fizzle.wav` 由 `tools/assets/generate_banshee_wail_audio.py` 生成，原创确定性 PCM16、44100 Hz 单声道，无外部录音或真人采样。flight 是唯一主哀嚎，impact 为低频冲击，三条波纹不重复尖叫。

完整生成提示词（built-in image_gen，非 CLI）：

Use case: stylized-concept. Asset type: a single isolated transparent-background 2D spell apparition sprite for a dark-fantasy isometric tactical RPG, painted high-quality game sprite with crisp readable silhouette at small scale. Primary request: a spectral banshee woman hovering in midair, entire apparition centered, facing the viewer slightly tilted upward crying, mouth open and eyes glowing, arms spread diagonally downward, long dark violet hair flying outward on both sides, pale cyan-white face and hands, flowing tattered purple-black shroud fading into three thin cyan soul tendrils below instead of feet. Clearly feminine ghost face and hair, dramatic but elegant and ominous, no gore. The floating body is slender and tall, shoulders visible, long drapery. Silhouette approximately 65% image width and 85% height with generous transparent margins around every hair strand. Color palette charcoal purple, muted violet and ice cyan-white edge glow, small deep burgundy inside open mouth. Hand-painted stylized fantasy game art with sharp controlled details, restrained translucent glow. Genuine alpha transparency, no floor, no shadow, no pedestal, no surrounding magical rings, no other character, no caster, no scene, no text, no UI, no borders, no checkerboard baked into image. Deliver exactly one full-body apparition, not a sprite sheet.
