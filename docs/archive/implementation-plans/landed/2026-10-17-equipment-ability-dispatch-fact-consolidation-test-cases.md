# 装备能力收敛测试用例设计

日期：2026-10-17，2026-10-18 补阶段 1、2 状态，2026-10-19 补阶段 3a、3b 与类型化合同状态，2026-10-20 补阶段 4 状态。状态：测试设计；阶段 0a 用例与阶段 0b 用例（S05 除外）已编写并执行，阶段 1 的读取顺序与共享算术用例、阶段 2 的 D13 修正反例、阶段 3a 的 C01–C08、阶段 3b 的 F01–F03/F05–F08/F10/F11、阶段 4 的 C09–C13 与 G01–G04 已编写并执行；2026-10-20 补写并执行 D07、D09、D11、S05（D11 的 handler registry 子项不适用），见末尾状态表。2026-10-25 归档时补 C06 的 availability 来源绑定状态条件，并记录既有失败的后续定位，见“2026-10-25 归档复核”。

对应[收敛方案](2026-10-17-equipment-ability-dispatch-fact-consolidation.md)与[独立审查 R1–R10](../../../reviews/2026-10-17_equipment_ability_consolidation_independent_review.md)。本设计以当前工作区的源码、现有 runner 和 fixture 为依据；现有源码仍包含未提交修改。下文的“旧实现预期”均为静态推断，不能当作本轮测试结果。

共享工作区在本轮设计期间发生源码更新，本任务未修改生产代码。初次service为3,820行、SHA-256前缀`2afad47e137d`；收尾复核为4,122行、`34c190000b30`，出现unit-enter-radius与action target解析入口。evaluator由`28af7fad990c`变为`bacf4f257077`；usage仍为`2b7202ece698`。主方案保留原统计快照，测试基线实施时需记录实际revision/dirty范围，不能仅使用HEAD或旧行号作为版本标识。

## 用例分类和验收口径

- **B（行为基线）**：预期旧实现能够满足，必须先实际运行并锁定可观察结果，再用于阶段 1/2 等价迁移。若实际失败，先定位基线或 fixture，不能直接调整成新实现的结果。
- **S（语义修复）**：目标结果与已发现的旧分支不一致，先证明用例在旧实现暴露差异，再由阶段 0b/3 修复。不得把旧错误写成长期通过预期。
- **N（新增合同/工具）**：依赖尚不存在的三态 API、支持合同或生成器；阶段 0 只能确定输入和 oracle，待对应入口落地后执行，不能声称旧实现已运行失败。

同一参数化组可同时含正常 B 行与异常 S/N 行。表中的阶段表示首次要求通过的阶段；已经通过的相关用例在后续触及同一行为时继续使用，不每轮扩大到全量套件。

标为 **B†** 的用例仅用于阶段 0–2 记录“当前接受但后续将拒绝”的输入，例如 fatal success condition、无消费者 outcome 或未知 mode。阶段 3 改为对应的发布拒绝/新语义断言，不继续要求旧行为通过，也不为维持测试添加兼容分支。

测试保护的是选择结果、数值/状态、取样归属、返回值、发布拒绝、batch 表现和不可变性。不能以 enum 数量、handler 表长度、源码字符串出现次数或读取私有缓存布局代替行为断言。小型顺序 oracle 直接写出期望的 action/event id 序列，不再实现一套生产排序、condition evaluator 或 validator。

## 公共 fixture 与隔离

| 需求 | 既有入口与使用约束 |
|---|---|
| 最小战斗 | `BattleTestFixture.CreateFlatBattle`、`BattleUnitTestBuilder.WithVitals/WithAttribute/WithResources`；按用例显式给 HP/max HP、AP、坐标和装备，不依赖 helper 默认值 |
| 正式内容 | 通过 process `ContentSnapshot` 或正式 JSON/import registry 注入；合成绑定只用于测试组合，不向 production JSON 增加测试 ID |
| 同步反应根 | `BattleReactionRootTestHelper.ExecuteInReactionRoot` / `ExecuteLogicalAttack`，保留真实 origin、boundary 和 caller batch；不直接调用私有 handler |
| 随机控制 | service 的 `ConfigureRollGateValuesForTests`、`ConfigureAbilityCheckRollValuesForTests`、`ConfigureFatalRecoveryValuesForTests`；真实 RNG 使用 `TrueRandomSeedService.ConfigureDeterministicForTests`，在 finally 清理 |
| preview 不变性 | 复用既有 `BattleAiMutationSnapshot` 及 preview runner 的状态 oracle；队列是否消费通过后续正式动作的可观察 roll 证明，不读取队列内部长度 |
| 手动选择 | 实例化真实 `GameRuntimeBattleSelection` 并 `Setup` typed port；port 转发真实 runtime 的 preview/commit，不能直接返回预设可用性 |
| 内容/CLI | 内存 source reader 或 `TemporaryDirectory` 中的 JSON；通过正式 parser/domain/registry/CLI，保留真实模板合并与诊断路径 |
| 生成器 | 拟提供显式 `--repo-root <temp-root>`，所有破坏性 fixture 和 `--write` 只使用 `TemporaryDirectory`；生产 targets 仍固定解析真实仓库根并只执行 `--check` |
| 清理 | C# runner 使用 `LifecycleTestSceneTree`、`TestHarness`、`RequestTestExit`；需要内容/runtime 的 runner 使用 `RunAfterProcessStartup`。owned fixture/preview/registry 在 finally 释放，不加手动 GC/finalizer drain |

每个 case 使用新的 fixture 或明确恢复初始状态。不同预期的 preview 与 commit 对照使用同源、互不共享可变状态的 fixture；测试不得自己复制一套战斗投影算法。共享 helper 只有在至少两个用例组实际复用时再提取。

合成状态的合法最大层数显式设为足以容纳用例输入（例如64），关闭与目标无关的到期/免疫/减伤；普通技能与装备条件对照保证AP、stamina、cooldown、目标距离等前置条件满足。负例一次只破坏目标条件，避免被无关门禁遮住。

本轮新增的reaction/action cooldown也须在非cooldown用例中显式设`CooldownTu=0`并使用默认once scope，尤其D04的gate/outcome基线；不让新增门禁改变受测取样次数。

对于随机顺序用例，优先使用 fixed flat damage、受控 gate 和显式 outcome 区间。仅当测试真实 RNG 不被 preview 推进时，比较“同 seed 无 preview 的下一次取样”与“同 seed 有 preview 的下一次取样”，不硬编码与 RNG 实现无关的骰子数列。

## 分派、时序和 preview 用例

下文 `DISPATCH` 指拟新增 `tests/battle_runtime/runtime/run_equipment_ability_dispatch_contract_regression.cs`。方法名均是实施建议，不表示已经存在。生产 kind 的字符串只用于构造边界 fixture；正式 Definition 与执行入口随方案迁为 typed kind。

### EA-D01：binding 排序和内部 authored 顺序

- **阶段 0a / B；DISPATCH：`TestBindingOrderAndAuthoredReactionOrder`。** source 带 `sort_token`。`binding.z` 有不匹配的 TurnEnd reaction，priority=-20；另有匹配 OnHit reaction，priority=50，消费 token。`binding.a` 的匹配 reaction priority=0，持有 token 才施加 `a_ran`。
- 调用 `ResolveAfterHit`，预期无 `a_ran`：binding 排序取全部 reactions 的最小 priority。第二个 fixture 让 `binding.a/b` 的最小 priority 相同、token=1；a消费token，b仅在token仍存在时施加`b_ran`，预期token=0且无`b_ran`，证明ordinal较小的a先执行。
- 同一 binding 再配置两个都匹配的 reaction：authored 第一条 priority=50 执行 state `set 2`，第二条 priority=-10 执行 `add 3`，预期为 5，不能按 reaction priority 重排为 2。不读取排序器内部集合。

### EA-D02：候选在当前事件固定，下一事件重新收集

- **阶段 0a / B；DISPATCH：`TestActiveCandidatesStayFixedWithinEvent`。** status-activated binding 的激活状态为 `armed`；同一 reaction 先清除 source 的 armed，再施加 `snapshot_completed`。
- 第一次 `ResolveAfterHit` 应清除 armed 且产生 completed。清除 completed 后再次触发，无 completed。结合 EA-F09，分别保护“来源候选固定”和“每个 action 的实时 fact 重读”，不能把两者合成整轮状态快照。

### EA-D03：forced 值、outcome 抽样和执行顺序

- **阶段 0a / B；DISPATCH：`TestForcedRollOwnershipAndOutcomeOrdering`。** reaction gate 与普通 action gate 均为 D100≤50，事件 `ForcedRollValue=40`，通用队列 `[2,100]`；outcome 用 D2，entry 2 有一个 action。
- `ResolveAfterHit` 的 typed roll 记录应依次为 reaction=40/pass、outcome=2/matched、普通 action=40/pass；两类 action 均执行。随后直接用既有 `RollGatePasses` 探针得到 100/fail，证明 outcome 消费队列，显式 forced 值可复用。
- 独立子例：普通 action `order_state set 2`，已选 outcome action `add 3`，最终为 5。以此区分“先抽 outcome、后执行普通 actions、最后执行 outcome actions”；不观察私有 helper 调用。

### EA-D04：AttackCheck 试点不改变 gate 和 outcome 能力

- **阶段 0a/2 / B；无消费者 outcome 子例为 B†。** 扩展 `run_smiths_regret_weapon_ability_regression.cs`，建议方法 `TestAttackCheckDirectActionPolicy`。
- 经 `BattleDamageResolver.ResolveAttackEffects` 的真实 weapon-damage 路径触发；reaction gate 与 state action gate 取队列 `[1,1,73]`的前两项，state 设为 7；另一个无 gate action 从 `attack_token` 的 2 层消费 1 层。预期 state=7、token=1。独立 fixture只注入`[100]`，两个action都不执行。
- B† 子例附 outcome marker，当前必须不生效；结束后`RollGatePasses(D100≤50)`探针仍读73/fail，才证明没有抽outcome。阶段 3a 用 EA-C06 的发布拒绝取代该子例，不为保持旧测试开放 AttackCheck outcome。

### EA-D05：TurnEnd 返回值和状态清理次序

- **阶段 0a/2 / B。** 扩展 `run_eternity_edge_weapon_ability_regression.cs`，`TestTurnEndReturnAndCleanupOrder`。
- 三个新 fixture：state 已为 1，再 `set 1`，直接 `ResolveTurnEnd` 仍返回 true；仅消费不存在的 status 返回 false；带正常回合后消耗标记的 `turn_token`，TurnEnd reaction 在 token 存在时把 state 设为 9。
- 最后一例经真实`IssueCommand(Wait)`再`IssueCommand(ConfirmFacing)`完成回合，断言后者返回的batch：state=9、token已消失、含source changed-unit。TurnEnd发生在确认朝向时，不能检查前一个Wait batch。固定equipment TurnEnd先于正常状态消耗；不将返回值统一替换为底层mutation是否改值。

### EA-D06：同步嵌套击杀、父子表现与一次掉落

- **阶段 0a/2 / B；DISPATCH：`TestNestedKillSharesBatchAndCollectsLootOnce`。** 使用Glory Curtain Call的正式OnKill立即攻击路径，source一击击杀HP=1的A，追击相邻HP=1的B；在source半径6内另放4个存活盟友，使A死亡后B+4盟友满足nearby_unit_count≥5。source显式带`facing_locked(lock_facing=true)`，获得真实近战capture；A/B分别配置不同item、quantity=1的确定掉落。通过真实IssueCommand触发并结束战斗。
- 同一batch含A/B changed-unit，只有一个父melee presentation，无重复嵌套melee replay；父participant timeline的Contact中B仍活，Terminal中B死亡。普通嵌套近战被聚合到父时间线，不能要求它另出现在FollowUps。最终`BattleResolutionResult.loot_entries`中两种物品各1，无重复结算。
- 用保留存活敌人的第二 fixture，在正确 reaction boundary 中重复提交同一已死 A 的 `CollectDefeatedUnitLoot`，最后结束战斗，仍只有一份 A 掉落。不读取 `_looted_defeated_unit_ids`、私有 loot 容器或递归深度。复用 Glory/Butcher 的生产搭建模式及 participant playback 的断言形式。

### EA-D07：附加伤害骰只进入 canonical 伤害一次

- **阶段 2 / B。** 扩展 `run_equipment_direct_effect_bonus_dice_regression.cs`，`TestCanonicalWeaponDamageCountsEquipmentDiceOnce`。
- weapon 主伤害固定 1D1=1；装备 `add_damage_dice` 固定 1D1+2=3；目标 HP=20，无抗性、减伤、暴击或其他附伤。经 `ResolveAttackEffects`，预期 HP=16，主 `DamageEventResult.BonusDamageDice.Total=3`，不存在第二个装备附伤段。
- 这保护 query/commit 防重。测试不能只检查某个内部 `ApplyDamageDiceActions` 开关。

### EA-D08：fatal 保留专用 policy 和 owner/target 角色

- **阶段 0a/2 / B；非法字段子例 B†。** 扩展 `run_equipment_fatal_intercept_runtime_regression.cs`，`TestFatalSuccessUsesRescuedOwnerAndDedicatedPolicy`。
- 受救者max HP=100，攻击者为另一单位；intercept保证成功并恢复25%。合法success action明确`TargetSelector="source"`，给受救者加`fatal_saved`，预期HP=25、状态只落在受救者，攻击者不获得状态。fatal将受救者映射为action source，不能依赖selector默认值。
- 显式关闭本轮新增rescue扩展：`UpgradeTraitId=""`、`OriginBurstSkillId=""`、`RecoveryMinimumHp=0`，binding无`RescueRelocations`。success action之前不能发生无关传送/爆发，避免遮住角色断言。
- B† 子例给 success action 附永假 condition 和 D100≤1 gate，通用队列首值100。当前仍施加状态，后续 gate 探针仍读到100。阶段3a将这两个非法字段分别替换为 EA-C03/C04 拒绝，不继续执行非法输入。

### EA-D09：preview 的分支、概率、usage 和正式队列隔离

- **阶段 2 / B。** 扩展 `run_equipment_ability_preview_integrity_regression.cs`，沿用其 finalized/fatal/save-branch fixture。
- preview fixture沿既有`TestFinalizedPreviewDoesNotRollAndReportsUnsupportedSkills`：50% finalized reaction包含状态action和当前明确unsupported的ground trigger skill。连续两次`PreviewDamageEffectTyped`，保持5000bp conditional、非guaranteed及unsupported reason，结果一致，canonical HP/status/AP、usage/per-battle state等snapshot不变。
- 另建只含apply_status的50% binding、通用队列`[100,1]`，连续preview后两次正式执行：第一次100/fail且无状态，第二次1/pass且有状态。不要在成功commit的队列测试中执行ground skill，以免它的额外伤害/死亡/嵌套finalized污染取样oracle。
- 复用既有 fatal 两条 save branch 用例：各分支独立推进 usage，共享 working set 内后续 effect 能看见该分支的使用记录，canonical usage 不变；确定 fatal projection 不递归无限触发。不得用一个 `IsPreview` bool 的测试替代三类结果。

### EA-D10：不同随机入口不能被公共 runner 合并

- **阶段 0a/2 / B；DISPATCH：`TestGateRecoveryAndAbilityCheckQueuesStayIndependent`。** 通用gate、fatal recovery、能力检定分别注入`[7]`、`[3]`、`[19]`；复用Mountainbreaker的`TestLeylineAnchorTriggersFromRealWeaponDamage`搭建地形检定，Strength modifier=4。
- 依次触发gate、地形能力检定、骰子恢复：gate roll=7，能力检定natural19+4=23、broken ground恰1且move_cost_delta=1，恢复骰结果3。max HP=100的25%恢复子例不消费recovery队列，之后骰子恢复仍为3。这验证三条专用入口/队列，不赋予RngStream独立随机源含义；若经内容发布构造，stream字段仍须符合既有词汇。
- 再以两个独立 fixture 使用同 seed：一组先 preview 后 commit，另一组直接 commit，下一次正式结果一致。仅比较同实现的控制/实验组，不硬编码 PRNG 序列或声称 stream 标签代表独立随机源。

### EA-D11：非主分派消费者和资源生命周期

**阶段1/2 / B。** 保留以下既有方法的明确oracle，仅给command bridge和新增registry寿命补缺失断言；不用catalog集合相等替代玩法结果。

| 现有runner / 方法 | 输入与预期 |
|---|---|
| `run_ravenplume_weapon_ability_regression.cs::TestRavenplumeCrowModifiersAndFeastUseLivingCrowCount` | 12次OnKill→同owner/binding/state的living crows=12；敌攻holder的Raven Cover=-4，holder攻击Crow Clamor=+2；Crow Feast后1HP目标死亡，crow数恰减4。覆盖summon与attack modifier query |
| `run_bonecrusher_weapon_ability_regression.cs::TestBoneShatterAddsBluntDamageAgainstUndeadAndConstructsOnly` | 既有固定rolls[5,2,3]，undead/construct总伤13，humanoid总伤8；补真实command bridge preview：1D12+3及条件2D8，undead min/max=6/31，humanoid=4/15。unsupported reason属于D09，不能拿它代替bridge数值 |
| `run_executioner_axe_weapon_ability_regression.cs::TestUnusedMarkExpiryTriggersSelfExecutionOnce` | willpower=-100，推进60TU后holder HP100→96、mark count=0、镜像status消失；再推进60TU仍96，证明到期仅结算一次 |
| `run_battle_runtime_borrower_teardown_regression.cs::TestEquipmentAbilityServiceDisposeRequiresExplicitRebind` | Dispose后mark duration保持100、changed=0，state/damage resolver借用解除；显式rebind后推进10，duration=90。沿同一生命周期观察点补handler registry释放/重绑，不新增GC或任意私有引用扫描 |

### EA-D12：新增进入半径lane与target解析基线

- **阶段0a/2 / B，针对本轮共享工作区新增入口。** 扩展现有`run_equipment_aura_movement_regression.cs`，建议`TestEnterRadiusUsesEnteredFactAndTargetSelector`。经真实`MoveUnitAlongValidatedPathTyped`及reaction boundary：holder/ally在(2,2)、HP=100；enemy=`radius_enemy`、HP=10，从(5,2)只走到(4,2)。
- binding为`OnUnitEnterRadius/AfterUnitEnter, Radius=2, TargetTeamFilter="enemy"`；condition左为`query_kind=fact,fact_id=entered_unit_id,subject=source,value_kind=string_name`，右为string_name literal `radius_enemy`，compare=eq；action为deal_damage、`TargetSelector="target"`、lightning、1D1，排除其他加减伤。
- 预期终点(4,2)、enemy HP=9、holder HP=100、batch含enemy changed-unit。进入者由普通target表示，不存在`entered_unit` selector；此例穿过direct-effect对新增target helper的真实调用。
- 新fixture用同ID的detached clone直接调用`ResolveUnitEnterRadius`，预期返回0且canonical双方与clone的HP均不变，保护canonical-reference门禁。此用例不推断其他新增武器/光环规则已获得全面覆盖。

### EA-D13：逐链门禁序列（once_scope、cooldown）

- **阶段 0a / B；两处 B†。DISPATCH：`TestHitChainConsumesOnceScopeBeforeCondition` 等 7 个方法。** 对应主方案的“门禁序列合同（P2）”。
- 命中链：`once_scope=turn` 时，即使 condition 失败也已消耗本回合次数，同回合 condition 转为满足后仍不执行；对照组 condition 一开始就满足，恰好执行一次。
- 附伤 query lane（`CollectBonusDamageDiceOnHit`）：condition 失败不消耗 once_scope；满足后返回 1 个骰项，再查询返回 0。
- 命中、AttackCheck、TurnEnd、击杀、授予技能五条链共用同一组断言：condition 失败时不执行，也不写 cooldown；同一 TU 内 condition 转为满足后执行并在此时 commit；cooldown 期内被拒；到期后再次执行。命中链另测 action gate 失败（队列 100）时不提交、gate 通过（队列 1）时提交。授予技能 preview 不写 cooldown。
- B†：提交路径（`ApplyDamageDiceActions=true`）的 `add_damage_dice` 不消费 once_scope，同回合两次都产生骰项。`apply_edge_feature` 配置 cooldown 时 executor 二次检查必然失败（`TestEdgeFeatureCooldownBlocksItsOwnPlacement`）：持有者(1,1)与目标(2,1)相邻，payload 同 `void.boundary_cut` 的 wall 形状。cooldown=0 的对照在两格之间放置 1 条阻挡移动的边；cooldown=40 时 TU10 命中不放置，但 cooldown 已记为 10；TU50 再次命中仍不放置，cooldown 改记 50。

## fact、条件和真实选择器用例

`FACT` 指拟新增 `tests/battle_runtime/runtime/run_equipment_ability_fact_contract_regression.cs`。拟提取的生产内部 `EquipmentAbilityConditionRules.EvaluateGroup` 接收 typed leaf evaluator，返回 `Pass/Fail/Unavailable`；测试其公开给同程序集的规则入口，不反射旧 private helper。纯 fact owner 的数值 oracle 与两个实际 adapter 的决策对照分开。

F04–F11的共同query显式使用`Subject="source"`，不省略、不使用空subject或新增`self/holder`别名。“subject缺失”指selector仍为source而对应运行时unit缺失。只有明确标注Reaction专属target的子例才换selector；召唤anchor另外通过`ValueKind`指定，不能混作owner subject。

### EA-F01：三态完整真值表

- **阶段 3b / N；FACT：`TestTriStateTruthTable`。** P/F/U 分别表示 Pass/Fail/Unavailable。二叶 all 的九行：`PP→P, PF→F, PU→U, FP→F, FF→F, FU→F, UP→U, UF→F, UU→U`；any：`PP→P, PF→P, PU→P, FP→P, FF→F, FU→U, UP→P, UF→U, UU→U`。
- negate 三行 `P→F, F→P, U→U`。再将两叶结果放入 child group，检查外层 all/any/negate 组合，避免只测叶子忽略嵌套传播。旧 bool API 无法表达这些结果，不标记为已存在的失败测试。

### EA-F02：空组、mode 和旧差异退场

- **阶段 0a/1 / B，未知 mode 为 B†；阶段 3a/3b / S/N；FACT：`TestEmptyGroupsAndModes`。** null group 为 Pass；空 `mode=""/all/any` 均 Pass，空组 negate 后均 Fail。非空 all/any 使用一个真叶和一个假叶验证。
- 先经真实 reaction 与 `EquipmentAbilityUsageRuntime.IsAvailableForGrant` 锁定上述 bool 结果。B† 使用 `mode="xor"`，记录 reaction=false、availability 按 all 的旧差异；阶段3用直接 ImportModel `Rebuild` 的 mode 发布拒绝取代。JSON 已有词汇拒绝不能替代 direct rebuild 覆盖。

### EA-F03：完整遍历、读取顺序和诊断顺序

- **读取顺序阶段 1 / B；三态诊断阶段 3b / N；FACT：`TestEvaluationAndDiagnosticOrder`。** 外层叶子依次为 F、U(`missing-a`)，child group明确为`mode="any"`，含 P、U(`missing-b`)；typed evaluator 记录 0、1、2、3。
- all 结果 F，any 结果 P，但两者均读取全部四项，先 conditions 后 child groups；诊断依次 missing-a、missing-b。另将 F/P 换成不能决定结果的值，最终为 U 时 primary reason 才取首个 U。
- 当前两个 bool group evaluator 都先计算子结果再合并，已有完整遍历，不能把此项误记为旧实现短路缺陷；新增部分是 typed U 和诊断保留。

### EA-F04：七项共同 fact 的正常值和 HP 边界

- **阶段 0a/1 / B；FACT + 现有 conditional-mitigation runner。** 通过共享值入口（提取后）、`DamageQuery.CollectMitigationTiers` 与 `IsAvailableForGrant` 对照：环境 `[ash,night] contains ash`；TU=37；HP=25/max100→2500bp；per-battle charges=3；普通 status=3；无 contributions 的两个来源匹配状态2+3→5；全场匹配活召唤2只。
- 每个 fact 独立 binding，正确比较仅产出一个 mitigation tier且grant可用；将阈值或 literal 改成不匹配则二者均不触发。不要把两个 bool 都为false当作成功读到了同值。
- HP再测0/100→0、1/3→3333、150/100→10000；沿用当前max下界和clamp。缺属性另归 EA-F05；不在此次等价抽取加入溢出加宽或新数值语义。

### EA-F05：不可读取与合法零/空值分开

- **阶段 3b / S/N；FACT：`TestMissingContextIsNotZero`。** 七对输入：无battle / 有battle但无环境tag；无timeline / TU=0；无属性快照 / HP=0,max100；无必要binding-state上下文 / 合法声明初值0；query的source unit缺失 / source存在但无status；无battle / 无匹配来源状态；无battle / 无匹配召唤。
- 左列均U，右列分别为已解析空集合、0、0bp、0、0、0、0。标量与0比较：左列仍U、右列Pass；加negate不能把左列启用。必要声明本身非法时先走内容拒绝，此处只测试合法query在运行上下文缺失的情况。
- runtime 缺属性按max=1继续计算、availability部分计数把缺上下文当0，均属待修行为；由adapter对照暴露，不能在test fixture先补默认上下文遮住差异。

### EA-F06：TU优先级与detached边界

- **显式优先级阶段1 / B；去除live fallback阶段3b / S；FACT：`TestEventTuPrecedesInjectedStateWithoutGlobalFallback`。** 注入battle TU=37，事件TU=41时读41；无事件值时读37。
- 第三例detached context既无事件值也无注入state，而另一live runtime为99，结果U，绝不能读99。经typed fact入口验证数值，再经reaction比较验证能否触发；使用独立fixture和finally清理全局测试seed。

### EA-F07：来源状态的三种正式模型

- **阶段3b / S。** 扩展 `run_starfell_stardust_weapon_ability_regression.cs`，`TestSourceStackModelsAgreeAcrossConsumers`，必要时配conditional-mitigation fixture。
- ①无contribution，aggregate source=holder、stacks=4→4；②两个目标明细分别holder=2/other=5和holder=3/other=7→5；③aggregate source为空、总stacks=7，但明细holder=6/other=1→6。
- runtime与availability均以`source_status_total_stacks == expected`作正例，expected+1作负例。存在明细只累加明细，无明细才用source/stacks；不得双算或因aggregate source为空漏算。当前availability在②③的差异必须先动态复现。

### EA-F08：召唤过滤、半径和anchor的域限制

- **阶段3a/3b / S/N。** 扩展 `run_ravenplume_weapon_ability_regression.cs`，`TestSummonCountParametersAndMissingAnchor`。合法anchor在(5,5)，三只匹配活召唤在(6,5)、(7,5)、(8,5)；另在半径2内不同格分别放dead、wrong-source、wrong-instance、wrong-binding、wrong-state各一只decoy，每只只破坏一个过滤条件，避免半径先排除而没有验证归属过滤。
- owner固定`Subject="source"`；`IntLiteral=0`全场计数3；`IntLiteral=2, ValueKind="source"`且合法source anchor时为2，两侧adapter对照。Reaction另测`ValueKind="target"`的anchor：存在时按target位置计数，缺失时U，不退成全场3。
- availability不能解析target时，该domain中的target配置在发布阶段拒绝，不能借共享计算扩大subject支持。radius>0的空/非法anchor均拒绝；radius≤0不增加anchor要求，保留生产Ravenplume全场计数。

### EA-F09：action按顺序重读实时fact

- **阶段0a/1 / B；FACT：`TestLaterActionsReadCurrentState`。** source HP=40/max100；action1给source加`fact_live`2层；action2在`status_stacks==2`时heal7。经`ResolveAfterHit`，预期HP=47、状态2层。
- 新fixture交换action顺序，预期HP=40、状态仍2层。此例使用实际mutation后再求值，不能仅调用假leaf evaluator证明“有调用”。

### EA-F10：has_status的三态与negate

- **阶段3b / S/N；FACT：`TestStatusPresenceAndUnavailableSubject`。** source有marker1层、source存在无marker、source缺失，typed结果依次P/F/U；negate后F/P/U。
- reaction和availability外层仅P放行；F与U都阻止执行，内部诊断保留区别。availability外部reason继续是`equipment_skill_availability_blocked`，不新增玩家文案。

### EA-F11：装备标签、空槽和缺catalog

- **正常标签阶段1 / B；缺依赖阶段3b / S/N；FACT：`TestEquipmentTagDependenciesAndExistence`。** `Subject="source", EquipmentSelector="body"`，body tags=`armor,metal,heavy_armor`；all=`armor,metal`、any=`heavy_armor,light_armor`→P；any=`cloth`→F；已知空slot→F；slot有item ID但catalog缺该定义→U。
- all/any均为空的existence条件改用`EquipmentSelector="main_hand"`：已装备普通weapon→P、空slot→F。分别加negate，确保缺catalog仍U。使用完整非空catalog的空槽正反例，区分“没有装备”和“没有依赖”。

### 真实选择器与HUD发现，以及阶段0b修订

源码进一步显示，补item catalog不是完整修复：`GameRuntimeBattleSelection.SelectBattleSkillSlotTyped`（363起）和`SyncSelectedBattleSkillState`（570起）没有消费entry的`IsSelectable`；`BattleHudAdapter.BuildSkillSlots`（1115起）也未合并该状态，而是只计算普通施法/资源限制。`TryGetSkillEntryBySlot/TryResolveSkillEntry`只保证找到entry，不保证可选。此处是本轮新增静态发现，尚未动态复现。

阶段0b需同时补依赖、拒绝新选禁用entry、清除已失效选择，以及在HUD合并availability与普通cost/cooldown限制。下列`SELECTION`统一指拟新增`tests/runtime/facade/run_equipment_granted_skill_selection_regression.cs`，通过真实typed port、runtime和`BattleHudAdapter.BuildSnapshot`验证；已有runner内private fixture只能复用搭建模式，不能直接引用。

选择fixture固定active manual unit、`UnitActing`、cooldown=0、AP≥1；月蚀保持斧在main hand，stamina≥45。每次装备变化后，以完整依赖的availability view按精确`SkillEntryId`查当前slot index，再调用只接受index的真实选择器，不能硬编码槽号。合成S06技能无成本、无cooldown、无武器要求且目标合法，max HP固定100。

| ID / 阶段 / 类型 | 建议方法、输入和真实入口 | 精确断言 |
|---|---|---|
| **EA-S01 / 0b / S** | `TestPhoenixSelectAndResyncRespectGrantAvailability`：正式凤凰手套，main hand空/普通weapon占用；调用`SelectBattleSkillSlotTyped`；另先空手选中，再装weapon并`SyncSelectedBattleSkillState` | 空手可选；占用时拒绝且无selected entry/skill；变更后清空原选择。其余AP/cooldown等均满足 |
| **EA-S02 / 0b / S** | `TestLunareclipseSelectAndResyncRespectHeavyArmor`：正式月蚀，body非重甲/带`heavy_armor`标签的fixture；再测选择后换重甲 | 非重甲可选；重甲拒绝；换装同步后清空影步选择 |
| **EA-S03 / 0b / S** | `TestHudMergesGrantAndGenericSkillAvailability`：S01/S02四场景，真实`BuildSnapshot`，按`SkillEntryId`找slot；另合法grant但AP不足或cooldown>0 | 两可用场景slot启用；两装备限制场景disabled，slot的玩家文案reason=`技能入口当前不可用。`（与preview/commit同源常量），entry内部`DisabledReason`=`equipment_skill_availability_blocked`；单独资源/cooldown限制仍disabled并保留原原因。双重阻止的reason优先级沿现有generic原因优先，仅generic允许时补grant原因 |
| **EA-S04 / 0b / B** | `TestBlockedGrantCannotPreviewOrCommit`：两正式装备禁用场景，真实equipment entry id调用`PreviewCommand/IssueCommand` | preview不允许且现有日志为`技能入口当前不可用。`；Issue返回batch含同一拒绝日志，无action presentation、progression delta或gameplay mutation；AP、stamina、HP、位置、status和usage均不变。Issue返回的是batch，没有accepted字段。该路径已有依赖与入口校验，预期旧实现通过 |
| **EA-S05 / 0b / B** | 扩展`tests/battle_runtime/ai/run_battle_ai_equipment_granted_skill_regression.cs`，Phoenix可用/不可用；实际`BattleAiUnitSkillCandidateEvaluator.Evaluate` | 可用组产生candidate并调用canonical preview；禁用组不产candidate、不调用preview。新fixture搭建真实runtime，callback为计数后调用`runtime.PreviewCommand(command)`；现有fixture的合成preview callback不能直接沿用。不要求assembler删除动态禁用技能的plan条目 |
| **EA-S06 / 0b / S** | `TestConditionOnlyGrantFailsAcrossSelectionHudAndCommit`：合成合法grant，availability仅为`source HP >= 50%`，普通技能规则始终允许；HP60→40，分别新选与已选后同步 | HP60时各面允许；HP40时service entry禁用、选择失败、旧选择清空、HUD disabled、preview/commit拒绝。消除武器要求/成本门禁偶然遮住`IsSelectable`消费缺口的可能 |

## 内容发布、离线与生成器用例

runner简称：`REG`=`tests/progression/schema/run_equipment_ability_content_registry_regression.cs`；`JSON`=`tests/runtime/validation/run_equipment_ability_json_content_regression.cs`；`SCHEMA`=`tests/runtime/validation/run_content_json_schema_export_regression.cs`；`CLI`=`tests/tooling/test_content_json_validation_cli.py`；`GEN`为拟新增`tests/tooling/test_equipment_ability_contract_codegen.py`。

拟新增局部fixture builder `BuildValidContractPack()` / `equipment_document()`生成完整必填字段、合法外部引用及合法gate；每个负例只改一项。`ValidGate()`使用已有闭集stream，例如`equipment_ability.guard_breaker`，不能让未知stream错误先遮住目标拒绝。

下文`contract.*`是**拟定新rule后缀**，完整前缀为`equipment_ability.contract.`，实施时由生产validator常量拥有；不是当前已有错误码。纯validator拟返回结构化诊断并接收`basePointer`：JSON/CLI为`/entries/0`，直接ImportModel为`/packs/0`。表中path省略这两个前缀。一致性比较同rule与相对path；registry当前仅返回字符串`Errors`，不解析其文字来伪造结构化比较。

| ID / 阶段 / 类型 | fixture与入口 | 精确断言和拒绝位置 |
|---|---|---|
| **EA-C01 / 3a / S** | REG/JSON `TestOverlayConditionDomainMatrix`：overlay分别使用source/main-hand `has_equipment_tag(all=[blade])`、`has_status`、`compare_fact(current_tu>=0)` | 第一项成功；后两项拒绝`contract.overlay.condition_leaf_unsupported`，path=`/bindings/0/weapon_profile_overlays/0/condition_group/conditions/0/kind`；不能因共享condition遍历使overlay获得新能力 |
| **EA-C02 / 3a / S** | `TestWorldEffectsHaveNoExecutableOwner`：普通binding的activation status为空，world_effects含合法on_hit/after_hit；world effect自身与其apply_status action的condition均为非null完整空组，action.roll_gate为非null合法ValidGate；对照空world_effects | 非空拒绝`contract.world_effect.unsupported`，path=`/bindings/0/world_effects`；空成功。不能沿用reaction action的null wrapper默认值，否则形状层先拒绝。status-activated原有拒绝也保留，但不能代替普通binding负例 |
| **EA-C03 / 3a / S** | `TestFatalSuccessRejectsAnyConditionObject`：合法fatal success apply_status，condition分别为null、完整空组、非空永假组，gate=null | null成功；两个对象均拒绝`contract.fatal_success.condition_group_unsupported`，path=`/bindings/0/fatal_intercepts/0/success_actions/0/condition_group` |
| **EA-C04 / 3a / S** | `TestFatalSuccessRejectsRollGate`：同fixture，condition=null；gate为null/合法`ValidGate()` | null成功；非null拒绝`contract.fatal_success.roll_gate_unsupported`，path=`/bindings/0/fatal_intercepts/0/success_actions/0/roll_gate`；gate字段本身必须合法 |
| **EA-C05 / 3a / S/N** | `TestFactUseSiteTypesAndNestedCarriers`：合法before_damage add_damage_dice，CountBonusFact为`query_kind=fact, subject=source`，fact_id/value_kind依次`hp_percent_bp/int`、`weapon_range_type/string_name`、`weapon_item_tags/string_name_set`，其余query字段保持合法空/默认；heal_from_fact同样测整数/非整数；compare用`gt`，左为HP整数query，右为`query_kind=literal,value_kind=string_name,string_name_literal=melee` | 整数用途合法；非整数拒绝`contract.fact.value_type_mismatch`，精确到`.../actions/0/payload/dice/terms/0/count_bonus_fact/value_kind`或`.../amount_fact/value_kind`；compare负例定位`.../condition_group/conditions/0/payload/right/value_kind`。参数化所有合同声明可携带动态fact的dice路径；已有禁止动态fact的容器仍拒绝，不能从共用DiceExpression自动放开 |
| **EA-C06 / 3a / S/N** | `TestContainerLaneAndQueryDomainSupport`：输入及字段逐项见下表；一次只置一个违规字段 | 新语义使用拟定contract rule；mode/fact闭集继续复用现有vocabulary常量；精确定位违规字段，不笼统定位binding。query-only kind按真实lane正例发布，不能当作普通commit未注册而误拒绝 |
| **EA-C07 / 3a / S/N** | REG `TestDirectRebuildChecksContractsBeforeProjection`：C01–C06每个负例直接构造ImportModel，不经过JSON；先发布一个合法snapshot，再尝试invalid revision | pure validator给`/packs/0`结构化诊断；Rebuild失败、无invalid Definition、上次成功snapshot/Definition值与身份保留。不要将failed attempt revision误当发布成功；revision断言沿registry既有合同 |
| **EA-C08 / 3a / S** | CLI `test_equipment_contract_matrix`：临时合法JSON及C01–C06单项负例；真实subprocess `--domain equipment_abilities --format json` | 合法exit0、validated_entry_count=1；负例exit1、协议`magic.content_json.validation/v1`、目标rule与`/entries/0`精确pointer、无意外Godot依赖。仅单项违规fixture要求单个error；不强求所有有级联诊断的输入只返回1条 |
| **EA-C09 / 4 / B** | JSON `AssertActionWrapperNullabilityByContainer`：schema-only descriptor隔离业务语义，reaction/outcome/fatal/world effect四容器×condition_group/roll_gate两字段分别显式null | 前三容器形状通过；world effect这两字段按当前政策拒绝`content.json.template.null_not_allowed`，path到字段。另对manifest每条payload/direct nullable路径放null正例，及邻接未声明路径放null负例；不能只测wrapper就称完整null路径覆盖 |
| **EA-C10 / 4 / B** | JSON `AssertMissingNullDefaultAndWrongPayloadRemainDistinct`：删reaction action.condition_group；显式null；完整空group；heal kind配apply_status payload | 缺必填字段报现有`equipment_ability.dto.invalid_entry`到action对象；null/空group在形状层成功；错payload报`equipment_ability.dto.payload.invalid`到payload。fatal空group在语义层仍由C03拒绝；不把missing、null、default一概等同 |
| **EA-C11 / 4 / B** | JSON `AssertThreeLayerRoundTripPreservesNestedValues`：合法reaction/outcome/fatal各有动作，IDs刻意按[z,a]；两项dice terms和null/对象组合；DTO→Import→DTO→Definition | canonical bytes一致、所有wire id/字段/列表次序/null差异保留；Definition逐字段值正确。world effect仅参加shape-only往返，不用它生成正式合法Definition；阶段4以阶段3结束后的schema为基线 |
| **EA-C12 / 4 / B** | REG `TestDefinitionsDetachFromMutableImportCollections`：用可变List构造dependencies/actions/dice terms/tags，成功Rebuild后修改、清空全部源list | Definition原值/次序完全不变；对确实暴露的可变interface写入必须拒绝。只检查合同不可变性，不强制某种ReadOnlyCollection/IList具体实现；旧Resource provenance隔离断言继续保留 |
| **EA-C13 / 4 / N** | JSON `AssertGeneratedRegistrationsAreBijective` + SCHEMA既有byte-exact测试：从提交的manifest直接读声明集合，再对照生成support contract、catalog/spec/注册/oneOf；逐kind合法payload fixture穿过parser、双向mapper、projector、validator | 集合双向相等，无遗漏或重复；类型配对和往返值正确；tracked schema字节一致。运行期delegate只对可执行lane比较，query-only独立对照。fixture携带实际字段与预期值，用于行为断言，不作为第二份生产kind allowlist；缺fixture应明确失败。生成产物互比仅证明接线，G01的小型独立oracle另证生成规则正确；不宣称所有kind玩法已覆盖 |

EA-C06的逐字段参数如下。以下reaction路径前缀为`/bindings/0/reactions/0`；grant条件路径前缀为`/bindings/0/granted_actions/0/availability_conditions/conditions/0/payload`，均使用正式DTO字段名。

| 输入（其余字段合法） | oracle |
|---|---|
| AttackCheck或TurnEnd，分别配置非null合法outcome_table | `contract.action.outcome_unsupported`，reaction前缀+`/outcome_table`；各自reaction/action合法gate仍为正例 |
| GrantedSkillUsed，分别只配置reaction.roll_gate、actions[0].roll_gate、outcome_table | 前两项`contract.action.gate_unsupported`，分别定位`/roll_gate`、`/actions/0/roll_gate`；后一项outcome rule定位`/outcome_table` |
| availability compare左为`hp_damage, subject=source, value_kind=int`，右为int literal 0，compare=eq | `contract.fact.domain_unsupported`，grant条件前缀+`/left/fact_id` |
| availability compare左为`hp_percent_bp, subject=target, value_kind=int`，右为int literal 0，compare=eq | 拟定`contract.fact.subject_unsupported`，grant条件前缀+`/left/subject`；target本身在词汇闭集内，避免未知词先拒绝 |
| summon query保留合法source、binding/state参数，IntLiteral=2、ValueKind为空 | `contract.fact.parameter_invalid`，定位该query的`/value_kind`；正例ValueKind=source |
| condition group mode=xor | 复用`equipment_ability.vocabulary.condition_group_mode.unknown`，定位group的`/mode`，不新增同义contract错误码 |
| wire fact_id为effect_categories或damage_origin_kind | 复用`equipment_ability.vocabulary.fact_id.unknown`，定位query的`/fact_id`；内部typed Definition既有fixture仍可使用，不自动开放内容ImportModel |
| 本轮新增`OnUnitEnterRadius/AfterUnitEnter, Radius=2, TargetTeamFilter=enemy`；使用D12的entered_unit_id/string_name条件及deal_damage(target) | 作为合法内容正例通过；该事件需要的fact context必须登记，不能被旧阶段矩阵遗漏。`weapon_profile_kind`也已进入闭集，以source/string_name query作合法正例，不作为unknown fact |

EA-C01–C06的内容负例应经过纯validator、JSON domain、直接Rebuild和真实CLI。闭集校验也由pure入口复用既有vocabulary规则常量，JSON与direct只允许入口前缀不同；内部runtime-only typed Definition绕过内容发布的fixture属于独立正例，不要求这些fact经Rebuild成为合法内容。外部catalog membership另由进程内registry检查。正式production JSON全部导入成功保留为发布正例，不能仅靠合成最小包确认合同没有误拒生产内容。

### 生成器与强制接线

| ID / 阶段 / 类型 | 输入和操作 | 精确断言 |
|---|---|---|
| **EA-G01 / 4 / N** | GEN `test_generation_is_deterministic`：临时根及测试专属小manifest（含不同action/fact/null-path token），与固定小型golden/明确关键片段比较；`--write`两次、`--check`一次 | 全部exit0；第二次字节不变；UTF-8无BOM、LF、单末尾换行；header含schema/hash/version，不含时间戳和绝对路径。更改一项声明后所有header hash更新；去掉header后只有该声明涉及的body变化。golden不从同次生成结果派生，也不是生产27-kind allowlist |
| **EA-G02 / 4 / N** | `test_missing_drift_and_stale_managed_outputs`：分别删除输出、改1byte、放本生成器合法header的过期文件 | check退出1且文件集合、字节hash和修改时间不变；write补齐/恢复并只删除本工具明确拥有的过期文件；随后check0。临时root注入单文件替换失败时退出非0、该文件保留完整旧字节；后续check识别尚未修复的漂移 |
| **EA-G03 / 4 / N** | `test_invalid_manifest_or_unmanaged_file_is_nonmutating`：生成目录放无header/伪header的Manual.cs；另测未知shape/container/action、重复order/wire/path、空/非法nullable路径、非法符号；直接测试固定输出路径解析的包含性guard | unmanaged使check/write均退出1，保留全树；manifest/tool输入错误退出2且全树不变。合法本工具header的stale文件归G02，不当作unmanaged。manifest没有output-path字段，不虚构此输入；以临时根对路径guard传越界候选，必须拒绝且root外无新文件。错误原因稳定，不以完整traceback作oracle |
| **EA-G04 / 4 / N** | `test_shared_targets_enforce_read_only_check`：XML检查双项目导入同一targets一次、CLI纯content glob无重复、magic不重复Include；临时最小MSBuild harness实际导入同一targets，设置带空格Python/工具路径 | stale输出使CoreCompile前失败且不写源码；fresh通过；普通build重复执行check，DesignTimeBuild跳过。实际两个项目build在正式生成后通过。CI显式发现GEN/CLI测试，content-contracts失败阻断regressions且最终validate失败；本地XML/模拟target只能证明接线，不冒充远端CI已运行 |

G02按主方案验证单文件原子替换，不增加跨文件事务要求。全部manifest验证与渲染先于写入；I/O失败必须报告失败，不能把部分写入记为成功，后续check仍须拒绝不一致的文件集合。测试只操作自己创建的临时目录，finally释放；正常build始终只读check。

## 审查项与阶段门禁映射

| 审查项 | 必须覆盖的用例 |
|---|---|
| R1 三态传播 | F01–F03、F05、F10–F11；S03外部reason |
| R2 selection依赖及本轮补充消费缺口 | S01–S06 |
| R3 overlay/leaf/domain | C01、C06–C08、F11 |
| R4 容器和lane | D04、D07–D08、D11–D12、C02、C06–C08、C13 |
| R5 fatal condition/gate | D08、C03–C04、C07–C08 |
| R6 嵌套fact/use-site | C05–C08、F08 |
| R7 nullability | C09–C11、G01–G03 |
| R8 生成器、CLI、强制构建 | C07–C13、G01–G04 |
| R9 来源候选、顺序和重读 | D01–D03、F03、F09 |
| R10 来源状态与召唤 | F04–F08、C06–C08 |
| 表现/重入、RNG、外部分派、试点返回值 | D03–D12 |

本设计共46组，其中包含参数化子例，不等于46个最终测试方法。EA-D11明确复用既有方法，其新增bridge/registry断言仍待实现；其他case的建议方法也均待实现。本轮没有声称全部action或wire fact获得完整行为覆盖。

## 执行顺序与结果记录

1. 阶段 0a 先运行 B 类最小基线，记录目标方法、fixture、源码版本及实际断言；S 类只做独立缺陷复现。阶段 0b 修复真实 selection 依赖及selection/HUD对entry可用性的消费后，以S01–S06建立新的等价基线。
2. 阶段 1/2 按所迁移的 fact/phase 选择相关 B 类及已修复用例；阶段 3a 执行各内容入口同一负例，阶段 3b 执行三态及计数语义用例。
3. 阶段 4 先生成器单元测试和 `--check`，再双项目编译、真实 CLI、正式 schema、映射与 Definition 隔离测试；机械生成不得改变阶段 3 的业务结果。
4. C# 或 C# 测试修改后，先 `dotnet build magic.csproj`，再串行运行选定 Godot runner。CLI/Python 测试复用现有构建入口，共享输出的 build 不并行。
5. 记录断言结果与进程退出码。预期拒绝的内容诊断不是 runner 失败；PASS 后崩溃、生命周期失败或超时均不能记为完整通过。

用例状态表在实施时填写 `未实现 / 已实现未运行 / PASS / FAIL / 阻塞原因`，并记录执行命令、退出码、对应源码 revision/dirty 范围。

### 2026-10-17 状态

源码范围：HEAD `7374e9b` 加当日共享工作区的未提交修改（service 4,153 行）。先执行 `dotnet build magic.csproj`（0 错误），再逐个执行 `godot --headless --path . --script <runner>`。以下 runner 均退出 0，且无 lifecycle 失败。D13 edge-feature B†、D10 同 seed 对照、F04 的 `CollectMitigationTiers` 对照为当日稍后补写，当时 service 为 4,154 行；补写后 build 0 警告 0 错误，dispatch、fact 与 `run_void_axe_weapon_ability_regression.cs` 三个 runner 均退出 0，无 lifecycle 失败。

| 用例 | 状态 | runner / 偏差 |
|---|---|---|
| S01–S04、S06 | PASS | `tests/runtime/facade/run_equipment_granted_skill_selection_regression.cs`。S06 用生产的生命重燃 HP≤50% 条件，未另建合成 grant |
| S05 | 未实现 | 既有 `run_battle_ai_equipment_granted_skill_regression.cs` 通过，但新的真实 runtime fixture 未编写 |
| D01、D02、D03 | PASS | `tests/battle_runtime/runtime/run_equipment_ability_dispatch_contract_regression.cs` |
| D04（含 B† outcome 子例） | PASS | 同上。直接调用 `ResolveAttackCheck`，未经 `BattleDamageResolver.ResolveAttackEffects` |
| D05 | PASS | 同上。覆盖返回值（no-op set 返回 true，空消费返回 false）；另经真实 `IssueCommand(Wait)` 与 `IssueCommand(ConfirmFacing)` 验证：Wait 后尚未结算；ConfirmFacing 的 batch 中 TurnEnd 读到带 `consume_after_normal_turn` 的 token，state 为 9，token 随后移除，并含持有者 changed unit |
| D13（含两处 B†） | PASS | 同上。edge-feature B† 见 D13 用例说明，cooldown=0 对照同时检查 `GetEdgeFace` 的 state tag 与 `CanTraverse=false` |
| F02（含 xor B†） | PASS | `tests/battle_runtime/runtime/run_equipment_ability_fact_contract_regression.cs`，经 reaction 与 `IsAvailableForGrant` 两侧求值 |
| F04 | PASS | 同上，覆盖 hp_percent_bp（0/100、25/100、1/3、150/100 钳制为 10000）、current_tu、status_stacks、无明细的 source_status_total_stacks、per-battle equipment_ability_state、battle_environment_tag，以及全场 summoned_unit_count=2。召唤用例另放 5 个诱饵，每个只破坏一个过滤条件：死亡、来源单位、装备 instance、binding、state key。每个断言另经 `DamageQuery.CollectMitigationTiers` 求值：同一 binding 带 `OnDamageRoll/BeforeDamage` 的 fire/half tier action，条件即被测 group，持有者为伤害目标。匹配时恰 1 个 tier（按 ActionId 核对），literal 加 1 后为 0 个。三侧结果一致。变异检查：去掉 tier action 的条件后所有不匹配子例都失败 |
| F09 | PASS | 同上，用状态 marker 代替 HP 观察 |
| D06 | PASS | `tests/battle_runtime/runtime/run_equipment_ability_nested_kill_contract_regression.cs`。依赖正式 Glory 内容，因此单独成 runner。真实 basic_attack 击杀 A 后，谢幕斩在同一 batch 内击杀 B；只有 1 个父 `BattleMeleeStrikePresentation`，整棵 FollowUps 树中也只有 1 个；父 timeline 中 B 在 Contact 存活、Terminal 死亡；A、B 掉落各 1，结算 `loot_entries` 恰为 2 条。第二组在 reaction root 内重复收集 A 的掉落，结算仍只有 1 份 |
| D08（含 B†） | PASS | dispatch runner。25% 恢复后 HP=25；`source` 状态只落在受救者身上。B†：success action 带永假 condition 和 D100≤1 gate 仍执行，队列首值 100 保留给探针 |
| D10 | PASS（偏差） | dispatch runner。用合成 binding 代替 Mountainbreaker 正式内容：通用 gate 取 7，地形检定取能力检定队列 19+4=23 并放置 1 个破碎地形；百分比恢复先赢且不取恢复骰，下一次骰子恢复仍取到 3。同 seed 对照（`TestPreviewBeforeCommitKeepsFormalRngSequence`，seed 4242，不注入任何 forced 队列）：两个独立 fixture 在建好后才设 seed。实验组先对持有者做两次 `PreviewDamageEffectTyped`：非致死伤害下 finalized gate 投影为 5000bp 的条件动作，致死伤害下投影出 2 个 fatal 候选。之后两组执行相同的正式入口：命中 gate、地形检定、百分比恢复、骰子恢复，最后取一次 `RandiRange` 探针。两组结果串一致。偏差：preview 走 dispatch fixture 的 `FixedRollDamageResolver`，未经 `PreviewCommand`。变异检查：preview 后多取一次 RNG 时该断言失败 |
| D12 | PASS | dispatch runner。并行的 `run_equipment_unit_enter_radius_regression.cs` 已覆盖进入、team filter、cooldown 与 once_scope，但没有 `entered_unit_id` 条件、`deal_damage(target)` 和 detached clone 门禁，本 runner 补这三项。用真实 `IssueCommand(Move)`：匹配的进入者 HP 10→9 且出现在 changed unit 中，不匹配者不受伤；detached clone 调用入口返回 0 |
| D07、D09、D11、F03 及其余阶段 1–4 用例 | 未到阶段 | F03 的阶段 1 部分已于 2026-10-18 执行，见下节 |

观察项（未验证，留待阶段 2）：命中链 `deal_damage` 的 handler 本身不写 changed unit，直接调用 `MoveUnitAlongValidatedPathTyped` 时移动服务也不写；经 `IssueCommand(Move)` 时由命令层标记移动者。进入半径反应伤害的若不是移动者（例如 selector 为 `source`），该单位是否进入 changed unit 尚未验证。共享 runner 收敛 changed unit 写入时须先确认这一点。

### 2026-10-18 阶段 1 状态

源码范围：HEAD `3c6c208` 加共享工作区未提交修改，含并行的 Dawn Paladin / Iron Bulwark 工作。阶段 1 收尾时 service 4,148 行（SHA-256 前缀 `6ba6b4dc482a`），evaluator 849 行（`0f9a8b9feb16`），usage 1,032 行（`aeb8485c58b5`），新增 `EquipmentAbilityConditionRules.cs` 229 行（`0e09460f6261`）。首次 `dotnet build magic.csproj` 只因并行工作新写的 `run_iron_bulwark_active_skills_regression.cs` 引用其尚未创建的类型而失败（CS0103，本批文件无诊断）；对方补齐后重建 0 警告 0 错误，无 `MAGICARCH` 诊断。随后逐个执行 `godot --headless --path . --script <runner>`，下列 runner 均退出 0，lifecycle `failures=0`。批次途中并行工作于 05:26:45 重建了 `magic.dll`，因此后段 runner 跑在包含其后续修改的程序集上；两次构建中的阶段 1 源码相同。

| 用例 | 状态 | runner / 偏差 |
|---|---|---|
| F03（阶段 1 读取顺序部分） | PASS | fact runner `TestEvaluationReadOrder`，直接经 `EquipmentAbilityConditionRules.GroupPasses` 与记录型叶子求值：`FailGroup`/`CombineAsAll` 两种策略下，外层 all 结果为 false、any 结果为 true，四项均按 0、1、2、3 读取。U 在阶段 3b 前以 false 表示；三态诊断部分未到阶段 |
| F02 未知 mode 的 B†（规则层） | PASS | 同方法：`FailGroup` 遇 `xor` 失败且不读叶子，`CombineAsAll` 按 all 读取并通过。生产两侧的 bool 结果仍由 `TestEmptyGroupsAndModes` 锁定 |
| 共享比较与算术 | PASS | `TestSharedComparisonAndArithmetic`：比较闭集及未知运算符、`contains`/`eq` 空值、HP 的 max 下界与上下钳制、aggregation 的 value/floor_div/除数下界/负值/超出 int |
| F05 子例：缺属性快照（B†） | PASS | `TestMissingAttributeSnapshotDivergence`：HP 100 无快照时 reaction 读 10000bp 而通过，availability 失败。阶段 3b 改为两侧 Unavailable |
| 回归对照 | PASS | fact、dispatch、nested-kill、granted-skill selection、weapon profile overlay、conditional mitigation tier、Phoenix、Lunareclipse、Starfell、Ravenplume、Smith's Regret、Eternity Edge、fatal intercept runtime、preview integrity、attack-hit reaction、AI granted skill、content registry，共 17 个 runner |
| F06 显式 TU 优先级 | 未实现 | 旧 reaction 的事件 TU 在构造 `EquipmentAbilityFactContext` 时取自同一 `BattleState`，无法独立注入“事件 41 / battle 37”两个值；阶段 1 也未改动 TU 获取分支。随阶段 3b 的 typed fact 入口编写 |

### 2026-10-18 阶段 2 状态

源码范围：阶段 1 收尾工作区（service `6ba6b4dc482a`）加共享 runner/phases 两个 partial；收尾时 service 2,595 行（`a35f47c3ad8d`），runner `b0443471e58b`，phases `e938f861b405`，direct-effect resolver `3004444bfd76`，dispatch runner `adb0f94a41ab`。并行 Iron Bulwark 工作 18:46 恢复写入，并于 18:57:15 在共享工作区重建了 `magic.dll`。

1. 共享工作区 `dotnet build magic.csproj` 0 警告 0 错误，无 `MAGICARCH`。随后执行 `python tests/run_regression_suite.py --pattern tests/battle_runtime --jobs 8 --test-timeout-seconds 300`（未含 executor 修正批），408 个 runner 全部完成，393 通过、15 失败。因程序集中途被重建，约第 280 个之后的 runner 跑在包含并行后续修改的程序集上；两次构建中的本批源码相同。
2. 归因：19:07:37 将工作区快照到工作区外的临时目录，复制两份。A 保留阶段 2，B 只把 service 换回按 HEAD 加已知 hunk 重建、哈希核对为 `6ba6b4dc482a` 的阶段 1 版本并删除两个 partial；两份均从空 `obj` 全量构建通过。15 个失败在 A、B 中以相同断言数与消息失败，均与阶段 2 无关：AI advantage 生存走位、AI/战斗 projection lease 的 key 顺序与 golden（新增 `equipment_defense_state`、`temporary_hp_absorbed`、`defender_critical_downgrade_*`）、动画预览时长、移动光环/后撤射击/绊索箭/死亡收割/地面场支付的移动力、战斗面板滚动、豁免 resolver 空引用、`equipment_damage_recovery`、凤凰套装附伤互斥、棱彩法球、stage6 遭遇条目数 14≠11。
3. executor 修正批（D13 两处原 B†）：A 中先只放入新测试、不放修正，dispatch runner 恰好失败于两个反例（附伤第二次命中仍产生 1 个骰项；cooldown>0 时地形边 `edges=0`），其余断言通过；放入修正后 dispatch、fact、nested-kill、unit-enter-radius、threadweaver、void axe 六个 runner 通过。
4. A（最终代码）另跑 `tests/runtime/facade`、`tests/equipment`、`tests/progression`（`--jobs 8`）：facade 19/20、equipment 8/13、progression 107/111。equipment 的 5 个（唯一套装数 7、武器新增 `metal` tag）与 progression 的 4 个种族 identity 空引用在 B 中同样失败；facade 的 `run_silvermoon_daily_usage_persistence_regression.cs` 只在并行负载下清理隔离存档目录失败（Godot error 31），在 A、B 中单独重跑均通过。

| 用例 | 状态 | runner / 偏差 |
|---|---|---|
| D01–D06、D08、D10、D12、D13（其余子例）、F02、F04、F09 | PASS | 阶段 2 等价迁移后，dispatch、fact、nested-kill runner 在 A 中通过 |
| D13 附伤 once_scope、地形边 cooldown | PASS（新反例） | `TestCommitLaneBonusDiceConsumesOnceScope`、`TestEdgeFeatureCooldownPlacesOncePerWindow` 取代原 B† 断言；旧实现失败、修正后通过 |
| D07、D09、D11 | 未实现 | 阶段 2 未补写；行为由现有 runner 间接覆盖，仍待单独用例 |

### 2026-10-19 阶段 3a 状态

源码范围：HEAD `c027a1b` 加共享工作区未提交修改（含并行 Dawn Paladin / Iron Bulwark / stealth / ambush 工作，最后写入 10-18 22:13）。support contract 394 行（`01ea87f47cdb`），pure validator 972 行（`af297616f1cb`），publish-contract runner 778 行（`b5271ced5b67`），condition rules 236 行（`340b2444e06e`）。10-18 先在工作区外隔离副本（HEAD 加本批 hunk）验证；10-19 在共享工作区 `dotnet build magic.csproj` 0 警告 0 错误、无 `MAGICARCH`，再逐个执行 `godot --headless --path . --script <runner>`，下列 runner 均退出 0、lifecycle `failures=0`。

| 用例 | 状态 | runner / 偏差 |
|---|---|---|
| C01–C06 | PASS | `tests/progression/schema/run_equipment_ability_publish_contract_regression.cs`：`TestOverlayConditionDomainMatrix`、`TestWorldEffectsHaveNoExecutableOwner`、`TestFatalSuccessRejectsAnyConditionObject`、`TestFatalSuccessRejectsRollGate`、`TestFactUseSiteTypesAndNestedCarriers`、`TestContainerLaneAndQueryDomainSupport`。每个负例单项违规，同时经纯 validator（`/packs/0`）、JSON import（`/entries/0`）与直接 Rebuild 三个入口比较 rule 与相对 pointer。另有 `TestReactionFieldsFollowTheirLanes`（once_scope/cooldown/projected categories）、`TestEventFactsMustBeCapturedByEveryLane`、`TestRollGateAndCompareStructure` |
| C07 | PASS | 同 runner：直接 ImportModel 负例 Rebuild 失败，并保留上次成功 snapshot |
| C08 | PASS | `python -m unittest discover -s tests/tooling -p 'test_content_json_validation_cli.py'`，10 个测试通过；真实 CLI 子进程，fixture 由 tracked schema 的 `$defs` 展开默认实例 |
| 合同与 runtime 注册一致、生产内容合法 | PASS | 同 runner：`TestContractMatchesRuntimeRegistrations`、`TestProductionContentSatisfiesContract` |
| D04、D08 的 B† 子例 | 由 C06、C03/C04 取代 | AttackCheck/TurnEnd outcome、fatal success condition/gate 改为发布拒绝；dispatch runner 中针对旧行为的程序化 Definition 子例仍通过，只记录绕过内容发布时的 runtime 行为 |
| F02 未知 mode | 发布拒绝已覆盖 | 直接 Rebuild 经 pure validator 先跑 vocabulary 校验，`xor` 以 `equipment_ability.vocabulary.condition_group_mode.unknown` 拒绝；runtime 侧旧差异在 3b 收敛 |
| bool literal 独立修复 | PASS（新反例） | fact runner `TestBoolLiteralReadsItsBoolField`：旧代码失败，修复后通过 |
| 回归对照 | PASS | fact、content registry、dispatch、nested-kill、granted-skill selection、offline validation、JSON content、schema export、optional defaults，以及装备闭包生成的 catalog、validation pipeline、BattleSim gate 三个 runner |

另以 `python tests/run_regression_suite.py --pattern run_equipment --jobs 6 --test-timeout-seconds 300` 扫 51 项（其中 `run_equipment_ambush_regression.StealthPreview.cs` 是 partial 源文件，不是 runner）。3a 唯一相关的失败是并行工作的 `run_equipment_defense_schema_regression.cs`：低血恢复骰带 `count_bonus_fact` 的负例在 JSON import 阶段就被 `fact.use_site_unsupported` 拒绝，binding validator 的 `EQA_DEFENSE_LOW_HP_RECOVERY_INVALID` 不再出现；输入仍被拒绝，只把该用例的期望码改为 contract 码，修改后通过。其余 5 个失败与 3a 无关，日志中也没有 contract 诊断：`run_equipment_movement_aura_regression.cs`、`run_equipment_movement_trail_regression.cs`、`run_equipment_damage_recovery_regression.cs` 在阶段 2 归因时于阶段 1 版本即失败；`run_equipment_save_modifier_regression.cs`（失败豁免重骰概率）与 `run_equipment_unit_transit_regression.cs`（借机攻击）是并行工作新写的 runner。复跑前另修了两处既有失败（ranged 可选骰子的 canonical null、payload kind 总数 30→31），见主方案阶段 3a 记录。

### 2026-10-19 阶段 3b 状态

源码范围：同阶段 3a 状态的基线，加阶段 3b 与类型化合同（condition rules `7609610706fb`，shared facts `b0f62d6ca993`，state rules `2f5fe3212777`，event facts `275a74acaba4`，evaluator `afccf515c75e`）。3b 用例分两个 partial，命名在 `run_*.cs` 收集 glob 之外，避免被套件当成独立 runner：`EquipmentAbilityFactContractStage3bSemantics.cs` 只经 bool 入口（`ResolveAfterHit` 标记与 `IsAvailableForGrant`）观察，自带 fixture，可原样编译到阶段 3b 之前的 evaluator；`EquipmentAbilityFactContractStage3bTyped.cs` 读取三态结果。

旧实现失败证据：把 Semantics partial 放入工作区外的隔离副本（HEAD 加 3a 与 bool 修复，阶段 3b 之前），fact runner 恰好在预期的 10 条断言失败：F07 两个有明细模型的 availability（3b 前读 0）、F08 availability 半径计数两条（3b 前忽略半径读 3）、无属性快照的 negate 两条（3b 前 reaction 按 max HP 1 执行、availability 经 negate 可用）、无战场时 availability 的 `source_status_total_stacks`/`summoned_unit_count == 0` 两条（3b 前读作 0 而可用）、主手物品不在 catalog 时 negate 两条（3b 前读作未装备而放行）。同一 partial 中 reaction 侧的 F07/F08、空槽与有战场零值各条在旧实现即通过。

| 用例 | 状态 | runner / 偏差 |
|---|---|---|
| F01 | PASS | fact runner `TestTriStateTruthTable`：二叶 all/any 九行、negate 三行，及作为子组时结果不变；`EquipmentAbilityConditionRules.Evaluate` 直接经记录型叶子求值 |
| F02 | PASS | `TestEmptyGroupsAndModes`：未知 mode 在两侧均阻止（原 B† 的 availability 按 all 处理已退场） |
| F03 | PASS | `TestEvaluationAndDiagnosticOrder`：四种组合均按 0、1、2、3 完整读取，诊断按 authored 顺序带组内路径，Unavailable 时主原因取首个；未知 mode 读叶子后为 Unavailable |
| F05 | PASS | Typed `TestMissingContextIsNotZero`：六项 fact 与环境 tag 的“不可读取 / 合法零或空”对照，两域三态一致，negate 不放行；bool 入口只在 Pass 时可用 |
| F06 | PASS | Typed `TestEventTuPrecedesInjectedStateWithoutGlobalFallback`：owner 与 reaction 两层；未注入战场时读不到 live runtime 的 TU 99 |
| F07 | PASS（新反例） | Semantics `TestSourceStackModelsAgreeAcrossConsumers`；未另改 Starfell runner，该 runner 在 3b 后仍通过 |
| F08 | PASS（新反例） | Semantics `TestSummonRadiusAroundHolderAgreesAcrossConsumers` 与 Typed `TestSummonAnchorIsResolvedPerReadAndNeverWidened`（每个 decoy 在半径内只破坏一个过滤条件；target anchor 缺失为 Unavailable；availability 不能解析 target anchor）。发布侧对应 publish-contract runner 的两条 availability 半径用例 |
| F10 | PASS | Typed `TestStatusPresenceAndUnavailableSubject` |
| F11 | PASS（新反例） | Typed `TestEquipmentTagDependenciesAndExistence`，Semantics `TestUnreadableInputsBlockEvenUnderNegate` 的 catalog 缺定义子例 |
| 回归对照 | PASS | fact、publish contract、dispatch、nested-kill、granted-skill selection、conditional mitigation tier、Umbrella Sword、Starfell、Ravenplume、Lunareclipse、Phoenix 单件行为与内容、weapon profile overlay、content registry、JSON content、schema export、defense schema、preview integrity、attack-hit reaction、AI granted skill、offline validation、optional defaults、装备闭包生成三个 runner、Glory、Oathscar、Eternity Edge、Smith's Regret；CLI 测试 10/10 |

两个 runner 因 3b 收紧而调整 fixture，都是测试依赖了被移除的行为：`run_umbrella_sword_weapon_ability_regression.cs` 以 `DamageResolutionContext.Empty()` 结算伤害，原先靠 evaluator 回退读取 runtime 的战场环境，现改为注入同一 `BattleState`（与设计文档“装备 query 只读显式注入的 state”一致）；`run_equipment_conditional_mitigation_tier_regression.cs` 的程序化 ImportModel 未填 `value_kind`，3a 起被 `fact.value_type_mismatch` 拒绝，此后 `GetBindingDefinitionsTyped()[…]` 抛出未捕获异常，runner 无法退出而超时（阶段 3a 复核的扫描已出现，当时漏看），现补 `value_kind` 并在重建失败时提前返回。生产路径核查：全部生产 `AttackContext` 构造都设置 `BattleState`，带显式 `DamageResolutionContext` 的生产伤害调用都经 `WithBattleState`，没有调用无上下文的 `ResolveEffects` 重载。

### 2026-10-19 类型化合同状态

kind 表 `04b29ea0548e`。`dotnet build magic.csproj` 0 警告 0 错误、无 `MAGICARCH`；`dotnet build tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj` 0 错误。publish-contract runner 的 `TestContractMatchesRuntimeRegistrations` 新增 kind 表与 payload/条件 catalog 的双向相等及 fact 往返断言，通过；上表回归对照均在类型化之后的程序集上执行。

迁移后的全量扫描：`python tests/run_regression_suite.py --pattern <dir> --jobs 8 --test-timeout-seconds 300` 依次覆盖 `tests/battle_runtime`（424 项完成，24 失败）、`tests/runtime`（87/8）、`tests/equipment`（20/7）、`tests/progression`（112/2）。期间并行工作 04:16 起恢复写入并于 06:42 重建程序集，扫描后段运行在包含其修改的程序集上。失败归因：

- 与本批相关并已处理：上述 Umbrella Sword 与 mitigation tier（重跑通过）；Phoenix 单件内容回归以 `_test.Eq` 的 object 重载比较 kind 与 wire 字符串，编译期发现不了，并行工作 04:44 已改为比较 enum，重跑通过。另以多行扫描确认 tests 与 battle/game_runtime/ui 中再无 kind/fact 与 wire 字符串的比较或文本化输出。
- 经定位与本批无关：Executioner Axe 两条预览断言——临时探针显示 `ResolveCriticalHitOverride` 在有无注入战场时都返回强制暴击，预览中的标记在并行工作改动的攻击预览管线里被清除（新出现“背击 AC -2”）；Heartbane 与 Wolf Bow 的授予技能无 availability 条件，失败来自并行工作改为 `BattleState` 账本的 per-battle/世界日次数与回合次数；Frost Warden 的来伤转换路径不读取任何条件；change equipment 是战斗背包实例查找。Executioner、Frost Warden、Wolf Bow 与 change equipment 在 HEAD 加 3a 的隔离副本中均通过，差异来自并行工作。
- 阶段 2 归因时已存在：AI advantage、两个 projection lease、动画预览、移动光环/移动足迹/屏障移动费用/后撤射击/绊索箭/死亡收割/地面场支付、战斗面板、damage recovery、Phoenix 套装、棱彩法球、stage6。
- 并行工作的新内容或新 runner：save modifier 重骰、unit transit、Iron Bulwark 主动技能移动、唯一装备池与套装数量（9 套对 5 套）、enemy brain 数、item 规范 JSON、技能 DTO 字段数、技能诊断 golden、生成技能准入、resource validation、full combat effect inventory；`run_equipment_ambush_regression.StealthPreview.cs` 等 partial 文件与几个当时不在程序集中的新 runner 以“找不到类”在 1 秒内失败；Silvermoon 每日次数在并行负载下清理隔离存档目录失败（阶段 2 已记录）。

### 2026-10-20 阶段 4 状态

源码范围：HEAD `594cbae` 加阶段 4 未提交修改（manifest SHA-256 前缀 `a1e02dc9cc8d`）；实施期间共享工作区无外部写入。C09–C11、C13 在 JSON runner 的 partial `EquipmentAbilityJsonContentStage4Contracts.cs`，C12 在 REG 的 partial `EquipmentAbilityContentRegistryDefinitionDetachment.cs`，两者都不以 `run_*.cs` 命名。

| 用例 | 状态 | runner / 偏差 |
|---|---|---|
| G01 | PASS | GEN `GenerationIsDeterministicTests`：测试专属小 manifest（action 故意按 order 2、1 书写，含 runtime-only fact、自定义入口与参数、两个容器、wrapper/payload/direct 三类 null 规则），与手写 golden 片段及 nullability 文件全文比较；两次 `--write` 字节与 mtime 不变，`--check` 退出 0；无 BOM、仅 LF、单末尾换行，头含 schema/hash/version，无时间戳与临时根路径。改一项 lane 声明后 10 个输出的头 hash 全部更新，去头后只有 support contract 一个文件的 body 变化 |
| G02 | PASS | `DriftTests`：缺文件（EACG010）、改 1 字节（EACG011）、带合法头的过期文件（EACG012）时 check 退出 1，且全树字节与 mtime 不变；write 补齐/恢复并只删除该过期文件，随后 check 0。进程内把单文件替换注入为 `OSError`：退出非 0（EACG002），该文件保留完整旧字节，不留临时文件，后续 check 仍报 EACG011 |
| G03 | PASS | `NonMutatingFailureTests`：生成目录内无头 `Manual.cs`、伪头文件、子目录均使 check/write 退出 1（EACG013），write 也未顺带修复另一处缺失；16 种非法 manifest（未知 shape/container/action、重复 order/wire/null 路径、空或非法路径、非法符号与入口参数、多余的 `output_path` 键、不支持的版本、非 JSON）均退出 2 且全树不变，以稳定原因文本断言、无 traceback；layer override 缺失或多余为退出 1；路径 guard 拒绝 `..`、输出目录本身、兄弟目录与根外绝对路径，root 内外无新文件 |
| G04 | PASS | `SharedTargetsTests`：XML 检查两个项目各导入同一 targets 一次、magic 无 Compile Include、CLI 只链接 content 单一 glob 与既有 closed vocabulary；targets 为 `BeforeTargets=CoreCompile`、仅 DesignTimeBuild 跳过、无 Inputs、只含 `--check`。临时 harness（仓库根与 Python 包装脚本路径都含空格）实际 `dotnet build`：fresh 通过，增量构建再次执行 check，生成文件漂移时以 EACG011 失败且不改生成文件，`-p:DesignTimeBuild=true` 跳过检查。CI 文本检查 `content-contracts` 显式发现 GEN/CLI 测试、`regressions` 依赖它、`validate` 要求其成功；仓库无 remote，CI 未运行 |
| C09 | PASS | JSON `AssertActionWrapperNullabilityByContainer`：以生产 `equipment_abilities.json` 注入一个 world effect（payload 不含 null 的生产动作，wrapper 非 null）为形状合法基线，四容器 × 两字段显式 null：前三容器 schema-only 无诊断，world effect 报 `content.json.template.null_not_allowed` 到字段。另对生成表的 35 条路径逐条放 null 正例，并对未声明的父路径放 null 负例（骨架文档只检查 null 规则，不要求形状合法） |
| C10 | PASS | JSON `AssertMissingNullDefaultAndWrongPayloadRemainDistinct`：删 condition_group 报 `equipment_ability.dto.invalid_entry` 恰在 action 对象 pointer；显式 null 与完整空 group 形状层通过；apply_status payload 配 `heal` 报 `equipment_ability.dto.payload.invalid` 到 `/payload` 且不报 unknown kind；fatal success 空 group 形状层通过、完整导入以 `contract.fatal_success.condition_group_unsupported` 拒绝 |
| C11 | PASS | JSON `AssertThreeLayerRoundTripPreservesNestedValues`：合成 pack（reaction、outcome entries、fatal success 的 id 均按 [z, a]，heal 两项 dice、add_damage_dice 的 count bonus 一项 null 一项 fact 对象，wrapper null/对象组合）ImportModel→DTO→ImportModel→DTO canonical 字节相等，wire 上 id 顺序与 null/对象差异保留；Rebuild 后 Definition 的顺序、typed kind、null 与空 group 区别、gate、dice、outcome 区间与 fatal 动作逐项正确。world effect 只做 schema-only 往返（字节相等），不发布 |
| C12 | PASS | REG `TestDefinitionsDetachFromMutableImportCollections`：两 pack（依赖须同批）以可变 `List` 提供 dependencies、bindings、reactions、actions、dice terms、required item tags、条件与 tag 列表；Rebuild 后对源 list 增删、反转、替换元素并清空，Definition 值与顺序不变、registry 仍返回同一 binding；Definition 暴露的 `ICollection<T>`/`IList<T>`/`ISet<T>` 写入均被拒绝 |
| C13 | PASS | JSON `AssertGeneratedRegistrationsAreBijective`：直接读取 manifest，与 kind wire 表、catalog、schema branch（kind 与 DTO 类型）、handler spec（三类类型、preview 支持、state access）、enum 配对、fact 表与合同、runtime-only/aggregated、fatal success、20 条 lane 逐项按序比较；manifest 的 71 个 `[JsonSerializable]` 根都能从生成的 context 取到元数据。每个 kind 以首个生产实例为 fixture，经 parser（ImportModel 类型）、两次 DTO 往返（JSON 节点相等）与 snapshot 中的 Definition（kind 与 payload 类型）对照，缺 fixture 显式失败；tracked schema 字节一致由既有断言与 SCHEMA runner 覆盖。runtime 无按 kind 注册的 delegate 表，该子项不适用 |

变异检查：临时在生成表中给 world effect 加一条 null 路径、并把 `finalized_damage.taken` 的 once_scope 翻转，以空操作 Python 包装绕过构建检查后重建，JSON runner 恰在 C09 与 C13 对应断言失败；还原后 `--check` 通过并重新构建。另在生成文件中临时加一个 content_authoring → application 的引用：有生成的 `.editorconfig` 时报 `MAGICARCH001`，去掉后 0 错误，证明该配置是 analyzer 覆盖生成文件的必要条件。

验收命令与结果（均为退出码 0）：

```powershell
python tools/equipment_ability_contract_codegen/generate_equipment_ability_contract.py --check
python -m unittest discover -s tests/tooling -p 'test_equipment_ability_contract_codegen.py'   # 14 tests OK
dotnet build tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj                # 0 警告 0 错误
python -m unittest discover -s tests/tooling -p 'test_content_json_validation_cli.py'          # 10 tests OK
dotnet build magic.csproj                                                                         # 0 警告 0 错误，无 MAGICARCH
```

随后逐个执行 `godot --headless --path . --script <runner>`，下列 runner 均 PASS、退出 0、lifecycle `failures=0`：content registry、JSON content、`run_content_json_schema_export_regression.cs`（正式 schema 字节不变，`data/schemas` 无改动）、publish contract、fact contract、dispatch contract。

`python tests/run_regression_suite.py --pattern run_equipment --jobs 6 --test-timeout-seconds 300`：50 项完成，46 通过、4 失败。4 个失败逐个单跑，断言与此前状态表记录一致、日志无内容导入或合同诊断：`run_equipment_movement_aura_regression.cs`、`run_equipment_movement_trail_regression.cs`（移动费用与到达终点）、`run_equipment_damage_recovery_regression.cs`（恢复数值）在阶段 2 归因时即失败，`run_equipment_save_modifier_regression.cs`（失败豁免重骰概率）是并行工作的 runner，3a 时已失败。

本设计不默认要求 BattleSim、性能基准、完整 routine suite、原生 UI 点击或视觉验收。真实 selection/runtime 测试证明声明的调用链，不能替代生产主场景输入 E2E；focused PASS 也不是行/分支覆盖率。

### 2026-10-20 阶段 4 后一小批与遗留用例状态

源码范围：HEAD `594cbae` 加阶段 4 与后一小批的未提交修改（manifest schema 2，SHA-256 前缀 `b659fa60aec4`）。D07/D09/D11/S05 由并行 writer 在共享工作区编写并逐个运行；后一小批先在工作区外的源码副本中编译，同步后在共享工作区统一验证。期间无其他外部写入。

| 用例 | 状态 | runner / 偏差 |
|---|---|---|
| D07 | PASS | `run_equipment_direct_effect_bonus_dice_regression.cs` 的 `TestCanonicalWeaponDamageCountsEquipmentDiceOnce`，两个子例：`on_damage_roll/before_damage`（伤害查询 lane）与 `on_hit/after_hit`（命中附伤查询 lane，接真实 reaction sink）。武器 1D1、附伤 1D1+2、目标 HP 20：HP 降为 16，`WeaponDamageDice.Total=1`，只有一个带附伤骰的段。偏差：`DamageDiceRollDetail.Total` 只含骰子部分、平加在 `Bonus`，因此断言为 `Total=1`、`Bonus=2`，而不是设计写的 `Total=3`。变异检查：把 `BattleDamageResolver` 三处 after-hit context 的 `ApplyDamageDiceActions` 改为 true，runner 仍通过——攻击调用方从不把 after-hit 结果中的附伤骰转为伤害，该开关在攻击链上只决定是否再次尝试 once_scope，伤害“只计一次”在结构上成立。本用例因此固定两条 lane 的 canonical 计数，不能当作该开关的回归保护 |
| D09 | PASS | `run_equipment_ability_preview_integrity_regression.cs`：`TestRepeatedFinalizedPreviewIsIdenticalAndLeavesCanonicalStateUnchanged`（连续两次 `PreviewDamageEffectTyped` 均为 5000bp、conditional、未 applied，ground `trigger_skill` 保持 `ground_trigger_skill_requires_full_battle_preview`；AI mutation snapshot 与 HP/AP/状态数/per-battle charge 快照不变）；`TestFinalizedPreviewDoesNotConsumeGenericGateQueueBeforeFormalExecution`（队列 `[100,1]`，两次 preview 后正式执行依次 100/fail 无状态、1/pass 有状态）。fatal 两条 save branch 既有用例已覆盖分支 usage，未改 |
| D11 | PASS | `run_bonecrusher_weapon_ability_regression.cs` 的 `TestBoneShatterCommandPreviewReportsBaseAndConditionalDiceRange`：真实 `PreviewCommand` 的 min/max，undead 6/31、humanoid 4/15，canonical HP 不变。Ravenplume、borrower teardown 未改且通过。handler registry 子项不适用（runtime 无按 kind 注册的 delegate 表）。Executioner Axe 仍为 2026-10-19 记录的两条攻击预览断言失败，与本批无关 |
| S05 | PASS | `run_battle_ai_equipment_granted_skill_regression.cs` 的 `TestPhoenixGauntletGrantedSkillCandidateFollowsMainHandAvailability`：正式凤凰手套 `binding.phoenix_rebirth.gauntlet.flames`，真实 runtime 与 `BattleAiUnitSkillCandidateEvaluator.Evaluate`，preview callback 计数后调用 `runtime.PreviewCommand`。主手空：产生带具体 grant entry id 的 candidate，preview 至少调用一次；主手持 `raider_greataxe`：无 candidate，preview 调用 0 次。不经 plan assembler |
| C13 扩展（字段拷贝、词汇、trigger-timing） | PASS | JSON runner 新增 `AssertGeneratedFieldCopiesCoverEveryMember`（每个带 `fields` 的 kind 与 DTO JSON 属性、ImportModel 成员、Definition 可初始化属性逐一相等）与 `AssertVocabularyMatchesManifest`（词汇列表按序相等，trigger/timing 的 wire 经 `TryParseTrigger`/`TryParseTiming` 得到 manifest 的 enum，两 enum 名集合与 manifest 相等）。变异检查：删去 `heal.clamp_attribute_bonus_at_zero` 后三条成员断言同时失败 |
| G01–G04 | PASS | G01 测试专属 manifest 增加覆盖六种 codec 与全部修饰符的 `fields`、词汇与 trigger-timing，金样片段逐行比较；G03 新增 13 种非法 manifest（未知/越界修饰符、缺 `project`、重复字段、`project_min` 与 `project` 并用、未知 codec、非法字段名、带 `fields` 却覆写入口、默认入口签名不全、lane 用未知 trigger、timing 无 lane、subject/值类型不在词汇内），均退出 2 且全树不变；G04 改为断言 CLI 只链接 content 单一 glob |

验收命令与结果（均为退出码 0）：

```powershell
python tools/equipment_ability_contract_codegen/generate_equipment_ability_contract.py --check   # 13 generated files up to date
python -m unittest discover -s tests/tooling -p 'test_equipment_ability_contract_codegen.py'   # 14 tests OK
dotnet build magic.csproj                                                                         # 0 警告 0 错误，无 MAGICARCH
dotnet build tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj                # 0 警告 0 错误
python -m unittest discover -s tests/tooling -p 'test_content_json_validation_cli.py'          # 10 tests OK
```

随后逐个执行 `godot --headless --path . --script <runner>`，下列 16 个均退出 0、lifecycle `failures=0`、无测试断言错误：JSON content、content registry、schema export（`data/` 无改动）、publish contract、fact contract、dispatch contract、offline validation、direct-effect bonus dice、preview integrity、Bonecrusher、AI granted skill、Ravenplume、borrower teardown、fatal intercept runtime、attack-hit reaction、unit enter radius。`python tests/run_regression_suite.py --pattern run_equipment --jobs 6 --test-timeout-seconds 300`：50 项完成，46 通过，4 个失败与阶段 4 状态记录逐条一致（movement aura、movement trail、damage recovery、save modifier 重骰），日志无内容导入或合同诊断。

观察项（本批未改）：manifest 的 `hit.unit_enter_radius` lane 允许 `add_damage_dice`，但该提交路径只把骰子追加到 after-hit 结果、消费 once_scope，没有任何调用方把这些骰子结算为伤害；生产内容未在该 lane 使用 `add_damage_dice`。按阶段 3a 原则应在合同中拒绝或补上结算，属于需要单独决定的合同修复，不随本批改动。已于同日关闭，见下节。

### 2026-10-20 进入半径附伤合同修复状态

源码范围：上节状态加本批（manifest SHA-256 前缀 `9e8bee16ea69`）。把本批两处 manifest 改动在工作区外还原后，重建的 manifest 哈希正是上节的 `b659fa60aec4`；用两份 manifest 各自生成，13 个文件中只有 support contract 的 body 不同（lane 表少 `add_damage_dice`，加两条注释），其余 12 个只差头 hash。

| 用例 | 状态 | runner / 偏差 |
|---|---|---|
| C06 进入半径附伤 | PASS（新反例） | publish-contract runner `TestReactionFieldsFollowTheirLanes`：普通 actions 与 outcome actions 中的 `add_damage_dice` 分别以 `equipment_ability.contract.action.lane_unsupported` 拒绝（纯 validator 恰 1 条，JSON import 与直接 Rebuild 同 rule 同相对 pointer，失败 Rebuild 保留上次 snapshot）；outcome `heal` 正例通过。旧 manifest 下同一 outcome 输入是该 runner 的 `AssertValid` 正例 |

验收命令与结果（均为退出码 0）：

```powershell
python tools/equipment_ability_contract_codegen/generate_equipment_ability_contract.py --check   # 13 generated files up to date
python -m unittest discover -s tests/tooling -p 'test_equipment_ability_contract_codegen.py'   # 14 tests OK
dotnet build magic.csproj                                                                         # 0 警告 0 错误
dotnet build tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj                # 0 警告 0 错误
python -m unittest discover -s tests/tooling -p 'test_content_json_validation_cli.py'          # 10 tests OK
```

随后逐个执行 `godot --headless --path . --script <runner>`，下列 6 个均 PASS、退出 0、lifecycle `failures=0`：publish contract、JSON content（C13 直接读取 manifest 的 lane 对照）、content registry、unit enter radius、dispatch contract、schema export。

### 2026-10-20 提交复核

提交前在共享工作区复跑上节五条验收命令与“阶段 4 后一小批”一节列出的 16 个 runner，均退出 0、lifecycle `failures=0`。runner 于 23:27–23:35 串行运行，使用 21:46 由本节状态构建的程序集；并行工作 23:30 起只改源码与 `gear_sets` schema（schema export 已在此前结束），其新增内容 JSON 23:36 才出现，晚于全部 runner。AI granted skill runner 另输出一行 GameLog `[ERROR] battle.hit.resolve_failed`（S05 fixture 的敌方单位未设 `armor_class`，凤凰手套技能的 preview 走失败分支）；该行不匹配 suite 的 `--fail-on-output-error` 前缀，S05 的断言（可用性门禁与 preview 调用次数）不受影响。

提交按行为拆成三笔：`ae937e6`（阶段 4 与后一小批，manifest 为 `b659fa60aec4`）、`8cf5ba4`（D07/D09/D11/S05）、`6ae5478`（进入半径附伤合同修复，manifest 为 `9e8bee16ea69`）。提交期间另一并行工作开始在共享工作区写入（coordinated weapon attacks、套装 id 等），三笔提交只含本方案的 hunk，`ae937e6` 的 manifest 与生成文件由前一状态重建；`6ae5478` 在工作区外的干净 worktree 中 `--check` 通过，`dotnet build magic.csproj` 0 警告 0 错误、无 `MAGICARCH`。

### 2026-10-25 归档复核

方案移入 `docs/archive/implementation-plans/landed/` 时补记两项。

**既有失败的后续定位。** 3a 起各状态表记为“与本方案无关”的 5 个失败，2026-10-24 由另一任务定位并修复；修复在共享工作区，截至本节未提交：

- movement aura、movement trail：fixture 过期。`62b3270` 起装备时序 reconcile 把当前移动力压到容量上限（默认 2），fixture 给 4/10 点移动力却没有容量加成；补 `MovePointCapacityBonus`。
- damage recovery：fixture 过期。`255f032` 起 reaction 侧 `has_status` 要求层数大于 0，fixture 的状态为 0 层；补 `stacks=1`。
- save modifier 重骰：fixture 过期。单位未设 `HP_MAX`，伤害包结束时 HP 被压成 1；补 `HP_MAX=30`。
- Executioner Axe 两条攻击预览断言：runtime 缺陷，不是 fixture。`255f032` 随并行的潜行/伏击工作引入观察者预览副本（`BattleObservationRules.CreateObservedPreviewState`），而 `BattleDetachedPreviewState.Create` 不复制装备目标标记，死亡判决标记在预览中丢失。2026-10-19 状态表归因于“并行工作改动的攻击预览管线”，方向正确，直接原因是该副本。修复为复制标记的一行，新回归 `TestDetachedStateCarriesEquipmentTargetMarks` 在旧代码失败。

本节只用 `git diff` 核对了上述修复与新回归存在于工作区，没有复跑这 5 个 runner。

**availability 来源绑定状态条件。** 源码范围：HEAD `05bbf81` 加共享工作区未提交修改（Ancient Emperor 等并行工作，最后写入 2026-10-24 06:32，本批期间无外部写入）。本批只改纯合同 validator 与 publish-contract runner；注释中的方案路径改到归档位置，涉及 13 个文件（含该 runner）。

| 用例 | 状态 | runner / 偏差 |
|---|---|---|
| C06 availability 来源绑定状态 | PASS（新反例） | publish-contract runner `TestContainerLaneAndQueryDomainSupport` 新增三条：availability `has_status`（不设字段）正例；同一条件设 `require_source_binding_match=true` 以 `equipment_ability.contract.condition.parameter_unsupported` 拒绝（纯 validator 恰 1 条，JSON import 与直接 Rebuild 同 rule 同相对 pointer，失败 Rebuild 保留上次 snapshot）；reaction `on_hit` 上同一条件正例。只加规则常量、不加检查时，runner 恰在该负例的 7 条断言失败 |
| C08 补充 | PASS | 干净 worktree 中的真实 CLI：同一 availability 输入不设字段 exit 0；设字段 exit 1，诊断为上述 rule 与 `/entries/0/bindings/0/granted_actions/0/availability_conditions/conditions/0/payload/require_source_binding_match`。临时脚本，未加入 CLI 测试 |

共享工作区：`dotnet build magic.csproj` 0 警告 0 错误；publish contract、offline validation、JSON content 三个 runner PASS，lifecycle `failures=0`；content registry 仍只在“28 个可执行 action handler”断言失败（actual 30），来自并行工作未提交的 manifest 新增 kind，2026-10-24 已记录；`--check` 通过，codegen 测试 14 OK。CLI build 有 21 个错误，全部在并行工作未提交的文件中（mind-read、spell absorption、spell modifier 的 Godot 引用、技能 import model），因此共享工作区的 CLI 测试无法运行。

干净 worktree（HEAD 加本批代码 diff）：`--check` 通过，CLI build 0 错误，CLI 测试 10 OK，codegen 测试 14 OK，`dotnet build magic.csproj` 0 错误。worktree 中未运行 Godot runner。
