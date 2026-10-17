# 银月游侠战斗套装落地验收

日期：2026-10-15。范围采用用户确认：先完成完整战斗套装，世界能力后续单独落地。

当前实现说明：[银月游侠·满月狩猎](../design/progression/silvermoon_ranger_combat_set.md)。正式 JSON、装备来源、命令执行、预览与 AI、人工月光、界面及唯一实例获取保存链均已接入。世界感知、月相、星座、传讯与按小时治疗不包含在本次实现中。

## 正式结算证据

测试从正式 ContentSnapshot 创建十件实际装备与远程武器，调用正式命令、伤害和反应结算。固定命中、骰点取最大值，仅用于验证规则；下列数字不是随机实战均值或 DPS：

| 场景 | 断言结果 |
|---|---:|
| 无十件增伤的基线射击 | 8 |
| 十件普通射击 | 28 = 8 × 1.5 + 2D8 最大值 16 |
| 十件白天集火 | 76 = 28 + 6D8 最大值 48 |
| 十件夜间或实际人工月光集火 | 92 = 28 + 8D8 最大值 64 |
| 白天散射，锚点与两名明确预选目标 | 52 / 24 / 24 |
| 固定威力箭技原伤 15 | 十件后 39，包含取整后的主段与一次月辉 |
| 双次射击 | 52，月辉不会随第二次主段重复触发 |

另覆盖：月标由后续独立命令消费；旧标记、月辉、多段主伤与齐射按约定顺序结算；失效或伪造散射目标；原目标死亡；全未命中；光耀免疫；每战三次与换装保留账本；蓄力命令预留、完成与来源丢失释放。

预览复用正式防御结算，验证护盾、免疫、低生命致死截断和概率复苏分支。60 HP 目标的最大值预览中，50% 复苏至 10 HP、50% 死亡，最终加权生命为 5，增强伤害 55 减基线 8，净增量为 47；预览不改变 live HP。AI 使用同一净生命伤害增量并接受状态不变性检查。

初次每日技能验收覆盖月光致盲的固定 DC、豁免半伤、致盲时长、吊坠 +1、装备实例次数序列化与次日恢复。人工月光覆盖固定落点、半径、遮挡、移动/卸装后保留、299/300 TU 到期边界，以及强化集火的实际伤害。原记录将“重叠”提前列为已覆盖，现予以更正；光源重叠与完整离战保存链的补充证据见下节。

唯一装备测试从新游戏池转移实际实例，重复领取失败且不重建副本；通过 CommitRuntimeState、Unload 和 LoadSave 验证身份、词条与耐久。未向旧存档补发，也未增加兼容迁移。

## 执行记录

环境：Windows，Godot 4.6.2 stable Mono。C# 变更后先执行 `dotnet build magic.csproj -nologo -clp:ErrorsOnly`，退出 0，0 警告、0 错误。Godot 逐个串行执行，未与构建共享输出并发。

下列 17 个唯一 headless runner 均 PASS、进程退出 0；shutdown-report 的 requested/effective 为 0、failures 为 0。schema write 与 check 按一个 runner 计数。加上下面的原生 UI runner，共 18 项定向回归通过。

| Runner（仓库相对路径） | 作用 |
|---|---|
| `tests/progression/schema/run_silvermoon_content_regression.cs` | 十件内容、阈值、严格投影 |
| `tests/battle_runtime/rules/run_silvermoon_threshold_rules_regression.cs` | 命中、射程、暴击与档位 |
| `tests/battle_runtime/runtime/run_silvermoon_items_regression.cs` | 单件技能、每日次数、夜间/月光强化 |
| `tests/battle_runtime/runtime/run_silvermoon_ranged_runtime_regression.cs` | 正式伤害、齐射、月标、命令生命周期与预览 |
| `tests/battle_runtime/runtime/run_silvermoon_ranged_preview_fatal_branch_regression.cs` | 概率复苏预览分支 |
| `tests/battle_runtime/terrain/run_battle_local_illumination_regression.cs` | 局部照明与环境护甲 |
| `tests/equipment/run_silvermoon_unique_acquisition_regression.cs` | 唯一实例获取、保存读回 |
| `tests/battle_runtime/ai/run_silvermoon_ranged_ai_regression.cs` | 选项、收益、命中概率与状态纯净性 |
| `tests/battle_runtime/rules/run_attack_policy_parity_regression.cs` | 既有攻击检定一致性 |
| `tests/battle_runtime/runtime/run_equipment_weapon_profile_overlay_regression.cs` | 既有武器投影 |
| `tests/battle_runtime/runtime/run_flame_mage_set_regression.cs` | 既有烈焰套装与内部技能隔离 |
| `tests/battle_runtime/rules/run_equipment_spell_modifiers_regression.cs` | 既有法术修正 |
| `tests/battle_runtime/rules/run_battle_damage_preview_range_contract_regression.cs` | 既有伤害预览范围 |
| `tests/battle_runtime/rules/run_damage_context_typed_regression.cs` | 伤害来源策略 |
| `tests/battle_runtime/runtime/run_equipment_ability_preview_integrity_regression.cs` | 装备预览状态不变性 |
| `tests/battle_runtime/runtime/run_equipment_spell_option_ui_regression.cs` | 共享 header 布局变更后的既有法术选项 UI |
| `tests/runtime/validation/run_content_json_schema_export_regression.cs` | equipment_abilities / skills schema 导出及最终一致性 |

常规命令为 `godot --headless --path . --script <runner>`。schema 先以 `-- --write-domains=equipment_abilities,skills` 更新，再不带写入参数验证。

## 原生界面

原生 runner 为 `tests/battle_runtime/runtime/run_silvermoon_ranged_option_ui_regression.cs`，使用正式 BattleMapPanel、棋盘和 hover 投影，齐射选项由可控 typed fixture 提供。以 `godot --path . --script <runner>` 在 Vulkan / Forward+、1280×720 下运行，PASS、退出 0，生命周期 failures 为 0。

首次截图暴露了仅检查视口边界无法识别的按钮文字截断。已修正正式 HUD 宽度计算，使可见选项行和 header 的最小宽度参与布局，并增加实际控件宽度断言。最终截图经人工检查：`+50% · 月辉 2D8 · 剩余 2/战 · 强化`、`集火 8D8`、`[当前] 散射 4D8/目标`、`确认散射 (2/2)` 均完整可读；按钮在视口内。正式棋盘显示经遮挡裁剪的月光区域，hover 投影断言覆盖固定光源、半径 3 与剩余 180 TU。该原生检查不代表完整玩家存档操作流程验收。

## 证据边界

这是正式内容和运行时的定向验收，不是全量例行回归、完整玩家流程或新的随机平衡报告。此前 1,152 场战斗属于候选原型实验，不能替代此次正式实现证据。上述战斗机制验收不包含新装备插画或技能动画，后续装备图标验收见下节。临时测试日志与原生截图仅用于本次检查，按仓库规则检查后清理；本页保留命令、结果与边界。

## 同日后续：装备图标设计与绑定

按用户“设计装备图标并绑定”的指示，使用内置 image_gen 分别生成十张独立图标，保存到 `assets/main/items/silvermoon_ranger/`，完整提示词与来源文件名保存在同目录的 `generation.json`。每张 PNG 均为 1254×1254、Format32bppArgb，含真实透明像素且角落 alpha 为 0；正式文件与生成源 SHA256 一致。没有修改战斗数值。

十个 `item.silvermoon_ranger.*` ID 经正式 items JSON、ContentSnapshot、engine asset catalog 和 PartyWarehouseWindow 绑定到十张不同 Texture2D。共享目录中同时存在的烈焰图标改动予以保留：正式非空图标现在为 110 个原默认图标、10 个烈焰图标、10 个银月图标。

C# 最终构建退出 0、0 警告、0 错误。以下三项检查均 PASS、退出 0，shutdown-report 的 requested/effective/failures 均为 0：

- `godot --headless --path . --script tests/runtime/validation/run_item_icon_asset_catalog_validator_regression.cs`
- `godot --headless --path . --script tests/warehouse/run_party_warehouse_window_schema_regression.cs`
- `godot --path . --script tests/warehouse/run_silvermoon_item_icons_native_regression.cs`

原生 Vulkan 1280×720 检查逐项选择十件装备，验证正式仓库详情实际加载各自 canonical 纹理。首次尺寸断言把 96×96 外框误当作内贴图尺寸，核实主题四边各 1 px 后，修正为外框 96×96、内贴图 94×94 且完整包含；生产 UI 无需改动。已人工查看整套 96 px 总览及正式仓库详情，确认透明背景、完整轮廓和小尺寸区分：两枚戒指为弯月圆石/星芒蓝石，项链有完整链环，吊坠为竖向泪滴晶体。

原生测试使用正式内容与 detached 窗口快照，未创建或修改玩家存档。PNG 作为正式媒体保留在磁盘并遵循仓库媒体备份规则，不加入 Git；本次临时截图和日志检查后清理。

## 同日后续：补全战斗套装测试用例

按用户“补全测试用例”的指示，补齐此前审计确认的核心自动化缺口。本轮只新增或扩展测试及本记录，没有修改生产规则、数值或媒体。

| Runner | 本轮新增的行为证据 |
|---|---|
| `tests/runtime/facade/run_silvermoon_ranged_selection_regression.cs` | 正式 selection → runtime preview/issue：集火目标提交、散射锚点与次目标选择/取消/确认、实际 HP 与扣次；逐级取消、切换技能、装备投影失效、换战清理 |
| `tests/battle_runtime/ai/run_silvermoon_ranged_ai_regression.cs` | 真实 SelectBest 与 action definition → evaluator → final command → commit → execution；排除友军和半径外次目标，有收益选择散射，无额外击杀收益时保留次数，决策不改变 live 状态 |
| `tests/battle_runtime/runtime/run_silvermoon_ranged_lifecycle_regression.cs` | 原攻击实际轨道法珠反应 → 月标 → 齐射顺序；反应击倒源时释放 reservation；正式写回同一角色后再开战，quota/mark/cooldown 均重置；月标 60/120 TU 边界；强化散射逐目标预览与实际伤害；排除来源与自伤/友伤的 typed runtime 门禁 |
| `tests/runtime/facade/run_silvermoon_daily_usage_persistence_regression.cs` | 两项每日技能实际使用 → facade 离战写回并保存 → 卸载/磁盘读档 → 正式 ally factory 和技能可用性查询；同日耗尽、次日恢复；最终保存失败保留战斗锁和原账本，重试后各记一次 |
| `tests/battle_runtime/runtime/run_silvermoon_items_regression.cs` | 豁免成功仍扣每日次数；非法人工月光不扣 AP/次数、不生成场；正式链甲与斗篷在多格占地上的环境 AC、取高值、换装和到期；半径外及斜向曼哈顿边界 |
| `tests/battle_runtime/terrain/run_battle_local_illumination_regression.cs` | 正式人工月光效果的双源重叠、不叠加 AC/半径、不刷新另一光源寿命，先到期后由仍有效光源继续照亮，全部到期后失效 |

强化散射固定最大骰结果为锚点 60、两名次目标各 32；锚点相对无套装基础伤害 8 的预览净增量为 52，两名次目标各为 32，整次命令仅扣一次共享额度。夜晚与真实人工月光两条条件分别执行。

最终 `dotnet build magic.csproj -nologo -v:minimal` 退出 0，0 警告、0 错误。上表 6 个不同 runner 均在其最终源码编译后串行执行，全部 PASS、退出 0；每项 shutdown-report 的 requested/effective/failures 均为 0。逐项使用以下命令，`<runner-file-name>` 对应上表文件名，日志写入本任务系统临时目录：

```powershell
python tests/run_regression_suite.py --pattern <runner-file-name> --fail-on-output-error --lifecycle-correctness --log-file <temporary-log-path>
```

补测时修正了三处测试夹具问题：卸下斗篷同时改变固定 AC，环境加成应比较同装备基线；正式内容测试须等待进程内容初始化；换装后须沿正式 owner 刷新装备能力投影。没有为通过断言修改生产行为。

边界：手动操作覆盖 selection 与 runtime 的集成，未新增真实鼠标键盘输入的 application E2E；排除伤害来源用 typed runtime 门禁验证，反应排序另有真实反应执行证据。持久化使用独立 GUID 测试存档，结束时清理并断言目录不存在，未触及玩家存档。此次没有重跑全量例行回归、图标原生验收或随机平衡模拟，也不提供代码行/分支覆盖率百分比。世界能力仍不在本次范围内。临时日志检查后清理。
