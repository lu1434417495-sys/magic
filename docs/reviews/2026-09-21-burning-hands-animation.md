# 焚掌喷流动画制作与验收

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

这是首轮实现的历史记录。用户随后指出火焰不够清楚，最新表现与验证见 [火焰辨识度重做](2026-09-21-burning-hands-flame-polish.md)。下方旧录像保留用于对比，不代表最终纹理版。

2026-09-21。用户单独授权动画制作；`mage_burning_hands` 已接入正式战斗和动画预览器。四方向包含双掌蓄热、前推喷焰、接触反馈和收势，另接入聚热、喷流、接触、屏障、消散五类音效。

技能与制作前工作树快照逐字段比较，只有 `combat_profile.ground_presentation_style = flame_cone` 和 `animation_profile_id = burning_hands` 两处新增。原有费用、冷却、伤害、范围、目标筛选、熟练度及说明未改。[玩法与培养方案](../proposals/battle/skills/mage_burning_hands_optimization.md) 仍待确认。

## 实现

- [实现说明](../design/ui/burning_hands_presentation.md)：复用已提交的地面表现事实，`BattleFlameConePresentationPlayer` 在统一接触边界投影结果，`BattleFlameConeEffect` 按真实允许格、高度和屏障交点绘制；不在播放时重新结算战斗。
- [人物图集与完整生成提示](../../assets/main/battle/units/player/mage_flame_cast/generation.md)：使用内置 `image_gen` 生成透明双掌动作；前、后各三个姿态，水平镜像覆盖四方向。手部与脚部锚点按原图像素校准。
- [音效生成脚本](../../tools/assets/generate_burning_hands_audio.py)：固定随机种子，五个单声道 PCM16 WAV；通过引擎资产目录注册并借用。
- 接入样式枚举、导入校验、事实捕获资格、动画模板、预设及预览器。配置导出的样式可选值同步包含 `frost_cone` 与 `flame_cone`，保留并行寒冰锥工作的已有枚举项。

原生检查纠正了初版设计对友伤的误判：当前生产默认筛选 `enemy`，友军站在焰面内仍不受伤或附加燃烧。另保留现有规则：火焰伤害免疫不等于燃烧状态免疫，失败豁免仍可能附加燃烧；动画按真实事实显示该组合。

## 执行证据

| 检查 | 结果 | 证据 |
|---|---|---|
| `dotnet build magic.csproj --no-restore` | exit 0，0 警告、0 错误 | 最终构建（历史文件：`docs/reviews/evidence/2026-09-21-burning-hands/build-final.log`） |
| 正式命令原生表现回归 | 20 个场景 PASS，exit 0，生命周期 failures=0、legacy_debt=0 | 终端结果记录（历史文件：`docs/reviews/evidence/2026-09-21-burning-hands/native-final-result.txt`） |
| 原有焚掌玩法回归 | 1/1 PASS，exit 0，生命周期正常 | 日志（历史文件：`docs/reviews/evidence/2026-09-21-burning-hands/gameplay-regression.log`） |
| 动画预览回归 | 1/1 PASS，exit 0，生命周期正常 | 日志（历史文件：`docs/reviews/evidence/2026-09-21-burning-hands/preview-regression.log`） |
| 技能 JSON Schema 导出与一致性检查 | 导出 exit 0；检查 OK、exit 0 | 导出（历史文件：`docs/reviews/evidence/2026-09-21-burning-hands/schema-export.log`）、检查（历史文件：`docs/reviews/evidence/2026-09-21-burning-hands/schema-check.log`） |

原生 20 场景包括满级四方向，以及 0/5/7 级、豁免成功与失败、友军排除、护盾、伤害免疫、空地、局部/完全屏障、高差与大体型、击杀、接触前后取消及大帧间隔。断言覆盖有效格、目标去重、费用与冷却、接触前后状态、单次接触、暂停 TU 和资源清理。原生场景与回归使用最终播放器；随后只补充了配置导出枚举元数据并重新构建，没有修改播放代码。

预览回归 40.96 秒，超过脚本的 30 秒提示阈值而标记 `SLOW`，最终成功退出；这不是超时或失败。全量回归、数值模拟、远程 CI、自然玩家旅程和 4K 均不属于此次执行证据。

复现命令（均从仓库根目录执行，构建/Godot 串行）：

```powershell
dotnet build magic.csproj --no-restore
$env:MAGIC_BURNING_HANDS_CAPTURE_DIR = 'E:/game/magic/docs/reviews/evidence/2026-09-21-burning-hands/native-final'
$env:MAGIC_BURNING_HANDS_CAPTURE_ONLY = ''
$env:MAGIC_BURNING_HANDS_RECORD_FRAMES = '1'
godot --path . --script tests/world_map/runtime/run_burning_hands_presentation_regression.cs
python tests/run_regression_suite.py --pattern run_mage_burning_hands_regression.cs --fail-on-output-error --lifecycle-correctness --log-file docs/reviews/evidence/2026-09-21-burning-hands/gameplay-regression.log
python tests/run_regression_suite.py --pattern run_battle_animation_preview_regression.cs --fail-on-output-error --lifecycle-correctness --log-file docs/reviews/evidence/2026-09-21-burning-hands/preview-regression.log
godot --headless --path . --script scripts/tools/run_content_json_schema_export.cs -- --check --domain=skills
```

## 原生画面

MP4（历史文件：`docs/reviews/evidence/2026-09-21-burning-hands/burning_hands_native.mp4`） 为 1280×720、40fps、208 帧、5.20 秒。每方向动作保留一秒原速，首尾各停留 0.15 秒便于观察。输入为正式世界地图战斗渲染路径的四方向各 40 张原生帧，另保存 89 张关键状态截图；不是动画预览器或示意图。

GIF 缩至 960×540，合并重复画面后为 161 帧，累计 5200ms。MP4 与 GIF 均无音轨，不能用于评价音效听感；游戏内已接入五类音效。

四方向原生动画（历史媒体文件：`docs/reviews/evidence/2026-09-21-burning-hands/burning_hands_native.gif`）

制作分工：Sol 负责人物姿态与播放器/特效，Terra 负责正式命令专项，Luna 负责确定性音效与证据转码；协调者集成共享配置、审查差异并执行最终串行验证。无提交或暂存操作，保留工作树内其他任务的改动。
