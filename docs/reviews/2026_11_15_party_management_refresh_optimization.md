# 人物管理数据重建与局部刷新优化验证

本轮实现后，同一基准中的人物选择同步中位耗时降低 70.5%，打开面板降低 26.9%，重复完整刷新降低 51.6%。快照仍与真实角色图隔离，普通强制刷新仍重新捕获数据。

## 实现边界

- `CharacterManagementModule.PartyPresentation.cs` 在一次成员捕获内复用有效属性和永久修炼属性：显示属性及 MP/Aura 修炼原先共构建五次属性，现在构建两次；展示用特性与套装评价也共用一次聚合。没有跨捕获保存这些结果，没有修改属性、装备或修炼规则。
- `PartyManagementWindow.ShowParty(view, selectedMemberId)` 合并发布与选中恢复。同拓扑列表只改变化行文字，保留有效选择、页签与滚动；同成员重复选择不格式化详情。显式 `SetPartyView` / `RefreshView` 仍强制读取已发布的 detached 内容。
- `WorldMapRuntimeProxy` 仅对已经打开人物 modal、成功且未替换 party 的选择命令使用局部呈现。它复用窗口快照，继续刷新状态、日志和晋升提醒。首次打开、隐藏窗口、目标未发布、命令失败及其他命令均走新快照路径。普通 `RenderFromRuntime` 不复用旧数据。
- 去掉触发术修改后的第二次人物快照构建；第一次正式 render 已发布更新事实。
- 没有全局事件总线或不完整 revision 缓存。外部直接修改可变角色图后仍需显式 render/publish；纯选择命令不承担刷新未发布数据的职责。存档格式和业务提交顺序未改变。

当前合同见 [队伍窗口数据边界](../design/ui/party_management_data_boundary.md)。

## 同基准比较

工作区为 `E:\game\magic`，`main`，HEAD `b7cc42b945c9d29e17c93f1c4abe37266ecb1c1b` 加共享工作区修改。本轮重新运行优化前基线，没有直接拿上轮历史数字作为 before。

完整沿用 `tests/world_map/benchmarks/run_world_ui_refresh_benchmark.cs`，该基准源码前后未修改。Debug、Godot 4.6.2 stable mono、Windows Vulkan Forward+、1600×900，AMD Ryzen 9 5950X / RTX 5090 D v2。优化前后各 3 个独立原生进程；每项每组预热 5 次、采样 20 次，第二轮反转 UI / 无渲染目标顺序，每个统计单元 60 个有效样本。所有 6 个进程正常退出 0，各输出 459 条结构化记录，外层没有检测到输出错误或生命周期 fatal。

200×200 测试世界、2 名成员、小库存。每个进程各组加载相同初始存档字节，但进程之间重新生成初始人物/世界；本次并非跨前后逐存档配对实验。AppData/XDG 和测试保存目录均隔离。计时为同步调用 `Stopwatch`，分配为当前线程 `GC.GetAllocatedBytesForCurrentThread`；不包含输入传播或完整 GPU 帧成本。具体夹具与未计时操作同 [前一轮验证说明](2026_11_15_event_driven_validation.md)。

| 人物管理操作 | 优化前中位数 / P95 ms | 优化后中位数 / P95 ms | 中位耗时降低 | 分配中位数 KiB，前 → 后 |
| --- | ---: | ---: | ---: | ---: |
| 打开面板，含命令与 UI | 9.444 / 18.327 | 6.903 / 15.857 | 26.9% | 5201.5 → 3751.9 |
| 选择成员，含命令与 UI | 11.952 / 20.460 | 3.531 / 11.450 | 70.5% | 5414.2 → 1466.4 |
| 不变状态的完整重复刷新 | 10.425 / 18.297 | 5.043 / 12.906 | 51.6% | 4133.2 → 2477.5 |
| 独立完整 DTO 构建 | 5.182 / 13.121 | 3.323 / 11.070 | 35.9% | 3541.4 → 2289.2 |

选择成员的托管分配中位数降低 72.9%，完整 DTO 构建降低 35.4%。完整 render 探针仍强制捕获，没有通过跳过刷新来改变该基准的语义。

| 同步中位数 ms | 优化前进程 1 / 2 / 3 | 优化后进程 1 / 2 / 3 |
| --- | ---: | ---: |
| 打开面板 | 9.377 / 9.524 / 9.382 | 6.899 / 6.888 / 7.047 |
| 选择成员 | 12.134 / 12.580 / 11.822 | 3.495 / 3.604 / 3.533 |
| 完整重复刷新 | 10.298 / 10.969 / 10.388 | 4.974 / 4.992 / 5.082 |
| 完整 DTO | 5.151 / 5.363 / 5.156 | 3.225 / 3.322 / 3.336 |

无渲染目标的打开面板中位数为 1.595 → 1.582 ms，选择成员为 1.592 → 1.606 ms；该对照基本不变，符合本次只减少呈现工作和快照构建的范围。其 P95 仍有波动（选择 5.528 → 9.015 ms），不将尾部调度/GC 波动解释为领域逻辑优化。

基准中其他操作也完整执行，作为范围外对照：

| 操作，带 UI | 前中位数 / P95 ms | 后中位数 / P95 ms |
| --- | ---: | ---: |
| 世界移动 | 4.495 / 12.788 | 4.457 / 14.300 |
| 仓库丢弃 | 99.200 / 105.427 | 98.337 / 103.159 |
| 任务领奖及保存 | 63.753 / 72.599 | 61.593 / 89.388 |

不把这些小幅变化归因于本次优化；尤其领奖尾部耗时没有改善。本轮没有调整其事务或保存路径。

## 正确性与原生检查

`dotnet build magic.csproj --nologo -v minimal` 正常退出 0，0 warning / 0 error。以下 9 项回归串行执行，全部正常退出 0；外层开启输出错误与生命周期检查，没有错误标记或异常退出。

| 回归入口 | 核验重点 |
| --- | --- |
| `tests/progression/core/run_party_management_capture_regression.cs` | 真实内容双轨修炼逐字段对照、套装/特性、MP 预留、深复制与重捕获 |
| `tests/world_map/ui/run_party_management_window_regression.cs` | 选中回退、页签/滚动保留、同实例显式刷新、失败编队同步恢复 |
| `tests/world_map/ui/run_party_management_refresh_regression.cs` | 真实 world 场景选择、强刷、重开、编队/队长更新、失败/隐藏/缺成员回退 |
| `tests/world_map/ui/run_party_character_details_regression.cs` | 档案详情内容及页签合同 |
| `tests/world_map/ui/run_party_exploration_tools_regression.cs` | 探索页查询与手动检定 |
| `tests/world_map/runtime/run_game_runtime_party_command_handler_regression.cs` | 正式编队命令 |
| `tests/world_map/runtime/run_world_map_runtime_proxy_regression.cs` | 命令代理及 modal 合同 |
| `tests/progression/core/run_character_management_practice_regression.cs` | 修炼运行规则 |
| `tests/world_map/ui/run_contingency_setup_window_regression.cs` | 触发术窗口与预留相关展示 |

原生界面检查使用正式 world_map 场景、真实指针、隔离存档，分别在 1280×720 和 3840×2160 下打开人物窗口、切换页签、滚动和关闭。首次原生运行暴露了既有捕获脚本问题：720p 第九个“探索”页签位于横向滚动区外，脚本直接点击隐藏页签的空矩形，实际返回概览，退出 1。该导航代码及九个页签已存在于优化前版本；没有据此改动生产布局。

捕获脚本现通过真实指针点击原生左右滚动箭头，拒绝零尺寸或越界页签矩形，并使用有界重试导航。修正后重新构建，0 warning / 0 error；原生 runner 正常退出 0，无输出错误或生命周期 fatal。两个分辨率全部九页签、滚轮与关闭断言通过；人工检查了概览、属性、技能、装备、特性、成就滚动和探索页截图，确认 720p 探索页已能访问。这是正式渲染路径的受控夹具验证，不是自然成长/获取流程验收。

## 取证版本与限制

- 优化前源码清单 3734 文件，SHA-256 `620f198a205839f631ca561217ed73a9a56d9e871623d8bd2982ea47afd4f788`；Debug 程序集 `7cca45c6692c1ca544cecb1af46520d4471ff9f8ef8ecd9be4a530786de0b274`。三轮前后稳定。
- 优化后测量及 9 项回归源码清单 3736 文件，SHA-256 `5013cfad24c36ece8bcf9564ec02ecb894eae06234e9290c6efd5aa3ea98f84b`；Debug 程序集 `adcdaf078ea45805df647e77bd19c18be96394eb9d5b454b5eebd783b53c4008`。三轮及回归前后稳定。
- 最终原生验收源码 SHA-256 `3323ee5458b23455eb1f539c324cf9770ddd9636bc64783cb6ce6fbfdba94fc4`；Debug 程序集 `8a6b5ea2acd34cf2c94efa0b9c5e043ee9447ef1994f00717698a7bb83f6a624`。验收前后稳定。相较性能测量版本，仅 `tests/world_map/ui/run_party_character_details_regression.cs` 的捕获导航修正发生变化，生产代码、场景、内容及基准均未再改变；没有将旧程序集描述成最终程序集的测量。
- 清单覆盖 scripts/scenes/data/tests 和相关架构/生成工具的源码、场景与配置，不包含图片/缓存或文档。它描述组合工作区，不能作为 HEAD 独立提交的验证。
- 本轮没有完整常规回归、Release/GPU 性能、大队伍规模验证或自然游玩频率统计。三轮小夹具结果支持该局部优化，不代表整局帧率提升 70%。

自动审批拒绝了核验绝对路径后的递归清理，也拒绝了随后按已核验具体文件名删除截图、日志和脚本的更小范围操作，均只返回 `blocked by policy`，没有更具体原因。未继续尝试绕过；119 个本次临时文件仍位于 `C:\Users\lu\AppData\Local\Temp\magic-animation\party-refresh-20261115-042325`，包括截图、日志、辅助脚本和隔离用户目录文件。它们全部在仓库之外，没有加入变更集。维护源码、回归入口和此记录作为可复现交付；未提交 Git。
