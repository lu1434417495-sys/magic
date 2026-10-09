# 女妖哀嚎实现与视觉验收

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

本轮授权：将已确认的 360° 方案落实，制作正式动画，女妖悬浮在施法者上方。共享工作区的其他修改保留，未提交 Git。

## 实现结果

- 0–7 级数值、范围、同次意志豁免附带恐惧、禁止反击、熟练度曲线及说明已写入生产 JSON；详见[当前实现](../design/battle/skills/mage_banshee_wail.md)。
- 新增通用 `radial_wave` 表现模板和 `banshee_wail` 命名预设。1.35 秒内完成四向施法、头顶女妖显形、仰头哀嚎、三道魂波、一次同步受击及向上消散。动画不推进 TU，不二次扣费或造成伤害。
- 女妖透明素材由内置 image_gen 生成，保留 RGBA 原图 1098×1433。五个音效由仓库生成器合成。完整提示词及素材来源记录在[素材说明](../../assets/main/battle/effects/banshee_wail/README.md)。
- 状态预览正确描述恐惧与不能反击，AI 通过通用效果字段估计豁免失败分支的新增控制价值，已有较长同名状态不重复计分。真实命中后的肩侧魂丝由 detached 状态投影。

## 已执行验证

| 检查 | 结果 |
|---|---|
| `dotnet build magic.csproj --no-restore` | exit 0，0 警告、0 错误 |
| `run_mage_banshee_wail_regression.cs` | PASS，exit 0；所有等级、成功/失败豁免、死亡/魔法免疫/护盾、反击锁、AP 保留、四向范围、只读预览、AI 决策内刷新与熟练度 |
| `run_battle_animation_preview_regression.cs` | PASS，exit 0；含女妖正式播放器、结果切换、前后定位清理，及既有模板回归 |
| `run_mage_absolute_zero_regression.cs` | PASS，exit 0；验证共享存活门禁、预览与 AI 控制路径没有破坏已有冰封技能 |
| `run_content_json_schema_export.cs --check --domain=skills` | OK，exit 0；严格字段/枚举导出与跟踪 schema 一致 |
| `run_banshee_wail_presentation_regression.cs` 初轮完整原生 | PASS，exit 0；18 个场景，4 朝向和两种原生分辨率，含空放、豁免、护盾、免疫、击倒、大体型/高差、屏障、施法失败、取消及大 delta |
| 调整尺寸/悬浮位置后的原生复查 | PASS，exit 0；4 朝向 720p 与 4K 普通/高差场景，91 张原生帧图 |
| 高台相机高度修正后的最终 4K 复查 | PASS，exit 0；普通/高台两场景，女妖完整避开顶部行动条 |

三个专项回归均使用 `--fail-on-output-error --lifecycle-correctness`，关闭报告 `failures=0 / legacy_debt=0`。运行日志保留在本地 `.tmp/banshee-mechanics.log`、`.tmp/banshee-preview.log`、`.tmp/banshee-shared-control.log`。

首轮截图发现女妖位置过高、顶部与行动条重叠，已改用真实血条顶部定位并缩小本体。高台取景进一步按施法者当前地形高度对齐。验收查看起手、显形、释放、命中、恢复与完成帧，确认施法者脚锚不动、女妖位于其上方，飘字位于实际血条之上。

## 画面

来自生产 world-map 命令和正式棋盘播放器的确定性战斗夹具，不是 HTML 示意；未声称完整自然游玩流程。GIF 使用原生 1280×720 帧、约 40fps，结尾额外停留 0.65 秒以便循环观看；GIF 不包含音轨。

女妖哀嚎实际播放（历史媒体文件：`docs/reviews/evidence/2026-09-21-banshee-wail/final/banshee-wail-realtime.gif`）

4K 高台命中原图（历史文件：`docs/reviews/evidence/2026-09-21-banshee-wail/final/large_height_West_3840_impact.png`）

本轮没有执行完整回归套件、远端 CI、战斗模拟或实战平衡验证。上述机制与原生表现证据不替代这些边界。
