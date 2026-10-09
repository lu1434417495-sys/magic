# 十项技能特效美术优化

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

本轮范围是骨寒术、生命虹吸、幻牢术、束缚印、灵魂囚笼、缓时术、奥术炮台、晶盾守卫、余烬灵、霜灵的特效美感。技能规则、战斗 HUD 和地图样式不在此次修改范围。继承[原批次规范化记录](2026-10-04-spectral-ten.md)，本记录单独保存本轮原生证据。

## 视觉实现

粗线、实心板条和重复几何主体改为十张各自绘制的透明美术素材。每项仍由独立播放器、效果节点和 shader 驱动；不是共用一段动画替换颜色，也不是只对静态图片淡入淡出。

| 技能 | 主体与材质 | 独立动作 | 原生媒体 |
| --- | --- | --- | --- |
| 骨寒术 | 冰蚀骨爪、骨节纹理、灰蓝冥雾 | 左右爪从下方显形，向内收扣，向外退散 | 动图（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/bone_chill.gif`） / 对比（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/bone_chill-before-after.png`） |
| 生命虹吸 | 暗红花蕊、红紫丝绸、红金微粒 | 径向揭示、扭转内收、脉动后旋退 | 动图（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/life_drain.gif`） / 对比（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/life_drain-before-after.png`） |
| 幻牢术 | 蓝紫折光幻幕、薄纱与棱光 | 连续波动折入，接触时再内折，旋卷剥离 | 动图（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/phantom_cage.gif`） / 对比（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/phantom_cage-before-after.png`） |
| 束缚印 | 紫色卷符、烫金笔锋、细小火屑 | 沿笔锋逐步显形，压印后分片燃散 | 动图（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/seal_of_binding.gif`） / 对比（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/seal_of_binding-before-after.png`） |
| 灵魂囚笼 | 青碧魂灯、弯曲魂丝、幽光 | 从真实地面升起，笼冠收紧，魂火泄散 | 动图（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/soul_cage.gif`） / 对比（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/soul_cage-before-after.png`） |
| 缓时术 | 琥珀沙漏、金属残片、流沙 | 各层分时停顿，命中凝聚，随后追赶散开 | 动图（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/time_dilate.gif`） / 对比（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/time_dilate-before-after.png`） |
| 奥术炮台 | 紫晶炮芯、铜金机械结构 | 从底座装配，炮芯压缩震发，零件拆散 | 动图（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/arcane_turret.gif`） / 对比（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/arcane_turret-before-after.png`） |
| 晶盾守卫 | 蓝晶半身守卫、厚盾与棱面 | 从地面站起，厚盾砸压，晶片沉降 | 动图（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/crystal_sentinel.gif`） / 对比（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/crystal_sentinel-before-after.png`） |
| 余烬灵 | 金白火芯、深红卷尾、细焰丝 | 环游转向，俯冲收稳，爆燃与烟尾分别消散 | 动图（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/ember_wisp.gif`） / 对比（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/ember_wisp-before-after.png`） |
| 霜灵 | 透亮冰翼、分枝霜纹、冰尘 | 螺旋起舞与振翼，接触合翼，晶尘下落 | 动图（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/frost_sprite.gif`） / 对比（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/frost_sprite-before-after.png`） |

单体主体保留中央透明空间，单位、生命条和伤害信息继续可读。四项地格效果由目标格承担主形体，其余合法格保留较轻的光流、棱片或微灵，各格采用自己的时间偏移；不会把完整炮台或精灵在整个范围等比例复制。被屏障裁掉的格不创建主体。

所有动画仍消费冻结端点、地面高度、合法格和已提交结果。生命虹吸没有增加施法者回血；炮台和灵体没有新增召唤单位或持续攻击。资源通过现有借用接口加载，临时节点随播放器清理。

## 素材来源

十张素材由内置 imagegen 分别生成，保存为透明 RGBA PNG，直接接入渲染，没有后期重绘或统一换色。完整提示词和文件名保存在：

- [骨爪、虹吸、幻幕、印记、魂灯、沙漏](../../assets/main/battle/effects/spectral_apparitions_generation.json)
- [炮台与守卫](../../assets/main/battle/effects/spectral_constructs_generation.json)
- [火灵与霜灵](../../assets/main/battle/effects/spectral_spirits_generation.json)

## 验证

以下结果均针对最终纹理整合和灵体 `Seek` 修复后的版本，所有 runner 正常退出。第一轮程序几何版本虽然通过行为断言，但画面仍有粗线和板条，因此没有作为本轮最终美术交付。

| 检查 | 结果 | 退出码 / 证据 |
| --- | --- | --- |
| Godot 资源导入 | 完成，十张素材均已导入 | 0，日志（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/import-final.log`） |
| `dotnet build magic.csproj` | 0 警告、0 错误 | 0，日志（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/build-final-seek.log`） |
| 十项制作预览 | 66 种结果通过，前后定位及清理通过 | 0，日志（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/preview-native-final.log`） |
| 六项单体正式命令 | 108 个场景通过 | 0，日志（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/unit-native-final.log`） |
| 四项地格正式命令 | 68 个场景通过 | 0，日志（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/ground-native-final.log`） |
| 本轮配置核对 | 六份技能 JSON 和动画注册 JSON 与本轮开始时逐字节一致 | 源清单（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/source-manifest.json`） |
| 源文件及媒体 | 30 个表现文件差异检查无空白错误；十张素材哈希各异且均有透明通道；10/10 动图完整，时长最大误差 0.15 帧 | 媒体清单（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/media-index.json`） |

正式命令覆盖四向、近远距离、高低差、等级范围、护盾、击倒、屏障、失败、前后中断和长帧；单体额外覆盖未命中与暴击，地格覆盖豁免。三项原生 runner 的生命周期退出报告均为 `failures=0`，未出现 shader 或引擎错误。此次未重新运行完整项目回归套件。

逐项检查了蓄势、接触、恢复的原生关键帧，以及每项七张正式命令接触帧。未见旧的粗杆/规则板条主体、矩形载体边缘、黑底或透明采样方框；主体跟随实际地面高度，血条和字幕在上层可读。魂灯冠部等装饰在接触瞬间会与字幕背景局部重叠，字符没有被遮住。地格主形体集中于目标格，外围效果较轻，没有铺满同尺寸模型。

正式命令图：骨寒（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/formal/bone_chill-checks.png`）、虹吸（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/formal/life_drain-checks.png`）、幻牢（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/formal/phantom_cage-checks.png`）、束缚（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/formal/seal_of_binding-checks.png`）、魂笼（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/formal/soul_cage-checks.png`）、缓时（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/formal/time_dilate-checks.png`）、炮台（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/formal/arcane_turret-checks.png`）、晶盾（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/formal/crystal_sentinel-checks.png`）、余烬灵（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/formal/ember_wisp-checks.png`）、霜灵（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/formal/frost_sprite-checks.png`）。来源清单（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/formal/source-manifest.json`）记录了本轮采集原文件。

普通资源导入需要扫描历史截图目录；首次导入曾在所需的两张构装纹理完成后中止，该次不记为成功。后续完整导入正常完成，耗时 161.10 秒。最终编译耗时 17.23 秒，制作预览 190.33 秒，单体正式命令 119.74 秒，地格正式命令 82.45 秒。

媒体为受控场景通过生产播放器渲染所得，不等同于自然游玩全流程、完整回归套件或原生 4K 验收。原生制作窗口为 1600×900，动图来自其中的 1208×665 战场子视口，按 30 fps 采样后以原时长无声播放。新旧对比左边是原批次，右边是本轮最终版本；静态对比各取自身时间线的 55% 帧，完整节奏以动图为准。

十项总览（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/overview.png`） · 媒体帧数、时长与源哈希（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/media-index.json`） · 源文件与素材核对（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-polish/source-manifest.json`）
