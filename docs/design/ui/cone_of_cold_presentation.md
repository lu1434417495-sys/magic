# 寒冰锥动画

`mage_cone_of_cold` 通过 `ground_presentation_style: frost_cone` 和同名动画预设接入正式战斗。技能伤害、豁免、减速、消耗、等级与范围保持原有生产 JSON 定义。

## 事实与播放

`BattleGroundImpactPresentationCapture` 捕获实际有效格、屏障交点、高度、参与者接触前后快照和本次附加状态。`BattleAnimationTemplate` 将 `FrostCone` 交给 `BattleFrostConePresentationPlayer` / `BattleFrostConeEffect`，播放器只消费这些脱离运行时的事实。

四向施法帧在杖端聚集冰晶核，随后由近及远刺出冷白青蓝的硬质冰锥。抬高的主轴晶脊具有亮刃、暗青切面和锐利尖梢，两侧短刺加强近端宽度，霜雾只作底层余韵。地面轮廓遵循现有 `narrow_cone`：选定相邻地面锚点，近端两排各三格，后续收束为中轴。每个有效格使用其实际高度和深度；被屏障裁掉的格不生成寒流碎片，真实屏障交点显示冰裂。

聚寒 0.42 秒，冰锥生长 0.34 秒，在 0.76 秒执行一次聚合接触，之后短暂停顿并消散。视觉推进不产生额外命中、伤害或 TU。接触时同步 HP、护盾、存活状态及附加状态；伤害数字位于实际血条上方，豁免和减速从事实生成。减速不显示冻结冰壳。模板可播放失败后的聚寒消散制作样例；当前寒冰锥没有配置施法失控保护，不能将普通攻击检定的低骰点伪造成这种结果。

结束与取消都释放临时绘制节点和音源，恢复人物姿态与镜头，再投影最终快照。普通战斗仍经共同展示队列和最终同步屏障解锁。

## 制作与验收入口

原生动画工具 `scenes/dev_tools/battle_animation_preview.tscn` 中选择“寒冰锥”，可调整四向、外观、高差、目标数、结果和表现预设，支持暂停、逐帧与前后定位。该工具中的满级范围是制作样例，正式范围以运行时捕获的格位为准。

- 配置：`data/configs/json/presentation/battle_animations.json` 的 `frost_cone`；程序绘制，无图集。
- 声音：`tools/assets/generate_frost_cone_audio.py` 生成确定性的聚寒、风声、冰裂、阻断与消散音效，经 engine asset catalog 借用。
- 正式命令与原生场景：`tests/world_map/runtime/run_cone_of_cold_presentation_regression.cs`。
- 预览工具：`tests/battle_runtime/presentation/run_battle_animation_preview_regression.cs`。

设置 `MAGIC_CONE_OF_COLD_CAPTURE_DIR` 输出阶段 PNG，`MAGIC_CONE_OF_COLD_SEQUENCE=1` 输出正常时序逐帧图。捕获来自受控正式命令场景，不等同于完整玩家旅程。
