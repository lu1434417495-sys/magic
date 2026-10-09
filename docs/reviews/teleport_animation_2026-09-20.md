# 闪现术动画实施与验证

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

日期：2026-09-20。正式技能为 `mage_blink`（闪现术）。

## 已实现效果

成功动作持续 0.56 秒：蓝紫符环聚集、人物晶片溶解、短暂完全消失、落点重组与符环余光。起点和落点各自贴合真实地形高度；人物在不可见时切换位置和绘制深度，血条与防御朝向标记同步淡出和恢复。配有原创合成的聚集、消失、现身和失败短音。

接入点是正式 `BattleGroundRelocationService` 的 `BattleForcedMoveMode.Blink` 分支。它通过 `BattleTeleportPresentationCapture` 冻结起点、边界反应与真实落位，再经现有 `BattleEventBatch → BattlePresentationDelta → WorldMapSystem → BattleMapPanel → BattleBoardController` 队列播放。播放器不识别具体技能 ID，不重算落点、不推进 TU，也不重复扣除技能费用。

失败落位只显示原地符环消散；扣费前拒绝不播放动画。跳过、长帧、隐藏和棋盘重建均恢复人物材质、姿态及血条，再同步最终状态。技能数值、目标合法性、AI 决策与存档格式未改变。

## 当前工作区验证

- `dotnet build magic.csproj --no-restore`：退出码 0，0 警告、0 错误。
- `run_teleport_presentation_regression.cs`：严格输出与生命周期模式通过，外层 runner 退出码 0；包括真实技能命令、冻结事实、高差、朝向、费用、输入门控、卡帧、取消、拒绝和未完成落位分支。见 headless.log（历史文件：`docs/reviews/evidence/2026-09-20-teleport/headless.log`）。
- 同一 runner 的原生 Vulkan 执行：`Teleport presentation regression: PASS`，进程退出码 0，shutdown `failures=0`、`legacy_debt=0`。
- 原生矩阵：1280×720 下当前登记的十种人物外观 × 四方向；3840×2160 下法师四方向。东向样例落到 6 层高台，其余落在 4 层平地。共 139 张实际窗口截图，其中包含 61 张间隔 0.01 秒的连续动作帧。已查看聚集、溶解、全隐、复现、收势及 4K 高台画面。
- 相关既有回归 5/5 通过：普通移动表现、AI 地面位移、战斗朝向、暮光之刃、月蚀装备能力；均启用严格输出与生命周期检查，串行外层脚本退出码 0。连同新增闪现专项，本次聚焦回归共 6/6。逐项结果见 related.log（历史文件：`docs/reviews/evidence/2026-09-20-teleport/related.log`），复验脚本为 run_related.ps1（历史文件：`docs/reviews/evidence/2026-09-20-teleport/run_related.ps1`）。

原生截图使用受控战斗 fixture，驱动正式命令和正式渲染，不声称是完整玩家旅程。这里是聚焦回归与原生视觉证据，不是全量常规套件或远程 CI。

## 查看效果

- 原速动图（历史文件：`docs/reviews/evidence/2026-09-20-teleport/teleport-realtime.gif`）：从原生连续帧编码，动作保持原速；循环首尾增加停留便于查看。
- 三倍慢放（历史文件：`docs/reviews/evidence/2026-09-20-teleport/teleport-slow.gif`）：同一段实际渲染帧，用于检查溶解与复现。
- 4K 高台现身（历史文件：`docs/reviews/evidence/2026-09-20-teleport/native/mage_East_3840x2160_27.png`）。

动图编码过程只组合原生帧，没有生成、补绘或合成游戏画面。复验原生入口：

```powershell
$env:MAGIC_TELEPORT_CAPTURE_DIR = 'E:/game/magic/docs/reviews/evidence/2026-09-20-teleport/native'
$env:MAGIC_TELEPORT_CAPTURE_SEQUENCE = '1'
godot --path . --windowed --resolution 1280x720 --script tests/world_map/runtime/run_teleport_presentation_regression.cs
```
