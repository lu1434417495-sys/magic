# 角色成长与 CharacterManagement 模块可重建规格说明

> 状态：`Current / Implemented`
> 成长与晋升链核对日期：`2026-09-14`；其他章节沿用各模块既有核对。

更新日期：`2026-09-14`

## 目标与边界

本文描述 PartyState、PartyMemberState、UnitProgress、技能/职业/成就/任务、属性服务、CharacterManagementModule 与奖励流的可重建规格。它覆盖世界、战斗、仓库、任务和 UI 共同依赖的角色成长真相源。

## 模块拓扑

```text
GameContentCatalog(typed skill/profession/achievement/quest/item/identity)
  -> CharacterManagementModule
    -> PartyState / PartyMemberState / UnitProgress
    -> Attribute services / Equipment projection / Progression rules
    -> QuestProgressService / Achievement progress / PendingCharacterReward
GameRuntimeFacade sidecars
  -> PartyManagementWindow / PromotionChoiceWindow / MasteryRewardWindow
  -> IGameRuntimeCharacterInfoQuery -> GameRuntimeCharacterInfoBuilder
    -> GameRuntimeCharacterInfoContext -> CharacterInfoWindow（typed 直达）
    -> GameRuntimeCharacterInfoContext -> BuildSnapshotPlain() -> headless snapshot
```

`PartyState` 是运行期真相源；content catalog 只提供只读定义。不要把角色运行态塞回 content catalog。

`CharacterManagementModule` 每次内容绑定创建一个私有、过滤后冻结的 `ProgressionContentCatalog`，由成长服务、职业分配/规则、技能融合与属性上下文共同借用技能/职业索引。工厂每次仍创建独立的 service 图并绑定对应人物进度，静态目录不包含可变人物状态。普通公开 `Setup` 输入仍防御复制；属性上下文只有可信目录与两张索引的身份全部对应时才能复用，否则重新复制。重设或释放模块只替换目录引用，不清空已有借用者的目录；装备、临时效果等动态属性输入仍保留隔离副本。

## PartyState 契约

PartyState 至少包含：active members、reserve members、leader member id、warehouse、quest state、achievement progress、pending rewards、货币/声望等队伍级字段。可持久化的正常游戏态必须保持 active/reserve 成员 id 唯一、主角始终位于 active、active 非空，并由一名 active 成员担任 leader。主角死亡后的空 roster 只属于 Game Over 临时态，不得覆盖最近一次正常存档。

PartyState v9 的 canonical schema 额外精确包含 `world_renown: int` 与 `country_reputations: Dictionary`。`world_renown` 是全队共享的世界知名度，合法范围为 `0..100`；它不表示任何具体国家对队伍的态度。`country_reputations` 以非空、规范化后的 `country_id` 为键，每个国家独立保存 `-100..100` 的声望值，未记录的国家读取为 `0`。写入与增减 API 对数值执行范围钳制，并拒绝空 `country_id`；不同国家的值不得共享，也不得从 faction id、据点名或显示名推导。

PartyMemberState 包含 member id、display name、identity（race/subrace/age/bloodline/faith 等）、base attributes、equipment state、UnitProgress、当前资源/状态摘要。`current_hp` 是生死状态的唯一权威字段：运行时的 `is_dead` 只由 `current_hp <= 0` 派生；存档仍输出 `is_dead` 作为冗余一致性校验，载入时严格拒绝二者矛盾的 payload，不做自动归一化。

## 自然年龄与种族成长度年度推进（2026-10-28）

世界步进通过 `CharacterManagementModule.AdvanceNaturalProgressionToWorldStep` 结算两条独立时间链：`NaturalAgeProgressionService` 为所有有年龄 profile 的角色增加实际年龄与生理年龄；`RacialGrowthService` 仅为有成长 profile 的角色增加 G。每年均为 `WorldTimeSystem.StepsPerYear = 5400` 步，个人周年从创建世界步起算。普通人类不再因缺少 G profile 而跳过老化。

`PartyMemberState.age_year_boundary_world_step` 是独立年龄年度游标；建卡初始化、复制、canonical payload 与 plain save snapshot 均保留它。只有完整年被消费，余步保留；重复／较早的世界步不再发放年龄。G 奖励不改变年龄、星界记忆或年龄游标；G 达上限后仍继续老化。年龄推进不重发出生／晋升属性、不回满当前资源；角色模块刷新有效年龄阶段并保留既有阶段修正来源，再按实际属性上限裁剪资源。

年龄游标从 SaveVersion 32 起严格保存；当前 SaveVersion 33 同时保存修炼游标、定点投入与潜修快照，不读取旧版本，不提供迁移。现有 `max_natural_age` 仍不是寿终执行入口。2026-10-29 的软阈值资源接入见[修炼资源闭环](practice_growth.md)；世界时间按步先结修炼、再推进年龄/G，新阶段不追溯到前面的时间。

聚焦验证入口：`tests/progression/core/run_natural_age_progression_regression.cs`、`tests/progression/identity/run_age_identity_without_growth_regression.cs`、`tests/progression/core/run_racial_growth_acquisition_regression.cs`。

## UnitProgress 契约

人类开局的六种出身由独立 `origin_id` 保存；属性、trait、出生资源及人类多才的熟练度倍率规则见 [人类出身与多才](human_origins.md)。

UnitProgress 是技能/职业成长 owner：

- skill progress 和 profession progress 正式承载面是 internal typed dictionary；Godot dictionary 只作边界投影。
- 出生生命上限为 `6 + 种族生命骰最大值 + 2 × 体质修正`，至少为 1；创建身份完成后按不含装备临时修正的有效体质初始化，并把当前 HP 设为该上限。
- 本次生命公式不增加 save 字段、不迁移或追溯改写旧角色已有 HP。敌方生命继续使用既有 level 与 footprint 公式；种族内容只为玩家角色的出生和职业晋升提供种族生命骰配置。
- combat resource id 合法性由 `CombatResourceIds` 统一拥有，不在 UnitProgress/BattleUnitState 复制 HashSet。
- `merged_skill_source_map` 等来源映射应保持 typed owner，避免 UI dictionary 成为业务态。
- `UnitProgress.version = 2`。职业晋升历史是技能成长机会已消费的唯一持久事实；每条记录明确唯一 `growth_trigger_skill_id` 和 `growth_trigger_level`，各职业 rank 必须连续，记录数等于 rank，人物等级等于所有职业 rank 之和。同一角色不能出现重复触发技能。
- 活跃成长触发、锁定列表、技能锁定／领取标志和待选职业缓存已移除。历史可引用已遗忘或融合移除的技能，不能因此删除已发生的晋升；当前不存在或未学习的技能仍不能充当职业资格。
- `DuplicateState()` 直接复制 CLR 状态，只在副本同步派生集合，不改写源对象。提交的副本发布边界及资格公式见 [技能驱动晋升](skill_driven_promotion.md)。

善恶度继续由每名成员各自的 `UnitProgress.reputation_state.morality: int` 持有，并随成员状态保存、载入和深复制；它不是 PartyState 的全队共享值，也不是国家声望。当前字段层只提供 `GetReputationValue("morality")` / `SetReputationValue("morality", value)`，尚未定义区间、阵营判定或由任务自动传播的规则；世界名望与国家声望的写入不得隐式联动善恶度。

## 内容定义

- `SkillDef` / `CombatSkillDef`：技能 id、等级上限、消耗、目标、效果、special profile id。
- `ProfessionDefinition`：职业 id、rank gate、promotion requirement、granted skills、属性成长；由 `professions` strict JSON domain 唯一投影。
- 职业等级上限：当前七个生产职业配置 `max_rank = 5`，由 `ProfessionDefinition.MaxRank` 限制实际晋升；**每个职业的设计最高等级为 20 级**。当前配置与设计规范的区别见 [技能驱动晋升](skill_driven_promotion.md)，完整成长设计不得以当前 5 级配置替代 20 级上限。
- `AchievementDef`：触发条件、progress key、reward。
- `QuestDefinition`：provider、objectives、rewards、accept/complete/claim 条件；由 `quests` strict JSON domain 唯一投影。
- identity catalog：race/subrace/age/bloodline/faith/barrier/ascension/stage advancement 等 typed 定义。

所有 runtime 查询都应使用 typed `StringName` key。职业、任务、race/subrace/age/bloodline/ascension/faith/stage advancement registry 在 process snapshot 构建期从固定 JSON 目录投影 typed catalog；建卡候选、建卡提交与身份校验只接收不可变 `ProgressionIdentityCatalogData`，runtime 不接收 `ProgressionContentRegistry`、JSON DTO/import model 或 string-key fallback。

## CharacterManagementModule Setup

setup 输入：PartyState、typed skill defs、profession defs、achievement defs、item defs、quest defs、equipment allocator、progression identity catalog。setup 后模块负责：

- 读取/写回 party state。
- 计算属性快照、装备视图、武器投影。
- 授予技能 mastery、结算职业晋升、成就进度、任务进度。
- 查询当前晋升方案，创建 pending mastery reward。
- 处理技能书学习、任务奖励、战斗结算成长。

## 成长事件流

常见入口：

1. 战斗贡献/胜利 -> battle runtime 生成 mastery/contribution/loot -> writeback service 调 CharacterManagement。
2. 世界服务/任务 -> QuestProgressCommandPayloadData -> QuestProgressService / CharacterManagement。
3. 物品使用 -> PartyItemUseService -> ICharacterSkillLearningGateway。
4. 世界时间跨天 -> daily practice growth。

所有成长结果应返回 typed delta/result；UI 只展示结果，不直接改 UnitProgress。

## 转职与奖励

- `CharacterManagementModule.GetPromotionOffers` 从当前角色事实查询完整方案，不保存候选缓存；死亡成员无方案。
- 完整晋升条件满足后由 runtime 自动开窗；已有 modal 时排队，暂缓后恢复世界／战斗并保留常驻晋升提示，同一批机会不反复弹出。人物管理、提示按钮或 G 可重新打开；新机会与读档恢复会重新自动提示。资格查询与展示去重的边界见 [技能驱动晋升](skill_driven_promotion.md)。
- `ProgressionService.PreparePromotion` 在 `UnitProgress` 副本上结算核心化、职业归属、rank、HP、职业授予技能、属性成长和历史。全部成功后，CharacterManagement 仅替换一次 `member.progression`，再发 delta 和成就事件。
- 每次职业晋升的生命上限增量为 `种族生命骰掷值 + 职业生命骰掷值 + 2 × 体质修正`，至少增加 1。体质取晋升前该角色自身、不含装备临时修正的有效值；仍先结算 HP 再应用本次属性成长。既有等级不追溯重算，增加上限时不补满当前 HP。
- mastery reward 进入 PendingCharacterReward 队列；确认奖励后再写 party state。
- reward 队列真源在 PartyState，不能只放 WorldMapSystem 内存。
- `PendingCharacterReward` / `PendingCharacterRewardEntry` 是 `scripts/player/progression/` 下的 Party save graph DTO；progression service 只负责生成、应用和编排奖励，不拥有这两个持久数据类型。
- battle/world 临时晋升 prompt 的 owner 是 `GameRuntimePromotionPromptContext`，不进入存档。每次打开生成新 token，choice 保存展示信息及 immutable `PromotionCommitRequest`；请求明确 trigger、目标 rank、assigned／qualifier 集合和 prompt token，缺字段与空请求不能自动选择。提交既验证当前 prompt，又重新验证领域资格。`GameRuntimeRewardFlowHandler` 只弱借 `IGameRuntimeRewardFlowPort`；提交、持久化和 modal 清理由 facade capability 提供。headless、proxy 与 UI 按 `{member_id, member_name, choices}` 获取 detached plain snapshot，长期 owner 不保存 Dictionary/Variant 图。
- 世界晋升发布后通过既有入口保存；落盘失败返回 `PersistenceFailure`，内存保留已应用状态，重复确认不能重新掷骰。战斗晋升只更新当前角色与战斗投影，遵守保存锁，随正常战斗结算写回。暂缓和成功提交都会恢复晋升窗口冻结的 timeline。

## 任务与成就

Quest runtime setup 直接消费 typed `QuestDefinition`。`PartyState` 内部的 `QuestJournalState` 是任务阶段唯一 owner，active、claimable、failed 与 rewarded id 的迁移必须原子完成；对外任务查询返回 detached `QuestState`。任务 accept/progress/complete/claim/fail 都必须校验 quest id/objective id、状态、提交物品、奖励空间或失败原因。contract board 只投影 UI 字典，不反向驱动任务业务。

`defeat_enemy_in_single_battle` 消费战斗结算按敌人模板生成的单场聚合事件：事件必须携带非空 encounter id，且本场击败数一次达到目标值才写满进度；不足目标的战斗不写入部分进度，不能跨战累加。普通 `defeat_enemy` 保持原有累计语义。击败目标可选配一组 `encounter_profile_id` / `encounter_display_name`，并用非负 `encounter_growth_stage` 选择该 encounter 共享 roster 的正式阶段；接取命令据此在发布者附近创建稳定任务遭遇锚点，并用同一个 party + world transaction 提交或回滚。阶段直接写入 encounter anchor 已有的 `growth_stage`，不增加存档字段或版本。

成功领奖后的重复接取由 `is_repeatable` 控制；失败后的重启由独立的 `failure_policy = terminal/restartable` 控制。失败任务保存 `failed_at_world_step`、`failure_reason_id` 与失败上下文，不能继续推进、完成或领奖；restartable 重新接取时创建全新的 active state，不继承旧进度和失败元数据。

Achievement progress 应根据 typed event 更新，并把 reward 交给统一 reward flow。

## 属性与装备桥接

属性快照由 base attributes、identity、profession、equipment、status/reward modifiers 合并。装备视图必须通过 PartyEquipmentService/CharacterManagement 获取，战斗单位工厂从 CharacterManagement 读取正式快照和 known skill map。

`GetMemberAttributeSnapshotForEquipmentView(memberId, equipmentView)` 是“指定装备视图下的稳定有效属性”正式入口。它以同一个 equipment view 同时重算装备直接 modifier 与装备来源 trait，再与基础属性、身份/年龄/血脉/升华、职业/技能、角色 trait 和永久成长来源聚合；该入口不注入 battle-local temporary effects。装备需求、世界整备 preview/commit 与战斗内换装都必须消费此入口，不得直接读取 `UnitBaseAttributes` 或 `BattleUnitState.attribute_snapshot`。

## 人物信息临时上下文

`GameRuntimeFacade` 只持有 nullable、私有的 `GameRuntimeCharacterInfoContext`。该 context 在打开世界 NPC 或战斗单位信息窗时一次性构造，保存 detached 的 source、显示名、meta/status label、section/entry 以及可选 fate；不得持有 `BattleUnitState`、`WorldMapNpcData`、runtime/query owner 或 Godot collection。`GameRuntimeCharacterInfoBuilder` 只经弱引用 `IGameRuntimeCharacterInfoQuery` 读取所需事实，并直接产出 typed section/entry/fate。

长期 owner 内不保存 `Dictionary<string, object>`、`Godot.Collections.Dictionary` 或 `Variant` 图。窗口输入是 typed 直达：`WorldMapSystem` 经 `WorldMapRuntimeProxy.GetCharacterInfoContextTyped()` 把 context 本体交给 `CharacterInfoWindow.ShowCharacter(...)`，渲染链上不再有 Godot Dictionary 投影，也没有 UI 私有 schema parser；无 context 时传 `null`，窗口关闭。命运段落由窗口从 `GameRuntimeCharacterInfoFate` 现场格式化，属于展示层，不进入 plain snapshot。

headless snapshot 仍由 context 的 `BuildSnapshotPlain()` 单向生成 detached plain C# graph，payload 继续保持 `{display_name, meta_label, sections, status_label, source}`，战斗路径按原条件追加 `unit_id` 和 `fate`；空 tooltip、空 identity id 和空 fate 不输出对应键。plain snapshot 不得反向作为窗口输入。

context 在 runtime setup/dispose、成功进入或返回子地图、人物信息窗正常关闭，以及通过统一 sidecar modal port 离开 CharacterInfo 时清空；battle resolution 也会在清理战斗上下文时显式丢弃人物 context，避免已被新 modal 覆盖的 context 继续隐藏存活。正常关闭顺序必须保持 `context = null -> modal = None -> 更新状态 -> PresentPendingRewardIfReady()`，以保证待领奖励能在人物窗关闭后立即接续展示。世界 NPC 的 `service_type` / `facility_name` 在 `WorldMapNpcData.FromDictionary(...)` 时按正式 String payload 一次读取；`StringName` 不作为兼容输入。

## 回归入口

```bash
godot --headless -s res://tests/world_map/ui/run_party_management_window_regression.cs
godot --headless -s res://tests/world_map/ui/run_promotion_choice_window_schema_regression.cs
godot --headless -s res://tests/world_map/ui/run_character_info_identity_regression.cs
godot --headless -s res://tests/world_map/ui/run_character_info_window_fate_regression.cs
godot --headless -s res://tests/world_map/runtime/run_character_info_payload_schema_regression.cs
godot --headless -s res://tests/world_map/runtime/run_game_runtime_reward_flow_handler_regression.cs
godot --headless -s res://tests/runtime/facade/run_game_runtime_reward_flow_regression.cs
godot --headless -s res://tests/text_runtime/headless/run_text_command_party_battle_surface_regression.cs
```

## 安全约束

- 不恢复 public Godot dictionary 作为正式技能/职业/任务业务态。
- 不在 UI 或 GameRuntimeFacade 手写成长规则。
- 不做旧 schema compatibility，除非用户明确要求。
- save/schema 变更高风险，必须同步 serializer 和回归。

## 实现级补充：CharacterManagement 内部索引

setup 后应建立并持有以下 typed 索引：

- `IReadOnlyDictionary<StringName, SkillDefinition>`。
- `IReadOnlyDictionary<StringName, ProfessionDefinition>`。
- `IReadOnlyDictionary<StringName, AchievementDefinition>`。
- `IReadOnlyDictionary<StringName, ItemDefinition>`。
- `IReadOnlyDictionary<StringName, GearSetDefinition>`、`IReadOnlyDictionary<StringName, TraitDefinition>`。
- `IReadOnlyDictionary<StringName, QuestDefinition>`。
- `ProgressionIdentityCatalogData`。

这些索引只从 catalog typed view 初始化。不要在运行中扫描 public Godot dictionary projection 补 key。

跨 domain service 不直接依赖 `CharacterManagementModule`：技能书使用 `ICharacterSkillLearningGateway`，黑兆使用 `ICharacterMemberStateQuery`，Fate guidance 使用 `IFateCharacterGateway`。module 作为 composition root 实现这些窄端口，端口不暴露 catalog、完整 progression service 或其他无关能力。

## 实现级补充：Party 编成不变量

- active/reserve member id 不得重复。
- member id 必须存在于 party member map。
- 主角 id 必须指向仍存活的成员，且主角必须位于 active；正式编成入口不得将主角移入 reserve。
- 可持久化状态的 active 不得为空，leader 必须指向 active 成员；leader 无效时只可归一到 active[0]，不得用 reserve 或空 id 生成可继续游戏的存档。
- 主角死亡后允许在内存中形成空 roster 以展示 Game Over，但该临时终局状态不写盘。
- active 队伍容量由规则服务决定，UI 不能绕过。
- 移动成员 active/reserve 是队伍状态变更，必须持久化 PartyState。

## 实现级补充：技能成长

技能进度包含 skill id、level/mastery exp、learn source、核心与职业归属、融合 source map；成长完成事实由职业历史提供。授予技能时：

1. 校验 skill def 存在。
2. 校验 learn requirements / knowledge / achievement / profession gate。
3. 如果已知技能，按规则提升等级或忽略重复。
4. 如果需要替换/选择，生成 pending reward/choice，不直接覆盖。
5. 写 UnitSkillProgress typed dictionary。

战斗 mastery grant 必须包含 source unit、skill id、source kind、贡献值，结果进入 CharacterProgressionDelta。

## 实现级补充：职业成长与转职

职业进度包含 profession id、rank、核心／授予技能、活动／隐藏状态和 promotion records，没有独立职业经验池。转职流程：

1. 根据 `ProfessionDefinition` 的 rank gates 和 requirements 计算候选。
2. 为每个未消费且达基础门槛的技能生成临时 PendingProfessionChoice，保存已求解的完整请求；只有选中 trigger 被投影为核心。
3. UI 提交完整冻结请求后，再校验 rank、来源、标签、归属、容量及未重复使用。
4. 在副本结算成长并一次发布，返回 progression delta。
5. 清当前 prompt，按世界保存／战斗写回边界持久化。

不要让 UI 构造职业结果；UI 只提交选择。

## 实现级补充：Quest 状态机

QuestState 至少包含：quest id、status、objective progress、accepted/completed/claimed/failed 时间、failure reason 与最近上下文。状态流：

```text
not accepted -> active -> completed -> claimed
                      \-> failed -> restartable ? fresh active : terminal
```

- accept 校验 provider/前置/是否允许 reaccept。
- progress 校验 objective id 和 payload source。
- submit item 先 preview warehouse 扣除，再更新 objective；失败不扣物品。
- complete 校验所有 required objectives。
- claim 发奖励，奖励入 reward flow/warehouse/party，再置 claimed。
- fail 只允许从 active 进入，必须提供 typed `QuestFailureRequest` 和非空 reason id。
- terminal failed 不可重启；restartable failed 重启时清除旧失败记录并创建全新 active 状态。
- 一个 quest id 在 active、claimable、failed、rewarded 中必须至多出现一次。

## 实现级补充：Achievement 状态机

AchievementProgressState 记录 progress、unlocked、claimed/reward state。事件推进必须幂等；已解锁 achievement 不重复发奖励，除非定义允许 repeat。

## 实现级补充：属性快照

属性快照合并顺序建议固定：

1. UnitBaseAttributes。
2. identity modifiers（race/subrace/age/bloodline/faith 等）。
3. profession/rank modifiers。
4. skill passive / achievement modifiers。
5. equipment modifiers。
6. temporary status/reward modifiers。

同类 modifier 的叠加、乘法、上限由 AttributeService 拥有；调用方只请求 snapshot。

## 实现级补充：奖励队列

PendingCharacterReward 必须通过 `PartyState.BuildSaveSnapshotPlain()` 的 canonical schema 序列化。当前持久化契约是 PartyState v9、UnitProgress v2、顶层 SaveVersion 26、索引版本 5；v25及更早存档被明确拒绝，文件不删除，不提供兼容迁移。后续源码物理迁移不得隐式改变版本、类型名、字段或 payload key。奖励确认流程：

1. peek active reward。
2. UI 展示 reward choices。
3. confirm/choose 后调用 reward handler。
4. CharacterManagement 应用奖励。
5. 在内存中应用成长并从队列移除，然后提交 PartyState。
6. 提交成功后才清 active reward/modal，并继续展示后续奖励或晋升提示。

确认前必须捕获 party rollback state。如果持久化失败，命令返回 typed `PersistenceFailure`，并恢复成长、reward queue、active reward 与 Reward modal；promotion prompt 只能在提交成功后创建。对同一个 reward 重试时只应用一次成长、只移除一次队列项。

## 实现级补充：回归映射

| 行为 | 回归 |
|---|---|
| party window/schema | `run_party_management_window_regression.cs` |
| promotion prompt schema | `run_promotion_choice_window_schema_regression.cs` |
| character info identity | `run_character_info_identity_regression.cs` |
| character info fate | `run_character_info_window_fate_regression.cs` |
| 奖励保存失败回滚与幂等重试 | `run_settlement_persist_failure_rollback_regression.cs` |
| character info payload schema | `run_character_info_payload_schema_regression.cs` |
| character info modal lifecycle / reward flow handler | `run_game_runtime_reward_flow_handler_regression.cs` |
| facade reward continuation after character info close | `run_game_runtime_reward_flow_regression.cs` |
| text battle character info surface | `run_text_command_party_battle_surface_regression.cs` |
| quest direct progress | `run_world_map_low_level_defensive_regression.cs` |

## 源码级重建清单：成长/角色文件与 surface

以下清单用于弥补纯设计文档遗漏：重建时必须逐项恢复这些 owner 文件、公开/内部 typed surface 与职责边界；若实现拆文件，仍要保留等价 API 与行为。

### `scripts/systems/progression/CharacterManagementModule.cs`

- `public partial class CharacterManagementModule : RefCounted, IBattleRuntimeCharacterGateway`
- `internal sealed class LearnSkillOptionsData`
- `public LearnSkillOptionsData(bool confirmPracticeReplacement = false)`
- `private sealed class AttributeGrowthEntryData`
- `public AttributeGrowthEntryData(StringName attributeId, int amount)`
- `private sealed class AchievementProgressSummaryEntry`
- `public GDictionary ToDictionary() =>`
- `public sealed class DailyPracticeGrowthResult`
- `public GDictionary ToDictionary()`
- `public new void Dispose()`
- `public PartyState GetPartyState() => _party_state;`
- `public IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefsTyped() => _item_def_view;`
- `public bool HasItemDefCatalog() => _item_def_index.Count > 0;`
- `public void SetPartyState(PartyState party_state)`
- `internal AttributeSourceContext build_attribute_source_context(StringName member_id) =>`
- `internal PassiveSourceContext BuildPassiveSourceContext(StringName member_id) =>`
- `public GDictionary GetIdentitySummaryForMember(StringName member_id)`
- `public bool RevokeBloodline(StringName member_id)`
- `public bool RevokeAscension(StringName member_id) => RevokeAscension(member_id, true);`
- `public bool RevokeAscension(StringName member_id, bool restore_original_race)`
- `public bool AddStageAdvancementModifier(StringName member_id, StringName modifier_id)`
- `public bool RemoveStageAdvancementModifier(StringName member_id, StringName modifier_id)`
- `public PartyMemberState GetMemberState(StringName member_id) =>`
- `public void SetMemberState(PartyMemberState member_state)`
- `public Godot.Collections.Array<PendingCharacterReward> GetPendingCharacterRewards() =>`
- `public Godot.Collections.Array<QuestState> GetActiveQuestStates() =>`
- `public Godot.Collections.Array<QuestState> GetClaimableQuestStates() =>`
- `public GStringNameArray GetClaimableQuestIds() =>`
- `public GStringNameArray GetCompletedQuestIds() =>`
- `public bool AcceptQuest(StringName quest_id) => AcceptQuest(quest_id, -1, false);`
- `public bool AcceptQuest(StringName quest_id, int world_step) =>`
- `public bool AcceptQuest(StringName quest_id, int world_step, bool allow_reaccept)`
- `public bool CompleteQuest(StringName quest_id) => CompleteQuest(quest_id, -1);`
- `public bool CompleteQuest(StringName quest_id, int world_step)`
- `internal QuestClaimResultData ClaimQuestRewardTyped(StringName quest_id, int world_step)`
- `public AttributeSnapshot GetMemberAttributeSnapshot(StringName member_id)`
- `internal WeaponProjection GetMemberWeaponProjectionTyped(StringName member_id)`
- `public StringName GetMemberWeaponPhysicalDamageTag(StringName member_id)`
- `public bool LearnSkill(StringName member_id, StringName skill_id) =>`
- `public bool LearnKnowledge(StringName member_id, StringName knowledge_id) =>`
- `public IReadOnlyList<PendingProfessionChoice> GetPromotionOffers(StringName memberId)`
- `public CharacterProgressionDelta PromoteProfession(StringName member_id, StringName profession_id, PromotionCommitRequest selection)`
- `public DailyPracticeGrowthResult ApplyDailyPracticeGrowthTyped(int days_elapsed)`
- `public GStringNameArray RecordAchievementEvent(StringName member_id, StringName event_type) =>`
- `public bool UnlockAchievement(StringName member_id, StringName achievement_id) =>`
- `public CharacterProgressionDelta ApplyPendingCharacterReward(PendingCharacterReward reward)`
- `public GDictionary GetMemberAchievementSummary(StringName member_id)`
- `void IBattleRuntimeCharacterGateway.CommitBattleDeath(StringName member_id)`（显式实现，直接抛出：阵亡必须走 typed 入口）
- `public BattleDeathCommitResult CommitBattleDeathTyped(StringName member_id)`（标记阵亡并返回取下的全部装备，交给战后战利品结算）
- `public int FlushAfterBattle() => (int)Error.Ok;`
- `public ItemDefinition GetItemDef(StringName itemId) =>`
- `private sealed class PendingCharacterRewardEntryData`
- `private sealed class QuestSubmitItemPreviewData`
- `private sealed class QuestObjectiveDefData`
- `public static QuestObjectiveDefData FromVariant(Variant value)`
- `public static QuestObjectiveDefData FromDictionary(GDictionary data)`
- `private sealed class QuestRewardData`
- `public static QuestRewardData Missing() =>`
- `public static QuestRewardData FromDictionary(GDictionary questData)`
- `private sealed class QuestRewardEntryData`
- `internal GArray CloneEntries() => _entries.Duplicate(true);`
- `public static IReadOnlyList<QuestRewardEntryData> FromArray(GArray rewardEntries)`
- `public static QuestRewardEntryData FromVariant(Variant value)`
- `public static QuestRewardEntryData FromDictionary(GDictionary data)`
- `private sealed class QuestRewardPreviewData`
- `internal GArray CloneItemRewards() => _itemRewards.Duplicate(true);`
- `public List<StringName> CloneWarehouseDepositItemIds() =>`
- `internal Godot.Collections.Array<PendingCharacterReward> ClonePendingCharacterRewards() =>`
- `public GStringNameArray CloneUnsupportedRewardTypes() =>`
- `private sealed class QuestItemRewardPreviewData`
- `internal GDictionary CloneItemReward() => _itemReward.Duplicate(true);`
- `public List<StringName> CloneWarehouseDepositItemIds() =>`
- `public static QuestItemRewardPreviewData Failed(string errorCode) =>`
- `private sealed class QuestPendingCharacterRewardPreviewData`
- `public static QuestPendingCharacterRewardPreviewData Failed(string errorCode) =>`
- `private static class CharacterQuestDataReader`
- `internal static string ReadString(GDictionary data, string key)`
- `internal static bool TryReadString(GDictionary data, string key, out string result)`
- `internal static string ReadTrimmedString(GDictionary data, string key) =>`
- `internal static StringName ReadStringName(GDictionary data, string key)`
- `internal static bool TryReadInt(GDictionary data, string key, out int result)`
- `internal static GArray ReadArray(GDictionary data, string key)`
- `internal static GStringNameArray ReadStringNameArray(GDictionary data, string key)`

### `scripts/systems/progression/ProgressionService.cs`

- `public partial class ProgressionService : RefCounted`
- `public void RefreshRuntimeState()`
- `public bool LearnKnowledge(StringName knowledgeId)`
- `public bool LearnSkill(StringName skillId)`
- `public bool CanLearnSkill(StringName skillId)`
- `public bool GrantSkillMastery(StringName skillId, int amount, StringName sourceType)`
- `public bool SetSkillCore(StringName skillId, bool enabled)`
- `public int RecalculateCharacterLevel()`
- `public bool CanPromoteProfession(StringName professionId)`
- `public bool PromoteProfession(StringName professionId, GDictionary selection = null)`
- `public static int CalculateProfessionHitPointGain(int racialHitDieRoll, int professionHitDieRoll, int constitutionValue)`
- `public static int CalculateConstitutionModifier(int constitutionValue)`
- `public Godot.Collections.Array<PendingProfessionChoice> GetProfessionUpgradeCandidates()`
- `public bool IsSkillRelearnBlocked(StringName skillId)`

### `scripts/systems/progression/QuestProgressService.cs`

- `public sealed class QuestProgressService`
- `internal static StringName ToStringName(QuestProgressEventKind kind)`
- `internal static QuestProgressEventKind ToEventKind(StringName eventType)`
- `public void Dispose()`
- `public PartyState GetPartyState() => _party_state;`
- `public List<QuestState> GetActiveQuestsTyped()`
- `public List<QuestState> GetClaimableQuestsTyped()`
- `public List<QuestState> GetFailedQuestsTyped()`
- `public List<StringName> GetClaimableQuestIdsTyped()`
- `public List<StringName> GetCompletedQuestIdsTyped()`
- `public bool AcceptQuest(StringName questId, int worldStep = -1, bool allowReaccept = false)`
- `public bool CompleteQuest(StringName questId, int worldStep = -1)`
- `public bool RecordProgress(StringName questId, StringName objectiveId, int delta, int targetValue = 0, QuestProgressContext context = null)`
- `public bool FailQuest(QuestFailureRequest request)`
- `public bool MarkCompleted(StringName questId)`
- `public bool ClaimReward(StringName questId, GDictionary claimContext = null)`
- `public Godot.Collections.Array<GDictionary> GetQuestProgressEvents(StringName questId)`
- `internal static IEnumerable<QuestProgressEventData> ReadEventOptions(GArray eventOptions)`
- `private sealed class QuestActiveObjectiveMatch`
- `public QuestActiveObjectiveMatch(QuestState questState, QuestObjectiveDefData objectiveDef)`
- `internal sealed class QuestProgressEventData`
- `public static QuestProgressEventData FromVariant(Variant value)`
- `internal static QuestProgressEventData FromDictionary(GDictionary data)`
- `internal GDictionary ToDictionary() => _sourceData.Duplicate(true);`
- `internal GDictionary BuildContext()`
- `private sealed class QuestObjectiveDefData`
- `public static QuestObjectiveDefData FromVariant(Variant value)`
- `public static QuestObjectiveDefData FromDictionary(GDictionary data)`
- `private static class QuestProgressDataReader`
- `public static bool HasKey(GDictionary data, string key)`
- `public static bool TryGet(GDictionary data, string key, out Variant value)`
- `internal static StringName ReadStringName(GDictionary data, string key)`
- `internal static bool TryReadInt(GDictionary data, string key, out int result)`
- `internal static bool TryReadBool(GDictionary data, string key, out bool result)`
- `internal static bool HasDictionary(GDictionary data, string key)`
- `internal static GDictionary ReadDictionary(GDictionary data, string key)`
- `internal sealed class QuestProgressApplyResultData`
- `public bool ContainsProgressedQuest(StringName questId) =>`
- `public void AppendAcceptedQuestId(StringName questId) => AppendUnique(_acceptedQuestIds, questId);`
- `public void AppendProgressedQuestId(StringName questId) =>`
- `public void AppendClaimableQuestId(StringName questId) =>`
- `public void AppendCompletedQuestId(StringName questId) =>`
- `public GStringNameArray CloneAcceptedQuestIds() => _acceptedQuestIds.Duplicate();`
- `public GStringNameArray CloneProgressedQuestIds() => _progressedQuestIds.Duplicate();`
- `public GStringNameArray CloneClaimableQuestIds() => _claimableQuestIds.Duplicate();`
- `public GStringNameArray CloneCompletedQuestIds() => _completedQuestIds.Duplicate();`
- `public GDictionary ToDictionary()`
- `internal sealed class QuestProgressEventContextData`
- `public GDictionary ToDictionary()`

### `scripts/systems/progression/ProfessionAssignmentService.cs`

- `public sealed class ProfessionAssignmentService`
- `public bool CanAssignCoreSkillToProfession(StringName skill_id, StringName profession_id)`
- `public bool AssignCoreSkillToProfession(StringName skill_id, StringName profession_id)`
- `public bool RemoveCoreSkillFromProfession(StringName skill_id, StringName profession_id)`
- `public bool CanPromoteNonCoreToCore(StringName skill_id, StringName profession_id)`
- `public bool PromoteNonCoreToCore(StringName skill_id, StringName profession_id)`
- `public IReadOnlyList<StringName> GetProfessionCoreSkillIds(StringName profession_id)`
- `public StringName GetSkillAssignedProfession(StringName skill_id)`

### `scripts/systems/progression/PracticeGrowthService.cs`

- `public sealed class PracticeGrowthService`
- `internal static StringName ToStringName(PracticeTrackKind kind)`
- `internal static PracticeTrackKind ToTrackKind(StringName trackType)`
- `public StringName GetTrackTypeForSkill(StringName skillId)`
- `public int GetPracticeTier(StringName skillId)`
- `public static int ResolveTierValue(StringName tierName)`
- `public static StringName ResolveTierName(int tierValue)`
- `public StringName GetActivePracticeSkill(UnitProgress unitProgress, StringName trackType)`
- `public bool ApplyReplacement(StringName newSkillId, UnitProgress unitProgress)`
- `PracticeGrowthRules`、`PracticeGrowthService.Settlement` 与 `CharacterManagementModule.AdvancePracticeAndNaturalProgression` 负责定点逐步修炼；旧的“单日整数收益 × 天数”入口已移除。
- `public static string GetTrackDisplayName(StringName trackType)`
- `public static string GetTierDisplayName(int tierValue)`

### `scripts/systems/progression/AttributeGrowthService.cs`

- `public sealed class AttributeGrowthService`
- `public void Setup(UnitProgress unitProgress)`
- `public static int GetTierBudget(StringName growthTier) =>`
- `public static bool IsValidGrowthTier(StringName growthTier) =>`
- `public static bool IsValidAttributeId(StringName attributeId) =>`

### `scripts/systems/progression/CharacterProgressionDelta.cs`

- `public partial class CharacterProgressionDelta : RefCounted`
- `public void SetLeveledSkillIds(IEnumerable values)`
- `public void AddLeveledSkillId(StringName skillId)`
- `public void SetGrantedSkillIds(IEnumerable values)`
- `public void AddGrantedSkillId(StringName skillId)`
- `public void SetChangedProfessionIds(IEnumerable values)`
- `public void AddChangedProfessionId(StringName professionId)`
- `public bool HasChangedProfessionId(StringName professionId)`
- `public void SetPendingProfessionChoices(IEnumerable values)`
- `public void AddPendingProfessionChoice(PendingProfessionChoice choice)`
- `public void SetMasteryChanges(IEnumerable values)`
- `public void AddMasteryChange(CharacterMasteryChangeFact change)`
- `public void AppendMasteryChanges(IEnumerable<CharacterMasteryChangeFact> values)`
- `public void SetUnlockedAchievementIds(IEnumerable values)`
- `public void AddUnlockedAchievementId(StringName achievementId)`
- `public void AppendUnlockedAchievementIds(IEnumerable<StringName> values)`
- `public void SetKnowledgeChanges(IEnumerable values)`
- `public void AddKnowledgeChange(CharacterKnowledgeChangeFact change)`
- `public void AppendKnowledgeChanges(IEnumerable<CharacterKnowledgeChangeFact> values)`
- `public void SetAttributeChanges(IEnumerable values)`
- `public void AddAttributeChange(CharacterAttributeChangeFact change)`
- `public void AppendAttributeChanges(IEnumerable<CharacterAttributeChangeFact> values)`

### `scripts/player/progression/PartyState.cs`

- `public partial class PartyState : RefCounted`
- `public PartyMemberState GetMemberState(StringName id)`
- `public bool HasMemberState(StringName id) => GetMemberState(id) != null;`
- `public List<PartyMemberState> GetMemberStates()`
- `public bool IsMemberDead(StringName id)`
- `public StringName GetResolvedMainCharacterMemberId() =>`
- `public bool GetFateRunFlag(StringName id, bool defVal = false)`
- `public bool HasFateRunFlag(StringName id) => GetFateRunFlag(id);`
- `public void SetFateRunFlag(StringName id, bool en = true)`
- `public void ClearFateRunFlag(StringName id)`
- `public Godot.Collections.Dictionary CaptureFateRunFlags()`
- `public void ApplyFateRunFlags(Godot.Collections.Dictionary flags)`
- `public bool GetMetaFlag(StringName id, bool defVal = false)`
- `public bool HasMetaFlag(StringName id) => GetMetaFlag(id);`
- `public void SetMetaFlag(StringName id, bool en = true)`
- `public void ClearMetaFlag(StringName id)`
- `public void RemoveMemberFromRosters(StringName id)`
- `public List<QuestState> GetActiveQuestsTyped()`
- `public List<QuestState> GetClaimableQuestsTyped()`
- `public List<QuestState> GetFailedQuestsTyped()`
- `public List<StringName> GetCompletedQuestIdsTyped()`
- `public int GetGold() => Mathf.Max(gold, 0);`
- `public PartyState DuplicateState()`
- `public void SetGold(int v) => gold = Mathf.Max(v, 0);`
- `public int AddGold(int a)`
- `public bool CanAfford(int amount) => GetGold() >= Mathf.Max(amount, 0);`
- `public bool SpendGold(int amount)`
- `public void SetMemberState(PartyMemberState ms)`
- `public void RemoveMemberState(StringName id) => member_states.Remove(id);`
- `public void EnqueuePendingCharacterReward(PendingCharacterReward r)`
- `public PendingCharacterReward GetPendingCharacterReward(StringName rid)`
- `public PendingCharacterReward GetNextPendingCharacterReward() =>`
- `public bool RemovePendingCharacterReward(StringName rid)`
- `public QuestState GetActiveQuestState(StringName qid)`
- `public bool HasActiveQuest(StringName qid) => GetActiveQuestState(qid) != null;`
- `public QuestState GetClaimableQuestState(StringName qid)`
- `public bool HasClaimableQuest(StringName qid) => GetClaimableQuestState(qid) != null;`
- `public QuestState GetFailedQuestState(StringName qid)`
- `public bool HasFailedQuest(StringName qid)`
- `public QuestState GetQuestState(StringName qid)`
- `internal bool SetQuestState(StringName qid, QuestState q)`
- `internal bool SetActiveQuestState(QuestState q)`
- `internal bool SetClaimableQuestState(QuestState q)`
- `internal bool SetFailedQuestState(QuestState q)`
- `public List<StringName> GetActiveQuestIdsTyped()`
- `public List<StringName> GetClaimableQuestIdsTyped()`
- `public List<StringName> GetFailedQuestIdsTyped()`
- `public bool HasCompletedQuest(StringName qid)`
- `public bool MarkQuestClaimable(StringName qid, int ws = -1)`
- `public bool MarkQuestCompleted(StringName qid, int ws = -1) => MarkQuestClaimable(qid, ws);`
- `public bool MarkQuestRewardClaimed(StringName qid, int ws = -1)`
- `public int GetWorldRenown()`
- `public int SetWorldRenown(int value)`
- `public int AddWorldRenown(int delta)`
- `public int GetCountryReputation(StringName countryId)`
- `public int SetCountryReputation(StringName countryId, int value)`
- `public int AddCountryReputation(StringName countryId, int delta)`
- `public Godot.Collections.Dictionary ToDictionary()`
- `public static PartyState FromDictionary(Godot.Collections.Dictionary data)`

`PartyState` 的 quest query 均由内部 `QuestJournalState` 返回 detached clone；内部 set/restart/progress/fail API 只供 progression 编排和严格反序列化使用，不能把外借 `QuestState` 当作 canonical 引用继续修改。

### `scripts/player/progression/QuestJournalState.cs`

- active、claimable、failed、rewarded 四个集合的唯一 mutation owner
- `SetState(...)` 与全部状态迁移同步维护集合互斥
- accept/restart/progress/complete/reward/fail 只在合法来源状态上成功
- query 返回排序后的 id 或 detached `QuestState`

### `scripts/player/progression/PartyMemberState.cs`

- `public partial class PartyMemberState`
- `public PartyMemberState()`
- `public PartyMemberState DuplicateState()`
- `public void SetCurrentHp(int hp)`
- `public void SetVitals(int hp, int mp, int aura)`
- `public void MarkDead()`
- `public void ReviveWithVitals(int hp, int mp, int aura)`
- `public int GetHiddenLuckAtBirth()`
- `public int GetFaithLuckBonus()`
- `public int GetEffectiveLuck()`
- `public int GetCombatLuckScore()`
- `public int GetDropLuck()`
- `public Godot.Collections.Dictionary ToDictionary()`
- `public static PartyMemberState FromDictionary(Godot.Collections.Dictionary data)`

### `scripts/player/progression/UnitProgress.cs`

- `public partial class UnitProgress : RefCounted`
- `public void SetSkillProgress(UnitSkillProgress sp)`
- `public UnitSkillProgress GetSkillProgress(StringName sid) =>`
- `public void RemoveSkillProgress(StringName sid)`
- `public void SetProfessionProgress(UnitProfessionProgress pp)`
- `public UnitProfessionProgress GetProfessionProgress(StringName pid) =>`
- `public void RemoveProfessionProgress(StringName pid)`
- `public void SetAchievementProgressState(AchievementProgressState aps)`
- `public AchievementProgressState GetAchievementProgressState(StringName aid) =>`
- `public bool HasKnowledge(StringName kid) => kid != "" && HasStringName(_knownKnowledgeIds, kid);`
- `public bool LearnKnowledge(StringName kid)`
- `public void SyncActiveCoreSkillIds()`
- `public bool IsSkillRelearnBlocked(StringName sid) =>`
- `public void BlockSkillRelearn(StringName sid)`
- `internal List<StringName> GetMergedSourceSkillIdsTyped(StringName sid)`
- `internal List<StringName> GetMergedSourceSkillIdsRecursiveTyped(StringName sid)`
- `public void SyncDefaultCombatResourceUnlocks()`
- `public bool HasCombatResourceUnlocked(StringName rid) =>`
- `public bool UnlockCombatResource(StringName rid)`
- `public void SetKnownKnowledgeIds(IEnumerable values) => SetUniqueStringNames(_knownKnowledgeIds, values);`
- `public void SetActiveCoreSkillIds(IEnumerable values) =>`
- `public void SetAttributeGrowthProgress(IEnumerable<KeyValuePair<StringName, int>> values)`
- `public bool TryGetAttributeGrowthProgressAmount(StringName attributeId, out int amount)`
- `public void SetAttributeGrowthProgressAmount(StringName attributeId, int amount)`
- `public void SetPendingProfessionChoices(System.Collections.IEnumerable values)`
- `public void AddPendingProfessionChoice(PendingProfessionChoice choice)`
- `public void SetBlockedRelearnSkillIds(IEnumerable values) =>`
- `public void SetUnlockedCombatResourceIds(IEnumerable values) =>`
- `public bool HasLockedLevelTriggerSkillId(StringName skillId) =>`
- `public void SetLockedLevelTriggerSkillIds(IEnumerable values) =>`
- `public void AddLockedLevelTriggerSkillId(StringName skillId) =>`
- `public void RemoveLockedLevelTriggerSkillId(StringName skillId) =>`
- `public UnitProgress DuplicateState()`
- `public Godot.Collections.Dictionary ToDictionary()`
- `public static UnitProgress FromDictionary(Godot.Collections.Dictionary data)`
- `internal List<StringName> GetSortedSkillIdsTyped()`
- `internal List<StringName> GetSortedProfessionIdsTyped()`

### `scripts/player/progression/QuestState.cs`

- `public partial class QuestState : RefCounted`
- `public bool IsActive() => status_id == StatusActive;`
- `public bool IsCompleted() => status_id == StatusCompleted || status_id == StatusRewarded;`
- `public bool IsTerminal() => status_id == StatusRewarded || status_id == StatusFailed;`
- `internal static StringName ToStringName(QuestStatusKind kind)`
- `internal static QuestStatusKind ToStatusKind(StringName statusId)`
- `public int GetObjectiveProgress(StringName objectiveId)`
- `public int RecordObjectiveProgress(StringName objectiveId, int delta)`
- `public bool IsObjectiveComplete(StringName objectiveId, int targetValue = 0)`
- `public bool IsObjectiveComplete(StringName objectiveId)`
- `public bool HasCompletedAllObjectives(QuestDefinition questDef)`
- `public void MarkAccepted(int worldStep = -1)`
- `public void MarkCompleted(int worldStep = -1)`
- `public void MarkRewardClaimed(int worldStep = -1)`
- `internal bool MarkFailed(int worldStep, StringName reasonId, QuestProgressContext context = null)`
- `public QuestState DuplicateState()`
- `public Godot.Collections.Dictionary ToDictionary()`
- `public static QuestState FromDictionary(Godot.Collections.Dictionary payload)`

### `scripts/player/progression/PendingProfessionChoice.cs`

- `public partial class PendingProfessionChoice : RefCounted`
- `public void SetTriggerSkillIds(IEnumerable values) => SetUniqueStringNames(_triggerSkillIds, values);`
- `public void AddTriggerSkillId(StringName skillId) => AddUniqueStringName(_triggerSkillIds, skillId);`
- `public void SetCandidateProfessionIds(IEnumerable values) =>`
- `public void AddCandidateProfessionId(StringName professionId) =>`
- `public void SetQualifierSkillPoolIds(IEnumerable values) =>`
- `public void AddQualifierSkillPoolId(StringName skillId) =>`
- `public void SetAssignableSkillCandidateIds(IEnumerable values) =>`
- `public void AddAssignableSkillCandidateId(StringName skillId) =>`
- `public void SetTargetRank(StringName professionId, int targetRank)`
- `public bool TryGetTargetRank(StringName professionId, out int targetRank)`
- `public PendingProfessionChoice DuplicateState()`
- `public GDictionary ToDictionary() =>`
- `public static PendingProfessionChoice FromDictionary(GDictionary data)`
