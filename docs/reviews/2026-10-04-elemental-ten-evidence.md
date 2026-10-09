# 十项技能规范化与独立动画验收

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

2026-10-04，当前共享工作区。十项已接入生产 JSON、严格导入、冻结表现事实、正式独立播放器和制作预览。每项具有自己的 Player、Effect、shader 与节奏参数；公共资源管理不统一替换它们的视觉编排。

本页原曾提供十段动画总览（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/gallery.html`）。当前机制与接线见 [规范化说明](../design/battle/skills/elemental_ten_normalization.md)。

## 动画与关键帧

| 技能 | 独立表现 | 正常速度录像 | 阶段检查 |
| --- | --- | --- | --- |
| 炽柱爆发 | 竖直橙红火柱、亮核、上扬余烬 | MP4（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/inferno_pillar.mp4`） / GIF（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/inferno_pillar.gif`） | 关键帧（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/phase-sheets/inferno_pillar.jpg`） |
| 泥潮术 | 随施法方向翻滚的贴地泥浪、湿面与土粒 | MP4（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/mud_wave.mp4`） / GIF（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/mud_wave.gif`） | 关键帧（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/phase-sheets/mud_wave.jpg`） |
| 凤焰弧 | 开放焰羽弧、金红亮缘与脱落羽片 | MP4（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/phoenix_arc.mp4`） / GIF（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/phoenix_arc.gif`） | 关键帧（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/phase-sheets/phoenix_arc.jpg`） |
| 等离子光束 | 蓝白连续电浆、螺旋约束与电丝 | MP4（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/plasma_beam.mp4`） / GIF（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/plasma_beam.gif`） | 关键帧（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/phase-sheets/plasma_beam.jpg`） |
| 岩刺术 | 青灰岩面错峰升起、琥珀裂缝与尘土 | MP4（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/stone_spike.mp4`） / GIF（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/stone_spike.gif`） | 关键帧（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/phase-sheets/stone_spike.jpg`） |
| 惊雷贯枪 | 短促紫蓝雷枪、尖锐分叉放电 | MP4（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/thunder_lance.mp4`） / GIF（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/thunder_lance.gif`） | 关键帧（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/phase-sheets/thunder_lance.jpg`） |
| 虚蚀尖刺 | 黑紫裂隙、内收碎屑与虚蚀尖刺 | MP4（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/void_spike.mp4`） / GIF（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/void_spike.gif`） | 关键帧（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/phase-sheets/void_spike.jpg`） |
| 灰烬雷 | 炭火鼓胀、当场爆燃、上扬火星和烟 | MP4（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/ember_mine.mp4`） / GIF（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/ember_mine.gif`） | 关键帧（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/phase-sheets/ember_mine.jpg`） |
| 符印陷阱 | 金色符印编织、合拢破裂与碎金 | MP4（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/runic_trap.mp4`） / GIF（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/runic_trap.gif`） | 关键帧（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/phase-sheets/runic_trap.jpg`） |
| 蚀法孢子 | 青绿透明孢膜、浮动孢囊与散孢 | MP4（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/mana_leech.mp4`） / GIF（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/mana_leech.gif`） | 关键帧（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/phase-sheets/mana_leech.jpg`） |

录像来自 Godot 4.6.2 Mono / Vulkan Forward+ 的生产棋盘，原始画面 1280×720，每帧固定推进 0.025 秒，MP4 按 40 FPS 编码，GIF 按 20 FPS 编码且保持正常速度。录像无音轨；不是性能测量。十段 MP4 均经过完整解码检查。帧数与时长见 媒体元数据（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/media-report.json`）。关键帧仅缩放、排版原生截图，没有合成动画内容。

已逐项查看蓄势、释放、接触、恢复、晚恢复及完成帧，并抽查方向、高低地形与距离截图。全部四向及近/远/高差图片在 `native/<技能名>/`。记录包含人物、血条、伤害文字、地形高度及特效，方便判断遮挡和尺度。

## 规范化边界

对任务开始时的五个 JSON 基线进行结构比较，仅选中十项变化。伤害、费用、冷却、射程、效果定义、等级覆盖、熟练度和属性成长均保留。变化限于描述、逐级说明及六个目标/表现绑定字段，详见 字段差异（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/content-diff.json`）。

说明明确区分伤害豁免与独立状态豁免，并按实际等级显示范围和解锁效果。灰烬雷、符印陷阱仍然立即结算；蚀法孢子不产生独立召唤单位或法力吸取。没有根据技能名称添加未经定义的效果，没有新增存档字段或兼容分支。

## 已执行验证

| 检查 | 结果 | 证据 |
| --- | --- | --- |
| `dotnet build magic.csproj` | 退出 0；0 警告、0 错误 | build.log（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/build.log`） |
| 十项规范化回归 | PASS；退出 0；生命周期失败 0 | normalization.log（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/normalization.log`） |
| 生产技能目录导入往返 | PASS；退出 0 | directory-import.log（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/directory-import.log`） |
| Canonical schema | PASS；退出 0 | canonical-schema.log（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/canonical-schema.log`） |
| Skills schema 实际导出、导出器回归 | 成功 / PASS；退出 0 | 导出（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/schema-export.log`） / 回归（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/schema-export-regression.log`） |
| 原生正式命令 → 冻结事实 → 生产棋盘 | **170 / 170 完成，PASS，退出 0**；277.24 秒；生命周期失败 0 | native.log（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/native.log`） |
| 制作预览专项 | **10 技能 × 6 结果分支，PASS，退出 0**；33.83 秒；生命周期失败 0 | editor-preview.log（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/editor-preview.log`） |
| 媒体生成及 MP4 解码 | 10 对 MP4/GIF 成功；退出 0 | media-report.json（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/media-report.json`） |

原生每技能 17 项：东、西、北、南；0 级、3 级；近距、最大射程、高差；豁免、护盾、击倒、屏障；施法打断、接触前取消、接触后取消、长帧。断言覆盖实际合法格、方向、敌我过滤、一次扣费和接触投影、无额外地形/伤害、时间冻结、终态与资源清理。

预览专项为 headless 检查，使用实际制作场景和正式播放器，检查十个不同 Player 类型、各自 shader 资源路径、六种结果、正反定位、重建后 owner/scope/lease 不增长。原生渲染证据来自上表 170 个场景，二者不混为一项。

最终原生与预览日志均没有 `ERROR:`、shader/script 错误或失败断言。早期验证曾发现 UV、零面积多边形和上扬方向问题，已修正后重新编译并完成上述最终验证；`early-initial-failed.log` 保留失败历史，`early/` 不作为最终媒体来源。

本次没有运行完整常规测试套件、自然玩家入口 E2E、4K 验收、平衡模拟或性能基准。已有受控场景通过不代表这些未执行项目通过。

## 当前复核入口与历史来源

旧 `run_checks.py`、媒体编码和阶段图脚本是本批制作时的一次性历史脚本，已经外置。当前代码从项目根目录串行使用正式 runner 复核：

```powershell
dotnet build magic.csproj
python tests/run_regression_suite.py --pattern run_elemental_ten_normalization_regression --stop-on-failure
python tests/run_regression_suite.py --pattern run_skill_json_directory_round_trip_regression --stop-on-failure
python tests/run_regression_suite.py --pattern run_skill_canonical_json_schema_regression --stop-on-failure
python tests/run_regression_suite.py --pattern run_content_json_schema_export_regression --stop-on-failure
python tests/run_regression_suite.py --pattern run_battle_animation_preview_regression --stop-on-failure
python tests/run_regression_suite.py --pattern run_elemental_ten_presentation_regression --stop-on-failure
```

这些 runner 不会重建历史录像、阶段图或 170 场景批次；新的原生视觉验收须按当前动画制作流程将捕获写到仓库外。`integrate.py`、`prepare_validation.py`、`normalize_descriptions.py` 也是本次制作的一次性历史记录，不是回归入口，不应重复执行。

source-manifest.json（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten/source-manifest.json`） 记录最终相关源文件 SHA256；这些文件处于共享脏工作区，哈希描述当前文件，不声称整个 Git 差异都属于本次工作。没有执行提交或暂存。

