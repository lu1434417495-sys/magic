# 十技能规范化与动画验收

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

2026-10-01。十项生产技能已完成规范化、独立材质动画、正式棋盘接线和制作预览入口。原有伤害、射程、范围、费用、冷却、状态强度/持续时间与 180 属性成长预算保持不变；[逐级数值和规则](../design/battle/skills/ten_skill_normalization.md)记录当前契约。

| 技能 | 材质与运动 | 原速 MP4 | 动图 / 六帧实拍 |
| --- | --- | --- | --- |
| 终焉言灵 | 紫黑幽焰、金红裂字、上卷烟层与密度自阴影 | 1.875 秒（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/apocalypse_word-normal.mp4`） | GIF（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/apocalypse_word-normal.gif`） / 时序（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/apocalypse_word-timing-sheet.png`） |
| 蜃景场 | 紫金折射帘、青绿丝雾、侵蚀残像与侧光 | 1.900 秒（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/hallucinatory_field-normal.mp4`） | GIF（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/hallucinatory_field-normal.gif`） / 时序（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/hallucinatory_field-timing-sheet.png`） |
| 活化陨核 | 炭岩壳、发光熔核、熔裂地面与暖色烟灰 | 1.925 秒（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/living_meteor-normal.mp4`） | GIF（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/living_meteor-normal.gif`） / 时序（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/living_meteor-timing-sheet.png`） |
| 流沙陷区 | 冷暗沙腔、赭金砂脊、下沉颗粒与受光褶皱 | 1.675 秒（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/quicksand-normal.mp4`） | GIF（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/quicksand-normal.gif`） / 时序（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/quicksand-timing-sheet.png`） |
| 寂声法球 | 深靛吸光雾腔、紫青壳褶、断裂声丝 | 1.800 秒（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/silence_orb-normal.mp4`） | GIF（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/silence_orb-normal.gif`） / 时序（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/silence_orb-timing-sheet.png`） |
| 天穹裂雷 | 白亮分叉雷芯、蓝紫云层与贴地电痕 | 1.775 秒（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/skybreaker-normal.mp4`） | GIF（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/skybreaker-normal.gif`） / 时序（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/skybreaker-timing-sheet.png`） |
| 星门陨落 | 侵蚀裂隙、橙金碎星、落地余辉与卷烟 | 2.050 秒（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/starfall_gate-normal.mp4`） | GIF（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/starfall_gate-normal.gif`） / 时序（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/starfall_gate-timing-sheet.png`） |
| 静电场 | 青黄游走电丝、白亮节点与低空离子雾 | 1.550 秒（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/static_field-normal.mp4`） | GIF（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/static_field-normal.gif`） / 时序（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/static_field-timing-sheet.png`） |
| 暴风核心 | 青紫卷云、弯曲流线、局部亮弧与云层自遮蔽 | 1.975 秒（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/storm_nexus-normal.mp4`） | GIF（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/storm_nexus-normal.gif`） / 时序（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/storm_nexus-timing-sheet.png`） |
| 枯朽领域 | 病绿紫黑腐云、枯叶孢子、暗根脉与受光密度层 | 1.950 秒（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/wither_field-normal.mp4`） | GIF（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/wither_field-normal.gif`） / 时序（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/wither_field-timing-sheet.png`） |

十项接触后原生过程抽样（历史媒体文件：`docs/reviews/evidence/2026-10-01-ten-skills/ten-skills-contact-sheet.png`）

## 规范化和展示边界

生产 JSON 明确单地格选择、target 原点、敌方过滤、直接效果结算、独立状态豁免和实际伤害熟练度。普通/晋升上限仍为 5/7，熟练度曲线为 60/100/150/210/280/380/500。逐级文案删除当前效果未实现的斩杀、持续地形、移动陨核、沉默、返蓝或额外削弱承诺。没有为这些承诺增设玩法。

十项使用 `BattleOrganicBurstPresentationPlayer` 共用冻结的 `BattleGroundImpactPresentation`，范围、高差、屏障和最终状态来自正式结算。各自 shader 决定颜色、密度、轮廓、粒子和运动；材质内采用定向明暗、自遮蔽和发光反馈，不声称新增棋盘全局动态灯光。格位载体在接触前隐藏，蓄势和飞行由施法者、投射物呈现。只有一次接触，视觉不会重复扣费、推进 TU 或造成粒子伤害。

首轮实拍暴露了流沙对比度、薄雾颜色、重复完整圆和浓雾矩形边缘问题。最终版提高材质分离，并为新增世界密度层补上噪声侵蚀的体积/地面外形及较宽边缘淡出；最终原生截图已检查到浓雾边缘不再露出载体直边。材质完成或取消后，节点先解除 Material，随后释放本地材质 lease。

## 执行证据

| 检查 | 当前结果 | 日志 |
| --- | --- | --- |
| C# 构建 | 退出 0，0 警告、0 错误 | build.log（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/build.log`） |
| 十技能生产内容回归 | 1/1 PASS，退出 0；0–7 级数值、文案、状态豁免、幻术免疫、熟练度和成长 | normalization.log（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/normalization.log`） |
| JSON 目录往返 | 1/1 PASS，退出 0 | round-trip.log（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/round-trip.log`） |
| 生成 schema 契约 | 1/1 PASS，退出 0 | schema-contract.log（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/schema-contract.log`） |
| 制作预览 headless | 1/1 PASS，退出 0；十项 × 六结果，前后定位与重建 | preview.log（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/preview.log`） |
| 最终材质正式命令与原生播放 | 160/160 场景完成、PASS、退出 0 | native-final-edge.log（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/native-final-edge.log`） |
| 最终材质原生制作预览 | 十项 × 六结果通过，退出 0；保存 60 张 1600×900 图 | preview-native.log（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/preview-native.log`） |
| 原速媒体 | 十项 MP4 解码、GIF 帧/时长与连续原生输入帧检查通过，编码退出 0 | media-report.json（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/media-report.json`） / 编码日志（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/encode-media.log`） |

正式原生每项执行四向正常播放，以及低等级、近距、最远射程、高差、豁免、护盾、击倒、真实屏障裁剪、真实反应打断、接触前取消、接触后取消和长帧，共 16 场景。检查正式费用、冻结发射点、合法格、独立状态、接触前后 HP、字幕、最终状态及临时节点/音频清理。最终原生与各 strict 回归的 shutdown report 均为 `failures=0 / legacy_debt=0`；日志没有 ERROR / SCRIPT ERROR / FATAL 或泄漏标记。

规范化前后快照的十项逐级有效数值与属性成长均一致，见数值保留比较（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/numeric-preservation.json`）。当前源码与程序集 hash（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/source-manifest.json`）标识本次验证所用工作树。

## 原生观测与媒体解释

正式命令实拍为 Godot 4.6.2、Vulkan Forward+、RTX 5090 D v2，1280×720。协调者检查十项接触后原图和六帧时序、四向代表图，以及高差/多目标原生预览中的人物、血条与字幕可读性。示例：暴风核心高差（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/preview-native/StormNexus-Damage.png`）、蜃景场护盾（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/preview-native/HallucinatoryField-Shield.png`）、寂声法球阻断（历史文件：`docs/reviews/evidence/2026-10-01-ten-skills/preview-native/SilenceOrb-Blocked.png`）。预览的结果来自制作样例，正式规则以 160 场景中的命令结算为依据。

录像由生产渲染器逐 0.025 秒时间轴实拍帧编码：MP4 为 1280×720、40 fps 的 1× 时间轴，GIF 为 960×540、20 fps；这不是 GPU 帧率测量。总览按各项接触时间加四分之一恢复阶段，选择最接近的真实帧；旁栏位于实拍像素之外。媒体脚本的 `native_visual_acceptance=false` 只表示编码器不能判定画面质量，协调者的原生观测记录在本文。

本次为受控的正式命令/棋盘原生验收及制作预览，没有执行完整常规回归套件、数值 BattleSim、性能基准、4K 或自然玩家整局 E2E。保存的日志和图像不替代这些未执行的覆盖。
