# 锁向与影缝

状态：当前实现。内容入口为 `data/configs/json/skills/warrior_11.json` 的影缝；本机制不按技能 ID 分派。

## 规则与内容

`CombatEffectDefinition.LockFacing` 表示限制防御朝向，`ConsumeAfterNormalTurn` 使用现有正常行动结束消费链；`CombatStatusReapplicationPolicy.IgnoreWhileActive` 表示同一状态有效期间忽略重施。JSON / Resource 诊断投影、不可变 Definition、校验、状态 clone / strict codec 与只读视图均保留相应字段。`facing_locked` 是可驱散负面状态，不跳过行动、不阻断读条、不因普通伤害解除。

影缝要求匕首或短剑、固定相邻1格、1AP，使用一次正常武器命中检定。伤害为 W+1D4，3级起 W+1D6；体力0–1级22、2–3级20、4–5级18；冷却0–4级80TU、5级60TU。0与1级战斗数值相同，按批准版本保留。使用现有侧面AC−1 / 背面AC−2，技能不追加背击伤害。

命中后目标存活才施加锁向，护盾全吸收不自动阻止状态；伤害和状态共用本次命中，不另投豁免。`BattleStatusApplicationRules` 在无豁免时仍查询 `facing_lock` 精准免疫，并拒绝有效状态的重复提交。状态未新增就不写本次状态结果，因而不会增加熟练度或播放成功施加特效。已有睡眠/麻痹免疫不会自动变成锁向免疫。

影缝与影袭共用 `BattleSkillLineOfSightRules` 的占地、墙边和地形射线判定，影缝在付费前验证；其他历史单位技能的视线语义未作批量变更。AI 后续攻击投影复用正式目标验证器，不因 `RequiresLos` 独立追加墙体检查；该字段的具体门禁继续由技能执行路径拥有。分层效果屏障继续走正式 barrier preview / execution。此规则不新增隐身或迷雾系统。

## 朝向与生命周期

`BattleFacingRules.IsFacingLocked`、`ResolveRequestedFacing` 统一限制规则朝向，移动、冲锋、主动攻击和结束选向均消费它。`IsFacingSelectionBlocked` 统一判断锁向及既有硬控。raw `SetFacing` 保留初始化、clone、精确还原用途。

- 目标仍能移动、攻击、施法及选择身后的合法目标；目标合法性不依赖是否能转向。
- 锁向至目标下一次正常行动结束，或80TU到期，先到者解除。正常结束时先判断是否允许选向，再消费状态，不补发一次免费选向。
- 提前到期或净化后可正常选向；被硬控跳过的激活不消费正常行动结束标记。时间静滞沿现有状态时钟冻结。
- 反应在目标当前行动中施加时，该次正常结束就会消费。重复命中仍造成伤害，但不刷新持续时间或替换防御方向。
- 攻击过程中遭反击仍按真实防御朝向判定，动画临时方向不参与命中规则。

## 预览、培养与 AI

canonical skill preview 经共享状态应用门禁公开 `LocksFacing` / `ConsumesAfterNormalTurn` 条件摘要；预览不修改方向、状态或 RNG。HUD 显示剩余TU与正常行动结束条件，锁定时不提供自由选向入口。

事件熟练度使用 `status_applied/per_target_rank`，真实新增状态时普通/精英/Boss奖励1/2/3；落空、免疫、重复、直接击杀不产生这笔事件奖励。独立评级等来源不变。曲线为 `[40,60,100,150,210]`，0→3累计200，0→5累计560。上限3→5、basic成长预算60；对应晋升提交时一次领取敏捷成长进度40、意志20。

`BattleAiScoreService.FacingLock` 不增加泛化硬控分，比较目标正常防御选向与保留当前方向后，其他友军下一次可支付攻击的 canonical 命中/伤害差。`projected_skill_target_allowed_callback` 经 runtime 复用目标验证、共享视线和分层屏障预览，正式 decision context / score adapter 均绑定并在清理时释放。

该估值固定当前站位，每名其他友军最多选一次攻击，只计目标下次行动之后、再次行动之前且在80TU内的机会；同TU次序不确定时不估。免疫、已锁定、预计击杀、仍受硬控不能选向或没有有效友军攻击时为零。既有 `DamageWeight` 对 `estimated_facing_lock_follow_up_damage_basis_points` 计分；该事实进入 trace、fingerprint、decision clone。它不预测移动、净化、玩家未来选向或多回合最优策略。

## 表现事实

`BattleMeleeStrikePresentationCapture` 在正式单体技能、重复攻击、即时武器反应、路径攻击及地面攻击结算处捕捉 detached 接触快照。影缝由 typed `LockFacing` 效果选择短刺样式；锁向者其他攻击使用普通攻击样式。`BattleActionUnitSnapshot.FacingLocked` 与真实 `Facing` 始终独立于 `AttackFacing`。

`BattleMeleeStrikePresentationPlayer` 临时转动人物贴图，防御脚标保持锁定方向，收招恢复事实中的真实方向；`BattleBlinkStrikePresentationCapture` / 影袭播放器遵守同一原则。连击由自己的阶段事实聚合内部攻击表现，锁向者在每段结束与最终收招恢复真实方向，下一段开始再临时转身。实际新增锁向且接触时仍存活才播放针线收束；方向标记随 token 移动。真实快照从锁定变为解锁时播放短暂松线淡出，取消及销毁立即清理。

移动事实携带每步真实朝向和锁向标记，播放器不再从路径推断防御方向。表现只读事实，不回写战斗状态。

## 回归入口

- `tests/battle_runtime/skills/run_shadow_stitch_content_regression.cs`：数据、schema、状态结算、熟练度、视线与预览。
- `tests/battle_runtime/skills/run_shadow_stitch_facing_regression.cs`：四向、反向攻击/反击、移动、冲锋、正常结束、到期、净化与硬控。
- `tests/battle_runtime/ai/run_battle_ai_facing_lock_regression.cs`：有界机会、零收益边界、trace与只读性。
- `tests/world_map/runtime/run_shadow_stitch_presentation_regression.cs`：原生720p / 4K动作、方向标记、解除与清理；截图目录由 `MAGIC_SHADOW_STITCH_CAPTURE_DIR` 指定。

构建和具体运行证据见[影缝实现验证记录](../../reviews/shadow_stitch_2026-09-19.md)；以上入口不代表已执行全量回归或平衡模拟。
