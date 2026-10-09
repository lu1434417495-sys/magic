# 女妖哀嚎

2026-09-21，当前实现。生产来源是 `data/configs/json/skills/mage_01.json`；原设计与有界算术保留在 [提案](../../../proposals/battle/skills/mage_banshee_wail.md)，不代表实战平衡验证。

## 等级与判定

每级消耗 1 AP，即时施放；无体力、斗气成本。以施法者所在格为中心，`ground / single_coord / range 0 / radius / enemy`，正式朝向不改变范围。半径使用既有 Chebyshev 格距，1 格覆盖 3×3、2 格覆盖 5×5；地图外格与屏障裁剪服从正式查询。圆环是演出，格子是命中真相。一个大体型目标只结算一次，范围内友军不受伤。

| 等级 | 负能量伤害 | MP | 半径 | 恐惧 TU | 冷却 TU |
|---|---|---|---|---|---|
| 0 | 4D6 | 70 | 1 | 40 | 160 |
| 1 | 4D6 | 60 | 1 | 40 | 160 |
| 2 | 4D6 | 60 | 2 | 40 | 160 |
| 3 | 5D6 | 60 | 2 | 40 | 160 |
| 4 | 5D6 | 60 | 2 | 40 | 120 |
| 5 | 5D6 | 60 | 2 | 60 | 120 |
| 6 | 5D6 | 55 | 2 | 60 | 120 |
| 7 | 7D6 | 55 | 2 | 60 | 120 |

每个敌人仅做一次意志魔法豁免，对抗施法者智力法术 DC。成功伤害减半；失败全额伤害，结算后存活者获得 `frightened + lock_counterattack`。恐惧造成攻击劣势、禁止现有反击门禁覆盖的反击，不强制移动、不跳过回合。护盾不单独免疫控制，魔法控制免疫阻止附加恐惧。伤害定义 `power=0`，状态合并自动得到最少 1 点强度，避免把状态强度额外加到伤害上。

熟练度按 `damage_dealt / per_target_rank / base 2`：伤害或护盾吸收的同一目标只奖一次，普通/精英/首领为 2/4/6。升级需求 30/50/90/140/190/260/340，累计 30/80/170/310/500/760/1100。等级门槛 5→7，advanced 成长预算智力 110、感知 20、意志 50；成长触发继续由既有晋升规则负责。假设每战获得 4/8/14 点直接熟练度，到 5 级约 125/63/36 战；评级、训练与任务独立计算。

## 动画

`ground_presentation_style: radial_wave`、`animation_profile_id: banshee_wail`，绑定通用 `RadialWave` 模板。总长 1.35 秒，只门控表现，不增加战斗 TU。

| 时间 | 演出 |
|---|---|
| 0–0.18 秒 | 原地起手、脚下闭合符环、吸气声 |
| 0.18–0.40 秒 | 使用现有四向法师施法帧；女妖从施法者头顶上方显形，裙摆最低点也高于施法者血条 |
| 0.40–0.54 秒 | 女妖仰头哀嚎，长发与魂丝分段摆动，三道魂波向四周铺开 |
| 0.54 秒 | 全部实际参与目标同时投影真实伤害/豁免/护盾/恐惧/击倒；三圈只有一次命中 |
| 0.54–0.82 秒 | 短受击反馈与 0.08 秒轻震，恐惧目标肩侧保留淡魂丝 |
| 0.82–1.35 秒 | 女妖向上淡出，施法者收势，临时纹理节点、音源与震屏全部清理 |

女妖贴图保持透明原图；播放器按行变形并作显形、上浮、渐隐，不移动施法者脚锚。悬浮位置以真实血条顶部标定，避免与施法者身体重叠。地面环线逐格裁剪，只创建 `AllowedCells` 对应的节点，每片使用冻结地形高度。恐惧魂丝由 `BattleStatusVisualSnapshot` 投影，豁免成功不显示，净化/死亡/重建时同步消失。

伤害飘字使用公共 `BattleDamageCaption`，从实际 `HealthBarRoot` 顶部定位。中断与大失败不播放成功命中；取消、跳过或队列清理恢复最终真实状态，保留正式朝向。

## 所有权与制作入口

`BattleGroundImpactPresentationCapture` → `BattleGroundImpactPresentation` → 公共动作队列 → `BattleAnimationTemplate` → `BattleRadialWavePresentationPlayer`。复用既有范围事实与参与者快照，不增加技能 ID 分支，也不由动画重算伤害、范围、屏障或随机数。

内容枚举和严格 parser/schema 注册 `radial_wave`，要求每级一个直接伤害效果、立即施放、自身单锚点半径范围与显式预设。`BattleAnimationProfiles` 验证图像和五个音效槽。`BattleSkillPreviewService` 的禁止反击状态预览与 `BattleAiScoreService.Effects` 的失败分支控制估值均走通用 typed 字段；AI 排名不改变合法性，已有较长同名恐惧不重复计入新增控制价值。

制作工具：`scenes/dev_tools/battle_animation_preview.tscn` 中选择「女妖哀嚎」，支持四向、目标数、高差、结果样例、暂停、定位与预设存取。范围居中，距离输入禁用；取景包含女妖上方空间与实际样例范围。

素材与完整生成提示词见 [素材说明](../../../../assets/main/battle/effects/banshee_wail/README.md)。

## 验证入口

- `tests/battle_runtime/skills/run_mage_banshee_wail_regression.cs`：0–7 级、一次豁免、存活/免疫/护盾、反击门禁、四向真实范围、只读预览、AI 刷新边际与熟练度门槛。
- `tests/world_map/runtime/run_banshee_wail_presentation_regression.cs`：真实 world-map command → production board/player；原生 1280×720 / 3840×2160，四向、空放、豁免、护盾、免疫、击倒、大体型/高差、屏障、失败、取消和大 delta；校验单次接触、时间门控及资源恢复。
- `tests/battle_runtime/presentation/run_battle_animation_preview_regression.cs`：包含女妖模板切换、结果分支和前后定位状态清理。

本轮执行证据见 [验收记录](../../../reviews/banshee_wail_2026-09-21.md)。原生场景是确定性战斗夹具，使用正式渲染路径；不冒充完整自然游玩，也不代替实战平衡测试。
