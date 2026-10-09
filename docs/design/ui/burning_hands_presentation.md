# 焚掌喷流动画

`mage_burning_hands` 通过 `ground_presentation_style: flame_cone` 与 `animation_profile_id: burning_hands` 接入正式地面动作播放链。此改动只添加动画，技能的2AP/70MP、原始冷却、伤害、敏捷豁免、范围和熟练度保持当前生产定义；数值优化仍位于待确认提案。

## 事实与播放

`BattleGroundImpactPresentationCapture` 捕获真实有效格、高度、屏障交点及参与者前后快照。`BattleAnimationTemplate` 将 `FlameCone` 交给 `BattleFlameConePresentationPlayer` 和 `BattleFlameConeEffect`。锥形中心仍为所选相邻格，0～4级无遮挡时4格、5级起9格；目标筛选保持生产定义默认的 `enemy`，队友位于焰面格内也不会获得伤害或灼烧字幕。表现层不重新计算目标或命中。

播放约1秒：0～0.22秒蓄热，0.22～0.38秒前推，0.38～0.66秒向有效格铺开扇焰，0.66秒进行一次聚合接触，其后短暂停顿和收势。真实伤害、护盾、豁免、燃烧和存活状态只在该接触边界投影。火舌逐格生长不构成多次攻击，屏障裁掉的格不创建地面火焰。

特效由掌心热光、纹理喷流、翻卷火焰、屏障火星与接触余焰构成。专用人物图集为三个动作姿态各自标注左右手像素锚点，连同脚点随朝向镜像，再由人物变换投影到棋盘。短喷流连接双掌与真实允许的首格；首格被挡时止于捕获的屏障交点。扇面只在有效格生成火源，火焰允许从基底升腾，不将空中焰体压成贴地色块；相同屏障只显示一条阻断字幕。

灼烧提示来自 `BurningApplied`，持续状态以快照为准；豁免成功不伪造新燃烧，已有燃烧也不因成功豁免被删除。当前规则下，火焰伤害免疫仍可能伴随失败豁免的燃烧状态，播放器如实显示该组合，不把伤害免疫扩展为状态免疫。结束与取消清理节点、音源及局部图像资源，恢复姿态后投影最终状态，不倒回已结算的战斗。

## 制作与验收入口

- 预设：`data/configs/json/presentation/battle_animations.json` 的 `burning_hands`；`flame_cone` 的图集槽要求 4 列 × 5 行纹理，当前借用已登记的 `battle.animation.fireball_atlas`。取帧、喷射位置、缩放与透明度由播放器的 Seek 时间驱动，纹理由内容资产 owner 持有，不在特效结束时释放。
- 人物动作：法师专用透明空手双掌图集位于 `assets/main/battle/units/player/mage_flame_cast/`；资产与生成提示保存于该目录。人物图集独立于火焰效果图集，不替换其他技能的持杖图集。
- 音效：`tools/assets/generate_burning_hands_audio.py` 生成固定seed的聚热、喷流、接触、屏障和消散声音，通过引擎资产目录借用。
- 原生制作场景：`scenes/dev_tools/battle_animation_preview.tscn` 选择“焚掌喷流”，支持四向、外观、高差、结果样例及暂停定位。范围使用满级制作夹具，不替代正式命令。
- 正式命令回归：`tests/world_map/runtime/run_burning_hands_presentation_regression.cs`；原有玩法回归仍为 `tests/battle_runtime/skills/run_mage_burning_hands_regression.cs`。
- 预览回归：`tests/battle_runtime/presentation/run_battle_animation_preview_regression.cs`。

原生运行专项时，`MAGIC_BURNING_HANDS_CAPTURE_DIR` 指定截图目录；设 `MAGIC_BURNING_HANDS_RECORD_FRAMES=1` 记录四向满级正式命令的逐帧PNG，按40fps转码。额外设置 `MAGIC_BURNING_HANDS_CAPTURE_ONLY=1` 可仅运行四方向，省略其余分支；不设置则同时检查并截图所有分支。证据来自受控正式棋盘，不代表自然游戏旅程。最新执行结果见 [火焰辨识度重做](../../reviews/2026-09-21-burning-hands-flame-polish.md)。
