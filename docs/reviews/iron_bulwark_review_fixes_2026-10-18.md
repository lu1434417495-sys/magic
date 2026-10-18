# 铁壁套装复核问题修复

日期：2026-10-18。范围：铁壁套装代码复核确认的五项问题、修复中发现的两处相关缺口，以及真实多击、连锁入口的防守事件回归。此前的实现与定向验收见[实施验收记录](iron_bulwark_implementation_acceptance_2026-10-18.md)。

## 修复与回归目标

| 问题 | 应保持的行为 | 必要回归 |
|---|---|---|
| 七个装备主动技能未进入 AI 候选 | 正式装备能力定义参与候选分类，沿正式预览决定合法性，再按实际防御或支援收益评分 | 从生产装备与技能建立 AI 可用技能和动作计划；七主动分别生成合法候选；无合法受益者时不产生虚假收益；实际 AI 决策与命令执行；评估不修改真实状态 |
| 防守预览覆盖特殊技能倍率 | 无关铁壁来源不改变技能原本的倍率、目标和衰减；真正生效的防守只改变对应伤害 | 贯阵一矢在无铁壁、无关项链、目标具有有效防守三种状态下的正式预览；逐目标倍率和衰减 |
| AI 防守评分把豁免固定为 10 | 豁免成功、失败以及重掷后的状态和概率分别结算，再汇总生命损失与致死概率 | 半伤豁免与减伤组合；部分分支致死不得标为稳定必杀；重掷次数、代伤、恢复及多目标分支；评估不使用生产 RNG 或修改真实状态 |
| 牺牲缓冲跳过原目标的受伤状态解除 | 原目标实际受到护盾或临时生命伤害时正常解除睡眠；全部伤害转移且原目标未承伤时不误唤醒 | 全护盾吸收、部分护盾后代伤、原目标完全未承伤三个分界；解除状态结果及清醒后继状态 |
| 掩护取消命中保留首次冲锋机会 | 首次近战尝试仍消费冲锋机会；掩护继续取消该次命中且不伪造闪避或未命中奖励 | 冲锋机会与掩护共存，首次被取消后再次攻击不获得冲锋附伤 |
| 追加复查：掩护后 AI 仍计入附带控制收益 | 全部命中被掩护取消时，伤害及同次附带状态／位移收益一起取消；零入血本身不等于控制被取消 | 带伤害与倒地的命令，在掩护和无掩护场景分别评分；真实预备与状态不被预览消费 |
| 追加复查：无关防守来源阻断原装备附伤预览 | 防守投影未实际改写伤害范围时，继续执行既有装备附伤投影 | 真实雷弓附伤在无关铁壁项链存在与不存在时范围一致，并保留额外伤害骰 |
| 原多击测试只验证编号分配 | 正式技能执行器为每击或每跳建立独立防守事件，一次性准备只在合格事件中消费 | 通过真实技能命令进入重复攻击和连锁生产者，验证事件与消费边界 |

## 验证记录

当前代码 `dotnet build magic.csproj` 完成，退出 0，0 警告、0 错误，13.88 秒。此前 19 项通过记录不计入本轮结果。

以下铁壁 11 项与防守 AI 1 项均已完成，按每个 runner 的最后一次完整执行计，退出均为 0。运行参数统一为 `--fail-on-output-error --lifecycle-correctness --log-file <外部临时日志路径>`；生命周期报告均为 `failures=0`、`barrier_skipped=False`。

| 范围 | 已执行 runner |
|---|---|
| 正式 AI 出手与伤害概率 | `run_iron_bulwark_ai_action_regression.cs`、`run_equipment_defense_ai_damage_projection_regression.cs` |
| 伤害、主动、被动与多击事件 | `run_iron_bulwark_damage_contract_regression.cs`、`run_iron_bulwark_active_skills_regression.cs`、`run_iron_bulwark_passives_regression.cs`、`run_iron_bulwark_occurrence_regression.cs` |
| 特殊攻击与 HUD | `run_iron_bulwark_linear_preview_regression.cs`、`run_iron_bulwark_special_preview_regression.cs`、`run_iron_bulwark_hud_regression.cs` |
| 内容、获取与次数写回 | `run_iron_bulwark_content_regression.cs`、`run_iron_bulwark_acquisition_regression.cs`、`run_iron_bulwark_usage_writeback_regression.cs` |

下列相关通用回归 15 项也全部完成，退出均为 0，生命周期检查通过。本轮合计 27 个不同 runner 通过，最终无失败项；未将早前失败后修正的执行结果重复计数。

| 范围 | 相关 runner |
|---|---|
| 通用 AI | `run_battle_ai_skill_affordance_classifier_regression.cs`、`run_battle_ai_runtime_action_plan_regression.cs`、`run_battle_ai_score_save_probability_regression.cs` |
| 既有特殊攻击 | `run_archer_breach_barrage_regression.cs`、`run_warrior_phantom_through_regression.cs`、`run_mage_force_lance_regression.cs` |
| 装备共享契约 | `run_equipment_save_modifier_regression.cs`、`run_equipment_ability_preview_integrity_regression.cs`、`run_equipment_direct_effect_bonus_dice_regression.cs`、`run_equipment_fatal_intercept_runtime_regression.cs` |
| 晨光冲锋 | `run_dawn_paladin_set_regression.cs` |
| 连击与随机连锁 | `run_fixed_repeat_attack_execution_regression.cs`、`run_repeat_attack_decay_multiplier_regression.cs`、`run_prismatic_random_chain_breaker_preview_regression.cs`、`run_battle_ai_random_chain_behavior_regression.cs` |

单项复跑方式：`python tests/run_regression_suite.py --pattern <runner文件名> --fail-on-output-error --lifecycle-correctness --log-file <外部临时日志路径>`。更改 C# 后须先执行上述 build。

测试证据的关键约束：七主动从生产装备进入动作装配、合法性预览、评分和正式 AI 提交；多击／连锁探针调用真实伤害解析器，只统计非预览事件；附伤反例要求正式雷鸣弓实例先激活生产能力，且无铁壁对照确实含有额外伤害骰。覆盖睡眠、冲锋、掩护控制的断言均包含相应正反场景。

真实项链实例的 8 目标、每目标 2 次豁免检查中，峰值为 4 个分支、48 次伤害包结算，单次诊断约 324 毫秒；同时验证正式 HP 与每日次数未被预览改写。该数字用于检查独立目标分解是否生效，不作为性能基准结论。

三位子代理分别复核 AI 完整调用链、伤害包与机会消费、特殊预览与概率状态；最终只读复查未发现这次修复范围内的新可执行问题。

`git diff --check` 退出 0，仅提示既有文件的 CRLF 规范化；未跟踪文件检查未发现临时媒体或日志进入改动集。本次外部临时日志在核对并将结果记录于本文后清理。

本次不改变套装数值、获取方式或存档格式；不扩展完整暴击概率树、站起检定优势或专属图标。完整玩家流程、仓库全量回归与性能基准不属于本轮通过结论。

伤害期望仍以普通命中为条件；这次补齐的是豁免成功／失败、有限优势及失败重掷的状态分支。低命中率连击中“前段未命中、后段才消费准备”的完整命中概率树，以及其他装备概率性保命的联合分支，仍沿用现有 AI 近似，不属于此次精确概率结论。八／十件群体减伤继续要求穿戴者在同次合格受击集合内，十件的友方 AC／控制免疫光环不改变此条件。
