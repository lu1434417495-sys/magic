# 公共存档 Godot 容器转换优化

公共转换器优化后，同基准任务领奖含保存的带 UI 中位耗时由 40.320 降至 23.730 ms（降低 41.1%），P95 由 67.123 降至 49.943 ms。独立分段测量中的转换中位耗时由 26.245 降至 10.621 ms，托管分配约减半。

本轮只优化共享 `RuntimePlainPayload` 的字符串最小化投影：在一次转换中复用相同文本的 StringName Variant，转换结束后显式释放。正式 save payload 与 save index 共用实现，未按任务、仓库或奖励类型添加特例。保存 schema、总快照、写盘时机、原子替换和回滚代码均未修改。

## 实现与一致性边界

正式路径为 `GameSession → SaveSerializer.BuildTrustedSavePayloadLease → BuildSavePayloadFromWorldStateLease → RuntimePlainPayload.ProjectDictionaryLease`；索引通过 `BuildSaveIndexPayloadLease` 进入同一个转换器。它们均使用 `minimizeStrings: true`，要求保存中的字符串键和值保持 `Variant.Type.StringName`。

优化前，每个字符串键和值都创建一个 `StringName` wrapper 和对应 Variant，即使同一字段名在嵌套记录中反复出现。现在五个投影入口各自建立局部 `ProjectionCache`，递归调用共享该 cache：

1. 使用 Ordinal 文本比较，键和值共用 `Dictionary<string, Variant>`；每个不同文本只创建一次。
2. miss 时临时 StringName 构造独立 native Variant，随后释放临时 StringName。
3. 缓存只拥有自己创建的 Variant；构建成功返回或异常退出时统一 Dispose、Clear。命中返回的 Variant 副本不单独释放，避免共用 disposer 被提前关闭。
4. cache 不跨调用，不保存 party/world/容器图；空间随本次 distinct text 数量增长，调用结束释放。
5. `minimizeStrings: false`、调用者传入的 StringName/Variant 和容器 lease ownership 保持原有行为。Project*Into 仍由调用者关闭外部 lease，局部 cache 在该次 builder 返回时结束。

此实现依赖 Godot 4.6.2 的值复制语义：StringName→Variant、Dictionary setter、Array append 都构造或复制 native Variant，容器保有自己的引用。依据为同版本官方 [runtime_interop.cpp](https://raw.githubusercontent.com/godotengine/godot/4.6.2-stable/modules/mono/glue/runtime_interop.cpp)；Variant struct 的 disposer 引用与显式 Dispose 行为见 [Variant.cs](https://raw.githubusercontent.com/godotengine/godot/4.6.2-stable/modules/mono/glue/GodotSharp/GodotSharp/Core/Variant.cs)，StringName wrapper 的构造与释放见 [StringName.cs](https://raw.githubusercontent.com/godotengine/godot/4.6.2-stable/modules/mono/glue/GodotSharp/GodotSharp/Core/StringName.cs)。本机 SDK 为 Godot.NET.Sdk / GodotSharp 4.6.2。

没有绕过 Godot SDK 的私有 native ABI，没有更改 lease/audit 锁和计数，也没有扩大为全局 native 缓存。payload 原子替换成功仍是唯一权威提交点；index 写失败仍可从已提交 payload 重建，不触发业务回滚。

## 同基准方法

- `E:\game\magic`，main，HEAD `b7cc42b945c9d29e17c93f1c4abe37266ecb1c1b` 加共享未提交修改。本轮 before 已包含上一轮共享成长索引、事务与诊断路径优化。
- 沿用 `tests/world_map/benchmarks/run_world_ui_refresh_benchmark.cs`，源码未改；移动、人物管理、仓库丢弃、任务领奖四场景，两组为带原生 UI / 无渲染目标。
- 本轮重新采集 before/after 各三个独立进程，每项每组预热 5 次、采样 20 次，第二进程反转组顺序。正式表为 60 样本合并统计，P95 nearest-rank。
- Debug，Godot 4.6.2 stable mono，Windows Vulkan Forward+，1600×900；Ryzen 9 5950X / RTX 5090 D v2；200×200 世界、2 名成员、小库存。
- 同进程各组加载相同存档字节；不同进程重新生成人物和世界，因此不是前后逐存档配对。AppData/XDG 和测试存档隔离。
- 同步 Stopwatch 与当前线程托管分配；初始化和两帧等待不混入 command 时间。不是 GPU 时间、完整输入延迟、帧率或 Release 指标。
- 正式 before/after 关闭诊断。另各一个 profile 进程（每组 20 样本）测量保存阶段；Projection 是 Build 子区间，二者不相加。阶段占比由同一样本配对计算，不混用正式表和 profile 的中位数。

## 正式基准结果

| 任务领奖及保存 | 前中位数 / P95 ms | 后中位数 / P95 ms | 中位耗时降低 | 分配中位数 KiB，前 → 后 |
| --- | ---: | ---: | ---: | ---: |
| 带原生 UI | 40.320 / 67.123 | 23.730 / 49.943 | 41.1% | 6400.4 → 4392.5 |
| 无渲染目标 | 39.652 / 68.013 | 21.896 / 53.842 | 44.8% | 6379.6 → 4371.8 |

带 UI 的 P95 降低 25.6%，托管分配降低 31.4%；无渲染目标 P95 降低 20.8%，分配降低 31.5%。无渲染目标仍包含命令代理、日志和晋升通知等公共检查，不是纯保存转换的时间。

| 任务命令各进程中位数 ms | 前进程 1 / 2 / 3 | 后进程 1 / 2 / 3 |
| --- | ---: | ---: |
| 带 UI | 40.814 / 42.020 / 38.442 | 26.543 / 27.556 / 23.146 |
| 无渲染目标 | 47.427 / 40.590 / 37.788 | 21.873 / 21.736 / 25.071 |

三个进程均观察到任务命令改善，但仍有明显长尾，不将中位数作为每次保存的上限。

其余同基准场景完整执行，作为控制项保留，不把它们的变化归因于本轮保存优化：

| 操作 | 带 UI 前中位数 / P95 ms | 带 UI 后中位数 / P95 ms | 无渲染目标前中位数 / P95 ms | 无渲染目标后中位数 / P95 ms |
| --- | ---: | ---: | ---: | ---: |
| 世界移动 | 3.058 / 4.101 | 3.287 / 5.584 | 1.771 / 2.566 | 2.260 / 3.423 |
| 打开人物面板 | 4.313 / 14.837 | 4.274 / 14.293 | 0.251 / 0.424 | 0.247 / 0.273 |
| 切换人物 | 2.276 / 2.681 | 2.176 / 2.621 | 0.278 / 0.450 | 0.271 / 0.301 |
| 仓库丢弃一份 | 2.087 / 2.533 | 1.958 / 2.338 | 0.703 / 0.943 | 0.664 / 0.833 |

移动中位数有上升：带 UI 约 0.230 ms，无渲染目标约 0.489 ms。人物 DTO 的 P95 也从 2.815 升到 12.388 ms，中位数则为 2.043 → 2.016 ms。没有声称所有指标改善；进程间随机 fixture 和调度/GC 的影响未单独归因。

普通移动的静态链未进入本次 `minimizeStrings: true` cache：基准选取排除据点、事件、遭遇的双向格子，`_move_player` 普通分支推进世界时间/迷雾及 SetPlayerCoord，后者仅标记 dirty，不立即 Commit/Flush。生产 true 调用只有 serializer 的总 payload 与 index。false 投影仍经过新增加的内部参数与空 using，不能断言绝对零影响；移动的时间和分配 P95 上升保留为未归因观测，不直接归类为噪声，也不据此声称已证明代码回退。起始存档 hash 各异仅证明不是同字节配对，不能单独证明差异来自世界随机种子。

移动、仓库、任务的不变状态 render/DTO 探针分配与 before 一致。人物 UI 的分配会随随机人物定义略有变化；正式表中保存命令的分配收益不等同于进程总内存或 native 内存下降。

### 独立保存阶段测量

下表来自各一个 profile 进程、每组 20 样本；不与正式 60 样本表混算。分配为该阶段当前线程托管分配的中位数。

| 阶段 | 组 | 中位数 ms，前 → 后 | P95 ms，前 → 后 | 分配 bytes，前 → 后 |
| --- | --- | ---: | ---: | ---: |
| Projection | UI | 26.2445 → 10.6212 | 51.1237 → 35.5758 | 4399416 → 2181512 |
| Build（包含 Projection） | UI | 26.3484 → 10.7325 | 51.2349 → 35.6850 | 4472408 → 2262472 |
| Dispose | UI | 0.7079 → 0.6194 | 0.9791 → 0.9912 | 32 → 32 |
| Write | UI | 4.9019 → 4.5724 | 7.9305 → 12.4695 | 4544 → 4544 |
| Index | UI | 2.1925 → 2.1471 | 7.1304 → 5.7548 | 21848 → 23544 |
| Projection | 无渲染目标 | 25.6905 → 10.6113 | 55.9282 → 36.5349 | 4399416 → 2181512 |
| Build（包含 Projection） | 无渲染目标 | 25.7919 → 10.7174 | 56.0938 → 36.6416 | 4472408 → 2262472 |
| Dispose | 无渲染目标 | 0.6744 → 0.6038 | 1.0200 → 0.8984 | 32 → 32 |
| Write | 无渲染目标 | 4.8323 → 4.4752 | 5.6738 → 5.5180 | 4544 → 4544 |
| Index | 无渲染目标 | 2.1792 → 2.1375 | 6.3875 → 11.5309 | 21848 → 23544 |

Projection 中位耗时降低 59.5% / 58.7%，分配降低 50.4%。逐样本 Projection/command 比例中位数由 66.54% / 69.86% 降为 45.62% / 50.21%，转换仍是最大的单段，但其优势不来自跳过保存或把工作移到写盘之后。

Write 与 Index 的部分尾延迟没有改善，Index 阶段中位分配增加 1696 bytes；不能把大型 payload 的复用收益推广成每个短 payload 都节省分配。缓存新增字典自身有成本，重复文本少时收益较低。本轮未做各类不同文本比例/大规模存档的独立实验。

## 验证范围

`dotnet build magic.csproj --no-restore` 退出 0，0 warning / 0 error。18 项相关 headless runner 全部 PASS、正常退出 0，开启输出错误与 lifecycle correctness 检查，无超时或 lifecycle fatal。原始日志另行检查：session transaction 的 9 条 `session.party.retired_graph` 及 invalid-save 的 4 条错误均为源码明确断言的负例，其余 16 份日志无结构化 ERROR。没有以打印 PASS 代替退出结果。

执行的 runner：

| 目录 | 名称（均为 `.cs`） |
| --- | --- |
| `tests/runtime/validation/` | `run_runtime_plain_projection_paths_regression`、`run_save_projection_lease_regression`、`run_godot_projection_lease_regression`、`run_native_lease_scope_regression` |
| `tests/runtime/persistence/` | `run_save_payload_string_minimization_regression`、`run_game_session_transaction_regression`、`run_save_serializer_quest_round_trip_regression`、`run_invalid_save_graceful_regression` |
| `tests/battle_runtime/runtime/` | `run_save_index_resilience_regression` |
| `tests/world_map/runtime/` | `run_quest_claim_transaction_regression`、`run_warehouse_mutation_transaction_regression`、`run_warehouse_discard_transaction_regression`、`run_world_map_save_transaction_regression`、`run_settlement_persist_failure_rollback_regression`、`run_world_submap_regression`、`run_settlement_forge_service_regression` |
| `tests/runtime/facade/` | `run_battle_local_writeback_failure_boundary_regression`、`run_battle_loot_settlement_regression` |

新增断言扩展现有 `run_runtime_plain_projection_paths_regression`，覆盖两种模式、重复文本跨嵌套/数组/键值、空字符串与非 ASCII、借入 StringName/Variant 在投影关闭后仍可读、两次独立投影不共享可变容器、builder 返回后压缩写盘及投影释放后的文件读回、失败后再次成功、精确错误路径与 lifecycle 基线。

容器 lease / NativeLeaseScope 的审计，以及正式存档递归 StringName 类型和严格 decode 使用现有回归。事务验证保留真实 payload 写失败、索引恢复、旧队伍图拒绝、装备实例/序号、仓库 stage-only、任务重试、世界/子地图、据点锻造及战斗结算失败边界。

此轮不改玩法或旧存档兼容逻辑；没有全量常规回归、BattleSim、Release 或独立大存档规模实验。不同文本几乎不重复的 payload 仍需要逐项创建 native 值，该场景收益未单独测量。

## 源码与程序集

- before：3,743 个源码/场景/内容及相关工具文件，清单 SHA-256 `e2a7f04165a6ee316e8a722a9f3629584918387650a49f39630da91fbcd7004f`，Debug DLL `0403f19133fbc4fd206da9e27bea51d9ac0b8ecc06e1e2bc4836a7fbe3fc2144`。正常 baseline 和 profile-baseline 的运行前后均稳定。
- 18 项回归：源码清单 `80e0035670662a2eb3e6d516e21f74f54c25254e295d13463d3b9b91a0e27041`，DLL `9f030bc3ae7789a72f8a3a5423b59834aceda3f6102277fbfe129715c0fbc960`，运行前后稳定。
- 两份源码清单仅 `RuntimePlainPayload.cs` 与 `run_runtime_plain_projection_paths_regression.cs` 发生变化；基准源码、保存 serializer/repository/事务源码未变。文档不参与该源码清单，其他共享工作区修改保留；未提交 Git。
- after 三个正式进程、profile-after 均与上述回归源码/DLL一致，各次前后稳定。6 个正式基准进程各输出 459 条记录，2 个 profile 进程各输出 1009 条记录；全部退出 0、有最终 PASS，无非预期结构化错误或 lifecycle fatal。
- `git status --short --untracked-files=all` 与初始状态对比只新增本报告；既有未跟踪测试继续作为源文件保留。相关 tracked diff 的 whitespace 检查通过，四个本轮文件无冲突标记，没有临时测量数据进入仓库。

临时清理：各测试已清理测试存档，任务目录检查没有 `.dat` 残留。自动审批拒绝了带绝对路径边界和 reparse point 检查的本任务删除命令，仅返回 `blocked by policy`，没有更具体理由；未尝试其他途径绕过。127 个日志、指纹、隔离引擎缓存和辅助脚本文件留在 `C:\Users\lu\AppData\Local\Temp\magic-animation\save-projection-20261115-0720`，另有本轮初始状态清单 `C:\Users\lu\AppData\Local\Temp\magic-save-projection-initial-status.txt`。均在仓库外，未加入变更集。
