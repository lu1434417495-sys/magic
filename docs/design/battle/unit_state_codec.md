# BattleUnitState 字段投影与严格解码

更新日期：2026-10-17。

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
| `BuildSnapshotPlain()` / `ToDictionaryLease()` | 74 个 `Shared` 字段，保持既有 canonical 顺序 |
| `BuildPlainSnapshotDetached()` / `BattleUnitStatePlainSnapshot.Build()` | 前置 `equipment_charge_state`、`equipment_temporal_state`，随后同一组 74 个 Shared 字段 |

两条路径都调用 `UnitCodec.Write`，直接生成独立的 plain graph。一次调用内的 `EncodeContext` 只持有既有 typed owner read view/snapshot，不存回 unit，不建立第二份长期状态。

准备顺序保持原实现：geometry invariant、默认 resource unlock 同步、turn/shield/cooldown 等读取、weapon normalization。canonical 与 detached 共用 nested encoder；Godot collection 仅在正式 projection lease 边界创建。

`display_name = null` 是显式的模式差异：canonical 保留 null，detached 输出空串。两个装备 owner 缺失时，detached 扩展仍输出 null。`BattleDamagePreviewBranchSignature.Build()` 消费 detached graph，因此扩展状态变化会影响预览分支判等。

## 严格解码与特殊语义

`FromDictionary()` 委托 `UnitCodec.Read`。根 payload 必须精确匹配 Shared 字段：缺少、多出、非文本 key 或重复的归一化 key 都拒绝；两个 DetachedOnly 字段不能进入 canonical reader。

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

- `tests/battle_runtime/state_schema/run_battle_unit_state_schema_contract_regression.cs`：roundtrip、既有错误输入/raw 语义、共享值/类型/顺序、双向隔离、扩展与分支签名、特殊转换。
- `tests/battle_runtime/state_schema/run_battle_unit_state_owner_api_regression.cs`：typed owner/gateway 合同。
- `tests/battle_runtime/state_schema/run_battle_counterattack_state_regression.cs`：reaction/counterattack owner 与行为。
- `tests/battle_runtime/runtime/run_battle_projection_lease_regression.cs`：正式预览投影与 lease。
- `tests/battle_runtime/ai/run_battle_ai_trace_projection_lease_regression.cs`：trace 投影、字段顺序与 lease。
- `tests/battle_runtime/ai/run_battle_ai_mutation_guard_regression.cs`：独立 exact 诊断。

测试保留独立的字段值、顺序与业务断言，期望不全部从生产字段表生成。修改后的进程结果属于对应验证记录，文档中的 runner 清单本身不代表已执行或全量覆盖。
