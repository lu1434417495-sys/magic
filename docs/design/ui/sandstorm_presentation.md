# 沙暴术表现

`mage_sandstorm` 使用 `sandstorm` 动画预设和 `BattleGroundImpactPresentation`。正式命令冻结原始范围格、实际允许格、屏障裁剪与接触点、参与单位接触前后快照、伤害及实际附加状态；展示层只消费这些 detached 事实，不重新计算范围、豁免、伤害、护盾、死亡或状态。

## 画面与时序

法师按目标方向使用真实四向施法动作。蓄势阶段，手边聚起受风向牵引的细砂；释放后，`AllowedCells` 的冻结地形高度上卷起宽而低的暖灰沙尘帘。相邻格的沙层互相覆盖，种子偏移打散重复轮廓，形成一片沿施法方向推进的沙墙，而不是每格一个旋风。暗褐底影、暖灰中层、受光砂脊、细砂流和接触后的短命碎砾共同形成体积。沙帘高度受限，人物身体、生命条和伤害字幕仍保持可读。

`BattleSandstormVolumeCarrier` 只提交纯白稳定凸四边形，所有方向都不会产生自交或退化三角化；`battle_sandstorm.gdshader` 从本地 `VERTEX` 和明确 carrier rect 计算每格局部椭球密度包络，不依赖无纹理 polygon 是否传播 UV。每格 lease-owned 材质另接收棋盘局部 `map_origin`，以 `map_origin + VERTEX` 和棋盘格宽取样跨格连续的 map-space 分层噪声并推动卷动；局部包络负责体积轮廓，连续噪声负责相邻格风蚀纹理衔接。棋盘自身的摄像机平移和缩放不会令砂纹滑动。

shader 在凸 carrier 内执行 14 步浅体积积分，以椭球密度和多尺度噪声卷出边缘，沿受光方向二次采样形成自遮阴；暗灰褐核心、暖灰散射和细砂高光由密度决定，不依赖三角形顶点颜色。密度在 carrier 边缘归零，配合羽化地影消除逐格硬边。时间、风力和消散都由可定位播放进度驱动，不读取全局 `TIME`。

默认预设在 0.550 秒释放，接触时刻为 `charge_seconds + 0.42 × flight_time_scale`，即 1.012 秒；正常结束为接触加 `impact_hold_seconds + recovery_seconds`，即 2.402 秒。未释放的真实中断在释放后 0.240 秒结束。charge / flight / impact / blocked / fizzle 使用 `battle.animation.sandstorm_*` 五个已登记原生音效：低频风噪与轻碎砾分别服务聚沙、推进、接触、阻断和消散。

## 事实分支

- 沙尘和碎砾只为 `AllowedCells` 创建，并按每格真实高度定位、按棋盘深度排序；`BlockedCells` 不出现命中尘砾，`BarrierContacts` 只在唯一接触拍显示真实阻断。
- 初次沙尘帘与碎砾是同一次已提交接触的装饰；`TerrainFieldsAfter` 另携带正式创建的场地格。接触后棋盘保持低密度流沙和薄雾，恢复完成仍持续存在，到期或替换才淡出，不重复伤害反馈。持续循环不占动作门控，风沙声音由独立场地资源拥有。
- 伤害、护盾和豁免字幕来自逐目标 `DamagePresentation` 与 `DamageSaveSucceeded`，保持正式 `physical_slash` 类型。
- 当前内容不施加 marked / blinded。正式射线策略提供攻击干扰事实，HUD 标示“沙尘干扰”并按冻结受扰格绘制沙色预览；实际命中与未命中仍按攻击结果播放，不伪造弹道偏转。
- 真实施法中断没有范围撞击或目标受击。接触前取消不补播命中反馈；任意阶段取消都清理临时表现节点和局部 shader 材质，并恢复已经提交的真实终态。
- 生产内容的 0～6 级为半径 2（5×5），7 级为半径 3（7×7）。近距离施法时施法者可能处于真实落区内，播放器沿正式目标事实处理，不排除或重复结算施法者。

## 接线与验证

`BattleAnimationTemplate` 在样式和预设模板均为 `Sandstorm` 时创建 `BattleSandstormPresentationPlayer`。播放器复用公共动作队列、`BattlePresentationResources`、四向攻击帧、统一伤害字幕、屏障接触和镜头震动组件。shader 从 process engine asset cache 借用，局部 `ShaderMaterial` 由播放器的 `NativeLeaseScope` 拥有；完成或取消时先由资源 owner 清除节点及 material borrower，再关闭材质 lease。

`tests/world_map/runtime/run_sandstorm_presentation_regression.cs` 使用正式命令、冻结事实与生产播放器，检查四向、距离、高差、豁免、护盾、死亡、屏障、中断、取消和临时清理。新版检查持续格和隐藏重建，并串接同源重放、全阻断保留旧场、真实远程预览、射击和到期消散。已执行的版本、命令、退出码和原生证据以当次验收报告为准；该入口是 1280×720 受控场景，不等同自然玩家流程、4K 或全量测试。

设置 `MAGIC_SANDSTORM_CAPTURE_DIR` 可保存各分支阶段 PNG。设置 `MAGIC_SANDSTORM_SEQUENCE=1` 时，仅为 East 向正常释放保存 40 fps 正常速度连续帧；其他方向和分支保存蓄势、推进、接触、恢复及结束关键帧。`MAGIC_SANDSTORM_DIRECTIONS_ONLY=1` 与 `MAGIC_SANDSTORM_BRANCHES_ONLY=1` 可分别只运行四向或结果分支。运行记录及对应证据见 [2026-09-26 重设计与动画验收](../../reviews/2026-09-26-ground-trio-redesign.md)。
