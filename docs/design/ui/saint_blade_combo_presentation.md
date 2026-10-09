# 圣剑连斩动画

`saint_blade_combo` 在生产技能 JSON 中引用同名预设，模板为 `aura_repeat_attack`。普通连击仍使用原有无预设的近战连击表现。

## 表现与事实

圣剑连斩以金白斗气起手，脚下扩散气环、人物周围升腾的透明气焰贯穿挥斩，每次接触配合强化剑弧与斗气脉冲，收势时消散。角色继续使用当前外观的四向攻击帧，斗气只在本次动作播放期间存在。

`BattleAuraRepeatAttackContentRules` 校验立即单目标武器连击模板资格。`BattleRepeatAttackResolver` 将技能的 `AnimationProfileId` 交给捕获器，`BattleRepeatAttackPresentationCapture` 与真实逐段结果一起冻结它。`BattleAnimationTemplate` 从独立预设创建 `BattleRepeatAttackPresentationPlayer`，`BattleRepeatAttackAuraEffect` 只绘制临时斗气，不创建状态效果。

逐段次数、命中、暴击、护盾、血量、屏障与停止原因均来自正式事实。播放器不重新计算伤害、费用、TU 或追击。取消和完成恢复正式最终快照，清理临时特效、声音和震动。

## 制作入口

```powershell
godot --path . --windowed --resolution 1600x900 scenes/dev_tools/battle_animation_preview.tscn
```

选择“圣剑连斩”，可切换十种现有外观、四方向和 1–8 段制作样例。标准伤害、护盾、暴击、未命中、击倒和屏障可单独预览；制作样例不等同于正式技能结算。

参数位于 `data/configs/json/presentation/battle_animations.json` 的 `saint_blade_combo`，音效借用已有斗气斩资源。

该模板的 `charge_seconds` / `recovery_seconds` 控制起手和消散，`flight_time_scale` 控制逐段动画时长，`impact_hold_seconds` 控制接触留光时长；留光不会延迟接触事实或重复结算。斗气根据当前人物的实际身体尺寸与脚点定位。

## 验证入口

- `tests/world_map/runtime/run_saint_blade_combo_presentation_regression.cs`：正式命令、方向与外观、结果分支、逐段状态及取消清理。
- `tests/battle_runtime/presentation/run_battle_animation_preview_regression.cs`：模板加载、预览切换、结束与倒退定位。
- `tests/battle_runtime/skills/run_combo_strike_presentation_facts_regression.cs` 与 `tests/world_map/runtime/run_combo_strike_presentation_regression.cs`：普通连击事实和播放回归。

原生专项设置 `MAGIC_SAINT_COMBO_CAPTURE_DIR` 为输出目录，另设 `MAGIC_SAINT_COMBO_CAPTURE_FRAMES=1` 记录连续画面。播放以 1/60 秒步长推进，每三步保存一次，按 20 帧/秒编码即可还原正常速度。这些证据属于受控正式战斗场景，不是从登录开始的完整玩家旅程。
