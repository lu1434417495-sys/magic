# 第31–40套：委托狩猎与唯一装备获取

日期：2026-11-14。范围：风语者、踏浪者、震地先知、夜吟者、白鸦、赤狐、青蛇、金蝶、紫晶灵能、黑铁术士。套装不作为职业晋升配发。

## 内容闭环

每套设置五次不可重复的合同板狩猎，目标敌人的生物等级依次为8、11、14、17、20。每次接取通过已有任务遭遇绑定，在队伍附近创建可见、稳定标识的地图遭遇；战败保留遭遇，获胜清除。每次一件由目标敌人以正式 `random_equipment` 指定物品掉落，一件由任务 `item` 奖励领取。每套总计十件，所有装备只能移交新档唯一池里既有的实例。

第一步要求完成并领取《狼群首领》，后续要求领取上一阶段任务。难度由目标敌人的等级、技能、护卫与战斗结算控制；职业晋升不发放这些装备。具体职业rank门槛按主任务最终确认处理，本提案不以人工改rank作为自然获取验证。

五阶段依次为“头/身”“手/足”“徽章/披风”“项链/戒指一”“戒指二/挂饰”，斜线前为怪物掉落、后为任务奖励。第三阶段先取得徽章，保证金蝶六件阈值所需的mandatory成员与独立日用量账本来源已具备。正式 `member_item_ids` 顺序不变。各任务一次性且失败可重接，不能通过重复接受、重复击杀、重复领取复制唯一件。

## 已核实的运行时与缺口

- 任务JSON经 `QuestContentRegistry` 发布不可变 `QuestDefinition`；合同板已读取正式索引。
- `defeat_enemy_in_single_battle` 已支持 `encounter.profile_id/display_name/growth_stage`，接取事务稳定创建地图anchor。
- `BattleRuntimeLootResolver` 读取正式敌人 `drop_entries`。`random_equipment` 对指定唯一物品由 `GameRuntimeFacade.BattleLootPort` 调用唯一池 `TryTakeReserveByItem`，保持实例ID、词条、耐久。
- 当前普通任务 `item` 奖励进入 `CommitBatchSwapTyped`，会拒绝凭空创建唯一装备；需要在正式任务领取中增加原实例移交。不得通过新造未实现的JSON奖励种类绕过。
- 任务领取需要party与world同一事务，回滚覆盖仓库、金币、任务状态与唯一池。物品已由其他来源取得时的语义也必须明确，否则随机池/商店可能先消耗任务预定的唯一件。

## 文件与验证

正式内容：`quests/sets_31_40_hunts.json`、`enemies/templates/sets_31_40_hunts.json`、`enemies/rosters/sets_31_40_hunts.json`、`battle_encounters/sets_31_40_hunts.json`，均在 `data/configs/json/` 下。不存在仅建模板而无遭遇来源的掉落。

专项回归 `tests/equipment/run_sets_31_40_quest_loot_regression.cs` 检查50条任务的provider、前置、目标、遭遇、正式敌人、100件唯一归属闭包，并检查正式任务/战利品领取、重复领取、失败回滚、保存重载后的数量与实例ID。它使用small正式新档，预置已经完成的教学前置与测试容量，受控固定伤害经正式DamageResolver造成死亡，正式击败处理产生掉落，消灭目标owner裁决胜利；正式roster、结算、领取、磁盘保存/读回同样使用生产owner。`test`地图与出生保护区完全重合，无法生成8级以上挑战，因此新合同仅列于small/medium/giant。由协调者统一构建并串行运行Godot；在执行证据补齐前不宣称自然通关或数值难度已经验证。
