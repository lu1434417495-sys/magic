# 动画模板第二阶段验证记录

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

日期：2026-09-20。范围：当前共享工作区中的动画模板、命名预设、素材替换与灼热法珠接入；不是整个工作区的发布验收。

## 已实现的制作流程

火球与连锁雷电保留各自动作编排，通过公共资源、音源、材质清理、命中停顿与震屏组件减少重复实现。`BattleAnimationTemplate` 根据已结算的动作事实选择 `projectile_burst` 或 `chain` 模板，再解析命名预设；共享播放逻辑没有具体技能 ID 分支。

预览工具可选择、复制和命名预设，调整参数，替换已登记的图集及音效，保存并重新加载。副本编辑互不影响；非法重载或素材引用保留上次合法配置。预设名为 `template`、`sounds` 时也能保存重载，不会与配置字段混淆。

灼热法珠使用同一个投射爆发播放器，只增加视觉样式与 `searing_orb` 预设引用。与本次实施前保存的文件逐项比较，技能的伤害、范围、消耗、成长、状态效果没有改变；默认火球和连锁雷电原有标量表现参数也没有改变。预设引用经过严格技能导入、不可变定义和动作事实传递，内容发布前检查引用存在、模板匹配与素材类型。

制作入口及素材约定见 [战斗动画模板制作](../content/ui/battle_animation_templates.md)。

## 执行验证

- C# 最终构建完成，退出码 0，0 警告、0 错误：构建日志（历史文件：`docs/reviews/evidence/2026-09-20-animation-templates/build.log`）。
- 10 个专项回归入口均完整通过，退出码 0；使用 `--fail-on-output-error --lifecycle-correctness`，各退出报告 `failures=0`、`legacy_debt=0`。最终预设名称修复后重新执行了预览专项及原生预览。
- 离线技能校验通过全部 706 条生产配置，0 条诊断：机器可读结果（历史文件：`docs/reviews/evidence/2026-09-20-animation-templates/skill-offline.json`）。

| 专项 | 本次相关检查与日志 |
| --- | --- |
| 动画预览 | 复制隔离、素材替换、非法引用、保存重载、定位与清理（历史文件：`docs/reviews/evidence/2026-09-20-animation-templates/run_battle_animation_preview_regression.log`） |
| 火球与模板复用 | 火球既有分支；灼热法珠正式命令、四方向、高差、五阶段与资源状态不重复结算（历史文件：`docs/reviews/evidence/2026-09-20-animation-templates/run_fireball_presentation_regression.log`） |
| 连锁雷电 | 逐跳、阻断、反应、预设引用与清理（历史文件：`docs/reviews/evidence/2026-09-20-animation-templates/run_chain_lightning_presentation_regression.log`） |
| 技能导入契约 | 预设字段解析、投影、派生、规范化往返及省略默认值（历史文件：`docs/reviews/evidence/2026-09-20-animation-templates/run_skill_json_import_contract_regression.log`） |
| JSON Schema | 生成结果与当前导入契约一致（历史文件：`docs/reviews/evidence/2026-09-20-animation-templates/run_content_json_schema_export_regression.log`） |
| 参与者动作播放 | 公共动作阶段与播放生命周期（历史文件：`docs/reviews/evidence/2026-09-20-animation-templates/run_battle_action_participant_playback_regression.log`） |
| 伤害飘字 | 共享飘字及血条锚点契约（历史文件：`docs/reviews/evidence/2026-09-20-animation-templates/run_battle_damage_caption_regression.log`） |
| 内容发布 | 快照发布与进程内容宿主（历史文件：`docs/reviews/evidence/2026-09-20-animation-templates/run_process_content_host_regression.log`） |
| 技能资产目录 | 资产目录校验回归（历史文件：`docs/reviews/evidence/2026-09-20-animation-templates/run_skill_icon_asset_catalog_validator_regression.log`） |
| 物品资产目录 | 共享资产目录校验回归（历史文件：`docs/reviews/evidence/2026-09-20-animation-templates/run_item_icon_asset_catalog_validator_regression.log`） |

## 原生画面证据

Godot 4.6.2 Mono、Vulkan、原生 1600×900 窗口。两条受控流程都完整结束，退出码 0，退出清理失败与遗留债务均为 0。

1. 制作工具通过真实控件进行预设切换、复制、参数编辑和音效替换，记录起手、飞行、接触与收势：原生日志（历史文件：`docs/reviews/evidence/2026-09-20-animation-templates/native-preview.log`）。保留 火球接触（历史文件：`docs/reviews/evidence/2026-09-20-animation-templates/fireball-contact.png`）、连锁接触（历史文件：`docs/reviews/evidence/2026-09-20-animation-templates/chain-contact.png`）、灼热法珠预设接触（历史文件：`docs/reviews/evidence/2026-09-20-animation-templates/searing-orb-contact.png`） 截图。该工具使用制作样例，十字形受击样例不代表灼热法珠的正式技能范围。
2. 灼热法珠通过正式战斗命令生成事实，在正式世界地图战斗面板播放；覆盖四个方向，西向包含目标高差，并检查聚集、飞行、压缩、爆发和余烬阶段：原生日志（历史文件：`docs/reviews/evidence/2026-09-20-animation-templates/native-battle.log`）。保留 北向飞行（历史文件：`docs/reviews/evidence/2026-09-20-animation-templates/searing_orb_North_Flight.png`）、东向爆发（历史文件：`docs/reviews/evidence/2026-09-20-animation-templates/searing_orb_East_Burst.png`）、西向高差余烬（历史文件：`docs/reviews/evidence/2026-09-20-animation-templates/searing_orb_West_Embers.png`）。测试按角色轮廓和飘字留白取景，避免底部 HUD 遮住施法者、顶部裁掉反馈；未修改生产相机默认值。

原生画面已人工查看，动作、弹体、角色及血条上方反馈可见。截图使用正式渲染路径，但这两条流程仍是受控测试场景，不等同于完整玩家旅程。

## 验证边界

本次未运行全量常规套件、远端 CI、导出包验收或应用 E2E。火球专项包含 3840×2160 的无头状态检查，原生视觉证据为 1600×900，不作为原生 4K 验收。

当前复用范围是投射爆发和链式两类模板。投射爆发贴图须符合既有 4×5 图集布局；链式模板由程序绘制。新的动作机制或不同素材布局仍需实现相应模板，近战、连击、蓄力制作和素材锚点校准未包含在本阶段。
