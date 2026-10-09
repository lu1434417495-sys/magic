# 战斗文件分析：规则、地形、命运与遭遇内容

日期：2026-09-19。工作区：`E:\game\magic`；HEAD：`9d71a0f425e82c4412c7f36b046e555c29a47c9e`。这是当前共享脏工作区分析，不是 HEAD diff 审查。读取范围含已跟踪修改及尚未跟踪的 `BattleFacingRules.cs`、`BattleRearAttackRules.cs`。未改运行时代码、未运行 build/test。配套 JSON 记录逐文件 SHA-256 供共享工作区漂移核验；hash 为报告落盘时读取的字节快照。

## Findings

### [P2] detached 棋盘漏复制临时边，强风预览可穿过正式执行会阻挡的墙

- 定位：`scripts/systems/battle/rules/BattleDetachedPreviewState.cs:48`（至 63 的 cell/unit 复制段）。
- 触发：棋盘上已有虚空斧能力创建的临时墙，强风预期推动目标跨过此边。正式配置 `data/configs/json/equipment_abilities/equipment_abilities.json:10513` 的 `apply_edge_feature` 声明 wall、blocks_move/blocks_occupancy=true、持续 80 TU。临时边由 `BattleEquipmentAreaActionResolver.cs:325` 写入 `BattleState` 独立的 TemporaryEdgeFeatures 集合；不是 surface cell 的字段。
- 因果链：`Create` 只复制地格/单位/时间轴/环境；`BattleWindPushRules.cs:130` 在 detached `previewState` 上调用 `CanTraverse`；`BattleEdgeService.cs:38` 构边时才通过 `ApplyTemporaryEdgeFeatures` 叠加独立临时边。clone 缺失该集合，于是临时墙消失。WindPush 在第 137 行向 live state 查询的是 layered barrier，无法补偿 temporary edge。
- 正式对照：`BattleGroundRelocationService.cs:580` → `BattleSpecialSkillResolver.ApplyForcedMoveEffect` → `BattleSpecialSkillResolver.cs:1099` 使用 live state 的 `CanTraverse`；正式移动会在墙前停下。
- 影响：canonical preview 和消费该结果的 AI 会高估推动距离/有效目标；玩家预览显示可推动，实际可能为零步而仍消耗施法成本。
- 建议：在 detached 创建入口复制生成 traversal 所需的临时边事实并重建派生缓存；添加带临时墙的强风 canonical preview/执行一致性用例，同时断言 preview 不改 live state。可以复用已有 `BattleChargeResolver.cs:940` 的临时边复制做法。
- 证据等级：当前源码调用链已闭合；本轮未执行运行时复现。`run_battle_edge_face_service_regression.cs` 已包含临时墙通行基础断言，但 `run_mage_gust_of_wind_regression.cs` 未覆盖此组合。

## 当前职责边界与关键链

1. **技能与攻击规则**：`BattleSkillResolutionRules` 决定有效等级、unit/ground 路由、变体和效果；`BattleSkillTargetPlanRules` 按 effect-local 阵营与目标条件组装目标；`BattleAttackCheckPolicyService` 汇总地形、状态和装备修正；`BattleHitResolver` 加上 AC/面对/幸运规则并生成真实命中或概率预览。`BattleFacingRules` 用 footprint 中心划分前/侧/后，侧面 AC −1、背面 AC −2，不以攻击者朝向限制合法目标。
2. **伤害与效果**：`ResolveAttackEffects` 先获取真实命中元数据，再进入 `ResolveEffectsDefinitionCore`；`DamageOutcome` 计算骰池和抗性/固定减伤，`SaveBranch` 先按豁免取整数半伤/归零，再应用 Double 易伤；`DamageApplicationProjection` 算护盾与 HP 事实，`ApplyDamageToTargetResult` 才执行写入、保护和装备反应。preview 在 detached working set 上复用核心算法，并维护概率 continuation branches。不要把 RangeService 的骰子区间等同于完整最终伤害。
3. **规则对运行时的副作用边界**：装备读取通过 `IBattleEquipmentAttackCheckQuery` / `IBattleEquipmentDamageQuery`；反应写入通过 `IBattleEquipmentCombatReactionSink`；伤害前 hook、致死 arbiter、熟练度 sink 分开。rules 目录并非全是纯函数：`DamageResolver`、`EquipmentAbilityUsageRuntime`、`PositionSwapRules.Commit` 会提交状态。
4. **棋盘**：`BattleGridService` 拥有 footprint 放置/移动与地形高度写入口，变更时同步列、推进 movement geometry revision 并标记边 dirty；`BattleEdgeService` 从列与临时边构派生边；`BattleTerrainTopologyService` 只返回水域重分类变化，提交在调用端。`BattleVirtualBoardOverlay` 仅替换占位，不能当完整世界副本。
5. **地形效果**：`BattleTerrainEffectSystem` 经 `IBattleTerrainEffectRuntime` 获取 state/grid/damage 和日志/熟练度出口；field instance 负责跨格去重，触发次数在 field 级统一消耗。正式强制位移每格会调用接触伤害与拦停规则；preview 必须显式说明是否覆盖这些后果。
6. **生成与内容**：strict JSON parser → import validator → definition projector → registry 跨 roster/template 校验 → immutable `BattleEncounterDefinition`；definition 含九类目标和世界结算策略，目标进度不是这里的 owner。`BattleTerrainGenerator` 输出 `BattleTerrainLayout`，后者通过一次性 `TakeCells` 交出 cell graph，避免 layout 与 BattleState 双重释放。
7. **命运**：`FateAttackFormula` / `BattleFateAttackRules` 拥有骰规则；`BattleFateEventBus` 同步发布真实事件；`FateRuntimeModule` 保证 Guidance 在 Fortune mark 写入前读事件并统一解绑。`MisfortuneService` 持有每战原因/使用次数，calamity 数量借用独立 store；`FortuneService`、Guidance、LowLuck 通过角色 gateway 修改持久 flags/奖励，不能作为无副作用 preview 入口。

## 结构性观察与未验证项

- `rules` 91 文件 33,263 行，`terrain` 11 文件 8,478 行，`fate` 14 文件 3,833 行，`content` 5 文件 1,374 行，`objectives` 1 文件 539 行，`_interop` 1 文件 1,081 行。合计 123 文件、48,568 行。
- `BattleDamageResolver` 虽已拆 partial，状态与私有方法仍跨 12 个文件共享；物理分文件不等于职责解耦。main 3,067 行、Preview 1,550 行、DtoHelpers 1,313 行仍是修改高风险面。`BattleGridService` 2,928 行将寻路、面积、跳跃/闪现、占位与地形提交放在同一个类；后续应按稳定规则接口拆分，而非再按代码行数拆文件。
- `BattleHitResolver` 1,979 行和 `BattleAttackCheckPolicyService` 1,303 行各自存在基础/连击/Fate preview 入口；实际调用者必须先过 policy 才能带入地形与装备修正。本轮未穷举每个调用者的 bypass 可能。
- 强风 preview 的推演没有调用真实地形接触/拦停逻辑，而执行会受 tripwire、接触伤害死亡等影响。现有结果表述为失败豁免时可移动，却只计算几何路径；这是需专门验证并明确产品语义的剩余风险，本报告不将其升级为第二条已证实 finding。
- `BattleTerrainEffectState` 保持 CLR residual 参数字典，`BattleReportFormatter` 等边界仍有 Godot Dictionary；它们不等同于全面 typed 完成，也不能仅因存在 Dictionary 就判定运行时错误。
- 命运类与装备使用次数涉及 battle-local 与持久角色/装备两个生命周期；本轮核对装配、解绑和关键提交入口，未模拟保存失败回滚、重入事件和战斗中途退出。
- 读取策略：所有文件读取声明、入口/方法结构及被引用 owner；关键文件进一步复核具体分支和上下游调用。下表的“结构分析”不是逐行审查；“关键链复核”也不意味着穷尽该文件所有分支。未运行测试，不给本轮 PASS 或覆盖率声明。执行了本分片 `git diff --check`（无 whitespace error，仅 CRLF→LF 提示）及行首合并标记扫描（无命中）。

## 文件清单

路径相对 `scripts/systems/battle/`。每行列出当前行数、职责、主要依赖/观察和实际阅读深度。


### rules

| 文件 | 行数 | 职责 | 主要边界/观察 | 深度 |
|---|---:|---|---|---|
| [BattleAirbornePullRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleAirbornePullRules.cs) | 431 | 拉拽空中单位的资格与合法落点计划 | BuildPlan/CollectLegalDestinations 同时支持 state/read-view；依赖 Grid、屏障和强制位移免疫。 | 结构分析 |
| [BattleApproachAttackRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleApproachAttackRules.cs) | 429 | 接近攻击的行进与攻击就绪计划 | BuildPlan 检查推进距离、停点和高度；位置计划与真正移动提交分开。 | 结构分析 |
| [BattleAreaDirectionRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleAreaDirectionRules.cs) | 23 | 范围技能方向转换 | 读取 CombatAreaDirectionMode；垂线方向与普通目标方向在单一入口转换。 | 结构分析 |
| [BattleAttackCheckPolicyService.cs](E:/game/magic/scripts/systems/battle/rules/BattleAttackCheckPolicyService.cs) | 1303 | 攻击检定上下文、地形/状态/装备修正归并 | BuildAttackCheck→HitResolver；依赖 IBattleEquipmentAttackCheckQuery，分组堆叠与优劣势影响预览/执行。 | 关键链复核 |
| [BattleAttackDeliveryRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleAttackDeliveryRules.cs) | 36 | 按效果和武器判断攻击投送类型 | IncludesWeaponDamage 使用正式 effect 可执行规则；提供近战/远程来源事实给反应链。 | 结构分析 |
| [BattleBarrierBoundaryRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleBarrierBoundaryRules.cs) | 125 | 单位 footprint 穿越活动屏障边界判断 | 读取 BattleBarrierStore 当前层；返回几何门禁，不消费屏障层。 | 结构分析 |
| [BattleBarrierGeometryService.cs](E:/game/magic/scripts/systems/battle/rules/BattleBarrierGeometryService.cs) | 125 | 屏障覆盖、线段与 footprint 转移的纯几何 | 只算进入/离开/穿越；实际阻挡和层结算由 runtime owner 完成。 | 结构分析 |
| [BattleChainDamagePreparationRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleChainDamagePreparationRules.cs) | 93 | 连锁伤害效果准备和目标分派 | 把 ChainDamageRules 计划及单目标效果冻结到 prepared plan，供预览与执行消费。 | 结构分析 |
| [BattleChainDamageRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleChainDamageRules.cs) | 221 | 按跳数、距离、阵营选择连锁目标 | 读取 BattleStateReadView；确定性候选排序，避免枚举顺序改变弹跳结果。 | 结构分析 |
| [BattleCognitionRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleCognitionRules.cs) | 75 | 基础认知与状态/装备认知上限归并 | 取最低有效认知；不从 INT 或敌人类别反推，供目标门禁和挑衅使用。 | 结构分析 |
| [BattleCombatEffectTargetRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleCombatEffectTargetRules.cs) | 231 | 效果目标排序/上限与治疗量计算 | state 与 read-view 重载并存；血量排序、缺失血量和百分比下限属于同一规则面。 | 结构分析 |
| [BattleCounterattackRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleCounterattackRules.cs) | 171 | 反击触发映射与参与者资格 | 消费 typed attack fact/readiness；不直接入队或发动攻击，副作用在 runtime。 | 结构分析 |
| [BattleDamageBonusConditionRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleDamageBonusConditionRules.cs) | 91 | 效果配置的额外伤害条件判定 | 消费 typed 条件；背袭条件复用 FacingRules，依赖当前目标状态和属性。 | 结构分析 |
| [BattleDamagePreviewProjection.cs](E:/game/magic/scripts/systems/battle/rules/BattleDamagePreviewProjection.cs) | 338 | 伤害预览到 Godot collection 的边界投影 | 通过 GodotProjectionLease 拥有嵌套容器；preview 计算本身保持 typed。 | 结构分析 |
| [BattleDamagePreviewRangeProjection.cs](E:/game/magic/scripts/systems/battle/rules/BattleDamagePreviewRangeProjection.cs) | 105 | 伤害骰区间预览的 Godot 边界投影 | 仅格式/容器投影，不重算伤害或读取 live 状态。 | 结构分析 |
| [BattleDamagePreviewRangeService.cs](E:/game/magic/scripts/systems/battle/rules/BattleDamagePreviewRangeService.cs) | 269 | 技能与武器基础伤害区间估算 | BuildSkillDamagePreview 消费效果和武器骰；不是完整减伤/死亡拦截后的最终伤害。 | 结构分析 |
| [BattleDamagePreviewResult.cs](E:/game/magic/scripts/systems/battle/rules/BattleDamagePreviewResult.cs) | 780 | 预览 working set、概率分支、结果 DTO | CreateDetached/continuation branch 持有副本；分支签名用于合并，不能替代完整状态 codec。 | 结构分析 |
| [BattleDamageResolver.cs](E:/game/magic/scripts/systems/battle/rules/BattleDamageResolver.cs) | 3067 | 命中后效果循环、伤害应用、死亡与反应主编排 | ResolveAttackEffects→ResolveEffectsDefinitionCore→ApplyDamageToTargetResult；通过 ports 调装备、致死拦截和副作用。 | 关键链复核 |
| [BattleDamageResolver.DamageOutcome.cs](E:/game/magic/scripts/systems/battle/rules/BattleDamageResolver.DamageOutcome.cs) | 924 | 武器/技能/额外伤害的投骰及减伤结果 | DamageOutcomeResult 先计算 pre-save 结果；多种额外伤害段共用减伤口径。 | 关键链复核 |
| [BattleDamageResolver.Dice.cs](E:/game/magic/scripts/systems/battle/rules/BattleDamageResolver.Dice.cs) | 543 | 骰池、武器加值和装备伤害骰模式 | 正式随机与 min/avg/max preview 模式在该 partial 收敛，额外骰保持伤害标签。 | 结构分析 |
| [BattleDamageResolver.DtoHelpers.cs](E:/game/magic/scripts/systems/battle/rules/BattleDamageResolver.DtoHelpers.cs) | 1313 | 效果参数读取、状态/护盾与伤害结果辅助构造 | 包含耐久候选与运行时状态构造；命名虽为 helpers，仍含业务分支，改动须跨 partial 阅读。 | 结构分析 |
| [BattleDamageResolver.Effects.cs](E:/game/magic/scripts/systems/battle/rules/BattleDamageResolver.Effects.cs) | 1088 | 非标准伤害效果及处决/耐久效果辅助 | 处理 status、heal、execute 等效果结果；部分耐久逻辑已经委托独立 resolver。 | 结构分析 |
| [BattleDamageResolver.Events.cs](E:/game/magic/scripts/systems/battle/rules/BattleDamageResolver.Events.cs) | 403 | 攻击/施法事件、战报与 Fate payload | 命运事件从真实 resolution 元数据产生；报告投影属于边界，不能驱动伤害真相。 | 结构分析 |
| [BattleDamageResolver.Helpers.cs](E:/game/magic/scripts/systems/battle/rules/BattleDamageResolver.Helpers.cs) | 348 | 类型化和残余 payload 参数读取辅助 | 少数 Godot/CLR 参数桥仍存在；只在明确边界转换，不应新增动态业务状态。 | 结构分析 |
| [BattleDamageResolver.Mitigation.cs](E:/game/magic/scripts/systems/battle/rules/BattleDamageResolver.Mitigation.cs) | 719 | 抗性层级、固定减伤与来源归因 | 读取状态、属性及 IBattleEquipmentDamageQuery；固定减伤与 double 易伤的阶段必须保持一致。 | 结构分析 |
| [BattleDamageResolver.Preview.cs](E:/game/magic/scripts/systems/battle/rules/BattleDamageResolver.Preview.cs) | 1550 | detached 状态上的伤害、豁免和死亡拦截分支估算 | ResolveDamagePreviewCore 重用 DamageOutcome 与应用投影；概率 continuation 支持串行效果。 | 关键链复核 |
| [BattleDamageResolver.RangedWeaponReactions.cs](E:/game/magic/scripts/systems/battle/rules/BattleDamageResolver.RangedWeaponReactions.cs) | 80 | 远程武器攻击快照及专用反应出口 | 捕获攻击前 weapon snapshot，通过 IBattleRangedWeaponAttackReactionSink 提交结果。 | 结构分析 |
| [BattleDamageResolver.SaveBranch.cs](E:/game/magic/scripts/systems/battle/rules/BattleDamageResolver.SaveBranch.cs) | 270 | 豁免成功/失败伤害与豁免后易伤 | 先整数半伤/免疫，再应用 Double；事件保存 pre-save 与 save-adjusted 数值。 | 关键链复核 |
| [BattleDamageResolver.StatusTickAdvance.cs](E:/game/magic/scripts/systems/battle/rules/BattleDamageResolver.StatusTickAdvance.cs) | 134 | 来源状态提前结算的执行与 preview | BuildStatusTickAdvancePlanTyped/PreviewStatusTickAdvanceOnWorkingSetTyped 复用 tick 计划和伤害链。 | 结构分析 |
| [BattleDamageResultSummary.cs](E:/game/magic/scripts/systems/battle/rules/BattleDamageResultSummary.cs) | 21 | 战报伤害摘要的 typed 容器 | 仅承载结果汇总值，不拥有单位状态或随机过程。 | 结构分析 |
| [BattleDamageResultSummaryProjection.cs](E:/game/magic/scripts/systems/battle/rules/BattleDamageResultSummaryProjection.cs) | 45 | 伤害摘要向战报 Dictionary 转换 | 旧报告边界的小投影；不能把投影字典回用为规则输入。 | 结构分析 |
| [BattleDeathResolutionRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleDeathResolutionRules.cs) | 56 | 死亡来源优先级与保护能否拦截 | 通用 fatal 与不同 execute 来源有明确优先级；不亲自改 HP。 | 结构分析 |
| [BattleDetachedPreviewState.cs](E:/game/magic/scripts/systems/battle/rules/BattleDetachedPreviewState.cs) | 77 | 供伤害与强风预览使用的隔离状态创建 | 复制单位/地格/时间轴；遗漏独立临时边，见 P2 finding。 | 关键链复核 |
| [BattleDirectionalPiercingRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleDirectionalPiercingRules.cs) | 275 | 定向穿透目标计划、递增体力和衰减 | 构造 skipped-target 原因、伤害百分比及期望衰减；真正连发仍由 runtime 提交。 | 结构分析 |
| [BattleEffectCategoryResolver.cs](E:/game/magic/scripts/systems/battle/rules/BattleEffectCategoryResolver.cs) | 104 | 效果/投射物/技能类别归并 | 类别来自定义而不是技能 id；供通用事件和反应筛选。 | 结构分析 |
| [BattleEffectTargetRequirementRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleEffectTargetRequirementRules.cs) | 69 | 效果级生物类型/认知/死者目标门禁 | IsSatisfied 两种读取入口共享语义，preview/execution/AI 应一致消费。 | 结构分析 |
| [BattleEnemyDefaultSkillRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleEnemyDefaultSkillRules.cs) | 59 | 敌人缺省主动技能选择 | 过滤 active、单位目标及敌对效果；属于装配规则，不能替代 authored AI action。 | 结构分析 |
| [BattleEquipmentAbilityProjectionService.cs](E:/game/magic/scripts/systems/battle/rules/BattleEquipmentAbilityProjectionService.cs) | 482 | 装备/trait 定义投影为战斗能力来源 | 生成 source/binding facts 与生物类型标签；借用内容定义，写 battle-local projection。 | 结构分析 |
| [BattleEquipmentDurabilityResolver.cs](E:/game/magic/scripts/systems/battle/rules/BattleEquipmentDurabilityResolver.cs) | 760 | 耐久伤害候选、豁免、预览与正式提交 | BuildPreview 不随机选装备；Apply/Select 路径负责真实选择、摧毁与 typed 事件。 | 结构分析 |
| [BattleEquipmentRequirementRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleEquipmentRequirementRules.cs) | 120 | 盾牌和装备标签要求 | 读取 battle equipment state 与 item definition；保持角色投影和实际装备槽一致。 | 结构分析 |
| [BattleExecutionRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleExecutionRules.cs) | 247 | 斩杀阈值与灵魂破碎计划 | 等级/属性/目标阶级算 threshold；返回 plan，死亡保护由 DamageResolver 裁决。 | 结构分析 |
| [BattleFacingRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleFacingRules.cs) | 88 | 占地中心的前侧后划分与防御朝向选择 | 对角边界算侧面，侧/后 AC 惩罚 1/2；不限制攻击者选目标方向。 | 关键链复核 |
| [BattleFatalInterceptContracts.cs](E:/game/magic/scripts/systems/battle/rules/BattleFatalInterceptContracts.cs) | 114 | 致死拦截上下文、正式/预览结果和 arbiter port | 允许 detached 分支继续后续效果；概率与 guaranteed intercept 是不同事实。 | 结构分析 |
| [BattleGroundEffectClipRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleGroundEffectClipRules.cs) | 52 | 地面范围裁切 context 与无裁切结果 | 把 coord 集合交屏障 owner；不直接施放地形效果。 | 结构分析 |
| [BattleHitResolver.cs](E:/game/magic/scripts/systems/battle/rules/BattleHitResolver.cs) | 1979 | 基础 AC/d20、优劣势、幸运暴击与命中概率 | BuildSkillDefinitionAttackCheck 应用面对惩罚；FateAware preview 与 ResolveAttackMetadata 共用阈值规则。 | 关键链复核 |
| [BattleIncomingAttackDisadvantageRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleIncomingAttackDisadvantageRules.cs) | 25 | 来袭攻击劣势的有效状态选择 | 对强制命中/既有劣势等场景做贡献判定，避免无贡献状态领取熟练度。 | 结构分析 |
| [BattleLineThroughAttackRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleLineThroughAttackRules.cs) | 305 | 贯穿攻击路径、目标和落点计划 | 检查行进路径及 CanCommitLanding；计划合法不代表后续提交时仍合法。 | 结构分析 |
| [BattlePositionSwapRules.cs](E:/game/magic/scripts/systems/battle/rules/BattlePositionSwapRules.cs) | 213 | 位置交换资格、双 footprint 校验与提交 | BuildPlan 与 Commit 分离；提交必须同时维护两个单位占位和几何 revision。 | 结构分析 |
| [BattleRangeService.cs](E:/game/magic/scripts/systems/battle/rules/BattleRangeService.cs) | 975 | 武器资格、技能射程、威胁范围和位移范围规则 | 大量 state/read-view 重载，读取有效等级 combat definition；改射程须区分攻击和 threat distance。 | 结构分析 |
| [BattleRearAttackRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleRearAttackRules.cs) | 186 | 背面切入的有限走廊与最佳落点计划 | 忽略中间单位但检查地形/临时墙/屏障；ProjectSource 在落点副本上重算命中与伤害。 | 关键链复核 |
| [BattleRepeatAttackEffectRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleRepeatAttackEffectRules.cs) | 116 | 连击阶段的基础效果和伤害倍率投影 | 生成每阶段效果列表；停止条件/资源提交由运行时循环负责。 | 结构分析 |
| [BattleReportFormatter.cs](E:/game/magic/scripts/systems/battle/rules/BattleReportFormatter.cs) | 1039 | 攻击、技能、反击和伤害说明文本 | 1039 行且混有 Dictionary 读取；是呈现边界而不是伤害 owner。 | 结构分析 |
| [BattleRuntimeEffectDefinitions.cs](E:/game/magic/scripts/systems/battle/rules/BattleRuntimeEffectDefinitions.cs) | 422 | 由规则创建通用运行时效果定义 | Status/StaticSave/Damage/Heal 等工厂，保证临时效果进入同一执行链。 | 结构分析 |
| [BattleSaveResolver.cs](E:/game/magic/scripts/systems/battle/rules/BattleSaveResolver.cs) | 862 | 豁免 DC、免疫、优势/劣势、等级及概率 | ResolveSaveResult 与 EstimateSaveSuccessProbabilityResult 分别真实掷骰和穷举概率。 | 结构分析 |
| [BattleSaveResultProjection.cs](E:/game/magic/scripts/systems/battle/rules/BattleSaveResultProjection.cs) | 67 | typed 豁免结果/来源转换 | 只投影 save 与概率，不发起新豁免。 | 结构分析 |
| [BattleSequentialLineHitRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleSequentialLineHitRules.cs) | 283 | 按线逐格选择命中单位的只读计划 | 使用 Grid、阵营和技能定义；顺序及去重影响逐段消耗。 | 结构分析 |
| [BattleShieldPreviewRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleShieldPreviewRules.cs) | 282 | 护盾骰范围、属性修正、家族与净增量 | BuildPreview 与正式 shield service 共享基础值；净增益必须相对现有护盾估算。 | 结构分析 |
| [BattleSkillCreatureTypeTargetRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleSkillCreatureTypeTargetRules.cs) | 42 | 技能级目标生物类型门禁 | 区别于 effect-local RequirementRules；读取单位已投影标签。 | 结构分析 |
| [BattleSkillResolutionPolicyProjection.cs](E:/game/magic/scripts/systems/battle/rules/BattleSkillResolutionPolicyProjection.cs) | 42 | 技能结算策略的 Godot 投影 | typed policy 在外层展示/兼容测试边界转换。 | 结构分析 |
| [BattleSkillResolutionRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleSkillResolutionRules.cs) | 1271 | 有效技能等级、变体、目标路由与效果拆分 | Unit/Ground、Fate/force-hit 策略集中；含 scoped level 状态，调用必须成对释放。 | 结构分析 |
| [BattleSkillTargetPlanRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleSkillTargetPlanRules.cs) | 382 | 效果目标分组、关联效果与方向格式 | 复用 TargetTeam/EffectTarget/CombatEffectTarget 规则，避免只按 skill profile 的阵营过滤。 | 结构分析 |
| [BattleSkillWeaponRequirementRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleSkillWeaponRequirementRules.cs) | 119 | 施法武器前置条件与阻断原因 | 从 typed combat/装备要求返回枚举门禁，UI/AI 不应自己复制判断。 | 结构分析 |
| [BattleSourceRetreatRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleSourceRetreatRules.cs) | 241 | 攻击后来源后撤方向与实际路径计划 | cardinal selection、远离目标约束及逐边检查；被阻挡时返回实际可后撤路径。 | 结构分析 |
| [BattleStaminaRecoveryRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleStaminaRecoveryRules.cs) | 75 | TU 恢复 tick、恢复进度和体力上限 | 读取 resting/属性事实；timeline 才拥有实际推进和提交。 | 结构分析 |
| [BattleStatusDurationRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleStatusDurationRules.cs) | 146 | 状态/护盾随 TU 到期与恢复 hook | 先推进旧护盾再处理到期反应；live 体型恢复经 hooks，detached 投影可直接恢复。 | 关键链复核 |
| [BattleStatusModifierRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleStatusModifierRules.cs) | 171 | 治疗/护盾增益倍率 | 按目标状态汇总 multiplier；与伤害抗性不是同一语义。 | 结构分析 |
| [BattleStatusPayloadProjector.cs](E:/game/magic/scripts/systems/battle/rules/BattleStatusPayloadProjector.cs) | 51 | 将配置的状态参数写入状态实例 | 集中 typed 字段投影，避免各效果分支只复制部分参数。 | 结构分析 |
| [BattleStatusSemanticTable.cs](E:/game/magic/scripts/systems/battle/rules/BattleStatusSemanticTable.cs) | 1065 | 状态有害性、叠加、解除、认知与 tick 语义表 | 1065 行主语义 owner；来源贡献合并和 duration/tick 推进对多技能共享状态很敏感。 | 结构分析 |
| [BattleStatusTickAdvanceRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleStatusTickAdvanceRules.cs) | 92 | 筛选未来来源 tick 并消费其时间点 | MaxTicks/MaxSources 有界；先推进 NextTickAtTu 再伤害以避免反应重入重复消费。 | 关键链复核 |
| [BattleTargetTeamRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleTargetTeamRules.cs) | 165 | 效果默认/显式阵营过滤与盟友敌人判定 | 包含 state/read-view 入口；effect filter 优先于 skill profile 默认值。 | 结构分析 |
| [BattleTemporalStatusService.cs](E:/game/magic/scripts/systems/battle/rules/BattleTemporalStatusService.cs) | 331 | 静滞/缓速进度、解除和余韵 | action/cast progress 使用各自 remainder；强制位移和施法门禁也读取此服务。 | 结构分析 |
| [BattleVaultBehindTargetRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleVaultBehindTargetRules.cs) | 119 | 越肩到目标背后落点的可执行计划 | 区分占位、体型、地形和屏障边；runtime 只消费成功计划。 | 结构分析 |
| [BattleWeaponTrainingRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleWeaponTrainingRules.cs) | 44 | 当前武器映射训练技能 | 这里是训练内容键映射边界，依据 WeaponProfileKind 而非运行时战斗技能特判。 | 结构分析 |
| [BattleWeightedStatusOutcomeRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleWeightedStatusOutcomeRules.cs) | 127 | 加权状态抽取与 basis-point 分配 | 执行一次 roll；preview 以条件概率乘正式豁免失败率。 | 结构分析 |
| [BattleWindPushRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleWindPushRules.cs) | 261 | 强风推动目标顺序与落点 preview | 通过 detached 占位逐格推演；遗漏临时边，且不模拟地形接触提前结束，后者列残余风险。 | 关键链复核 |
| [BattleWindupRules.cs](E:/game/magic/scripts/systems/battle/rules/BattleWindupRules.cs) | 167 | 蓄力档位上限、费用报价及武器骰倍率 | 以 typed windup profile/力量修正计算；只提供 quote，不直接扣资源。 | 结构分析 |
| [DamageApplicationProjection.cs](E:/game/magic/scripts/systems/battle/rules/DamageApplicationProjection.cs) | 68 | 既定伤害对护盾/HP 的纯投影 | 处理护盾吸收效率、drain 与致死前事实；正式应用及死亡 preview 共用。 | 关键链复核 |
| [DamageResolutionContext.cs](E:/game/magic/scripts/systems/battle/rules/DamageResolutionContext.cs) | 469 | 伤害来源、save override、preview flag 的 typed context | With* 创建新上下文；仅入口允许从 Dictionary 还原。 | 结构分析 |
| [EnemyBattleEquipmentProjectionService.cs](E:/game/magic/scripts/systems/battle/rules/EnemyBattleEquipmentProjectionService.cs) | 202 | 敌人装备状态与属性快照构建 | 从 immutable item/trait/attribute 定义生成战斗快照，不能临场回改 enemy template。 | 结构分析 |
| [EquipmentAbilityUsageRuntime.cs](E:/game/magic/scripts/systems/battle/rules/EquipmentAbilityUsageRuntime.cs) | 1030 | 装备能力次数/周期的读取和消费 | battle-local 与持久装备实例使用位置不同；fatal intercept 有独立 attempt gate。 | 结构分析 |
| [EquipmentDurabilityCommitTypes.cs](E:/game/magic/scripts/systems/battle/rules/EquipmentDurabilityCommitTypes.cs) | 75 | 耐久提交目标、请求与结果的 typed DTO | 选择候选和实际扣耐久通过不同请求携带；不拥有装备实例生命周期。 | 结构分析 |
| [EquipmentWeaponProfileOverlayService.cs](E:/game/magic/scripts/systems/battle/rules/EquipmentWeaponProfileOverlayService.cs) | 363 | 装备能力条件满足时覆盖武器投影 | 把骰型/伤害种类等叠入 WeaponProjection；条件变化时需重投影。 | 结构分析 |
| [FixedMitigationResult.cs](E:/game/magic/scripts/systems/battle/rules/FixedMitigationResult.cs) | 93 | 固定减伤总值、来源与 guard-ignore 调整 | TrimSources 维持来源与最终量一致；为报告和计算共享摘要。 | 结构分析 |
| [IBattleDamageApplicationHook.cs](E:/game/magic/scripts/systems/battle/rules/IBattleDamageApplicationHook.cs) | 40 | 伤害写 HP 前的拦截/改写 port | 可取消/改伤害/声明状态变化；DamageResolver 随后重算 projection。 | 结构分析 |
| [IBattleEquipmentAttackCheckQuery.cs](E:/game/magic/scripts/systems/battle/rules/IBattleEquipmentAttackCheckQuery.cs) | 16 | 命中修正、防御调整与强制暴击查询 port | rules 不直接依赖装备 runtime 实现，返回 typed adjustment。 | 结构分析 |
| [IBattleEquipmentCombatReactionSink.cs](E:/game/magic/scripts/systems/battle/rules/IBattleEquipmentCombatReactionSink.cs) | 28 | 命中检查、after-hit、damage-applied 反应 port | 有副作用的事件出口，与纯装备伤害查询分离。 | 结构分析 |
| [IBattleEquipmentDamageQuery.cs](E:/game/magic/scripts/systems/battle/rules/IBattleEquipmentDamageQuery.cs) | 29 | 装备骰型、减伤、抗性及直接伤害查询 port | 查询 facts/results 供伤害计算；不得在 preview 查询时写 live state。 | 结构分析 |
| [IBattleIncomingAttackDisadvantageSink.cs](E:/game/magic/scripts/systems/battle/rules/IBattleIncomingAttackDisadvantageSink.cs) | 14 | 来袭劣势贡献捕获与熟练度提交 port | Capture/Commit 分阶段，避免命中过程中来源状态变化丢失奖励归因。 | 结构分析 |
| [IBattleRatingCharacterGateway.cs](E:/game/magic/scripts/systems/battle/rules/IBattleRatingCharacterGateway.cs) | 170 | 战斗与角色系统的读写网关及投影 DTO | 评分只读网关和 runtime 资源提交扩展区分；仍是跨系统关键依赖面。 | 结构分析 |
| [PhantasmalKillExecutionRules.cs](E:/game/magic/scripts/systems/battle/rules/PhantasmalKillExecutionRules.cs) | 422 | 分级豁免即死效果的阈值及概率分布 | 按 typed payload 判定 grade；不把具体技能 id 作为执行分支。 | 结构分析 |
| [TraitTriggerHooks.cs](E:/game/magic/scripts/systems/battle/rules/TraitTriggerHooks.cs) | 725 | 种族/trait 的自然1重掷、暴击和濒死 hooks | 依赖 effective-trait instances 与 charges；正式触发和纯估算必须区分。 | 结构分析 |

### terrain

| 文件 | 行数 | 职责 | 主要边界/观察 | 深度 |
|---|---:|---|---|---|
| [BattleEdgeService.cs](E:/game/magic/scripts/systems/battle/terrain/BattleEdgeService.cs) | 397 | 地形柱/边特征派生边缓存及通行查询 | lazy cache 叠加 TemporaryEdgeFeatures；MarkRuntimeEdgeFacesDirty 负责失效。 | 关键链复核 |
| [BattleGridDistanceService.cs](E:/game/magic/scripts/systems/battle/terrain/BattleGridDistanceService.cs) | 54 | 曼哈顿与多格占地最短距离 | 纯坐标/footprint 计算，统一避免锚点距离代替占地距离。 | 结构分析 |
| [BattleGridService.cs](E:/game/magic/scripts/systems/battle/terrain/BattleGridService.cs) | 2928 | 棋盘区域、占位、寻路、跨边、地形/高度与位移 | SetBaseTerrain/SetHeightOffset 同步柱、geometry revision 与边 dirty；PlaceUnit 原子换 footprint。 | 关键链复核 |
| [BattleTerrainEffectState.cs](E:/game/magic/scripts/systems/battle/terrain/BattleTerrainEffectState.cs) | 892 | 限时地形场的 typed 状态及 codec | formal fields 加 residual CLR params，严格字典边界/normal clone/mutation-exact 克隆有不同目的。 | 结构分析 |
| [BattleTerrainEffectSystem.cs](E:/game/magic/scripts/systems/battle/terrain/BattleTerrainEffectSystem.cs) | 1300 | 限时地形放置、tick、接触伤害和移动拦停 | 通过 IBattleTerrainEffectRuntime 访问战斗；field_instance_id 去重并管理有效触发次数。 | 关键链复核 |
| [BattleTerrainGenerator.cs](E:/game/magic/scripts/systems/battle/terrain/BattleTerrainGenerator.cs) | 1832 | 按 seed/profile 构建地形、出生点和质量选优 | 短期 Godot context 输入，输出 BattleTerrainLayout；地形 RNG 与战斗投骰不同 owner。 | 结构分析 |
| [BattleTerrainLayout.cs](E:/game/magic/scripts/systems/battle/terrain/BattleTerrainLayout.cs) | 96 | 地形生成结果及 cell 所有权移交 | TakeCells 只允许一次；Dispose 只清理尚未交出的 cell graph。 | 关键链复核 |
| [BattleTerrainRules.cs](E:/game/magic/scripts/systems/battle/terrain/BattleTerrainRules.cs) | 345 | 地形封闭类型、通行、移动成本与营地承载 | 水/飞行等 movement tag 规则集中；IEnumerable/read-view/边界数组重载需保持一致。 | 结构分析 |
| [BattleTerrainTopologyService.cs](E:/game/magic/scripts/systems/battle/terrain/BattleTerrainTopologyService.cs) | 441 | 水连通分量与流向/深浅水重分类计划 | Reclassify* 返回变化列表而不提交；调用者负责同步地格、列及 revision。 | 关键链复核 |
| [BattleVirtualBoardOverlay.cs](E:/game/magic/scripts/systems/battle/terrain/BattleVirtualBoardOverlay.cs) | 139 | 只读路径查询的虚拟占位覆盖 | ReleaseUnit/PlaceUnit 管理 override；只覆盖占位，不是完整 battle clone。 | 结构分析 |
| [IBattleTerrainEffectRuntime.cs](E:/game/magic/scripts/systems/battle/terrain/IBattleTerrainEffectRuntime.cs) | 54 | 地形效果到战斗状态/伤害/日志/熟练度的 port | terrain service 不拿整个 RuntimeModule；约束其副作用出口。 | 结构分析 |

### fate

| 文件 | 行数 | 职责 | 主要边界/观察 | 深度 |
|---|---:|---|---|---|
| [BattleCalamityStore.cs](E:/game/magic/scripts/systems/battle/fate/BattleCalamityStore.cs) | 57 | 战斗内成员 calamity 计数 owner | Get/Put/Clear/Snapshot 保持 managed map；与持久角色值区分。 | 结构分析 |
| [BattleFateAttackRules.cs](E:/game/magic/scripts/systems/battle/fate/BattleFateAttackRules.cs) | 74 | 自然1/20、幸运暴击门与暴击锁定 | 与 HitResolver/FateAttackFormula 共用纯规则；无角色持久写入。 | 结构分析 |
| [BattleFateEventBus.cs](E:/game/magic/scripts/systems/battle/fate/BattleFateEventBus.cs) | 22 | 同步 typed 命运事件发布 | Dispatch 按订阅顺序同步执行；Dispose 清空订阅。 | 结构分析 |
| [BattleFateEventPayloads.cs](E:/game/magic/scripts/systems/battle/fate/BattleFateEventPayloads.cs) | 185 | 命运事件及各订阅者输入投影 | 统一 attack/control 事实，避免订阅方解析任意 Dictionary。 | 结构分析 |
| [FateAttackFormula.cs](E:/game/magic/scripts/systems/battle/fate/FateAttackFormula.cs) | 72 | 幸运值到暴击门骰/大失败阈值和掷骰 | IRollSource 提供可替换骰源；公式与真实 battle RNG 接线分离。 | 结构分析 |
| [FateRuntimeModule.cs](E:/game/magic/scripts/systems/battle/fate/FateRuntimeModule.cs) | 656 | 命运 sidecar 装配、事件路由、战后合并与回滚快照 | Guidance 先于 Fortune mark 处理；DisposeRuntime 解除 event adapter 与角色网关。 | 关键链复核 |
| [FortunaGuidanceService.cs](E:/game/magic/scripts/systems/battle/fate/FortunaGuidanceService.cs) | 265 | 幸运信仰成就的事件/战后/章节条件 | 通过 IFateCharacterGateway 写 achievement/run flag；不直接计算命中。 | 结构分析 |
| [FortuneService.cs](E:/game/magic/scripts/systems/battle/fate/FortuneService.cs) | 149 | 幸运印记一次尝试与确认骰 | 先置 run attempt flag 再投确认骰；该一次性语义须与存档事务一起验证。 | 结构分析 |
| [IMisfortuneGuidanceBattleQuery.cs](E:/game/magic/scripts/systems/battle/fate/IMisfortuneGuidanceBattleQuery.cs) | 9 | 厄运引导读取战斗 calamity/理由的窄 port | 避免 guidance 依赖完整 battle runtime。 | 结构分析 |
| [LowLuckEventService.cs](E:/game/magic/scripts/systems/battle/fate/LowLuckEventService.cs) | 899 | 低幸运战斗/据点事件与奖励事实 | 按 battle id 暂存事件，meta flag 保证一次；提供 rollback snapshot 给上层事务。 | 结构分析 |
| [MisfortuneGuidanceService.cs](E:/game/magic/scripts/systems/battle/fate/MisfortuneGuidanceService.cs) | 487 | 厄运信仰战后和锻造的成就推进 | 组合 IFateCharacterGateway 与窄 battle query；持久 flag 和战斗来源记录分离。 | 结构分析 |
| [MisfortuneService.cs](E:/game/magic/scripts/systems/battle/fate/MisfortuneService.cs) | 791 | calamity 来源去重、技能资格及消费 | 按 RuntimeBehaviorKind 分派；BeginBattle 清每战标记，Dispose 解绑 bus。 | 关键链复核 |
| [MisfortuneSkillCastResult.cs](E:/game/magic/scripts/systems/battle/fate/MisfortuneSkillCastResult.cs) | 28 | 厄运施法 gate/消耗结果 | typed success/failure 工厂，把资源副作用结果交上层。 | 结构分析 |
| [MisfortuneTriggerRequest.cs](E:/game/magic/scripts/systems/battle/fate/MisfortuneTriggerRequest.cs) | 139 | 暴击失败/未命中/倒地等厄运事件输入 | 类型化请求工厂和 FromFateEvent 投影，仍由 service 判有效和去重。 | 结构分析 |

### content

| 文件 | 行数 | 职责 | 主要边界/观察 | 深度 |
|---|---:|---|---|---|
| [BattleEncounterContentRegistry.cs](E:/game/magic/scripts/systems/battle/content/BattleEncounterContentRegistry.cs) | 252 | 正式遭遇 JSON registry 与跨内容引用校验 | strict import 后投影 immutable definition；有错误时 ProjectDefinitions 拒绝发布。 | 关键链复核 |
| [BattleEncounterDefinitionProjector.cs](E:/game/magic/scripts/systems/battle/content/BattleEncounterDefinitionProjector.cs) | 87 | 遭遇 import 到 immutable definition 的唯一分派 | 九种 objective union 明确 switch；map edge 与 world-resolution 枚举显式映射。 | 关键链复核 |
| [BattleEncounterImportValidator.cs](E:/game/magic/scripts/systems/battle/content/BattleEncounterImportValidator.cs) | 309 | 遭遇本域语义与 JSON pointer 诊断 | 校验 identity/actor/zone/时间粒度；跨 roster/template 引用在 registry 完成。 | 结构分析 |
| [BattleEncounterJsonContracts.cs](E:/game/magic/scripts/systems/battle/content/BattleEncounterJsonContracts.cs) | 410 | 遭遇 JSON DTO、import model、封闭类型及 serializer context | authoring shape owner，不能作为 live battle 状态容器。 | 结构分析 |
| [BattleEncounterJsonImportParser.cs](E:/game/magic/scripts/systems/battle/content/BattleEncounterJsonImportParser.cs) | 316 | 严格 DTO 解析、objective payload 归一和 offline descriptor | 拒绝未知 objective payload；建立可复用正式/离线 import domain。 | 结构分析 |

### objectives

| 文件 | 行数 | 职责 | 主要边界/观察 | 深度 |
|---|---:|---|---|---|
| [BattleEncounterDefinition.cs](E:/game/magic/scripts/systems/battle/objectives/BattleEncounterDefinition.cs) | 539 | 九类目标、scenario actor、区域与世界结算的不可变定义 | 构造器校验并冻结列表；只是静态定义，进度/胜负在 runtime objective owner。 | 结构分析 |

### _interop

| 文件 | 行数 | 职责 | 主要边界/观察 | 深度 |
|---|---:|---|---|---|
| [BattleTypedEnums.cs](E:/game/magic/scripts/systems/battle/_interop/BattleTypedEnums.cs) | 1081 | 命令/阶段/目标/效果等枚举与 StringName 转换 | 宽共用 interop 映射边界；Unknown/default 的处理须交各入站 validator 明确拒绝。 | 结构分析 |
