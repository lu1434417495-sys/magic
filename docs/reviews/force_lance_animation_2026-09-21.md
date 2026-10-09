# 力场矛动画验收记录

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

2026-09-21。动画已接入正式命令、公共动作队列和制作预览。生产技能条目对比 HEAD，仅增加 `animation_profile_id: force_lance`；数值、等级收益、消耗和熟练度保持原样。

蓝紫色半透明长矛由四向法师动作发射，同一矛体连续经过真实接触；每段命中停顿、生命与护盾变化同步。落空停止；友方前安静解体；屏障边界碎散。冻结事实保留实际执行段和终点，不由播放器查找目标或重算战斗。

## 已执行检查

| 检查 | 结果 |
| --- | --- |
| `dotnet build magic.csproj --no-restore --nologo` | 退出 0，0 警告 / 0 错误 |
| `run_mage_force_lance_regression.cs` | PASS，退出 0，lifecycle failures=0 |
| `run_force_lance_presentation_regression.cs` headless | PASS，退出 0，lifecycle failures=0 |
| `run_battle_animation_preview_regression.cs` | PASS，退出 0，lifecycle failures=0 |
| 最终 1280×720 原生场景 | PASS，退出 0，lifecycle failures=0 |

命令场景覆盖四向三目标、第二段落空停止、护盾吸收、逐段暴击、首目标击倒后继续、友方截停、屏障截停、续行范围终点、近距 / 远距 / 一格高差及接触前后取消。逐段断言 HP，不重复扣血、扣法力或推进 TU；结束检查临时节点清理与正式终态。制作样例另验证零接触中断、向前 / 向后定位，以及未触及目标保持原 HP。

## 原生画面与证据

已检查四方向的起手、飞行、逐次接触与收势关键帧，以及落空后后排不受伤的画面。首轮加色使矛体过白，最终矛体使用普通透明混合，接触闪光保留加色。证据来自正式 world / panel / board 和实际命令的受控场景，非自然玩家旅程。

- 四方向正常速度 GIF（历史文件：`docs/reviews/evidence/2026-09-21-force-lance/final/force_lance_native.gif`）
- 1280×720 / 60 fps MP4（历史文件：`docs/reviews/evidence/2026-09-21-force-lance/final/force_lance_native.mp4`）
- 贯穿关键帧（历史文件：`docs/reviews/evidence/2026-09-21-force-lance/final/East_038.png`）
- 第二段落空（历史文件：`docs/reviews/evidence/2026-09-21-force-lance/final/miss_second_East_contact_2.png`）
- 专项日志（历史文件：`docs/reviews/evidence/2026-09-21-force-lance/focused.log`）、预览日志（历史文件：`docs/reviews/evidence/2026-09-21-force-lance/preview.log`）、最终原生日志（历史文件：`docs/reviews/evidence/2026-09-21-force-lance/native-final.log`）

四向原始帧按 60 fps 推进，合成视频在方向切换处加入短暂静止；GIF 降采样至 20 fps / 960×540，未改变动作速度。未运行全量常规回归、自然 E2E 或 4K 验证。零接触中断只验证制作样例，未建立正式反应击倒施术者的命令场景。本记录不代替用户的主观美术验收。

实现读集：[力场矛动画](../design/ui/force_lance_presentation.md)。
