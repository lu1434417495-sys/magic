# 移形换位动画

`mage_dimension_swap` 的 `position_swap` 效果由 `BattleSpecialSkillResolver` 调用既有 `BattlePositionSwapRules` 结算。合法计划通过后，`BattlePositionSwapPresentationCapture` 在敌方豁免和原子提交周围冻结双方起止快照；成功、抵抗、免疫、提交失败分别发布 typed 结果。非法目标或屏障阻断在命令校验阶段拒绝，不生成成功动画。

`BattlePositionSwapPresentation` 经 `BattleEventBatch → BattlePresentationDelta → WorldMapSystem → BattleMapPanel → BattleBoardController` 的共同动作队列交给 `BattlePositionSwapPresentationPlayer`。记录包含双方各自的真实坐标、地形高度、占地、朝向和状态；显示层不从对方位置猜测落点，也不重新执行豁免、位移、扣费或 TU 推进。技能 JSON、伤害、资源消耗、冷却及熟练度规则保持原有定义。

## 节奏与结果

施法者起手抬杖，两端同时形成青蓝与紫色空间环；两人同步消隐，在全隐间隔之后同一事件投影双方实际落点，再重构人物并收束余光。交换不播放中间格行走。两端使用各自的地形高度与占地尺寸；血条及方向装饰跟随人物淡出。抵抗和免疫让空间环在原地碎散，目标血条上方显示对应结果，不交换人物。

| 时刻 | 成功交换 |
| --- | --- |
| 0–0.32 秒 | 抬杖聚能，双端空间环展开 |
| 0.32–0.49 秒 | 双方同步晶格消隐 |
| 0.49–0.57 秒 | 双方完全不可见，仍保持旧位置 |
| 0.57 秒 | 同一事件投影双方真实落点和地形深度 |
| 0.57–0.75 秒 | 双端人物重构，血条恢复 |
| 0.75–1.02 秒 | 余光消退并完成清理 |

抵抗、免疫与提交失败不进入消隐或落位事件；0.49 秒恢复施法者正式站姿与血条锚点，播放原位消散。普通抵抗与魔法免疫各自显示对应飘字。

临时姿态、材质、符环和音源由播放器拥有，复用 `BattlePresentationBodyPose`、`BattlePresentationResources` 和 `BattlePresentationEventCursor`。结束、跳过、取消或棋盘重建时先恢复双方借用资源，再投影真实终态；宿主完成最后的正式快照同步后恢复战斗推进。程序特效由 `BattlePositionSwapEffect` 绘制，消隐和声音复用既有闪现素材。

## 验证入口

- `tests/battle_runtime/skills/run_mage_dimension_swap_regression.cs`：正式技能规则、预览、消耗、熟练度、AI、拒绝分支及换位事实。
- `tests/world_map/runtime/run_dimension_swap_presentation_regression.cs`：正式命令进入共同播放队列、双方同步消隐和落位、高差与四向、豁免结果、长帧和取消清理。

原生截图使用 `MAGIC_DIMENSION_SWAP_CAPTURE_DIR` 指定输出目录，`MAGIC_DIMENSION_SWAP_CAPTURE_SEQUENCE=1` 记录连续帧；执行前先 `dotnet build magic.csproj`，再以非 headless 模式运行上述表现 runner。截图来自受控正式命令场景及生产渲染链，不代表自然玩家旅程或完整应用 E2E。
