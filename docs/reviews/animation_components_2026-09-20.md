# 动画公共组件验证记录

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

日期：2026-09-20。范围是原动画优化清单第 3 项：抽出重复的播放组件。当前共享工作区包含其他变更，本记录只覆盖本次组件与对应验收场景。

## 实现结果

- 连击与路径旋斩复用 `BattlePresentationBodyPose`，统一站立贴图、变换、翻转、原色和左右脚点恢复。连击后仰保持素材地面点固定；最终位置、朝向、HP 和存活仍来自动作事实。
- 连击与路径旋斩复用 `BattlePresentationHitFeedback` 的闪白和死亡淡出，各自保留既有颜色、强度与时间曲线。
- 连击和旋斩的重复阶段循环改为 `BattlePresentationEventCursor<T>`：固定有序事件副本、同刻稳定顺序、跨帧消费一次、取消后不继续推进。各播放器保留自己的事件含义和画面采样。
- `BattlePresentationResources` 的节点清理扩展至近战、蓄力重击、连击和旋斩。已有火球、雷电预设音效和材质所有权继续复用；挂在角色下的锁向特效也纳入幂等清理。

没有修改生产技能配置、伤害或资源结算、存档结构、动作节奏参数或素材。火球、雷电的原有停顿策略保留；这次没有把不同动作强制改成相同时间推进方式。

当前所有权和制作接线见 [战斗播放公共组件](../design/ui/battle_presentation_components.md)。

## 构建与专项

C# 构建完成，退出码 0，0 警告、0 错误：构建日志（历史文件：`docs/reviews/evidence/2026-09-20-animation-components/build.log`）。9 个专项入口都完整通过，外层 runner 使用 `--fail-on-output-error --lifecycle-correctness`；每个入口退出码 0，清理报告 `failures=0`、`legacy_debt=0`。

| 专项 | 日志 |
| --- | --- |
| 公共组件：顺序、重入、取消、姿态、脚点、原色及临时子节点 | components（历史文件：`docs/reviews/evidence/2026-09-20-animation-components/run_battle_presentation_components_regression.log`） |
| 连击：逐段 HP、卡帧、当前 10 种外观 × 4 方向、站姿与取消 | combo（历史文件：`docs/reviews/evidence/2026-09-20-animation-components/run_combo_strike_presentation_regression.log`） |
| 旋斩：移动、接触、阻断、推挤、姿势帧、卡帧和取消 | whirlwind（历史文件：`docs/reviews/evidence/2026-09-20-animation-components/run_whirlwind_presentation_regression.log`） |
| 参与者接触、复活及最终同步 | participants（历史文件：`docs/reviews/evidence/2026-09-20-animation-components/run_battle_action_participant_playback_regression.log`） |
| 蓄力重击 | heavy blow（历史文件：`docs/reviews/evidence/2026-09-20-animation-components/run_heavy_blow_presentation_regression.log`） |
| 近战锁向与临时效果清理 | shadow stitch（历史文件：`docs/reviews/evidence/2026-09-20-animation-components/run_shadow_stitch_presentation_regression.log`） |
| 火球与投射模板 | fireball（历史文件：`docs/reviews/evidence/2026-09-20-animation-components/run_fireball_presentation_regression.log`） |
| 连锁雷电 | chain lightning（历史文件：`docs/reviews/evidence/2026-09-20-animation-components/run_chain_lightning_presentation_regression.log`） |
| 制作预览与命名预设 | preview（历史文件：`docs/reviews/evidence/2026-09-20-animation-components/run_battle_animation_preview_regression.log`） |

原生检查发现旧测试取景会裁掉部分飘字，因此新增仅供测试使用的 `BattlePresentationTestFraming`。它按角色实际轮廓、移动终点和 HUD/飘字留白取景，测试棋盘允许缩小至 0.65，并逐帧断言飘字没有进入顶部 HUD 区域。生产相机默认值未修改。

取景修改后重新构建，并在原生模式完整重跑连击、旋斩专项；其他七个专项对应相同生产实现。未因取景辅助修改重复运行不受影响的专项。

## 原生画面

Godot 4.6.2 Mono / Vulkan。最终连击、旋斩和旋斩连续截图运行均完整结束，退出码 0，`failures=0`、`legacy_debt=0`。

- 连击在原生 1280×720 完成当前 10 种外观 × 4 方向的 40 个组合，并检查多段、未命中、护盾、暴击、击倒、资源耗尽和取消等分支；另在原生 3840×2160 检查普通连击与大目标。见 原生日志（历史文件：`docs/reviews/evidence/2026-09-20-animation-components/native-combo.log`）。
- 旋斩检查现有旋转素材外观、战士与巨剑的四方向，以及阻断、推挤、锁向、取消和卡帧等分支；包含原生 1280×720 与部分 3840×2160 场景。见 原生日志（历史文件：`docs/reviews/evidence/2026-09-20-animation-components/native-whirl.log`）。
- 旋斩额外输出战士、巨剑的逐帧序列，以确认移动过程、接触、余效消退和站姿恢复；见 连续截图运行日志（历史文件：`docs/reviews/evidence/2026-09-20-animation-components/native-whirl-motion.log`）。

人工检查了代表外观和四方向画面，以及以下动作阶段序列；角色脚点与动作帧相符，伤害数字保持在血条上方，字幕和人物不被验收取景裁切：

| 画面 | 截图 |
| --- | --- |
| 连击出手 / 接触 / 收势 | 出手（历史文件：`docs/reviews/evidence/2026-09-20-animation-components/combo-windup.png`） · 接触（历史文件：`docs/reviews/evidence/2026-09-20-animation-components/combo-impact.png`） · 收势（历史文件：`docs/reviews/evidence/2026-09-20-animation-components/combo-recovery.png`） |
| 其他外观与方向 | 法师西向（历史文件：`docs/reviews/evidence/2026-09-20-animation-components/mage-west-impact.png`） · 弓箭手南向（历史文件：`docs/reviews/evidence/2026-09-20-animation-components/archer-south-impact.png`） |
| 旋斩起手 / 接触 / 收势 / 站姿 | 起手（历史文件：`docs/reviews/evidence/2026-09-20-animation-components/whirl-windup.png`） · 接触（历史文件：`docs/reviews/evidence/2026-09-20-animation-components/whirl-contact.png`） · 收势（历史文件：`docs/reviews/evidence/2026-09-20-animation-components/whirl-recovery.png`） · 站姿（历史文件：`docs/reviews/evidence/2026-09-20-animation-components/whirl-standing.png`） |
| 巨剑旋斩原生 4K 中段 | 3840×2160（历史文件：`docs/reviews/evidence/2026-09-20-animation-components/whirl-4k.png`） |

40 个外观/方向组合属于 1280×720 矩阵；4K 证据仅覆盖上述选定场景，不是全矩阵 4K 验收。

本次未运行全量常规套件、远端 CI、导出包或应用 E2E。原生证据来自正式命令及正式世界地图战斗面板中的受控场景，不等同于自然玩家旅程。
