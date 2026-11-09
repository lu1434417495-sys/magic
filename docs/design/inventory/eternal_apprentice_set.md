# 永恒学徒 v2：无限之塔·未完之书

本文件记录 `eternal_apprentice_set` 的生产内容。玩法依据已确认的 [v2 方案](../../proposals/inventory/eternal_apprentice_set_prepared_cast_proposal_2026_10_29.md)；旧版“临时研习/镜本两发”提案不代表当前行为。生产作者文件为 `data/configs/json/` 下的 `items/eternal_apprentice_set.json`、`traits/eternal_apprentice_set.json`、`gear_sets/eternal_apprentice_set.json`、`equipment_abilities/eternal_apprentice_set.json` 与 `skills/equipment_eternal_apprentice.json`。

2026-10-30，原并行聊天中的版本归属也由用户明确统一为本 v2；[《未竟之课》v1 稿](../../archive/design/eternal_apprentice_set_detailed_design_v1.md)已归档，[v1 集成检查点](../../reviews/eternal_apprentice_v1_integration_checkpoint_2026_10_29.md)仅保留历史证据。

## 底盘与获取

十个原物品 ID 和槽位保持，覆盖头、身、手、足、披风、项链、两枚戒指、饰品及徽章，不占主副手。基础买价总计 114,000，卖价总计 57,000；新世界唯一池的原始实例为传奇、耐久 200，没有随机词条。主角最高**单职业** rank 达到 12 才符合获取门槛，不累计多个职业等级，不为已有世界补发。职业设计范围为 1–20，当前职业生产配置的自然等级限制仍是独立缺口。

固定合计为护甲 AC+7、最大 HP+40、单件最大 MP+80、移动容量+2。帽与袍的敏捷 AC 上限为 6；实验戒提供六类豁免+1，披风额外意志豁免+2。知识检定通过 `EquipmentExplorationModifierResolver` / `AbilityCheckService` 的同类 replacement group 取最高：单件奥秘+5、自然/宗教+3；三件后奥秘仍为+5，自然/宗教各+4。帽子的观察绑定单独要求模仿之戒有效，帽子的知识检定不依赖戒指。

| 件数 | 生产效果 |
| --- | --- |
| 3 | 奥秘、自然、宗教各+4，同类取最高；正常法术及复现攻击+2、动态 DC+2。 |
| 6 | 最大 MP+20，完整十件最大 MP增量合计100；正常法术及复现 MP消耗减少20%，同类取最高。 |
| 9 | 预习批注每战两次，在合格命令正常算价后将 MP费用再减半，向上取整；没有旧研习/温故独立按钮。 |
| 10 | 正常法术及复现伤害+20%，同类伤害修正取最高；开战满套者以每战两页替代戒指每日一页，并获得三个固定5级工具来源。 |

护手另给法术攻击+1，项链另给动态 DC+1，因此三件以上总计法术攻击+3、动态 DC+3。法术修正沿正式 typed modifier 聚合，不在复制流程重复相乘。

## 单件动作

- 学者袍：每战首次完成实际支付正 MP 的正常法术或复现后获得25临时 HP，180TU。装备内部动作、取消/打断、只罚 AP 的失败不触发；更高临时 HP 池已经存在也消费这次机会。
- 智慧之核项链：智慧闪光，2AP，4格内可见敌人做智力豁免；失败施加本套独立混乱120TU，具 `mental_attack` 类别与 `forced_weapon_confusion`，不增加激活伤害。每日两次，沿正式精神免疫及强制行为规则。
- 实验之戒：稳定实验，1AP，自身恢复最大 HP的20%、AC+2/180TU、移动容量+2/180TU，主动选择一个分支，共用每战一次。
- 无限之书：重读旧页，1AP，自身恢复最大 MP的20%，每日一次；MP未解锁或无可恢复量时不能使用。
- 徽章：共同研读，1AP，每战一次；自身必选，另选2格内至多三名其他存活友方，各获得30临时 HP/180TU。其他友方按当前 HP百分比升序、unit ID ordinal升序决定；自身已有更高临时 HP也占自身名额。

这些固定动作均为内部装备技能，不奖励熟练度或永久成长。固定一等级定义沿当前技能严格 schema保留要求的阈值占位，战斗成长资格由入口禁止。除表列 AP外均无 MP/体力/斗气费用、读条及额外冷却。百分比恢复向下取整并钳制缺口，不复活、不溢出转化。恢复定义只允许固定 MP、最大 HP百分比、最大 MP百分比三种公式中的一种，严格校验拒绝混合或空公式。执行、canonical detached preview、入口门禁和 AI消费同一个计算结果。

实验增益与本套装备临时 HP绑定真实来源，失效清理。徽章 profile 显式设置 `source_bound=true`；通用临时 HP profile 的该选项默认 false，未选择来源绑定的其他装备池继续保留原身份并持续至其自身到期，不因本套清理规则改变生命周期。全部临时 HP沿全局同组替换，袍25与徽章30不能相加。普通复现法术已经施加的灼烧、标记、幻身等采用原法术生命周期，不能按装备增益的清理规则一并删除。

## 观察、模式及一页访问

模仿之戒记录最近四个不同技能；仅本人亲眼看见的其他单位完成的目录普通法术根命令可以观察，友敌皆可，默认6格、帽子8格。自身、复现、装备内部、反应及自动来源不生成观察；完整根命令与反应排空后结算一次，多弹和多目标不会重复记录。队友视野、全局日志和仅定位隐形不替代本人视线及感官。

完整内容图在发布及装备闭包生成时校验模式引用：套装必须存在，资格trait必须由该套装满件阈值授予，模式binding必须来自该套装成员的固定trait；不扩展装备能力局部校验的公共上下文。

开战时满套资格冻结：未满套者用戒指实例每日一页，等级为 `min(观察等级,3)`；满套者用 wearer/set 每战两页，观察上限5级，并可选择固定5级预置。中途凑齐不补发；降到九件暂停满套、清当前满套页而保留模式及已用量，重穿不刷新。该战进入满套模式的戒指实例有战斗占用标记，转交也不能调用每日额度；正式战斗结束才清标记。

目录引用六个真实生产定义，不生成弱化复制版本：

| 技能 | 支持复现等级 | 满套固定工具 |
| --- | --- | --- |
| `mage_cinder_bolt` | 0–5 | 无 |
| `mage_crystal_pike` | 0–5 | 无 |
| `mage_arcane_missile` | 0–5 | 无 |
| `mage_blur` | 0–5 | 5级 |
| `mage_dispel_magic` | 0–5 | 5级 |
| `mage_blink` | 0–5 | 5级 |

准备入口是0AP/MP的内部签页命令，不产生额外正常行动。确认消费当前模式的一页，创建同时最多一份、300TU、一发的权限；浏览、取消不扣，弃置/到期不退款。实际施法沿原等级的 AP/MP/体力/斗气、目标、距离、屏障、读条、冷却及状态；与已学入口共享同技能 ID冷却。三个预置入口共享两页，不是各自额外发放。

费用正式提交才消费一发及可选预习；提交前失败、仅罚 AP失败均保留。合法付费的读条不因页面后来到期或用尽而取消；死亡、戒指或必要满套来源失效仍取消 pending复现。复现进入正常法术 modifier，独立 origin贯穿直接、延迟、状态贡献及派生动作，禁止再次观察及该复现的全部熟练度/永久成长；正常贡献不受临时贡献污染。

日用次数由真实实例保存并战后写回；观察、页、战斗模式与预习账本仅在战斗状态中维护，不写入永久已学技能。clone、detached preview、AI、敌方装备投影及runtime handoff应保留完整战斗态且不共享可变列表。

## 验证边界

2026-10-30 版本确认后再次检查当前工作树：`dotnet build magic.csproj --no-restore` 退出0，0警告、0错误；`run_eternal_apprentice_content_regression`、`run_temporary_skill_runtime_regression`、`run_prepared_spell_runtime_regression` 使用 `tests/run_regression_suite.py --fail-on-output-error --lifecycle-correctness` 串行复验，三项均正常退出0，确认内容加载、临时签页/复现及预习费用流程。下面23项与原生画面的记录属于2026-10-29 v2落地轮次，并非本次全部重跑。

2026-10-29，本轮最终 `dotnet build magic.csproj --no-restore` 正常退出0，0警告、0错误。装备能力 JSON schema 已通过正式导出 runner 更新，退出0。本轮共执行23个不同的聚焦 runner，均已完成并正常退出0；采用 `tests/run_regression_suite.py --fail-on-output-error` 串行执行，修复后重跑受影响的10项。

| Runner | 本轮断言范围 |
| --- | --- |
| `tests/progression/schema/run_eternal_apprentice_content_regression.cs` | 生产加载、底盘/阈值/知识最高、六观察与三预置、单件次数、恢复严格公式及取整/钳制。 |
| `tests/equipment/run_eternal_apprentice_acquisition_regression.cs` | 新世界十个原始唯一实例、传奇/200耐久、最高单职业rank12门槛。 |
| `tests/battle_runtime/runtime/run_eternal_apprentice_actions_regression.cs` | 真实命令与detached preview的百分比恢复、实验分支/来源清理、纯混乱、徽章自身及三友选择/清理、5级单发页与伪造授权拒绝。 |
| `tests/runtime/facade/run_eternal_apprentice_usage_persistence_regression.cs` | 戒指/书/项链正式消费、facade结算写回、磁盘重载、同日原实例重装与次日额度；预置观察事实而非自然观察。 |

其余通过的聚焦验证分为三组：

- 临时技能8项：`run_temporary_skill_runtime_regression`、`run_temporary_skill_catalog_regression`、`run_temporary_skill_pending_origin_regression`、`run_temporary_skill_progression_regression`、`run_temporary_skill_discard_regression`、`run_temporary_skill_state_schema_regression`、`run_temporary_skill_ai_regression`、`run_temporary_skill_hud_regression`。目录测试实际执行六法术各0–5级及 typed violet 屏障破除；当前六个正式法术均为即时施法，pending 测试使用明确标注的已付费 continuation fixture验证到期、来源和冻结等级，不冒充正式读条法术旅程。
- 预习与施法完成7项：`run_prepared_spell_runtime_regression`、`run_prepared_spell_ai_regression`、`run_prepared_spell_hud_cost_regression`、`run_equipment_spell_preparation_schema_regression`、`run_equipment_spell_completion_guard_regression`、`run_equipment_spell_root_completion_regression`、`run_equipment_spell_option_ui_regression`。覆盖折后可支付性、独立选项并存、总槽位费用取整、页面与额度消费、来源解绑、较强临时HP仍消耗首发机会，以及单位/多单位/地面AI候选。
- 相邻共用路径4项：`run_equipment_spell_modifiers_regression`、`run_equipment_ability_content_registry_regression`、`run_barrier_geometry_contract_regression`、`run_equipment_temporary_hp_rescue_regression`。来源绑定使用显式 `source_bound`，默认false保留已有装备池持续至到期的语义，徽章显式开启；同时验证绑定池清理和非绑定池保留。

原生 Godot 4.6.2 Vulkan / Forward+另行运行并检查了两张生产 HUD 场景截图：1280×720的独立预习开关与额外伤害选项并存，1920×1080的临时幻身术提示显示5级、1AP/40MP、160TU冷却、剩余1发、300TU有效期和免费弃置。两个原生 runner均PASS、退出0。它们使用受控fixture，不等同自然获取旅程。临时目录清理及缩小范围后的逐文件删除均被自动审批拒绝，工具仅返回 `blocked by policy`；本轮截图、日志和临时脚本仍留在 `%TEMP%\magic-animation\eternal-apprentice-v2-20261029\`，未进入仓库。

未运行全量 routine suite、独立 lifecycle-correctness 模式、BattleSim平衡或自然 rank12–20旅程。职业设计上限20与当前自然等级配置缺口仍须区分；本轮证明正式内容与所列运行合同，不能据此声称完整胜率或长期资源平衡已验收。
