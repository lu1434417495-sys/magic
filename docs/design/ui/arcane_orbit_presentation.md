# 轨道法珠表现

生产 `mage_arcane_orbit` 通过 `animation_profile_id: arcane_orbit` 选择 `orbit` 模板。原有自施、等级珠数、补满、时长、弓弩触发、独立接触攻击和复制武器骰规则不变。

## 事实与播放

`BattleOrbitFormationCapture` 在自施效果实际成功后发布 `BattleOrbitFormationPresentation`。四向施法动作先聚光，接触时按提交后的状态层数结珠，随后展开到角色腰部轨道。重施沿用同一组视觉节点并补满数量。

`BattleSkillExecutionOrchestrator.RangedWeaponReactions` 在消耗状态前冻结双方快照，反击结算后发布 `BattleOrbitReactionPresentation`，保存实际命中、伤害、护盾、免疫与终态。已有来袭射击通过 `BattleEventBatch` 的 `FollowUps` 保留这次独立反击；聚合仍吸收普通嵌套展示，但不能吞掉已声明的延后反击。父动作未发布时，子事实保留原有独立队列位置。

`BattleReactionSequencePresentationPlayer` 在来袭箭接触的同一帧启动反击，不等待弓箭收势。父动作完成清理后先恢复反击前快照，再创建反击播放器，防止父动作终态提前透露反击伤害。来袭伤害飘字从射击播放器转交给序列拥有，继续显示并随序列清理。

`BattleOrbitReactionPresentationPlayer` 立即消耗一珠，施法者身前闪出红色压缩力场，直线光矛快速回击。生产预设飞行约 64–119ms，接触时才更新目标生命；红白爆闪、双重力场冲击环、短停顿、后仰和短震突出反击冲击。落空光迹擦身消散，护盾保留吸收结果，击倒按实际终态淡出。反击没有额外起手或人物施法动作。

动作只消费冻结事实，不能重新检定或修改伤害、消耗、TU。取消会清理当前效果并同步已提交结果，世界播放主链随后完成最终投影，再恢复输入和时间推进。

## 常驻视觉边界

`BattleActionUnitSnapshotCapture.StatusVisuals` 将存活单位的有效状态 ID 和层数复制为只读 `BattleStatusVisualSnapshot` 集合；运行层不读取表现配置。动作快照和棋盘快照使用相同捕获入口。

显示层 `BattleOrbitVisualProjection` 读取 `battle_animations.json` 的 `orbit_status_profiles`，将 `arcane_orbit_ready` 映射到 `arcane_orbit` 预设。`BattleOrbitVisual` 归人物 token 所有，前后两层绕过人物身体、保持在血条下方，随 token 移动；状态移除、死亡及棋盘释放同步清理。轨道不读取运行时状态，也不写入存档。

声音复用已登记的雷电与射击资源；红色常驻法珠、轨迹和冲击由原生绘图生成，反击效果由 `BattleOrbitCounterEffect` 拥有。动画制作工具提供“轨道法珠·召唤”和“轨道法珠·反击”，可选择珠数、四向、距离、高差及伤害/落空/护盾/击倒样例。常驻轨道也使用预览的固定时钟，暂停、逐帧和倒退定位保持相位一致；预览参数不污染生产配置。

## 验证入口

- `tests/battle_runtime/skills/run_mage_arcane_orbit_regression.cs`：原有规则及召唤、补珠、命中/落空事实、快照隔离。
- `tests/world_map/runtime/run_arcane_orbit_presentation_regression.cs`：正式命令、世界播放、四向/珠数、父箭与反击顺序、长帧、取消、最后一珠、状态移除、拒绝命令和清理。
- `tests/battle_runtime/presentation/run_battle_animation_preview_regression.cs`：预览选择、阶段定位、暂停轨道及结果样例。

世界入口设置 `MAGIC_ORBIT_CAPTURE_DIR` 可记录原生阶段截图；`MAGIC_ORBIT_4K=1` 使用 3840×2160。这些是受控的生产渲染场景，不能当作自然玩家旅程验收。
