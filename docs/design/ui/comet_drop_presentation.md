# 焰星坠表现

`mage_comet_drop` 使用 `meteor_fall` 地面表现样式和 `comet_drop` 动画预设。战斗结算仍由既有地面技能运行时拥有：基础半径 2，7 级半径 3；每级火焰伤害、豁免、法力、行动点、冷却和 3 级起的 `marked` 状态均未由表现层改写。

## 事实与播放

`BattleGroundImpactPresentationCapture` 在结算时冻结施法者、原始落点和最终落点、目标高度、原始格、允许格、阻挡格、屏障接触、目标伤害/护盾/豁免/状态结果以及接触前后单位快照。`BattleAnimationTemplate` 按 `BattleGroundPresentationStyle.MeteorFall` 创建 `BattleMeteorFallPresentationPlayer`，并从 `BattleAnimationProfiles` 解析 `comet_drop` 预设。

播放器只消费这份事实：

- 施法者朝真实落点转向，按四向人物攻击帧完成举杖、引导、释放和收势；没有已标定施法帧的外观保留原人物图并使用脚锚稳定的身体动作。
- 单颗陨星从落点上方斜向坠落。中心格被屏障裁剪时，陨星在已冻结的屏障接触点爆发；否则落在已允许的真实目标格或距目标最近的允许格。
- 残火节点只为 `AllowedCells` 创建。`BlockedCells` 不创建火焰或命中覆盖；屏障接触只显示阻断火花和阻断飘字。
- 所有单位生命、护盾、死亡和状态反馈在统一接触边界投影 `UnitsAtImpact`。伤害飘字使用冻结的 `BattleDamagePresentation`；`marked` 仅在本次 `AppliedStatusIds` 和接触快照都确认真实标记时显示“标记”。播放器不创建 `burning` 状态或灼烧提示。
- 中断或受保护施放失败只播放聚能熄灭，不创建陨星、残火、目标飘字或屏障命中。取消、棋盘退出和正常结束均释放临时节点、音源、材质与震屏，并重投影 `UnitsAfter`。

## 视觉阶段

`comet_drop` 预设使用程序绘制，无图集。五个音效槽为 `charge`、`flight`、`impact`、`blocked` 和 `fizzle`。播放器以预设的 `charge_seconds`、`flight_time_scale`、`impact_hold_seconds` 和 `recovery_seconds` 编排四段：

1. **起手**：施法焦点聚集火星，人物进入四向举杖/后摆帧。
2. **坠落**：单颗暗红火核带亮核、尾焰、烟迹和脱落火星，从画面上空加速斜坠。
3. **接触**：落点产生火环、放射碎火、结果飘字和短促震屏；屏障分支改为接触点阻断反馈。
4. **收势**：允许格内残火与上升余烬逐渐熄灭，人物恢复正式结算后的朝向、生命和可见状态。

## 验证入口

`tests/world_map/runtime/run_comet_drop_presentation_regression.cs` 使用正式世界地图战斗命令验证 `mage_comet_drop` 的专用事实和播放器。原生捕获通过 `MAGIC_COMET_DROP_CAPTURE_DIR` 写出起手、坠落、接触、收势关键帧；`MAGIC_COMET_DROP_SEQUENCE=1` 额外写出正常速度帧序列。

专项覆盖四方向、近/远落点、高差、基础与 7 级范围、豁免、护盾、击倒、屏障裁剪、真实 `marked`、施放失败和接触前后取消。它是受控的正式渲染夹具，不等同于自然玩家旅程或完整回归套件。
