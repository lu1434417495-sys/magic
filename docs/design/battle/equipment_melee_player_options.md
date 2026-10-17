# 装备近战主动选项玩家链路

> 状态：Current / Implemented  
> 更新日期：2026-10-16

## 选择与命令

`BattleEquipmentMeleeOptionRules.Query(unit, state, bindings)` 是战斗装备近战资源的只读查询
入口。玩家选择状态由 `GameRuntimeBattleSelectionState` 持有，不进入装备定义或角色基础属性：

- 放电是布尔选择；开启后命令写入 `equipment_discharge_pool_id`。
- 装备附伤选择 0–3 段，同时受 `BurstRemaining` 限制；大于剩余额度的输入会被截断，0 段会
  同时清空 modifier id。
- 预览与最终提交都通过 `GameRuntimeBattleSelection.ApplySelectedEquipmentMelee` 装配同一组三个
  command 字段，避免 HUD 选择只影响文字而没有进入正式执行。
- 切换技能、切换施法形态、切换行动单位、清除技能或战斗结束都会清空三项选择状态。

入口只对包含 `Damage && AddWeaponDice` 的当前技能开放，且当前武器投影的 `RangeType` 不能为
`ranged`。装备绑定按 typed query 枚举，不按任何具体物品 ID 分支。

## HUD

`BattleHudAdapter` 从同一个 typed query 投影已成熟与待成熟的充能数量，并从
`BattleEquipmentTemporalState.Moves` 区分尚待生效和已经生效的装备移动加成。
`BattleMapPanel` 在技能区显示只读状态，并为合法近战攻击提供放电开关和 0–3 段附伤选择器。
玩家切换选项后会刷新正式预览；没有合法近战攻击时只保留适用的资源状态，不显示主动控件。

## 聚焦回归

- `tests/runtime/facade/run_equipment_melee_selection_regression.cs`：选择、截断、预览、最终命令与
  清理。
- `tests/world_map/ui/run_party_exploration_tools_regression.cs`：实际 `PartyManagementWindow` 与
  `BattleMapPanel` 玩家表面；设置仓库外绝对路径环境变量
  `MAGIC_STORM_WALKER_SURFACES_CAPTURE_DIR` 时输出天气、滚动后的检定结果和战斗选项三张原生截图。

2026-10-16 构建与上述两条 headless 回归均通过、退出码 0。选择进入 preview/command 与控件信号分别验证；完整玩家端到端操作未执行。原生显示记录见 [风暴行者实现验收](../progression/storm_walker_set.md#验证)。
