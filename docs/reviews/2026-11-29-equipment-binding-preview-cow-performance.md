# 装备绑定与预览 CoW 性能验收

2026-11-29。50×50 已扩展到 48 个决策，两侧均覆盖 25 个常规单位决策和 23 个复杂单位决策。3,420 次 fork 和分支签名的私有单位数从每次 **120 个降到最多 2 个**。6v40 的两轮完整实测中，技能预览耗时下降 55.20%，托管分配下降 62.65%。[50×50 复验数据](evidence/cow-pair-2026-11-29/summary-48.json)

## 分段结果

耗时是 AI 决策作用域内该方法的累计墙钟时间。分配取执行线程的托管分配，MB 按 1,000,000 字节计。表中每行的调用数在两侧一致。

| 夹具 | 分段 | 调用数 | 耗时，优化前 → 后 | 分配/次，优化前 → 后 |
| --- | --- | ---: | ---: | ---: |
| 6v40 | `preview:skill` | 1,936 | 31.857 → 14.272 s | 5.453 → 2.037 MB |
| 50×50 · 48 决策 | `preview:skill` | 1,977 | 142.319 → 8.776 s | 19.701 → 1.295 MB |
| 50×50 · 48 决策 | `BoardFork` | 3,420 | 41.735 → 0.743 s | 3.805 → 0.077 MB |
| 50×50 · 48 决策 | `BranchSignature` | 3,420 | 130.764 → 3.432 s | 13.877 → 0.426 MB |

- 6v40 的 `preview:skill` 均值为 16.455 → 7.372 ms/次。两侧均有 2,551 次 AI 决策，完整决策均值为 16.940 → 9.810 ms，每决策分配为 5.162 → 2.430 MB。两轮完整战斗累计墙钟耗时为 186.054 → 152.390 s。两侧均未调用 `BoardFork` 或 `BranchSignature`，因此该夹具没有这两段的单次耗时或私有单位数样本。
- 50×50 的 `preview:skill` 均值为 71.987 → 4.439 ms/次，耗时下降 **93.83%**，分配下降 **93.43%**。完整决策均值为 15.413 → 1.110 s，每决策分配为 4.168 GB → 332.261 MB。夹具到达决策上限的累计耗时为 937.689 → 157.643 s。
- 50×50 的 `BoardFork` 和 `BranchSignature` 耗时分别下降 98.22% 和 97.38%。其中各 828 次发生在 `preview:skill` 内，累计耗时分别为 10.169 → 0.157 s 和 31.617 → 0.814 s。其余调用发生在决策中的其他区间。分段耗时包含子调用，表中各行不可直接相加。

## 私有单位和序列化范围

| 50×50 观测点，48 个决策 | 优化前 | 优化后 |
| --- | --- | --- |
| `BoardFork` 输入的 `OwnedUnitOverlayCount` | 120 × 3,420 | 2 × 3,310，1 × 110 |
| `BoardFork` 返回的 `OwnedUnitOverlayCount` | 120 × 3,420 | 2 × 3,310，1 × 110 |
| `BranchSignature` 的 `OwnedUnitOverlayCount` | 120 × 3,420 | 2 × 3,310，1 × 110 |
| `BranchSignature` 实际序列化的单位数 | 120 × 3,420 | 2 × 3,310，1 × 110 |

两侧所有签名都使用共享根差量。扩展样本中，优化后 96.78% 的观测为 2 个私有单位，3.22% 为 1 个。原 12 个复杂单位决策中，1,356 次观测的优化后上限也为 2。[48 决策复验](evidence/cow-pair-2026-11-29/summary-48.json)

## 采样与复验

- 源码基于 `3621abd1385b4540fc0cb23720b16c55c2898d71`。优化前使用当时冻结的工作树并移除旧威胁投影探针。优化后使用本次验收开始时的工作树副本。核对了 47 个修改文件和 1 个新增文件，差异归属于装备索引、CoW 修复及对应回归。两侧的夹具、内容和新探针一致。
- 同一台 Ryzen 9 5950X，进程 CPU 掩码 `0x0000FFFF`，Godot 4.6.2 Mono，Debug 构建。关闭 AI mutation、preview borrow 和 preview copy 三项编译诊断。候选副本的初次构建有一条架构分析器加载警告，分析器仅提供编译诊断。48 决策复验直接复用原程序集和探针，核对两侧的 MVID 和 SHA-256 与 12 决策初测一致。[48 决策程序集核验](evidence/cow-pair-2026-11-29/summary-48.json)
- 6v40 每侧预热一场，随后实测两场完整战斗。Godot 和 `TrueRandomSeedService` 分别设相同种子，预热 16810，实测 16811、16812。两侧逐轮决策数为 1,341、1,210，迭代数为 2,705、2,456，终局 TU 为 2,160、1,920。6v40 关闭旧 trace recorder，`preview:skill` 由同一套新增探针测量。
- 50×50 每侧在 2,500 格、120 单位夹具上用种子 16810 采样一次前 48 个决策，无预热，迭代上限 3,000。两侧均进行 78 次迭代，在 TU 10 达到决策上限。保留夹具自带的 trace 汇总。新增探针限定在决策内，记录 1,977 次 `preview:skill`，旧 trace 还包含 17 次决策外调用。两种单位均有实测样本，整个 50×50 战斗的耗时仍在本次窗口之外。
- 48 决策的两个采样进程均退出 0，生命周期检查正常。原始 JSON、运行日志和程序集取证在 `%TEMP%/mgc-cow-pair-20261129-a1/reports-48/`。6v40 和 12 决策初测在同级的 `reports-v2/`。冻结源码位于同级的 `before-preopt-v2` 与 `after-current-v2`。初测的两个协作者均使用 `gpt-5.6-terra`。采样期间正式工作树的生产源码保持不变。

在上述冻结副本中沿用 `check_battle_ai_phase1_sla.py capture` 记录实际程序集及正常退出。6v40 调用 `run_battle_ai_performance_baseline_check.py --scenarios large_6v40 --repeat-count 3 --allocation-only`。50×50 调用 `run_battle_ai_large_scale_50x50_benchmark.cs`，设置 `AI_LARGE_BENCH_WARMUP_AI_TURNS=0`、`AI_LARGE_BENCH_MAX_AI_TURNS=48`、`AI_LARGE_BENCH_MEASURED_RUNS=1`、`AI_LARGE_BENCH_MAX_ITERATIONS=3000` 和 `AI_LARGE_BENCH_MUTATION_GUARD_ENABLED=false`。
