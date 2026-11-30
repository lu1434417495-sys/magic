# BattleUnitState 字段投影与严格解码

更新日期：2026-11-05。

## 当前所有权

`BattleUnitState` 仍是 gameplay façade 和 typed 子状态 owner 的入口。根字段布局由其嵌套私有 `UnitCodec` 负责，位于：

- `scripts/systems/battle/core/BattleUnitState.Codec.cs`：字段声明、写侧、根字段校验、解码暂存和 unit 原子构造。
- `scripts/systems/battle/core/BattleUnitState.Codec.Values.cs`：单字段转换、读取规则与既有回落语义。
- `scripts/systems/battle/core/BattleUnitState.cs`：正式入口委托、owner gateway 与复用的 nested encoder/parser。
- `scripts/systems/battle/core/BattleUnitStatePlainSnapshot.cs`：detached 入口和 Godot projection lease 适配。
- `scripts/systems/battle/core/BattleUnitState.Counterattack.cs`：reaction/counterattack 的独立 nested schema 和 strict reader。

`Field<T>` 的泛型表示解码后的值类型；注册方法同时检查源 accessor 的类型。每个定义只登记一次 wire key、顺序、scope、编码和读取函数。注册仅发生于静态初始化；冻结时检查空/重复 key，随后丢弃注册列表。允许键集合从同一声明计算，不维护另一份根白名单。

## 两种正式输出

| 入口 | 输出 |
| --- | --- |
| `BuildSnapshotPlain()` / `ToDictionaryLease()` | 83 个 `Shared` 字段，包含武器性质 `weapon_damage_nature` 与材质 `weapon_material`；首项为 `temporary_skills` |
| `BuildPlainSnapshotDetached()` / `BattleUnitStatePlainSnapshot.Build()` | 同一组 83 个 Shared 字段，加 18 个 DetachedOnly 字段，共 101 项 |

十五个扩展为 `mind_read_facts`、`equipment_charge_state`、`equipment_temporal_state`、`equipment_insight_state`、`equipment_ritual_state`、`equipment_spatial_state`、`equipment_spell_absorption_state`、`equipment_defense_state`、`concealment_state`、`equipment_stealth_state`、`ambush_usage`、`pending_ambush_plan`、`pending_temporary_skill_origin`、`pending_hunt_plans`、`pending_hunt_accepted_character_levels`。后两项提供延迟缉捕根的计划与接受时等级诊断；typed pending cast 独立克隆，世界存档不读取这两项。扩展并非全部前置；过滤扩展后，Shared 顺序与 canonical 完全一致。

`weapon_material` 使用独立材质闭集，随武器投影、严格 codec、clone 和 save snapshot 投影保留。猎物、接猎凭证与正常行动序号仍属于战斗期 owner；周期恢复和来源独立伤口使用现有 status 的可选 nested 字段，完整携带绝对期限、恢复来源和贡献。没有新增旧 payload 别名或迁移。

空间权限、传送用量与吞法储能属于战斗内状态，typed 预览复制保留它们，detached 投影提供独立的 primitive graph；不通过 canonical Dictionary 导入或世界存档复原。

`predetermined_rolls` 保存目标单位的固定自然骰准备，属于 battle unit canonical 与 detached 的共享合同；不进入世界存档。准备的自然骰、检定类别、授予身份、来源与到期时间由 typed owner 和严格 reader 保留。

两条路径都调用 `UnitCodec.Write`，直接生成独立的 plain graph。一次调用内的 `EncodeContext` 只持有既有 typed owner read view/snapshot，不存回 unit，不建立第二份长期状态。

准备顺序保持原实现：geometry invariant、默认 resource unlock 同步、turn/shield/cooldown 等读取、weapon normalization。canonical 与 detached 共用 nested encoder；Godot collection 仅在正式 projection lease 边界创建。

`display_name = null` 是显式的模式差异：canonical 保留 null，detached 输出空串。各扩展 owner 缺失时仍输出显式 null；没有 pending cast 成本事务中的背刺计划时，`pending_ambush_plan` 也为 null。`BattleDamagePreviewBranchSignature.Build()` 消费 detached graph，因此扩展状态变化会影响预览分支判等。

`character_level` 是 canonical 必填整数，roundtrip 与 clone 都保留显式值，使用既有 `ReadInt` 语义，不为缺失字段添加兼容默认。隐匿/观察、装备潜行行动配额、背刺行动配额和 pending 背刺计划均为战斗期状态，不能通过 canonical 解码恢复。unit clone 独立复制这些 mutable owner、观察记忆、场地格列表和计划 reservation/伤害完成记录；不可变定义仍可共享。

## 严格解码与特殊语义

`FromDictionary()` 委托 `UnitCodec.Read`。根 payload 必须精确匹配 Shared 字段：缺少、多出、非文本 key 或重复的归一化 key 都拒绝；DetachedOnly 字段均不能进入 canonical reader。

每个字段只执行一次自己的 reader，将 typed 结果存入单次调用的临时数组。通过全部字段读取后，验证原有 geometry 与 effective-trait 跨字段关系，再构造完整 unit/owners。失败不发布半成品，不用 gameplay setter 替代 raw 安装。

以下既有差异保留：

- 武器类型合法的 raw cross-state 可读入，例如负射程或 grip 与双手标志不一致；canonical/clone 才按原边界规范化。没有新增武器组合拒绝。
- save bonus 字段的错误容器或 malformed map 回落为空；cooldown 必须是 Dictionary，但 malformed map 回落为空；known-skill map 错误仍拒绝。
- 根整数通常沿用 `Variant.Int → AsInt32`，facing 另校验 0–3；反击 nested 整数继续使用独立的严格 Int32 范围检查。
- `battle_sprite_asset_id` 沿用现有文本转换，不新增 String/StringName 类型门禁。
- 根 `aura_max` 在加载末尾覆盖 attribute snapshot 同名值；shield 在原加载边界规范化。
- cooldown、trait roll 等 nested map 保留 StringName key；其他既有 string-key map 和数组顺序不变。

这些规则属于当前 codec 行为；本次未增加旧 schema 兼容层、迁移或新的持久存档格式。

## 诊断与生命周期边界

AI mutation exact 使用独立 owner-local capture/stable projection，继续保留 raw、owner presence、null、顺序及 runtime-only 状态。它不经 canonical codec，也没有因为本次收敛获得回滚职责。

typed owner gateway、clone、Capture/Restore forwarding 没有迁入字段表。字段定义不会持有具体 unit；EncodeContext 与解码暂存只存活于当前调用；返回 graph 不借用 mutable owner 集合。

## 相关回归

- `tests/battle_runtime/state_schema/run_battle_unit_state_schema_contract_regression.cs`：roundtrip（含显式角色等级）、既有错误输入/raw 语义、共享值/类型/顺序、七个扩展的 canonical 拒绝、双向隔离、pending 背刺计划独立 clone、扩展与分支签名、特殊转换。
- `tests/battle_runtime/state_schema/run_battle_unit_state_owner_api_regression.cs`：typed owner/gateway 合同，以及隐匿来源、阵营定位、烟雾格、装备潜行与背刺配额的 clone/投影隔离。
- `tests/battle_runtime/state_schema/run_battle_counterattack_state_regression.cs`：reaction/counterattack owner 与行为。
- `tests/battle_runtime/runtime/run_battle_projection_lease_regression.cs`：正式预览投影与 lease。
- `tests/battle_runtime/ai/run_battle_ai_trace_projection_lease_regression.cs`：trace 投影、字段顺序与 lease。
- `tests/battle_runtime/ai/run_battle_ai_mutation_guard_regression.cs`：独立 exact 诊断。

测试保留独立的字段值、顺序与业务断言，期望不全部从生产字段表生成。修改后的进程结果属于对应验证记录，文档中的 runner 清单本身不代表已执行或全量覆盖。
