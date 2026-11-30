# 当前架构与实现文档

更新日期：`2026-07-23`

本目录只保存已经落地、可由当前源码和测试核实的项目架构与实现说明。待实现或部分实现的设计统一放在 [`../proposals/`](../proposals/README.md)，内容策划统一放在 [`../content/`](../content/README.md)。

## 总入口

- [`project_context_units.md`](project_context_units.md)：按问题类型选择源码、邻接单元和细节文档。
- [`foundations/skill_centric_game_architecture.md`](foundations/skill_centric_game_architecture.md)：当前整游戏的玩法系统定位与架构原则。

## 平台与生命周期

- [`platform/godotsharp_lifecycle.md`](platform/godotsharp_lifecycle.md)：进程内容根、plain C# 快照、投影租约和退出屏障。
- [`foundations/content_json_authoring.md`](foundations/content_json_authoring.md)：已迁移内容域的 JSON 导入、schema、离线校验与生成闭包边界。

## 世界与据点

- [`world/world_map_module.md`](world/world_map_module.md)：世界地图当前模块规格。
- [`world/settlement_module.md`](world/settlement_module.md)：据点服务当前模块规格。

## 界面呈现

- [`ui/character_creation_presentation.md`](ui/character_creation_presentation.md)：角色创建章节布局与插画。
- [`ui/in_game_window_presentation.md`](ui/in_game_window_presentation.md)：游戏功能弹窗的局部主题、标题装饰与输入边界。
- [`ui/character_info_presentation.md`](ui/character_info_presentation.md)：战斗人物属性、生效特性、来源与详情跳转。
- [`ui/battle_skill_tooltip.md`](ui/battle_skill_tooltip.md)：战斗技能悬停详情、当前等级数值与原生弹窗。
- [`ui/battle_map_presentation.md`](ui/battle_map_presentation.md)：4K 战斗棋盘材质、岩壁明暗、单位徽牌与地图拾取边界。

## 角色成长

- [`progression/character_module.md`](progression/character_module.md)：Party、CharacterManagement、成长与奖励主链。
- [七职业 1–20 阶](progression/profession_ranks_1_20.md)说明晋升条件、核心容量与技能书供给。
- [冥想与斗气修炼资源闭环](progression/practice_growth.md)说明 v18.7 容量增长、功法管理与战斗投影。
- [`progression/elf_initial_identity.md`](progression/elf_initial_identity.md)：精灵谱系初始选择、独立成长度保存、MP 解锁边界与移动容量。
- [`progression/half_elf_initial_identity.md`](progression/half_elf_initial_identity.md)：半精灵三支的固定 18 岁创建、成长属性、分支能力及存档边界。
- [`progression/dwarf_initial_identity.md`](progression/dwarf_initial_identity.md)：矮人三支的初始属性、生命与披甲收益、通用推拉抵抗及独立成长边界。
- [`progression/tiefling_initial_identity.md`](progression/tiefling_initial_identity.md)：提夫林三支的18岁成年创建、常驻属性、炼狱防护和资源能力，不加入衰老惩罚。
- [`progression/dragonborn_initial_identity.md`](progression/dragonborn_initial_identity.md)：龙裔十色的18岁成年创建、独立属性与专长、G15/15、龙息和存档边界。
- [`progression/half_orc_initial_identity.md`](progression/half_orc_initial_identity.md)：半兽人八个动物谱系的初始属性、typed战斗特性、兔裔技能、分页与v28存档边界。
- [`progression/orc_initial_identity.md`](progression/orc_initial_identity.md)：兽人八支的完整特性继承、18岁建卡、短寿年龄标尺与无成长条年龄校验。
- [`progression/trait_system.md`](progression/trait_system.md)：通用 trait 的内容、持久态、合并和战斗投影。
- [`progression/faith_system.md`](progression/faith_system.md)：信仰内容、升阶校验和奖励入队。
- [`progression/fate_runtime.md`](progression/fate_runtime.md)：Fortuna、Misfortune、low-luck 与战斗 fate 事件链。

## 仓库与装备

- [`inventory/warehouse_equipment_module.md`](inventory/warehouse_equipment_module.md)：共享仓库、装备实例与物品使用主链。

## 战斗

- [`battle/runtime_module.md`](battle/runtime_module.md)：战斗模块拓扑、生命周期和世界写回。
- [`battle/unit_state_codec.md`](battle/unit_state_codec.md)：单位根字段单一声明、canonical/detached 投影、strict 解码与 AI exact 边界。
- [`battle/objective_runtime.md`](battle/objective_runtime.md)：正式 BattleEncounter、九种战斗目标、原子终局和 typed outcome。
- [`battle/skill_runtime.md`](battle/skill_runtime.md)：技能内容、可用性、preview、execution 与 AI 共用边界。
- [`battle/equipment_ability_runtime.md`](battle/equipment_ability_runtime.md)：装备能力内容 ABI、战斗投影和 typed action 执行链。
- [`battle/weapon_dice_and_equipment.md`](battle/weapon_dice_and_equipment.md)：武器 profile、武器骰和战斗内换装口径。
- [`battle/ai_score_parameters.md`](battle/ai_score_parameters.md)：当前 AI 评分参数与训练接线。
- [`battle/balance_simulation.md`](battle/balance_simulation.md)：已落地的战斗模拟和调参工具。

## 收录标准

- 文档描述的是当前存在的 owner、数据形状和调用链。
- 文档中的主要文件路径可以在仓库中找到。
- 文档不把计划中的 Phase、未来 schema 或未决方案写成当前事实。
- 细节发生变化时更新对应系统文档；只有所有权、主链或推荐读集变化时才同步修改 `project_context_units.md`。
