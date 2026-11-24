# 战士1–20阶晋升与职业特性落地验证

日期：2026-11-16。范围：当前共享工作区的战士门槛、五项职业特性、正式晋升发布、战斗消费者及直接受影响回归。当前规则见[战士晋升与职业特性](../design/progression/warrior_rank_features.md)。未提交Git，保留其他工作区修改。

## 结论

战士1–20阶Book来源、核心数量与2／4／6／8旧核心深修门槛已落地。五项职业特性从有效职业rank派生，不进入已学技能表；旧强健赠技及定义已移除。正式CharacterManagement连续发布20阶和真实战斗单位逐阶刷新通过。新增4个runner及15个受影响runner最终均完成并退出0。

## 已执行证据

- dotnet build magic.csproj --no-restore：通过，0警告、0错误。
- dotnet build tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj --no-restore：通过，0警告、0错误。
- 离线CLI的professions域校验：7项定义、0诊断、退出0。
- professions.schema.json由正式schema exporter重新生成；完整schema字节一致性回归通过。
- 下列每个runner均通过tests/run_regression_suite.py独立选择，启用--fail-on-output-error和--lifecycle-correctness，串行执行；最终19／19通过，进程均完成退出0。

| 新增runner | 核心行为证据 |
| --- | --- |
| tests/progression/core/run_warrior_promotion_requirements_regression.cs | Book来源与省略默认值／显式null；首升3已学仅1核心；旧战士历史、当前归属、5级最低线、动态上限及新触发排除；通过CharacterManagementModule.PromoteProfession连续发布20阶。每阶真实BattleUnitFactory.RefreshBattleUnit检查特性、核心归属及资源不回满，保留战斗账本；20阶验证核心移除／恢复。 |
| tests/progression/core/run_profession_rank_features_regression.cs | rank0–20固定HP／体力累计与五项档位、失活／隐藏、显示来源、无赠技及无核心占用、原属性不被回写；JSON省略数组／显式null、非法成长段、未知save tag和累计溢出拒绝。 |
| tests/battle_runtime/runtime/run_profession_defense_traits_regression.cs | 筋骨1／2／3档、P=0／1／2／3／4／8／20／40、79／80TU、同根、抗性／护盾、敌我及伤害来源；根最终HP、死亡复活、禁疗减疗、体力裁剪和每战次数；Scenario／Expected／compact预览隔离。正式IssueCommand实际伤害后HP40→35→75、体力35→75、已用次数1，预览HP／AP／次数不变。 |
| tests/battle_runtime/runtime/run_profession_skill_features_regression.cs | 全阶正式费用报价，20阶原30支付23，追加7仍总付30，退款按实付一半为11；仅23体力可用正常入口；同技能同核心的装备入口仍付30、普通入口付23；被动／0AP／其他职业排除。三种指定豁免执行与概率预览、同类正加值取高和负惩罚保留；unit clone及严格codec保留特性、归属、冷却、次数与死亡序号。 |

受影响既有runner（15项）：

1. tests/progression/core/run_profession_ranks_1_20_regression.cs：七职业140次连续晋升、封顶和书籍链。
2. tests/progression/core/run_profession_rule_service_regression.cs。
3. tests/progression/core/run_promotion_selection_typed_regression.cs。
4. tests/progression/schema/run_identity_growth_json_content_regression.cs。
5. tests/progression/schema/run_skill_attribute_modifiers_typed_regression.cs。
6. tests/progression/schema/run_skill_tags_typed_regression.cs。
7. tests/battle_runtime/runtime/run_battle_save_resolver_regression.cs。
8. tests/battle_runtime/runtime/run_trait_save_tag_bonus_regression.cs。
9. tests/battle_runtime/runtime/run_command_start_equipment_damage_regression.cs。
10. tests/battle_runtime/status/run_periodic_healing_suppression_regression.cs。
11. tests/battle_runtime/state_schema/run_battle_unit_state_schema_contract_regression.cs：83个Shared字段、18个detached扩展字段及新职业状态契约。
12. tests/battle_runtime/ai/run_battle_ai_mutation_guard_regression.cs。
13. tests/runtime/validation/run_content_json_omitted_defaults_regression.cs。
14. tests/runtime/validation/run_content_json_schema_export_regression.cs。
15. tests/runtime/validation/run_content_json_offline_validation_regression.cs。

AI mutation guard中的故意污染探针输出是预期负例；最终runner PASS且生命周期退出0，不是未处理的运行错误。首次导入暴露的可选init属性默认值问题已按现有DTO可设属性模式修复，并由省略／显式null回归锁定。正式命令测试的伤害fixture已使用maxSkillLevel=-1，确保1级技能真实执行伤害，不绕过正式等级筛选。

## 边界

这是19项定向行为回归，不是完整例行套件、源码覆盖率报告、BattleSim、自然养成耗时测量或原生UI视觉验收。训练用加速熟练度，证明正式门槛可达与已列行为，不证明获取节奏或职业强度平衡。未引入旧档迁移、兼容字段、自动清理或补发；职业特性按当前职业状态派生，战斗次数由战斗状态持有。
