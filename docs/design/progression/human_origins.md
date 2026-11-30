# 人类出身与多才

更新日期：2026-10-04。

人类保持 `human / common_human` 生物身份，以独立的 `origin_id` 保存开局出身。主世界经历可作为出身；灰烬交界是异世界碎片，不能提供初始人物背景。

| 出身 | 唯一基础属性加成 | 额外效果 |
|---|---|---|
| 自由民 | 六维任选一项＋1 | 最大 HP＋2 |
| 霜烬遗民 | 体质＋1 | `freeze` 伤害减半 |
| 星陨市民 | 智力＋1 | `illusion` 豁免优势；感知属性豁免＋1 |
| 边墙猎民 | 感知＋1 | `frightened` 豁免优势；`poison` 豁免＋1 |
| 灰炉炉裔 | 力量＋1 | 体力上限＋10；体质属性豁免＋1 |
| 港巷子 | 敏捷＋1 | 体力上限＋5；敏捷属性豁免＋2 |

所有人类共享**人类多才**：获得的技能熟练度翻倍，包括战斗、训练、教学、任务等来源。项目没有独立人物／职业经验池，因此翻倍只作用于实际熟练度授予，不重复处理已拥有的进度，也不直接乘算等级或属性成长。不同基础属性的价值可以不同，敏捷跨越 AP 门槛的收益照常保留。

## 内容与状态

- `data/configs/json/origins/content.json` 经 `OriginContentRegistry` 导入为不可变 `OriginDefinition`，加入 `ContentSnapshot.Origins` 和 `ProgressionIdentityCatalogData.OriginDefs`。
- 出身定义拥有允许的种族、默认选择、是否允许自选属性、属性修正和 trait 引用。自选属性不能与固定基础属性修正并存；引用在内容发布前校验。
- `PartyMemberState.origin_id` 保存唯一出身，`versatility_pick` 保存允许自选时的一项六维属性。固定分支和没有出身的成员不能携带自选加点。
- 创建时有出身候选的种族必须选定一项。无建卡界面的新游戏默认角色显式使用内容定义的默认出身。一般成员可无出身，不会把现有 `common_human` 自动解释为自由民。
- `origin_id` 自存档 v22 起为必填字段。正式读取按 [SaveSchemaVersions](../../../scripts/systems/persistence/SaveSchemaVersions.cs) 校验顶层版本。

## 规则入口

`CharacterCreationIdentityOptionService` 提供候选与默认选择；创建窗口只在 `AllowsAttributeChoice` 时展示自选项，切换到固定分支或非人类会清空选择。`CharacterCreationService` 在修改角色前验证 race／origin 与属性选择组合。

`AttributeSourceContext.origin_def` 由 `CharacterManagementModule` 装配，`AttributeService` 用 `origin` 来源聚合固定修正和唯一自选＋1。修正不烘焙进原始六维。出生时用最终体质计算基础 HP，再经属性服务应用直接 HP 修正一次，当前 HP 设为最终上限。体力由战斗实例从最终属性快照初始化。

出身 trait 通过现有 `Identity` 来源合并，独立于飞升对原种族 trait 的抑制；改宗、迁居不改变出身。`BattleTraitPassiveProjectionService` 沿用正式抗性和豁免规则，寒冷减半不提供控制免疫，普通恐惧优势不扩展到龙威标签。

`human_versatility` trait 使用通用 `skill_mastery_gain_multiplier` 效果，`mastery_gain_multiplier = 2`。`CharacterManagementModule._grant_skill_mastery_internal` 在一次授予事务内读取有效 trait 的最高倍率，随后进入 `ProgressionService.GrantSkillMastery` 的合法性、等级和成长结算；收据与成就统计使用实际获得量。重复来源不重复相乘，存档与技能合并不重新执行收益倍率。

## 聚焦验证入口

- `tests/progression/identity/run_human_origin_regression.cs`：生产出身、出生资源、选择校验、来源与保存。
- `tests/progression/core/run_human_mastery_gain_regression.cs`：各来源双倍收益、收据、统计、非人类对照及拒绝非法授予。
- `tests/world_map/ui/run_character_creation_window_payload_regression.cs`：出身选择、属性预览和建卡 payload。

原设计理由与尚未执行的平衡观察见 [人类出身设计](../../archive/implementation-plans/landed/human_race_subrace_design.md)。

2026-10-04 验证：C# 构建通过（0 警告、0 错误）；人类出身、人类熟练度、建卡服务、属性来源、身份 JSON、trait JSON、trait 闭集规则共 7 个聚焦回归通过，进程均正常退出。原生建卡回归通过，已检查 1280×720 出身控件滚动可达性及 3840×2160 自由民／固定分支画面。未执行全量回归、完整游戏旅程或战斗平衡模拟。
