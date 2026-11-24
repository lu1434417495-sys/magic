# 仓库丢弃事务快照优化验证

仓库丢弃一件物品的同步中位耗时从 98.701 ms 降至 3.473 ms（降低 96.5%），托管分配中位数从 26437.9 KiB 降至 1661.2 KiB（降低 93.7%）。使用与前两轮相同的原生基准，重新采集本轮优化前后各三轮数据。事务暂存、失败回滚、装备实例完整性及旧队伍图防回写保障均保留。

## 改动与事务边界

`GameRuntimeFacade.WarehousePort` 原先在丢弃前通过 `CaptureRuntimeStateLease` 将包含世界和队伍的完整 session 状态投影为 Godot 字典，再还原为 plain；随后又通过 `GetWorldDataLease` 复制一次世界。丢弃服务只修改 party 仓库，不分配装备实例，也不修改世界、坐标或存档身份，这些世界快照没有必要。

本次仅对 `DiscardOneAndStage` / `DiscardAllAndStage` 使用专用 typed checkpoint：

1. mutation 前深复制完整 `PartyState`，同时捕获 session 自有的 `RuntimeSaveCheckpoint` 和选中成员。
2. 按原服务规则删除堆叠或指定装备实例。
3. 按原流程调用 `StagePartyStateInternal()`，包括 `GameSession.SetPartyState`、canonical party adopt、服务重绑及 fog 刷新。
4. stage 失败时恢复 party、保存标记和选择；session 的窄入口 `RestorePartyStateForRollback` 将被替换 party 登记为 retired，防止其他读者再次写回旧图。checkpoint 的 session owner 校验发生在替换前。

没有改为异步丢弃或取消快照；正常丢弃仍只 stage，后续 canonical flush 才写盘。磁盘写入失败不等于这条路径的 stage 失败。world 不参与此次 mutation，失败时不再以 session world 覆盖原本可能不同的 runtime world。加入/使用物品及其他事务继续使用原流程，尤其装备加入可能推进世界内的实例分配序号，未套用本次缩减。

现有通用 `RuntimeTransactionRollbackState` 没有直接复用：其 session 恢复入口与原 warehouse 全量恢复在 retired 图登记上有差别，本次使用窄 typed 入口维持原保障，避免改变其他事务。

当前合同见 [仓库与装备模块](../design/inventory/warehouse_equipment_module.md)。

## 同基准结果

工作区 `E:\game\magic`，`main`，HEAD `b7cc42b945c9d29e17c93f1c4abe37266ecb1c1b` 加共享工作区修改。人物管理优化已经包含在本轮 before；保留其他共享修改，未提交 Git。

- 基准源码 `tests/world_map/benchmarks/run_world_ui_refresh_benchmark.cs` 前后未改。
- Debug，Godot 4.6.2 stable mono，Windows 原生 Vulkan Forward+，1600×900；Ryzen 9 5950X / RTX 5090 D v2。
- 前后各 3 个独立进程，每项每组预热 5 次、采样 20 次，第二轮反转 UI / 无渲染目标顺序。以下各单元均为 60 个有效样本；P95 使用 nearest-rank。
- 测试世界 200×200，2 名成员，小库存；每次计时前通过原加入命令补入一份 `healing_herb`，计时内丢弃一份，并核验库存确实减少 1。加入操作、等待帧和初始化不计入丢弃区间。
- 同一进程的各组加载相同初始存档字节；进程间重新生成人物/世界，因此不是前后逐存档配对实验。AppData/XDG 与临时保存均隔离。
- 同步时间来自 `Stopwatch`，分配来自当前线程 `GC.GetAllocatedBytesForCurrentThread()`。这是命令调用成本，非 GPU 时间、完整输入延迟或完整帧率。

| 丢弃一份物品 | 优化前中位数 / P95 ms | 优化后中位数 / P95 ms | 中位耗时降低 | 分配中位数 KiB，前 → 后 |
| --- | ---: | ---: | ---: | ---: |
| 命令 + 原生 UI | 98.701 / 110.246 | 3.473 / 19.051 | 96.5% | 26437.9 → 1661.2 |
| 无渲染目标命令 | 96.855 / 106.237 | 1.813 / 16.971 | 98.1% | 26410.7 → 1634.0 |

带 UI 的 P95 降低 82.7%，仍存在尾部波动；没有把中位数当作每次操作的耗时上限。无渲染目标组仍包含命令日志、晋升通知检查等，不能将其称为纯仓库规则时间。

| 丢弃中位数 ms | 优化前进程 1 / 2 / 3 | 优化后进程 1 / 2 / 3 |
| --- | ---: | ---: |
| 带 UI | 104.475 / 98.666 / 96.960 | 3.532 / 3.464 / 3.422 |
| 无渲染目标 | 101.292 / 97.672 / 95.012 | 1.771 / 1.831 / 1.801 |

仓库不变状态的完整刷新中位数为 1.290 → 1.221 ms，分配仍为 26.7 KiB；窗口 DTO 查询为 0.021 → 0.026 ms，分配仍为 7.4 KiB。主要改善出现在事务准备路径，与此次移除全世界重复复制的范围一致；没有修改仓库 UI 刷新算法。

同一基准中的其他操作亦完整执行，作为范围外对照：

| 带 UI 操作 | 前中位数 / P95 ms | 后中位数 / P95 ms |
| --- | ---: | ---: |
| 世界移动 | 5.067 / 16.799 | 4.542 / 12.480 |
| 打开人物面板 | 7.401 / 16.696 | 7.024 / 15.518 |
| 选择人物 | 3.710 / 12.001 | 3.539 / 11.183 |
| 任务领奖及保存 | 60.998 / 74.129 | 62.201 / 84.324 |

不将这些范围外变化归因于本次优化；任务领奖没有改善。本轮基准只测丢弃一份堆叠物品，丢弃全部和指定装备实例有正确性回归，未另测其性能或大库存规模。

## 正确性证据

最终 `dotnet build magic.csproj --nologo -v minimal` 退出 0，0 warning / 0 error。9 项相关回归均正常退出 0；外层开启输出错误及 lifecycle correctness 检查，无 assertion/build/import/timeout/fatal 失败。

| 回归入口 | 重点 |
| --- | --- |
| `tests/world_map/runtime/run_warehouse_discard_transaction_regression.cs` | 新增真实 stage 失败、保存 checkpoint、装备实例、world 隔离、连续丢弃与最终读回 |
| `tests/world_map/runtime/run_world_map_runtime_proxy_regression.cs` | 仓库 use/add/discard 延迟保存及命令代理 |
| `tests/runtime/persistence/run_game_session_transaction_regression.cs` | session 提交、失败、保存锁、checkpoint、retired 图 |
| `tests/world_map/runtime/run_world_map_save_transaction_regression.cs` | 相邻世界事务与失败回滚 |
| `tests/warehouse/run_party_warehouse_quantity_batch_regression.cs` | 堆叠批量规则 |
| `tests/warehouse/run_warehouse_preview_no_side_effect_regression.cs` | 预览无副作用 |
| `tests/warehouse/run_party_warehouse_window_schema_regression.cs` | 窗口与实例 ID 合同 |
| `tests/text_runtime/headless/run_text_command_warehouse_use_regression.cs` | 文本仓库连续操作 |
| `tests/equipment/run_phoenix_rebirth_unique_acquisition_regression.cs` | 唯一装备流转 |

新增回归先通过正式 flush/load 验证带真实 `sharp_edge` 装备词条的 fixture 合法，再利用 `LoadSave` 退休旧队伍图，使丢弃完成 mutation 后的 `SetPartyState` 真实返回失败，不增加生产故障注入开关。断言包括：

- 单件装备与堆叠全部的回滚，实例 ID、耐久和词条数值恢复，另一个同名实例不丢失。
- runtime/session 重新绑定同一 canonical party，选中成员保留；回滚替换的旧 session 图仍被拒绝写回。
- dirty scopes、save lock、last error/reason、post-decode 标记与原因完整相等。
- 原本不同的 runtime/session world step 分别保持不变；跨 session checkpoint 在替换 party/dirty 之前被拒绝。
- 连续丢弃 one/all 只产生 pending dirty，flush 前磁盘仍是原库存，flush 后重新读档为最终库存。

预期的 `session.party.retired_graph` 负例按事件捕获，并检查没有其他错误。第一轮新增回归的清理阶段也出现过一条该事件：最终读档后 runtime 尚未 adopt 新 party，退出 flush 拒绝旧图；已修正测试清理，重新构建并复跑新增回归，正常退出且 stderr 为空。既有 session transaction 回归自身的 retired_graph 拒绝日志是其明确测试的负例。没有把这些结构化日志与 GodotSharp 生命周期失败混为一谈。

## 版本与可复现性

- before：3736 个源码/场景/内容及相关工具文件的清单 SHA-256 `3323ee5458b23455eb1f539c324cf9770ddd9636bc64783cb6ce6fbfdba94fc4`；Debug DLL `8a6b5ea2acd34cf2c94efa0b9c5e043ee9447ef1994f00717698a7bb83f6a624`。三轮前后稳定。
- after：3737 个文件，清单 SHA-256 `35b3f0257395317720c59debea3094bf64266448f85e625226f3967f6c24974e`；Debug DLL `41e31bb4a835c98956e10c6826f21002d758f81b303c3d590b4710a1eb3880bf`。新增回归最终复跑与优化后三轮前后稳定。
- 初轮 9 项回归的 DLL 为 `0288bf2be24e82a5b3bbef4d133b1bf25b5ac80ad14af1d445adf23ab93ec956`，源码清单 `4067ae641e444dd7e4acdac61ff88eedf604138fd82e2385476363a55a885f18`；此后只修正新增测试的清理和断言，生产代码没有再变化。其余 8 项没有无意义重复执行。
- before → after 清单只变动两个生产文件及新增回归文件；基准源码未变。文档不参与该源码清单。
- 6 个原生基准进程各输出 459 条结构化记录，全部退出 0，没有非预期输出错误或生命周期 fatal。完整方法和运行入口沿用 [初始基准说明](2026_11_15_event_driven_validation.md)。

本轮没有完整常规回归、Release/GPU 性能、独立大库存基准或自然游玩频率统计。

测试存档已由各夹具清理。自动审批拒绝了本次已限定绝对路径的临时目录清理，仅返回 `blocked by policy`，未提供更具体理由；未尝试绕过。仍有 85 个日志、JSON 测量/指纹、引擎缓存及辅助脚本文件位于 `C:\Users\lu\AppData\Local\Temp\magic-animation\warehouse-discard-20261115-060157`，没有 `.dat` 测试存档残留。全部位于仓库之外，没有加入变更集。
