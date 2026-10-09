# 球形闪电、炫尘术与暴雪迷界验收

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

2026-10-01。本批完成 `mage_ball_lightning`、`mage_glitter_dust`、`mage_whiteout` 三项生产技能规范化及独立战斗动画，接入正式命令、棋盘和制作预览。最终生产内容、C#、shader 与测试的文件摘要见 验收清单（历史文件：`docs/reviews/evidence/2026-10-01-ball-whiteout-glitter/acceptance-manifest.json`）。

## 已落地内容

三项保留原有伤害骰、射程、范围、AP/MP 成本、冷却、等级上限和晋升成长。规范化明确单地格范围中心、敌方效果、直接效果结算、逐目标伤害练习，修正基础与 0–7 级说明。没有根据旧文案新增持续召唤、禁止反击、致盲或揭示隐身机制。

熟练度采用现有 `damage_dealt / per_target_rank / base 1` 模式，曲线为 60/100/150/210/280/380/500；从 0 到普通 5 级累计 800，到晋升 7 级累计 1680。练习读取真实伤害和护盾结果，动画粒子、友军和状态刷新不重复发奖。完整规则与成长边界见 [当前实现](../design/battle/skills/ball_whiteout_glitter_normalization.md)。

| 技能 | 画面与光线 | 正常速度录像 | 动图 | 关键帧 |
| --- | --- | --- | --- | --- |
| 球形闪电 | 蓝白电浆核心、紫色旋流、分叉电弧；体积明暗、边缘发光与地面反光 | MP4（历史文件：`docs/reviews/evidence/2026-10-01-ball-whiteout-glitter/ball-normal.mp4`） | GIF（历史文件：`docs/reviews/evidence/2026-10-01-ball-whiteout-glitter/ball-normal.gif`） | 时序图（历史文件：`docs/reviews/evidence/2026-10-01-ball-whiteout-glitter/ball-timing-sheet.png`） |
| 炫尘术 | 紫金青绿矿晶粉尘与纹理薄雾；切面高光、方向阴影与细碎闪点 | MP4（历史文件：`docs/reviews/evidence/2026-10-01-ball-whiteout-glitter/glitter-normal.mp4`） | GIF（历史文件：`docs/reviews/evidence/2026-10-01-ball-whiteout-glitter/glitter-normal.gif`） | 时序图（历史文件：`docs/reviews/evidence/2026-10-01-ball-whiteout-glitter/glitter-timing-sheet.png`） |
| 暴雪迷界 | 青蓝低空雪雾、银白远近雪粒与斜向风卷；体积自阴影、冷光与地面反射 | MP4（历史文件：`docs/reviews/evidence/2026-10-01-ball-whiteout-glitter/whiteout-normal.mp4`） | GIF（历史文件：`docs/reviews/evidence/2026-10-01-ball-whiteout-glitter/whiteout-normal.gif`） | 时序图（历史文件：`docs/reviews/evidence/2026-10-01-ball-whiteout-glitter/whiteout-timing-sheet.png`） |

效果轮廓由材质密度、涡流与粒子形成。程序绘制的载体承担裁剪，不显示白矩形或简单几何占位。人物施法动作、出发锚点、接触飘字、血条与恢复均随正式播放器时间推进。暴雪和炫尘使用透光的低空雾层，人物身体与状态文字保持可读。

## 执行验证

| 检查 | 实际结果与退出状态 | 日志 |
| --- | --- | --- |
| `dotnet build magic.csproj --no-restore -v minimal` | exit 0；0 警告、0 错误 | build（历史文件：`docs/reviews/evidence/2026-10-01-ball-whiteout-glitter/build.log`） |
| skills schema 正式导出 | exit 0；已生成当前严格词汇 | export（历史文件：`docs/reviews/evidence/2026-10-01-ball-whiteout-glitter/schema-export.log`） |
| 三技能规范化回归 | 1 passed / 0 failed；exit 0 | normalization（历史文件：`docs/reviews/evidence/2026-10-01-ball-whiteout-glitter/normalization.log`） |
| 生产技能目录导入 | 705 项；1 passed / 0 failed；exit 0 | round-trip（历史文件：`docs/reviews/evidence/2026-10-01-ball-whiteout-glitter/round-trip.log`） |
| schema 合同与生成漂移回归 | 1 passed / 0 failed；exit 0 | schema-contract（历史文件：`docs/reviews/evidence/2026-10-01-ball-whiteout-glitter/schema-contract.log`） |
| 聚焦三技能制作预览 | 18 个结果组合及前后定位/完成清理；1 passed / 0 failed；exit 0 | preview（历史文件：`docs/reviews/evidence/2026-10-01-ball-whiteout-glitter/preview.log`） |
| 球形闪电受控原生棋盘 | 16 场景 PASS；exit 0 | ball-native（历史文件：`docs/reviews/evidence/2026-10-01-ball-whiteout-glitter/ball-native.log`） |
| 暴雪迷界受控原生棋盘 | 16 场景 PASS；exit 0 | whiteout-native（历史文件：`docs/reviews/evidence/2026-10-01-ball-whiteout-glitter/whiteout-native.log`） |
| 炫尘术受控原生棋盘 | 17 场景 PASS；exit 0 | glitter-native（历史文件：`docs/reviews/evidence/2026-10-01-ball-whiteout-glitter/glitter-native.log`） |

四项聚焦回归通过外层 runner 的 `--fail-on-output-error --lifecycle-correctness` 检查。原生运行额外扫描 `ERROR`、`SCRIPT ERROR`、`SHADER ERROR` 和 `FATAL`；三份最终日志均无此类错误。所有上述 Godot 回归均正常完成，生命周期 `effective=0 / failures=0 / legacy_debt=0`。

49 个原生场景覆盖四向、0 级、近远距离、高差、伤害及状态豁免、护盾、击倒、屏障、施放失败、接触前后取消和长帧；炫尘额外覆盖幻术免疫。正常及低等级场景有范围内友军，检查其不受伤害和附加状态。动画消费正式命令的冻结事实，只应用一次接触，不重复扣成本、推进 TU 或重掷伤害。

首次原生检查发现并修复了球形闪电 helper 写入 `COLOR`、炫尘循环变量遮蔽内建 `step()` 的 shader 编译错误，以及暴雪 C# 与 shader 的 uniform 名称错位。修复后完整重跑对应原生场景并重录；失败轮次保留在 `.tmp/colored-trio-20261001/*-before-*.log`，未用于本页媒体。

## 媒体与证据边界

原生环境为 Godot 4.6.2 Mono、Vulkan Forward+，1280×720。场景通过生产 JSON → 正式战斗命令 → presentation delta → 正式棋盘播放器渲染，使用隔离测试存档。画面逐帧来自该渲染路径，并检查蓄势、飞行/风卷、接触、恢复与最终清理。

| 录像 | 原生帧数 | 播放器步长 | MP4 | GIF |
| --- | --- | --- | --- | --- |
| 球形闪电 | 66 | 0.025 秒 | 40 fps，1.65 秒 | 20 fps，1.65 秒 |
| 炫尘术 | 68 | 0.025 秒 | 40 fps，1.70 秒 | 20 fps，1.70 秒 |
| 暴雪迷界 | 70 | 0.025 秒 | 40 fps，1.75 秒 | 20 fps，1.75 秒 |

MP4 已由 FFmpeg 完整解码检查，GIF 已读取全部帧并核对播放时长；没有慢放。GIF 缩至 960×540，MP4 保留原生 1280×720。尺寸、帧数和实际文件路径见 媒体元数据（历史文件：`docs/reviews/evidence/2026-10-01-ball-whiteout-glitter/media-report.json`）。关键帧目录同时保留正常四向、近远距离和高差接触画面。

这是受控的正式渲染路径验收。未执行自然玩家旅程、完整回归套件、4K、数值模拟或性能基准。

## 共享工作区

按用户授权协调三个并行聊天，由当前聊天统一整合与构建/原生运行；其他聊天执行只读画面复核。本批三项生产技能之外的并行草稿可恢复地保存在 `.tmp/skill_trio_20261001/deferred/`，未启用其不完整接线，未删除其他工作区改动。
