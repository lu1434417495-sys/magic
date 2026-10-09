# 三技能动画验收：晶簇突刺、重压塌陷、唤雷术

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

2026-09-22。三个技能此前均未配置 ground presentation style / animation profile，现已接入正式技能命令、地面事实捕获、生产播放器及动画预览工具。三个 Sol / medium 子代理并行制作独立特效、播放器和回归，主代理完成公共接线、源码检查及串行原生验收。

| 技能 | 实现效果 | 正常速度 GIF | 分阶段图 |
| --- | --- | --- | --- |
| 晶簇突刺 `mage_crystal_pike` | 青紫裂纹蓄势、晶簇破土、碎片消散 | 播放（历史文件：`docs/reviews/evidence/2026-09-22-ground-trio/crystal-pike-realtime.gif`） | 关键帧（历史文件：`docs/reviews/evidence/2026-09-22-ground-trio/crystal-pike-keyframes.png`） |
| 重压塌陷 `mage_gravity_sink` | 浮石与紫色压缩环、向心下压、余波消散 | 播放（历史文件：`docs/reviews/evidence/2026-09-22-ground-trio/gravity-sink-realtime.gif`） | 关键帧（历史文件：`docs/reviews/evidence/2026-09-22-ground-trio/gravity-sink-keyframes.png`） |
| 唤雷术 `mage_storm_call` | 法杖聚电、薄云与分叉先导、白紫主雷和地表余电 | 播放（历史文件：`docs/reviews/evidence/2026-09-22-ground-trio/storm-call-realtime.gif`） | 关键帧（历史文件：`docs/reviews/evidence/2026-09-22-ground-trio/storm-call-keyframes.png`） |

生产技能 JSON 每项仅新增 `ground_presentation_style` 与 `animation_profile_id`。与本任务编辑前的工作区快照逐项比较，其他内容完全相同；伤害、消耗、范围、成长和状态机制均未改变。晶簇突刺和重压塌陷展示实际 `marked`，唤雷术展示实际 `shocked`；没有补造旧文案提到的碎裂伤害、减速或高地伤害加成。

## 执行证据

- `dotnet build magic.csproj`：退出 0，0 警告、0 错误。日志（历史文件：`docs/reviews/evidence/2026-09-22-ground-trio/build.log`）
- 晶簇突刺原生专项：16 个场景，PASS，退出 0。日志（历史文件：`docs/reviews/evidence/2026-09-22-ground-trio/crystal-pike-native.log`）
- 重压塌陷原生专项：16 个场景，PASS，退出 0。日志（历史文件：`docs/reviews/evidence/2026-09-22-ground-trio/gravity-sink-native.log`）
- 唤雷术原生专项：云层可读性调整后重新执行 16 个场景，PASS，退出 0。日志（历史文件：`docs/reviews/evidence/2026-09-22-ground-trio/storm-call-native.log`）
- 完整 `run_battle_animation_preview_regression.cs`：PASS，退出 0；包括三个新入口的伤害、豁免、护盾、击倒、阻断、失败，以及正反定位重建。日志（历史文件：`docs/reviews/evidence/2026-09-22-ground-trio/preview.log`）
- `run_content_json_schema_export_regression.cs`：PASS，退出 0；严格 schema 与生成器字节一致。日志（历史文件：`docs/reviews/evidence/2026-09-22-ground-trio/schema.log`）

最终五份运行日志无 ERROR / SCRIPT ERROR；关闭报告均为 `failures=0 legacy_debt=0`。汇总数据见 verification.json（历史文件：`docs/reviews/evidence/2026-09-22-ground-trio/verification.json`）。

每个技能的 16 个原生场景为四方向正常释放、0 级范围、近距、远距、高差、豁免、护盾、击杀、屏障、真实施法中断、接触前取消、接触后取消及长帧。验证正式 command → delta → board → player 链路、实际有效格与高度、接触时生命/护盾/状态、单次目标结果、TU 暂停、终态恢复及临时资源清理。重压塌陷还检查单位坐标和地形高度不变。

## 视觉与边界

使用 Godot 4.6.2 / Vulkan Forward+ 的生产渲染路径，原始 PNG 为 1280×720。已检查蓄势、释放、接触、恢复及高差画面；取景覆盖冻结的原始范围，字幕保留顶部空间。唤雷术云层经原生截图检查后降低叠加不透明度，角色身体可辨识。

连续 PNG 按 0.025 秒展示步长捕获，GIF 降采样至 960×540、约 20 fps，保留正常动作速度；帧与时长信息见 media.json（历史文件：`docs/reviews/evidence/2026-09-22-ground-trio/media.json`）。这些是受控正式命令与生产渲染场景，不是自然玩家旅程。未执行全量回归、应用 E2E 或原生 4K 验收。

当前实现说明：[晶簇突刺](../design/ui/crystal_pike_presentation.md)、[重压塌陷](../design/ui/gravity_sink_presentation.md)、[唤雷术](../design/ui/storm_call_presentation.md)。预览场景 `scenes/dev_tools/battle_animation_preview.tscn` 已提供三项入口。
