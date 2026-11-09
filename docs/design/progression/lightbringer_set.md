# 永恒之光·最后的持灯人

本轮将 `lightbringer_set` 正式内容调整为已确认的[灯域加强方案 v2](../../proposals/inventory/lightbringer_set_lantern_domain_design.md)。原治疗／复起方向提案继续保留；本套的正式能力以本文和生产 JSON 为准，不同时授予两版能力。功能验收记录见文末。

## 内容与获取

十件世界唯一传奇覆盖头、身、手、足、披风、项链、双戒、饰品与徽章，不占武器槽；耐久 200，基础买价合计 129,000。固定合计 AC +11、HP +50、MP +200、意志 +2、攻击 +2、移动容量 +1、意志豁免 +1、宗教检定 +6，头和身的敏捷 AC 上限均为 1。复用既有对应槽位图标与通用战斗表现。

生产文件为 `data/configs/json/` 下 `items/lightbringer_set.json`、`traits/lightbringer_set.json`、`gear_sets/lightbringer_set.json`、`equipment_abilities/lightbringer_set.json` 和 `skills/equipment_lightbringer.json`。新世界唯一池已登记十件，正式取出门槛为主角最高单职业 rank ≥12；设计上限是 20，当前职业配置最高 rank 5，后期自然获取仍依赖成长内容扩充。本次不补发旧档实例。

| 件数 | 正式收益 |
|---:|---|
| 2 | 阻止新恐惧、光耀半伤、正常主动法术 MP −15%；减耗同类取最高，正费用向上取整且最低 1。 |
| 5 | 对亡灵／邪魔攻击 +2，替代光冠 +1；正常主动法术直接治疗 +25%；持灯人救护每战 2 次、冷却 60 TU。 |
| 8 | 必须装备有效蜡烛；每战一次、2 AP：自身半径 3 格敌人受 6D6 光耀，体质豁免成功半伤、失败致盲 60 TU；至多四名伤员恢复 20% 最大 HP。 |
| 10 | 爆发升级为 8D6 与 30% 治疗；2 格视线内自身／友方常驻主直接伤害减伤 3。独立每日灯域持续 300 TU，半径 3 格，减伤升级为 6、负能量／毒素半伤、恐惧／魅惑豁免 +2，并压制覆盖格的魔法黑暗。 |

## 动作与结算

| 技能后缀（均为 `equipment_lightbringer_`） | 成本与效果 | 次数 |
|---|---|---|
| `touch` | 1 AP、1 格；恢复 15% 最大 HP | 单件每日 3 次 |
| `mass_heal` | 2 AP、自身半径 2；至多四名友方恢复 20%，清除恐惧；恐惧者优先，再按 HP 比例／单位 ID | 项链每日 1 次 |
| `purification` | 2 AP、3 格锥；敌方亡灵／邪魔 4D8 光耀，体质成功半伤、失败致盲 60 TU | 戒指每日 1 次 |
| `cleanse` | 1 AP、3 格；清除全部恐惧、中毒、致盲，不治疗 | 戒指每战 1 次 |
| `candle_heal` | 2 AP、3 格；恢复 35%，清除上述三种状态 | 蜡烛每日共享 1 次 |
| `rescue` | 1 AP、3 格；恢复 25%，清除恐惧和中毒 | 穿戴者／套装每战 2 次、冷却 60 TU |
| `burst`／`burst_exalted` | 2 AP、半径 3；对应八件／十件爆发 | 穿戴者／套装每战共享 1 次 |
| `domain` | 2 AP；仅激活灯域，无启动伤害、治疗或净化 | 与 `candle_heal` 共享蜡烛每日 1 次 |

九个技能固定 1 级，由装备临时授予，不能学习为永久技能。装备治疗不吃套装的正常法术 +25%；先取 `floor(目标最大 HP × 百分比)`，正治疗最低 1，再走正式受疗倍率及缺失生命上限。受疗倍率沿正式 `Mathf.RoundToInt`，例如最大 HP 300 的 25% 救护受 50% 减疗后为 38。

精确净化使用 `cleanse_exact_status_ids`，清除指定 ID 的全部贡献，不套用一般有害魔法的可驱散过滤。名单外状态不受影响。满血、空净化仍可合法提交并消耗次数，AI 按实际收益评分。群疗治疗与净化共享提交时冻结的目标集合；死者或离场者跳过，不补选第五人。混合爆发先处理敌人，再处理四名伤员；同步死亡停止剩余处理，根结束反应在同一命令完成后排空。

护手 1D6 光耀仅对主动命令的主近战武器命中生效，每根命令每目标一次；不因暴击翻倍，不由反击、借机、持续伤害或装备触发递归发动。靴子减距 1 沿现有四模式：Knockback、WindPush、AirbornePull、PullTowardSource，不影响拉向指定格、传送或换位。

## 状态、光照与预览

`gear_set_battle` 账本由 `BattleState` 按穿戴者／套装／使用组保存次数和绝对冷却时间，拆装、换锚及八件升十件不重置。蜡烛 `lantern_prayer` 属于真实装备实例，跨转交和存档保留；爆发不占每日账本。

灯域在独立授予命令 `after_root_settled` 时核对来源存活、原蜡烛及十件条件后创建。死亡、离场、脱装、破损、到期清除激活状态；重穿只恢复常驻光环，不恢复已结束领域。减伤组 `holy_lantern_dr` 取最高 3／6；只处理每个主直接伤害段，光环本身保留最低 1 点正伤害，免疫仍为 0。领域半伤也适用于对应持续伤害，固定减伤不适用持续／地形／反射／附加伤害。

头冠 3 格、披风 4 格普通圣光只提升环境照明；领域 3 格亮光另抑制魔法黑暗。照明沿 `illumination_auras` → immutable binding → unit concealment projection → `BattleEquipmentIlluminationRules` → `BattleObservationRules.GetIllumination`；实际视线与层级阻挡照射。它不成为月光、不穿墙、不揭露隐形者、不扩大观察距离；抑制只影响覆盖格，不删除黑暗场及其其他效果。重叠按覆盖并集，源移动／死亡／失效后重新计算。Detached 预览保留匿名覆盖及期限，隐藏光源不进入可见 roster。

正式预览使用相同治疗、净化、目标计划、减伤与光暗规则；HUD 展示剩余次数及共享组，棋盘展示普通暖光与压暗覆盖。领域 AI 比较当前防御与条件激活后的防御边际收益，避免把已有减伤 3 再与 6 相加；RootSettled 生存条件保持显式提示。

## 本轮验证

2026-10-28：最新 `dotnet build magic.csproj --no-restore -v minimal` 退出 0，0 警告、0 错误；装备合同 13 个生成文件同步。`equipment_abilities` 与 `skills` JSON Schema 已重导出并通过回归。

本轮 **24 个不同专项 runner 最终均退出 0**，使用 `--fail-on-output-error --lifecycle-correctness` 检查，最终生命周期均无失败。初次暴露的 MP 解锁、反应 owner、冷却时钟、骰值模式及 AI 测试单位 AC 夹具问题修正后，仅重跑失败项和后续改动影响项；最新 AI 用例无结构化 ERROR。范围如下：

| 范围 | 已通过 runner（省略 `run_` 与 `_regression.cs`） |
|---|---|
| 正式套装 | `lightbringer_content`、`lightbringer_acquisition_persistence`、`lightbringer_healing_rules`、`lightbringer_commands`、`lightbringer_usage_lifecycle`、`lightbringer_healing_preview` |
| 光暗 | `equipment_illumination`、`battle_local_illumination` |
| 减伤与转换 | `equipment_defensive_check_aura`、`equipment_defensive_check_aura_schema`、`equipment_incoming_conversion` |
| 账本与来源生命周期 | `gear_set_battle_usage_summary`、`equipment_skill_usage_tooltip`、`equipment_source_status_lifecycle`、`equipment_binding_upgrade`、`equipment_status_binding_trait_gate`、`granted_skill_settlement` |
| 相邻治疗与 AI | `equipment_spell_modifiers`、`combat_effect_heal_floor_target_limiter`、`battle_ai_equipment_granted_skill`、`battle_ai_skill_affordance_classifier` |
| 内容链 | `equipment_ability_content_registry`、`equipment_ability_json_content`、`content_json_schema_export` |

`capture_lightbringer_healing_native` 使用正式内容、真实棋盘、悬停层与技能 tooltip，Vulkan 原生运行退出 0；已检查五个受控场景：25% 救护、四友爆发治疗、爆发 0/1 而灯域 1/1、魔法黑暗覆盖、领域激活后的匿名压暗提示。实际捕获分辨率为 3840×2160；技能 AP 重复文案已去重，混合预览 HP 标签亦有实际 overlay 断言。截图、测试日志和临时脚本按仓库约定清理，不作为保留附件。

这轮证据不替代自然获取到战斗结束写回的完整玩家旅程，也不是全量回归或动画专项验收。功能通过不等于等级 12–20 的数值平衡；未运行 BattleSim，未制作独占装备美术与动画。
