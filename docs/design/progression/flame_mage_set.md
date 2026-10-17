# 灰烬之环·不灭薪火（`flame_mage_set`）

## 当前状态

2026-10-15：采用第二版设计，十件单件、3/6/9/10 门槛、法术修正、灰烬之瓶、原点复生爆发和新档唯一装备注册已进入正式 JSON/C# 链。普通法术与装备内部技能、即时伤害与持续伤害分别按正式来源结算；手动选择、文本命令、预览和 AI 共用同次施法选项。验证结果见文末。

## 正式成员与价格

正式成员位于 `data/configs/json/items/flame_mage_set.json`，总基础价格 105,000，出售总价 52,500；十件均为 `world_unique_equipment`，传奇新档唯一池一次铸造。

## 装备图标

十件装备各自使用独立的透明方形图标。生产 PNG 位于 `assets/main/items/flame_mage_set/`，文件名与完整 `item_id` 一致；正式物品 JSON 保存稳定的内容资产 ID，`data/configs/engine_assets/engine_asset_catalog.tres` 负责把 ID 映射到对应纹理。仓库窗口通过该目录解析当前选中装备，并在 96×96 的保持比例详情框中显示。

图标统一采用灰黑布料/金属、古金包边和橙红薪火；燃烧戒指使用上扬火焰，转化戒指使用环形回流，衣袍与斗篷以袖形和扇形披摆区分。十张源图均为 1254×1254 RGBA PNG，由内置 image_gen 分别生成，实际包含透明像素。[生成提示与文件校验值](../../../assets/main/items/flame_mage_set/prompts.json)随素材保存。纹理启用 mipmap，真实仓库详情图使用 LinearWithMipmaps，避免高分辨率原图缩至小图时产生细碎噪点；相应 `.png.import` 作为文本保留，PNG 仍按仓库规则只存本地媒体并进入日常备份。

| 物品 | 内容资产 ID | PNG |
| --- | --- | --- |
| `armor_flame_mage_head` | `ui.item.flame_mage.head` | [烈焰法师兜帽](../../../assets/main/items/flame_mage_set/armor_flame_mage_head.png) |
| `armor_flame_mage_body` | `ui.item.flame_mage.body` | [烈焰法袍](../../../assets/main/items/flame_mage_set/armor_flame_mage_body.png) |
| `armor_flame_mage_hands` | `ui.item.flame_mage.hands` | [烈焰法师护腕](../../../assets/main/items/flame_mage_set/armor_flame_mage_hands.png) |
| `armor_flame_mage_feet` | `ui.item.flame_mage.feet` | [烈焰法师便鞋](../../../assets/main/items/flame_mage_set/armor_flame_mage_feet.png) |
| `acc_flame_mage_cloak_4` | `ui.item.flame_mage.cloak` | [烈焰法师斗篷](../../../assets/main/items/flame_mage_set/acc_flame_mage_cloak_4.png) |
| `acc_flame_mage_necklace_4` | `ui.item.flame_mage.necklace` | [烈焰法师项链](../../../assets/main/items/flame_mage_set/acc_flame_mage_necklace_4.png) |
| `acc_flame_mage_ring_1_4` | `ui.item.flame_mage.ring_burning` | [烈焰法师戒指·燃烧](../../../assets/main/items/flame_mage_set/acc_flame_mage_ring_1_4.png) |
| `acc_flame_mage_ring_2_4` | `ui.item.flame_mage.ring_conversion` | [烈焰法师戒指·转化](../../../assets/main/items/flame_mage_set/acc_flame_mage_ring_2_4.png) |
| `acc_flame_mage_trinket_4` | `ui.item.flame_mage.ash_bottle` | [烈焰法师灰烬之瓶](../../../assets/main/items/flame_mage_set/acc_flame_mage_trinket_4.png) |
| `acc_flame_mage_badge_4` | `ui.item.flame_mage.badge` | [烈焰法师徽章](../../../assets/main/items/flame_mage_set/acc_flame_mage_badge_4.png) |

`tests/runtime/validation/run_item_icon_asset_catalog_validator_regression.cs` 逐件核对正式物品 ID 与图标资产 ID，并验证所有非空物品图标都能从生产 catalog 解析为 `Texture2D`。`tests/warehouse/run_party_warehouse_window_schema_regression.cs` 的常规用例从正式 `PartyWarehouseService` 与 facade 取得 snapshot，逐件核对十张贴图身份和互异性，检查有效图标切换至无效、空 ID 及关闭重开时不残留旧图。设置仓库外的 `MAGIC_FLAME_SET_ICON_CAPTURE_DIR` 后，另以正式物品目录构造 detached window data，通过生产 `ShowWarehouse` 与选择信号逐件刷新真实仓库详情控件并保存原生截图；常规断言不依赖该变量，也不产生截图。

2026-10-15 图标交付验证：主项目构建 0 警告、0 错误，Godot 资源导入退出 0；图标资产 validator、套装 production content、仓库 window schema 三项回归全部 PASS、进程退出 0、生命周期无失败。仓库回归使用原生 Vulkan 1280×720 窗口，逐件检查实际 96×96 图标、名称/说明与选择高亮；另做 96/48 像素缩略对照。十张正式 PNG 与文本生成记录已保留，临时缩略图、原生截图和日志验收后清理。该证据属于真实控件的受控渲染验证，不等同于自然游玩获取流程或 Windows 导出包验收。

## 机制合同

| 件数 | 当前效果 |
| --- | --- |
| 3 | 火焰伤害减半；普通主动法术命中与动态 DC +1，火系再 +1。 |
| 6 | 法术伤害 +10%，火系改为 +25%；直接火法伤及敌人生命并完成后，获得 120 TU 余烬，下一次直接火法对每个目标首次主火伤附加 2D6。 |
| 9 | 法术 MP 消耗 -10%，火系改为 -20%，正成本向上取整且至少 1；同次主火伤实际伤及至少两个敌人，返还实付 MP 的 25%，至多 12，冷却 120 TU，每战最多 3 次。 |
| 10 | 法术伤害改为 +20%，火系改为 +50%，覆盖六件倍率；自身火法穿透减半抗性，不能穿透免疫；升级同一法袍复生候选。 |

- 3/6/9/10 件分别提供法术命中/DC、火焰后续伤害、MP 减耗/返还、终阶法术伤害与火焰减半穿透。
- 单件兜帽与斗篷各提供正式法术攻击 +1；转化戒指只为主火焰伤害的动态豁免 DC +1，不把火标签扩散到无关控制效果。全套合计普通法术命中 +3 / 动态 DC +1，火法命中 +4 / 主火伤动态 DC +3。
- 护腕在直接火法完成后准备下一次正读条火法减 10 TU、最低 1 TU，持续 120 TU；即时法术不消费准备。当前火球等生产样例为 0 TU，不能把加速算作这些样例的实际收益。
- 戒指的 1D6 是同一命令的可选目标附伤，不额外消耗 AP/MP，每日三次，提交时消费；回焰戒以 1 AP/0 MP 准备 120 TU，每日一次，卸下或失效时清除。下一次敌方正 HP 伤害完整处理后，仍存活时恢复向下取整的 50%，包括非火伤；仅损失 1 HP 时恢复 0 但仍消费准备。
- 法袍只有一个 `flame_mage_phoenix` fatal intercept，每日一次普通致死恢复最大生命 20%，四舍五入且至少 1。十件升级最低恢复量为 10、无旧 30 HP 上限，尝试半径 3 安全传送；单件与满套均在原点产生爆发，共享法袍实例日账本。不能阻挡高优先级处决。
- 便鞋火焰致死后的 `flame_escape` 为每日一次、半径 6 的安全传送。
- 灰烬之瓶为 2 AP/0 MP、范围 6、半径 3、3D10 火焰、敏捷 DC16；原点复生爆发为半径 3、3D6 火焰、同样 DC16。

余烬与护腕准备在失去来源时清除，退款冷却/次数不因换装重置。已提交读条持有独立快照，来源卸下不会重算其强度，完成后来源仍失效则不续准备。既有施法维持规则仍会处理生命减少；卸装造成生命上限收缩时，也可能触发既有维持检查。

燃烧状态的默认伤害类型由 `BattleStatusSemanticTable` 定义为火焰，效果显式指定的其他伤害类型优先。施加时按本次来源 contribution 的实际伤害类型冻结法术倍率与减半穿透；混合火焰/其他类型的来源不会互相覆盖。自然跳伤和提前结算均消费该来源快照。此规则用于新施加或重新施加状态，不后台回填已保存的旧状态。

界面提供“燃烧强化 +1D6（剩余 N 次）”开关，详细说明放在提示中；文本入口为 `battle spell-option <on|off>`。AI 比较携带与不携带该选项的正式伤害评分，仅在增加敌方致死数且不增加友方致死/误伤时使用日次数。

## 明确未生效的旧单件叙事

灰烬瓶的奥秘/调查检定、研究火焰知识优势，徽章的说服/威吓/惩戒，以及斗篷漂浮目前没有正式 producer/consumer。它们未写入弱属性或战斗替代效果，物品描述也明确标为尚未接入。燃烧戒指点燃小物体同样保留为探索能力缺口；当前落地的是随合格施法命令选用的战斗附伤。

## 验证边界

`run_flame_mage_content_regression` 通过正式 progression/item/gear-set registries 与跨表 validator，核对十件固定内容、3/6/9/10 阈值、14 条 binding、法术 modifier 数值、复生/救援结构和三项装备技能。唯一获取回归按当前注册套装目录派生总数，覆盖新档铸造、传奇 200 耐久、仓库转移/overflow、重复请求不复制，以及移除唯一池字段的旧形状存档重载后不补发。战斗集成回归从正式十件实例与生产火球构造 canonical command，覆盖满套 profile、首发/续接余烬、双目标回蓝、折后资源门禁、装备技能隔离及提交后卸装的冻结快照。文本扫描、独立 JSON 导入和仅编译成功仍不作为 Godot 行为证据。

已执行主项目构建（0 警告、0 错误），五份正式内容严格导入（10 items、14 traits、1 gear set、1 ability pack、3 skills，均 0 diagnostics），并由正式 exporter 重生成 equipment ability schema。正式套装集成、法术规则、持续伤害快照、恢复戒指、救援、唯一获取和内容回归均已完整退出 0。受控最大骰/失败豁免条件下，三级火球首发 69、余烬续发 87；没有余烬时不能使用当次新产生的准备。灰烬瓶保持独立 30 点最大骰伤害；卸装后未被打断的已提交探针保持冻结的 45 点伤害。

原生 Godot/Vulkan 的 1280×720 正式 `BattleMapPanel` 已检查开关布局、短文案、选择信号和耗尽隐藏；检查截图已按仓库规则清理。本轮未做职业 1–20 全范围 BattleSim、长时间玩家平衡验收或 4K 界面验收。原点爆发中的多层条件致死预览仍受现有递归深度边界约束，会明确返回 unsupported reason，不宣称完整联合概率展开。

第二版战斗实现阶段共完成 16 项针对性回归，均 PASS、进程退出 0，生命周期报告无失败；其中界面回归使用原生窗口，其余使用 headless。下表列出复跑入口，先构建，再以 `godot --path . --script <路径>` 执行，非界面入口加 `--headless`。AI mutation guard 中主动制造污染的错误输出属于预期负例，最终断言和退出状态通过。

| 范围 | 回归入口 |
| --- | --- |
| 内容与获取 | `tests/progression/schema/run_flame_mage_content_regression.cs`；`tests/equipment/run_flame_mage_unique_acquisition_regression.cs`；`tests/runtime/validation/run_content_json_schema_export_regression.cs` |
| 法术结算 | `tests/battle_runtime/rules/run_equipment_spell_modifiers_regression.cs`；`tests/battle_runtime/runtime/run_flame_mage_set_regression.cs`；`tests/battle_runtime/status/run_battle_status_spell_snapshot_regression.cs`；`tests/battle_runtime/runtime/run_battle_execute_ground_protocol_regression.cs` |
| 恢复与致死处理 | `tests/battle_runtime/runtime/run_equipment_damage_recovery_regression.cs`；`tests/battle_runtime/runtime/run_equipment_rescue_regression.cs`；`tests/battle_runtime/runtime/run_flame_mage_recovery_ring_regression.cs`；`tests/battle_runtime/runtime/run_equipment_fatal_intercept_runtime_regression.cs` |
| 预览与 AI | `tests/battle_runtime/runtime/run_equipment_ability_preview_integrity_regression.cs`；`tests/runtime/facade/run_equipment_spell_selection_regression.cs`；`tests/battle_runtime/ai/run_battle_ai_mutation_guard_regression.cs` |
| 玩家入口 | `tests/battle_runtime/runtime/run_equipment_spell_option_ui_regression.cs`；`tests/text_runtime/commands/run_text_command_parse_regression.cs` |

### 测试缺口补全（2026-10-15 至 2026-10-16）

以下用例补齐套装审查中识别的九类缺口，使用正式定义、状态与命令入口；受控骰点只用于让伤害断言可重复。

| 合同 | 新增或扩展的断言 | 回归入口 |
| --- | --- | --- |
| 燃烧戒指事务 | 预览不耗次数、提交恰好一次、耗尽拒绝、读条中断不退次数、各目标附伤不重复收费 | `tests/battle_runtime/runtime/run_flame_mage_set_regression.cs` |
| 护腕读条 | 正读条 15→5 TU、5→1 TU；报价不消费，提交消费，中断与后续准备按生命周期处理 | 同上 |
| 法术命中 | canonical attack check 实际消费火法 +4、非火法 +3，装备内部技能不继承 | 同上 |
| 持续伤害 | 正式施加时冻结每个来源的倍率与穿透；自然跳伤、提前结算、混合伤害标签、显式标签覆盖及火焰免疫 | `tests/battle_runtime/status/run_battle_status_spell_snapshot_regression.cs`；`tests/battle_runtime/rules/run_status_effect_semantics_regression.cs` |
| 回蓝负例 | 单敌、满 MP、实付不足、护盾吸收与友方伤害不错误消耗返还次数或冷却，后续有效施法仍可返还 | `tests/battle_runtime/rules/run_equipment_spell_modifiers_regression.cs` |
| 复生接续 | 法袍半径 3 无落点后便鞋半径 6 接续；其他保命优先后便鞋仍生效；原点爆发 detached 预览不污染真实状态 | `tests/battle_runtime/runtime/run_equipment_rescue_regression.cs` |
| 日次数持久化 | 战斗消费→正式 writeback→保存载荷往返→重建战斗单位；单件升级十件仍共享次数键，同日耗尽、次日恢复 | `tests/runtime/facade/run_flame_mage_usage_writeback_regression.cs` |
| 玩家与 AI 命令 | 玩家单体/地面/多目标最终命令、真实 facade 火球选择与开关；AI 候选、decision clone、提交、节省次数及评分缓存隔离 | `tests/runtime/facade/run_equipment_spell_selection_regression.cs`；`tests/runtime/facade/run_flame_mage_spell_facade_regression.cs`；`tests/battle_runtime/ai/run_flame_mage_spell_command_ai_regression.cs` |
| 图标绑定与导出 | 正式仓库 snapshot→真实详情控件，逐件纹理身份及十图互异，失效选择清空；Windows 导出包逐件解析正式物品与图标映射 | `tests/warehouse/run_party_warehouse_window_schema_regression.cs`；`tests/export/windows_export_smoke_runner.cs` |

新增持续伤害用例暴露并修复了两处关联问题：省略伤害标签的燃烧效果未取得默认火焰标签；混合来源状态使用 aggregate 标签冻结新来源倍率，导致其火系加成丢失。修复分别位于状态语义默认值与按来源冻结的正式路径，不新增具体套装 ID 分支。

真实 facade 用例另暴露了无显式施法变体的法术在界面刷新时丢失已选装备强化的问题。现保留这类法术的合法选项，仍由技能/单位切换和选项失效路径负责清空。用例先选择正式火球、启用燃烧强化并刷新，再从目标点击提交命令，验证最大骰伤害从 33 增至 39、当日次数恰好消费一次；选择层夹具也接入真实同步回调，避免空刷新替身再次漏掉该问题。

本次补全的最终构建为 0 警告、0 错误。上表涉及的十项常规 runner，以及关联的 `tests/battle_runtime/status/run_battle_status_source_contribution_regression.cs`、`tests/battle_runtime/skills/run_magic_backlash_regression.cs`、`tests/runtime/validation/run_engine_asset_catalog_regression.cs`、`tests/runtime/validation/run_item_icon_asset_catalog_validator_regression.cs` 共十四项，均在当前工作区实际执行并 PASS、进程退出 0；生命周期报告 failures=0，未检测到错误输出。测试先构建，再由 `tests/run_regression_suite.py` 的 `run_one_test` 入口以独立用户目录、120 秒单项超时及 lifecycle correctness 检查串行执行。

Windows 导出通过 `python tests/export/run_windows_export_smoke.py` 的真实导出模板与独立运行目录执行：导出退出 0，success 退出 0；missing_file、missing_entry、type_mismatch 均按预期退出 1 并包含对应拒绝标记，脚本整体退出 0，四场景全部通过。success 已验证包内十个正式物品的准确图标 ID、十张互异的 `Texture2D`，以及全部配置图标的可解析性。

导出验证过程中同时排除了三项阻碍：以 `tools/architecture/.gdignore` 阻止扫描构建工具临时产物；从包中排除 `assets/**/*.json` 的制作记录；为双手剑角色的基础资产建立独立文本资源，消除其与 front_right 共用同一顶层资源的注册冲突，贴图、裁切与脚部锚点保持相同。导出烟雾测试的正式内容数量断言同步为当前的 170 items、324 traits、60 ability packs、6 gear sets、4 recipes。没有放宽资源目录或包内 JSON 的校验。

保存验证覆盖正式载荷序列化往返，不等同于落盘后冷启动加载；仓库常规回归验证控件绑定与清空，不代替新的原生视觉验收。此次补全也不宣称代码行/分支覆盖率或职业全范围平衡结论。
