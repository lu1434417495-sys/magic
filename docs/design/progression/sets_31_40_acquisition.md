# 第31–40套任务与怪物获取链

内容更新：2026-11-14。正式内容来自以下四个JSON，而非晋升奖励：

- `data/configs/json/quests/sets_31_40_hunts.json`：50项一次性合同。
- `data/configs/json/enemies/templates/sets_31_40_hunts.json`：50个遗物守卫及10个阶段护卫模板。
- `data/configs/json/enemies/rosters/sets_31_40_hunts.json`：50个三人敌方编成。
- `data/configs/json/battle_encounters/sets_31_40_hunts.json`：50个消灭全部敌人的正式战斗遭遇。

## 发布与推进

风语者、水波行者、地震先知、夜幕吟游诗人、白鸦信使、红狐盗贼、青蛇刺客、金蝶幻术师、紫晶心灵师、黑铁咒术师各有五步。任务ID为 `<set-key>_hunt_<1..5>`，例如 `golden_butterfly_hunt_3`；`set-key`取套装ID去掉`_set`后缀。

合同列于small、medium、giant主世界的城镇、城市、王都、世界要塞、大都会合同板。第一步要求《狼群首领》已领取奖励，后续要求前一步已领取奖励。任务失败可重接，已领取后不可重复。没有指定职业或晋升时自动发放。

每步以现有 `encounter_success` 目标绑定一个独立遭遇。接取事务在合法地图空格创建稳定标记 `quest_<quest-id>_encounter`；实际anchor标识由 `QuestEncounterIdentity`拥有。出生保护区仍执行原挑战上限，狩猎可能放在保护区以外。test地图全部落在CR2保护区内，因此不列出这些合同。

每场包含一名遗物守卫、一名刀盾卫、一名咒术卫；三者同级。守卫在前四步为elite，最后一步为boss。击败守卫产生指定的唯一装备请求；任务需要完整获胜，掉落请求沿通用战斗结算政策处理。胜利清除遭遇，失败/平局保留。

| 阶段 | 敌人生物等级 | 守卫掉落 | 合同奖励 | 累计件数 |
| --- | --- | --- | --- | --- |
| 1 | 8 | 头部 | 身体 | 2 |
| 2 | 11 | 手部 | 足部 | 4 |
| 3 | 14 | 徽章 | 披风 | 6 |
| 4 | 17 | 项链 | 戒指一 | 8 |
| 5 | 20 | 戒指二 | 挂饰 | 10 |

第三步先提供徽章，供金蝶六件mandatory成员及实例用量账本使用。未改变套装成员目录顺序。阶段等级是内容配置，不等同于已经验证的通关推荐等级或胜率。

## 唯一性与事务

每件使用新档世界唯一池中的既有实例，不重新随机词条、分配新实例ID或复制套装。怪物 `random_equipment` 指定正式item，经真实击败掉落收集、胜利结算进入待领取战利品，再由战利品窗口确认入仓。相同怪物的重复击败通知不能产生第二条掉落；已移出的唯一件无法再次抽取。

这十套正式声明 `allow_random_acquisition: false`，因此通用随机唯一装备候选与商店随机唯一报价均不抽取这些原件；指定怪物item请求和任务领取仍可移交。职业rank12获取门槛已取消，来源限制与狩猎阶段决定获取路径。若玩家将已获得的狩猎套唯一件售出给商店，商店购买/回购仅校验 `WorldUniqueEquipmentAcquisitionRules.Evaluate`（不拦截 `allow_random_acquisition: false`），允许直接买回；商店刷新时仅退回 `allow_random_acquisition: true` 的唯一报价到 `Reserve`，售出的狩猎套原件保留在该商店库存中并随存档持久化，避免永久绝版。

合同使用已有 `item` 奖励结构，每次一件。领取的唯一件移交及party/world同一事务由 `CharacterManagementModule` 与 `GameRuntimeFacade`任务领取owner实现。需要同时保存仓库、金币、任务领取状态和唯一池；仓满或持久化失败应保留待领取资格及原件以便重试。

## 验证边界

2026-11-14，协调者构建后执行 `tests/equipment/run_sets_31_40_quest_loot_regression.cs`：**PASS，退出码0**。随机开关缺省值修复后的最终复跑41.62秒，输出错误与lifecycle检查均通过；本轮汇总见[验收记录](../../reviews/2026_11_14_profession_20_and_set_acquisition_validation.md)。

执行覆盖：生产快照完整100件来源闭包；small正式新档50次接取、地图anchor创建、正式roster投影、击杀掉落、目标判胜、战利品确认、任务领取；重复接受/领取拒绝；仓满和持久化失败回滚；100个原实例ID与任务完成状态的磁盘重载。另以真实唯一池隔离到仅剩这100件，强制通用随机掉落与商店唯一报价判定，验证两条随机渠道均不取走狩猎原件，最后恢复完整唯一池。

死亡由正式DamageResolver应用受控固定伤害产生，再经正式击败处理收集掉落与消灭目标owner判胜；教学前置与仓库容量为夹具条件。该回归证明获取链、渠道限制和事务，不能代替自然游玩、数值平衡或BattleSim证据。

失败结果方面，本专项只直接检查 `PlayerFailure` 不产生任务进度事件，没有额外执行一场失败finalization。源码中 `BattleRuntimeLootResolver._BuildBattleResolutionResult` 对非胜利结果生成空掉落，`GameRuntimeBattleLootCommitService` 也只提交 `PlayerSuccess` 的掉落；这是复核过的通用结算规则，不能表述为本专项已实际跑过的失败结算证据。
