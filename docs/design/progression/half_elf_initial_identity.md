# 半精灵初始身份与成长度

状态：Current / 已接入生产内容；自然年度与事件成长度仍未接入。本文只记录当前 JSON、身份投影和存档边界，不把未执行的回归或完整玩家旅程写成已验收事实。

更新日期：2026-10-05。

## 当前生产范围

当前 `races/content.json` 有 11 个主种族、`subraces/content.json` 有 32 个亚种、`age_profiles/content.json` 有 12 个年龄 profile。半精灵是其中一个主种族，固定包含 `high_half_elf`、`wood_half_elf`、`drow_half_elf` 三个亚种；三个亚种分别引用 `racial_growth_profiles/half_elf.json` 中的独立 profile。

半精灵的身份链是：

`half_elf` race → `half_elf_age_profile` / `high_half_elf_growth` 默认 profile → subrace growth override → strict JSON importer / validator → immutable identity definitions → `RacialGrowthRules` → 创建、属性和保存校验。

## 建卡与成熟

三个分支都以实际年龄和生理年龄 18 岁创建，初始成长度为 G18，成熟上限为 G20。年龄和成长度相互独立：年龄阶段由 `half_elf_age_profile` 的年龄规则投影，成熟阶段由对应 growth profile 的 G 阈值投影。18 岁是 `young_adult` 建卡阶段，20 岁是自然成年阈值；自然年龄的老年、暮年和寿命标尺仍为 120、160、180 岁。

共同 race 修正为敏捷＋1、意志＋1，并通过 race 的 `save_advantage_tags: ["charm", "sleep"]` 提供魅惑与睡眠豁免优势；`fey_ancestry` 是身份 trait marker，不能单独作为优势消费者的证据。普通 `darkvision` 仍是当前身份标签；本文不把它扩展为高级视野或额外视野范围。半精灵不继承人类熟练度×2，不免费获得技能。

| 亚种 | G18 阶段属性 | G20 阶段属性 | 已接入的开局能力 |
|---|---|---|---|
| `high_half_elf` | 智力＋1 | 智力＋2 | 已解锁 MP 池上限＋5%；未解锁 MP 池仍为 0 |
| `wood_half_elf` | 感知＋1 | 感知＋2 | 正式移动点容量＋1；沿用普通移动容量与地格成本规则 |
| `drow_half_elf` | 意志＋1，叠加共同意志后为＋2 | 意志＋2，叠加共同意志后为＋3 | `illusion` 豁免优势 |

三个 profile 都是 `initial_points=18`、`cap=20`，阶段从 G0 的空修正替换为 G18 的＋1，再替换为 G20 的＋2；不累计早期阶段行。木半精灵的移动能力来自 `move_point_capacity_bonus`，不把 `speed_bonus` 标签单独当作战斗效果。卓尔半精灵保留普通黑暗视觉与既有 `drow_magic` 身份标记，不因此宣称免费卓尔法术或高级黑暗视觉。

建卡摘要继续遵守现有呈现策略：展示实际属性成长和豁免优势，但不展示 MP 数值、MP 百分比或“解锁提示”。

年龄 profile 的衰老投影也已落地：120 岁进入老年时力量－2、敏捷－1、体质－2；160 岁进入暮年时力量－3、敏捷－2、体质－3。两行按年龄阶段替换，不叠加；感知、智力、意志不因这组身体衰老规则自动变化，180 岁仍是自然寿命上限。

## 属性与生命周期边界

属性来源保持分离：基础 ROLL、race、subrace、racial growth、年龄与其他正式来源分别投影，成熟阶段替换整行，不把 G 修正烘焙回基础骰点，也不在 trait 与 modifier 中重复同一收益。出生生命使用当前统一的创建和属性上下文；成熟或普通刷新不重发出生生命。

当前没有正式的自然年度 racial G producer，也没有事件／任务奖励 G producer。现有世界步进可识别跨天并处理 daily practice growth，但那条路径服务技能练习资源，不会推进 racial G。后续自然年与事件奖励应复用现有世界时间和事务边界，当前不宣称角色可以通过自然游玩或故事任务到达 G20。

## 存档兼容

半精灵加入 growth profile 后，旧的 v23 半精灵成员可能没有匹配的 `racial_growth_profile_id`；当时 owning save version 升至 24，并在解码阶段以 `save_version_mismatch` 拒绝 v23。矮人必需成长身份随后升至25，提夫林初始身份将当前 owning save version 升至26，因此v25及更早版本均严格拒绝；不按年龄回填 G、不迁移旧成员、不补发成熟属性。当前版本 26 的存档必须保存 profile ID、G 点数和年度边界字段，并通过 `IdentityPayloadValidator` 校验 race/subrace/profile、年龄 profile 和 G 范围。

## 验证入口与证据边界

2026-10-05，`dotnet build magic.csproj --no-restore` 完成，退出码 0，0 警告、0 错误。以下七个聚焦回归经正式外层 runner 的输出错误与 lifecycle 检查，全部 PASS、退出码 0：

- `run_half_elf_identity_regression`：三个分支正式创建、G0/17/18/19/20 阶段替换、年龄独立、MP 池边界、熟练度倍率、正式战斗工厂移动容量与 HUD、实际豁免投骰／劣势抵消、复制与严格身份校验。
- `run_identity_growth_json_content_regression`、`run_elf_growth_content_regression`：strict JSON、生产快照与成长引用，保留精灵四条曲线并加入半精灵三条曲线。
- `run_elf_creation_regression`、`run_elf_growth_runtime_regression`、`run_human_origin_regression`：相邻已实现身份行为回归。
- `run_invalid_save_graceful_regression`：当前版本与前一版本拒绝；三个半精灵分支实际建档、保存 G19／年度游标77，再由新会话从磁盘加载，保留生理年龄18与独立成长状态。修正了该旧测试的人类合法创建夹具遗漏必需出身的问题；缺失配置、损坏存档等负例仍产生预期的结构化诊断。

`run_elf_creation_window_regression` 使用生产建卡场景通过原生运行，实际截图为 3840×2160、Forward+；窗口覆盖五个精灵／卓尔条目和三个半精灵条目。已逐张检查三个半精灵最终摘要，属性、G18/20、移动容量与特性文案正常，退出码 0，生命周期报告 `failures=0`、`legacy_debt=0`。

这些是聚焦运行时与受控原生窗口证据，不代表完整常规套件、平衡模拟或自然玩家成长旅程；自然年度、任务／事件 G 与寿终流程仍未接入。

### 种族特性补充回归

- `run_elf_lineage_trait_regression`：三个半精灵分支均从正式建卡进入战斗工厂，逐项核对共同与亚种特性、普通黑暗视觉、公民民兵熟练标签及木系隐匿标签；魅惑／睡眠均实际投骰验证优势和劣势抵消，卓尔半精灵的幻术优势与其他分支的无优势对照也走正式豁免结算。
- `run_elf_movement_turn_regression`：木半精灵与木精灵实际消耗移动点，检查投影刷新不退款、下一回合恢复至 3 点且不累计；普通精灵的 2 点容量作为对照。

2026-10-05 本轮补测完成：构建退出码 0、0 警告、0 错误；`--pattern elf --fail-on-output-error --lifecycle-correctness` 选出的 7 个回归全部 PASS、外层 runner 退出码 0，各进程 `failures=0`、`legacy_debt=0`。包含本节两个新增入口、扩展后的精灵成长运行时回归，以及精灵创建、半精灵身份、精灵成长内容、建卡窗口回归。本轮窗口测试以 headless 运行，前述 4K 原生截图是此前运行记录，本轮未重跑。

移动回归通过真实 `Move` 命令扣费，再以 `Wait → ConfirmFacing → advance(0)` 进入下一回合；ready 队列仅控制调度，恢复逻辑由正式 timeline 执行，属于受控运行时证据。

视觉、熟练标签和旧 trait marker 的归属断言只证明当前身份投影。`trance`、`racial_spell_grant`、`drow_magic` 等标记不代表已获得入定恢复、免费戏法或卓尔法术；未授予技能的边界单独验证。自然年度、任务／事件成长度仍未接入，不把测试中设置 G 当作自然成长证据。
