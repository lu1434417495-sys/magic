# 霜冻守望者套装当前实现

> 状态：加强版战斗内容与新档唯一获取已接入，2026-10-15 构建及 15 项定向回归通过。通用检定、温度和足迹能力尚未接入；未进行原生交互或平衡验收。
>
> 详细设计与仍混合待接入的单件原稿见 [`docs/proposals/inventory/frost_warden_set_detailed_design.md`](../../proposals/inventory/frost_warden_set_detailed_design.md)。

## 当前内容入口

生产入口为：

- `data/configs/json/items/frost_warden_set.json`
- `data/configs/json/traits/frost_warden_set.json`
- `data/configs/json/gear_sets/frost_warden_set.json`
- `data/configs/json/equipment_abilities/frost_warden_set.json`
- `data/configs/json/skills/equipment_frost_warden.json`

内容沿现有装备闭包进入 `GearSetContentRegistry`、`ContentSnapshot`、`GameContentCatalog`，再由 `GearSetEvaluationService`、`CharacterTraitService`、`BattleUnitFactory` 和装备能力运行时投影。本文不重复定义这些 owner 的通用合同；通用边界见 [`equipment_sets.md`](equipment_sets.md) 与 [`../battle/equipment_ability_runtime.md`](../battle/equipment_ability_runtime.md)。

## 已接受的套装门槛

| 件数 | 当前接受效果 | 当前来源 |
|---:|---|---|
| 3 | 寒冷伤害 `half`；体质豁免 `+2`；忽略 `ice/snow` 地形移动加耗 | `gear_set.frost_warden.3.cold_guard` |
| 5 | 近战主直接伤害附加 `1D6 freeze`，替代同组较低的单件附伤 | `gear_set.frost_warden.5.frost_strike` |
| 7 | 寒冷伤害 `immune`；有益时把主直接火焰原始伤害的 50% 转为寒冷，例如 `40 -> 20`；转换必须有实际减伤收益 | `gear_set.frost_warden.7.frozen_blood`、`conversion.frost_warden.300` |
| 10 | 常驻半径 2 敌方领域：敌人每步额外消耗 1 移动点，已有减速按最高强度处理 | `aura.frost_warden.permafrost` |

十件奖励还提供两项每战一次能力：

- 霜龙形态：`1 AP`，持续 `240 TU`，形态 `AC +2`，近战寒冷附伤替代为 `2D6`。
- 霜龙吐息：形态内另用 `1 AP`，每战一次，`4` 格锥形，目标承受 `6D8 freeze`；敏捷 `DC18` 成功则伤害减半且不施加 slow，失败则施加 `slow 120 TU`。两项合计 `2 AP`。

披覆需要十件有效且本战次数可用；吐息额外要求披覆状态仍在持续。两者分别记次，账本锚定链甲的稳定实例。正式命令重新检查入口，未变身、次数耗尽、拆件后的旧入口均不能继续施放。

## 单件当前边界

十件物品、槽位、价格、传奇耐久和已有固定属性已进入 `items/frost_warden_set.json`。当前能被正式消费的特殊效果包括寒冷减半、火焰中和、臂铠/寒冰戒指附伤、冰雪地形加耗豁免、冰封庇护，以及十件套的上述门槛能力。

原稿中的感知、生存、医药、威吓四类通用技能检定 bonus 当前没有生产 consumer，因此没有将它们伪装为六维属性或写入当前能力。守望戒指的温度侦测、冰雪无痕也没有当前可用的世界观察和足迹 producer；不能从战斗环境 tag 或描述文本推断它们已经实现。

因此守望戒指与徽章目前仅提供套装成员计数，没有单件属性或独立能力；头盔、冰封之心保留已接入的战斗属性，但尚无原稿检定加值。

寒冷环境的当前输入是战斗入口已有的 `cold_environment` global tag。生产中尚无世界温度系统或自然雪地 producer，因此已有冰技能能够造出 `ice` 不等于存在“雪地自然 producer”，也不等于戒指探索能力已接通。

## 获取与存档边界

新档唯一装备池只注册 `phoenix_rebirth_set` 与 `frost_warden_set`，共 20 个传奇原始实例。霜冻守望者成员带 `world_unique_equipment`，通过既有唯一实例池转移；不在普通随机铸造链中复制。

该池规则只对新档初始化生效。旧存档不补发霜冻守望者或凤凰成员，也不通过扫描玩家仓库回填缺失池项。新档注册、传奇耐久、唯一转移、溢出返还及防止普通铸造复制已有定向回归；原生获取、穿戴及存档交互尚未验收。

## 明确未实现或未证实的能力

以下内容不能从当前 JSON、类型定义或 focused runner 单独推出：

- 通用感知、生存、医药、威吓检定 consumer 及四类 bonus 的玩家可见结算。
- 世界温度 producer、半径 500 米侦测、温差排序、雪地自然 producer 和 ice/snow 无痕足迹链。
- 把世界温度映射为战斗入口 `cold_environment` 的完整生产链。
- 整套在 native gameplay 中的形态、吐息、领域、伤害转换、slow 取最高和换装/存档边界验收。

冰封庇护的 detached 预览状态可通过严格状态序列化，且不推进正式激活序号；即时伤害预览不会预测未来 60 TU 后的治疗。战斗结束在只读校验通过后治疗并写回；现有多成员写回失败不具备跨成员回滚，因此该通用限制仍然存在。

## 验证状态

执行日期：2026-10-15。`dotnet build magic.csproj --no-restore` 最终退出 0，0 警告、0 错误。五份新增生产 JSON 的离线校验全部退出 0；equipment abilities 与 skills schema 已按正式导出器更新。

以下 15 个 Godot headless runner 均完成、退出 0，生命周期报告 `failures=0`：

| 路径前缀 | Runner | 本轮证据 |
|---|---|---|
| `tests/progression/schema/` | `run_frost_warden_content_regression.cs` | 十件物品、三项技能、固定属性和价格的内容闭包 |
| `tests/battle_runtime/runtime/` | `run_frost_warden_set_regression.cs` | 3/5/7/10 件计数、附伤替换、武器材质、戒指日次数及七件优先；真实形态/吐息命令、失败豁免伤害与 slow、无友伤、AP/次数、非法旧入口拒绝；冰心真实致死保护与完成治疗 |
| `tests/battle_runtime/rules/` | `run_equipment_incoming_conversion_regression.cs` | 奇数拆分、单次固定减伤/格挡忽略预算、父豁免后弱点、概率和致死预览、多段日次数及正式 RNG 无污染 |
| `tests/battle_runtime/rules/` | `run_equipment_movement_aura_regression.cs` | 路径与提交使用相同领域费用、slow 取最高、离场/死亡/卸装、冰雪加耗豁免 |
| `tests/battle_runtime/runtime/` | `run_status_completion_healing_regression.cs` | 预览状态严格往返、自然到期、同 TU 退出、提前成功退出、死亡取消及只治疗一次 |
| `tests/equipment/` | `run_frost_warden_unique_acquisition_regression.cs`、`run_phoenix_rebirth_unique_acquisition_regression.cs` | 两套共 20 件新档原始实例，唯一转移与既有凤凰获取回归 |
| `tests/battle_runtime/rules/` | `run_post_save_vulnerability_regression.cs`、`run_damage_origin_context_regression.cs`、`run_damage_context_typed_regression.cs` | 既有伤害顺序、来源与 typed context |
| `tests/battle_runtime/rules/` | `run_battle_damage_resolver_preview_contract_regression.cs`、`run_battle_damage_preview_range_contract_regression.cs` | 既有伤害预览与范围合同 |
| `tests/battle_runtime/state_schema/` | `run_battle_status_effect_state_schema_regression.cs` | 状态 strict schema 回归 |
| `tests/battle_runtime/runtime/` | `run_equipment_ability_preview_integrity_regression.cs`、`run_phoenix_rebirth_set_regression.cs` | 装备预览完整性与既有凤凰运行时回归 |

本轮没有运行全量例行套件、BattleSim、平衡模拟或原生交互验收。上述结果只证明已列出的定向路径，不替代逐项完整玩家验收。
