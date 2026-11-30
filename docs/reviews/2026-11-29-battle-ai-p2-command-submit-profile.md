# P2 6v40 命令提交与整场循环分段复测

原配对的提交 **+4.18 s** 和两段之外 **+2.07 s** 在两轮分段复测中都没有重现。两轮各比较两个种子，两侧执行的 **2,551 条 AI 指令逐条一致**，终局胜方、TU、迭代数和单位摘要与原配对一致。下一处优化优先看 `BattleConcealmentService.RefreshObservations`。细探针测到它消耗 P2 后提交时间的 **63%**，也是命令提交和时间轴推进共同调用的热点。

## 原值复核

| 配对 | 采样顺序 | 整场合计前 → 后 s | 选招 Δ s | AI 提交 Δ s | 区间外 Δ s |
|---|---|---:|---:|---:|---:|
| 原配对 | 前 → 后 | 121.936 → 126.921 | −1.27 | +4.18 | +2.07 |
| 提交和循环分段 | 后 → 前 | 131.613 → 122.713 | −4.31 | −3.79 | −0.80 |
| 装备钩子和观察刷新细分 | 前 → 后 | 134.717 → 128.121 | −3.44 | −2.84 | −0.32 |

原配对用 P3 的 `decision_wall` 和 `issue_ai_command`，区间外为整场耗时扣除两段。新增两轮的表项用嵌套探针，分段之和与探针整场计时闭合。每侧与对应 P3 计时边界的差在 0.02 s 内。细分轮的两侧，种子 16811 整场 68.848 → 64.977 s，种子 16812 整场 65.869 → 63.144 s。[原配对](2026-11-29-battle-ai-p2-preview-performance.md)

每轮每版本每种子各一次实测。两轮分别比较相同探针的 P2 前后，绝对耗时包含探针开销。细分轮进程 CPU 合计 144.44 → 136.53 s，GC 停顿 34.62 → 33.45 s。旧轮只有聚合区间，现有采样无法给它的两项增量回填调用级归因。

## AI 命令提交

细分轮的 2,551 条命令共 **91.99 → 89.15 s**，提交线程的托管分配 **22.939 → 22.263 GB**。表中耗时和分配扣除了单独测到的子调用，行间可相加。

| 具体调用 | 每侧次数 | 前 → 后 s | Δ s | 前 → 后 GB |
|---|---:|---:|---:|---:|
| `BattleConcealmentService.RefreshObservations` | 9,180 | 56.24 → 56.45 | +0.21 | 15.910 → 15.910 |
| `BattleEquipmentDefenseRuntime.Reconcile` 所在的防御对账钩子 | 7,133 | 14.02 → 13.99 | −0.03 | 1.547 → 1.611 |
| `OnEquipmentPositionCommitted` 自身 | 2,031 | 4.45 → 4.34 | −0.11 | 0.539 → 0.555 |
| 技能提交门禁 `_should_block_skill_issue_from_preview` | 782 | 4.32 → 2.54 | −1.78 | 1.292 → 0.792 |
| `BattleEquipmentTemporalRuntimeService.ProcessAuras` 所在的钩子 | 4,582 | 2.65 → 2.64 | −0.02 | 0.944 → 0.940 |
| 单位技能执行 `_handle_unit_skill_command` 自身 | 446 | 1.52 → 0.80 | −0.72 | 0.313 → 0.121 |

按指令的完整提交耗时累计，技能 **43.97 → 41.38 s**，移动 **32.80 → 32.92 s**，等待 **15.21 → 14.84 s**。技能门禁每个种子都缩短，两轮合计差分别为 −1.43 s 和 −1.78 s。观察刷新在细分轮的种子差为 −0.37 s 和 +0.58 s，调用次数和分配相同。

P2 后，地面技能执行路径发起 3,012 次观察刷新，耗时 **20.11 s**。移动路径接触处理发起 3,159 次，耗时 **19.03 s**。命令尾 `ProcessTimedEquipmentEffects` 发起 2,551 次，耗时 **14.82 s**。其中 2,031 次 `OnEquipmentPositionCommitted` 各发起两次刷新。位置钩子的 `OnPositionChanged` 路径累计 12.63 s，随后 `ProcessTimedEquipmentEffects → AdvanceTime` 的 2,031 次刷新累计 12.93 s，两条路径合计分配 7.24 GB。[命令提交](../../scripts/systems/battle/runtime/composition/BattleRuntimeModule.cs) · [装备时效](../../scripts/systems/battle/runtime/composition/BattleRuntimeModule.EquipmentTemporal.cs) · [观察刷新](../../scripts/systems/battle/runtime/movement/BattleConcealmentService.cs)

## 选招和 AI 提交区间外

| 整场循环入口 | 前 → 后 s | Δ s |
|---|---:|---:|
| `BattleTimelineDriver.AdvanceTimeline` 路径 | 11.29 → 10.91 | −0.38 |
| 就绪单位激活路径 | 8.07 → 8.35 | +0.29 |
| 手动单位的等待提交 | 2.17 → 2.18 | +0.01 |
| 手动朝向确认 | 2.30 → 2.04 | −0.25 |
| 其余循环、初始化和终局摘要 | 0.26 → 0.28 | +0.02 |
| 区间外合计 | 24.09 → 23.77 | −0.32 |

区间外按调用计，防御对账钩子 **8.83 → 8.66 s**，观察刷新 **7.42 → 6.99 s**，两者占 P2 后该区间约 **66%**。就绪激活整条路径在第一轮减少 0.49 s，在细分轮增加 0.29 s。细分轮按种子扣除选招和 AI 提交后，区间外分别变化 −0.35 s 和 +0.03 s。[时间轴驱动](../../scripts/systems/battle/runtime/timeline/BattleTimelineDriver.cs)

## 改动优先级

先检查同一次位置提交内的两次全板刷新。保留位置和脚步事件的时序，用两次刷新之间的位置、遮挡、观测资格或隐藏发现状态变化来界定复用边界。再检查位置提交与命令尾刷新之间是否还存在可复用的结果。第二个候选是 `BattleEquipmentDefenseRuntime.Reconcile`，优先检查防御来源重建的触发条件，保持授予到期和光环免疫的处理时序。[防御状态对账](../../scripts/systems/battle/runtime/equipment/BattleEquipmentDefenseRuntime.cs)

## 采样和校验

- 两轮均用 `large_6v40` 的 20×14 棋盘和手动等待策略，每侧预热 16810，实测 16811、16812，固定 Godot 与 `TrueRandomSeedService`。Godot 4.6.2 Mono、.NET 8.0.34 Debug、Ryzen 9 5950X，CPU 掩码 `0xFFFF`。突变、借用和复制诊断与旧 trace 关闭。
- 运行 `run_battle_ai_performance_baseline_check.py --scenarios large_6v40 --repeat-count 3 --allocation-only --decision-details`，通过 `check_battle_ai_phase1_sla.py capture` 核验。每进程上限 900 秒，循环运行至战斗结束。四个采样进程均退出 0，生命周期正常，加载程序集的 MVID 和 SHA-256 均通过校验。
- 输入沿用 `main` 的 `d1049c03` 加原配对冻结的工作区改动。注入前的输入清单与原配对相同，每轮运行前后清单相同。探针只写入冻结副本。初始构建的探针局部变量重名、首次启动的冻结副本 Git 空目录缺失均在采样前修复。
- 16811 完成 1,341 条 AI 指令，终局 2,160 TU。16812 完成 1,210 条 AI 指令，终局 1,920 TU。两场均由 `hostile` 获胜。所有实测还比对了按顺序的技能预览分类。分段调用树的墙钟和托管分配均逐节点闭合。
- 两位 `gpt-5.6-terra` 协作者准备提交和循环探针，一位 `gpt-5.6-luna` 协作者准备初版汇总。协调端修正探针作用域和调用树汇总，加入装备与观察细分探针并完成串行采样。
- [逐种子调用、托管分配、阶段计时与程序集指纹](evidence/p2-command-submit-pair-2026-11-29/summary.json)
