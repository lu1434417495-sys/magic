# 世界天气、预测与通用能力检定

> 状态：Current / Implemented  
> 更新日期：2026-10-16

## 归属与入口

`WorldWeatherScheduleService` 是世界天气的纯 typed 规则 owner。它只读取显式传入的
`world seed + world coord + terrain tag + location kind + world step`，不拥有 RNG、存档字段或
UI 状态。`GameRuntimeFacade.Exploration` 负责从当前 active world 装配查询，并向世界 UI 与战斗
启动边界提供只读结果。

`AbilityCheckService` 是手动通用检定规则 owner。`EquipmentExplorationModifierResolver` 从角色的
有效特性投影、真实装备实例和正式 equipment binding 中收集独立的检定加值及天气预测能力；
不会按风暴行者物品 ID 分支，也不会把检定加值混入六维基础属性。

## 确定性天气时间表

- 一世界日为 15 步；每 3 步一个天气段。
- 世界坐标按 8×8 格划分区域。同 seed、区域、天气段必定得到相同天气。
- 固定分布为晴 60%、雨 25%、雷暴 15%。实现使用稳定整数混合函数，不读取或推进全局 RNG。
- 未来天气预测逐步查询同一个正式时间表，返回当前步之后的 15 步；预测不会生成第二套天气。
- `Outdoors` 且 terrain tag 非空时才允许自然天气。`Unknown`、`Indoors`、`Underground`，以及
  `indoor/indoors/interior/underground/cave/dungeon` terrain tag 都 fail closed 为晴，不能产生
  自然雷暴。
- 根世界当前以 `overworld + Outdoors` 查询。现有 mounted submap 没有正式暴露元数据，因此
  以 `unknown_submap + Unknown` 查询，直到内容 schema 明确声明室外性为止。

雷暴输出 `rain` 与 `storm` 两个环境 tag，雨输出 `rain`，晴输出 `clear`。战斗启动方必须调用：

```csharp
GameRuntimeFacade.BuildWorldBattleEnvironmentTags(
    worldSeed,
    worldCoord,
    terrainTag,
    worldStep,
    locationKind
)
```

调用方不得从 UI 文本或预测结果反推战斗环境。

## 天气预测装备能力

正式 binding 的 `exploration_modifiers` 使用：

- `kind = weather_forecast`：允许该装备持有者查看未来 15 世界步的精确序列。
- `kind = ability_check_bonus`：按 `check_kind` 提供 typed 检定加值；可用
  `environment_tag = storm` 限定只在当前雷暴环境应用。

预测只在人物管理窗口“探索”页中对获得能力的当前人物显示。当前天气始终显示在世界状态栏和
探索页。预测是只读查询，不推进时间、不写存档、不消耗装备次数。

## 通用能力检定

稳定 `check_kind` 与属性调整映射如下：

| check_kind | 玩家文本 | 属性调整来源 |
| --- | --- | --- |
| `strength` | 力量检定 | `strength_modifier` |
| `perception` | 感知检定 | `perception_modifier` |
| `arcana` | 奥秘检定 | `intelligence_modifier` |
| `nature` | 自然检定 | `willpower_modifier` |
| `intimidation` | 威吓检定 | `willpower_modifier` |
| `persuasion` | 说服检定 | `willpower_modifier` |

当前角色属性体系没有 charisma；自然、威吓、说服使用现有 willpower 调整，不新增基础属性或
隐式 custom stat。结算公式为：

```text
d20 + 属性调整 + 当前环境下生效的装备检定加值 >= DC
```

人物管理窗口“探索”页提供人物、检定类型与 DC 的手动入口，并显示掷骰、属性调整、装备加值、
总值和成功/失败。该工具不接任务、奖励、资源消耗或 NPC 对话。

## 聚焦回归

- `tests/world_map/schema/run_world_weather_schedule_regression.cs`
- `tests/progression/core/run_ability_check_service_regression.cs`
- `tests/world_map/ui/run_party_exploration_tools_regression.cs`

2026-10-16 构建及上述三条 headless 回归均通过、退出码 0。检定回归读取正式风暴行者内容并验证装备来源、六类加值和卸装清理；原生显示记录见 [风暴行者实现验收](../progression/storm_walker_set.md#验证)。
