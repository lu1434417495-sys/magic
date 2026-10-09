# 闪电链表现增强验证

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

日期：2026-09-20。范围：在当前共享工作区的既有连锁表现上增强动作、视觉和音效；未修改技能内容、战斗结算、连锁路线或存档字段。

## 已实现

- 复用四向法师动作，举杖聚电、出手、回收；电弧首段从当前法杖水晶锚点发出，临时转身保留防御方向标记。
- 每段电弧切换三组确定性形状，粗细、短分支和余辉随时间变化；命中加入不等长电花、局部冷光、地面光晕和沿来电方向的短促抽动。
- 本次施加感电才播放肢体余电；只有真实导电起点才播放发射脉冲。死亡导体继续按已捕获路线发射，屏障位置沿用真实交点。
- 0.22 秒聚电、0.04 秒传播，接触间隔逐步缩短到 0.08 秒；首个未阻断接触停顿 0.03 秒并轻震 0.10 秒。四跳正常播放约 0.925 秒，八跳约 1.245 秒；低帧率保留接触节拍，墙钟时间可以更长。
- 调整聚电、放电、接触和尾音的原创合成音效；后续跳数轻微升调、降低音量，同时最多六个音频节点。
- 完成及取消均恢复站姿、脚锚和画布，释放临时绘制 / 音频节点，再关闭材质 lease。
- 伤害数字短暂覆盖邻格人物属于接受的表现约定，已在火球和连锁播放器对应代码处注明。

主要文件：`scripts/ui/BattleChainPresentationPlayer.cs`、`scripts/ui/BattleLightningEffect.cs`、`tools/assets/generate_chain_lightning_audio.py` 及 `assets/main/battle/effects/chain_lightning/` 下的 WAV、`tests/world_map/runtime/run_chain_lightning_presentation_regression.cs`。现状文档同步至 `docs/design/ui/battle_map_presentation.md` 和 CU-18。

## 执行证据

`dotnet build magic.csproj --no-restore`：成功，0 警告、0 错误。`godot --headless --editor --import --quit --path .`：exit 0。

以下每个入口均通过 `python tests/run_regression_suite.py --pattern <入口> --fail-on-output-error --lifecycle-correctness` 执行，返回 0；shutdown report 均为 `failures=0`、`legacy_debt=0`。

| 入口 | 结果与日志 |
| --- | --- |
| `tests/world_map/runtime/run_chain_lightning_presentation_regression.cs` | PASS，场景回归（历史文件：`docs/reviews/evidence/2026-09-20-chain-polish/scene-final.log`） |
| `tests/battle_runtime/presentation/run_battle_action_participant_playback_regression.cs` | PASS，参与者快照（历史文件：`docs/reviews/evidence/2026-09-20-chain-polish/participants-first.log`） |
| `tests/battle_runtime/skills/run_mage_chain_lightning_regression.cs` | PASS，正式技能（历史文件：`docs/reviews/evidence/2026-09-20-chain-polish/skill-final.log`） |
| `tests/battle_runtime/rendering/run_battle_damage_caption_regression.cs` | PASS，伤害飘字（历史文件：`docs/reviews/evidence/2026-09-20-chain-polish/captions-final.log`） |

场景回归新增四向出手 / 水晶发射点 / 防御标记、受击抽动、结束脚锚、聚电中取消、接触轻震中取消及重建清理检查；保留单目标、四跳、护盾、豁免、击杀、导电大体型高差、屏障、零跳大失败、反噬、八跳慢帧、混合动作队列和资源不重复结算检查。

第一轮新增的“恢复原始贴图中心”断言失败四次；该断言没有区分正式朝向变化带来的站姿贴图中心差异。已改为检查素材脚锚回到正式地面点，保留正式朝向未变时的站姿纹理恢复检查。修正后场景回归和原生播放均通过。

原生运行同一场景 runner：`godot --path . --script res://tests/world_map/runtime/run_chain_lightning_presentation_regression.cs`，exit 0 / PASS，窗口日志确认 1280 × 720 Windowed、3840 × 2160 Fullscreen。检查了聚电、逐跳接触、身体余电、高差导电以及收尾画面；原生日志（历史文件：`docs/reviews/evidence/2026-09-20-chain-polish/native-first.log`）。

- 原生帧动画预览（历史文件：`docs/reviews/evidence/2026-09-20-chain-polish/chain-lightning-preview.mp4`）：先原速、后半速，无声；由 93 张原生 720p 帧按每帧 0.01 秒的测试推进量编码，不是桌面实时录屏。
- 聚电画面（历史文件：`docs/reviews/evidence/2026-09-20-chain-polish/charge-720p.png`）、4K 首击画面（历史文件：`docs/reviews/evidence/2026-09-20-chain-polish/impact-4k.png`）。

六个 WAV 均已重建并导入；格式为 44.1 kHz、单声道、16-bit PCM，峰值 16384，无样本削波。未进行主观音色试听验收。四项为定向回归，未执行全量套件、CI、战斗模拟或生产主场景输入 E2E。
