# 矮人初始身份、装备条件与推拉抵抗

状态：Current / 已接入生产内容、运行时和通用成长入口。不能把历史测试中设置 G 视为本轮入口的完整玩家验收。

更新日期：2026-10-05。

## 当前数值

`dwarf` 保留黄金矮人、盾矮人、灰矮人三个亚种，中型、种族生命骰 d10、基础速度字段 5。该速度字段不直接换算成当前战斗移动格数。三支固定实际／生理年龄 18 岁、G18/50，以“未成熟”创建；共同体质＋2、毒素伤害减半、毒素豁免优势、技能推拉最大距离减少 1 格。

| 亚种 | 从开局生效的专属能力 | G35—49 | G50 |
|---|---|---|---|
| 黄金矮人 `gold_dwarf` | 普通生命上限百分比＋20% | 感知＋1 | 感知＋2 |
| 盾矮人 `shield_dwarf` | 穿有效身体护甲时，护甲 AC＋1 | 力量＋1 | 力量＋2 |
| 灰矮人 `duergar` | 心灵伤害减半；魅惑／麻痹／幻术豁免优势 | 智力＋1 | 智力＋2 |

G0—34 没有第二属性；阶段整行替换，不能累计成＋3。共同体质只配置于 race，第二属性只配置于独立 growth profile。不会授予额外职业、技能、MP 池或人类的熟练度获取倍率。灰矮人的 `duergar_magic` 已从有效身份 trait 与标签中移除，不再将变巨／隐形列作开局能力；保留其他视觉、武器熟练与石工背景资料，但这些资料不代表新增对应玩法。

矮人年龄 profile 的自然阶段阈值为 0／20／35／50／150／250／320；只有 18 岁的 `child` 阶段允许创建，玩家文案为“未成熟”。250 岁起力量－2、敏捷－1、体质－2；320 岁起替换为－3／－2／－3，精神属性不减。50 岁自然成年、350 岁寿命上限与独立 G 分开，事件成熟不会清除衰老。

## 内容与属性所有权

正式入口是 `races/content.json`、`subraces/content.json`、`age_profiles/content.json`、`racial_growth_profiles/dwarf.json` 和 `traits/traits.json`，经 strict JSON → import model → validator → immutable definitions → `ContentSnapshot` 发布。trait 新增两个默认 0 的非负整数：`forced_move_distance_reduction`、`equipped_body_armor_ac_bonus`；canonical JSON 省略 0，负数和非整数拒绝。identity trait 可使用资源／派生属性修正，基础六维仍必须由身份定义提供，不能重复配置在 trait。

`ProgressionIdentityCatalogData` 借用冻结的 `TraitDefs`，`ContentSnapshot` 与 `ProgressionContentRegistry.GetIdentityCatalogTyped` 两条目录构建入口都传入相同 trait 契约。`CharacterCreationService.BuildCreationAttributeContext` 复用 `CharacterTraitService` 的身份收集和堆叠规则，随后 `InitializeBirthHealth` 按最终体质写入一次出生基础 HP，再用最终快照初始化满血。建卡窗口与正式创建共用该入口。

出生基础 HP 为 `max(1, 6 + 种族生命骰面数 + 2 × floor((体质－10)/2))`。全六维基础值 10 时，共同体质成为 12，基础 HP18、体力104；黄金最终 HP 为 `floor(18 × 1.2)=21`，盾／灰为18。`dwarven_toughness` 的＋20进入普通百分比池，与同池其他百分比相加，也放大固定装备 HP；不是独立乘区，不改变治疗量或每次晋升骰值。普通刷新、换装、成熟和读档不补满 HP，只在超过新上限时夹取。

## 盾矮人的披甲条件

`CharacterTraitService.HasEffectiveBodyArmor` 读取当前装备视图的 body 槽：装备存在、耐久大于 0、正式物品类型为护甲、槽位与占用符合 `EquipmentRules.HasValidEquipmentPlacement`，且该身体防具自身的 `armor_ac_bonus` 贡献为正时启用。套装评估复用同一槽位校验。轻／中／重甲均可；普通衣服、只持盾、空槽、失效防具、非法映射至身体槽的头盔均不启用。条件在添加本 trait 的＋1前计算，不能自激活。

`CharacterManagementModule` 向 trait 聚合传入同一 `equipment_state`；`BattleUnitFactory.RefreshEquipmentProjection` 的战斗内装备 override 因而能重算该条件。收益归于护甲 AC 分量：普通／措手不及保留，接触攻击忽略。重复刷新不累计，破损移除与重新穿戴按当前装备视图更新。`CharacterTraitDisplayText` 复用相同条件显示“当前已生效”或未满足身体防具条件的说明。

## 推拉抵抗

`BattleTraitPassiveProjectionService` 将有效 trait 的最大减距值投影到一个不可驱散的派生状态，玩家显示为“推拉抵抗：距离减少 N 格”；它属于既有 trait passive status layer，每次投影先清除旧层。没有有效 trait 或定义时也清理旧状态，不新增另一份持久矮人状态。

`BattleForcedMoveResistanceRules` 唯一拥有 `max(请求距离－最高抵抗,0)`。只覆盖 `Knockback`、`WindPush`、`AirbornePull`，每个效果段减一次、在路径障碍裁剪前减距；友方救援同样受影响。主动移动、跳跃、闪现、换位、冲锋碰撞挤位和坠落保持现有规则。

正式执行、风推预览、空中牵引计划／落点枚举和 AI 共用减距规则。空中牵引减距后不再合法的指定落点被拒绝；减至 0 时只允许原格作为抵抗结果。0 格不制造移动事件、落地或沿途地形接触，也不触发依赖成功位移的后继效果；同技能其他合法效果与资源消耗照常结算。AI 不再把 0 格位移计作控制收益。

毒素与心灵抗性、save tags 仍由 `RaceTraitResolver`、正式伤害和豁免流程拥有，不在 trait 重复配置。优势不叠骰；优势与劣势抵消。多个 half 不相乘，half 与 double 抵消，immune 优先，绕过来源继续走现有仲裁。

## 保存与成长入口

矮人引入时的 owning save version 为25；提夫林初始身份随后随 v26 发布。正式读取按 [SaveSchemaVersions](../../../scripts/systems/persistence/SaveSchemaVersions.cs) 严格校验顶层版本。原 v24 矮人缺少必需 growth profile，按项目严格策略拒绝旧版本，不迁移、不从年龄回填 G、不补发属性。新档保存 profile ID、G 点数与年度游标，身份校验检查 race／subrace／profile 和范围。

通用自然成长与任务奖励入口已接通：有 growth profile 的成员沿现有年度游标每 5400 个世界步进获得 1 点 G（不超过 cap），实际／生理年龄各增加 1；成长度奖励不增加年龄。当前没有新增寿终或长期休养流程，也没有正式任务 JSON，具体任务仍待接入。当前文档的历史证据不覆盖这些新入口的完整自然玩家旅程。详细设计理由与静态概率保留在[矮人方案](../../proposals/progression/dwarf_race_subrace_design.md)。

## 验证入口

- `tests/progression/schema/run_dwarf_trait_contract_regression.cs`：严格字段、默认值、非法输入、canonical roundtrip、正式 trait 与六维约束。
- `tests/progression/identity/run_dwarf_identity_regression.cs`：三亚种创建、HP／体力、G和年龄阶段、抗性豁免、无免费技能、复制和校验。
- `tests/progression/identity/run_dwarf_equipment_trait_regression.cs`：披甲条件、战斗装备视图、AC类型、刷新与生命百分比组合。
- `tests/battle_runtime/rules/run_forced_move_resistance_regression.cs`：最高值投影、模式边界、正式位移、预览和 AI。
- `tests/runtime/persistence/run_invalid_save_graceful_regression.cs`：版本拒绝及三矮人真实磁盘保存／重新加载。
- `tests/world_map/ui/run_elf_creation_window_regression.cs`：复用生产建卡窗口覆盖三矮人；通过 `MAGIC_DWARF_CREATION_CAPTURE_DIR` 输出原生截图。
- `tests/world_map/runtime/run_forced_move_resistance_presentation_regression.cs`：生产世界场景与棋盘的抵抗前后终点对照；通过 `MAGIC_FORCED_MOVE_RESISTANCE_CAPTURE_DIR` 输出截图。

2026-10-05：最终 `dotnet build magic.csproj --no-restore` 退出码0，0警告、0错误。15个不同的聚焦 headless 回归经 `--fail-on-output-error --lifecycle-correctness` 均通过，外层 runner 退出码0、各进程 `failures=0` / `legacy_debt=0`。除上述五个矮人／位移／存档入口外，覆盖 trait JSON、identity growth JSON、普通建卡服务、人物 trait 服务、人物管理 trait 属性、属性 modifier 管线、人类出身、精灵创建、typed progression registry 和套装评估。

实测包括正式三分支创建与磁盘存取、黄金HP固定装备组合及不回血、盾矮人耐久损伤真正摧毁身体护甲后自动移除全部护甲收益、重新穿戴恢复、接触／措手不及AC、非法槽位拒绝，以及灰矮人的混合伤害与实际豁免投骰。毒素豁免使用诊断效果进入正式 `BattleSaveResolver`：当前生产技能尚无带 `poison` save tag 的直接效果，不能将该测试说成自然敌人遭遇验收。存档负例输出预期结构化错误，runner与生命周期均正常结束。

生产建卡窗口原生回归以 Forward+、3840×2160 完成，退出码0，生命周期无失败；检查三个矮人确认页的六维、HP、G18/50、亚种特性与“未成熟”标签。固定测试ROLL的体质为9，最终体质11，黄金HP19、盾／灰HP16，与全10算例分别为21／18并不冲突。

生产 `world_map.tscn` 与正式战斗棋盘原生回归以 Forward+、1280×720 完成，退出码0，生命周期无失败。四组请求／抗性分别为1/0、1/1、4/0、4/1，实际位移1、0、4、3格；八张前后截图与运行时锚点、棋盘快照、角色渲染终点相符。该受控场景使用合成推离效果和正式 `dwarf_steadfast` trait 投影，验证结算后的位置同步，不代表新动画或完整玩家施法操作流程。两项原生回归与15项headless回归合计17个不同入口。

这些证据不包括完整常规套件、BattleSim平衡、新成长入口的完整自然玩家旅程或寿终。强制位移当前生产展示是结算后同步终点，本次不新增途中位移动画。
