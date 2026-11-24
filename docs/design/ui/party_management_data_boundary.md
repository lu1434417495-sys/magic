# 队伍窗口数据边界

`WorldMapRuntimeProxy.GetPartyManagementViewDataTyped()` 使用 `PartyManagementViewBuilder.Capture` 构建 `PartyManagementViewData`，`WorldMapSystem` 在打开或刷新队伍窗口时发布该快照。

快照只包含编队 ID、队长/主角 ID、脱离真实状态的成员副本和派生展示事实。成员的 progression、equipment、trait 等嵌套状态通过 `DuplicateState()` 复制，不携带仓库、任务日志或完整队伍存档图。成员副本可供窗口格式化读取；它不是 canonical state，也不作为业务提交来源。

构建器通过 `IPartyManagementViewQuery.CaptureMemberView` 一次取得成员的属性、有效特性、套装评价、身份摘要、晋升方案数量及两轨修炼投影。`CharacterManagementModule` 在本次捕获内复用有效属性与永久修炼属性，MP/Aura 两轨共享这两份结果；展示用有效特性与套装评价也来自同一次聚合。复用不跨捕获，不改变属性规则。窗口不保存该模块或查询提供者。身份摘要仍使用现有的 detached Godot 字典合同。

`RefreshView()` 只渲染已发布的快照。真实角色状态改变后，调用者必须发布新快照；测试 fixture 同样通过 `SetPartyView` 更新，不能经窗口取得真实成员再修改。关闭窗口清除快照与本地列表。

`ShowParty(view, selectedMemberId)` 合并发布与选中恢复，只刷新一次。显式有效的成员 ID 优先，否则保留仍有效的当前选择，再回退到首个可展示成员。同一编队拓扑只更新变化行的文字，保留列表滚动；本地切人只更新选中、按钮与详情，同成员重复选择不重新格式化。`SetPartyView` 和 `RefreshView` 均保留显式刷新语义，即使调用者传入同一个 detached 实例，也会读取其当前内容。

`WorldMapRuntimeProxy.CommandSelectPartyMember` 仅在命令成功、命令前后均处于人物 modal、party 未被替换时，允许 `WorldMapSystem` 复用窗口已发布的快照。状态文案、日志和晋升提醒仍刷新，地图无需重绘。窗口隐藏或无法选中目标时重新捕获。其他命令（包括失败）、普通 `RenderFromRuntime`、关闭后重开仍重新发布快照；没有用 party 引用或晋升 revision 充当通用数据版本。外部直接修改可变角色图后，调用者应显式 `RenderFromRuntime`，不能期待纯选择命令代替数据发布。

编队、队长、仓库、触发术及晋升仍通过原有 signal 提交意图。窗口内的列表调整不会写入真实队伍；队长移入替补仍先发编队信号、再发队长信号。最终命令继续检查当前真实状态。

`PartyRosterRules.MaxActiveMemberCount` 是上阵人数上限的唯一来源。窗口、编队命令和存档校验共用该常量，当前上限为 4；存档版本及序列化格式不变。

相关回归：`run_party_management_capture_regression` 检查真实内容下的双轨修炼、装备、MP 预留及捕获隔离；`run_party_management_window_regression` 检查嵌套状态隔离、显式刷新、选择/滚动保留、信号顺序和详情内容；`run_party_management_refresh_regression` 检查正式世界场景的命令选择、强制刷新与重新打开；`run_party_character_details_regression` 检查人物档案页签与原生界面；`run_game_runtime_party_command_handler_regression` 检查正式编队命令。
