# 十项技能范围、伤害与冰系控制验收（2026-10-04）

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

本轮承接十项技能规范化与独立特效制作，按用户要求进一步区分真实射程、覆盖形状、伤害骰和控制强度。冰系范围始终小于火系，以缓速补偿较低直伤。生产六份 mage JSON 相对本轮基线仅九个目标技能对象变化；骨寒术已有低伤害减疗定位，保持原值。未触碰本批之外技能对象。

## 落地结果

| 7级技能 | 射程 | 作用对象/格数 | 直伤骰 | 区别 |
| --- | --- | --- | --- | --- |
| 骨寒术 | 5 | 单体 | 3D4 | 保留减疗 |
| 生命虹吸 | 3 | 单体 | 9D8 | 近距集中伤害 |
| 幻牢术 | 9 | 单体 | 6D4 | 远距低伤 |
| 束缚印 | 5 | 单体 | 4D8 | 1AP/60MP |
| 灵魂囚笼 | 7 | 单体 | 6D6 | 中远距负能量 |
| 缓时术 | 5 | 单体 | 6D10 | 中距集中力场 |
| 奥术炮台 | 8 | 单格 | 8D6 | 长射程精确攻击 |
| 晶盾守卫 | 3 | 十字5格 | 7D10 | 近距小范围重击 |
| 余烬灵 | 5 | 菱形13格 | 5D6 | 火焰扩散，附燃烧 |
| 霜灵 | 4 | 十字5格 | 5D4 | 移动消耗+3，持续160TU |

霜灵0–4级为单格，5级起十字5格；余烬灵0–4级菱形5格，5级起菱形13格。霜灵缓速从0级解锁：0–2级+1/60TU，3–4级+2/90TU，5–6级+2/120TU，7级+3/160TU；伤害和缓速分别作独立体质豁免。缓速改变移动成本，不代表定身或暂停行动。

表中伤害为骰子规格，不是保证造成的HP伤害。生命虹吸仍未增加自疗，缓时术仍未增加时间状态，灵体/炮台/守卫仍为一次性释放；本轮没有将名称暗示当作已实现功能。其他既有状态、消耗和冷却未变，熟练度曲线未调。完整边界与成长风险见[当前设计](../design/battle/skills/spectral_ten_normalization.md)和[收益与成长样本](../content/skills/spectral_ten_differentiation.md)。

## 实现与验证

局部爆发共用的类型验证允许 `single/cross/diamond`，继续拒绝方向性 `line/cone`。没有在共享结算中加入具体技能ID分支。四项地格动画继续消费冻结的真实格子、目标、高度和屏障事实。

十项制作预览从正式 `ContentSnapshot` 读取7级伤害、范围与状态；距离控件同步正式射程。修复了9格远射样例越出旧17格棋盘的问题，以及高伤害超过40点护盾时样例丢弃溢出伤害的问题。正式结算规则未因美术预览而改变。

| 已执行检查 | 结果与边界 | 证据 |
| --- | --- | --- |
| C#构建 | 通过，0警告/0错误，退出0 | build-verified（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/build-verified.json`） |
| 生产定义专项 | 0–7级文案/伤害/射程/成本，冰火每级面积关系，菱形真实格子，slow移动语义，模板合法与拒绝边界；通过、退出0 | content-verified（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/content-verified.json`） |
| 六项单体正式命令 | 108场景通过、退出0 | unit-native（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/unit-native.json`） |
| 四项地格正式命令 | 68场景通过、退出0，包含霜灵0/3/7级实际状态与移动成本 | ground-native（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/ground-native.json`） |
| 十项制作预览 | 66个结果分支通过、退出0；含正式射程、面积、护盾溢出、前后定位和资源清理，窗口1600×900，棋盘视口原生1208×665 | preview-native（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/preview-native.json`） |

正式命令覆盖四向、低/中/最高等级、近/远距离、高差、护盾、击倒、屏障、中断、接触前后取消和长帧；单体另有未命中/暴击，地格另有豁免。正式场景使用1280×720原生渲染。它们是受控战斗夹具，不是生产登录到自然战斗的完整旅程；未运行全量回归、4K或战斗模拟。

初次专项检查仅因测试匹配“豁免失败时”而实际说明写“豁免失败后”出现八条文案断言失败；改为匹配稳定语义片段“豁免失败”，保留类型、属性、控制数值与正式命令断言，重新构建后的专项通过。

## 媒体与评估边界

正式接触证据包含每项四向、近距、远距、高差共70个源帧，见来源清单（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/formal/source-manifest.json`）。已人工检查冰火接触、霜灵四向和高差、幻牢最远射程，观察到不同范围、对应伤害/状态飘字与完整角色位置。

预览按30帧/秒采样并按原时间轴导出正常速度GIF；GIF缩放为960×528，不裁剪场景。逐项六关键帧覆盖蓄力、运动、接触和恢复，另外保留接触总览与冰火比较（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/ice-fire.png`）。源时间、尺寸、帧数和SHA256见媒体清单（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/media-manifest.json`）。

| 技能 | 正常速度动画 | 关键帧 |
| --- | --- | --- |
| 骨寒术 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/bone_chill.gif`） | 六帧（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/bone_chill-motion.png`） |
| 生命虹吸 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/life_drain.gif`） | 六帧（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/life_drain-motion.png`） |
| 幻牢术 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/phantom_cage.gif`） | 六帧（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/phantom_cage-motion.png`） |
| 束缚印 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/seal_of_binding.gif`） | 六帧（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/seal_of_binding-motion.png`） |
| 灵魂囚笼 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/soul_cage.gif`） | 六帧（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/soul_cage-motion.png`） |
| 缓时术 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/time_dilate.gif`） | 六帧（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/time_dilate-motion.png`） |
| 奥术炮台 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/arcane_turret.gif`） | 六帧（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/arcane_turret-motion.png`） |
| 晶盾守卫 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/crystal_sentinel.gif`） | 六帧（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/crystal_sentinel-motion.png`） |
| 余烬灵 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/ember_wisp.gif`） | 六帧（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/ember_wisp-motion.png`） |
| 霜灵 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/frost_sprite.gif`） | 六帧（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/frost_sprite-motion.png`） |

本轮未修改旧验收媒体，新媒体均来自 `magic-spectral-ten-elements/captures`。伤害骰期望和高骰事件概率为有明确假设的算术样本，不是平衡合格结论。时间评估工具检测到现有基准指纹过期（baseline_stale（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten-elements/baseline-probe.json`）），未重写哈希绕过，也未用旧基准输出冷却或有限时域强弱结论。等级、骰数量与目标数变化仍可能改变实际成长速度。
