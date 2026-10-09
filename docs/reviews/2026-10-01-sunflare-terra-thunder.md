# 三技能规范化与原生动画验收

2026-10-01，本批为 `mage_sunflare_bomb`（日耀焚弹）、`mage_terra_pulse`（地脉脉冲）、`mage_thunderclap`（雷暴震响）。选取时三者尚未接通独立动画。生产规则与成长说明见 [规范化文档](../design/battle/skills/sunflare_terra_thunder_normalization.md)。

## 落地范围

修正旧文本中没有执行效果的致盲、击退和踉跄声明；明确敌方过滤、地面单坐标、直接效果结算和三个正式表现绑定。伤害、射程、半径、成本、冷却、状态强度与持续时间、晋升成长以及雷暴震响应变资格保持原值。熟练度改为实际伤害目标按阶级计奖，并采用既有范围技能曲线；到 5/7 级累计需求为 800/1680。

表现播放器消费已提交的范围、高度、屏障接触、目标结果与最终快照，只有一次正式接触。完成和取消恢复最终生命、姿态及可见性，清理临时节点、音源和材质租约。制作预览新增三项，复用正式播放器。

## 当前执行证据

所有检查使用本批最终程序集，构建与 Godot 运行串行。以下进程均完成，退出码为 0；生命周期报告 `duplicates=0 failures=0 legacy_debt=0`。

| 检查 | 结果 | 日志 |
| --- | --- | --- |
| `dotnet build magic.csproj` | PASS，0 警告、0 错误 | [build.log](../../.tmp/normalized-trio-20261001/build.log) |
| 三技能生产定义、0–7 级规则/文本、真实状态豁免、成长/熟练度 | PASS | [normalization](../../.tmp/normalized-trio-20261001/run_sunflare_terra_thunder_normalization_regression.log) |
| 技能 JSON 目录往返 | PASS | [round-trip](../../.tmp/normalized-trio-20261001/run_skill_json_directory_round_trip_regression.log) |
| 内容 JSON schema 导出回归 | PASS | [schema](../../.tmp/normalized-trio-20261001/run_content_json_schema_export_regression.log) |
| 本批制作预览及结果分支/定位清理 | PASS | [preview](../../.tmp/normalized-trio-20261001/run_battle_animation_preview_regression.log) |
| 日耀焚弹原生受控场景，16 项 | PASS | [sunflare](../../.tmp/normalized-trio-20261001/sunflare-native-final.log) |
| 地脉脉冲原生受控场景，15 项 | PASS | [terra](../../.tmp/normalized-trio-20261001/terra-native-final.log) |
| 雷暴震响原生受控场景，15 项 | PASS | [thunder](../../.tmp/normalized-trio-20261001/thunder-native.log) |

聚焦回归使用 `python tests/run_regression_suite.py --pattern <runner-name> --fail-on-output-error --lifecycle-correctness --log-file <log-path>`。预览设置 `MAGIC_ANIMATION_PREVIEW_NEW_SKILLS_ONLY=1` 和 `MAGIC_ANIMATION_PREVIEW_NORMALIZED_TRIO_ONLY=1`，只执行本批三项及六种结果分支。执行脚本为 [.tmp/run_checks.ps1](../../.tmp/normalized-trio-20261001/run_checks.ps1)。

原生入口为 `godot --path . --windowed --resolution 1280x720 --script tests/world_map/runtime/run_<skill>_presentation_regression.cs`。共 46 项：四方向、低等级、高差、豁免、护盾、击倒、屏障、中断、接触前后取消与长帧；日耀焚弹另查近/远距离和法杖发射点，自身中心两项另查空目标。场景使用正式战斗命令、事实捕获与棋盘渲染。渲染环境为 Godot 4.6.2、Vulkan Forward+、RTX 5090 D v2，分辨率 1280×720。

## 画面与正常速度演示

检查了蓄力、释放、接触、恢复及结束画面，并核对高差与遮挡。日耀焚弹使用金白热核、橙红卷焰、烟灰明暗与暖色地面光；地脉脉冲使用噪声侵蚀的矿岩、方向受光、自阴影、金裂隙与少量青绿反光；雷暴震响使用蓝紫纹理雷云、青白分叉雷丝与低矮地面反光。透明载体不会显示矩形边界，地面效果仅覆盖正式允许格。

| 技能 | 正常速度 MP4 | GIF | 动作分帧 |
| --- | --- | --- | --- |
| 日耀焚弹 | [1.825 秒](../../.tmp/normalized-trio-20261001/sunflare-normal.mp4) | [GIF](../../.tmp/normalized-trio-20261001/sunflare-normal.gif) | [分帧](../../.tmp/normalized-trio-20261001/sunflare-timing-sheet.png) |
| 地脉脉冲 | [1.725 秒](../../.tmp/normalized-trio-20261001/terra-normal.mp4) | [GIF](../../.tmp/normalized-trio-20261001/terra-normal.gif) | [分帧](../../.tmp/normalized-trio-20261001/terra-timing-sheet.png) |
| 雷暴震响 | [1.275 秒](../../.tmp/normalized-trio-20261001/thunder-normal.mp4) | [GIF](../../.tmp/normalized-trio-20261001/thunder-normal.gif) | [分帧](../../.tmp/normalized-trio-20261001/thunder-timing-sheet.png) |

逐帧来自上述原生棋盘，以 0.025 秒时间步推进，按 40 fps 重建正常时间轴。MP4 保留 1280×720；GIF 为 960×540、20 fps，未放慢动作，均为无声演示。已验证连续帧编号、尺寸、MP4 解码以及 GIF 时长，详见 [media-report.json](../../.tmp/normalized-trio-20261001/media-report.json)。

本次为聚焦回归和受控原生画面验证。未执行完整例行套件、自然玩家主流程 E2E、4K 或性能基准；画面验证不代表这些范围已通过。
