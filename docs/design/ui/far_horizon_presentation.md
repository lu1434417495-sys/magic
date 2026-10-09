# 天际远射表现

`archer_far_horizon` 保留现有立即单目标结算：射程 7、2 AP、1 斗气、15 点物理穿刺伤害及当前武器投射物。表现层只消费正式命令冻结的 `BattleRangedShotPresentation`，不重新判断命中、暴击、伤害、屏障、护盾或死亡。

## 模板与视觉身份

技能通过 `animation_profile_id: far_horizon` 使用 `ranged_shot` 模板。它复用弓手四向拉弓动作、Contact 帧 `ProjectilePoint`、程序绘制箭矢及精准射击的五个音效槽，不新增贴图或音频资产。

`far_horizon` 预设使用 0.72 秒蓄势、0.72 倍飞行时间、1.35 倍箭体和金黄色调。较长的拉弓阶段建立超远重箭的重量感；较快且更粗的箭体保证远距离轨迹可读；0.08 秒接触停顿、1.15 倍震屏系数和 0.70 秒收势强调命中。所有值只控制播放，不改变命令成本、射程或伤害。

当前播放器对普通单发使用收紧准星；天际远射借助更长蓄势、较大箭体、暖金色轨迹和更强接触与精准射击区分。屏障和护盾仍使用已冻结的阻挡结果，落空沿实际偏移轨迹飞离，暴击、死亡和伤害类型飘字沿共享远程射击路径显示。

## 接入与边界

生产 JSON 的固定 15 点伤害没有 `add_weapon_dice` 或 `resolve_as_weapon_attack`。因此共享资格规则必须允许 `projectile_kind: current_weapon` 的立即单目标固定伤害进入 `BattleRangedShotPresentationCapture`，同时继续拒绝多段、移动、施法时间、范围、变体及额外不受支持的状态。该扩展只决定是否捕获表现事实，不能改写原伤害结算。

预设已加入 `data/configs/json/presentation/battle_animations.json` 的 `variants`；`tools/assets/far_horizon_profile.json` 保留同一完整条目，供分工整合核对。制作预览提供 `FarHorizon` 入口和最大 7 格距离；专项 runner 另行执行生产命令并使用正式棋盘播放器。

## 验证

`tests/world_map/runtime/run_far_horizon_presentation_regression.cs` 覆盖四个攻击朝向，东方命中使用技能真实最大 7 格射程；结果分支包括命中、落空、暴击、护盾吸收、死亡、屏障阻挡、接触前取消、接触后取消和资源不足拒绝。它同时检查预设进入冻结事实、15 点固定伤害未被动画重复结算、2 AP/1 斗气只支付一次、播放期间 TU 停止、四向弓手动作帧、接触前后生命投影、脚点/朝向恢复和临时节点清理。

设置 `MAGIC_FAR_HORIZON_CAPTURE_DIR` 可保存阶段 PNG；再设置 `MAGIC_FAR_HORIZON_CAPTURE_SEQUENCE=1` 会保存东方远距命中的正常速度逐帧序列。该入口是受控生产渲染 fixture，不是自然玩家旅程。
