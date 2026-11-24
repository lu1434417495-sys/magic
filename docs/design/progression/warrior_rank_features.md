# 战士1–20级晋升与职业特性

代码及生产内容核对：2026-11-16。原方案见[详细设计](../../proposals/progression/warrior_rank_traits_1_20_2026_11_15.md)，执行证据见[落地验证记录](../../reviews/2026_11_16_warrior_rank_features_validation.md)。

## 晋升门槛

每阶从上一阶连续晋升，选择一个已学、达到自身基础门槛、全职业历史未消费的技能。战士触发及计数要求Book学习来源、玩家学习来源、melee标签、未融合。入职需已学3项，其中只有本次触发项必须达到基础门槛并投影为核心，另两项可保持0级和非核心。目标R阶需R项合格战士核心，本次新触发可以计入普通核心数。

| 目标阶 | 合格核心至少 | 其中旧核心深修至少 |
| --- | ---: | ---: |
| 1–7 | 等于目标阶 | 0 |
| 8–11 | 等于目标阶 | 2 |
| 12–15 | 等于目标阶 | 4 |
| 16–19 | 等于目标阶 | 6 |
| 20 | 20 | 8 |

深修用core_max叠加require_previous_profession_promotion=true及min_skill_level=5表达：提交前已经是本职业核心、曾在本职业触发晋升，实际等级和当前有效上限均至少5且已满级。本次新触发、仅其他职业历史、临时投影核心不计入；原生3/3不计，旧核心3/5不计，5/5与7/7可计。原生5级封顶不因没有扩展窗口被排除。动态上限提高后下次晋升需补练，不回收已取得阶数。

ProfessionRuleService统一检查来源、归属、历史、等级和当前上限。ProgressionService.PromotionRequirements给晋升提示和职业页提供当前数、投影数及缺口。PreparePromotion先验证完整请求，再在副本追加历史，由CharacterManagementModule一次发布。

## 五项特性

rank_features通过严格JSON投影为不可变ProfessionRankFeatureDefinition；ProfessionRankFeatureRules从有效、非隐藏、正阶数职业派生ActiveProfessionFeature。特性不进入技能表、不占核心槽，没有技能等级或额外成长机会。

| 特性 | 当前效果 |
| --- | --- |
| 强健 | 1–4／5–8／9–12／13–16／17–20每阶固定增加2／4／6／8／12 HP及1／2／3／4／6体力上限；20阶累计128 HP、64体力。原有生命骰另算。 |
| 百战筋骨 | 1–7／8–15／16–20阶最多减1／2／3直接物理伤害；全程80TU一次、同根一次。普通减伤后护盾前取min(档位,floor(剩余伤害/2))，实际减伤才耗间隔。 |
| 武技节用 | 4／8／12／16／20阶合格主动近战核心的起手体力减5／10／15／20／25%；按来源职业归属，实际AP至少1，正费用向上取整且至少1；追加费用不折扣。 |
| 百战意志 | 8／12／16／20阶对frightened、dragon_frightful_presence、charm原有豁免加1／2／3／4；与已有状态／特性同类正加值合计取高，保留负面惩罚与优势劣势。 |
| 百战不屈 | 20阶每战一次；敌方正常主动攻击根及同步反应全部结束，本根直接攻击真实损过HP、根内未死亡、最终活着且HP≤35%时，恢复最多原始40 HP和40体力。HP受目标减疗禁疗；至少一项实回才耗次，不发起技能治疗／回复反应。 |

没有抗推拉特性。上限增长不补当前HP或战斗体力、不提高自然恢复率、不回写永久生命。旧warrior_toughness赠技及生产定义已删除，旧20%生命和50%体力恢复不再由当前定义投影；未新增旧档迁移或技能记录清理。

## 跨系统边界

- AttributeService消费活动特性，合入HP／体力固定modifier。
- CharacterManagementModule通过PassiveSourceContext提供同一列表；BattleUnitFactory刷新单位特性与核心归属，保留战斗账本。
- 报价、合法性、扣费、退款沿BattleRuntimeSkillTurnResolver；战斗豁免执行及概率预览共用BattleSaveResolver。
- BattleProfessionDefenseRules在护盾前结算筋骨，在RootSettled最终入口处理不屈。死亡序号覆盖同根死亡复活。
- BattleProfessionFeatureState拥有活动投影、核心归属、防御下次TU、已用恢复集合与死亡序号；clone、strict unit codec及AI mutation snapshot覆盖这些数据。新战斗新单位重置账本，职业／装备刷新不重置。独立预览不能耗真实次数。
- 人物页、职业页、战斗人物详情共享特性文字；晋升页展示下一阶培养差额，技能栏不出现五项特性。

连续20阶使用加速熟练度验证正式规则可达，不证明自然培养耗时或跨职业强度平衡。headless行为验证不代表原生界面视觉验收或BattleSim结果。
