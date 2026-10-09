# 奥能崩解战斗表现

`mage_arcane_cataclysm` 使用 `arcane_cataclysm` 动画预设与普通地面范围动作事实。正式命令先完成目标合法性、屏障裁切、敏捷/意志豁免、力场伤害、护盾吸收、死亡和 `marked` 状态结算，再发布一份不可变 `BattleGroundImpactPresentation`。播放器不查询运行时、不重算范围或豁免，也不改变奥脆后续承伤 `+10%` 的机制。

## 视觉语言

表现以一个跨越范围的紫黑折叠核心、金白裂隙和向心折射流为主体。起手阶段，施法者按目标方向使用正式四向攻击帧，手部聚集内旋能量丝；释放后，每个获准格只在自身真实地形高度和棋盘深度上承载同一世界空间暗场的低亮切片。切片不画完整亮边，普通格最多保留一条很弱的残余折光；焦点材质中的弯曲折射流持续向中心收束。

焦点是单独的棋盘尺度节点，不随格子复制。其覆盖依据最远合法格计算，隐藏矩形只承担光栅化；shader 通过湍流密度、偏置光照、紫色雾缘和金白细裂隙形成窄而高的双锥折叠体。释放末段，弯曲流线与外壳压入窄喉；唯一接触时，上下体积短暂分离并闪出横向断口；恢复期体积和残流一起变薄淡出。格子切片不再各自产生高柱、亮裂纹或完整碎片爆发。

每格效果与单一焦点使用 `battle_arcane_cataclysm.gdshader` 的不同材质实例，`focal_core` 决定焦点分支。播放器把各格相对目标中心的 `field_offset` 和 `center_strength` 传入材质；shader 以连续世界场坐标采样噪声，并沿该格到共享原点的方向内推采样位置。载体基础 alpha 降为 `0.105 + 0.045 × center_strength`，云密度和接触裂纹也被限制为背景层；相邻合法格因此只拼出一片低亮暗场，不形成紫金棋盘。焦点以紫黑体积、紫色亮缘和金白细裂隙保留收束轮廓，取代大幅不透明的程序折线。单位血条和伤害文字仍位于可读层。

屏障只在冻结的 `BarrierContacts` 位置显示反弹光丝和“阻断”文字，屏障后的 `BlockedCells` 不创建区域切片。跨范围流线和核心只是合法场的统一视觉主体，不补画被屏障裁掉的命中格，也不产生额外接触。

焦点采用距正式目标最近的 `AllowedCell`，按距离、Y、X 稳定排序；其坐标、高度和深度同时用于核心及各格的向心采样。中心格被屏障裁掉时，全场视觉随该允许格移动，不向被阻断中心汇聚。该选择只决定装饰锚点，不修改正式目标或结算。

## 时间与事实

正式预设参数为：

| 参数 | 值 |
| --- | ---: |
| `charge_seconds` | `0.60` |
| `flight_time_scale` | `0.92` |
| `recovery_seconds` | `0.92` |
| `impact_hold_seconds` | `0.08` |
| `effect_scale` | `0.95` |
| `shake_scale` | `0.80` |

播放器在 `charge_seconds` 后释放，在其后 `0.36 × flight_time_scale` 秒到达唯一接触。接触前保持所有目标的接触前生命值；接触时一次性投影 `UnitsAtImpact`、生命、伤害类型、护盾、死亡和真实状态；收势结束或取消后投影 `UnitsAfter`。画面卡顿时 `Advance` 仍以最大 `0.04` 秒推进，跨过接触边界也只应用一次。

`AllowedCells` 决定体积云所在格，格子的 `Height` 决定地面位置，棋盘 `PresentationDepth` 决定前后遮挡。低级半径 2、满级半径 3、射程 5 到 6 都来自正式技能定义与命令事实，播放器不从等级推算。`marked` 只有在目标事实包含状态、接触快照仍存活且状态可见时才显示“奥术脆弱”；未解锁、豁免成功或死亡不会伪造该提示。

## 资源与清理

`BattlePresentationResources` 持有临时节点、文字和音源。每次播放用 `NativeLeaseScope` 持有各格的 pathless `ShaderMaterial`，shader 本体通过 `EngineAssetAccess.ResolveCodeAssetBorrowed<Shader>` 借用。完成、接触前取消、接触后取消和场景退出都先释放展示节点与材质 borrower，再关闭材质 lease，最后恢复人物姿态、颜色、最终生命和可见性。

音效槽使用已登记的 azure_dragon 能量 charge/flight/impact/blocked/fizzle 素材 ID；播放器只按 anticipation、release、contact 和 blocked 分支触发预设槽，不直接持有音频资源。

## 聚焦验证

`tests/world_map/runtime/run_arcane_cataclysm_presentation_regression.cs` 从正式技能命令经过 delta、动作队列和 `BattleBoard2D` 播放器验证：

- 四方向施法动作；
- 0 级半径 2 与 7 级半径 3；
- 2 格近距、6 格远距及高低地形；
- 豁免、护盾、击倒、屏障裁切和真实 `marked` 提示；
- 真实反应击杀导致的施法中断；
- 接触前取消、接触后取消和大帧停顿；
- 接触前后生命、目标只结算一次、TU 不被动画推进及临时资源归零。

设置 `MAGIC_ARCANE_CATACLYSM_CAPTURE_DIR` 可保存 1280×720 的 charge/collapse/contact/recovery/finished 关键帧；设置 `MAGIC_ARCANE_CATACLYSM_SEQUENCE=1` 会为向右的正常样例保存正常速度逐帧序列。该入口是受控的正式命令与生产渲染场景，不代表自然玩家旅程、完整回归套件、4K 或性能验收。当次构建、命令分支与原生画面证据见 [2026-09-26 验收记录](../../reviews/2026-09-26-arcane-grave-tempest.md)。
