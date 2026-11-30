# 黑曜石碎群、冻雾爆、沙暴术：规范审查与重设计总案

> 2026-09-26 实施更新：用户批准的实现已落地。本文件保留设计依据；当前运行时归属见 [三种地面技能与持续控制场](../../../design/battle/ground_trio_control_fields.md)。下文最初的“待批准/未实现”均指设计时点。战中完整存档经核实被现有 `GameSession` 战斗锁禁止，本次只覆盖地形严格 codec 往返、状态克隆和面板重建，不新增战中保存或旧格式迁移。本次构建、17 项聚焦回归和 48 个原生主场景均通过，范围与限制见 [本次验收](../../../reviews/2026-09-26-ground-trio-redesign.md)；旧动画 PASS 不作为本次证据。

日期：2026-09-26。状态：**待批准的设计方案，未修改生产玩法**。适用技能为 `mage_obsidian_shards`、`mage_rime_burst`、`mage_sandstorm`。三项动画已经有正式播放器，但上次动画工作没有改变这里审核的玩法。

## 1. 审查结论

三者的结构、静态上限和属性成长预算基本符合当前内容契约；**不能视作完整符合技能设计规范**。问题集中在描述承诺、战术定位、空升级和培养节奏。没有把本次静态检查称为重新运行全部schema/runtime测试。

| 规范项 | 当前判断 | 依据与处理 |
|---|---|---|
| 生产来源 | 符合 | strict JSON → DTO/normalizer → immutable SkillDefinition；文件局部template只声明max_level |
| 普通上限/晋升上限 | 符合 | 非核心5、绝对7，符合5→7梯度；由晋升使用该技能的历史解锁，不是选核心立即解锁 |
| 属性成长预算 | 符合 | advanced共180进度点；不是180点基础属性，也不是威力系数 |
| 描述兑现 | 不符合 | 黑曜石的护甲特效/破甲后40%割裂没有实现；沙暴没有blinded；冻雾没有持续区域，0–2级连slow也没有 |
| 每级收益 | 不符合 | 2、4、6级与前一级的有效范围/费用/伤害/状态完全相同，熟练度却继续增加 |
| 等级文字 | 不符合 | 黑曜石7级实际半径2，等级文字仍写半径1；冻雾“移动力−1”与实际每步移动费用增加不一致 |
| 三者分工 | 不充分 | 都是即时范围伤害+3级起状态；黑曜石、沙暴甚至都是marked，仅伤害类型/经济/面积不同 |
| 熟练触发与职责 | 不充分 | 三者隐式继承高骰伤害触发，控制收益本身不代表练习，0→5需求14100、0→7需求36600，缺少培养频率支撑 |
| 冷却区分 | 不充分 | 当前5–20TU在普通40TU、每激活至多一次施法政策下都等下一次激活；不能把5TU说成10TU的两倍复施频率 |
| 动画事实契约 | 当前符合原玩法 | 消费已提交范围/高度/伤害/状态；新玩法需要新增事实/持续场地展示，不能让动画自己模拟规则 |
| 平衡合格证明 | 缺失 | 当前没有已审核的同职责强度锚点目录；动画PASS和JSON合法都不证明平衡 |

当前正式定义：[黑曜石](../../../../data/configs/json/skills/mage_04.json)、[冻雾/沙暴](../../../../data/configs/json/skills/mage_05.json)。状态实际语义由 [BattleStatusSemanticTable](../../../../scripts/systems/battle/rules/BattleStatusSemanticTable.cs) 和 [伤害倍率链](../../../../scripts/systems/battle/rules/BattleDamageResolver.SaveBranch.cs) 拥有：marked是10%受伤倍率；slow按 `max(power, stacks, 1)` 增加逐步移动费用，因此当前3–6级为+2、7级为+3，不是移动点上限−1。

## 2. 明确分工

| 技能 | 玩家要判断什么 | 推荐机制 | 付出的代价与反制 |
|---|---|---|---|
| [黑曜石碎群](mage_obsidian_shards.md) | 哪些目标已经破甲，是否值得集中兑现？ | 半径1的穿刺爆发；已有armor_break的目标本次伤害×1.4/1.6/1.8；移除marked | 未破甲时基础伤害较低，需先支付铺破甲成本；敏捷豁免、抗性、护盾仍有效 |
| [冻雾爆](mage_rime_burst.md) | 把哪条地面路线变贵，逼对手绕路或推迟接敌？ | 低伤寒冰爆发+40–60TU霜地；踏入覆盖格额外移动费用+1，7级+2 | 双方地面移动都受影响；飞行/传送可绕过，站定输出的敌人价值较低 |
| [沙暴术](mage_sandstorm.md) | 哪些远程射线值得遮扰，是否会妨碍己方火力？ | 低伤沙尘爆发+60–80TU沙尘区；无法绕开沙尘的远程攻击检定获得一份劣势 | 双方远程攻击都受影响；近战、无攻击检定的直接效果不受此干扰，绕开射线即可反制 |

三者都从0级拥有完整核心机制。具体参数是作者推荐值，尚未成为“平衡合格值”。每级改变一项主要收益，避免再次出现空升级。

## 3. 共用输入卡与成长边界

- 保持book获取、0级习得、非核心上限5、晋升后绝对上限7、advanced；没有新增专用技能书、任务或学习前置。三者不是低价新手法术，不能声称它们会出现在当前初始随机技能池。
- 保持现有学习/战斗入口，不发明技能学习槽位。普通学习没有通用“技能槽满”拒绝；核心/职业槽约束归晋升流程。三者不新增practice替换槽。
- AP/MP见各表；全部即时释放、0TU读条、0体力、0斗气、无维持费用、反噬或武器要求。既有通用施法门禁/反应/命运规则仍适用。
- 初次伤害对范围内所有合法单位生效，含友军和施法者；地面成本与沙尘射线也影响双方。UI必须在确认前标出友伤和友军行动受影响，不暗中改为敌军专属。
- 保留成长进度分配：黑曜石、冻雾均INT110/PER20/WIL50；沙暴CON50/INT100/WIL30；各180。进度每满100按现有服务换算基础属性，只有合格晋升提交使用该技能为触发时兑现一次。
- 达到5级后按现有上限截断，不预存6级经验；晋升历史解锁6–7级。三条新曲线不重置已有等级、不新增存档迁移；已有当前熟练进度在后续正式发奖时按新门槛消化，可能连升至有效上限，须作为实施说明和门槛回归的一部分。

定义来源默认在 [SkillRootCombatJsonDtos](../../../../scripts/systems/content/skills/SkillRootCombatJsonDtos.cs)；基础奖励默认1在normalizer；上限由 [SkillEffectiveMaxLevelRules](../../../../scripts/systems/progression/SkillEffectiveMaxLevelRules.cs)、晋升由 [ProgressionService.Promotion](../../../../scripts/systems/progression/ProgressionService.Promotion.cs) 拥有。熟练曲线项是“本级升下一级成本”，不是累计阈值。

## 4. 两种持续场地的共同事务规则

以下是选定的产品规则；部分需要新增通用能力，不能宣称当前JSON已经支持全部内容。

1. 正式释放提交时冻结实际允许格、每格高度、来源单位/技能/等级、数值创建序号和持续参数；提交事实记录本次到期TU。场地在动画接触拍出现，但业务状态归战斗state。表现队列仍冻结TU。
2. 同一来源单位、同一技能至多一个场地。新施放失败/中断/无实际允许落点时保留旧场；新场至少有一个有效格且正式提交后，原子替换旧场。费用与失败遵循现有施法政策，不能重复扣费。
3. 场地是独立固定效果，不跟随施法者、不需要维持。施法者移动、死亡不自动清除已落地场地；到期、被已支持的场地清除入口移除或战斗结束才清理。释放前被反应打断则不建新场。
4. 同类场地重叠不叠加移动惩罚或多份劣势；冻雾沿现有目标足迹取最大地形增量；沙尘先汇总射线遮扰再产生至多一份劣势。来源归属见各技能，不能同一事件给所有重叠场地发奖。
5. spell+gas类别通过正式屏障裁剪后只为AllowedCells落地。后建屏障不自动抹掉已有固定场地；原有清除规则照常，不能把屏障当作持续净化器。
6. 时间区间为 `[创建TU, 到期TU)`，在到期时查询已失效。采用场地原有战场TU计时，不随施法者个人静滞冻结；需同刻移动/攻击、场地过期、载入的专项测试。
7. 取消动画、隐藏面板、重建棋盘只清除临时表现，不删除已提交场地。需要新增棋盘持久场地表现controller；保存/载入、detached preview与AI快照必须保留来源、高度、适用性和去重状态。

状态归属：继续以 `Cell.timed_terrain_effects` 内的 [BattleTerrainEffectState](../../../../scripts/systems/battle/terrain/BattleTerrainEffectState.cs) 为业务owner，不再另建一份可变场地注册表。拟议增加typed `source_skill_level`、`field_created_tu`、`field_creation_sequence`、`placement_height`；每格高度属于该格条目，其余同instance元数据必须一致。创建序号由BattleState中的单调计数器分配，计数器和条目一并保存/clone，不能解析instance字符串代替。现有 `remaining_tu` 保持唯一可变寿命计时；到期TU从当前战场TU与剩余值导出到只读快照，不再保存第二份可变到期时钟。新字段经正式schema/codec完整往返；旧payload兼容或迁移不在本案授权内。

持久表现归属：现有 [BattleBoardController](../../../../scripts/ui/BattleBoardController.cs) 只把render_overlay_id映射为tile source，[BattleBoardRenderProfile](../../../../scripts/ui/BattleBoardRenderProfile.cs) 也没有这两种持久雾体。拟议新增 `BattleTerrainFieldPresentationController`，随棋盘挂载，按committed场地增删/过期与完整快照维护节点，读取实际格/落地高度/剩余TU；隐藏时释放节点，重建时从仍有效的业务场地恢复。可复用两秒action player的材质，但不复用其短期lease作为场地生命周期。

## 5. 通用实现切片与跨路径矩阵

| 切片 | 现有基础 | 明确新增或修正 |
|---|---|---|
| 黑曜石条件倍率 | `BuildOffenseMultiplier → HasBonusCondition → BattleDamageBonusConditionRules` 已共享于执行、完整预览与AI | 新target_status条件与typed状态ID/最少层数；不能复用会禁止整段伤害的required_target_status |
| 条件内容链 | DamageRatioPercent、effect等级窗口已支持 | DTO→import model→normalizer→validator→projector→immutable definition→clone/canonical/schema全链字段；AI effect signature纳入condition及参数 |
| 冻雾移动场地 | timed terrain、move_cost_delta、足迹最大费用、同源替换已存在 | 移动查询补requires_ground_contact过滤及携带贡献来源的typed费用结果；state独立保存适用标志；正式每步扣费提交携带冻结归属并触发熟练 |
| 场地替换事务 | 当前placement按source+effect删除旧场 | 现实现全被屏障裁剪也可能删旧场；本案新增“有效落点非空才替换”的通用placement门禁/原子提交，不能只在UI预检 |
| 沙暴射线干扰 | terrain来源、正式LOS、AttackCheckPolicyService与防御劣势基础 | 地形attack_ray条件、ranged delivery过滤、disadvantage及归属；以LOS角点/边规则枚举合法射线，不把屏障的Bresenham格序列视为等价；派生缓存失效覆盖 |
| 地面样式校验 | 三动画目前只允许单次直伤+可选status | 只为RimeBurst/Sandstorm开放受支持的terrain effect；保留其他样式约束，不做无条件放宽 |
| 目标/标准/自动施放 | 正式ground/skill orchestrator、屏障、pending/auto入口已有基础 | 各入口调用同一场地placement事务和BonusCondition规则；费用、反应、死亡与替换结果一致 |
| canonical preview/HUD | detached working set和状态/伤害预览 | 黑曜石标明已有破甲时倍率；冻雾显示逐步费用/飞行不受影响；沙暴显示哪些攻击射线会受扰。预览不放场地、不发熟练度、不消费RNG |
| AI | 黑曜石已有共享伤害预览；移动已有地形成本 | 未来场地候选价值要包含敌我路径/射线；沙暴不能只按低直伤给分；已有劣势的重叠边际为0 |
| 保存/缓存/场地表现 | Cell.timed_terrain_effects、detached clone、来源ID已有基础 | 新typed modifier、落地元数据、顺序计数器、移动激活去重exact保存/克隆；新增持久场地表现controller。保存权威几何输入，射线缓存及局部revision在载入/clone后重建，不作为持久业务事实 |
| 熟练度 | 黑曜石damage_dealt可配置；评级是独立源 | 冻雾/沙暴各新增真实效果触发及来源归属，逐事件一次；伤害/渲染不能再额外给它们直接练习奖励 |

实现时使用generic typed条件/场地owner，不写具体skill_id分支；不让UI、shader、AI评分成为业务写入者。建议顺序为：黑曜石条件契约 → 冻雾地形适用/保存/归属 → 沙暴射线策略与归属 → 三项内容/描述/预览/持久表现接线 → 聚焦验收。

场地伤害裁剪和场地落点裁剪使用各自正式结果；接触时展示本次实际创建的场地快照，不能假设伤害AllowedCells永远等于场地格。新场地字段应通过typed批次变化进入展示与保存，不能让shader读runtime补算范围。

## 6. 培养目标与可复算指标

新曲线和trigger一起设计；所有频率均为作者假设，实际领取评级才计入，不把熟练数量称作实测。

| 技能 | 0→5 / 0→7需求 | 中心直接练习与评级 | 中心0→5 | 晋升后另到7 | 低频 / 高频0→5 |
|---|---:|---|---:|---:|---:|
| 黑曜石 | 700 / 1450 | 0–2级2点、3–5级3点、6级4点/战，另4点评级 | 107场 | 100场 | 175 / 59场 |
| 冻雾 | 600 / 1270 | 0–4级2点、5–6级3点/战，另4点评级 | 100场 | 96场 | 200 / 55场 |
| 沙暴 | 800 / 1670 | 0–4级4点、5–6级6点/战，另4点评级 | 100场 | 87场 | 200 / 50场 |

此处目标是约百场的长期专精；不是复制其他技能的已批准目标。低/高频假设及不领评级结果在各技能成长卡与 [mastery.json](../../../proposals/battle/skills/ground_trio_assessment/mastery.json)。训练、NPC、任务仍是独立实际来源，估算中均为0；没有凭空添加专属训练任务。现有可长期拖战练习的性质保留，不暗加全局每日上限或旧技能反刷规则。

## 7. 强度审视与证据限度

使用[技能强度评估规范](../../../content/skills/skill_power_assessment.md)。已运行60个有界算术案例，退出0、`arithmetic_only`，覆盖每个等级及40/30/20TU、80/160/320TU窗口；[输入](../../../proposals/battle/skills/ground_trio_assessment/input.json)、[输出](../../../proposals/battle/skills/ground_trio_assessment/result.json)、[时间基准审查](../../../proposals/battle/skills/ground_trio_assessment/README.md)。全局旧基准先返回stale后，检查当前普通时间owner并另存本案的局部基准；没有直接改全局指纹。

固定160MP、无恢复、最多每激活一次。中心假定3个有效目标，伤害豁免失败、无抗性/护盾/溢出。以下伤害仅为骰子均值，不是正式命中期望。

| 7级 | 单次3目标直伤均值 | 40TU行动的复施间隔 | 320TU实际施放/MP/AP | 持久效果 |
|---|---:|---:|---|---|
| 黑曜石 | 52.5；全破甲94.5 | 40TU | 2次 / 110MP / 4AP | 无；破甲准备成本另算 |
| 冻雾 | 31.5 | 80TU | 4次 / 160MP / 8AP | 每次60TU，固定位置窗口覆盖240/320TU |
| 沙暴 | 21 | 120TU | 3次 / 150MP / 9AP | 每次80TU，固定位置窗口覆盖240/320TU |

冷却量化必须按实际行动间隔计算：例如黑曜石40TU冷却在30TU行动下要60TU复施；冻雾80TU冷却在30TU行动下为90TU。持续时间覆盖不等于保证控制到几次行动，场地位置、敌我移动与同刻先后都会改变收益。

没有 `docs/reviews/skill_power/` 同职责已校准锚点；现行火球、冷霜回响、熔爆、幻身术只作机制/角色对照，旧提案不作为价格标准。因此本案可以判断定位、规则闭合和数值取舍，**不能宣布整体平衡通过**。实施后先跑固定角色局部探针；需要强弱结论时再按用户授权运行专门的BattleSim。

## 8. 实施后的验收要求

每项定义0–7级、习得0级、5级封顶/晋升开放/7级封顶、描述格式、成长预算、每级门槛前一点/正好达到均需检查。运行生产JSON round-trip/schema/import，不能用诊断TRES替代。

黑曜石需无破甲/既有破甲/同技能不自铺破甲/状态到期/多目标混合、豁免成功/失败、抗性/免疫/护盾/击杀、preview和AI条件切换及缓存失效。

冻雾需实际移动支付、整条路径与分步命令去重等价、友军/飞行/传送/推拉、费用不足停在前格、足迹最大值、重叠/替换/取消/来源死亡/到期同刻、保存载入保持ground-contact规则。

沙暴需射手/目标在区内、线段穿区/绕区、多个有效足迹射线、重叠场地联合遮扰、点射/连击/法术攻击/近战/直接豁免、优势与已有劣势、友军副作用、归属去重、preview/AI不变异、过期和载入后射线缓存正确。

正式ground命令与auto/pending入口做一致性检查，动画沿新事实做四向/高差/遮挡/取消验证；冻雾/沙暴额外验证动画结束后场地仍存在、到期才消失。C#改后先build，再按实际runner执行聚焦回归；本案未执行这些未来测试，也未跑完整回归套件。
