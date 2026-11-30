# 蛇母遗赠·万毒归一当前实现

> 2026-10-18：加强版战斗内容已接入；本次验证结果见本文末尾。设计基线为 [v2](../../proposals/inventory/vipers_kiss_set_strengthened_design_v2_2026-10-18.md)，未接入的探索能力仍留在提案中。

## 内容与获取

生产内容为 `data/configs/json/{items,traits,gear_sets,equipment_abilities}/vipers_kiss_set.json`、`skills/equipment_vipers_kiss.json` 和 `enemies/brains/viper_summoned_snake.json`。十个成员共用 `vipers_kiss_set`，总基础价格 118000，注册进 `GameSession.UniqueEquipment` 的新世界唯一装备池。

新档沿既有唯一实例转移链获取。旧档不补发，不增加迁移；没有新增穿戴等级门槛。建议10级后收集、15–20级成型属于设计定位；当前生产职业配置与设计上限均为20，本轮未验证完整自然收集或该阶段平衡。

## 套装阶梯

| 件数 | 正式战斗效果 |
|---:|---|
| 2 | 毒伤减半，体质豁免+2 |
| 4 | 基础近战附毒1D6；每根主动命令首个承受合格原始毒HP伤害且整包后存活的敌人，体质豁免失败中毒120 TU |
| 6 | 对命令开始时已中毒的敌人，近战命中+2，独立追加2D6毒伤 |
| 8 | 徽章同一入口升级：2 AP、每战一次、240 TU、二格随身毒域；接触及每60 TU造成2D6毒伤，体质豁免成功减半，失败中毒120 TU；域内移动点上限−1 |
| 10 | 常驻毒伤免疫，本套指定毒伤穿透half；基础附毒2D6。徽章升级为三格毒域及万毒化身，期间AC+2、基础附毒3D6、合格敌方原生毒伤被本套免疫阻止时转为治疗 |

基础与六件附毒各自每命令/目标一次，不被暴击翻倍。鳞甲、徒手手套、四件、十件、化身的基础毒骰取同组最高。命令中新施加的中毒不回溯解锁六件奖励。装备主动、装备反应、内部技、反击、毒域、DOT与召唤物不领取近战附毒。

伤害免疫和中毒状态分别结算。十件只穿透本套声明的half，不穿透immune，不借给普通武器毒伤、其他套装或召唤蛇。

## 运行时边界

- `BattleRootDamageCommandState` 捕获起手状态并持有附伤组/反应额度；`BattleAttackActionCoordinator` 在命令入口建立上下文。`BattleDamageResolver.CommandDamage` 暂存实际原始标签HP伤害事实，主伤害及追加包完成后检查存活，再提交 `on_qualified_command_damage`。预览复制额度，不写正式状态或RNG。
- `EquipmentMovingAreaDefinition` 经严格JSON/import/projection进入binding；`BattleEquipmentTemporalRuntimeService` 持有时序行为，`BattleState.EquipmentMovingAreaState` 持有激活与按目标/组接触节流。激活冻结DC；位移和生成经正式落位回调扫描。作用区间为 `[start, expiry)`，240 TU形态只在0/60/120/180跳伤。
- `BattleEquipmentMovingAreaRules` 与 `BattleEquipmentDefenseRules.InReachToCell` 共用完整占格、距离及阻挡规则。战场 `BattleEquipmentAreaVisualSnapshot` 和 `BattleBoardController.EquipmentAreas` 用同一覆盖集合绘制范围；来源移动、消失及到期均重建投影。
- 毒免恢复由 `EquipmentImmunityRecoveryDefinition` 和 `BattleDamageResolver.ImmunityRecovery` 拥有。使用同次伤害的骰、豁免和减伤事实，只移除本binding贡献的immune计算边际阻止量；保留half、其他immune、固定减伤。基础治疗为阻止量50%，每父包封顶 `max(10, ceil(最终生命上限×5%))`，之后应用治疗倍率及生命上限。致死/保护结算结束且仍存活才能恢复；未知来源、自伤、友伤、自己的召唤物、装备生成伤害及转换进来的毒伤均排除。
- `EquipmentRetaliationDefinition` 及 `BattleEquipmentRetaliationState` 统一头巾/披风仲裁。头巾每日一次优先，并同步领取披风每攻击者60 TU冷却。账本按装备实例、binding、reaction、攻击者保存至本战结束，换持有人不清空冷却。
- 蛇笛通过正式 `summon_units` 创建2D4条独立单位，使用真实敌人brain和 `equipment_viper_snake_bite`。`command_summoned_units` 只设置同源召唤物的优先目标，不发额外行动。零空位在扣费前拒绝；提交失败回滚本批生成。来源死亡、离场、来源binding/实例失效及到期触发清理。
- 装备技能的召唤预览使用稳定骰值估算，按剩余容量与实际空间裁剪，并仅改动分离的预览状态；正式提交才掷召唤骰。查看预览不会改变随后实际召唤数量。
- 蛇群缠绕把施放时DC、半抗穿透和装备伤害来源冻结到typed状态；`self_save_before_timeline_tick` 使每次60 TU跳伤先做力量挣脱，成功移除且不掷伤害骰。120 TU末次跳伤发生在到期清理前。明确伤害标签的持续伤害走正式抗性、护盾、临时生命和HP结算，延迟后也不会丢失装备来源而错误提供毒免治疗。
- 解毒和蜕皮在 `combat_profile.require_applicable_recovery_target` 显式启用“受伤或有可移除状态”资格，其他治疗技能保持原有合法性。普通技能、套装反应与领域附毒均保留作者配置的豁免标签，供解毒分类使用，不因此开启额外自救。
- 混合伤害代伤保留各分段实际原始类型HP损失：毒伤被保护者护盾挡完时，后续物理失血不触发注毒；保护者失血也不能解锁原目标的毒牙后置状态。

单件主动费用与共享次数均走既有装备技能入口及持久实例账本：毒剂每日共三次；唤蛇/缠绕每日共一次；毒域每战共一次。没有将不同等级毒域变成可分别使用的多个按钮。

## 尚未接入的原稿能力

非魔法毒素/疾病状态分类免疫、热感扫描、无痕足迹、医疗检定、新抓握关系触发反毒仍缺正式领域入口，本次未写成生效能力。潜行靴/披风的原稿隐匿加值也未混入其他属性。生产说明只承诺已接入内容。

未新增物品图标、蛇专属动画或化身替换外观；随身毒域有正式战场范围显示。完整玩家获取—穿戴—跨日—存档旅程及10–20级平衡不由聚焦回归替代。

## 验证

2026-10-18 在当前共享工作区执行：`dotnet build magic.csproj -t:Rebuild` 退出0，0警告、0错误。下列23项回归均完成并退出0，生命周期报告均为 `failures=0`；这是本次实际执行结果，不是全量套件或行/分支覆盖率结论。

运行方式为 `godot --headless --path . --script <runner>`。配置 schema 先通过 `run_content_json_schema_export_regression.cs -- --write-domains=skills,equipment_abilities` 导出，再不带写入参数执行字节一致性与确定性检查。

| 验证范围 | 已通过的 runner（相对于仓库根目录） |
|---|---|
| 正式装备、主动技能、召唤预览不消耗RNG、八蛇容量与指挥 | `tests/battle_runtime/runtime/run_vipers_kiss_set_regression.cs` |
| 起手中毒快照、命令额度、附伤与预览 | `tests/battle_runtime/runtime/run_command_start_equipment_damage_regression.cs` |
| 随身领域、节流、来源失效与冻结DC | `tests/battle_runtime/runtime/run_viper_moving_domain_regression.cs` |
| 头巾/披风反毒优先级与冷却 | `tests/battle_runtime/runtime/run_viper_retaliation_regression.cs` |
| 毒免边际阻止量、恢复封顶及原生/装备持续毒来源 | `tests/battle_runtime/runtime/run_equipment_immunity_recovery_regression.cs` |
| 代伤混合包各原始类型实际HP事实 | `tests/battle_runtime/runtime/run_viper_redirect_packet_fact_regression.cs` |
| 持续伤害抗性/护盾、先挣脱后掷骰、冻结穿透与状态投影 | `tests/battle_runtime/status/run_typed_status_timeline_damage_regression.cs` |
| 内容注册表 | `tests/progression/schema/run_equipment_ability_content_registry_regression.cs` |
| 新世界唯一实例、获取/归还和保存重载 | `tests/equipment/run_vipers_kiss_acquisition_regression.cs`、`tests/equipment/run_iron_bulwark_acquisition_regression.cs`、`tests/equipment/run_dawn_paladin_acquisition_regression.cs` |
| 技能JSON往返与schema | `tests/runtime/validation/run_skill_json_directory_round_trip_regression.cs`、`tests/runtime/validation/run_content_json_schema_export_regression.cs` |
| 相邻附伤替换与转换 | `tests/battle_runtime/runtime/run_equipment_direct_effect_bonus_dice_regression.cs`、`tests/battle_runtime/runtime/run_equipment_bonus_damage_replacement_regression.cs`、`tests/battle_runtime/rules/run_equipment_incoming_conversion_regression.cs` |
| 装备技能选择与AI | `tests/runtime/facade/run_equipment_granted_skill_selection_regression.cs`、`tests/battle_runtime/ai/run_battle_ai_equipment_granted_skill_regression.cs` |
| 既有状态来源、施法快照与状态schema | `tests/battle_runtime/status/run_battle_status_source_contribution_regression.cs`、`tests/battle_runtime/status/run_battle_status_spell_snapshot_regression.cs`、`tests/battle_runtime/state_schema/run_battle_status_effect_state_schema_regression.cs` |
| 相邻防御伤害与AI投影 | `tests/battle_runtime/runtime/run_iron_bulwark_damage_contract_regression.cs`、`tests/battle_runtime/ai/run_equipment_defense_ai_damage_projection_regression.cs` |

原生显示另行执行 `godot --path . --script tests/battle_runtime/presentation/capture_viper_domain_native.cs`，并用 `MAGIC_ANIMATION_PREVIEW_CAPTURE_DIR` 指向仓库外本任务临时目录：Vulkan渲染、退出0、生命周期失败0；已逐张检查正式战场的二格领域（13格）、三格领域（25格）、随持有人移动及240 TU到期清除。该检查使用可重复的战场夹具，不代表完整玩家旅程或新增化身外观验收。

获取测试使用本次独立临时存档目录，结束后清理，未改用户已有存档。`git diff --check` 通过，未发现本次临时截图、日志或二进制产物进入待提交文件。未执行全量回归、BattleSim或10–20级构筑平衡测试。

临时产物清理例外：自动审批审核拒绝了本次任务目录的递归删除，以及核对目录清单后的逐文件删除，均只返回“blocked by policy”。因此截图、日志和临时脚本仍位于 `%TEMP%/magic-animation/viper-landing-20261018/`，未进入仓库；没有改用其他机制绕过拦截。
