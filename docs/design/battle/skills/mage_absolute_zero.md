# 绝零坍缩

生产定义为 `data/configs/json/skills/mage_01.json` 中的 `mage_absolute_zero`。2026-09-21 按已确认方案落实，全等级固定 **1AP**；仍为书籍主动技能、advanced 成长档。

## 等级与机制

指定视线内地格，半径 2，切比雪夫范围最多 5×5 格，仅敌人，边界与屏障按正式结算裁剪。不耗体力或斗气，不产生真实 TU 蓄力。

当前地面技能的 `requires_los` 门禁会在范围内存在被屏障阻断的效果格时拒绝命令；此时不消费 AP/MP，也不播放成功坍缩。播放器仍支持脱离运行时事实中的裁剪/阻断分支，制作工具可单独预览该视觉分支，不能将其当成本技能可以穿过屏障施放的证明。

| 等级 | 寒冰伤害 | MP | 射程 | 冰封 TU | 冷却 TU |
|---|---|---:|---:|---:|---:|
| 0 | 6D6 | 100 | 5 | 40 | 160 |
| 1 | 6D6 | 90 | 5 | 40 | 160 |
| 2 | 6D6 | 90 | 6 | 40 | 160 |
| 3 | 8D6 | 90 | 6 | 40 | 160 |
| 4 | 8D6 | 90 | 6 | 40 | 120 |
| 5 | 8D6 | 90 | 6 | 60 | 120 |
| 6 | 8D6 | 80 | 6 | 60 | 120 |
| 7 | 10D6 | 80 | 6 | 60 | 120 |

每名目标一次体质魔法豁免，DC 使用施法者智力法术 DC。成功伤害减半且不冰封；失败承受完整伤害，存活且通过状态门禁才冰封。伤害、护盾、抗性、易伤和豁免的顺序沿正式解析器。寒冰伤害免疫与魔法状态免疫是不同门禁，前者不自动授予后者。

冰封使用伤害上的 `save_failure_status_id: frozen` 和 `skip_turn: true`。轮到行动时清空行动点与移动点并跳过行动；受伤不解除，净化、到期和死亡移除其可见表现。刷新不叠加强度，也不缩短较长的剩余时间。JSON 的 `power` 为 0，以免给伤害额外加 1；状态合并器将附加状态的最低强度投影为 1。

## 熟练度与成长

`damage_dealt` 配合 `per_target_rank`、基础量 2：每次施放每个普通/精英/Boss 目标分别 2/4/6 点，实际伤害或护盾吸收才计入；冰封不另记一次。战斗评级独立给予 0/2/4/6 点。

0→7 每级门槛依次 40、70、110、160、220、300、400；累计 40、110、220、380、600、900、1300。仅指定核心不解锁 6/7 级，仍需既有“该技能成长触发已完成”的晋升历史。成长保持智力 110、感知 20、意志 50，共 180 点属性成长进度。

若每场一次有效施放、命中 1～3 个普通敌人并获得评级 4，0→5 约需 60～100 场；这是明确假设下的估算，不是实测升级速度。1AP 提高了单次行动效率，高 MP 和 120/160TU 冷却继续限制持续使用；未以 BattleSim 校准整体平衡。

## 表现与所有权

`ground_presentation_style: frost_collapse` 绑定 `animation_profile_id: absolute_zero`。生产动画配置位于 `data/configs/json/presentation/battle_animations.json`，五个原声音效由 `tools/assets/generate_absolute_zero_audio.py` 生成并经 engine asset catalog 引用。

默认全程约 2.01 秒，属于结算后表现时间：0～0.44 秒四方向举杖聚能；0.44～1.02 秒霜纹、环绕冰晶与霜光向冰核收束；1.02 秒同刻接触，含 0.09 秒视觉停顿；随后 0.9 秒冲击环、碎晶、冰刺与收势。高等级增大冰核强度，实际范围不随视觉倍率扩张。单位不发生吸附位移。

调用链为 `BattleGroundImpactPresentationCapture` → `BattleEventBatch` → `BattlePresentationDelta` → 世界地图公共表现队列 → `BattleAnimationTemplate` → `BattleFrostCollapsePresentationPlayer`。捕获记录技能等级、逐目标真实状态 ID、受击前/接触/最终快照与有效格；播放器不重算伤害、豁免、状态或目标。

`BattleFrostCollapseEffect` 只按表现时钟绘制。`BattleBoardController.Frost` 与 `BattleFrostShellVisual` 根据存活单位的 `frozen` 状态投影持续冰壳；完整重绘、状态解除、死亡和取消播放后均以真实最终快照为准。伤害和冰封提示使用共享 `BattleDamageCaption`，锚定真实血条上缘。瞬态节点、声音和镜头震动由共享表现资源与震动 owner 清理。

制作工具 `scenes/dev_tools/battle_animation_preview.tscn` 提供“绝零坍缩”选项及伤害、豁免、护盾、击倒、屏障、失败样例，使用相同播放器，支持播放、暂停、逐帧与回退重建。样例不是战斗模拟。

## 预览与 AI

`BattleSkillPreviewService` 将伤害附带的 `skip_turn` 状态纳入条件状态预览；状态门禁通过 `BattleStatusApplicationRules` 统一处理。内容校验允许显式失败附状态的伤害携带跳过行动，其他生命周期组合仍按原约束校验。

`BattleAiScoreService.Effects` 使用正式豁免概率与状态合并规则估算额外控制：必杀目标、状态免疫、冰封到期前没有下一次行动、已有足够长的跳过行动状态均不增加控制价值。刷新只按额外时长比例计价；这不是完整未来回合模拟。缓存纳入附加控制标记、状态时长和下一次行动时间。评分不改变玩家命令合法性。

## 验证入口

- `tests/battle_runtime/skills/run_mage_absolute_zero_regression.cs`：0～7 级数据、单次豁免、护盾/免疫/致死、跳过行动与到期、熟练度和成长门槛、1AP 正式命令、AI 控制与缓存。
- `tests/world_map/runtime/run_absolute_zero_presentation_regression.cs`：隔离世界存档中的正式命令→表现队列→原生棋盘；四方向、空地/多人/豁免/护盾/免疫/死亡/高差/大体型/屏障/取消/卡顿/远距，720p 与 3840×2160。
- `tests/battle_runtime/presentation/run_battle_animation_preview_regression.cs`：制作工具结果切换、回退、临时资源生命周期。

原生 runner 的 `MAGIC_ABSOLUTE_ZERO_CAPTURE_DIR` 保存截图，`MAGIC_ABSOLUTE_ZERO_SEQUENCE=1` 保存首个 720p 四向样例中的向东逐帧序列。`MAGIC_ABSOLUTE_ZERO_CAPTURE_ONLY=1` 只运行四向与 4K 视觉样例，不能当成完整分支回归。
