# 行动后威胁投影性能分析

本次分析接续 [T1.6 验收](2026-11-28-battle-ai-phase1-acceptance.md)。50×50 使用原 120 实体夹具，采集一次 48 决策短诊断，无预热。6v40 使用原完整战斗夹具，前后均预热一轮并实测五轮，关闭旧 trace recorder。每轮同时设置 Godot 全局种子和 `TrueRandomSeedService` 测试种子，值为 16810 加从零开始的轮次。上一轮 +51.38% 的对照固定了 Godot 种子，命中和伤害掷骰仍使用 `TrueRandomSeedService` 默认随机源。

候选为 `3621abd1385b4540fc0cb23720b16c55c2898d71` 上冻结的工作树。参考为该提交加 T1.6 采集接口。独立副本使用同一份投影探针、Debug 构建和关闭三项编译诊断的配置。50×50 使用 CPU 掩码 `0x0000FFFF`。6v40 的前后采样依次使用 `0xFFFF0000`。每份报告记录实际加载的 DLL 路径、MVID 和 SHA-256，并由采集包装器核对。

## 50×50 的 73.0% 来自哪里

48 个决策正常完成，常规 25 个、复杂 23 个。完整决策总耗时 675.081 秒。行动后威胁投影 1,348 次、累计 493.017 秒，占 73.03%。其中当前落点投影耗时 492.955 秒，移动落点投影耗时 0.039 秒。1,608 次冷建威胁档案耗时 492.913 秒，其中 5,148 次 canonical 伤害估算耗时 492.511 秒。档案查找另外命中 8,209 次。

| 独占分段 | 调用数 | 耗时 | 每决策托管分配 |
| --- | ---: | ---: | ---: |
| 单路伤害预览（扣除已细分子区间） | 4,674 | 230.249 秒 | 1,385.90 MB |
| 伤害应用（扣除嵌套应用与已测子区间） | 14,532 | 117.178 秒 | 594.75 MB |
| 伤害分支签名 | 2,592 | 88.843 秒 | 749.78 MB |
| 预览棋盘 fork | 2,592 | 28.314 秒 | 205.48 MB |
| 豁免估算 | 4,674 | 16.609 秒 | 96.38 MB |

投影分配为 3.090 GB/decision，完整决策为 4.168 GB/decision。按技能聚合，`mage_rime_burst`、`mage_sandstorm` 和 `basic_attack` 的估算分别耗时 82.54、82.05 和 76.09 秒。投影过程中记录到 9,585 次距离筛除。距离检查发生在读取威胁档案之后，计数包含缓存命中。时限减伤重算和为卸除 Guard 而执行的第二次技能估算均为零。

### 同种子前 12 个决策

12 个样本均为复杂单位。完整决策耗时 295.815 秒，投影耗时 187.980 秒。对单路预览及伤害应用进一步细分后得到下表。百分比均以该样本的投影总耗时为分母。

| 独占分段 | 调用数 | 耗时 | 投影耗时占比 | 每决策托管分配 |
| --- | ---: | ---: | ---: | ---: |
| `ResolveDamageOutcome` 基础伤害结算 | 1,734 | 87.791 秒 | 46.70% | 2,050.81 MB |
| `ResolveFinalizedEquipmentDamageReactions` 最终装备反应 | 2,694 | 40.034 秒 | 21.30% | 814.46 MB |
| 伤害分支签名 | 960 | 32.755 秒 | 17.42% | 1,110.43 MB |
| 预览棋盘 fork | 960 | 10.939 秒 | 5.82% | 304.12 MB |
| 豁免估算 | 1,734 | 6.570 秒 | 3.50% | 143.33 MB |
| 查找伤害转移保护者 | 2,694 | 1.239 秒 | 0.66% | 20.46 MB |

细分后，单路预览方法剩余独占 0.583 秒，伤害应用剩余独占 1.550 秒。基础伤害结算覆盖骰值与装备加骰查询、伤害倍率以及减伤求值。最终装备反应覆盖 `ResolveDamageTakenFinalized` 和 `ResolveDamageApplied` 两个入口。当前探针定位到这些生产方法，方法内各子调用的份额仍待分别采样。复杂单位前缀的比例用于定位方法，48 决策样本用于衡量双档位总体占比。[基础伤害结算](../../scripts/systems/battle/rules/BattleDamageResolver.DamageOutcome.cs#L109) [最终装备反应](../../scripts/systems/battle/rules/BattleDamageResolver.cs#L3517)

## 6v40 分配归因

前后各五轮完整战斗均正常退出。两侧都没有触发这段投影内的 canonical 技能估算。夹具中的手动阵营没有配置主动技能，AI 侧生成的敌方威胁档案因而走轻量路径。

| 托管分配 | 参考 `3621abd` | 候选工作树 | 增量 |
| --- | ---: | ---: | ---: |
| 完整决策样本 | 7,919 | 6,174 | |
| 完整决策 B/decision | 3,266,927.85 | 5,209,167.82 | +1,942,239.97 |
| 行动后威胁投影 B/decision | 10,740.01 | 13,347.85 | +2,607.84 |
| 投影区间外 B/decision | 3,256,187.84 | 5,195,819.97 | +1,939,632.13 |

本次双种子对照复现了分配上涨，幅度为 **59.45%**。行动后威胁投影解释 **0.134%** 的增量，约 **99.87%** 落在该区间外。此前 +51.38% 的那批数据缺少分支样本。两次双种子 4v8 冒烟均为 341 个决策、1,430 次投影调用、6,745,704 字节投影分配，全部投影计数一致。前后仍可能选出不同命令。样本数表明该表衡量完整夹具的工作负载，逐动作分摊仍需对齐动作组合。

## 优先优化项

1. 50×50 先处理冷建档案触发的 canonical 伤害预览。优先在 `ResolveDamageOutcome` 内区分装备查询、骰值和减伤成本，同时在 `ResolveFinalizedEquipmentDamageReactions` 里拆两路反应分发。这两个生产入口在复杂单位样本合计占投影时间 68.0%，合计分配 2.865 GB/decision。依据子探针选择可以消除的重复查询或临时对象，保留伤害与反应次序。
2. 随后处理预览伤害分支签名和棋盘 fork。48 决策合计独占 117.157 秒和 955.26 MB/decision。任何签名优化都应核对分支合并与后续装备反应仍等价。距离前置筛选可以先补冷建档案中确定越界的计数，再判断它能实际跳过多少 canonical 估算。
3. 6v40 的分配优先在投影边界之外继续定位。下一次配对细分 `ChooseCommand` 的候选生成和命令预览，按动作类型同时报告调用量及每次分配，区分动作组合变化和单次路径增量。全局加速投影对目前的 6v40 分配缺口影响很小。

## 测量口径

- 顶层从 `PopulatePostActionThreatProjection` 的首次执行进入，结束于评分字段物化。只统计生产 `decision_wall` 作用域里的调用。
- `total_usec` 和 `total_bytes` 包含子区间。跨层比较用独占的 `self_usec`、`self_bytes`，避免重复累加。分配取同一线程的托管分配字节。原生占用与 GC 停顿需要各自的测量。
- 每决策分配按各版本实际决策样本数归一。顶层投影内的增量等于候选投影字节/决策减去参考投影字节/决策。区间外增量等于完整决策增量减去投影增量。

## 复跑

保留候选工作树快照和参考检出。参考检出移植候选的 `BattleRuntimeModule.cs`、`BattleAiDecisionProbe.cs`、`AiBenchmarkDecisionEvidence.cs`、`run_battle_ai_performance_baseline.cs` 和 `run_battle_ai_performance_baseline_check.py` 五个 T1.6 采集文件。每个副本使用同一套本地媒体、导入缓存与根目录图标。用隔离探针脚本给两侧安装同一份测量代码。50×50 的候选副本额外传 `--seeded-large`。在各自的副本中构建并运行，沿用上次验收的 `check_battle_ai_phase1_sla.py capture` 包装。[隔离探针脚本](evidence/threat-projection-2026-11-28/instrument.py)

```powershell
python $instrument $snapshot
dotnet build magic.csproj -c Debug -p:MagicEnableAiMutationDiagnostics=false -p:MagicEnablePreviewBorrowDiagnostics=false -p:MagicEnablePreviewCopyDiagnostics=false -p:UseSharedCompilation=false
python $gate capture --output $report --assembly .godot/mono/temp/bin/Debug/magic.dll --environment $environment -- python tests/battle_runtime/benchmarks/run_battle_ai_performance_baseline_check.py --scenarios large_6v40 --repeat-count 6 --allocation-only --output $report
```

50×50 设置 `AI_LARGE_BENCH_WARMUP_AI_TURNS=0`、`AI_LARGE_BENCH_MAX_AI_TURNS=48`、`AI_LARGE_BENCH_MEASURED_RUNS=1`、`AI_LARGE_BENCH_MAX_ITERATIONS=3000`、`AI_LARGE_BENCH_MUTATION_GUARD_ENABLED=false` 和 `AI_LARGE_BENCH_OUTPUT_FILE`，同样经 `capture` 运行 `godot --headless --path . --script tests/battle_runtime/benchmarks/run_battle_ai_large_scale_50x50_benchmark.cs`。

前缀从同一冻结候选建立新副本并传入 `--seeded-large --deep-prefix`，其他参数相同，将 `AI_LARGE_BENCH_MAX_AI_TURNS` 改为 12。该模式允许单一单位档位达到决策上限，并在 JSON 标记 `threat_profile_seeded_prefix=true`。两种 50×50 采样均按短诊断的决策上限正常结束。

细分指标位于每个场景的 `decision_probe.threat_projection`，含 `stages`、`counts`、`damage_by_skill`。原始 JSON、进程日志、退出记录和冻结的源码快照在 `%TEMP%/magic-threat-profile-20261128-232911/`。6v40 使用 `6v40-baseline.json`、`6v40-current.json`，50×50 使用 `50x50-48.json` 和 `50x50-prefix12.json`。各段独占分配逐字节加总到投影总分配，独占计时加总与投影总耗时相差小于 3µs。前缀探针脚本从干净的对应源文件生成的 22 个文件与实际编译输入逐字节一致。
