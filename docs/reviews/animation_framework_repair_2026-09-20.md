# 通用战斗动画架构修复验证

日期：2026-09-20。工作区：`E:\game\magic`，基线提交 `9d71a0f4`，在已有共享未提交改动上完成修复；本次未提交 Git。

## 已修复的行为

1. **同格高度变化的镜头补偿**：`BattleBoard2D` 保存焦点局部渲染锚点，使用当前 fit 前的真实缩放计算补偿。普通刷新保留手动平移 / 缩放；高度改变保持焦点屏幕位置并应用边界限制，重复投影幂等。新战斗、焦点变化、尺寸变化和显式重置保留居中行为。
2. **同步嵌套反应的阶段状态**：Chain、Blink、Melee、Windup release 共用参与者基线与阶段 checkpoint。父事实覆盖子动作时才收拢子队列，未形成父事实时保留子动作；按实际阶段更新 HP、位置、出现 / 移除与复活，避免队尾重播旧状态。直接伤害数字继续来自 resolver；锁向者保留临时攻击朝向与正式防御标记。Ground、Repeat、PathSweep 保持原有阶段聚合。
3. **取消后的最终同步**：panel 拥有 battle ID、generation、结束原因和同步屏障。自然结束 / 显式跳过后，World 完整投影棋盘、HUD 和选择，应用完成才解锁输入和 TU 推进。临时隐藏保留待同步，恢复时完成；HideBattle / 退出 / shutdown 使旧会话失效，controller 仍只负责资源清理。

内部反应聚合到所属接触阶段，没有扩展为每个反应单独播放 VFX。没有新增战斗规则、内容 schema、存档字段或兼容路径。当前实现边界见 [战斗地图呈现](../design/ui/battle_map_presentation.md)。

## 构建与回归

最后构建：`dotnet build magic.csproj --no-restore`，0 warnings / 0 errors。

所有下面的 headless 检查均启用 `--fail-on-output-error --lifecycle-correctness`，检查外层退出码与 shutdown report。共 **24 个不同的聚焦回归入口通过**，并非完整常规套件，也不包含 simulation、benchmark、完整应用 E2E 或 CI。

| 范围 | 结果 | 证据 |
| --- | --- | --- |
| `--pattern presentation --jobs 2` | 18/18 | `magic-animation-repair-presentation-20260920.log` |
| `run_battle_board_camera_regression` | PASS | `magic-animation-repair-camera-20260920.log` |
| `run_mage_chain_lightning_regression` | PASS，最终构建复验 | `magic-animation-repair-final-focus-20260920.log` |
| `run_battle_map_panel_schema_regression` | PASS | `magic-animation-repair-panel-20260920.log` |
| `run_warrior_heavy_blow_windup_regression` | PASS | `magic-animation-repair-windup-20260920.log` |
| `run_shadow_strike_facing_regression` | PASS | `magic-animation-repair-shadow-facts-20260920.log` |
| `run_battle_damage_caption_regression` | PASS | `magic-animation-repair-captions-20260920.log` |

日志根目录：`C:\Users\lu\AppData\Local\Temp\`。

18 项展示检查之后，补齐了接触阶段的临时攻击朝向，并修正新增自动火球测试中反应施法者超射程的站位。重新构建后，使用标准 suite 的 `run_one_test`、独立 user-data 目录及严格生命周期配置复验以下 5 个入口，均 `exit=0`：

- `tests/battle_runtime/presentation/run_battle_action_participant_playback_regression.cs`
- `tests/battle_runtime/skills/run_mage_chain_lightning_regression.cs`
- `tests/world_map/runtime/run_shadow_stitch_presentation_regression.cs`
- `tests/world_map/runtime/run_shadow_strike_presentation_regression.cs`
- `tests/world_map/runtime/run_heavy_blow_presentation_regression.cs`

新增 / 扩展断言包括：同焦点升降与手动缩放、重复 Configure、反应额外参与者、后跳不污染前跳、伤害来源分离、付款后零跳中断、未发布父事实保留子队列、四类播放器的阶段 HP / 位置 / 存活、复活不被旧死亡渐隐隐藏、取消前后全量棋盘 / HUD 对齐、隐藏恢复、旧请求失效、重复取消和退出无回调。取消集成用例没有测试侧额外 Render 来修补状态。

## 原生窗口验证

使用 Godot 4.6.2 Mono / Vulkan / RTX 5090 D v2，两个入口均在独立 user-data 下启用严格生命周期检查，`exit=0`，stderr 无错误：

- `run_battle_height_skill_presentation_regression.cs`：真实 HUD 输入，在 1280×720 和 3840×2160 分别完成 4→7→逐层下降至 -1。已检查两个尺寸的 -1 层截图，目标仍在可交互区域。日志：`magic-animation-repair-native-height-20260920.log`。
- `run_battle_movement_presentation_regression.cs`：两个尺寸都通过真实输入完成绕路移动、4 个中间格、结束朝向悬停 / 取消 / 点击确认，以及混合队列同步断言。已检查两个尺寸的终点截图。日志：`magic-animation-repair-native-movement-20260920.log`。

原生截图目录：

`C:\Users\lu\.codex\visualizations\2026\09\19\01a0bb3a-84cb-70f2-931f-a06489a249c9\animation-repair\`

`height/` 保存初始地形、4 层基底、升至 7 层、下降至 3 / -1 层和零层基底；`movement/` 保存起点、中间、终点及朝向预览 / 确认。它们是受控场景的原生输入与渲染证据，不代表完整玩家旅程。
