# 伤害类型飘字验收记录

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

2026-09-22。修复力场矛与物理攻击的数字无法区分的问题，并接入共用伤害飘字路径。未改技能配置、伤害结算、资源消耗或动画接触时点。

## 已实现

原先 `DamageEventResult` 中的伤害类型没有进入动作事实，公共飘字只接收总数。现在捕获器以 `BattleDamagePresentation` 冻结各类型的生命伤害和护盾吸收量，随单次动作或逐接触事实传递。近战、远程、影袭、重击、连击、旋斩直接接触、链式、范围、飞弹、力场反击和连续贯穿等播放器使用同一显示规则。

力场数字为紫色并标注“力场”；物理为浅色并标注斩击 / 穿刺 / 钝击；火焰、寒冰、闪电和其余当前支持的伤害类型都有配色与中文标注。混合伤害合计保持中性，附注展示实际类型分量；零伤害分量不污染其他有效类型。纯护盾数字保持青蓝色，附注说明来袭类型。原有暴击、护盾、状态说明和未命中文字保留。

只有前后快照差值、没有对应伤害事件的路径接触 / 反应及屏障穿越累计提示继续保持中性，未按技能或特效猜测伤害类型。制作预览的样例显式声明类型，不参与规则结算。

## 已执行验证

| 检查 | 结果 |
| --- | --- |
| `dotnet build magic.csproj --no-restore --nologo` | 退出 0，0 警告 / 0 错误 |
| 原生 `run_battle_damage_type_caption_regression.cs` | PASS，退出 0，lifecycle failures=0 |
| Headless `run_battle_damage_caption_regression.cs` | PASS，退出 0，lifecycle failures=0 |
| 原生 `run_force_lance_presentation_regression.cs` | PASS，退出 0，lifecycle failures=0 |
| Headless `run_battle_animation_preview_regression.cs` | PASS，退出 0，lifecycle failures=0 |

类型专项验证事件冻结、同类型聚合、物理 / 力场 / 火 / 冰 / 电的实际字体颜色与文字、混合分项、纯护盾及零伤害分量。布局专项保留跨动作、朝向、高差、体型、连续命中和清理检查。力场矛专项通过正式命令检查每段 Force 元数据与真实 HP / 护盾一致，再检查实际播放器节点的类型色与“力场”附注；同时运行四向贯穿、护盾、暴击、落空、击倒、屏障等既有场景。

## 画面与日志

- 原生组件类型对照（历史文件：`docs/reviews/evidence/2026-09-22-damage-types/damage_type_caption_comparison.png`）
- 力场矛四方向 GIF（历史文件：`docs/reviews/evidence/2026-09-22-damage-types/force-lance/force_lance_native.gif`）、1280×720 / 60 fps MP4（历史文件：`docs/reviews/evidence/2026-09-22-damage-types/force-lance/force_lance_native.mp4`）
- 普通命中（历史文件：`docs/reviews/evidence/2026-09-22-damage-types/force-lance/East_038.png`）、护盾（历史文件：`docs/reviews/evidence/2026-09-22-damage-types/force-lance/shield_East_contact_1.png`）、暴击（历史文件：`docs/reviews/evidence/2026-09-22-damage-types/force-lance/critical_East_contact_1.png`）、落空（历史文件：`docs/reviews/evidence/2026-09-22-damage-types/force-lance/miss_second_East_contact_2.png`）
- 构建（历史文件：`docs/reviews/evidence/2026-09-22-damage-types/build.log`）、类型（历史文件：`docs/reviews/evidence/2026-09-22-damage-types/types-native.log`）、布局（历史文件：`docs/reviews/evidence/2026-09-22-damage-types/caption-layout.log`）、力场矛（历史文件：`docs/reviews/evidence/2026-09-22-damage-types/force-lance-native.log`）、制作预览（历史文件：`docs/reviews/evidence/2026-09-22-damage-types/preview.log`）

已检查原生类型对照及力场矛正常、护盾、暴击、未命中的关键帧。力场矛视频来自受控正式命令和生产渲染路径；类型对照为生产组件样例，不是正式战斗。原始帧按固定 60 fps 推进，方向切换处加短暂停留，GIF 降采样至 20 fps / 960×540，未改变动作速度。未运行全量回归、自然玩家旅程或 4K 视觉验收。
