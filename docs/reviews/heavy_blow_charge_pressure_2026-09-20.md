# 蓄力格子分阶段变色

日期：2026-09-20。用户要求蓄力超过一定时间后格子变色，以突出压迫感。本次只改现有蓄力指示的显示规则。

后续已按用户要求改为竖向无间隙排列，并按比例反馈调整为宽扁叠层，当前结果见末尾“宽扁比例修正”。前面的横向及细长竖向截图保留为历史证据。

## 当前表现

| 已完成准备量 | 已填格子 | 额外表现 |
| --- | --- | --- |
| 少于 15 TU | 橙金色 | 保持原有清晰填格 |
| 达到 15 TU，少于 30 TU | 全部已填格转橙红 | 边框同步偏暖 |
| 达到 30 TU | 全部已填格转深红 | 1.2 秒周期的轻微亮度与外缘光脉动 |

空格始终保持暗底。阈值消费总准备量减剩余准备量，不按所选档位、总量百分比或墙钟提前变色。减速按实际准备量到达阈值；静滞保持颜色阶段并停止脉动。每 5 TU 填一格、满格后释放的规则和现有攻击结算链保持原状。

## 变更与接线

- `scripts/ui/BattleWindupChargeCells.cs`：纯显示的 typed 颜色阶段、配色和局部脉动。
- `scripts/ui/BattleWindupIndicator.cs`：既有持续刷新调用格子动画，无新增独立 `_Process`。
- `tests/world_map/runtime/run_heavy_blow_presentation_regression.cs`：在已有真实时间线流程验证 10 / 15 / 25 / 30 TU 阶段、长蓄力不提前变红、缓慢 / 静滞不按帧数变色。
- `docs/design/ui/battle_map_presentation.md`：同步当前实现说明。

未新增或改接 Godot 信号，不需要编辑器节点绑定、资源配置或存档改动。编辑器复核可用下方原生入口观察同一次长蓄力第 2 / 3 / 6 格时的颜色，再观察满格释放。

## 本次验证

- `dotnet build magic.csproj --nologo -t:Rebuild`：成功，0 警告 / 0 错误，18.99 秒；日志 `.tmp/heavy_blow_animation/pressure-2026-09-20-build.log`。
- 既有完整重击场景专项：`--fail-on-output-error --lifecycle-correctness`，PASS / DONE，40.93 秒，1 通过 / 0 失败，lifecycle effective=0、failures=0、legacy_debt=0；日志 `pressure-2026-09-20-regression.log`。超过 30 秒慢测试阈值但没有超时。
- 原生 1280×720 Windowed：tier5 分支 PASS，进程 exit=0，lifecycle effective=0、failures=0；日志 `pressure-720.log`。已直接检查 10 / 15 / 30 TU 原生截图，三段色相清楚、格数正确、血条无重叠。
- 原生 3840×2160 Fullscreen：同一 tier5 分支 PASS，进程 exit=0，lifecycle effective=0、failures=0；日志 `pressure-4k.log`。已直接检查 30 TU 深红阶段，格子布局与填色正常。
- 本次三份运行日志均无 ERROR / SCRIPT ERROR / FATAL / leaked / shutdown-failure 匹配；范围内 `git diff --check` 通过。

截图来自真实 Godot 受控战斗，不是设计示意图：

- [10 TU 橙金](E:/game/magic/.tmp/heavy_blow_animation/pressure-720/tier5_North_1280x720_tier5_charge_2.png)
- [15 TU 橙红](E:/game/magic/.tmp/heavy_blow_animation/pressure-720/tier5_North_1280x720_tier5_charge_3.png)
- [30 TU 深红](E:/game/magic/.tmp/heavy_blow_animation/pressure-720/tier5_North_1280x720_tier5_charge_6.png)
- [4K 深红阶段](E:/game/magic/.tmp/heavy_blow_animation/pressure-4k/tier5_North_3840x2160_tier5_charge_6.png)

复现命令：

```text
dotnet build magic.csproj --nologo -t:Rebuild
python tests/run_regression_suite.py --pattern run_heavy_blow_presentation_regression.cs --jobs 1 --fail-on-output-error --lifecycle-correctness --verbose --log-file .tmp/heavy_blow_animation/pressure-2026-09-20-regression.log
godot --path . --script res://tests/world_map/runtime/run_heavy_blow_presentation_regression.cs -- --visual --resolution=1280x720 --branch=tier5 --capture-dir=E:/game/magic/.tmp/heavy_blow_animation/pressure-720
godot --path . --script res://tests/world_map/runtime/run_heavy_blow_presentation_regression.cs -- --visual --resolution=3840x2160 --branch=tier5 --capture-dir=E:/game/magic/.tmp/heavy_blow_animation/pressure-4k
```

未跑全量常规回归、数值模拟或完整应用 E2E；当前证据只覆盖本次专项。静态截图证明色彩与布局，不代表独立的连续视频验收。共享工作区的其他改动不包含在本次结论内。

## 竖向紧贴排列

`BattleWindupChargeCells` 改成单列竖排，从下向上填色。整条只画一个外框，格子上下紧贴、没有 padding 或间隔；相邻格共享一条细分隔线。继续由 `BattleWindupIndicator` 按实际控件高度将其放在人物血条上方居中。每 5 TU 填格、15 / 30 TU 变色、深红脉动和满格释放保持原逻辑。修改只涉及该绘制文件及当前实现文档；没有新增信号或编辑器配置。

重新强制构建成功，0 警告 / 0 错误，15.52 秒，日志 `vertical-build.log`。既有完整重击专项 strict / lifecycle 检查 PASS / DONE，46.16 秒，1 通过 / 0 失败，lifecycle effective=0、failures=0、legacy_debt=0，日志 `vertical-regression.log`。没有为纯排布修改增加新的测试入口。

原生 1280×720 Windowed 的 hit / tier5（2 / 10 格）通过，进程 exit=0，lifecycle effective=0、failures=0，日志 `vertical-720.log`。直接检查十格部分填满画面，底部六格为深红、顶部四格暗色，整列与血条分离且无空隙。

原生 3840×2160 Fullscreen 的 tier5 同样 PASS，进程 exit=0，lifecycle effective=0、failures=0，日志 `vertical-4k.log`；直接检查十格竖排截图，填充方向、分隔线及血条间距正确。本轮三份运行日志无 ERROR / SCRIPT ERROR / FATAL / leaked / shutdown-failure 匹配，范围内格式检查通过。

- [720p 竖向无间隙蓄力条](E:/game/magic/.tmp/heavy_blow_animation/vertical-720/tier5_North_1280x720_tier5_charge_6.png)
- [4K 竖向无间隙蓄力条](E:/game/magic/.tmp/heavy_blow_animation/vertical-4k/tier5_North_3840x2160_tier5_charge_6.png)

复现原生画面时沿用前述命令，将捕获目录改为 `vertical-720` / `vertical-4k`；720p 使用 `--branch=hit --branch=tier5`，4K 使用 `--branch=tier5`。本次仍未执行全量回归或完整应用 E2E。

## 宽扁比例修正

用户反馈原竖排过高、过窄。当前 `BattleWindupChargeCells` 将单格从 14×14 改为 **48×5** 的局部显示尺寸，十格总高度从 140 降到 50，列宽为标准血条的一半；继续无间隙紧贴、从下向上填色，原有颜色阶段与脉动不变。空填充矩形同时钳制到有效内部区域。无需新增节点、资源、信号或编辑器操作；当前规格同步至 `docs/design/ui/battle_map_presentation.md`。

强制构建 `compact-build.log` 成功，0 警告 / 0 错误，10.73 秒。既有完整重击专项 `compact-regression.log` strict / lifecycle PASS / DONE，45.68 秒，1 通过 / 0 失败，lifecycle effective=0、failures=0、legacy_debt=0。仅调整绘制比例，没有为低影响排布新增测试入口。

原生 1280×720 Windowed 的 hit / tier5（2 / 10 格）PASS，exit=0，lifecycle effective=0、failures=0，日志 `compact-720.log`。直接检查两格半满和十格部分填满图：截图中的列宽为 60 像素、血条宽 120 像素，十格总高 62.5 像素；外观由细长竖条变为宽扁叠层，血条与格子之间仍有清楚的间距。

原生 3840×2160 Fullscreen 的 tier5 PASS，exit=0，lifecycle effective=0、failures=0，日志 `compact-4k.log`。直接检查十格部分填满图，宽度约半个血条，比例、填格方向和布局正常。三份本轮运行日志无 ERROR / SCRIPT ERROR / FATAL / leaked / shutdown-failure 匹配，范围内格式检查通过。

- [720p 十格宽扁叠层](E:/game/magic/.tmp/heavy_blow_animation/compact-720/tier5_North_1280x720_tier5_charge_6.png)
- [720p 两格半满](E:/game/magic/.tmp/heavy_blow_animation/compact-720/hit_North_1280x720_tier1_charge_1.png)
- [4K 宽扁叠层](E:/game/magic/.tmp/heavy_blow_animation/compact-4k/tier5_North_3840x2160_tier5_charge_6.png)

复现方式同上一节，将捕获目录改为 `compact-720` / `compact-4k`。未跑全量回归或完整应用 E2E。

## 蓄力观感优化（格子重画 + 人物持平姿态）

用户认为蓄力动画难看。诊断：压迫感几乎全在头顶格子上，格子却像带黑色条纹的实心盒子，纯红紧贴绿血条；人物呼吸幅度 ±0.2%，肉眼不可见；肩部压力线不足 1px，像划痕；换格、换色都是瞬间跳变。本次在不改格子规则（每 5 TU 一格、竖排无间隙、48×5、15 / 30 TU 换色）的前提下重画格子，并把压迫感交还人物本身：

- `BattleWindupChargeCells`：切角细描边、半透明深底；已填格改为本色略暗的分隔线，加圆管明暗和暖白液面线；配色改为琥珀、橙、熔炉深红。新格从底向上涨满并闪光，换阶段颜色自底向上扫，外缘为三层柔光。过渡状态以 `BattleWindupCellsMemory` 经 controller 跨 token 重建接续。
- `BattleWindupIndicator`：以脚底为轴、背离面向后仰（1.8°→3.4°）并下沉；呼吸只动纵向（峰值 0.4%），橙红阶段起加细微颤动，人物随热度略偏暖，脚边加尘屑；静滞时一起冻结。肩部短线已删除。
- `BattleHeavyBlowVisualProfile` 新增共用 `HoldPose / LeanBackSign / SqueezeScale / PoseBody`；`BattleHeavyBlowPresentationPlayer` 的起手收进持平姿态，中断和释放从屏幕上的实际姿态出发，避免先弹直再挥。原有的起手、释放、接触时长均未改。
- 测试：纵向呼吸容差改为引用 `BreathAmplitude`；新增断言：后仰绕脚底进行（脚点偏移 ≤ 0.5）、方向背离确认面向、幅度不低于 1.5°。

验证：`polish-build2.log` 构建 0 警告 / 0 错误。`polish-final-regression.log` 中重击专项 strict / lifecycle PASS / DONE，44.38 秒；`polish-movement.log` 中移动表现专项 PASS，26.54 秒；两者 lifecycle 均 effective=0、failures=0。原生 1280×720 hit / tier5 PASS，exit=0（`polish2-720.log`）；原生 3840×2160 tier5 PASS，exit=0（`polish-4k.log`）。三份原生日志无 ERROR / FATAL / leaked 匹配。已直接对比旧 `compact-720` 与新 `polish2-720` 的 holding / 第 2 / 4 / 7 / 9 格，以及 4K 第 9 格。注意：截图在 tick 当帧抓取，最新一格处于涨格 / 换色动画中途，画面比静止状态少半格属正常。

- [720p 深红阶段](E:/game/magic/.tmp/heavy_blow_animation/polish2-720/tier5_North_1280x720_tier5_charge_9.png)
- [720p 起始持平姿态](E:/game/magic/.tmp/heavy_blow_animation/polish2-720/tier5_North_1280x720_tier5_holding.png)
- [4K 深红阶段](E:/game/magic/.tmp/heavy_blow_animation/polish-4k/tier5_North_3840x2160_tier5_charge_9.png)

未跑全量回归或完整应用 E2E。呼吸、颤动、尘屑与涨格过渡是连续动效，静态截图只能证明姿态、配色和布局，节奏手感需在编辑器或游戏内实际观看确认。
