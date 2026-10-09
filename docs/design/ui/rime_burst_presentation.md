# 冻雾爆表现

`mage_rime_burst` 使用 `rime_burst` 动画预设和 `BattleGroundImpactPresentation`。正式命令冻结原始范围格、实际允许格、屏障裁剪格与接触点、参与单位接触前后快照、寒冰伤害及实际附加状态；展示层只消费这些 detached 事实，不重新计算范围、豁免、伤害、护盾、击倒或减速。

## 画面与时序

法师按目标方向使用四向施法动作。蓄势时手边聚集细小冰晶；释放后，短促冷雾沿实际允许格的地表向外翻卷。每格冷雾由可定位的 shader 对低矮椭球密度场做 16 步浅层前到后采样，通过三维湍流、体积自遮阴、上侧冷白光和内侧灰青暗部形成粗细不同的半透明雾卷；承载面四边在到达裁切线前归零，邻格之间只留下自然散逸的软边。其下叠加不规则凝霜斑块、少量分枝、贴地细雾和接触后的冰粒。雾层保持低矮并留有透明孔隙，不以整齐圆环、菱形面片或实体球体填格，人物轮廓与血条保持清楚。相邻小范围格共享同一释放节拍，但纹理 seed 不同，以自然衔接替代重复贴片感。

爆发格使用冻结高度和棋盘深度；屏障只在真实接触点出现短促冰裂与“阻断”反馈。正式霜地格另从 `TerrainFieldsAfter` 读取，接触时由棋盘接管，保持贴地霜纹与薄雾。爆发结束不清除仍有效的霜地；持续场按正式失效事实淡出。

`rime_burst` 默认预设的释放时刻为 0.460 秒，接触时刻为 `charge_seconds + 0.30 × flight_time_scale`，即 0.760 秒；正常结束时刻为接触加 `impact_hold_seconds + recovery_seconds`，即 2.055 秒。未释放的真实中断在释放时刻后 0.240 秒结束。charge / flight / impact / blocked / fizzle 五个音效槽复用已登记的寒冰系素材，不新增音频资产。shader 的 `elapsed`、形成、外涌、接触和散逸都由播放器 `Seek` 推进，不读取 `TIME`，因此暂停、逐帧和定位重播保持确定。

## 事实分支

- 地面特效只为 `AllowedCells` 创建，并按每格冻结高度定位；`BlockedCells` 不落伤害效果，`BarrierContacts` 在唯一接触拍显示实际阻断。
- 多格雾卷、霜枝和冰粒都是同一次范围接触的装饰，不增加目标结算次数，也不改变正式逐目标顺序。
- 伤害与护盾字幕使用逐目标 `DamagePresentation`，保持真实 `freeze` 寒冰伤害类型。豁免提示只来自 `DamageSaveSucceeded`。
- 当前内容不施加 slow 或冰封。霜地提高双方地面自愿移动的费用，格信息显示真实剩余 TU 与额外费用；离开地面覆盖或飞行不支付这项费用，表现不生成额外伤害。
- 真实施法中断没有范围撞击和目标受击。接触前取消不补播命中特效，直接恢复已经提交的终态与霜地；接触后取消同样保留有效场地。
- 全部等级半径为 1；画面逐格消费正式范围和霜地事实，不自行推断等级。

## 接线与验证

`BattleAnimationTemplate` 在样式为 `RimeBurst` 时创建 `BattleRimeBurstPresentationPlayer`。播放器通过公共动作队列、`BattlePresentationResources`、四向攻击帧、统一伤害字幕、屏障接触和镜头震动组件播放，并在完成或取消时恢复人物姿态、正式朝向、生命显示和存活可见性。局部雾材质由播放器的 SceneTree lease 拥有；清理时先释放临时节点及其材质 borrower，再关闭材质 lease。

`tests/world_map/runtime/run_rime_burst_presentation_regression.cs` 使用正式命令、冻结事实与生产播放器，检查四向、距离、高差、豁免、护盾、死亡、屏障、中断、取消和临时清理。新版检查持续霜地格、取消后的终态恢复、隐藏重建，以及留场不占动作门控、不推进 TU。已执行的版本、命令、退出码和原生证据以当次验收报告为准；该入口是 1280×720 受控场景，不等同自然玩家流程、4K 或全量测试。

设置 `MAGIC_RIME_BURST_CAPTURE_DIR` 可保存各分支阶段 PNG。设置 `MAGIC_RIME_BURST_SEQUENCE=1` 时，仅为 East 向正常释放保存 40 fps 正常速度连续帧；其他方向和分支保存蓄势、外涌、接触、恢复及结束关键帧。`MAGIC_RIME_BURST_DIRECTIONS_ONLY=1` 与 `MAGIC_RIME_BURST_BRANCHES_ONLY=1` 可分别只运行四向或结果分支。
