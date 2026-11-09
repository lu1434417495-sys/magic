# 黄沙伏影·蝎后之刺：当前实现

> 2026-11-02，Set 22，`desert_scorpion_set`。按[沙漠蝎刺v2](../../proposals/inventory/desert_scorpion_set_detailed_design.md)接入生产；本次构建、回归与原生验收记录见文末。

## 内容与使用者

十件世界唯一传奇，主适配敏捷近战盗贼，次适配有接敌手段的敏捷战士。远程、法术、装备授予攻击、召唤物、反击、借机攻击与DOT不领取核心伏击包。职业设计范围为1–20级，本套推荐12–20级；当前生产职业`max_rank=5`的自然成长缺口未由本套补齐。

正式内容位于 `data/configs/json/{items,traits,gear_sets,equipment_abilities}/desert_scorpion_set.json` 与 `skills/equipment_desert_scorpion.json`。十件沿既有ID和槽位，总基础价116,000；不占主副手，头/身体的敏捷AC上限4。静态底盘为护甲AC+10、移动容量+2、HP+5、MP+10，火/毒半抗各只取一次。戒指与六件的命中+1走typed装备攻击检定查询，不使用旧作者稿的`attack_bonus`占位属性。

新档在唯一池登记十件稳定实例；商店/掉落取出需正式主角最高单职业rank≥12。既有世界不补发，实例不因买卖、转交或装备刷新而重建。

## 套装阈值

| 件数 | 当前内容 |
|---:|---|
| 2 | 火伤减半，隐匿检定+2；与斗篷的+2相加 |
| 3 | 未被目标察觉时，自己的正常近战主段首次命中附加2D6毒；本包实际毒HP损失且目标存活时，体质豁免失败中毒60 TU |
| 6 | 命中+1；伏击替换为4D6＋非负敏捷调整值；人物总等级17起改为5D6＋同一调整值 |
| 9 | 起手已中毒目标近战命中再+1；合格普通近战命中产生一次至多两格撤步，60 TU生成冷却；必须包含徽章 |
| 10 | 徽章藏刺0 AP；成功撤步后真实落点留半径1格沙幕120 TU；本套伏击包穿透毒半抗。另有0 AP、每战两次、120 TU冷却的蓄刺，下一次合格伏击替换为8D6＋敏捷；同一豁免失败中毒120 TU并麻痹30 TU |

所有毒刺包以`scorpion_opener_die`整包取最高，不逐档叠加；毒骰和敏捷固定项不暴击翻倍。三/六/增强包每正常行动最多一次，多段、目标与后续命令共享；未命中不领，首次合格命中即领，免疫/护盾挡完也不改送另一目标。

“17级”读人物总等级`CharacterLevel`；获取门槛读主角最高单职业rank。两种等级来源不混算。

## 单件入口

| 装备 | 正式行为 |
|---|---|
| 头巾 | 护甲AC+2、火半抗 |
| 鳞甲 | 护甲AC+5、火半抗；相邻敌方原生近战命中且整包实际HP损失，佩戴者致死仲裁后存活才反毒1D6；每攻击者120 TU |
| 手套 | 护甲AC+1、巧手+2；主手空时1 AP爪刺，敏捷近战检定，1D6穿刺＋不翻倍2D6毒 |
| 软靴 | 护甲AC+1、移动容量+2；不解除普通行动/移动锁 |
| 斗篷 | 隐匿+2、火半抗；1 AP每战两次扬沙藏刺，同一提交先铺半径1格/60 TU烟，再尝试隐匿120 TU；个人同源识沙 |
| 项链 | HP+5、毒半抗；1 AP每日一次拔毒，自己或相邻存活友方恢复2D8，移除一份可移除`poisoned`来源 |
| 毒牙戒指 | 命中+1、MP+5；1 AP每日一次接触毒刺，敏捷检定，2D6毒；正毒HP损失后豁免失败中毒120 TU |
| 甲壳戒指 | 护甲AC+1、MP+5；1 AP每战一次，受伤且HP≤50%时恢复2D8 |
| 毒囊 | 巧手+2、毒半抗；1 AP每日三次淬刃，120 TU、至多三个根命令首命中1D6毒；已有淬刃时禁止重施 |
| 徽章 | 威吓+2；有正式遮蔽时1 AP藏刺，满套有效费用为0；徽章是套装次数/撤步冷却锚点 |

八个装备按钮均固定1级，不写入永久已学技能，不授予独立熟练度或永久属性成长。原职业攻击的成长仍由其原有事实拥有。

## 沙幕与隐匿

`EquipmentStealthOperationKind.SmokeHide`与typed profile声明先烟后藏刺；两个藏刺入口共享每正常行动一次尝试。检定失败仍消耗本次AP、次数和尝试，保留已铺烟；铺设非法在付费前拒绝。

烟场保留生成者、来源组和子组。有效识沙来源只忽略自己生成且同组的烟幕遮蔽贡献；盟友、转交后的新持有人、外来/异组烟不会取得这份权限。识沙不揭示Unknown单位，不提供反隐形、穿墙或忽略黑暗。来源移除后权限消失，已投烟场按原期限存在。

撤步落沙按每生成者的撤步子组仅保留一片，新片替换旧片；斗篷沙幕不被此子组误清除。

零AP藏刺仍要求自己处于正常可操作阶段且AP>0；当前费用记账不会为零费用动作新增行动锁，也不会清除已有锁。AP耗尽的例外只属于下一节的撤步/跳过阶段。

## 撤步完成阶段

`BattleBonusStepOpportunity`是战斗级typed事实，包含使用者、稳定徽章锚、来源、根命令/首个合格命中身份、冻结目标占格与整包移动配置。产生机会只要求正常基础/已学近战主段真实命中，不依赖伏击、HP伤害或毒状态。

`BattleBonusStepRules`与正式逐格移动共用完整占格、通行、边/屏障、高度与控制规则。每步沿同一正交方向远离命中时冻结目标占格，距离1或2；第二格静态阻断时可以只走第一格。首个实际步行消费机会，原地失败不消费；不扣普通移动点，不重开普通移动。仅这次步行豁免借机攻击，地形接触、途中伤害/控制及后续普通移动的借机规则仍保留。

AP归零或显式结束时，原根反应排空后先进入`ChoosingBonusStep`，只接受撤步/跳过，然后恢复原朝向/结束流程。玩家、地图选择、HUD按钮、Enter/Esc跳过与AI均使用该阶段；它不新建正常行动，不开放任意零AP技能。机会不跨正常行动保留，跳过不退回已经开始的60 TU冷却。

撤步是另一条正式命令，有自己的event batch；不跨输入等待借用原反应context。实际移动记录正式路径表现，反应排空且来源仍有效、本人存活后才在实际终点落沙。死亡、来源丢失、退出、回滚及dispose清理待完成态。

## 伏击包、预览与状态

`BattleAmbushCommandPlan`在揭示前冻结未察觉资格、等级、敏捷项、来源、整包与DC。候选资格与消费预算独立：淬刃不要求未察觉，按根命令机会；高档伏击按正常行动机会；同组替换不让已花伏击额度吞掉仍剩的淬刃。

独立命令包显式声明`ignore_accepted_action_group_consumption=true`，不从“是否未察觉”推导预算；该声明与`once_per_accepted_action=true`互斥。未声明者仍服从同组已消费的行动额度，保留既有暗影伏击的高档消费后不回落规则。

`ObserveHpDamage`只把匹配赢家来源与毒类型的实际HP损失提供给状态完成，不让主物理或其他毒源解锁中毒。完整根结算后复核来源，再用冻结DC经canonical状态/豁免链施加状态；增强的中毒与麻痹共享一次豁免、各自服从状态应用门禁。准备命中消费与毒伤入血门禁分开。

DC沿`caster_spell`正式公式，敏捷为来源属性，额外+2。半抗穿透只携带在本套伏击赢家包，不借给武器原生毒、淬刃、反毒、单件主动或召唤物，不穿透immune、护盾或固定减伤。

完整命令expected分支在自己的detached状态中结算同一豁免，`BattleAmbushStatusPreview`公开目标、入血资格概率、主/附加状态概率及冻结DC，供HUD与AI读取。准备技能只按当前可达、可负担、已知敌人的下一次伏击边际收益估值，避免零AP空开。预览不消费正式RNG、usage、状态或观察事实。

九件撤步预览沿至多八个落点和跳过候选，地形停步使用canonical豁免概率；接触伤害仍为战术估值，不宣称精确模拟整场随机战斗。

## 精准拔毒与持久化

`dispel_required_status_id`是通用精确状态过滤。`poisoned`使用source-scoped刷新，每份来源有独立期限，聚合攻击检定惩罚仍只有−2。拔毒只移除一份具备可移除权限的中毒来源，保留其余中毒、麻痹和受保护来源；满血无可移除中毒时不可用，受伤但未中毒仍可治疗。

来源贡献新增逐份有害/有益驱散权限，clone与严格战斗态codec同步；缺字段的旧诊断payload拒绝读取，不加入兼容回退。此对象处于战斗状态/AI/headless投影边界，未进入正式party/world磁盘快照，因此未改变玩家SaveVersion。

每日额度继续随原装备实例回写保存；每战额度/冷却沿`BattleState`的稳定实例账本，脱装重穿与换持有人不刷新。准备、淬刃、撤步与烟场是战斗态，不新增角色成长或世界存档字段。

## 本次验证

2026-11-02，在当前共享工作树完成：

- `dotnet build magic.csproj --no-restore`：退出0，零警告、零错误；装备能力合同生成检查13个文件一致。
- 19项专项runner全部完成且退出0；统一启用`--fail-on-output-error --lifecycle-correctness`，没有把修复前的失败或只打印PASS的中断运行计为通过。
- `skills`/`equipment_abilities`当前schema已由正式导出入口写出；最终schema导出回归退出0。
- `capture_bonus_step_native.cs`在Godot 4.6.2、Vulkan/Forward+完成3840×2160原生检查，退出0且lifecycle failures=0。已实际检查两张画面：AP耗尽时可用的撤步/跳过入口与完整Enter/Esc提示；真实movement batch播放、正式同步回调之后，角色位于两格外终点，落点沙幕可见，撤步入口消失并恢复结束面向。捕获使用构造战斗夹具与正式`BattleMapPanel`，不等同于完整玩家旅程。

专项范围：

| 分组 | 实际通过的runner |
|---|---|
| 内容与获取（5） | `run_desert_scorpion_content_regression`、`run_desert_scorpion_acquisition_regression`、`run_content_json_schema_export_regression`、`run_skill_json_directory_round_trip_regression`、`run_equipment_json_optional_defaults_regression` |
| 新套装机制（6） | `run_desert_scorpion_actions_regression`、`run_equipment_smoke_hide_regression`、`run_scorpion_ambush_completion_regression`、`run_scorpion_precise_antidote_regression`、`run_retaliation_actual_hp_loss_regression`、`run_bonus_step_regression` |
| 相邻战斗规则（4） | `run_equipment_ambush_regression`、`run_battle_concealment_regression`、`run_battle_status_source_contribution_regression`、`run_vipers_kiss_set_regression` |
| AI、摘要与整合（4） | `run_battle_ai_equipment_granted_skill_regression`、`run_battle_ai_mutation_guard_regression`、`run_gear_set_battle_usage_summary_regression`、`run_shadow_assassin_runtime_integration_regression` |

回归同时修正了正式read-view攻击视觉查询的空引用、预览未冻结起手中毒状态，以及既有伏击高档消费后回落低档的预算回归。AI mutation测试的字段清单补齐当前材质/成长属性，保留全部检测断言；本套不修改这些既有生产机制。

未执行完整例行套件、BattleSim、数值平衡校准或自然rank12–20获取/战斗旅程。七个正式职业当前仍为`max_rank=5`，rank12门槛需要后续成长内容接通；本次受控获取回归不消除该实现缺口。

清理限制：本次截图、日志和一次性脚本均在`%TEMP%\magic-animation\desert-scorpion-v2-20261102-01a1999c\`，不在生产改动中。检查后两次清理尝试（限定目录递归删除、逐文件非递归删除）均被工具自动审批以`blocked by policy`拒绝，未提供更具体原因，因此该专用临时目录尚未删除。
