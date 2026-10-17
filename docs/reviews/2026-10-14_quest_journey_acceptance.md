# 任务、首名队友与区域战斗验收记录

日期：2026-10-14。当前共享工作区的定向修复与验证记录，未运行全量例行套件。

## 落地范围

- 保留篝烟灶村长接《初阵》的开场。原目标仍为累计击败三只狼，起始狼群每场两只；没有改成固定的一场战斗。
- 37 个生产任务明确地域归属，展示、接取、提交和领奖检查实际世界、聚落模板、抵达位置及发布者服务。领奖失败或写盘失败可回滚。
- 角色奖励收件人接到正式主角 `player_sword_01`。《初阵》仍为 50 金与基础 80 重击熟练度；默认普通人类受“人类多才”影响实际增加 160。《狼群首领》仍为 150 金与格挡解锁，须通过角色奖励面板确认。
- 首名队友艾琳通过实际佣兵工会或城市酒馆的招募服务支付 80 金加入。救援不解锁招募，也不使被救者入队。招募保存成员、上阵/替补、金币及装备实例序号，并支持失败回滚。
- 《失踪的孩子》沿既有狼群首领前置，增加任务锚点内的真实救援；保留两份月蕨提交和原奖励。《边境巡逻》要求至少两名可参战上阵成员，保护斥候坚持 200 TU。
- 《裂隙封印》保留两只雾魔兽和一名织雾者击杀目标，增加明确命名的区域首领及专属锚点胜利。必须首领与全部敌军均被击败，胜利永久清除该锚点并保存。
- 实机发现并修复：救援点击被默认技能抢占；非击杀胜利事件的空 `StringName` 导致存档异常。另修复招募时根世界旧装备序号覆盖会话新序号的问题。

## 编译与定向验证

`dotnet build magic.csproj` 最终退出 0，0 警告、0 错误。严格 JSON 离线验证：quests 37 条、battle_encounters 14 条、recruitment 1 条，均无诊断。相关 schema 导出/检查通过；离线检查只证明各域内容合法，运行时跨域关系另由回归和实际场景加载验证。

以下 17 个不同的定向 headless runner 最终均 PASS、退出 0；初次发现的失败已修复并重跑受影响项。这不是一次全量套件结果：

| 范围 | runner 文件名 |
| --- | --- |
| 任务内容 | `run_quest_content_validator_typed_regression.cs`、`run_quest_accept_requirement_evaluator_regression.cs`、`run_quest_listing_scope_rules_regression.cs` |
| 遭遇进度 | `run_quest_encounter_success_content_regression.cs`、`run_quest_encounter_success_progress_regression.cs`、`run_quest_battle_encounter_content_regression.cs`、`run_battle_quest_progress_event_builder_regression.cs` |
| 任务入口与事务 | `run_npc_quest_offer_regression.cs`、`run_quest_accept_encounter_binding_regression.cs`、`run_settlement_persist_failure_rollback_regression.cs` |
| 招募 | `run_recruitment_service_regression.cs`、`run_recruitment_transaction_regression.cs` |
| 战斗目标与输入 | `run_battle_rescue_escort_objective_regression.cs`、`run_battle_defense_objective_regression.cs`、`run_battle_boss_objective_regression.cs`、`run_battle_objective_click_priority_regression.cs` |
| 任务界面 | `run_quest_journal_window_regression.cs` |

首领回归包含“首领先死，仍须消灭剩余敌军”；救援输入回归包含默认技能与目标交互竞争，以及显式选中技能仍优先。遭遇进度回归包含保存往返。E2E Python 工具的 32 项测试通过。`git diff --check` 无错误。

## 原生窗口验证

环境：Godot 4.6.2 Mono，Vulkan Forward+，NVIDIA GeForce RTX 5090 D v2。所有存档均隔离于本任务临时目录，没有使用玩家存档。

| 验证 | 已执行结果 | 证据边界 |
| --- | --- | --- |
| 村长领奖与熟练度 | PASS，退出 0，无错误输出。Enter 打开村庄，点击村长、“谢谢。”，获得 50 金；真实奖励窗口显示基础 80，确认后实际熟练度 +160，奖励队列清空，保存回读保持 | 1280×720。预先注入《初阵》3/3 待领奖状态和实际村庄位置；不代表前两场自然战斗完成 |
| 格挡技能获取 | PASS，退出 0。真实奖励窗口确认格挡，战斗单位投影可用，保存回读保持 | 1280×720。预先注入狼王目标完成，在实际老猎人据点调用生产领奖命令；未通过老猎人按钮完整操作。保存回读在同一进程的新会话内进行 |
| 首名队友招募 | PASS，退出 0，无错误输出。生产招募窗口两次点击确认，扣除 80 金，队伍窗口显示艾琳及两名上阵成员 | 1280×720。受控城市 footprint、生产目录和 UI；通过命令打开面板，没有自然从村庄步行抵达城市。实际位置限制和失败回滚另有定向回归 |
| 救援 | 三进程 3/3 PASS、各退出 0。实际委托板接取、进入任务锚点、移动并点击孩子、正常胜利、任务遭遇目标 1/1；新进程读档后进度及锚点清除保持 | 3840×2160。显式准备 `small` 章节存档，两人职业阶位 2，使用正式熟练度和晋升服务、默认装备。月蕨尚未提交，因此整个支线仍进行中 |
| 防守 | 三进程 3/3 PASS、各退出 0。双人保护斥候，达到生产 200 TU 目标，任务待交付；新进程读档保持结果 | 3840×2160。同类受控章节存档，两人职业阶位 2。非自然新档成长验证 |
| 区域首领与世界变化 | 三进程 3/3 PASS、各退出 0。实际委托板接取、世界输入进入战斗，正常击败两只随从及裂隙织雾者，目标齐全、任务待交付、地图锚点永久清除；新进程读档保持 | 3840×2160。受控章节存档，两人职业阶位 4，正式成长服务、默认装备。没有强制胜利或注入战斗目标进度；未在本段验证后续回城领奖 |

已检查上述原生截图中的任务、奖励、队伍及地图状态。按仓库要求尝试清理本任务临时截图、日志、脚本和隔离存档，但删除操作在执行前被自动审批以 `blocked by policy` 拒绝，没有进一步理由；未改用其他渠道绕过拒绝。两个目录仍保留，后续只应清理这两个确切的任务目录：

- `%TEMP%\magic-animation\quest-journey-20261014-080946`
- `%TEMP%\magic-animation\qj-efa1b78c`

这些文件不在仓库变更集内，未触及玩家存档；本记录是持久验收摘要。

## 尚未通过的自然开场

`quest_opening_journey` 固定种子 39208，完整原生 UI 路径：新建 test 存档 → 村长接取 → 第一场狼群胜利、进度 2/3 → 回村休整至 28/28 生命 → 第二场自然狼群。

第二场主角阵亡，runner 退出 1，生命周期正常结束。该场重击尝试 5 次、命中 0 次；普攻命中 1 次、共造成 3 点伤害；承受 28 点伤害、击杀 0。因此不能声称“新档一路完成《初阵》领奖”或“完整主线已实机通关”。这是当前输入策略和固定随机流下观察到的失败，单次结果不足以推出整体平衡结论。本次没有为取得 PASS 更改种子、命中率、敌人数值或强制胜利。

此外，现有 `test` 生成配置把整张地图的挑战评级限制在 2，不能承载后续高级任务锚点；救援、防守、首领使用明确标注的受控 `small` 章节存档，不把分段成功包装成新档连续流程成功。

## 重跑入口

先执行 `dotnet build magic.csproj`。定向回归按上表文件名选择，应用 E2E 的场景与隔离存档规则见 [tests/e2e/README.md](../../tests/e2e/README.md)。例如：

```powershell
$questCapture = Join-Path $env:TEMP "magic-animation\quest-acceptance-recheck\captures"
python tests/run_e2e_suite.py --scenario controlled_rescue_objective --scenario controlled_defense_objective --scenario controlled_boss_objective --native --capture-dir $questCapture --test-timeout-seconds 900 --fail-on-output-error --stop-on-failure
```

独立原生 runner 为 `tests/world_map/ui/run_quest_skill_reward_native_regression.cs` 和 `tests/world_map/ui/run_recruitment_native_regression.cs`，应使用隔离用户目录启动非 headless Godot；不能直接使用玩家存档目录运行。
