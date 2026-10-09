# 苍龙贯日动画验证

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

日期：2026-09-20。当前工作区实现，未提交。用户确认 v2 数值并要求先完成动画；不再以每场 8 点估算培养场数。

## 已执行

| 检查 | 结果 |
|---|---|
| `dotnet build magic.csproj --no-restore` | exit 0，0 警告 / 0 错误 |
| 确认数据静态检查 | 0–9、120 斗气、逐级熟练度合计 5100 + 4000、10 个伤害窗口一致 |
| 原生 3840×2160 专项 | PASS，exit 0；lifecycle failures=0 / legacy_debt=0 |
| 原生 1280×720 专项 | PASS，exit 0；lifecycle failures=0 / legacy_debt=0 |
| 共享 schema / 火球事实 / ground 集合 / 制作工具回归 | 4/4 PASS；外层脚本 exit 0，各进程 lifecycle failures=0 / legacy_debt=0 |

原生专项入口为 `tests/world_map/runtime/run_azure_dragon_presentation_regression.cs`。GPU 使用 Vulkan Forward+。4K 文件 PNG IHDR 均为 3840×2160，未通过放大 720p 制作。

专项覆盖四向真实攻击帧及刃口出手、0–9 级正式最大骰伤害与范围、2 AP / 120 斗气、友军不受伤、逐目标生命显示、免疫/护盾/击倒后继续贯穿、空线、锁向、大体型首覆盖格去重、高差与前景树木、拒绝、取消前后、时间门控、相机恢复和临时资源清理。

已有屏障由正式预检拒绝，不扣费、不出动画。提交后的截断另用屏障服务、地面伤害服务和捕获器的 owner 夹具验证；该夹具通过共享反应根产生实际接触点与结果，再经正式面板播放。制作工具的回拖、失败和阻挡样例属于 detached 视觉样例。

开发过程发现并修正了测试设置问题：等级设置默认会将 0 归一到 1，专项改为显式 `preserveZero: true`；屏障预检拒绝不能当作合法施放分支；直接测试提交后的效果需要共享反应根和正式面板门控。最终结果以上表完整退出为准。

## 原生证据

原生静音回放（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon/azure-dragon-native.mp4`） 使用 720p 正式棋盘连续截帧按 50 fps 编码；动画时间步长为 0.02 秒，总长 0.90 秒，未重绘或放大画面。

- 4K 日志（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon/native-4k.log`）
- 720p 日志（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon/native-720p.log`）
- 4 项共享回归日志（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon/shared-regressions.log`）（逐项运行 `tests/run_regression_suite.py --pattern <runner> --fail-on-output-error --lifecycle-correctness`）
- 4K 出手（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon/4k/East_013.png`）
- 4K 贯穿（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon/4k/South_024.png`）
- 4K 高差与前景树木（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon/4k/large_height_025.png`）
- 4K 屏障截断（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon/4k/barrier_025.png`）

当前证据是受控场景中的生产渲染和正式命令/owner 回归；没有执行自然游玩 E2E、完整成长流程、全量回归或 BattleSim。动画专项通过不等于技能强度与培养速度已校准。
