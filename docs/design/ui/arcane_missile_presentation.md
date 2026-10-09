# 奥术飞弹表现

奥术飞弹通过生产 JSON 的 `animation_profile_id: arcane_missile` 使用 `ordered_projectiles` 模板。数值、费用、必中且不能暴击、有序目标槽和目标死亡后消散规则仍由现有战斗运行时拥有。

`BattleOrderedProjectileContentRules` 将模板限定为有序槽位的必中魔法伤害。`BattleSkillExecutionOrchestrator.OrderedUnitSlots` 在支付成功后捕获整次施放，并为自动施放复用同一捕获入口。`BattleOrderedProjectilePresentationCapture` 保留重复目标、每发源与目标快照、实际 HP 伤害、护盾吸收、免疫、屏障落点与消散槽位；参与者检查点覆盖施放反应、逐发结算和击倒后反应。播放器不访问运行时单位、重新选敌或重算伤害。

`BattleOrderedProjectilePresentationPlayer` 经公共动作队列播放：四向施法帧聚集紫蓝光球，按选定顺序逐枚发射交替弧线飞弹；每发接触后才更新血量、播放力场碎光及统一血条上方的伤害飘字。护盾和屏障采用六角力场反馈。目标提前倒下后的对应槽位在施法端消散，不飞向尸体或更换目标。动作采用每帧至多 0.04 秒的表现时钟，长帧保留逐次接触。

特效由 `BattleOrderedProjectileEffect` 原生程序绘制，复用现有四向施法素材及已登记音效。表现 JSON 拥有起手、飞行倍率、收势、接触停顿、尺寸、震屏、音量和颜色参数。`BattlePresentationResources` 统一清理临时节点与音源；自然结束和取消均恢复人物姿态并应用最终参与者状态，世界展示主链随后完成最终投影与输入恢复。

动画制作工具的“奥术飞弹”提供 1–6 发、四方向、距离、高差，以及标准伤害、护盾、击倒、屏障和施放失败样例。样例用于制作，正式命令事实由独立运行时回归验证。

验证入口：

- `tests/battle_runtime/skills/run_mage_arcane_missile_regression.cs`：原有规则、费用与熟练度，以及事实顺序、重复目标、拒绝命令和消散槽位。
- `tests/world_map/runtime/run_arcane_missile_presentation_regression.cs`：正式命令到世界棋盘、四向、单发与六发、护盾、击倒消散、屏障、锁定朝向、无专用施法帧外观、长帧、取消、逐发血量和清理。
- `tests/battle_runtime/presentation/run_battle_animation_preview_regression.cs`：预览选择、定位、重播与最终样例状态。

原生执行第二个入口时，`MAGIC_ARCANE_CAPTURE_DIR` 指定阶段截图目录；`MAGIC_ARCANE_4K=1` 使用 3840×2160。此证据来自真实命令与生产渲染路径的受控场景，不是自然玩家旅程。
