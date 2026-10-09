# 动画制作预览验证

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

2026-09-20，在已有共享未提交改动上完成首个制作工具切片，未提交 Git。

## 已完成

- 独立原生预览场景复用正式棋盘、动作队列与火球 / 雷电播放器；选择外观、方向、距离、高差及六类结果样例。
- 暂停、逐帧、时间定位、播放倍率、循环、静音、截图和适配画面；倒退通过同一份样例静音重建。
- 表现参数集中在 `data/configs/json/presentation/battle_animations.json`。预览编辑、保存和重新加载不需要编译；正式玩家结算与默认数值不变。
- 默认镜头曾裁掉施法者上半身，已通过按参与者图像边界及飘字留白取景修正。正式战斗的默认缩放范围保持原设置。

使用方式与数据边界见 [动画制作预览](../design/ui/battle_animation_preview.md)。

## 验证结果

`dotnet build magic.csproj --no-restore`：0 warnings / 0 errors，exit=0。

以下五个不同聚焦入口通过，均启用 `--fail-on-output-error --lifecycle-correctness`，外层 exit=0，shutdown failures=0 / legacy_debt=0：

| 入口 | 主要证据 |
| --- | --- |
| `run_battle_animation_preview_regression.cs` | 参数校验与隔离、按钮/菜单输入、暂停逐帧、正反向定位、结果样例、保存重载、非法重载保留有效值、重复重播资源清理 |
| `run_fireball_presentation_regression.cs` | 默认参数下正式命令、范围/屏障/反应事实和接触阶段继续通过 |
| `run_chain_lightning_presentation_regression.cs` | 默认参数下正式逐跳、四向、屏障、低帧率和结尾状态继续通过 |
| `run_battle_board_camera_regression.cs` | 原有战斗镜头、高度改变及手动构图行为继续通过 |
| `run_battle_action_participant_playback_regression.cs` | 正式参与者阶段及同步反应继续通过 |

本次日志保存在 `C:/Users/lu/AppData/Local/Temp/`，包括 `magic-animation-preview-final-build.log`、`magic-animation-preview-delivery-headless.log` 及 `magic-animation-preview-run_<对应入口>.log`。最后一次原生运行在最终构建上复验新增入口，exit=0；其日志已保存为 native.log（历史文件：`docs/reviews/evidence/2026-09-20-animation-preview/native.log`）。

## 原生画面

Godot 4.6.2 Mono / Vulkan，实际窗口 **1600×900**。使用真实按钮鼠标输入和弹出菜单窗口键盘输入，检查火球起手、飞行、爆发和余烬，以及雷电聚集、接触、收势、五格距离和高差。全部阶段截图位于 `C:/Users/lu/AppData/Local/Temp/magic-animation-preview-native-final/`。

- 火球接触与完整界面（历史文件：`docs/reviews/evidence/2026-09-20-animation-preview/fireball-contact.png`）
- 雷电五格距离、左后方向和高差（历史文件：`docs/reviews/evidence/2026-09-20-animation-preview/chain-height-direction.png`）

这是制作样例驱动的原生场景验证，不是正式玩家旅程。未运行全量常规套件、CI、完整应用 E2E 或导出包；既有专项中的 3840×2160 状态检查是 headless，本次原生窗口证据仅为 1600×900。公共播放器组件、更多动作模板和素材标定编辑器不属于本次第一步。
