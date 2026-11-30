# 锁链契约·赏金猎人当前实现

> 状态：`Current / Implemented`，生产内容、专项/相邻回归与受控原生HUD验收通过。
> 核对日期：2026-11-05。设计来源：[v3 方案](../../proposals/inventory/bounty_hunter_set_detailed_design.md)。

## 内容与定位

`bounty_hunter_set` 为十件世界唯一套装，阈值为 2/4/6/8/10。主用控制型战士，近战盗贼可用，普通远程武器也能积累和兑现；不设穿戴职业限制。静态合计 AC +9、HP 上限 +80、体力上限 +20、移动容量 +2。买价合计 116000，基础卖价合计 58000；装备体力上限变化不恢复当前体力。

生产入口为 `data/configs/json/` 下 `items/gear_sets/traits/equipment_abilities/bounty_hunter_set.json` 及 `skills/equipment_bounty_hunter.json`。普通图标复用已注册素材，无本套专属新美术。十个物品实例由新世界唯一池生成，获取候选要求主角最高单职业 rank ≥12，不把多职业等级相加。当前职业生产配置最高 rank 为20；受控 rank 11/12 探针不表示自然 12–20 级获取、构筑或平衡旅程已经验收。

## 玩家规则

| 阈值 | 已接入行为 |
|---:|---|
| 2 | 生存检定 +3、感知检定 +2 |
| 4 | 1 AP、6 格、300 TU 的个人标记，无次数限制；对标记的武器命中候选 +1 |
| 6 | 每主动武器根首次合格命中追加 1/2/3D6 穿刺；开启目标绑定的缉捕 P=0–3 |
| 8 | P≥2 时命中候选 +2，基础包升级为 2/3/4D6；抵御可观察的本人标记敌人时条件 AC +2 |
| 10 | 完整收网耗 3 点，追加 8/10/12D6；简式耗 2 点、要求 HP≤50%，追加 4/5/6D6；共享每战两次、每目标一次 |

骰数和工具 DC 均取人物等级 1–10 / 11–16 / 17–20，接受命令时冻结。两个戒指的 rooted/低于30%HP 候选与套装候选共用替换组，取最高值；它们不产生缉捕，也不能替代八件/十件门槛。

本人正常主动武器根的原生主伤害实际扣除标记目标 HP，每正常行动最多 +1。本人主动根新建或实际延长自己的 rooted 来源贡献，每目标每战最多 +2；队友施控和仅装备补伤扣 HP 均不计。根与同步反应排空后一次提交事实并 clamp，满池仍消耗首次收入额度。收网根全部子动作都不生产缉捕。

基础包每根一次，首段落空可由后段领取。收网随合格单目标武器命令支付，不加原攻击以外的 AP；只作用于预选目标首个原始武器阶段，首段落空、取消或拦截后不移到后段。进攻使用支付前 P，条件 AC 立即读取扣点后的实时 P。报价保存目标、MarkEpoch、P、模式、成本及等级骰数；失效报价拒绝执行，不重定价或切换模式。

只有有效收网首阶段的原生或合并补伤造成最终击杀、且本人观察到死亡，才在根后生成免费转标票。致死拦截、复起、非致命战败和后段击杀不授票。转标仍需6格可见存活敌人，0AP、新目标P0，沿原标记绝对期限，且最迟在紧接的下一正常行动结束前使用；不恢复次数、AP或收入额度。

单件工具沿正式状态/豁免/观察链：

| 工具 | 成本与效果 |
|---|---|
| 缚索 | 1AP、2格、每战2次；敏捷 DC17/19/21，失败 rooted 60TU |
| 追踪网 | 2AP、3格锥形、每日1次；同档 DC，失败 rooted 60TU |
| 赏金之眼 | 1AP、每日1次；SeeInvisible 半径4格、120TU，受观察与遮挡规则约束 |
| 锁链镣铐 | 1AP、1格、每日1次；敏捷 DC19/21/23，失败 rooted 120TU |

工具的 rooted 成功贡献保留到期或解除，不因施加者卸装/死亡清除；反隐来源则随项链或来源失效移除。单件用量归实际装备实例。

## 状态与执行所有权

`EquipmentHuntProfileDefinition` 经严格 DTO、ImportModel、验证及 immutable projection 发布。新增字段覆盖容量、收入、控制状态、进度门槛、两档成本/骰数、捕获限额、首阶段和转标窗口。通用 `save_dc_mode=character_level` 经 `CombatEffectDefinition` 与 `BattleSaveResolver` 消费，不使用具体套装 ID 分支。

`BattleHuntProgressState` 位于 `BattleEquipmentTemporalState.HuntProgress`：当前目标、P、MarkEpoch、期限及战斗收入/捕获记忆由佩戴者和逻辑组持有。换标、到期、死亡、失去四件/六件按门槛清理当前投入；同一有效目标付费续标保留P与epoch。失去八件/十件只关闭相应能力，不清六件仍持有的P。换实例和锚点不刷新本战记忆。

`BattleHuntRootPlan` 与 `BattleRootDamageCommandState` 冻结接受时目标、等级、P、行动序号、收网报价、首阶段身份和待兑现事实。`BattleSkillExecutionOrchestrator.Hunt` 接入原费用事务；延迟命令通过 `SkillCostTransaction` 保存计划和等级。伤害与状态提交生成事实，`BattleEquipmentHuntRules` 在根后结算；`BattleRuntimeModule.Hunt` 冻结死亡时观察资格并发布转标。

detached 单位、根和 pending cast 分别深复制可变容器。`BattleUnitState.Codec` 的 detached 诊断字段、伤害分支签名及 AI mutation 投影包含进度、记忆和待执行计划。本套战斗状态不新增世界存档字段；仅装备实例原有日额度参与战后写回，不保存敌人 ID 或缉捕池，也不向旧世界补发实例。

## 预览、AI 与展示

`BattleSkillExecutionOrchestrator.HuntPreview` 通过正式 detached 防守/伤害分支计算收网总期望及相对普通攻击的增量，保留首阶段限制、原生盾/减伤和实际 HP 上限。查询不消费真实状态或 RNG。

`BattleAiHuntCapturePolicy` 在已有合法攻击候选后比较两档 canonical preview，评分补入实际增量，并计入进度、失去压制及有限次数的机会成本；普通攻击已足以击杀时保留收网。评分缓存包含人物等级与个人标记/P/epoch，避免 P1→P2 使用旧估计。该费用评分是当前启发式，未作 BattleSim 权重校准。

`GameRuntimeBattleSelection.HuntCapture` 保存玩家看到的不可变报价；取消、换角色/技能/目标清理选择。`BattleMapPanel.HuntCapture` 使用独立选择器，普通近战、远程与武器技能共用。HUD 显示P、两类收入额度、条件AC、剩余次数、同目标记忆及支付后P/AC；隐藏猎物不通过简式选项泄露HP或位置。

## 验证与限制

2026-11-05 实跑结果：`dotnet build magic.csproj --no-restore -v minimal` 成功，0警告/0错误；七个本套专项与十个相邻回归均最终成功，退出码0、lifecycle failures=0。回归使用 `tests/run_regression_suite.py --pattern <runner> --fail-on-output-error --lifecycle-correctness --test-timeout-seconds 180` 串行执行。重点 runner：

- `run_bounty_hunter_content_regression.cs`：生产定义、成员、阈值与严格字段。
- `run_bounty_hunter_acquisition_regression.cs`：唯一池、rank门槛及实例转移/保存。
- `run_bounty_hunter_resource_refresh_regression.cs`：实际穿脱后的资源与状态生命周期。
- `run_character_level_control_dc_regression.cs`：人物等级分档与接受时等级冻结。
- `run_hunt_capture_v3_regression.cs`：进度、报价、根结算、真实收网击杀/转标、多段首失后中，以及生产长弓蓄力的支付/恢复、等级与报价冻结、标记到期不退款。
- `run_bounty_hunter_ai_regression.cs`：canonical增量、有限资源取舍、缓存及mutation诊断。
- `run_bounty_hunter_hud_regression.cs`：玩家选择、过期报价、远程入口与隐藏目标。
- `capture_bounty_hunter_native.cs`：正式 BattleMapPanel 的受控4K渲染场景。

十个相邻回归为 `run_equipment_hunt_regression.cs`、`run_blood_moon_retarget_regression.cs`、`run_battle_status_source_contribution_regression.cs`、`run_equipment_source_status_lifecycle_regression.cs`、`run_equipment_source_bound_status_cleanup_regression.cs`、`run_normal_weapon_hit_bonus_ledger_regression.cs`、`run_normal_weapon_hit_bonus_runtime_regression.cs`、`run_attack_policy_parity_regression.cs`、`run_battle_unit_state_schema_contract_regression.cs`、`run_content_json_schema_export_regression.cs`。其中两个既有夹具分别对齐当前canonical来源key和真实攻击检定事实，保留清理/反击语义断言，没有放松生产门禁。

严格 schema 已从当前DTO正式导出并通过字节一致性回归；装备能力contract codegen检查13个生成文件一致。

原生 `godot --path . --script tests/battle_runtime/presentation/capture_bounty_hunter_native.cs` 使用 Godot4.6.2 Vulkan/Forward+，退出码0、lifecycle failures=0。四帧实际图像均断言3840×2160，并逐帧检查P0、P3压制、已选简式的支付后P/AC报价、真实支付后P1/本目标已用/条件AC消失；两档选择可用由原生控件断言覆盖，文字换行与控件均在视口内。它使用正式BattleMapPanel与生产内容，但P/HP、装备与敌人布置为受控夹具，不是自然获取或整场战斗E2E。截图和瞬时日志已检查；本轮精确范围清理被自动审批策略拒绝，尚留在本轮外部临时任务目录，未进入仓库。

未执行 BattleSim、完整例行套件或自然 rank12–20 获取 E2E。设计静态伤害量级和通过回归均不等于最终平衡通过。
