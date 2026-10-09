# 十项支援与控制技能规范化及动画验收

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

2026-10-04。完成霜爆回响、驱散波、永冻地面、奥术圣域、法泉术、群体催眠、禁魔区、沉眠粉雾、咒能图腾和法术结界的生产配置、专属材质、施法动作及制作预览接线。最终验证在主工程 `E:\game\magic` 执行；结果、退出状态与 54 项输入摘要见 验收记录（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/acceptance.json`） 和 来源清单（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/source-manifest.json`）。

## 当前实现

十项明确单坐标选择、目标格范围中心、直接效果结算和友敌筛选。原效果、伤害骰、射程与半径数值、AP/MP/体力/斗气消耗、冷却、等级、成长与熟练度全部保留；配置对照（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/content-check.json`） 确认本批外的技能条目未变。文案按实际结算修正，规则明细见 [技能规范化](../design/battle/skills/support_control_normalization.md)。

驱散波当前造成力场伤害并施加标记，永冻地面是一次伤害与减速，群体催眠及禁魔区施加束缚。奥术圣域的 `magic_shield`、法泉术和咒能图腾的 `willpower_save_bonus_up` 仍是原有裸状态，未补入护盾容量、减伤、豁免加值或资源回复。沉眠粉雾使用真实睡眠及唤醒规则；法术结界保留魔法伤害减半和负能量免疫。

动画从正式命令的冻结事实读取范围格、伤害、护盾、豁免与状态。纯状态成功显示“生效”，豁免成功显示“豁免成功”；状态标签与中文状态表一致。状态动作可抬升、下沉或轻摆，伤害后仰与震屏只消费真实伤害/护盾事实。移动载体深度随实际飞行格更新，遵守地面和前景单位遮挡。颜色、阶段时点和动作明细见 [动画实现](../design/ui/support_control_animations.md)。

## 正常速度动图

所有原始帧来自 1280×720 的 Godot 原生棋盘。GIF 缩为 960×540，以 0.025 秒的播放器采样时间重建正常速度，未慢放；完整解码及总时长校验通过。媒体元数据见 media-index.json（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/media-index.json`）。

| 技能 | 材质与动作 | 正常速度 | 阶段关键帧 |
| --- | --- | --- | --- |
| 霜爆回响 | 蓝白冰核、深蓝自阴影、碎裂冰脉与回响；挥击释放 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/cold_snap.gif`） | 准备至消退（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/cold_snap-motion.png`） |
| 驱散波 | 青蓝力场折面、断续回响；贴地推进并横扫展开 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/dispel_wave.gif`） | 准备至消退（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/dispel_wave-motion.png`） |
| 永冻地面 | 冰脉、背光冰刺与低雾；地面脉冲向外展开 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/permafrost_field.gif`） | 准备至消退（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/permafrost_field-motion.png`） |
| 奥术圣域 | 银紫薄穹与符文反光；上举施法、由上方抵达 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/arcane_aegis.gif`） | 准备至消退（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/arcane_aegis-motion.png`） |
| 法泉术 | 蓝绿丝线与柔光断印；原地持续聚能 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/mana_font.gif`） | 准备至消退（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/mana_font-motion.png`） |
| 群体催眠 | 靛紫丝带及收紧的足下丝线；原地低幅摆动 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/mass_hypnosis.gif`） | 准备至消退（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/mass_hypnosis-motion.png`） |
| 禁魔区 | 深蓝吸收涡流与断裂符带；内收并短促下沉 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/null_zone.gif`） | 准备至消退（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/null_zone-motion.png`） |
| 沉眠粉雾 | 玫紫低雾、分层尘点与月白反光；上方散落 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/sleep_dust.gif`） | 准备至消退（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/sleep_dust-motion.png`） |
| 咒能图腾 | 琥珀与翡翠薄纹片分层升起并碎散；贴地抵达 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/spell_totem.gif`） | 准备至消退（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/spell_totem-motion.png`） |
| 法术结界 | 蓝色折射膜、金色接缝与棱晶微粒；上举及同步展开 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/spellward.gif`） | 准备至消退（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/spellward-motion.png`） |

十项原生接触画面（历史媒体文件：`docs/reviews/evidence/2026-10-04-support-control-animations/contact-sheet.png`）

## 执行结果

| 检查 | 结果 | 日志 |
| --- | --- | --- |
| 最新正常 `dotnet build magic.csproj /p:UseSharedCompilation=false` | exit 0，0 警告、0 错误；保留正常架构分析器 | build（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/build-root-final.log`） |
| 十项规范化与文案/状态规则 | PASS，exit 0 | normalization（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/run_support_control_normalization_regression.log`） |
| 霜爆回响及沉眠粉雾既有专项 | 两项 PASS，均 exit 0 | cold（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/run_mage_cold_snap_regression.log`）、sleep（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/run_mage_sleep_dust_regression.log`） |
| 生产技能 JSON 导入与严格 schema | 两项 PASS，均 exit 0 | round-trip（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/run_skill_json_directory_round_trip_regression.log`）、schema（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/run_content_json_schema_export_regression.log`） |
| 十项制作预览与前后定位/清理 | headless 与 D3D12 原生均 PASS，均 exit 0 | headless（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/run_battle_animation_preview_regression.log`）、native（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/preview-support-native.log`） |
| 前批十技能共享合同回归 | PASS，exit 0 | previous batch（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/run_ten_skill_normalization_regression.log`） |
| 本批十项正式棋盘播放 | 142 场景 PASS，十个进程均 exit 0 | 逐项结果（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/acceptance.json`） |

142 场景按技能分别为 16、16、16、13、13、14、14、14、13、13。覆盖四向、0 级、近/远距离、高差、屏障、反应打断、接触前后取消和长帧；敌方技能另测豁免，三项伤害技能另测护盾与击杀。每项检查友敌过滤、一次成本结算、接触时点、状态字幕、真实 HP/护盾、人物恢复和临时资源释放。移动起源另在四向逐帧核对实际载体深度，保存 飞行中段、接触与高差画面（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/keyframes`）。

全部最终回归日志无 `ERROR`、shader 错误或超时；生命周期均 `effective=0 / failures=0 / legacy_debt=0`。构建及运行期间的 54 项关键来源与程序集摘要在结束时再次核对，未发生漂移。

## 修复及证据边界

集成时修复长 `is/or` 模式链导致的 Roslyn 可空流分析递归，使用等价的显式枚举比较及严格词汇集合，未关闭分析器或升级版本。原生检查补齐共享状态表中的“标记”“减速”显示名，增强霜爆回响聚能/冰核，并修复飞行体固定目标格深度造成的向后飞行遮挡；最终主工程回归和媒体均在这些修复后生成。

最初为避免另一个构建覆盖程序集，使用资源及程序集副本做早期验收。共享构建结束后回到主工程导入资源、构建并重跑全部七个聚焦入口、142 个原生场景和制作预览，本文以最后一轮为证据。Root 编辑器导入（历史文件：`docs/reviews/evidence/2026-10-04-support-control-animations/import-root-final.log`） exit 0，但三份既有归档动画 WebP 解码失败；这些旧文件未改，本批资源加载和所有最终运行无相关错误。新媒体目录以 `.gdignore` 排除引擎资源导入。

原生环境为 Godot 4.6.2 Mono、D3D12 Forward+、RTX 5090 D v2、1280×720。使用隔离测试存档、正式 GameRuntime 命令、冻结 presentation delta 和生产棋盘播放器，检查准备、释放、接触、消退及完成。没有执行自然玩家完整旅程、完整例行套件、4K、战斗模拟或性能基准。未提交 Git，保留共享工作区的其他改动。
