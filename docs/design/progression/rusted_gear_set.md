# 锈蚀齿轮：失落工坊·不息机心

> 当前生产实现，2026-11-01。正式身份 `rusted_gear_set`；采用 [v2 设计](../../proposals/inventory/rusted_gear_set_detailed_design.md)，不包含旧稿的构装控制、永久属性损失或机械复活。

## 内容与获取

十件占四护甲和六饰品槽，保留主副手武器。无随机词条，传奇唯一实例耐久 200；基础买价合计 119000，卖价合计 59500。新世界通过 `GameSession.UniqueEquipment` 的唯一池登记，主角最高单职业 rank ≥12 才能取出，旧档不补发。职业设计范围为 12–20；目前职业生产成长上限仍为 5，不能把受控等级夹具称为自然成长验证。

生产内容位于 `data/configs/json/{items,traits,gear_sets,equipment_abilities}/rusted_gear_set.json` 和 `data/configs/json/skills/equipment_rusted_gear.json`。静态总量为护甲 AC +10、HP +40、MP +10、攻击 +1、移动容量 +1、力量豁免 +3、体质豁免 +3；头和身的敏捷 AC 上限为 3。

| 单件 | 当前额外用途 |
|---|---|
| 工程师帽 | 察觉 +3 |
| 机械铠甲 | 1 AP，16 临时生命 / 120 TU，每战 2 次，冷却 120 TU |
| 工具手套 | 巧手 +3 |
| 蒸汽靴 | 运动 +2 |
| 锈蚀披风 | 酸伤减半 |
| 机械心脏项链 | 1 AP，自疗 4D8，每日 2 次，冷却 60 TU |
| 齿轮之戒 | 力量探索检定 +2 |
| 锈蚀之戒 | 每次正常行动首个合格武器命中附加 1D4 酸伤 |
| 机械乌鸦 | 1 AP，6 格，3D6 穿刺，敏捷 DC18 成功半伤；同一失败豁免附加 AC −1 / 120 TU，每日 3 次、冷却 60 TU |
| 工匠徽章 | 奥秘 +3、运动 +1；2 格内其他可观察友方体质豁免 +1，同组取最高，检查作用线 |

## 压力循环

| 件数 | 奖励 |
|---:|---|
| 3 | 压力容量 6，开战满足门槛时初始 2。装填 1 AP 得 2 压力，冷却 60 TU；护板 1 AP / 2 压力，自身 16 临时生命 / 120 TU，冷却 60 TU。 |
| 5 | 同一护板入口升级到 24，可选 3 格内自身或友方，同一冷却。推进 1 AP / 1 压力，下一次正常行动移动容量 +3，冷却 60 TU，不允许重复准备。 |
| 7 | 体质豁免再 +2、毒伤减半。排汽 2 AP / 3 压力，正交方向 3 格锥形，仅敌人 4D8 火伤，敏捷 DC18 成功半伤，冷却 120 TU。 |
| 10 | 过载 1 AP / 4 压力，每佩戴者每套每战一次，180 TU。一次性 40 临时生命、AC +2、攻击检定 +2、正常行动首武器命中再加 2D8 钝伤、清除并免疫中毒。护板/推进/排汽的压力费用减 1、最低 1。 |

过载不关闭装填、受击收入或资源动作，不补满压力，不降低 AP 或冷却。到期、死亡或十件失效结束形态；60 TU 散热只禁止受击收入。已发放临时生命保留原截止时刻。临时生命采用唯一池的较高额度或同额更晚期限替换，不相加。纯护板入口要求可以改善现有临时生命；过载含独立形态收益，即使其 40 点临时生命无法改善现有护板仍可完整付费启动。

受击收入只认敌方正常主动根命令的原生主直接包，最终实际 HP 损失或临时生命吸收大于零，且佩戴者存活。每根最多一次，跨敌人共享 30 TU 间隔。第一次合格包即登记该根已检查，满池、冷却或散热中也不能让后续段重试。普通法盾全吸、友伤、DoT、装备附伤、内联附段、反应及保护者代伤不产压；被保护者转移前实际损失的临时生命仍属于自己。队友消耗护板不会为发放者产压。

## 所有权和消费者

- `EquipmentBattleResourceProfileDefinition` / `EquipmentBattleResourceActionDefinition` 是 immutable 内容合同；strict DTO、import、binding validator 及 `BattleEquipmentResourceContentValidator` 拒绝无效费用、引用、来源及异步施放组合。
- `BattleState.EquipmentResources` 按佩戴者/套装/池持有数量、开战标志、收入冷却、动作冷却和形态/散热绝对截止。`BattleEquipmentResourceRules` 负责只读档位、费用、目标与形态查询及生命周期调度；不使用装备实例锚点作为资源身份。
- `ResourceCommandScope` 在原生技能付款点重新验证来源、目标、档位和报价，再提交压力及既有次数账本。未通过目标验证的命令不能触发装备后置效果。压力动作固定一级，无学习、熟练度或自动/延迟施放入口。
- 正式悬停预览保存所显示的费用/档位 stamp，点击重建命令仍带该 stamp。取消和重选清理它，普通候选探测不会覆盖玩家已看见的报价。
- `BattleState.NormalWeaponHitBonuses` 保存每佩戴者/附伤 profile 的正常行动额度；未命中不消费，命中免疫消费。额度在首个命中时领取，附伤等待原生主段及同步反伤完成后再提交，逐包重验来源和双方存活；戒指先于过载，独立骰且不随暴击翻倍。预览在 detached 状态执行同样的 typed 反伤与附伤顺序。
- detached 状态、精确伤害分支签名和 AI mutation guard 包含全部资源与附伤额度。战斗结束销毁这些战斗账本；世界保存只保留原有装备每日次数及通常战后状态。
- HUD/文本展示数量、有效费用、护板档位、冷却、过载和散热；AI 使用相同 availability/canonical preview，并估计压力储备与可见威胁下的有效防护。棋盘从 canonical ground preview 的实际受影响格显示范围，不自行重新计算锥形。

## 验证边界

2026-11-01 当前工作区验证：`dotnet build magic.csproj --no-restore` 成功，0 警告、0 错误；装备能力合同的 13 个生成文件检查通过。`run_content_json_schema_export.cs -- --check --domain=equipment_abilities` 通过，退出码 0。

以下 16 个聚焦 runner 均 PASS、进程退出码 0，生命周期报告 failures=0：

| 目录 | runner（省略 `.cs`） |
|---|---|
| `tests/progression/schema/` | `run_rusted_gear_content_regression`、`run_equipment_battle_resource_schema_regression`、`run_equipment_defensive_check_aura_schema_regression` |
| `tests/battle_runtime/runtime/` | `run_rusted_gear_resources_regression`、`run_rusted_gear_damage_supply_regression`、`run_rusted_gear_lifecycle_tools_regression`、`run_normal_weapon_hit_bonus_runtime_regression`、`run_viper_retaliation_regression`、`run_equipment_attack_attempt_retaliation_regression`、`run_equipment_defensive_check_aura_regression` |
| `tests/battle_runtime/rules/` | `run_battle_damage_resolver_preview_contract_regression`、`run_equipment_charge_command_regression` |
| `tests/battle_runtime/presentation/` | `run_equipment_battle_resource_hud_regression`、`run_equipment_battle_resource_selection_regression` |
| `tests/battle_runtime/ai/` | `run_equipment_battle_resource_ai_regression` |
| `tests/equipment/` | `run_rusted_gear_acquisition_regression` |

获取回归使用隔离磁盘存档，正式掉落入口转移原实例，经过两场实际技能命令、战后写回及战利品确认，再卸载并重载存档，验证项链 2 次和乌鸦 3 次的当日耗尽及次日恢复。rank 11/12 和跨日环境为受控设置，不是自然升级或世界推进旅程。

原生 `capture_rusted_gear_native.cs` 运行成功，退出码 0、生命周期 failures=0。已查看正式 `BattleMapPanel` 与工具提示在 3840×2160 下的四个受控状态：初始高压护板、过载折扣、散热期间装填可用、排汽锥形实际格集。补齐八个技能的等级效果说明；排汽同时展示 4D8 火伤、敏捷 DC18 和实际整格范围。截图及日志仅用于本次检查，完成后清理，不作为持久附件。

未运行 BattleSim、完整例行套件或自然 12–20 级旅程。上述内容与规则验证不构成平衡通过结论；主适配仍是至少 2 AP 的前排武器战士及防护圣武士。
