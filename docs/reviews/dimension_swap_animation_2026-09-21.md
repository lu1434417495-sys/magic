# 移形换位动画验收

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

日期：2026-09-21。用户要求制作 `mage_dimension_swap` 动画，已接入正式 `position_swap` 效果和公共表现队列。玩法配置、数值、豁免和原子换位规则未改。

## 已实现

- 施法者四向抬杖、青蓝/紫色双端符环、双方同步晶格消隐、同拍落位与双端重构，约 1.02 秒。
- 敌方普通豁免成功与魔法免疫分别显示“抵抗”“免疫”，双方留在原位。
- 只消费双方冻结的起止快照；脚点、高度和抵达特效深度来自各自的真实落点。
- 完成、长帧跳过、取消和棋盘重建恢复双方姿态、材质、血条、显隐并同步正式终态。

当前所有权及代码入口见 [移形换位动画](../design/ui/dimension_swap_presentation.md)。实现与场景回归分别委派给 Sol high、Terra medium，Luna medium 整理验证入口并制作证据编码脚本；协调者负责事实捕获、集成、审阅与实际验证。

## 实际验证

| 检查 | 结果 |
| --- | --- |
| `dotnet build magic.csproj --no-restore -v minimal` | exit 0，0 警告、0 错误；日志（历史文件：`docs/reviews/evidence/2026-09-21-dimension-swap/build.log`） |
| `run_mage_dimension_swap_regression.cs`，严格生命周期回归包装 | PASS，exit 0；玩法、预览、费用、熟练度、AI、合法性及成功/免疫事实 |
| `run_dimension_swap_presentation_regression.cs`，原生 Vulkan / Forward+ | PASS，exit 0；shutdown failures=0、legacy_debt=0；日志（历史文件：`docs/reviews/evidence/2026-09-21-dimension-swap/native.log`） |
| 原生图像 | 101 张：95 张 1280×720、6 张 3840×2160；含 75 张连续 60fps 采样帧 |
| 证据编码与差异空白检查 | exit 0 |

场景覆盖 mage 与 shield_warrior、四个方向、2/3/4 格距离、高度 3/4/6/7、友方换位、固定测试骰点的敌方换位和普通抵抗、魔法免疫、同步全隐/落位、播放期间命令门控/TU 冻结、长帧完成及五阶段取消（含落位时棋盘重建）。使用真实技能命令与正式棋盘播放器；不是自然玩家旅程或完整应用 E2E。未运行全量常规回归。

首轮批量日志 regressions.log（历史文件：`docs/reviews/evidence/2026-09-21-dimension-swap/regressions.log`） 保留一次已修复的夹具失败：可选 `StringName faction` 默认 null，导致目标 faction 未初始化，命令日志抛空引用。修复为明确默认友方后重新编译，整个表现 runner 在原生模式完整通过。该历史批量日志本身不是 2/2 PASS 的最终证据。

## 原生证据

- 原速动图（历史文件：`docs/reviews/evidence/2026-09-21-dimension-swap/dimension-swap-realtime.gif`）：从原生 60fps 序列采样为 30fps，GIF 使用 30/40ms 累计时间量化，另有首尾 0.5/0.7 秒展示停顿。
- 0.5 倍慢放（历史文件：`docs/reviews/evidence/2026-09-21-dimension-swap/dimension-swap-slow.gif`）与六阶段关键帧（历史文件：`docs/reviews/evidence/2026-09-21-dimension-swap/keyframes.png`）。
- 普通抵抗（历史文件：`docs/reviews/evidence/2026-09-21-dimension-swap/native/enemy_resisted_060.png`）、魔法免疫（历史文件：`docs/reviews/evidence/2026-09-21-dimension-swap/native/enemy_immune_060.png`）、原生 4K 高台落位（历史文件：`docs/reviews/evidence/2026-09-21-dimension-swap/native/East_4_7_045.png`）。

主序列刻意保留一个低一层的落点，用于观察真实地形遮挡；低位角色脚下的部分符环会被前景地块遮住。高台样例则显示完整双端余光。GIF 不含音轨，正式播放器使用既有闪现聚能、离开、抵达和消散音效。
