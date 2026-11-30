# 三种地面技能与持续控制场

生产内容在 `data/configs/json/skills/mage_04.json` 和 `mage_05.json`。数值和升级意图见 [重设计方案](../../archive/implementation-plans/landed/mage_ground_trio_redesign.md)；本页记录运行时归属，验收结果单独记录在评审报告。

## 技能身份

- 黑曜石碎群：固定半径 1 的伤害技能。每个目标结算主伤害时读取其已有 `armor_break`，达到门槛后应用当级倍率；不施加、消耗或刷新破甲，也没有第二次伤害检定。表现事实中的 `BonusConditionMet` 驱动“破甲联动”反馈。
- 冻雾爆：一次寒冰伤害后留下霜地。自愿移动进入覆盖格时，地面单位按目标足迹内最高额外费用支付，飞行不支付；不再施加随单位移动的 `slow`。
- 沙暴术：一次斩击伤害后留下沙尘。远程武器与明确声明的投射法术，在所有合法足迹射线都经过沙尘并集时获得一份攻击劣势；双方均受影响。直接效果、豁免伤害和必中攻击不因此进行额外命中检定。

三种技能分别按实际伤害、实际敌方移动支付、实际新增攻击干扰培养。升级表有独立的伤害、消耗、射程、冷却或控制收益；普通上限 5、晋升历史上限 7 和成长预算仍由已有进度系统处理。

## 场地状态与费用

`BattleTerrainEffectState` 保存来源技能等级、创建 TU、64 位创建顺序、每格落地高度和寿命更新时间。`GetRemainingTuAt` / `IsActiveAt` 是纯查询；`BattleTerrainEffectSystem.ProcessTimedTerrainEffects` 才推进可变的剩余寿命。场地在到期 TU 已无效，来源死亡不取消场地。

`BattleGroundEffectService` 先收集正式地形裁剪后的有效格，再创建新场并移除同来源旧场。全阻断或无有效落点不删除旧场。伤害格和场地格分别使用正式裁剪结果：技能整层只声明 `spell`，持续场地效果另外声明 `gas`，因此阻气屏障可以阻止留场而不误挡初次法术伤害。

`BattleTerrainMoveCostResult` 同时给出费用和唯一贡献来源；足迹与重叠场按最大值结算，平值按创建顺序确定来源。`BattleMovementService` 在合法路径确定后冻结费用，保持已有命令扣费时点，仅对实际执行且支付的步发布 `BattleVoluntaryMoveStepPaymentFact`。预览、传送和强制位移不发布这个事实。

## 射线干扰与归属

`BattleSpellAttackDeliveryKind` 是内容显式声明，`BattleAttackDeliveryRules` 将其与武器交付类型统一映射。生产中已有的魔法投射按其 `spell` / `magical` 声明及实际攻击结算路径标注；不从距离猜测法术类型。

`BattleSkillLineOfSightRules` 枚举合法足迹射线；`BattleTerrainAttackDisadvantageRules` 消费同一组射线的 supercover 格。角点经过相邻格也算相交。只累积对当前上下文适用的场地，按创建顺序加入，首次完成全部射线遮扰的场获得归属。

攻击策略、预览和实际命中解析共享这份结果。多片沙尘不叠成多份劣势，已有非场地劣势不增加熟练度；抵消优势是有效新增干扰。只有正式攻击完成结算后，`BattleDamageResolver` 才发布来源事实，命中和未命中均可计数。

`BattleState.TerrainMastery` 拥有去重：移动按来源、技能、目标及其激活序列；攻击按来源、技能、逻辑攻击及根边界。`BattleRuntimeModule.TerrainMastery` 将事实转为正式熟练奖励，`BattleSkillMasteryService` 校验成员、已学技能、敌我与触发种类。状态克隆复制去重记录而不共享可变集合。

## AI 候选比较

`BattleSkillPreviewService` 单独冻结 `GroundTerrainEffectCoords`，传入评分和决策快照；明确为空时场地收益为零，不借用初伤的可见格。`BattleAiScoreService.TerrainFields` 对施法前后各建一份含屏障的 detached 状态，避免路径查询的派生缓存写入正式状态。

霜地比较双方最短接近路径的费用变化，允许路线绕行，不能到达的路线不记收益。沙尘比较每名射手在施法前后的最佳合法攻击命中率，保留差值正负：压制敌人有益、妨碍友军有代价，移场解除旧效果也相应反向计分。相同既有劣势没有新增价值。仅估计场地存续窗口内的下一次可用行动，不宣称多回合战术模拟或平衡验证。

## 展示生命周期

`BattleTerrainFieldVisualSnapshotCapture` 从正式场地生成只读格、高度和剩余 TU 快照。动作事实的 `TerrainFieldsAfter` 在初次接触时交给棋盘；随后完整棋盘及单位更新快照持续同步它。

`BattleTerrainFieldPresentationController` 由棋盘拥有，复用凝霜与沙尘材质，在各个实际格的高度和地图深度绘制。它没有战斗状态引用，只推进视觉墙钟。持续场不加入动作队列、不反复播放命中，不阻止下一次行动或推进 TU。移除后短暂淡出；隐藏和销毁棋盘释放资源，重建时只恢复有效场的中段循环。

沙尘有低声风沙循环，私有复制既有录音并循环其中段，不修改共享资产。命中预览中的受扰格由正式贡献事实投影为沙色提示，HUD 同时显示干扰原因；格信息显示真实剩余 TU 和费用/射线影响。

## 持久化边界

当前游戏禁止战斗中保存完整游戏状态，`GameSession` 在战斗锁期间返回 `Busy`。本次保持这一政策，没有新增战中存档或旧格式迁移。现有地形状态严格编解码包含新字段；detached preview / charge clone 保留顺序和去重；隐藏及重建面板可恢复当前战斗内的场地。地形 codec 往返不能称为完整战中保存载入验收。

## 验证入口

聚焦入口包括 `run_obsidian_redesign_regression`、`run_ground_field_lifecycle_payment_regression`、`run_sandstorm_attack_ray_disadvantage_regression`、`run_ground_control_mastery_regression`、`run_ground_field_ai_marginal_regression` 和投射法术内容声明回归。三份地面技能原生回归使用正式命令、冻结事实与生产播放器；其通过范围仍是受控场景，不等同完整游戏流程、全量测试、4K 或性能覆盖。
