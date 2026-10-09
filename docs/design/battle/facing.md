# 战斗面向

状态：Current / Implemented。核对日期：2026-09-18。

## 状态与方向

`BattleUnitState.Facing` 是真实面向的唯一存储，通过 `SetFacing` 写入。`BattleFacing` 按棋盘轴定义 East、South、West、North；在等距画面中分别朝右前、左前、左后、右后。单位放置完成后，开战编排使其朝向存活敌方单位占地中心的平均位置。主轴决定方向；斜向等距时优先保留两个候选方向中的当前面向，否则按 X 轴决定。

面向进入只读 view、gameplay/preview clone、单位 canonical codec、plain snapshot、AI mutation snapshot 和 detached AI/board snapshot。单位 codec 当前为 74 个必填字段，`facing` 为 0–3 的整数，缺失或非法值被拒绝；没有旧 payload 迁移。角色持久存档不保存战斗面向，存档版本不变。

## 行动怎样改变面向

上述真实面向受通用锁向规则约束。锁向期间移动、冲锋和攻击仍合法，但不改变防御朝向；攻击人物贴图临时面向目标，收招恢复真实面向，脚底方向标记与反击检定始终读取规则朝向。正常结束时锁向仍有效则跳过自由选向，再消费状态；提前到期或净化恢复正常选向。完整状态与表现合同见[锁向与影缝](facing_lock.md)。

普通移动每成功移动一格就沿该步转向；阻挡前已经走完的路径决定最终面向，起步失败不转向。没有额外 AP、移动力或 TU 费用。冲锋逐格转向，踏步攻击到位后再面向攻击目标。明确的 `source_retreat` 使用 Preserve 策略；底层直接换位、击退、拉拽等位移不自行改面向。

合法主动攻击和定向技能在成本提交后、效果结算前面向主目标/瞄准格，未命中也保持该方向。先做合法性和成本检查，预览、取消或非法命令不转向。多目标命令采用主目标或首个目标；自身目标和自身占地内瞄准不改方向。地面型 Blink、Retreat、Evasive 自身位移的目标格是落点，不触发主动瞄准转向。

`FaceCommittedSkill` 只接受当前行动单位的主动命令来源。反击、装备反应、预触发和 timeline 延迟释放不能覆盖其真实面向。被攻击不会转身。施法准备成功时朝向目标，后续释放保留准备后确认的面向。

## 侧击与背击

`BattleFacingRules` 用双方占地中心计算目标到攻击者的平面向量，不使用高度。正前/正后各为严格 90° 扇区；其余为侧面，45° 分界归侧面。重叠中心按正面处理。

`BattleHitResolver.BuildSkillDefinitionAttackCheck` 在本次攻击检定中应用：正面不变、侧面 AC −1、背面 AC −2。有效 AC 下限仍为 1，目标实际属性和状态不变。`AttackCheckInput` 携带方位及实际扣减值，复制/优势/暴击策略保留这两个事实；HUD 命中文本注明侧击或背击来源。

修正只影响对 AC 的攻击检定。豁免、持续伤害、直接效果和必中的执行不因此获得额外收益，也不附加伤害或暴击率。玩家命中预览、正式掷骰和 AI 技能命中评分消费同一命中规则。

## 行动结束

`BattleRuntimeModule.Facing` 在命令的反应队列排空后处理结束。手动单位主动等待或 AP 耗尽时进入 `ChoosingFacing`，保留 active unit，不推进时间，不执行回合结束钩子。确认命令 `ConfirmFacing` 写入方向后，才调用唯一的 `BattleTimelineDriver.EndActiveTurn`。AP 尚有剩余可用 `CancelFacing` 返回行动；耗尽后不能取消结束。

死亡、跳过行动、麻痹、石化、时间静滞等失去行动能力的单位不获得转向机会；AI/混乱接管自动结束。AI 枚举四方向，使按敌人距离加权的侧背暴露最小，平局保持当前面向。结束时的装备反应、状态消费及目标结算仍走原有反应边界和 objective mutation 根。战斗终局覆盖面向选择，不等待额外输入。晋升等 modal 打断最后一次行动后，恢复推进时先完成 AP 耗尽处理。

## 展示与输入

`BattleHudCommandDockSnapshot` 投影选择阶段、单位、坐标、真实面向和能否取消。`BattleMapPanel.Facing` 在脚边提供四个按钮；悬停只改变本地 token 的显示，离开恢复真实方向。点击或方向键确认；Enter 保持真实面向，Esc 在允许时返回行动。文本测试入口可用 `battle face <up|down|left|right>`；`battle wait` 在选择阶段确认当前方向。`GameRuntimeSnapshotBuilder` 的单位投影提供 `facing` / `facing_label`，文本快照显示方向。

`BattleDirectionMarker` 是独立的 Godot `Node2D` 方向组件，统一拥有镂空箭形、地面底板、选中/悬停强调及锁向绳线。四向按钮、所有阵营的人物与怪物、无贴图徽章单位都实例化它，不再分别绘制方向图形。两个投影轴来自 `TileMapLayer.MapToLocal` 的同高格位差，箭尖和侧翼均在该平面内构造。组件仅保存展示状态，真实方向仍归战斗运行时。

`BattleFacingDirectionButton` 负责输入与点击区，将绘制交给子组件；`BattleMapPanel.Facing` 负责棋盘到 HUD 的位置和缩放变换。单位侧的组件挂在 `UnitDecoration/DirectionMarker`，通过 `TokenDirectionMarker()` 访问，继承装饰节点的隐藏与淡出。普通标记向脚外留出空间并具有独立绘制层，避免被人物遮断；阵营色与当前方向金色保留。最小缩放下四向按钮保持可读且点击区不重叠，选择期间暂时隐藏单个单位标记，退出后恢复。临时攻击转身不修改被锁定的防御标记。

`BattleSimExecutionLoop.AdvanceStep` 为自动驱动的手动等待策略确认当前面向；纯 AI 单位仍由 runtime 自动择向。应用 E2E 驱动识别选择阶段，通过实际确认按钮继续旅程。

`BattleUnitFacingArt` 登记十组四向人物外观。单幅贴图单位继续显示原图，并通过脚底箭头表达真实面向。四向资源共享组内缩放，切换时同步脚底锚点、接触阴影、血条和 alpha 拾取数据。UI 不向 runtime 写入预览方向。

普通移动继续使用 `BattleMovementPresentation` 的真实路径及每步真实朝向、锁向标记；`BattleBoardController.Movement` 在各段位置插值前消费对应事实，最后刷新 runtime 最终快照。不会提前显示终点面向，也不改变原有逐格动画或输入暂停边界。

## 验证入口

- `tests/battle_runtime/runtime/run_battle_facing_regression.cs`：方位边界、大体型、AC、只读预览/AI、clone/codec、实际移动、后撤、未命中转向、结束选择/取消与时间冻结。
- `tests/battle_runtime/ai/run_battle_ai_unit_snapshot_regression.cs`、`run_battle_ai_mutation_guard_regression.cs`：detached 面向与只读守卫。
- `tests/battle_runtime/rendering/run_battle_player_sprite_regression.cs`：十组人物的四向真实资源、脚底和血条；人物与敌方徽章共用方向组件，且组件随装饰节点隐藏和恢复。
- `tests/world_map/runtime/run_battle_movement_presentation_regression.cs`：受控场景中通过真实输入验证 1280×720 / 3840×2160 的路径方向、四向悬停、取消、确认，以及不同缩放下选择器与实际棋盘轴的对齐；不是完整应用旅程 E2E。
