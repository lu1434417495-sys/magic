# D&D 世界观任务流程设计

> 本次开场、地域和战斗目标核对：2026-10-14。未在本次核对范围内的后续设定仍以生产 JSON 为准。
> 适配版本：当前任务系统（QuestDef / QuestState / QuestProgressService）

## 一、架构概述

### 1.1 世界结构

| 世界层级 | 定位 | 风格 |
|---------|------|------|
| **主世界** | 程序生成大地图，玩家默认出生于此 | 经典 D&D：村庄、野外、商路、地下城 |
| **灰烬交界** | 通过界火裂隙进入的异界特区（可选起始世界） | 黑魂式：压抑、碎片化叙事、高难度 |
| **灰烬地图** | 灰烬交界内部的子地图（ deeper layer ） | 极限挑战环境 |

### 1.2 任务系统约束

当前任务系统支持以下结构：

- **目标类型**：`defeat_enemy` / `defeat_enemy_in_single_battle` / `encounter_success` / `submit_item` / `settlement_action`
- **奖励类型（3种）**：`gold` / `item` / `pending_character_reward`
- **状态流转**：`inactive → active → completed → rewarded`（或 `failed`）
- **任务来源**：`provider_interaction_id` 绑定到 NPC 服务功能
- **地域归属**：`listing_world_ids` 使用实际 generation ID，`listing_settlement_ids` 使用聚落模板 ID；两者空数组表示不限制。正式主世界任务列出 `test/small/medium/giant`，灰烬交界任务列出 `ashen_intersection`。展示、接取、交付和领奖均复核地域与发布者。
- **遭遇目标**：`encounter_success` 必须绑定任务遭遇；只有该任务自己的地图锚点获胜才推进，普通同类战斗不能替代。

> **注意**：当前合法 `provider_kind` 包括 `service_contract_board`（委托板）、`service_bounty_registry`（悬赏登记处）和 `npc`（NPC 委托）。任务显示渠道由 `listing_channels` 决定（`contract_board` / `bounty_registry` / `npc_offer`）。`npc` provider **不**加入 `QuestProviderContentRules.SUPPORTED_PROVIDER_IDS`；NPC 委托在 settlement dispatch 中由独立分支处理。

### 1.3 设计原则

| 原则 | 说明 |
|------|------|
| **技能即核心奖励** | 主线任务优先奖励 `skill_unlock` / `skill_mastery`，金币装备为辅 |
| **模块化适配** | 任务不依赖固定坐标，通过标签和敌人模板适配程序生成世界 |
| **叙事轻量化** | 利用 `description` 提供碎片化叙事，不依赖对话树 |
| **难度分层** | 主世界任务 = 标准难度；灰烬交界任务 = 高难 + 机制考验 |
| **无 XP 设计** | 任务完成不给经验值，而是给技能领悟契机或特殊资源 |

---

## 二、主世界任务体系

### 2.1 新手教程链：《异乡人的开端》

> 生产开场聚落为篝烟灶（`village_hearth`）。先在村长处接取《初阵》，再离村作战。

| 任务 ID | 名称 | 目标 | 奖励 | 叙事功能 |
|---------|------|------|------|----------|
| `tutorial_first_blood` | 初阵 | 击败 `wolf_pack` ×3 | 50金 + `warrior_heavy_strike` 基础熟练度 80 | 教学战斗，熟悉 d20 命中 |
| `tutorial_gather_herbs` | 采集药材 | 提交 `healing_herb` ×3 | 30金 + `bandage_roll` ×2 | 教学采集与物品系统 |
| `tutorial_wolf_alpha` | 狼群首领 | 击败 `wolf_alpha` ×1 | 150金 + 解锁 `warrior_guard`（格挡） | 老猎人的精英战委托 |

**接取条件**：《初阵》与医师的《采集药材》均无前置；老猎人的《狼群首领》要求《初阵》已领奖。《初阵》的三只狼可以累计，起始狼群只有两只，不等同于一场战斗。角色奖励收件人为正式主角 `player_sword_01`，领奖后仍须在奖励面板确认技能成长或习得。

**首名队友**：实际抵达佣兵工会或城市酒馆后，才能从招募服务支付费用并招募；村庄和救援胜利不授予招募入口，被救者也不自动加入队伍。招募与上阵/替补、扣费一起保存。

熟练度奖励仍受角色特质影响：默认普通人类的“人类多才”使本次基础80实际增加160，面板展示的基础奖励不变。

### 2.2 主世界主线链：《边境异变》

> *边境的巡逻队报告了一种"灰色的雾"——那不是自然现象。有人在裂隙边缘看到了不属于这个世界的建筑轮廓。*

| 任务 ID | 名称 | 目标 | 奖励 | 叙事功能 |
|---------|------|------|------|----------|
| `main_border_patrol` | 边境巡逻 | 任务战斗中保护边境斥候坚持200时序单位 | 200金 + `iron_ore` ×3 | 双人阻截与保护分工 |
| `main_mist_investigation` | 迷雾调查 | 提交 `bandit_insignia` ×2 + `moonfern_sample` ×1 | 300金 + 知识解锁"迷雾生态" | 调查玩法，收集证据 |
| `main_crack_seal` | 裂隙封印 | 击败 `mist_beast` ×2 + `mist_weaver` ×1，并击败任务锚点中的区域首领裂隙织雾者 | 500金 + `calamity_shard` ×1 + 智力成长+20 | 胜利永久清除该地图威胁，存档保留结果 |
| `main_ashen_gate` | 灰烬之门 | 在委托板报告 | 1000金 + 解锁 `warrior_backstep` | 灰烬交界入口叙事引导 |

**接取条件**：链式前置，每步需领取上一步的奖励。边境巡逻还要求至少两名可参战的上阵成员。

《裂隙封印》的专属首领战要求首领及全部敌军均被击败。首领先倒下时战斗继续，界面显示剩余敌军；清场后一起结算原有击杀目标与遭遇胜利，并永久移除该任务的地图威胁。

《失踪的孩子》仍在狼群首领后从委托板领取：抵达任务锚点、靠近并解救孩子，再提交两份月蕨样本，保留200金与三份治疗草药奖励。此支线与边境巡逻并行，不重排为强制第二场战斗。

### 2.3 支线委托（非链式）

| 任务 ID | 名称 | 目标 | 奖励 | 标签 |
|---------|------|------|------|------|
| `side_iron_delivery` | 铁矿运送 | 提交 `iron_ore` ×5 | 100金 + `bronze_sword` ×1 | `contract` |
| `side_herb_moonfern` | 月蕨寻觅 | 提交 `moonfern_sample` ×2 | 80金 + `antidote_herb` ×3 | `contract` |
| `side_dispatch_delivery` | 封缄急件 | 提交 `sealed_dispatch` ×1 | 60金 + 感知成长+10 | `contract` |
| `side_bandit_cleansing` | 匪徒清剿 | 击败 `wolf_raider` ×8 | 250金 + `bandit_insignia` ×2 | `contract` |

---

## 三、灰烬交界任务体系

### 3.1 灰烬觉醒链（灰烬交界新手 / 直接出生玩家）

> *余烬祭所的篝火永不熄灭——或者说，不能熄灭。你在这里醒来，身边是其他和你一样"掉进来"的人。*

| 任务 ID | 名称 | 目标 | 奖励 |
|---------|------|------|------|
| `ashen_awakening` | 灰烬觉醒 | 击败 `mist_beast` ×1 | 100金 + 解锁 `warrior_backstep` |
| `ashen_embers` | 收集余烬 | 提交 `forge_coal` ×5 | 150金 + `dead_road_lantern` ×1 |
| `ashen_mist_weaver` | 编织者之影 | 击败 `mist_weaver` ×2 | 400金 + 解锁 `mage_black_flame` |
| `ashen_lantern_road` | 提灯之路 | 提交 `dead_road_lantern` ×2 | 200金 + 意志成长+15 |

### 3.2 大教堂区域：《焚毁的信仰》

> *炭化大教堂的钟楼倒在主殿中央。倒悬的焦尸手里握着一枚被烧融的圣徽。*

| 任务 ID | 名称 | 目标 | 奖励 |
|---------|------|------|------|
| `ashen_cathedral_heresy` | 异端之骸 | 击败 `mist_beast` ×3 + `mist_harrier` ×2 | 600金 + `blood_debt_shawl` ×1 |
| `ashen_burned_seal` | 烧融圣徽 | 现配置提交 `bandit_insignia` ×3；宗教调查设计需改为专用圣徽证物及来源核验，尚未落地 | 400金 + 知识解锁"灰烬信仰" |
| `ashen_bell_ringer` | 钟楼余响 | 击败 `mist_weaver` ×3 + `settlement_action` 报告 | 800金 + 解锁 `warrior_dragon_shake_heaven` |

大教堂宗教真相按[神系起源统一方案](../../proposals/world/pantheon_origin_design.md)与[百任务稿Q052—Q059](quest_narrative_100.md)修订：调查的是七处祭仪支点与被掩盖的历史，关闭本地通道不等于神本体死亡。证据核验与披露分支尚未生产接线，以上当前配置对照不表示完整调查链已实现。

### 3.3 书库区域：《溺水的索引》

> *书库的中庭被水淹没了一半。倾斜的塔楼里，某种巨大的东西正在"翻阅"禁书。*

| 任务 ID | 名称 | 目标 | 奖励 |
|---------|------|------|------|
| `ashen_drowned_index` | 溺水的索引 | 提交 `hardwood_lumber` ×5（搭建通道）+ 击败 `mist_harrier` ×3 | 500金 + 智力成长+25 |
| `ashen_forbidden_pages` | 禁书残页 | 提交 `moonfern_sample` ×3（叙事包装为"干燥书页"） | 350金 + 解锁 `mage_dispel_magic` |

### 3.4 深渊裂界区域（高难）

> *地面像被烧穿后又被黑雾缝合。站在裂界边缘，你能看到"下面"——是另一片天空。*

| 任务 ID | 名称 | 目标 | 奖励 |
|---------|------|------|------|
| `ashen_abyss_survival` | 裂界生存 | 击败 `mist_beast` ×5 | 1000金 + `black_star_wedge` ×1 |
| `ashen_dread_alpha` | 恐惧阿尔法 | 击败 `wolf_alpha` ×3 | 1500金 + `black_crown_core` ×1 |
| `ashen_rift_warden` | 裂隙守望者 | 击败 `mist_weaver` ×5 + `mist_beast` ×3 | 2000金 + `calamity_shard` ×3 + 力量/敏捷/体质成长各+10 |

---

## 四、悬赏任务（可重复）

| 任务 ID | 名称 | 目标 | 奖励 | 重复 |
|---------|------|------|------|------|
| `bounty_wolf_pack` | 狼群悬赏 | 击败 `wolf_pack` ×5 | 100金 + `beast_hide` ×2 | 是 |
| `bounty_mist_harrier` | 迷雾猎手 | 击败 `mist_harrier` ×3 | 250金 | 是 |
| `bounty_wolf_alpha` | 阿尔法猎杀 | 击败 `wolf_alpha` ×1 | 300金 + `beast_hide` ×5 | 是 |
| `bounty_mist_beast` | 迷雾兽猎杀 | 击败 `mist_beast` ×2 | 400金 | 是 |
| `bounty_mist_weaver` | 编织者悬赏 | 击败 `mist_weaver` ×2 | 500金 + `calamity_shard` ×1 | 是 |
| `bounty_wolf_vanguard` | 先锋清剿 | 击败 `wolf_vanguard` ×4 | 350金 + `iron_ore` ×3 | 是 |
| `bounty_wolf_raider` | 骑兵清剿 | 击败 `wolf_raider` ×6 | 300金 + `bandit_insignia` ×2 | 是 |
| `bounty_wolf_shaman` | 萨满猎杀 | 击败 `wolf_shaman` ×2 | 450金 | 是 |

---

## 五、信仰路线任务

> **前提**：需扩展 `QuestProviderContentRules` 添加 `service_fortuna_shrine` 和 `service_misfortune_altar`。

### 5.1 Fortuna（命运女神）路线

| 任务 ID | 名称 | 目标 | 奖励 |
|---------|------|------|------|
| `faith_fortuna_prayer` | 命运女神的注视 | `settlement_action`（祈祷）×1 | 意志+1 (`attribute_delta`) |
| `faith_fortuna_lucky_hunt` | 幸运狩猎 | 击败 `wolf_alpha` ×1 + `mist_beast` ×1 | 500金 + 解锁 `reverse_fate_amulet` 相关技能 |
| `faith_fortuna_miracle` | 神迹之证 | 提交 `calamity_shard` ×2 | 解锁 `scout_charm` + 信仰进度 |

### 5.2 Misfortune（黑冕诅咒）路线

| 任务 ID | 名称 | 目标 | 奖励 |
|---------|------|------|------|
| `faith_misfortune_bargain` | 黑冕交易 | 提交 `black_crown_core` ×1 | 解锁 `black_crown_seal` |
| `faith_misfortune_doom_hunt` | 厄运狩猎 | 击败 `mist_weaver` ×3 | 600金 + 解锁 `doom_sentence` |
| `faith_misfortune_debt` | 血债契约 | 提交 `blood_debt_shawl` ×1 | 解锁 `black_contract_push` + 力量+1 |

---

## 六、奖励设计原则

### 6.1 金币奖励基准

| 任务类型 | 金币范围 | 说明 |
|---------|---------|------|
| 新手教程 | 30-150 | 低额，引导性质 |
| 主世界主线 | 200-1000 | 阶梯上升，封印任务给最多 |
| 灰烬交界主线 | 100-800 | 高风险高回报 |
| 支线委托 | 60-350 | 中等 |
| 悬赏（可重复） | 100-500 | 按难度分档 |
| 信仰任务 | 300-600 | 中等，侧重特殊奖励 |

### 6.2 技能奖励分配

| 解锁技能 | 来源任务 | 适用职业 |
|---------|---------|---------|
| `warrior_guard` | `tutorial_wolf_alpha` | 战士/通用 |
| `warrior_backstep` | `main_ashen_gate` | 战士 |
| `mage_black_flame` | `ashen_mist_weaver` | 法师 |
| `mage_dispel_magic` | `ashen_forbidden_pages` | 法师 |
| `warrior_dragon_shake_heaven` | `ashen_bell_ringer` | 战士/高阶 |
| `black_crown_seal` | `faith_misfortune_bargain` | Misfortune 路线 |
| `doom_sentence` | `faith_misfortune_doom_hunt` | Misfortune 路线 |

### 6.3 特殊物品奖励

| 物品 | 来源 | 用途 |
|------|------|------|
| `calamity_shard` | 裂隙相关任务 | 高级锻造材料 / 信仰祭品 |
| `black_crown_core` | 深渊高难任务 | Misfortune 路线核心材料 |
| `black_star_wedge` | 深渊高难任务 | 未知用途（叙事钩子） |
| `dead_road_lantern` | 灰烬交界任务 | 照亮迷雾区域 / 叙事道具 |
| `blood_debt_shawl` | 大教堂任务 | 装备或信仰材料 |

---

## 七、与现有系统的集成

### 7.1 配置文件位置

```
data/configs/json/quests/
  ├── tutorial_first_blood.json
  ├── tutorial_wolf_alpha.json
  ├── main_border_patrol.json
  ├── main_mist_investigation.json
  ├── main_crack_seal.json
  ├── main_ashen_gate.json
  ├── ashen_awakening.json
  ├── ashen_mist_weaver.json
  ├── ...
  └── bounty_wolf_pack.json
```

生产任务以严格 JSON 编写；文档信封包含 `schema`、`domain`、`family`、`templates` 和 `entries`，任务条目位于 `entries`。对应 schema 导出到 `data/schemas/content/quests.schema.json`。`QuestDef`/`.tres` 只可作为诊断或测试夹具，不是生产任务的编写来源。

### 7.2 加载方式

`QuestContentRegistry.Rebuild()` 从 `QuestJsonContentDomain.DirectoryPath` 读取 `data/configs/json/quests/`。JSON 先经过严格反序列化、闭合 kind 校验、解析、规范化和 `QuestImportValidator` 校验，再由 `QuestDefinition.FromImport()` 投影成不可变定义。未知字段、未知 kind、缺失必填字段或非法值会形成导入诊断，不会回退到 `.tres` 或宽松字典。

```csharp
ContentImportBatch<QuestImportModel> batch = QuestJsonContentDomain
    .CreateDescriptor(directoryPath, sourceReader)
    .Import();

QuestDefinition definition = QuestDefinition.FromImport(
    entry.Import,
    entry.Context.SourceLabel
);
```

`ProgressionContentRegistry` 汇总定义后，由 `ContentSnapshotBuilder` 连同物品、技能、敌人、遭遇和世界定义做跨域校验，并写入 `ContentSnapshot.Quests`；运行时从只读 catalog 取得 `QuestDefinition`。

地域和发布者不是只用于显示：

- 委托板、悬赏登记处和 NPC 面板按 `provider_kind`、`listing_channels`、`provider_interaction_id` 筛选条目。
- `listing_world_ids` 与 `listing_settlement_ids` 分别引用正式 world generation ID 和聚落模板 ID；内容校验会拒绝不存在或不属于允许世界的引用。
- 展示、接取、提交和领奖命令都会重新检查当前 generation、聚落模板、实际抵达的聚落 footprint，以及当前聚落是否真的提供对应 `provider_interaction_id`，不能从远处或错误发布者伪造请求。

领奖由 `GameRuntimeQuestCommandHandler.CommandClaimQuestTyped()` 处理：先验证任务处于可领取状态及上述地域/发布者访问条件，再捕获回滚快照，应用金币、物品和待确认角色奖励并同步 `PartyState`，最后以 `quest_claim` 事务写盘。奖励应用、保存或异常任一环节失败时都会恢复快照，任务保持可重新领取；保存成功后才完成本次领奖事务。

### 7.3 若要扩展灰烬交界 NPC 发布任务

修改 `scripts/player/progression/QuestProviderContentRules.cs`：

```csharp
public static readonly StringName PROVIDER_ASHEN_CONTRACT = "service_ashen_contract";
public static readonly StringName PROVIDER_FORTUNA_SHRINE = "service_fortuna_shrine";
public static readonly StringName PROVIDER_MISFORTUNE_ALTAR = "service_misfortune_altar";

public static readonly Godot.Collections.Dictionary SUPPORTED_PROVIDER_IDS = new()
{
    { PROVIDER_CONTRACT_BOARD, true },
    { PROVIDER_BOUNTY_REGISTRY, true },
    { PROVIDER_ASHEN_CONTRACT, true },
    { PROVIDER_FORTUNA_SHRINE, true },
    { PROVIDER_MISFORTUNE_ALTAR, true },
};
```

同时在灰烬交界据点的 NPC 配置中绑定对应的 `interaction_script_id`。

### 7.4 任务完成前置条件

`accept_requirements` 使用闭合的 `kind + payload` 结构；schema、导入投影、跨任务引用校验和接取运行时均已接线。当前只支持以下四种：

```json
[
  {"kind": "quest_completed", "payload": {"quest_id": "tutorial_first_blood"}},
  {"kind": "quest_active", "payload": {"quest_id": "main_border_patrol"}},
  {"kind": "quest_not_completed", "payload": {"quest_id": "main_ashen_gate"}},
  {"kind": "active_party_members_min", "payload": {"count": 2}}
]
```

- `quest_completed`：要求目标任务已经领奖并进入 rewarded 历史。
- `quest_active`：要求目标任务当前正在进行。
- `quest_not_completed`：要求目标任务尚未进入 rewarded 历史。
- `active_party_members_min`：要求至少有指定数量的存活上阵成员；替补与死亡成员不计数。

导入会拒绝未知 kind、缺失 `quest_id` 和非正数 `count`，内容校验还会拒绝不存在的任务引用。面板生成、确认接取和直接命令入口都会调用 `QuestAcceptRequirementEvaluator`，任一条件不满足即返回对应锁定原因。声望、持有物、队伍等级等条件目前没有该 schema 分支和运行时实现，不能写入生产 JSON 冒充已生效规则。

---

## 八、叙事碎片化设计

由于系统无对话树，叙事通过以下方式传递：

1. **任务描述（description）**：提供背景、氛围、只言片语的线索
2. **物品描述**：奖励物品自带 lore
3. **任务名称**：暗示故事走向（如"血债契约""钟楼余响"）
4. **任务链顺序**：通过前后任务描述拼凑真相

**示例叙事拼图**：
- `main_mist_investigation` 描述提到"裂隙边缘有建筑轮廓"
- `main_crack_seal` 描述提到"那不是雾——是灰烬王朝的呼吸"
- `main_ashen_gate` 描述提到"穿过裂隙后，你闻到的是三百年前的硝烟"
- 完成链后，玩家拼凑出：灰烬交界是一块被拖入的古代废土，且有人在刻意维持裂隙开放。
