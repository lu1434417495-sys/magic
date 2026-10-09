# 斗气斩表现

`warrior_aura_slash` 通过 `animation_profile_id: aura_slash` 使用 `energy_slash` 模板。表现不改变原有伤害骰、AP、斗气消耗、冷却、命中规则或射程策略。

## 正式机制与展示范围

该技能是单目标物理斩击。配置中的 `range_value` 为 3，但默认 `current_weapon` 策略与 `melee` 标签使当前正式距离跟随装备武器；普通近战武器通常为 1。动画按实际起止距离调整飞行时间，不把斩波视觉解释成穿透、地面范围或新的投射物规则。

`BattleEnergySlashContentRules` 接受立即释放、单目标、单段自有物理斩击伤害且没有豁免的技能。内容发布时 `BattleAnimationProfiles` 校验模板匹配；共享规则和播放器不识别具体技能 ID。

## 所有权与时序

- `BattleSkillExecutionOrchestrator` 在正式命令支付成功后建立 `BattleEnergySlashPresentationCapture`，在朝向变化和同步反应前冻结参与者。自动技能入口使用相同捕获方式。
- 捕获器记录真实目标、临时攻击方向、高差、命中、暴击、HP 伤害、护盾吸收与实际屏障接触；`BattlePresentationParticipantCapture` 负责前奏、接触和结束快照。
- `BattleEnergySlashPresentation` 经共同队列进入 `BattleEnergySlashPresentationPlayer`。`BattleEnergySlashEffect` 只绘制已给定坐标和阶段，不读取战斗状态或随机数。
- 默认 0.28 秒引刃与出手，0.10–0.25 秒飞行，0.34 秒收势；普通接触停顿 0.045 秒，暴击延长至 1.5 倍。未命中擦身衰减；护盾/屏障显示蓝白接触；击倒只在真实接触后淡出。
- 接触时才投影目标血量并创建 `BattleDamageCaption`。正常结果飘字锚在实际血条顶部；屏障阻挡文字锚在冻结接触点。
- 结束或取消通过公共姿态、资源和参与者组件恢复正式朝向、脚锚、血量和画布，清理瞬时节点及音源，不重复应用战斗结果。

## 素材与制作工具

复用现有攻击动作帧。战士四向九姿势新增 `BladeBasePoint` / `BladeTipPoint` 元数据，聚气沿刃口绘制，斩波由 Contact 帧刃口发出；元数据来自 `build_player_attack_frames.py` 的标定点和 `warrior_attack/atlas_metadata.json`。PNG 未修改。没有刃口标定的其他外观保留自己的攻击帧，用身体前方的短光迹起手。

预设音效引用 engine asset catalog 登记的既有重击 prepare/swing/impact/shield/interrupt 素材。音量和音高由播放器控制，借用资源由公共组件管理。

动画预览工具新增“斗气斩”，可调参数、方向、距离、高差、命中结果，支持暂停、逐帧及回拖。工具距离为制作样例，不改变正式技能可选范围。

## 验证入口

`tests/world_map/runtime/run_aura_slash_presentation_regression.cs` 使用正式技能、正式命令、世界地图战斗面板和正式播放器，验证四向、近距、扩展武器距离、高差、落空、暴击、护盾、击倒、屏障、锁向、等级消耗、取消与拒绝，以及制作预览回拖。原生截帧是受控战斗场景证据，不是自然游玩 E2E。

可用 `MAGIC_AURA_SLASH_CAPTURE_DIR` 指定原生画面目录；`MAGIC_AURA_SLASH_CAPTURE_SEQUENCE=1` 保存扩展距离样例的完整阶段序列。
