# 十项方向技能规范化与独立动画

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](../../../reviews/evidence/README.md)。

本批为电网术、地裂线、炎枪术、冰棱穿刺、相位射线、魂锁术、乱心波、棱镜喷射、灼流波、雪幕致盲。生产定义位于 `data/configs/json/skills/mage_01.json` 至 `mage_05.json`。

## 实际规则

十项均选择一个地格，以落点为原点，使用施法者至落点的方向；立即结算一次范围效果。直线以落点为中心双向展开，0–6 级长 3 格，7 级长 5 格；扇形包含落点，0–6 级向前延伸 1 格，7 级延伸 2 格，未裁剪时分别覆盖 4 / 9 格。

| 技能 | 范围 | 0 / 7 级伤害 | 伤害豁免 | 3 级起的独立状态豁免 |
| --- | --- | --- | --- | --- |
| 电网术 `mage_arc_net` | 直线 | 4D6 / 8D6 雷电 | 敏捷魔法，成功减半 | 体质魔法，失败感电 |
| 地裂线 `mage_fault_line` | 直线 | 4D6 / 8D6 钝击 | 敏捷魔法，成功减半 | 意志魔法，失败标记 |
| 炎枪术 `mage_flame_spear` | 直线 | 4D6 / 8D6 火焰 | 敏捷魔法，成功减半 | 敏捷魔法，失败灼烧 |
| 冰棱穿刺 `mage_glacier_edge` | 直线 | 4D6 / 8D6 寒冰 | 体质魔法，成功减半 | 意志魔法，失败减速 |
| 相位射线 `mage_phase_beam` | 直线 | 4D6 / 8D6 力场 | 敏捷魔法，成功减半 | 意志魔法，失败标记 |
| 魂锁术 `mage_soul_chain` | 直线 | 4D6 / 8D6 负能量 | 体质魔法，成功减半 | 意志魔法，失败标记 |
| 乱心波 `mage_confusion_wave` | 扇形 | 3D6 / 7D6 心灵 | 无伤害豁免 | 意志幻象，失败标记 |
| 棱镜喷射 `mage_prism_spray` | 扇形 | 4D6 / 8D6 光耀 | 敏捷魔法，成功减半 | 意志魔法，失败标记 |
| 灼流波 `mage_scorch_wave` | 扇形 | 4D6 / 8D6 火焰 | 敏捷魔法，成功减半 | 敏捷魔法，失败灼烧 |
| 雪幕致盲 `mage_snowblind` | 扇形 | 3D6 / 7D6 寒冰 | 体质魔法，成功减半 | 意志魔法，失败减速 |

伤害等级窗为 0、1–2、3–4、5–6、7；状态在 3–4 / 5–6 / 7 级持续 80 / 100 / 120 TU，强度 2 / 2 / 3。效果定义、数值、消耗、冷却及成长保持原数据。普通等级上限 5、晋升上限 7；advanced 属性成长总额 180，熟练度曲线仍为 400 / 1000 / 2200 / 4000 / 6500 / 9500 / 13000。

目标过滤显式为敌方。乱心波原来的技能级 `ally` 与效果级 `enemy` 冲突已修正为 `enemy`，正式命令回归将敌我放在同一范围内验证。其余九项只是显式写出当前默认过滤。文案移除了当前执行没有的持续电网、陷阱、泥地联动、失衡、无视掩体、连锁分摊伤害、控制 AI、随机状态、目盲加伤或目盲状态承诺。等级说明显示真实范围与状态解锁，不把技能名称解释成额外机制。

## 动画所有权

十项分别有独立 `Battle{Name}PresentationPlayer`、`Battle{Name}Effect` 和 `assets/shaders/battle_{name}.gdshader`。它们复用资源租约、人物姿势、血量投影、飘字等既有公共组件，各自拥有表现编排；未接入 `BattleOrganicBurstPresentationPlayer`。

| 名称 | 独立视觉与动作 |
| --- | --- |
| ArcNet | 横向织入电弧网、交错闪流、接触断丝 |
| FaultLine | 压地蓄势、琥珀裂隙光、错位岩片与落尘 |
| FlameSpear | 手前聚成长焰、沿合法线段刺入、灼热火星 |
| GlacierEdge | 青白晶棱生长、明暗折射面、冷雾与碎晶 |
| PhaseBeam | 相位重影聚束、紫白相干光带、分频剥离 |
| SoulChain | 绿黑魂焰、断续链扣收紧、魂丝向上消散 |
| ConfusionWave | 紫红错位丝带、精神涟漪、真实标记反馈 |
| PrismSpray | 银白蓄光、彩色折射束、棱彩晶尘 |
| ScorchWave | 低矮滚动火浪、橙红热层、火舌余烬 |
| Snowblind | 银蓝斜向风雪帘、背光雪粒、冷雾退散 |

`ground_presentation_style` / `animation_profile_id` 经严格导入、不可变定义、`BattleGroundImpactPresentationCapture` 冻结事实后交给 `BattleAnimationTemplate` 分派。新增资格限制为立即单地格、target 原点、target-vector 方向、对应 line / cone、每级一个非武器伤害和可选状态；拒绝其它效果、准备施法、特殊结算和施放变体。

范围、高度、屏障接触和目标结果只读冻结事实。展示不重算选敌、豁免、伤害、资源或 TU；一次 contact 投影已结算状态，装饰传播和碎片不产生额外伤害。取消或结束恢复真实终态，先移除临时节点及材质借用，再释放局部 lease。感电和灼烧的中文标签由 `BattleStatusSemanticTable` 提供。

制作场景 `scenes/dev_tools/battle_animation_preview.tscn` 提供十个独立入口、四方向、有效距离、高差、目标数、结果分支、重播与定位。`BattleAnimationPreviewSample.Directional.cs` 是脱离战斗结算的 7 级制作样例。

## 验证入口与边界

- `tests/battle_runtime/skills/run_directional_ten_normalization_regression.cs`：生产定义、0–7 级数值与文本、状态豁免、制作样例分支。
- `tests/world_map/runtime/run_directional_ten_presentation_regression.cs`：生产命令 → 冻结事实 → 正式棋盘与独立播放器；每技能四向普通场景，加低等级、近距、远距、高差、豁免、护盾、击杀、屏障、打断、接触前后取消及长帧，共 160 个场景。
- `tests/battle_runtime/presentation/run_battle_animation_preview_regression.cs`：十类独立播放器、六种结果、正反定位与资源清理；`MAGIC_ANIMATION_PREVIEW_DIRECTIONAL_ONLY=1` 只运行本批制作入口。

原生截图设置 `MAGIC_DIRECTIONAL_TEN_CAPTURE_DIR`；`MAGIC_DIRECTIONAL_TEN_SEQUENCE=1` 保存东向正常动作的 40 FPS 帧序列。`MAGIC_DIRECTIONAL_TEN_ID` 选择一个技能，`MAGIC_DIRECTIONAL_TEN_SAMPLE_ONLY=1` 只运行普通四向，`MAGIC_DIRECTIONAL_TEN_EARLY=1` 把普通场景限为东向。

这是可重复的受控生产渲染验证，不能代替自然玩家流程、完整常规套件、4K、性能测量或战斗平衡评估。

## 本批实测证据（2026-10-04）

- `dotnet build magic.csproj` 完成，退出 0，零警告、零错误。
- 规范化、技能目录导入、canonical JSON、内容 Schema 导出与制作预览专项均 PASS、退出 0，生命周期失败数为 0。制作预览覆盖十类独立播放器 × 六种结果，并核对每类实际挂载自己的 shader，验证正反定位及资源清理。
- 正式原生场景完成全部 160 项，退出 0，无 Godot 渲染、shader 或生命周期错误。最后对棱镜喷射、魂锁术、雪幕致盲的材质修正及乱心波的无攻击检定断言分别复验 16 项，共 64 项有效补验；雪幕的最终录像与日志来自修复错误 shader 引用后的运行。
- 对任务开始时的生产 JSON 快照做结构比较，恰好十个技能条目改变；`effect_defs`、`level_overrides`、伤害、射程、范围、消耗、冷却、成长、熟练度与等级上限均保持。内容 Schema 的完整和 partial 定义已通过生成器同步十种新样式。

[本批历史验收说明](../../../reviews/2026-10-04-directional-ten-evidence.md) 记录了十组正常速度 MP4/GIF、阶段截图、完整日志、内容差异清单及最终源码 SHA256 的当时结论和历史文件标识；临时媒体与日志现已按 2026-10-10 规范清理或外置，不再作为可打开的仓库附件。原记录中的图像来自原生 1280×720 生产棋盘；每帧推进 0.025 秒，MP4 为 40 FPS，无音轨。GIF 每两帧采样一次，以 20 FPS 正常速度播放；不足两帧的尾帧取 30 毫秒，最多多出 5 毫秒。长短动作的总览末帧保持不改变原动作速度。
