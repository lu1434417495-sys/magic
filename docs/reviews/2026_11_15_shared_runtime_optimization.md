# 共享运行时优化与跨系统验证

本轮按全局共用成本落地：成长服务与属性查询共享静态内容索引；仓库加入、使用、丢弃统一采用 typed 事务快照；修正通用事务的 session 暂存恢复及装备序号同步；存档投影延迟生成诊断路径。没有按任务奖励类型裁剪业务处理，也没有改变任务奖励内容。

## 改动与所有权

### 静态索引只建立一次

`CharacterManagementModule` 每次 Setup 建立 `ProgressionContentCatalog`，复制、过滤技能与职业定义，并只暴露只读索引。人物的成长、职业分配、晋升规则、技能合并服务共享该目录，但分别绑定自己的 `UnitProgress`。`ProgressionServiceFactory` 不再先初始化子服务后又重复初始化一次。

`AttributeService` 只在 context 携带内部目录且两个索引仍与目录引用一致时借用索引。公开 Setup 和普通外部 context 继续复制输入；替换其中一个索引会回到隔离复制路径。人物、装备、特质等动态状态没有缓存。CM 重新 Setup/Dispose 只替换引用，不清空仍被旧查询持有的只读目录。

### 事务恢复采用共同入口

`RuntimeTransactionRollbackState` 按声明的 mutation scope 深复制 party/typed world；另由 `GameSession.RuntimeStagingCheckpoint` 捕获 session 私有的 world 顶层条目、active save metadata、坐标和保存 bookkeeping。私有 nested plain graphs 由现有 owner 整体替换，未作为可变引用对外暴露，因此 checkpoint 不必再经 Godot 字典完整投影世界。

通用 Commit 仍暂存全部 canonical owners，再写总存档。失败时调用方决定是否 rollback：checkpoint 同时恢复 session 暂存副作用，runtime 的 world/coord 则恢复各自的原值，不能以较旧的 session world 覆盖 runtime。替换 party 会登记旧图为 retired；runtime 与相关人物服务重新绑定 session 当前有效 party。world-only rollback 不撤销未声明的 party 业务，也不保留已退休的 party 引用。

仓库加入、使用、丢弃共用该事务入口：普通加入、使用、丢弃只捕获 party；加入装备另捕获 world，因为分配实例 ID 会推进世界序号。所有仓库路径仍只 Stage，保留后续 flush 写盘。技能书先学习后扣书发生失败时仍完整回滚。选择中的成员单独保留。

统一 runtime 装备分配入口以 runtime serial 为最低值，在 session 分配成功后同步 runtime serial；据点不再为了读取一个序号而复制整个世界。锻造装备的事务及成功结果均包含 world，失败恢复两边原有序号，重试后能够 flush/load。没有把装备穿脱、晋升等原本允许内存成功但保存失败的路径强制改成回滚。

### 投影按需构造诊断字符串

`RuntimePlainPayload` 的标量值不再逐项构造完整父路径字符串；只在容器所有权登记或错误诊断时展开路径。字符串/StringName 编码、保存 schema、值类型和 lease 的释放规则保持一致。没有增加全局 StringName 缓存或旧存档兼容分支。

`RuntimeSaveTiming` 是默认关闭的同步诊断入口。关闭时不读取时钟或分配计数；独立 profile 进程才开启。计时涵盖事务捕获、奖励 mutation、暂存、payload 构建/投影/释放、文件写入和索引更新。`PartySaveSnapshot` 与 `SavePayloadProjection` 是 `SavePayloadBuild` 的子区间，不能与父区间相加。

## 基准方法

- 工作区 `E:\game\magic`，main，HEAD `b7cc42b945c9d29e17c93f1c4abe37266ecb1c1b` 加共享未提交修改；本轮不提交、不撤销其他工作。
- 沿用 `tests/world_map/benchmarks/run_world_ui_refresh_benchmark.cs` 的移动、人物管理、仓库丢弃、任务领奖四类场景，两组分别为带原生 UI 与无渲染目标。计时边界、预热和采样参数不变；新增任务奖励断言在计时之外。
- Debug，Godot 4.6.2 stable mono，Windows 原生 Vulkan Forward+ 1600×900，Ryzen 9 5950X / RTX 5090 D v2，200×200 世界、2 名成员及小库存。
- before/after 各 3 个独立进程，每项每组 5 次预热、20 次采样；第二个进程反转组顺序。每个最终单元 60 样本，P95 为 nearest-rank。
- 同进程各组加载相同存档字节；进程间重新生成世界与人物，不是前后逐存档配对实验。测试存档及 AppData/XDG 隔离。
- 同步 `Stopwatch` 时间与当前线程托管分配；两帧等待另计。结果不是 GPU 时间、完整输入延迟、帧率或 Release 成绩。
- 正式 before/after 关闭 profile；另各开一个诊断进程。不能把诊断进程数值与正式基准混用来计算收益。

## 同基准结果

以下均为正式 profile 关闭的 60 样本合并结果。

| 带原生 UI 的操作 | 前中位数 / P95 ms | 后中位数 / P95 ms | 中位耗时降低 | 分配中位数 KiB，前 → 后 |
| --- | ---: | ---: | ---: | ---: |
| 世界移动 | 4.827 / 18.321 | 3.333 / 7.408 | 30.9% | 2025.4 → 554.3 |
| 打开人物面板 | 7.191 / 16.265 | 4.380 / 14.770 | 39.1% | 3745.3 → 1078.3 |
| 切换人物 | 3.571 / 11.631 | 2.310 / 2.786 | 35.3% | 1460.2 → 249.1 |
| 仓库丢弃一份 | 3.509 / 18.655 | 2.044 / 2.991 | 41.8% | 1661.0 → 436.8 |
| 任务领奖及保存 | 64.284 / 88.379 | 40.689 / 79.734 | 36.7% | 9326.1 → 6476.3 |

| 无渲染目标的操作 | 前中位数 / P95 ms | 后中位数 / P95 ms | 分配中位数 KiB，前 → 后 |
| --- | ---: | ---: | ---: |
| 世界移动 | 3.451 / 15.713 | 1.819 / 2.872 | 2007.4 → 536.9 |
| 打开人物面板 | 1.566 / 8.217 | 0.250 / 0.285 | 1274.6 → 49.4 |
| 切换人物 | 1.583 / 8.599 | 0.273 / 0.316 | 1280.2 → 55.2 |
| 仓库丢弃一份 | 1.875 / 17.665 | 0.662 / 0.831 | 1633.8 → 409.9 |
| 任务领奖及保存 | 60.681 / 84.242 | 37.952 / 68.106 | 9304.9 → 6455.5 |

无渲染目标仍包含命令代理、状态日志和晋升通知检查，不是纯规则成本。静态索引共享直接影响这些共用查询；任务保存也同时受共享投影改动影响。此为合并方案的效果，未做单项消融，不能将总收益精确分摊给每一个改动。

人物完整重复刷新中位数为 5.042 → 3.790 ms，分配 2471.5 → 1023.6 KiB；人物 DTO 查询为 3.316 → 1.994 ms，分配 2288.9 → 821.3 KiB，但其 P95 为 11.318 → 12.438 ms，未改善。其他场景的重复刷新、DTO 分配均不变：移动 17.5/0.1 KiB、仓库 26.7/7.4 KiB、任务 20.6/2.4 KiB。仓库重复刷新中位数从 1.237 到 1.314 ms，有小幅波动，不能宣称所有指标都下降。

任务带 UI 的 P95 仅降低 9.8%，显著低于中位数的改善；打开人物面板也仍有约 14.8 ms 的 P95。GC、native 投影与系统调度等尾部来源未单独归因，不以中位数承诺每次操作上限。

| 各进程同步中位数 ms | 前进程 1 / 2 / 3 | 后进程 1 / 2 / 3 |
| --- | ---: | ---: |
| 移动，带 UI | 4.779 / 4.434 / 10.934 | 4.332 / 2.982 / 3.216 |
| 打开人物面板，带 UI | 6.985 / 7.300 / 7.203 | 4.397 / 4.375 / 4.295 |
| 切换人物，带 UI | 3.529 / 3.642 / 3.549 | 2.290 / 2.324 / 2.282 |
| 仓库丢弃，带 UI | 3.625 / 3.422 / 3.536 | 2.050 / 2.070 / 2.015 |
| 任务领奖，带 UI | 63.092 / 64.431 / 64.610 | 47.025 / 39.075 / 40.689 |
| 任务领奖，无渲染目标 | 61.654 / 60.125 / 50.369 | 39.627 / 37.260 / 37.261 |

移动前第三进程有明显波动，任务后第一进程也较慢，因此保留各进程数据，不将合并降幅推断为任意机器或任意规模下的固定收益。

### 独立分段诊断与下一优先级

各阶段以下为独立 profile-after 进程每组 20 样本，非正式前后性能表的同批数据。

| 任务阶段 | 带 UI 中位数 / P95 ms | 无渲染目标中位数 / P95 ms |
| --- | ---: | ---: |
| 整体 command | 38.562 / 67.454 | 36.719 / 64.288 |
| SavePayloadBuild | 24.392 / 52.725 | 24.256 / 51.604 |
| Build 内：SavePayloadProjection | 24.290 / 52.623 | 24.137 / 51.499 |
| Build 内：PartySaveSnapshot | 0.097 / 0.115 | 0.098 / 0.110 |
| SavePayloadWrite | 4.606 / 6.719 | 4.634 / 4.981 |
| SaveIndexUpdate | 2.179 / 6.435 | 2.120 / 5.775 |
| SavePayloadDispose | 0.645 / 0.896 | 0.623 / 0.898 |

逐样本配对计算的 Projection/command 占比中位数为 66.44% / 69.71%。公共 payload 投影是当前最大的剩余阶段；人物保存快照约 0.1 ms、lease 释放约 0.6 ms，不应仅因为代码看起来有复制就继续优先改这两处。

独立 profile-before 的 SavePayloadBuild 中位数为 25.467 / 25.068 ms，profile-after 为 24.392 / 24.256 ms，P95 略增，不能宣称投影阶段耗时已有显著改善。该阶段分配从 5750.0 降至 4224.2 KiB（降低 26.5%），其中 after 投影自身约 4152.9 KiB。下一轮宜沿共享 projection/native wrapper 创建与全量保存边界继续测量，并保留类型、lease ownership 与提交失败语义；任务只是暴露该公共成本的观测入口。

这些区间存在父子关系，也可能分别遇到长尾；没有把不同样本或独立中位数相加成精确 command 成本分解。

## 正确性验证

最终构建 `dotnet build magic.csproj --no-restore` 退出 0，0 warning / 0 error。32 个相关 headless runner 最终均 PASS、正常退出 0，开启输出错误与 lifecycle correctness 检查。没有运行完整常规套件、BattleSim 或 Release 验证。

| 范围 | runner 与覆盖重点 |
| --- | --- |
| 新增投影回归 | `run_runtime_plain_projection_paths_regression`：5 个入口、两种 string 模式、标量/嵌套 roundtrip、精确错误路径、成功和异常路径的 lease 数量恢复 |
| 新增目录回归 | `run_progression_content_catalog_regression`：源字典修改、只读保护、人物隔离、独立服务重绑、公共 Setup 隔离、实际被动属性数值及 CM Setup/Dispose 后已有查询 |
| session 与存档 | `run_game_session_transaction_regression`、`run_save_serializer_quest_round_trip_regression`、`run_save_index_resilience_regression` |
| 任务与装备 | `run_quest_claim_transaction_regression`、`run_sets_31_40_quest_loot_regression`：正式奖励、失败恢复、重试/重复领取、唯一装备及读档 |
| 仓库 | `run_warehouse_mutation_transaction_regression`、`run_warehouse_discard_transaction_regression`、`run_party_item_use_service_regression`、`run_warehouse_preview_no_side_effect_regression`、`run_text_command_warehouse_use_regression` |
| 世界与据点 | `run_world_map_save_transaction_regression`、`run_settlement_persist_failure_rollback_regression`、`run_recruitment_transaction_regression`、`run_world_submap_regression`、`run_world_map_runtime_proxy_regression`、`run_settlement_forge_service_regression` |
| 战斗结算边界 | `run_battle_local_writeback_failure_boundary_regression`、`run_battle_loot_settlement_regression` |
| 成长与属性 | `run_attribute_source_context_regression`、`run_profession_assignment_service_regression`、`run_profession_rule_service_regression`、`run_skill_merge_service_regression`、`run_promotion_selection_typed_regression`、`run_profession_ranks_1_20_regression`、`run_contingency_charge_transaction_regression`、`run_effective_mp_reservation_regression`、`run_racial_hit_point_growth_regression`、`run_character_management_practice_regression` |
| 人物 UI 数据 | `run_party_management_capture_regression`、`run_party_management_refresh_regression` |

初轮 session 新测试错误地假定新建存档不含 pending world scope，实际初始化 unique pool 会产生该标记。已改为完整比较捕获时的真实保存状态，并复跑通过。检查原始日志还发现既有据点测试夹具缺特质定义、使用无效 synthetic quest provider，以及读档后清理仍回写退休队伍；已修复夹具内容与重新绑定，不屏蔽日志、不放松断言。修正后仅重跑这两个 runner，其余 30 个不重复；两轮之间生产代码没有变化。

最终 session runner 的 9 条 `session.party.retired_graph` 对应明确断言的旧图拒绝负例；据点 runner 无结构化错误。其余相关 runner 无非预期错误或 lifecycle fatal。没有以单独打印 PASS 代替进程退出状态。

## 版本与限制

before 与独立 profile-before：3,739 个源码/场景/内容及相关工具文件，清单 SHA-256 `6d5229043bb7916136b335422f9caffc11da64a2dd130de5f8b2e3f2c2537340`，Debug DLL `31760d9a8c6a7e4ed27fc5b4cff4683e27c59cc7d95ceef2b774002346fbb5e2`；两类进程各自前后稳定且互相一致。

首轮 32 项回归：源码清单 `54bdaa1127d57e28759807a9a83bc554e6cae9fd4d1fa10394620f14d8761ac8`，DLL `62f0229faed57eb58a06cf8676af5d8d2dc6c818d5adeb887f594366a291258f`。两项夹具修正后：3,743 文件，源码清单 `e2a7f04165a6ee316e8a722a9f3629584918387650a49f39630da91fbcd7004f`，DLL `0403f19133fbc4fd206da9e27bea51d9ac0b8ecc06e1e2bc4836a7fbe3fc2144`。复跑前后稳定。

before 到最终源码清单共 26 路径变化（22 修改、4 新增），均在本轮共享逻辑、诊断与对应回归范围；文档和媒体不在该指纹范围。新增诊断及任务回归已包含在 before，所以不计入这 4 个新增文件。基准 workload/计时边界未修改。

after 三个原生进程和 profile-after 的源码/DLL 指纹均与最终复跑一致，并在各次测量前后稳定。6 个正式基准进程各 459 条结构化记录；profile-before 为 859 条、profile-after 为 1009 条（增加三个子阶段），全部退出 0，均有最终 PASS，无非预期结构化错误或 lifecycle fatal。相关 33 路径的 `git diff --check` 通过，未发现冲突标记；本轮所需未跟踪文件均为 C# 或 Markdown，无媒体或临时测量文件混入。

本轮是公共层的局部落地，不能据此宣布整个系统完成事件驱动改造。后续仍需根据真实玩法频率、存档规模及失效边界决定是否做 dirty-domain 刷新、进一步减少总存档投影或属性结果缓存；不能在仍有直接可变状态写入的条件下贸然依赖缓存或广播事件替代完整检查。

临时产物清理受到环境限制：自动审批拒绝了针对本任务绝对路径、包含目录边界与 reparse point 检查的 PowerShell 删除命令，仅返回 `blocked by policy`，未提供更具体理由。没有改用其他途径绕过；临时日志、指纹、辅助脚本及隔离引擎缓存仍位于仓库外 `C:\Users\lu\AppData\Local\Temp\magic-animation\quest-claim-20261115-063103`，没有加入变更集。
