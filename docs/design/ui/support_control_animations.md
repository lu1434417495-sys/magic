# 支援与控制技能动画

本文记录 10 项支援/控制技能的当前制作预设与原生表现路径。动画只呈现已提交的地面格、目标快照、实际状态、豁免和生命/护盾结果，不执行或推导战斗规则。

## 接线与事实

技能 JSON 的 `ground_presentation_style` 和 `animation_profile_id` 经 `BattleGroundImpactPresentationCapture` 冻结为 `BattleGroundImpactPresentation`，由 `BattleAnimationTemplate` 分派到共享 `BattleOrganicBurstPresentationPlayer`。这十项均为目标坐标起源的 radius 样式；纯状态与伤害/状态混合技能共用同一事实和播放器。接触阶段投影事实中的单位状态与 HP；取消或结束后由动作宿主恢复正式棋盘状态。

| 技能 | style / profile / shader | 当前材质表现 |
| --- | --- | --- |
| 霜爆回响 | `cold_snap` / `cold_snap` / `battle_cold_snap.gdshader` | 冰裂环与碎片向外扩散，冰脉和低反光随后消退；短促冰面光不表示留存地形。 |
| 驱散波 | `dispel_wave` / `dispel_wave` / `battle_dispel_wave.gdshader` | 青蓝力场折面与断续地面回响，呈现力场伤害和真实 `marked` 结果，不表现驱散。 |
| 永冻地面 | `permafrost_field` / `permafrost_field` / `battle_permafrost_field.gdshader` | 贴地冰脉、错落背光冰刺和低雾组成一次脉冲，然后全部消散；不表现持续冰面。 |
| 奥术圣域 | `arcane_aegis` / `arcane_aegis` / `battle_arcane_aegis.gdshader` | 银紫薄穹、地面反光与稀疏符文，表示实际附加状态；不显示净化。 |
| 法泉术 | `mana_font` / `mana_font` / `battle_mana_font.gdshader` | 蓝绿书法丝线穿过柔光，脚下断印短暂开启后散去；只表示真实施加的 `willpower_save_bonus_up` 状态，不表现 MP 回复或持续泉眼。 |
| 群体催眠 | `mass_hypnosis` / `mass_hypnosis` / `battle_mass_hypnosis.gdshader` | 靛紫丝带交错移动，接触时足下环与五道丝线收紧，对应真实 `rooted`；不表示睡眠或麻痹。 |
| 禁魔区 | `null_zone` / `null_zone` / `battle_null_zone.gdshader` | 深蓝吸收涡流与断裂符文内收，六钩足下符带在接触时收紧，对应真实 `rooted`；不留下禁魔地带。 |
| 沉眠粉雾 | `sleep_dust` / `sleep_dust` / `battle_sleep_dust.gdshader` | 玫紫低雾、两层不同节奏的尘点和微弱月白地面反光，呈现睡眠状态的施加瞬间；不承担后续睡眠生命周期。 |
| 咒能图腾 | `spell_totem` / `spell_totem` / `battle_spell_totem.gdshader` | 琥珀与翡翠薄纹片分三层错位升起、碎裂消散；短暂符印不形成常驻物体，只呈现状态施加。 |
| 法术结界 | `spellward` / `spellward` / `battle_spellward.gdshader` | 蓝色折射薄膜、金色接缝与棱晶微粒；视觉区分于奥术圣域，结算仍以真实 `spellward` / `death_ward` 状态为准。 |

## 施法起源、展开与动作

下表时点均从播放器开始计时，单位为秒；“释放 / 接触 / 结束”分别对应 `_releaseAt`、`_contactAt`、`_endAt`。起源的基础移动时长为 hand 0.44、sky 0.52、ground 0.40、in-place 0.22，再乘预设的 `flight_time_scale`。in-place 不创建移动载体；其 0.22 秒仍用于分开释放与统一接触时点。

移动载体的深度服从棋盘的逻辑格深度。hand 与 ground 使用各自的位置缓动进度，在 source → target 的逻辑格连线上逐帧重算深度；这样向棋盘后方飞行时不会被尚未经过的地面层吞没。sky 始终使用目标格深度，因为它只在目标上方垂直下落。三者都保留地图前后关系与前景单位遮挡，不把弹体固定抬到角色和地形之上。

| 技能 | 视觉起源与抵达 | 格位展开 | 施法者 / 目标动作 | 释放 / 接触 / 结束 |
| --- | --- | --- | --- | --- |
| 霜爆回响 | hand；施法点沿缓动小弧抵达目标 | center-out，0.22 | swing / recoil | 0.240 / 0.557 / 1.577 |
| 驱散波 | ground；从施法者地面加速贴地推进 | sweep，0.20 | slam / recoil | 0.360 / 0.720 / 1.730 |
| 永冻地面 | ground；从施法者地面加速贴地推进 | center-out，0.24 | slam / sink | 0.440 / 0.880 / 2.240 |
| 奥术圣域 | sky；从目标上方加速落向焦点格 | edge-in，0.18 | raise / lift | 0.480 / 1.104 / 2.424 |
| 法泉术 | in-place；无移动载体 | center-out，0.20 | channel / lift | 0.400 / 0.620 / 2.060 |
| 群体催眠 | in-place；无移动载体 | center-out，0.24 | channel / sway | 0.600 / 0.908 / 2.578 |
| 禁魔区 | hand；施法点沿缓动小弧抵达目标 | edge-in，0.20 | slam / sink | 0.400 / 0.818 / 2.098 |
| 沉眠粉雾 | sky；从目标上方加速落向焦点格 | scatter，0.26 | channel / sink | 0.500 / 1.540 / 3.120 |
| 咒能图腾 | ground；从施法者地面加速贴地推进 | center-out，0.14 | slam / lift | 0.520 / 0.860 / 2.080 |
| 法术结界 | in-place；无移动载体 | simultaneous，0 | raise / lift | 0.300 / 0.476 / 1.476 |

`Anticipation` 从 0 持续到释放；`Strike` 从释放持续到统一接触；`Impact` 从接触持续各预设的 `impact_hold_seconds`，随后进入 `Recovery`，到表中的结束时点释放播放器。实际 HP、护盾、状态、屏障接触和字幕在统一接触时点只投影一次。格位展开不重复结算：center-out 按目标格的切比雪夫距离由近到远，edge-in 反向，sweep 按施法方向上的投影排序，scatter 使用格坐标的确定性散列，simultaneous 则全部零延迟；各格材质在 `contactAt + cellDelay` 开始自己的接触与消散。

动作同样只负责展示。swing 播放完整挥击帧序列；slam 以举起、后摆、下砸和短促压身进入接触；raise 维持上举到接触后再回收；channel 不取武器攻击帧，而以脚点固定的轻微前倾和低幅摆动持续施法。recoil 只在事实含生命伤害或护盾吸收时出现；lift、sink、sway 除真实伤害外，也可在目标存活且事实中的已应用状态确实出现在接触快照时出现。动作类型不改变命中、豁免、伤害或状态规则。

所有预设位于 `data/configs/json/presentation/battle_animations.json`；它们使用各自模板、颜色和节奏参数。十种材质各自读取效果载体类型、阶段进度、seed、格子缩放、地图原点、流向、载体范围与 tint。`BattleOrganicBurstEffect.Seek` 为 formation、travel、contact、闪光和 dissipation 写入对应 shader uniform，因此时间条定位和重播由同一时间输入重建。效果节点与 ShaderMaterial 归共享播放器的 native lease 管理，播放器释放时清理材质、音源、字幕、震屏和临时节点。

## 接触反馈

纯状态命中显示“生效”，豁免挡下效果时显示“豁免成功”；只有事实中的已应用状态出现在细节字幕里。纯状态结果没有伤害飘字、受击后仰或镜头震动。共享播放器仅在事实记录生命伤害或护盾吸收伤害时触发受击反馈和震动。所有目标的 HP 与状态都从 contact 快照投影，不由材质或动画代码修改。

`magic_shield` 和 `willpower_save_bonus_up` 在当前技能 effect 定义中是裸状态 ID。奥术圣域材质表现施加状态的保护主题，但没有声明护盾容量或减伤；法泉术、咒能图腾也没有声明豁免/控制豁免加值或资源恢复数值。动画不可将这些字段缺失补成 gameplay 效果。沉眠粉雾也只播放施加瞬间；后续唤醒与 `wakeful` 由战斗状态/伤害 owner 处理。

## 预览与验收

`BattleAnimationPreviewSample.Support` 为十项技能提供制作样例，采用等级 7 的控制样例事实；样例用于检查材质方向、距离、载体和结果分支，不代表正式施法命令已结算。原生表现回归入口为 `tests/world_map/runtime/run_support_control_presentation_regression.cs`，技能规则入口为 `tests/battle_runtime/skills/run_support_control_normalization_regression.cs`。这两个入口及既有霜爆回响/沉眠粉雾专项回归分属不同证据面。主工程构建、聚焦回归、142 个原生场景、正常速度动图及其范围见 [2026-10-04 验收](../../reviews/2026-10-04-support-control-animations.md)。
