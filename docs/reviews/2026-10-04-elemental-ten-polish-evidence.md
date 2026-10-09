# 十项技能美化 · 2026-10-04

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

在上一轮十项规范化的基础上，逐项修改独立 Effect、shader 和必要的视觉播放参数。此轮没有重新选择技能，也没有以一个脚本统一替换动画；伤害、范围、资源、状态、等级与结算规则均未修改。

本页原曾提供前后同步播放对照（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten-polish/before-after.html`）和新版十段动画画廊（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten-polish/gallery.html`）。当前机制与接线见 [规范化说明](../design/battle/skills/elemental_ten_normalization.md)。

## 本轮视觉变化

| 技能 | 当前表现 | 原生关键帧 |
| --- | --- | --- |
| 炽柱爆发 | 不等高多舌火柱、窄热核、湍流、自阴影与烟尘，压低亮部过曝 | 阶段图（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten-polish/phase-sheets/inferno_pillar.jpg`） |
| 泥潮术 | 褐色厚泥峰、卷唇腔体、湿面高光和稀疏泡沫；不同地格有宽高差异 | 阶段图（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten-polish/phase-sheets/mud_wave.jpg`） |
| 凤焰弧 | 开放红金曲翼、分开的飞羽、头颈和双尾羽；去掉整圈光环 | 阶段图（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten-polish/phase-sheets/phoenix_arc.jpg`） |
| 等离子光束 | 宽蓝紫电浆、连续亮芯、双螺旋约束和分叉电丝 | 阶段图（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten-polish/phase-sheets/plasma_beam.jpg`） |
| 岩刺术 | 多峰岩簇、错落尖端、矿物纹理、破碎岩面与琥珀裂缝 | 阶段图（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten-polish/phase-sheets/stone_spike.jpg`） |
| 惊雷贯枪 | 渐尖紫蓝枪身、枪头、短促接触与长短两级放电分叉 | 阶段图（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten-polish/phase-sheets/thunder_lance.jpg`） |
| 虚蚀尖刺 | 三道高低错落的竖直裂隙，暗部逆流、破碎亮缘与向内收缩 | 阶段图（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten-polish/phase-sheets/void_spike.jpg`） |
| 灰烬雷 | 低矮橙红爆燃体、明亮底部、暗烟层、火星和弱化的炭床边界 | 阶段图（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten-polish/phase-sheets/ember_mine.jpg`） |
| 符印陷阱 | 分笔显现的悬浮金色符文，断续地面光迹、合拢与散片 | 阶段图（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten-polish/phase-sheets/runic_trap.jpg`） |
| 蚀法孢子 | 高低不同的半透青绿囊体、深色膜边、内部流光和碎孢 | 阶段图（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten-polish/phase-sheets/mana_leech.jpg`） |

每项仍消费原有冻结事实，一次接触投影；保留真实格位、高度、深度排序、取消与资源释放。惊雷贯枪的视觉飞行段从 `0.18 × FlightTimeScale` 缩短为 `0.14 × FlightTimeScale`，并略加宽枪身；泥潮流向改为材质内部流动，竖直泥峰不随整个节点旋转。这些调整不改变战斗时间、伤害或合法范围。

## 当前版本实测

| 检查 | 完成结果 | 记录 |
| --- | --- | --- |
| C# 编译 | 退出 0，0 警告、0 错误；12.75 秒 | build.log（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten-polish/build.log`） |
| 受控正式命令 → 冻结事实 → 原生生产棋盘 | 170 / 170 完成，PASS，退出 0；277.57 秒；生命周期失败 0 | native.log（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten-polish/native.log`） |
| 制作预览专项（headless） | 十项 × 六种结果，PASS，退出 0；33.48 秒；生命周期失败 0 | editor-preview.log（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten-polish/editor-preview.log`） |
| 正常速度媒体编码与完整解码 | 十段 MP4 和十段 GIF 生成成功；十段 MP4 全部解码成功 | media-report.json（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten-polish/media-report.json`） |

每项原生场景包括四向、0/3 级、近/远距离、高差、豁免、护盾、击倒、屏障、施法失败、接触前后取消与长帧。最终日志没有绘制、shader、脚本或断言错误。预览检查定位、重建及资源租约释放，不作为原生视觉验收的替代。

已逐项检查蓄势、释放、接触、恢复和结束帧，并抽查高差、远距离与换向画面。结束后没有特效残留，检查的高差帧按棋盘深度遮挡。可见的风格局限仍有：泥潮逐格形成泥峰而非一整面连续浪墙；凤焰为风格化曲羽，羽片体积偏薄；火柱以橙色为主，内部热核对比相对克制。前后对照保留原始画面供判断，不将测试 PASS 等同于美术偏好。

原生分辨率为 1280×720，Godot 4.6.2 Mono / Vulkan Forward+。每帧推进 0.025 秒，MP4 为 40 FPS，GIF 为 20 FPS，均保持正常速度，无音轨。阶段图及前后图只对原生帧作缩放排版，没有生成或替换画面内容。此轮未执行完整常规套件、自然玩家流程 E2E、4K 验收、平衡模拟或性能测试。

## 迭代与范围记录

早期曾发现泥浪轮廓自交导致三角剖分失败，失败记录保存在 early-round2-failed.log（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten-polish/early-round2-failed.log`）。随后移除自交多边形，并进一步把主泥体移入材质曲面。凤焰的离散曲线点造成串珠轮廓，修为相邻曲线段距离；灰烬雷和孢子经过硬轮廓、过淡体积和明暗对比调整后重新验证。`early/` 和 `first-look/` 只保留迭代素材；最终媒体全部取自 `native/`。

before-manifest.json（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten-polish/before-manifest.json`） 与 `baseline/` 是本轮开始时的 54 个相关文件快照；scope-report.json（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten-polish/scope-report.json`） 核对本轮改变和保持的文件；source-manifest.json（历史文件：`docs/reviews/evidence/2026-10-04-elemental-ten-polish/source-manifest.json`） 记录最终源文件哈希。改动为十份 shader、十份 Effect、两份 Player 及说明文档。五个技能 JSON 和此快照内的共享运行时接线、测试入口均保持原字节。

共享工作区中另有 `project_context_units.md` 的人类出身读集说明被并行更新；已检查其差异与本轮动画无关并保留，单独列在范围报告中，不计入本轮改动。未提交或暂存任何文件。

## 当前复核入口

旧 `run_checks.py`、媒体编码、对照图和美化校验脚本是本轮制作时的一次性历史脚本，已经外置。当前代码在项目根目录串行使用正式 runner 复核；编译和 Godot 检查不要与本检出目录的其他构建同时执行。

```powershell
dotnet build magic.csproj
python tests/run_regression_suite.py --pattern run_elemental_ten_normalization_regression --stop-on-failure
python tests/run_regression_suite.py --pattern run_battle_animation_preview_regression --stop-on-failure
python tests/run_regression_suite.py --pattern run_elemental_ten_presentation_regression --stop-on-failure
```

这些 runner 不会重建历史前后对照、阶段图或 170 场景批次；新的原生视觉验收须按当前动画制作流程将捕获写到仓库外。此轮没有重新运行旧的内容 schema 导出流程，依据是五份生产 JSON 和共享导入/表现绑定均未改变，而非用历史 PASS 冒充本轮验证。

