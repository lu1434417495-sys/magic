# 世界 UI 事件化必要性验证

2026-11-15 的测量支持优先减少人物管理面板的数据重建与重复刷新。仓库丢弃和任务领奖的主要开销位于非 UI 路径；本轮没有证据支持建设全局事件总线。没有修改运行时业务逻辑，新增的是显式运行的基准入口。

基线为 `E:\game\magic`，`main`，HEAD `b7cc42b945c9d29e17c93f1c4abe37266ecb1c1b` 加当时共享工作区修改。这是当前工作区证据，不是该提交独立版本的结果。

- 构建：`dotnet build magic.csproj --nologo -v minimal`，Debug，最终退出 0，0 warning / 0 error。Debug 默认 AI mutation diagnostics 保持项目配置。
- 引擎：Godot 4.6.2 stable mono，Windows 原生窗口，Vulkan Forward+，1600×900。
- 机器：AMD Ryzen 9 5950X，NVIDIA GeForce RTX 5090 D v2。
- 正式测量：3 个独立原生进程，各操作各组预热 5 次、计时 20 次；第二个进程反转带 UI / 不带渲染目标的运行顺序。每个表格统计单元为 60 个有效样本。
- 世界：正式 `test` 生成配置，200×200 格，2 名成员；第二成员是主角的受控克隆，清空装备、放入预备队。仓库从空库存开始，每次计时外加入一份 `healing_herb`，计时内丢弃一份并断言数量变化。这是小队伍、小库存场景。
- 每个进程只生成一次初始存档，将相同 `.dat` 和 index 字节复制到各组的独立临时目录；包括首组在内均经过 `LoadSave`。同一进程各组的 baseline save SHA 一致；不同进程各自新建基线，不能视为跨进程完全相同的随机人物。
- 每个进程使用隔离 AppData/XDG，基准另有独立的保存目录；场景自主 `advance` 关闭。初始化、探针、未计时操作和样本之间等待两帧，清理由正式生命周期管线执行。
- 源码指纹覆盖 3734 个 C#、场景、内容及相关工具文件，正式测量与 7 项回归前后均一致：`620f198a205839f631ca561217ed73a9a56d9e871623d8bd2982ea47afd4f788`。
- 实际加载的 Debug `magic.dll` SHA-256：`7cca45c6692c1ca544cecb1af46520d4471ff9f8ef8ecd9be4a530786de0b274`，测量和回归期间保持一致。

同步耗时使用 `Stopwatch`，分配使用 `GC.GetAllocatedBytesForCurrentThread()`；仅覆盖同步调用区间。另记的两帧等待是墙钟时间，含调度和延迟工作，不是 GPU 计时。以下结果不能解释成端到端输入延迟、完整渲染帧耗时或 Release 性能。

| 操作 | 带 UI 中位数 / P95 ms | 无渲染目标中位数 / P95 ms | 带 UI / 无渲染目标分配中位数 KiB |
| --- | ---: | ---: | ---: |
| 普通世界移动 | 8.164 / 17.534 | 6.585 / 16.847 | 5000.8 / 4983.4 |
| 打开人物管理面板 | 9.514 / 18.042 | 1.601 / 8.239 | 5245.0 / 1274.9 |
| 切换人物管理面板成员 | 12.024 / 20.466 | 1.607 / 8.520 | 5462.2 / 1280.8 |
| 丢弃一份仓库物品 | 98.507 / 109.381 | 97.131 / 101.909 | 26569.0 / 26541.7 |
| 任务领奖及真实保存 | 62.529 / 79.038 | 60.980 / 84.658 | 9362.8 / 9341.8 |

前三类操作通过生产 `WorldMapRuntimeProxy` 执行。无渲染目标组仍包含命令日志和结果投影，因此不是纯领域规则计时。任务领奖单独走生产 `CommandClaimQuestTyped`，带 UI 组随后显式调用 `RenderFromRuntime(true)`；它不是 NPC 按钮输入路径，也不是 application E2E。受控夹具把正式 `tutorial_first_blood` 置为可领奖、定位到合法村庄，每次测量前恢复 party/world/coord 和 session 保存 checkpoint，避免重复奖励积累。每次领奖都检查成功及已领取状态；没有覆盖自然完成前置战斗的过程。

各进程的命令中位数（带 UI / 无渲染目标，ms）如下。人物选择差异在三轮中稳定；移动和领奖的组间差异会被波动覆盖，不据此估计确定的优化百分比。

| 操作 | 原生进程 1 | 原生进程 2，反转顺序 | 原生进程 3 |
| --- | ---: | ---: | ---: |
| 移动 | 9.264 / 6.544 | 8.307 / 9.410 | 4.847 / 2.978 |
| 人物选择 | 12.110 / 1.613 | 11.889 / 1.600 | 12.147 / 1.600 |
| 仓库丢弃 | 96.961 / 97.162 | 101.483 / 97.476 | 97.801 / 97.027 |
| 任务领奖 | 62.529 / 60.486 | 62.603 / 61.482 | 51.878 / 52.622 |

带 UI 组在命令完成并等待两帧后，再对不变状态调用一次完整刷新，另行测量其窗口数据查询。这是热态重复刷新探针，不是已经实现的优化，也不保证代表可全部消除的成本。无渲染目标组不运行此探针，避免把首次呈现误算为重复刷新。

| 当前界面 | 重复刷新中位数 / P95 ms | 重复刷新分配 KiB | 数据查询中位数 / P95 ms | 数据查询分配 KiB |
| --- | ---: | ---: | ---: | ---: |
| 世界 | 1.238 / 1.652 | 17.5 | 0.002 / 0.003 | 0.1 |
| 人物管理 | 10.343 / 18.202 | 4181.2 | 5.173 / 12.931 | 3542.6 |
| 仓库 | 1.258 / 1.508 | 26.7 | 0.021 / 0.026 | 7.4 |
| 任务日志 | 1.298 / 1.765 | 20.6 | 0.017 / 0.022 | 2.4 |

世界数据查询使用与正式渲染一致的 `GetWorldRuntimeViewModel(0)`。每个样本实际调用一次被测入口；本轮没有给全部内部函数插入计数器，也没有测量日常游玩中重复刷新出现的频率。人物窗口数据构建的中位分配约 3.46 MiB，完整重复刷新约 4.08 MiB；这足以支持优先处理该路径，但不能把两次独立测量相减当成严格的内部时间分摊。

当前源码与测量相符的调用关系：

- `WorldMapRuntimeProxy.RunRuntimeCommand` 在命令返回后调用渲染；`WorldMapSystem.RenderWindows` 每次在人物 modal 下构建完整 `PartyManagementViewData` 并执行 `ShowParty`。见 `scripts/systems/game_runtime/WorldMapRuntimeProxy.cs:815`、`scripts/systems/game_runtime/WorldMapSystem.cs:1854`、`scripts/ui/PartyManagementWindow.cs:145`。
- `PartyManagementViewBuilder.Capture` 遍历全部成员，复制成员状态，计算属性、有效特性、套装、身份、晋升及两种练习数据。属性上下文与服务初始化还会浅复制技能/职业定义索引。见 `scripts/systems/game_runtime/PartyManagementViewData.cs:40`、`scripts/systems/progression/CharacterManagementModule.cs:578`、`scripts/systems/attributes/AttributeService.cs:174`、`scripts/systems/progression/CharacterManagementModule.Practice.cs:11`。这些是可能的重复工作来源；没有 allocation profiler 证明各项的占比，也没有证据表明 immutable definitions 本身被整体深复制。
- 仓库丢弃先捕获回滚快照：`CaptureRuntimeStateLease` 包含完整 world/party 保存图，经 Godot collection 投影再还原 plain；随后 `GetWorldDataLease` 又对 world 做一轮投影/还原，另复制 party。见 `scripts/systems/game_runtime/GameRuntimeFacade.WarehousePort.cs:439`、`scripts/systems/persistence/GameSession.cs:1911`。之后还有 party stage 和服务重绑。该链与关闭 UI 后仍有约 97 ms / 25.9 MiB 的现象相符，是后续归因候选；具体耗时占比与地图规模关系仍需专项验证。本次没有取消回滚保障或修改存档事务。

结论与下一步范围：

1. 人物管理面板值得做局部试点：先明确数据失效 revision，减少成员选择时全队 DTO 重建和无关区域刷新。保留 detached 状态边界，避免用共享可写状态换取速度。先可沿用命令结果返回 typed 变化集合，尚不需要统一总线。
2. 仓库问题应另按事务快照、重复投影和服务重绑分析；事件通知不足以解决本轮观测到的主要成本。
3. 任务领奖继续保持显式事务与保存顺序。本轮移除展示未产生稳定的大幅总耗时改善，不能据此改为异步发奖。
4. 不扩大到全局事件化。现有战斗反应顺序、预览隔离和保存边界有独立正确性价值，性能结果没有提供推翻它们的依据。

构建后串行执行以下聚焦回归，全部正常退出 0。外层开启 `fail_on_output_error` 和 `lifecycle_correctness`，未检测到输出错误或 GodotSharp fatal marker；源码和程序集指纹前后稳定。

| 回归入口 | 退出码 |
| --- | ---: |
| `tests/world_map/runtime/run_world_map_runtime_proxy_regression.cs` | 0 |
| `tests/world_map/runtime/run_world_map_save_transaction_regression.cs` | 0 |
| `tests/world_map/runtime/run_settlement_persist_failure_rollback_regression.cs` | 0 |
| `tests/progression/core/run_quest_progress_service_regression.cs` | 0 |
| `tests/runtime/persistence/run_save_serializer_quest_round_trip_regression.cs` | 0 |
| `tests/battle_runtime/runtime/run_battle_counterattack_queue_regression.cs` | 0 |
| `tests/battle_runtime/runtime/run_equipment_ability_preview_integrity_regression.cs` | 0 |

基准有一次被前置检查拒绝的初始移动探针：出生位置附近交互不满足普通往返移动条件。最终夹具选择附近不含据点、遭遇和世界事件的两格，正式三轮均检查每次实际位移和无 modal/battle。最终 headless 小样本试跑也正常退出 0，但其数字没有混入原生统计。

可复现入口：

```powershell
dotnet build magic.csproj
$env:MAGIC_WORLD_UI_BENCH_WARMUP = '5'
$env:MAGIC_WORLD_UI_BENCH_SAMPLES = '20'
godot --script tests/world_map/benchmarks/run_world_ui_refresh_benchmark.cs
# 第二轮在独立进程设置 MAGIC_WORLD_UI_BENCH_REVERSE=1，第三轮恢复默认。
```

基准自行使用并清理唯一的绝对临时保存目录。正式取证额外通过回归 runner 的 `prepare_user_data_env` 隔离每个进程的 AppData/XDG，并在进程外检查输出及退出码。`--headless` 可用于夹具检查；其耗时不与原生数字混用。该文件位于 `/benchmarks/`，常规回归默认排除，必须显式运行。

本轮没有实现事件机制、没有进行优化前后比较、没有完整常规回归、没有 Release/GPU 性能结论，也没有证明真实使用频率或大队伍/大库存下的收益。测试保存目录、外层运行日志、逐样本输出和辅助脚本已清理；保留本记录与可复现基准源码。自动审批拒绝了临时目录递归清理，以及随后对已核验文件名的批量清理，只返回 `blocked by policy`，未给出更具体原因。仍有 30 个 Godot 日志和着色器/管线缓存文件位于 `C:\Users\lu\AppData\Local\Temp\magic-event-validation-20261115-035959` 的隔离 user-data 子目录，无测试存档残留。
