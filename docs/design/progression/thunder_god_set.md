# 51 雷神之锤

雷神之锤是十件世界唯一的重甲套装。新世界创建时录入唯一装备池，主角最高单职业达到 rank 12 后可从商店或随机掉落取得。满套累计提供 AC +6、生命上限 +50、法力上限 +10、移动容量 +1，另有感知、威吓、运动检定各 +1。头、身的装备敏捷 AC 上限是 +1。

| 件数 | 当前效果 |
| ---: | --- |
| 2 | 雷铸体魄。生命上限 +10，已计入上方满套属性。 |
| 4 | 导雷甲。闪电伤害进入 `half` 抗性档。 |
| 7 | 召唤雷电。1 AP，每战 1 次，3 格内可见单敌受到 2D8 闪电伤害。用量由佩戴者与套装的战斗账本记录。 |
| 10 | 雷神之怒。2 AP，每世界日 1 次，对 3 格内可见落点半径 1 格内的敌人各造成 3D8 闪电伤害。需装备徽章，由该实例记录每日用量。 |

两项技能固定 1 级，目标通过敏捷豁免时伤害减半，难度按 `8 + 力量修正 + spell_proficiency_bonus` 的现行规则计算。单件和阈值由正式 JSON 发布，套装次数和战斗取值沿用通用装备运行时。十张专属图标以 `item.thunder_god.*` 登记为引擎贴图。原图保留 1254 × 1254，Godot 导入上限为 256 像素。

内容 [设计与静态对照](../../proposals/inventory/thunder_god_set_balanced_design.md) · [正式套装配置](../../../data/configs/json/gear_sets/thunder_god_set.json) · [装备技能](../../../data/configs/json/skills/equipment_thunder_god.json)

## 验证入口

- `tests/battle_runtime/runtime/run_thunder_god_set_regression.cs` 覆盖阈值、抗性、获取门槛、授予动作的命令预览与提交，以及每战和每日限次。
- `tests/warehouse/run_storm_walker_item_icons_native_regression.cs -- thunder_god` 通过正式仓库场景逐项选择十件装备，检查图标与引擎目录中的贴图匹配。

套装强度仍待通过代表性遭遇验证。
