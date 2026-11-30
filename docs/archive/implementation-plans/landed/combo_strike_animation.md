# 连击动画设计

状态：逐段事实已落地；人物表现已由首版整图变换改为战士四向手绘动作帧，原设计保留作决策记录。核对日期：2026-09-19。对象是正式技能 `warrior_combo_strike`（连击）；当前实现与边界见 [战斗地图呈现](../../../design/ui/battle_map_presentation.md)，构建、回归与原生效果证据见 [实施验证记录](../../../reviews/combo_strike_animation_2026-09-19.md)。本提案后文保留原设计语气，不能单独作为当前实现或验收证明。

## 设计目标

推荐主题：**短起手，交替快打，越打越紧，失手收招。**

玩家需要看清谁在攻击、每段是否命中、血量何时变化，以及连击为什么停下。连续感来自相邻动作共用回收过程、逐步压缩段间间隔；攻击的重量来自短促接触和声音。镜头保持稳定，动作集中在施术者与当前目标之间。

现有技能图标是银色武器与红色连续弧迹。战场沿用钢灰、暖白亮芯和少量暗红尾迹；红色只表示动作连续性，不增加火焰、流血或斗气附伤暗示。每次只出现当前一次出手的主轨迹，上一次仅留极短余迹，不能把图标的三条弧线同时拍到目标上。

## 当前规则与所有权

| 已核对事实 | 对动画的约束 |
| --- | --- |
| `warrior_03.json` 中 `warrior_combo_strike` 使用武器伤害与 `repeat_attack_until_fail`，针对同一目标 | 实际有几段就播放几段，不预设三连击，不跳去攻击另一单位 |
| 首次费用随等级为 30 / 25 / 20 体力；后续每段固定 5 体力，段前检查并扣除 | 初始拒绝不播放攻击；后续体力不足直接收势，不补一段空挥 |
| 连击逐段独立检定，后续命中惩罚递增；高等级增加免惩罚段数 | 速度变化是表现节奏，不能更改命中、费用或战斗 TU，也不按等级凭空增加动画段 |
| 当前连击各段基础伤害倍率均为 100% | 后续出手更快，但不逐段放大刀光、撞击重量或伤害数字来暗示伤害递增 |
| `StopOnMiss` 默认 true；检定失败的段已经实际执行 | 播放该段空挥和“未命中”，随后结束；显示命中次数时不计入这次出手 |
| 目标死亡停止；追击封锁、资源不足和内部 32 段保护也可能结束循环 | 结束原因由真实退出分支捕获，32 是内部保护，不展示成“技能最多 32 连” |
| `BattleRepeatAttackResolver` 当前逐段同步调用伤害解析，没有连击专用表现事实 | 需要在真实段边界采集事实，不能只读取最终 HP 再平均拆分伤害 |
| 每段伤害解析包含同步装备、受击和触发技能反应 | 段后快照可能包含反应结果，不能宣称它只对应主武器伤害 |
| 通用反击按整次逻辑攻击去重，并在外层反应边界排空 | 连击段间不插入虚构的通用反击，不为播放而拆分逻辑攻击作用域 |

正式入口是 `BattleSkillExecutionOrchestrator -> BattleRepeatAttackResolver.ApplyRepeatAttackSkillResult -> ResolveRepeatAttackStageResult -> BattleDamageResolver.ResolveAttackEffects`。手动与内部施放会进入该 resolver；主结算、费用、熟练度和终止规则继续由现有 owner 拥有。

当前表现通道已经具备 `BattleEventBatch.ActionPresentations -> BattlePresentationDelta -> WorldMapSystem -> BattleMapPanel -> BattleBoardController.ActionPresentation`，可复用普通移动、影袭和连锁雷电的共同队列、播放门控及完成刷新。重击表现也正在共享工作区中扩展；实施时在当时最新入口增量接入，不替换其他动作分支。

既有规则边界：当前连击循环没有每段重新校验施术者存活、距离或武器合法性；不能承诺“反伤击倒施术者自动终止”已实现。播放器必须消费实际执行段，不能自行删除结果、重新判定射程或修正规则。若该场景需要改变机制，应单独提出规则变更。

## 分镜与节奏

以下是调试初值，时间单位为现实播放秒，与战斗 TU 无关。使用者脚底、格子占位和血条锚点保持稳定；前探、倾斜和回弹只作用于人物视觉子节点。

| 阶段 | 时长 | 动作与反馈 |
| --- | --- | --- |
| 起手 | 0.12 秒 | 略收肩、压低重心，朝目标蓄势；一次短衣甲摩擦声。没有长蓄力、光圈或大幅后仰 |
| 第 1 段 | 0.28 秒 | 清晰的斜向出手，视觉前探约 0.06 格；接触后沿动势收回，为反方向出手留势 |
| 第 2 段 | 0.24 秒 | 反向回挥，复用上段回收；不先恢复整套待机，不重复起手 |
| 第 3 段 | 0.22 秒 | 短横向切入，动作幅度略收紧；不附加终结技或额外重击 |
| 第 4–8 段 | 每段 0.20 秒 | 按斜向、反向、短横向循环动作语汇，保持出手可辨；弧迹密度封顶 |
| 第 9 段起 | 每段 0.16 秒 | 只压缩衔接与回收，保留每段接触与结果，不合并攻击，不再继续无限加速 |
| 收势 | 0.16 秒 | 手臂与重心回到当前正式姿态，弧迹消散；按真实原因显示结果，随后恢复正常操作 |

每段从起点后 **0.09 秒**到达接触 / 擦空时刻；后面的短停和回收已经包含在该段时长中，不额外累加。普通正 HP 伤害接触有约 30–40 ms 的局部顿挫、目标约 0.02 格的回弹和一次窄亮芯；第 9 段起仍保留约 25 ms 接触辨识。只暂停局部姿态曲线，不改全局时间比例。

三个命中后第四段落空的例子：接触依次发生在 **0.21、0.49、0.73、0.95 秒**，第四段结束后收势，总长约 **1.22 秒**。三次命中后体力不足只播放三段，总长约 **1.02 秒**。正常速度八段约 2.02 秒；32 段保护场景约 5.86 秒，仍逐段消费全部事实。

斜挥、回挥、短横挥是动作方向语汇，不要求所有外观突然拿出同一把剑。首版用现有四向人物的小幅姿态与中性速度弧线；枪、锤等外观不能出现巨型剑刃残影。现有人物是整张站姿贴图，不能把轻微整体变换说成已实现真实手臂挥砍。需要完整武器动作时再制作对应外观的四向动作帧。

## 命中、停止与信息呈现

| 真实结果 | 画面、声音与状态更新 |
| --- | --- |
| 命中并造成 HP 伤害 | 接触帧播放撞击、局部亮芯和轻回弹，应用该段后 HP，显示该段真实 HP 伤害 |
| 暴击 | 同一次接触增加小范围亮芯、短重音及“暴击”字样；不新增出手，不把高伤害或骰子最大值自行当成暴击 |
| 全部被护盾吸收 | 接触用护盾短闪和吸收数字；HP 不降，不播放身体受伤回弹。命中次数仍增加 |
| 命中但零伤害 | 根据明确事实显示免疫、抵消或中性“0”；不能从零伤害推断一次成功格挡 |
| 第 N 段未命中 | 保留该次出手和破风，轨迹从目标边侧掠过；无碰撞声、伤害闪光或虚假掉血。显示“未命中”，结束 |
| 下一段前体力不足 | 上一段正常回收后接收势，显示“体力不足”；不创建下一段，也不播放失手动作 |
| 追击被封锁 | 不创建后续段，按真实原因显示“追击受阻”；不把它表现为未命中 |
| 某段击杀目标 | 接触前保留目标，应用该段死亡事实后淡出；立即进入收势，不多砍空气，不换目标 |
| 攻击前被屏障截住 | 捕获实际阻挡与接触点，短出手在屏障收住；不打目标、不增加命中次数。若无法取得接触点，只给短拒绝反馈，不捏造位置 |
| 初始命令拒绝或付费失败 | 保留现有拒绝提示，不进动作队列 |
| 播放期间隐藏、重建或退出 | 清理播放作用域并同步正式状态；这不撤销已结算连击，也不调用战斗取消命令 |

目标附近使用一个小的“连击 · N 次命中”标签，在真实成功检定接触时递增；不要提前显示最终段数。内部记录 AttemptIndex 与 HitCount 两个值，首次未命中不会显示“1 连击”。单段数字最多保留两条，沿短轨迹错开；更长连击以当前段数字和命中计数为主。完整段结果仍在日志中，不让 20 个漂浮数字覆盖人物。

声音采用两到三种短破风交替，以及实体命中、护盾接触、重击强调；未命中只保留破风。后续段不不断提高音量或音高，尾音短于主要段间隔。同一个低帧率更新跨过多个接触时，事实仍全部应用，声音允许限制同时发声，避免爆音。

目标展示 HP 取捕获快照；漂浮数字取该段 resolver 返回的聚合 `HpDamage` / `ShieldAbsorbed`。这些字段可能包含明确合并到父结果的同目标触发技能伤害，不代表纯主武器伤害。不能用通用 `Damage` 冒充 HP 损失，也不能简单做“之前 HP - 当前段伤害”。其他反应造成的治疗、额外伤害或护盾变化可以使展示变化与浮字不相等。

播放结束后才恢复正式朝向交互：施术者保留 runtime 决定的攻击朝向，受击者不被动画强制转身；若正式状态进入 `ChoosingFacing`，继续显示现有方向选择器。

## 制作方案比较

| 方案 | 数据与播放归属 | 主要代价 |
| --- | --- | --- |
| 现有四向外观 + 程序姿态 + 独立轨迹，推荐首版 | runtime 捕获真实逐段事实；独立播放器拥有时间、节点、声音和视觉 profile | 角色肢体表现有限，要控制整体倾斜和缩放幅度 |
| 各外观制作四向连击帧 | 外观资产提供三种出手、接触和回收帧；同一事实播放器选择动作 | 动作最清楚，但武器和外观组合的制作量大，脚底与接触点需逐套验收 |
| 人物拆层 / 骨骼化 | 外观骨架资源负责动作姿态，事实播放器负责时序 | 需要补绘遮挡部位并重做现有资产流程，超出连击首版范围 |

首版先验证连续动作和结果同步。速度弧线、接触短闪可以程序绘制；正式贴图 / 音效按项目资产所有权登记和借用。图标只提供色彩方向，不直接裁作战斗特效。不同分辨率按棋盘局部尺寸缩放，在原生 4K 下校验弧线厚度、字体和锚点。

## 推荐实施设计

以下类型均为拟新增设计，不代表已经落地。

1. **样式选择**：新增小型 `BattleRepeatAttackPresentationRules`，从已解析 repeat 效果、武器攻击语义和近战类型选择闭集 `BattleRepeatAttackPresentationStyle.MeleeWeapon`。UI 只接收该枚举，不比较 `skill_id`、中文名称或职业。固定次数近战连击可以共用播放器，但仍按自身 `StopOnMiss` 等真实规则记录；远程多射不误用近战弧线。首版不增加技能平衡字段或改动正式 JSON；如果后续需要人为区分美术样式，再设计明确的内容字段与校验。
2. **事实采集**：新增 `BattleRepeatAttackPresentationCapture`，由 resolver 在实际进入连击处理后开启。在每段执行前复制 SourceBefore / TargetBefore，伤害解析返回时立即复制 SourceAfterResolution / TargetAfterResolution，以及段序、AttackResolution、真实暴击、HpDamage、ShieldAbsorbed、费用等值。该段状态、倒地处理及其同步反应全部完成后，再冻结 ParticipantsAfterStage，作为进入下一段前的展示状态；包括 break / continue 路径，不能漏掉返回后的倒地处理。段事实不可变，不保存 live unit / state。结束原因用封闭枚举，例如 Miss / InsufficientResource / FollowUpLocked / TargetDown / StageLimit / BarrierBlocked / Completed，在实际分支赋值，不解析中文日志。
3. **初始与最终状态**：首个快照必须在伤害前保留目标；将失败的已执行段也加入列表。费用不足等未执行段只有结束原因，不制造段事实。阻挡分支需在现有提前返回前记录。动作组 After 只代表捕获作用域结束，不能替代外层反应排空后的完整状态。
4. **接入共同队列**：扩展 `BattleActionPresentationEntry` 与 batch 发布入口，delta 继续携带已冻结动作事实。`BattleBoardController.ActionPresentation` 只分派新的 `BattleRepeatAttackPresentationPlayer`，不处理伤害、资源或目标规则。复用已有门控，在最终刷新前播放；完成时由宿主重投影全部外层反应后的 runtime。headless 规则执行不等待动画。
5. **段内反应边界**：首版以“一次实际 repeat 段及其同步反应”为一个聚合播放单元；接触时应用 AfterResolution 中间快照，段末对齐 ParticipantsAfterStage，不声称演出了内部每个伤害事件。实现必须为该段建立局部 presentation capture scope，从段前持续覆盖状态处理、击败处理和同步反应，直到该段实际 break / continue / 进入下一段前再关闭；将其间嵌套动作事实收进该聚合单元，避免它们既计入段后 HP、又在整组后重复播放旧状态。只收拢展示事实，不能改变反应结算、日志或逻辑攻击边界。根边界结束后的通用反击等外层动作仍位于整组之后。若希望完整播放段内触发法术，则另行扩展成带接触前快照的有序子事件树，不能直接把既有扁平队列插到段后并宣称时序正确。
6. **播放状态**：播放器只持有 immutable facts、当前段、局部时间、已应用段游标和临时视觉。更新跨过多个接触点时按序逐个应用一次；应用结果与画面取样分开，防止跳帧丢段或重复扣展示 HP。特效在当前段目标的实际位置、占地及逐格高度生成；接触方向由当段双方快照计算，不用最终位置回推整串轨迹。
7. **清理与成本**：借用已有 `BattleActionUnitSnapshot`、capture 和人物锚点 helpers。每段仅保存实际参与者和变化参与者，不克隆全战场；每帧不查询 live runtime、不重新投骰。临时节点、音频和 pathless 材质由播放 scope 拥有；取消 / Clear / rebind / exit 幂等停止声音、清 borrower、恢复姿态、颜色及可见性。动画进度不入 save。

首版额外投影的单位资源值只用于按事实更新演出中的资源读数。普通 HUD 在最终快照刷新前继续使用已有门控；如果资源 HUD 尚不能逐段局部更新，就保持动作前读数直至结束，不先展示整次扣费后的最终值又倒退回段中值。

## 最小实施清单

- 规则侧只增加旁路事实捕获：`BattleRepeatAttackResolver.cs`、新增 repeat presentation DTO / capture / 样式选择 owner；`BattleSkillExecutionOrchestrator` 按必要范围传入动作初始事实与组关联，不另建规则入口。
- 共同事实通道：`BattleEventBatch.cs`、`BattleActionPresentationEntry` 所在文件；增加段内 presentation 聚合作用域。delta / factory 若现有 typed 复制已完整承载 entry，验证即可，不机械改写。
- 展示：新增 `BattleRepeatAttackPresentationPlayer.cs`、按需新增小型轨迹 effect；在 `BattleBoardController.ActionPresentation.cs` 增加分派，复用 `BattleMapPanel.Movement.cs` 和宿主的播放门控。共享锚点工具以当前最新实现为准。
- 素材按需放在 `assets/main/battle/effects/combo_strike/`；新增正式素材时按当前 code-owned 或 catalog-owned 资产规则接入，不把临时示意当正式资源。
- 不改变存档 schema、连击数值、熟练度、概率预览或 AI 评分。实现前再次确认共享工作区，保留其他技能、朝向和反击改动。

## 验证计划

本次仅设计，以下是实施后的验收清单，不是已运行结果。

先 `dotnet build magic.csproj`，再运行现有聚焦回归：

- `tests/battle_runtime/skills/run_warrior_repeat_skill_tier_regression.cs`
- `tests/battle_runtime/skills/run_warrior_repeat_attack_mastery_bonus_regression.cs`
- `tests/battle_runtime/runtime/run_fixed_repeat_attack_execution_regression.cs`
- `tests/battle_runtime/runtime/run_repeat_attack_decay_multiplier_regression.cs`
- `tests/battle_runtime/runtime/run_battle_counterattack_action_contract_regression.cs`
- `tests/battle_runtime/runtime/run_battle_counterattack_queue_regression.cs`

新增表现回归应通过真实技能命令进入 resolver，覆盖以下行为，不以手工构造 DTO 的播放器测试替代真实捕获验证：

1. 首段失败；三次命中后第四次失败；三次命中后下一段无费用；追击封锁；击杀；屏障提前阻挡；初始费用不足无动作事实。
2. 多个技能等级、固定次数技能落空后继续、32 段保护；展示段数与真实执行段数相等，命中计数只认真实成功检定。
3. 普通伤害、真实暴击、全护盾、免疫 / 零伤害、同步反伤与治疗；每段前后快照冻结，其他段后续变动不污染先前数据。
4. 段内触发已有动画的技能：嵌套事实不在组尾重播，不倒退 HP；外层反击仍按原有去重与 drain 顺序出现。运行前后规则结果、日志和熟练度一致。
5. 低帧率一次跨过多个接触点仍恰好应用全部段一次；隐藏、重建和退出无残留、重复音效、姿态未恢复或卡死门控。
6. 与普通移动、影袭、连锁雷电和同批次其他动作混排；运行当前已有对应 presentation 回归，保证队列顺序与最后的完整刷新。

原生视觉验收覆盖四个方向、近战不同外观、大体型目标、高低差与前景遮挡、720p 与 3840×2160、1 / 4 / 8 / 32 段，以及连续触发和中途隐藏。检查脚底不漂移、没有假位移、接触不提前扣血或移除目标、长连击不堆积数字和声音。独立节奏示意只辅助评审，不是原生 Godot 验收证据。本设计不需要数值战斗模拟。

## 文档影响与证据入口

本次未改变 runtime 所有权，`docs/design/project_context_units.md` 保持现状。实施并验证后，应更新 CU-15 / CU-18 的 repeat 捕获、共同动作队列和播放读集，并更新 `docs/design/ui/battle_map_presentation.md`；尚未实现的反应子事件规划继续留在 proposal。

核对入口（行号可能随共享工作区变化）：

- `data/configs/json/skills/warrior_03.json:560`：正式连击配置；`scripts/systems/battle/rules/BattleRepeatAttackEffectRules.cs:9`：32 段保护。
- `scripts/systems/battle/runtime/BattleRepeatAttackResolver.cs:43`：真实连击循环与所有提前退出；`:707`：单段解析。
- `scripts/systems/battle/core/AttackEffectResolutionResult.cs:95`：HP 伤害、护盾与攻击结果的独立字段。
- `scripts/systems/battle/core/BattleActionUnitSnapshot.cs:6`：可共享的 detached 人物表现快照。
- `scripts/ui/BattleBoardController.ActionPresentation.cs:24`：共同队列入口；`scripts/ui/BattleMapPanel.Movement.cs:13`：面板播放门控。
- `docs/design/ui/battle_map_presentation.md:70`：已有动作事实及聚合反应边界。
