# 精准射击动画

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

已接入正式 `archer_aimed_shot` 命令与动画制作工具，技能数值、成长、费用和存档格式未改变。

演出为四向举弓 / 拉弦 → 停准 → 从弓口发出箭矢 → 接触 / 收弓。目标胸腹位置的分段准星逐渐收紧；箭矢采用细木杆、银白箭头、短拖尾。命中、暴击、护盾、击倒、落空及屏障阻挡均来自已结算事实，血条和飘字在接触阶段更新。天生武器保留自身外观并使用短弹道光迹。

默认时序：0.48 秒起手、0.12–0.42 秒飞行、0.44 秒收势。原生预览：

精准射击原生预览，无声（历史媒体文件：`docs/reviews/evidence/2026-09-20-aimed-shot/final/aimed-shot.mp4`）

关键帧：停准（历史文件：`docs/reviews/evidence/2026-09-20-aimed-shot/final/sequence_020.png`）、飞行（历史文件：`docs/reviews/evidence/2026-09-20-aimed-shot/final/sequence_028.png`）、命中（历史文件：`docs/reviews/evidence/2026-09-20-aimed-shot/final/sequence_037.png`）。

## 实现边界

- 生产技能只增加 `animation_profile_id: aimed_shot`，对应新 `ranged_shot` 模板；预设包含节奏、颜色、尺寸和五个已登记的音效引用。
- `BattleRangedShotContentRules` 以定义形状选择单发远程事实，没有运行时技能 ID 特判。
- `BattleRangedShotPresentationCapture` 在正式命令及自动技能入口收集 detached 结果，复用公共参与者时间线。
- `BattleRangedShotPresentationPlayer` / `BattleRangedShotEffect` 复用正式棋盘、公共飘字、临时资源清理和轻震。取消与完成都恢复姿态、透明度和最终状态。
- 复用现有四向弓箭手绘图，只补 Contact 帧 `ProjectilePoint`、元数据及生成脚本中的标定，不改 PNG。该点与法师 `CastPoint` 独立。
- 预览工具新增精准射击，以及适用的落空 / 暴击结果，沿用参数编辑、定位、复制、静音和保存功能。

## 验证

`dotnet build magic.csproj --no-restore`：0 警告、0 错误，exit=0。

六项聚焦回归均 PASS、exit=0，使用 `--fail-on-output-error --lifecycle-correctness`；退出报告无生命周期故障：

| 回归 | 主要证据 |
| --- | --- |
| `run_aimed_shot_presentation_regression.cs` | 正式 world / proxy / command / panel 主链；四向、1 / 3 / 5 格、高差、各命中分支、锁向、天生武器、取消、拒绝命令、资源清理；动画不重复扣费、伤害或推进 TU |
| `run_battle_animation_preview_regression.cs` | 三种动作模板的真实控件切换、结果样例、时间定位、参数隔离与资源清理 |
| `run_battle_action_participant_playback_regression.cs` | 远程动作的接触 / 最终参与者同步与取消恢复 |
| `run_engine_asset_catalog_regression.cs` | 素材按 ID 返回目录持有的同一实例，完整发布目录，五个射击音效存在 |
| `run_battle_damage_caption_regression.cs` | 公共飘字高度与排版契约 |
| `run_skill_description_consistency_regression.cs` | 原有技能内容及说明保持一致 |

素材目录回归原先固定断言 1074 个资源、零音效，并假定贴图数组前三个下标；当前目录已有更多素材且顺序变化。本次将总数改为声明条目总和、贴图按资源 ID 查找同一实例，并逐个检查音频借用，保留重复 ID / 重复对象 / 缺失资源等负向验证。

最终原生 runner 使用 Godot 4.6.2 / Vulkan / 1280×720，PASS、exit=0。检查了起手、松弦、飞行、接触、收势及四方向；根据实拍修正了准星在沙地上的对比度和箭杆粗细。视频由最终原生帧序列按 50 fps 编码，未包含声音；游戏内已接入拉弦、离弦、实体接触、护盾 / 屏障和落空音效。

证据为受控战斗场景的生产渲染路径；未执行完整常规套件、4K 验收或自然游戏流程 E2E。自动技能入口接线通过构建，未单独执行自动施放场景。
