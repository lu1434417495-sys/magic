# 三种地面技能重设计与动画验收

日期：2026-09-26。范围：用户批准的黑曜石碎群、冻雾爆、沙暴术重设计及配套动画。实现已落地到当前共享工作区，未提交 Git。本文是本次运行的证据，2026-09-25 旧动画结果不计入。

## 实现结果

| 技能 | 当前实际功能 | 配套反馈 |
|---|---|---|
| 黑曜石碎群 | 半径固定 1，结算时已有破甲的目标主伤害乘 140%/160%/180%；不自施加、消耗或刷新破甲 | 紧凑碎石爆发，按真实条件事实显示“破甲联动”，只有一次伤害接触 |
| 冻雾爆 | 一次寒冰伤害后留下 40/60 TU 霜地；地面自愿移动按足迹最大增量额外支付 1/2 点，飞行不支付 | 地形高度上的霜痕和冷雾在动作结束后继续；HUD 显示实际剩余 TU 与移动影响 |
| 沙暴术 | 一次斩击伤害后留下 60/80 TU 沙尘；所有合法足迹射线均穿区的远程攻击增加一份劣势，双方均受影响 | 卷沙落地、持续低层风沙、受扰格提示、失效淡出；留场期间角色可继续攻击 |

三个技能的 0–7 级伤害、费用、范围、冷却、描述和熟练曲线按批准表配置。普通上限 5、晋升历史上限 7、书籍起始等级 0 和 180 属性成长进度沿用正式进度系统。三者分别按伤害、敌方实际额外移动支付、敌方实际新增远程干扰培养；控制场初次伤害和放置不重复发控制熟练度。

新规则通过 typed 内容契约和共享规则实现，没有在战斗规则中按三个技能 ID 分支。34 个现有投射法术显式声明交付类型，使沙尘与已有攻击使用同一过滤规则；必中投射物仍不增加攻击检定。

同源每技能最多一场，成功产生有效格后才替换旧场；全阻断或失败保留原场。来源死亡不清场，精确到期即失效。地形字段及熟练去重保留在严格 codec/克隆和战斗内快照中。

## 本次验证及修正

- 初伤与气体场地分开裁剪：技能整层仅 `spell`，地形效果另带 `gas`；阻气屏障不误挡初次法术伤害。AI 只消费独立的实际地形格。
- 持续场由棋盘独立拥有；普通重绘不会清掉场地，动作退出不会阻塞下一步行动。隐藏销毁资源，显示时由正式快照恢复。
- AI 以 detached 前后状态比较，保留屏障，避免路径查询初始化缓存时写入正式状态；沙暴评分使用正式最终命中概率，计算友军代价和移除旧场的正负收益。
- 回归 fixture 使用正式回合事件边界、有效战斗属性、显式投射类型与正式地形通行规则；没有放宽生产规则或删除关键断言来使测试通过。

## 构建和聚焦回归

最新 `dotnet build magic.csproj` 退出 0，0 警告、0 错误，见 [构建日志](../../tmp/trio_20260926/build_11.log)。下列 17 个入口均已完成并退出 0，严格输出与生命周期检查通过，`failures=0 / legacy_debt=0`。有改动影响的入口已重新运行；不把这些入口称为完整套件。

| 聚焦入口 | 结果与日志 |
|---|---|
| `run_skill_json_import_contract_regression` | [PASS / exit 0](../../tmp/trio_20260926/run_skill_json_import_contract_regression_1790420383007643900.log) |
| `run_skill_json_directory_round_trip_regression` | [PASS / exit 0](../../tmp/trio_20260926/run_skill_json_directory_round_trip_regression_1790420410626086500.log) |
| `run_skill_canonical_json_schema_regression` | [PASS / exit 0](../../tmp/trio_20260926/run_skill_canonical_json_schema_regression_1790419745070536300.log) |
| `run_content_json_schema_export_regression` | [PASS / exit 0](../../tmp/trio_20260926/run_content_json_schema_export_regression.log) |
| `run_projectile_spell_attack_delivery_content_regression` | [PASS / exit 0](../../tmp/trio_20260926/run_projectile_spell_attack_delivery_content_regression.log) |
| `run_obsidian_redesign_regression` | [PASS / exit 0](../../tmp/trio_20260926/run_obsidian_redesign_regression.log) |
| `run_ground_field_lifecycle_payment_regression` | [PASS / exit 0](../../tmp/trio_20260926/run_ground_field_lifecycle_payment_regression.log) |
| `run_sandstorm_attack_ray_disadvantage_regression` | [PASS / exit 0](../../tmp/trio_20260926/run_sandstorm_attack_ray_disadvantage_regression.log) |
| `run_attack_roll_modifier_bundle_regression` | [PASS / exit 0](../../tmp/trio_20260926/run_attack_roll_modifier_bundle_regression.log) |
| `run_ground_control_mastery_regression` | [PASS / exit 0](../../tmp/trio_20260926/run_ground_control_mastery_regression_1790420438868455700.log) |
| `run_ground_field_ai_marginal_regression` | [PASS / exit 0](../../tmp/trio_20260926/run_ground_field_ai_marginal_regression_1790420691368557300.log) |
| `run_ground_field_geometry_ai_regression` | [PASS / exit 0](../../tmp/trio_20260926/run_ground_field_geometry_ai_regression_1790420718443993100.log) |
| `run_battle_terrain_lifetime_regression` | [PASS / exit 0](../../tmp/trio_20260926/run_battle_terrain_lifetime_regression.log) |
| `run_battle_terrain_effect_state_schema_regression` | [PASS / exit 0](../../tmp/trio_20260926/run_battle_terrain_effect_state_schema_regression.log) |
| `run_meteor_swarm_terrain_modifier_regression` | [PASS / exit 0](../../tmp/trio_20260926/run_meteor_swarm_terrain_modifier_regression.log) |
| `run_battle_hit_preview_contract_regression` | [PASS / exit 0](../../tmp/trio_20260926/run_battle_hit_preview_contract_regression.log) |
| `run_battle_animation_preview_regression` | [PASS / exit 0](../../tmp/trio_20260926/run_battle_animation_preview_regression_1790421694582426500.log) |

生产目录包含 705 个技能，JSON 导入、往返、canonical schema 及 schema 导出一致性均通过。动画预览入口使用 `MAGIC_ANIMATION_PREVIEW_NEW_SKILLS_ONLY=1`，不是预览工具全部历史动画检查。另外，沙暴四向和完整持续场流程的 [headless 集成复验](../../tmp/trio_20260926/sandstorm_integration_headless.log) 退出 0；它不代替下述原生视觉验收。

## 原生视觉验收

使用 Godot 4.6.2 Mono / Forward+，每个技能 16 个受控 1280×720 场景，共 48 个主场景，三个进程均退出 0，原生生命周期清理无失败。路径为正式命令 → 提交结果 → 冻结表现事实 → 生产棋盘/播放器。

主场景覆盖四向、0 级、近距、远距、高低地、成功豁免、护盾、击杀、屏障、真实反应打断、接触前/后取消和大帧间隔。持续场额外检查取消后的正式状态恢复、隐藏清理和精确重建。

沙暴的连续场景还经过留场、空地悬停、同源成功重放替换、全屏障重放保留旧场、友军射线预览、敌方真实射击以及正式 TU 推进到期消散；它们不计为额外 16 个主场景。冻雾另录制动作结束后的 40 帧留场。

| 技能 | 原生日志 | 正常速度录像 |
|---|---|---|
| 黑曜石碎群 | [16 场景 / exit 0](../../tmp/trio_20260926/obsidian_shards_final.log) | [GIF](../../tmp/trio_20260926/obsidian_shards.gif) |
| 冻雾爆 | [16 场景 / exit 0](../../tmp/trio_20260926/rime_burst_final.log) | [GIF](../../tmp/trio_20260926/rime_burst.gif) |
| 沙暴术 | [16 场景 / exit 0](../../tmp/trio_20260926/sandstorm_final.log) | [GIF](../../tmp/trio_20260926/sandstorm.gif) |

[录像索引](../../tmp/trio_20260926/index.html)包含三套录像；原始 PNG 保存在对应的 `*_final` 目录。GIF 为 1280×720，25 ms 动作帧以 GIF 支持的 20/30 ms 交替编码，悬停信息有额外停留供阅读。GIF 无音轨。

## 验证边界

没有运行全量回归、自然玩家全流程、4K、性能基准或 BattleSim 平衡验证。数值和培养节奏按批准方案落地，聚焦测试不证明长期平衡已经校准。

当前 `GameSession` 禁止战斗中完整游戏保存。本次没有新增战中存档或旧格式迁移；地形严格 codec 往返、状态克隆去重、面板重建均不能等同完整战中保存载入验收。

当前运行时归属见 [持续控制场实现](../design/battle/ground_trio_control_fields.md)，批准的数值及设计依据见 [总方案](../proposals/battle/skills/mage_ground_trio_redesign.md)。
