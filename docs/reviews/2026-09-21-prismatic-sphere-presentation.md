# 虹光法球原生表现验证

日期：2026-09-21。对应[当前实现](../design/ui/prismatic_sphere_presentation.md)，验证本地共享工作区，不代表远程 CI 或完整常规回归。

## 结果

`dotnet build magic.csproj --nologo -v:minimal` 成功，0 警告、0 错误。

下列 12 个专项 runner 均有成功完成记录。headless 批次开启 `--fail-on-output-error --lifecycle-correctness`，最终重跑与原生检查退出码均为 0，生命周期报告 `failures=0`、`legacy_debt=0`。

| 范围 | runner |
| --- | --- |
| 正式屏障规则 | `run_prismatic_sphere_regression.cs` |
| 随机连锁的破解预览 | `run_prismatic_random_chain_breaker_preview_regression.cs` |
| 特殊跨界入口 | `run_prismatic_sphere_special_entry_regression.cs` |
| 新增完整七层原生表现 | `run_prismatic_sphere_presentation_regression.cs` |
| 普通移动与最终投影 | `run_battle_movement_presentation_regression.cs`、`run_battle_presentation_delta_regression.cs` |
| 闪现、暗影突袭与旋斩 | `run_teleport_presentation_regression.cs`、`run_shadow_strike_presentation_regression.cs`、`run_whirlwind_presentation_regression.cs` |
| 连击、连锁与火球 | `run_combo_strike_presentation_regression.cs`、`run_chain_lightning_presentation_regression.cs`、`run_fireball_presentation_regression.cs` |

日志保存在本地 `.tmp/prismatic-native-20260921/`：`build-final.log`、各 `run_*-final.log`、`presentation-headless-final.log`、`native-final.log`、`native-4k.log`。特殊入口的通过记录位于 `prismatic-final.log` 第 3 项；该批前两项曾在内容初始化阶段失败，未进入屏障断言，随后已分别重跑通过。该旧批次的 `Passed: 2 / Failed: 2` 不作为全过依据。

## 原生画面

使用真实 `WorldMapSystem → BattleMapPanel → BattleBoardController`，由正式技能命令、屏障服务和公共动作队列驱动。测试仅控制场景、数值与时间，不替换绘制器，也不构造虚假的视觉层数。

- 1920×1080 与 3840×2160 各生成 **7、6、5、4、3、2、1、0** 全部状态 PNG，逐一核对文件尺寸；4K 为原生输出。
- 检查了七槽晶冠、每层暗槽、外层主色交接、末层退场、施放动作、撞膜和碎晶过程。
- 检查了错误顺序不破层、到期、建立中取消后的最终同步，以及快照与可变运行时状态隔离。
- 创建者离开后场留在原锚点；普通单位被实际蓝层石化停止时，仅播放已发生的五层，显示中文状态和累计伤害，晶冠不因穿越扣层。
- 检查了四向角色、高差遮挡、实际缩小相机的远景、两个实例同屏。高差 fixture 在修改地形后重建 cell columns；截图显式刷新按需绘制的战斗 viewport。

交付图集：`.tmp/prismatic-native-20260921/gallery.html`，可切换每个层数并查看动作及 4K 图片。`prismatic_layers.gif` 由原生 PNG 按 7→0 拼接，供层数对照，不是连续游戏录像。

原生检查是受控场景验证；未运行自然游玩 E2E、性能基准、数值模拟或完整常规测试。此次未新增玩法配置、存档字段及专用音效。
