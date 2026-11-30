# 人类开局奇遇

更新：2026-10-15。实现来源为已确认的[设计方案](../../proposals/progression/human_starting_boons_design.md)。以下记录当前内容与代码合同，强度尚未经过长期实战平衡验证。

## 玩家规则

仅新游戏的人类主角在最终确认时额外获得一次奇遇。出生幸运决定唯一奖励池，每池三项等概率抽取一项。六种人类出身共用奖励池，保留原有出身效果与全来源熟练度翻倍。

| 重掷次数 | 出生幸运 | 档位 | 三选一随机奖励 |
|---|---:|---|---|
| 0 | +2 | 传奇 | 涅槃之心项链、灰烬之戒、烈焰披风之一 |
| 1–9 | +1 | 奇缘 | 0级金刚不坏、星刃终裁、百影终舞之一 |
| 10–99 | 0 | 佳遇 | 攻击检定+1、移动点容量+1、闪避AC+1之一 |
| 100–999 | -1 | 转机 | 生命上限+6、0级后撤步、0级战斗恢复之一 |
| ≥1,000 | -2至-6 | 平凡 | 皮革护帽、斥候护符、80金币之一 |

首次六维生成不计重掷；之后每个完整结果均计数。自动筛选在下一次将降低出生幸运时暂停，再次点击才跨档。取消、重新打开、切换种族/出身/年龄/世界预设不重置RAW与重掷次数。仅预览当前池，保存成功后才显示抽中的结果。非UI建档沿用配置中的出生幸运；未提供重掷次数不解释为接受首组属性。

属性页显示当前档位及下一次幸运下降边界。最终确认页列出当前池的三张只读奖励卡，注明各自1/3概率与技能消耗、配套支持或装备信息；效果短文来自奇遇内容的 `effect_summary`，费用、槽位、卖价和套装阈值仍读取正式定义。点击进入世界才抽取一次。保存成功后弹窗展示结果，人物详情的“奇遇经历（当时获得）”保留历史记录，出售装备、花掉金币或遗忘技能不会把历史改写为当前持有效果。

技能均以0级、非核心、零熟练度授予，再按原规则成长。仅配置了入门豁免的金刚不坏跳过初次属性和成就要求，其他前置、核心、晋升和成长规则保留。奇遇技能先授予，普通随机初始技能排除已学技能。

星刃终裁配套初始斗气上限65、每个世界日恢复65；百影终舞为75/75。恢复封顶于当前有效斗气上限，奖励技能遗忘后停止此恢复，没有每日斗气上限增长，也不在读档或战斗开始时回满。保留随机初始技能对应的主手武器；若主手不是铁制匕首，另放一把铁制匕首到队伍背包，可在装备近战武器后使用绝技。

凤凰套装单件从世界唯一储备转出原实例，保留完整能力与出售/转交规则，不额外铸造。普通装备满耐久直接穿入空槽。金币只加一次。人物特性按character来源保存，生命上限+6不烘焙进基础生命，创建结束按最终有效上限满血。后续幸运或种族变化不重抽、补发或收回奖励。

## 状态与内容所有者

- `data/configs/json/starting_boons/human.json` → strict DTO/导入校验 → `StartingBoonDefinition` → `ContentSnapshot.StartingBoons`。固定奖励种类为trait/skill/equipment/gold；未知字段、非法档位、非0初始技能等级、缺失引用和不足一次施放的斗气支持均拒绝。四项新特性位于独立的 `traits/human_starting_boons.json`。
- `LoginScreen` 持有 plain `CharacterCreationDraft` 与 `SealedNewGameSubmission`。窗口是投影，不能指定奇遇ID/档位/随机种子。校验通过后封存输入，抽取一次；封存后的失败只允许重试同一提交。
- `GameSession.CreateNewSaveCore` 先准备身份与世界唯一池，保存授予前快照，再抽奖。准备失败从相同快照重建，已解析的初始技能/MP随机结果缓存；保存失败保留完整候选快照，重试不再授予奖励。失败回滚当前运行态，不回滚登录持有的封存提交。保护范围为同一登录进程。
- `GameSession.StartingBoons` 负责授予；`CharacterTraitService` 的建卡属性投影纳入已有character特性；`ProgressionService.LearnStartingBoonSkill` 只拥有明确的初次学习豁免。
- `StartingBoonResourceSupportService` 经 `GameRuntimeFacade` 注入 `CharacterManagementModule`，复用 `ApplyDailyPracticeGrowthTyped` 的世界日结算。
- `PartyMemberState.StartingBoon` 保存不可变凭据：draw_id、tier_id、boon_id、birth_luck_at_draw。正式plain存档、复制、解码均接通。凭据是历史，不用于恢复花掉的金币、售出的装备或遗忘的技能。凭据自存档 v29 起保存。正式读取校验当前存档版本和内容引用。

## 验证入口

- 内容：`tests/progression/schema/run_human_starting_boon_content_regression.cs`
- 凭据与恢复：`tests/progression/core/run_starting_boon_state_regression.cs`
- 十五项授予/保存读回/失败重试：`tests/progression/core/run_starting_boon_creation_regression.cs`
- 建卡草稿/随机边界：`tests/world_map/ui/run_human_starting_boon_creation_draft_regression.cs`
- 人物详情历史展示：`tests/world_map/ui/run_party_character_details_regression.cs`
- 原生预览：`tests/world_map/ui/capture_human_starting_boon_creation_preview.cs`，捕获目录必须在仓库外；截图检查完删除。

运行结果以本次交付说明为准；这些入口不是长期战斗平衡或完整玩家旅程通过的声明。
