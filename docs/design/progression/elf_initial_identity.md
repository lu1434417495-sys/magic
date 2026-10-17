# 精灵谱系初始身份与成长度底座

首期范围是五个初始条目的创建、属性投影和存读档。通用自然成长与任务奖励入口已接通：有 growth profile 的成员按既有年度游标每 5400 个世界步进获得 1 点 G（不超过 cap），同时实际／生理年龄各增加 1；成长度奖励不增加年龄。当前没有新增寿终或长期休养流程，也没有正式任务 JSON；具体任务仍待后续内容接入。相关入口也适用于即将补充的[半巨人初始身份](half_giant_initial_identity.md)。

## 内容与状态

`elf` 保留 `high_elf`、`wood_elf` 并新增 `gold_elf`；`drow` 保留两个卓尔亚种。创建继续使用真实 race/subrace ID 与同一组基础骰点。三个年龄 profile 的唯一建卡阶段是未成熟，默认实际／生理年龄 18 岁。

`RacialGrowthContentRegistry` 将 strict JSON `racial_growth_profiles` 导入不可变定义并随 `ContentSnapshot` 发布。种族提供默认成长 profile，亚种可以覆盖成长和年龄 profile；`RacialGrowthRules` 是唯一解析入口，创建、界面、身份校验与运行时共享它。成长阶段从 0 开始，阈值严格递增，最后一段起点等于 cap。

成员保存独立的 `racial_growth_profile_id`、`racial_growth_points` 与 `racial_growth_year_boundary_world_step`。创建点数来自 profile 的 `InitialPoints`（精灵／卓尔四条曲线均为 18），游标锚定创建世界时间。复制和 Party canonical save snapshot 保留这些字段；成长字段自版本 23 接入，半精灵引入时升至版本 24，矮人必需成长身份再升至版本 25，提夫林初始身份将当前版本升至 26；v25 及更早版本均严格拒绝，不迁移，也不从年龄隐式补齐 G。刷新属性和读取存档不发放点数。

## 属性与资源

最终六维按基础骰点、race、subrace、当前 `racial_growth` 阶段、按生理年龄计算的年龄来源以及其他正式来源聚合。成熟阶段整行替换，不累计历史阶段；这类成员的旧阶段提前不再驱动成熟。金精灵的年龄 profile 与成长 cap 独立于其他精灵。

| 18 岁初始条目 | 六维净修正 | 其他收益 |
|---|---|---|
| 通系 | 敏捷 +2、智力 +2 | 已解锁 MP 池上限 +10% |
| 木精灵 | 敏捷 +2 | 移动点容量 +1 |
| 两个卓尔条目 | 敏捷 +2 | 保留既有卓尔身份能力 |
| 金精灵 | 敏捷 0，其余五维 -2 | 后续成熟阶段提供精神属性与 MP 百分比 |

木精灵感知、卓尔意志在 G=80/100 时分别为总计 +1/+2。金精灵使用 0/50/150/300/600 阈值。成熟与衰老独立，年轻且成熟的金精灵不受老年惩罚。

MP 不由智力、意志或成熟自动生成。资源解锁仍由 `UnitProgress` 的独立解锁事实拥有；种族只修正已有 MP 池，基础池为 0 时百分比仍为 0。现有随机起始耗蓝技能通过基础冥想与正式资源解锁机制获得初始池。属性重算不补满当前 MP。

建卡页面不展示 MP 数值、解锁提示或百分比说明。精灵特性摘要只写已接入的属性、豁免和移动效果；成长收益注明成长度阈值。旧内容中的戏法、入定、武器训练、视觉和对话标签不作为已生效能力展示。

木精灵的 `move_point_capacity_bonus` 是通用属性，通过标准属性快照进入 `BattleUnitState.GetMovePointCapacity()`。初始移动点、投影刷新与回合恢复读取同一容量，刷新不返还已花费的移动点。共用 `fleet_of_foot` 标签不被整体增强。

出生 HP 使用 `6 + 种族生命骰最大值 + 2 × 体质修正`（至少为 1），体质取创建完成后的最终身份属性且不含装备临时修正；后续成熟不重新计算出生 HP。起始技能候选在最终身份与骰点确定后筛选，不通过改骰点或赠送 AP 规避资源不足。创建预览使用同一属性 context。

## 验证入口与范围

- `run_elf_growth_content_regression`：内容引用、成长曲线和严格导入。
- `run_elf_creation_regression`：五项创建、年龄、基础骰点、出生属性与资源边界。
- `run_elf_growth_runtime_regression`：金精灵各成长阈值前后完整六维、阶段替换、MP 独立解锁、成熟与衰老、出生生命不重发、保存／复制、木精灵正式战斗工厂。
- `run_elf_lineage_trait_regression`：五个精灵／卓尔与三个半精灵条目经正式建卡和战斗工厂投影，验证魅惑／睡眠实际优势投骰及劣势抵消、卓尔半精灵幻术优势、各分支视觉／熟练标签和有效特性归属。
- `run_elf_movement_turn_regression`：木精灵、木半精灵实际移动消耗与下一回合恢复至 3 点，普通精灵恢复至 2 点作为对照。
- `run_elf_creation_window_regression`：生产窗口选项、固定年龄、预览与受控原生截图。

2026-10-05 补测：`dotnet build magic.csproj --no-restore -v minimal` 退出码 0，0 警告、0 错误；随后 `python tests/run_regression_suite.py --pattern elf --fail-on-output-error --lifecycle-correctness` 串行运行上述六个入口及 `run_half_elf_identity_regression`，7/7 PASS、外层 runner 退出码 0，各进程 `failures=0`、`legacy_debt=0`。本次窗口测试为 headless 数据／场景回归，没有重新做原生截图、4K 或完整常规套件验证。

移动回归通过真实 `Move` 命令检查落点、移动事实和扣费，再以 `Wait → ConfirmFacing → advance(0)` 进入下一回合；ready 队列只控制调度顺序，移动点恢复由正式 timeline 执行。这属于受控运行时验证，不代表自然玩家完整战斗旅程。

视觉、武器／防具熟练和入定等旧身份标记的验证范围是正式内容到单位的归属投影；免费戏法与卓尔法术验证当前不授予技能的边界。标签通过不代表黑暗环境视距、武器额外收益或入定恢复等尚未接入玩法已验收。卓尔的视觉标签与内容距离保留；本次没有改变地图黑暗视觉、遮挡规则或新增卓尔免费法术。上述入口不代表完整自然成长路线或自然新档冒险已验收。
