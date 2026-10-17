# 提夫林初始身份与三种炼狱传承

更新日期：2026-10-05。

提夫林三支的初始身份已接入生产JSON与既有通用规则。共同意志＋2、火焰伤害减半，中型、种族生命骰d8；基础速度字段保留6，不由该字段宣称额外战斗移动能力。

| 亚种 | 完整六维净修正 | 分支能力 |
|---|---|---|
| 阿斯摩蒂尔斯 | 感知＋2、意志＋2 | 魅惑 `charm` 豁免优势 |
| 墨菲斯托费利斯 | 智力＋2、意志＋2 | 若MP池已解锁，其上限＋10%；本能力不解锁MP池 |
| 扎瑞尔 | 力量＋2、意志＋2 | 体力上限固定＋10 |

表中已包含共同意志，不再重复叠加；原始ROLL保持原值。没有免费种族法术、额外AP或回复收益。MP百分比不创建或解锁MP池。

## 创建与年龄

三支共用 `tiefling_growth`，cap与初始值均为18。0和18两个阶段的属性修正都为空；18阶段显示“完全成熟”。唯一可建卡阶段为 `adult`，实际／生理年龄均为18，青年不再可选。

本实现不设计衰老扣点。年龄阶段没有属性或trait惩罚，G不再发放属性。70／90／100的老年／暮年／寿命上限只保留既有叙事标尺，不表示寿终流程已经接入。通用自然成长与任务奖励入口已接通：有 growth profile 的成员按现有年度游标每 5400 个世界步进获得 1 点 G（不超过 cap），实际／生理年龄各增加 1；成长度奖励不增加年龄。当前没有正式任务 JSON，也没有新增长期休养流程。

## 内容与运行链

- `races/content.json` 只配置共同意志＋2、火焰半伤与共享成长profile；`subraces/content.json` 只配置对应第二属性、魅惑优势或分支trait引用。
- `tiefling_infernal_arcana` 与 `tiefling_battle_endurance` 是两个 `identity` 来源的实际trait，使用既有 `attribute_modifiers`，分别配置 `mp_max/percent/10` 和 `stamina_max/flat/10`。六维留在race／subrace，不在trait重复配置。
- strict JSON经校验和唯一projector发布不可变定义，创建与人物属性共同经 `CharacterTraitService.ResolveIdentityAttributeModifiers` 聚合。`BattleUnitFactory` 消费最终属性；普通刷新不补满当前资源，上限下降时沿现有规则钳制。
- `RaceTraitResolver` 将fire半伤与charm优势送入正式伤害／豁免owner。多份half不连乘，优势与劣势按既有规则抵消；无需种族ID特判或独立AI规则。
- 全六维原始值10时，三支出生HP均为14；基础体力94，扎瑞尔因力量＋2及分支固定＋10得到106。墨菲斯托基础MP池20时最终上限22；基础池未解锁时仍为0。这些是确定输入的规则算例，不是平衡评估。

## 展示与身份边界

建卡摘要只声明已生效能力，沿已有界面决策不展示MP数值、百分比或解锁提示；墨菲斯托的资源能力在正式人物trait详情中说明。旧 `infernal_legacy`、三项分支legacy、`racial_spell_grant` 已从提夫林有效引用移除，原定义未作为本次范围进行全局删除。

黑暗视觉只保留 `vision_tags` 背景标签，已从有效 `trait_ids` 移除，不在人物特性详情宣称 `vision_range` 或暗处视野实效。祖先契约不决定当前信仰或道德。Q148、恶魔容器形态与招式均不在本实现范围。

当前两项正式升华均未开启 `suppresses_original_race_traits`；泰坦血脉升华保留原族能力。本次没有新增提夫林升华后能力消失的路线，也未修改通用升华规则。

## 保存与验证

owning save version为26；新增必需成长身份使v25及更早版本严格拒绝，不迁移、不按年龄补齐成长身份。既有成员字段保存profile ID、G与年度游标，无新增存档字段。

通用入口支持既有 claim／pending 确认与保存链；具体任务内容仍待接入。聚焦入口：

- `tests/progression/identity/run_tiefling_identity_regression.cs`：三支创建、六维／资源、年龄无扣点、战斗防护、刷新与身份保存。
- `tests/world_map/ui/run_elf_creation_window_regression.cs`：生产创建窗口的提夫林选择、成年18岁、G18/18、最终属性与摘要；`MAGIC_TIEFLING_CREATION_CAPTURE_DIR`启用原生截图。
- `tests/runtime/persistence/run_invalid_save_graceful_regression.cs`：三支实际建档与新会话磁盘读取、资源不重置、严格版本拒绝。
- `tests/progression/schema/run_identity_growth_json_content_regression.cs`、`run_trait_json_content_regression.cs`：正式定义与trait规范化内容。
- `tests/progression/identity/run_identity_payload_validator_regression.cs`、`tests/progression/core/run_attribute_trait_modifier_regression.cs`、`tests/progression/core/run_character_management_trait_attribute_regression.cs`：身份边界与通用属性链回归。

2026-10-05 本轮验证：`dotnet build magic.csproj --no-restore -v minimal` 正常退出，0警告、0错误；上述8个聚焦runner全部通过，均经 `--fail-on-output-error --lifecycle-correctness` 检查并以退出码0结束。收尾修正MP条件文案、黑暗视觉有效trait与截图滚动位置后，重新构建，并复跑提夫林身份及创建窗口两项，均通过。新增详情断言直接消费正式 `CharacterTraitDisplayText`，确保不会把MP增幅说成解锁、不会把背景黑暗视觉显示为实际能力。

受控原生检查使用 Godot 4.6.2 Forward+ 和3840×2160实际渲染，检查亚种选择页及三支确认页，共4张截图；名称、成年状态、G18/18、属性和能力摘要显示正确，原生runner退出码0、生命周期失败0。运行日志与截图位于 `.tmp/tiefling-2026-10-05/`。该检查直接装配正式创建窗口，不等同从登录到自然游玩的完整旅程；本轮未跑全量套件、战斗平衡或长期游玩验收。

设计来源：[其他种族初始设置](../../proposals/progression/other_race_initial_settings_design.md)。
