# 龙裔十色初始身份

更新日期：2026-10-05。

龙裔十色沿正式JSON、不可变内容快照和通用身份／特性规则接入。十色均固定18岁成年、G15/15；中型、d12种族生命骰、普通视觉，基础速度字段6。成长两个档位G0/G15均无属性修正；通用自然成长与任务奖励入口已接通，具体任务内容仍待接入。

## 开局数值

表中是相对原始ROLL的完整六维修正，未列项为0；全部由亚种拥有，主种族不再叠加共同力量／体质。

| 亚种 | 六维净修正 | 独立专长 | 龙息与半伤抗性 |
|---|---|---|---|
| 黑 | 力量+1、敏捷+1、体质+2 | 自然护甲AC+1 | 酸蚀直线／acid |
| 蓝 | 体质+1、感知+1、智力+2、意志+1 | 已解锁MP上限+10% | 闪电直线／lightning |
| 黄铜 | 敏捷+1、体质+1、智力+1、意志+2 | charm豁免优势 | 火焰直线／fire |
| 青铜 | 力量+2、体质+2、感知+1 | 指定技能推拉距离-1，最低0 | 闪电直线／lightning |
| 铜 | 敏捷+2、体质+1、智力+1 | 闪避AC+1 | 酸蚀直线／acid |
| 金 | 力量+1、体质+1、智力+1、意志+3 | frightened及dragon_frightful_presence豁免优势 | 火焰锥形／fire |
| 绿 | 敏捷+1、体质+1、感知+1、智力+2 | illusion豁免优势 | 毒素锥形／poison |
| 红 | 力量+3、体质+2 | 体力上限+10 | 火焰锥形／fire |
| 银 | 体质+2、感知+1、意志+2 | 普通hp_max百分比+10% | 寒霜锥形／freeze |
| 白 | 力量+2、体质+2 | 战斗移动点容量+1，普通2→3 | 寒霜锥形／freeze |

龙息维持亚种授予的已学会1级技能、每战1次、AP1、MP0、冷却0、基础伤害12、固定体质豁免DC12成功半伤。直线配置射程5，锥形3，范围参数均2；本次不改技能定义、成长、伤害、DC或次数。

## 真实结算边界

- 自然护甲与闪避分别使用已有AC分量。接触攻击忽略自然护甲、保留闪避；措手不及攻击忽略闪避、保留自然护甲，其他锁闪避规则仍适用。
- AttributeContentRules补齐自然护甲识别；离线／生产共用的TraitImportValueRules补齐自然护甲与移动容量属性。没有龙裔ID分支。
- 蓝龙的mp_max百分比不解锁MP、不授予冥想，也不增加当前MP。已有基础池20、无其他修正时上限22；未解锁仍0。建卡摘要仅显示“蓄能”名称，人物trait详情说明准确资源规则。
- 红龙的体力+10在六维派生体力之后追加，不提高恢复速度。银龙使用普通hp_max百分比池，与同层其他百分比相加并向下取整；不修改持久出生生命、升级生命骰或基础HP百分比来源。
- 青铜的减距仅覆盖Knockback/WindPush/AirbornePull，包括友方拉近；每段减1，同类取最高。0格不取消同效果中的伤害，主动移动、传送、换位、冲锋碰撞和坠落不纳入。
- 白龙移动容量由通用trait属性进入快照和BattleUnitState，初始与正常回合恢复读取相同容量。刷新不返还已消费移动点，不增加AP或改变地格成本。
- 优势严格匹配正式save_tag，无劣势时2d20取高，有劣势按通用规则抵消；不是状态免疫或所有精神豁免优势。
- 原始六维全10、无其他来源时，黑／青铜／红／白HP20，蓝／黄铜／铜／金／绿HP18，银HP22；体力依次为106/99/100/106/101/100/100/117/104/106。都是固定输入算例，非平衡结果。

## 内容、状态与保存

- 内容：races/content.json只绑定dragonborn_growth并保留共同资料；subraces/content.json配置完整六维和每色trait；traits/traits.json新增十个identity trait；age_profiles/content.json只允许adult18；racial_growth_profiles/dragonborn.json提供G15/15。
- 六维不写入trait或烘焙进原始ROLL。专长通过CharacterTraitService聚合，CharacterCreationService出生属性、人物查询和BattleUnitFactory共享来源。
- RacialSkillGrantService继续从原亚种grant授予龙息；RaceTraitResolver维护对应战斗次数和元素抗性，不把次数混入人物技能等级。
- owning save version升至27。v26及更早版本严格拒绝，不迁移、不按年龄补G、不补发专长。现有成员保存字段继续承载profile、G和年度游标，无新存档字段。
- Q141、龙影、家系契约和信仰不影响上述出生身份；本次未实现具体任务或信仰路线。通用入口沿现有年度游标每 5400 个世界步进为有 profile 成员增加 1 点 G（不超过 cap），并将实际／生理年龄各增加 1；奖励 G 不增加年龄。没有新增寿终或长期休养流程，也没有正式任务 JSON。

## 验证

2026-10-05 当前工作区执行结果：

- `dotnet build magic.csproj --no-restore -v minimal` 通过，0警告、0错误。内容校验CLI也独立构建通过。
- races、subraces、age_profiles、racial_growth_profiles、traits五个正式内容域离线校验均通过、零诊断；traits共265项。
- 下列11个定向Godot runner均最终通过、退出0，启用`--fail-on-output-error --lifecycle-correctness`，生命周期均无失败。新增fixture最初的技能授予、AC基线、移动命令与包装器释放问题已修正并重编译复验；以最终通过日志为准。

| 范围 | 已通过runner |
|---|---|
| 十色正式身份与实际能力 | `tests/progression/identity/run_dragonborn_identity_regression.cs` |
| 内容导入与严格校验 | `tests/progression/schema/run_trait_json_content_regression.cs`、`tests/progression/schema/run_identity_growth_json_content_regression.cs`、`tests/progression/identity/run_identity_payload_validator_regression.cs` |
| 出生与属性聚合 | `tests/progression/core/run_racial_hit_point_growth_regression.cs`、`tests/progression/core/run_character_creation_service_regression.cs`、`tests/progression/core/run_attribute_trait_modifier_regression.cs`、`tests/progression/core/run_character_management_trait_attribute_regression.cs` |
| 龙息行为 | `tests/battle_runtime/skills/run_dragon_breath_regression.cs` |
| 创建窗口与冷启动保存读取 | `tests/world_map/ui/run_elf_creation_window_regression.cs`、`tests/runtime/persistence/run_invalid_save_graceful_regression.cs` |

身份runner覆盖十色生产创建、无重复六维、出生HP／体力、蓝龙未解锁与已解锁MP、资源刷新不补满、黑／铜普通及接触／措手AC、四个豁免标签实际投骰与优劣势抵消、青铜正式推拉效果减距、白龙正式3点路径消费及下回合恢复、六种龙息实际命令与每战次数。项目基础AC为8，原始六维全10的正面算例中黑龙普通／接触／措手AC为9/8/9，铜龙为10/10/8。青铜友方拉近采用正式效果定义直接调用强制位移解析器，不表示现有敌方限定技能已开放友方目标。

保存runner覆盖十色正式创建后重新建立GameSession读档，核对身份、成长游标、龙息来源、专长唯一性及已消耗资源，并验证验收时的 v27 可读、v26 被拒绝；已有损坏存档负例会按预期产生拒绝诊断。

另以Vulkan生产渲染运行同一创建窗口runner，原生3840×2160，退出0、生命周期无失败；保存并目视检查十色确认页与亚种选择区域，共11张截图。各色属性／专长／龙息内容、长文本换行与按钮区域正常，蓝龙摘要没有MP数值或解锁文案，白龙移动点容量显示3。查看工具将截图缩放展示，未进行1:1像素锐度评估。

日志与截图位于`.tmp/dragonborn-2026-10-05/`：身份最终日志为`run_dragonborn_identity_regression.final.log`，存档修复后日志为`run_invalid_save_graceful_regression.retry.log`，原生日志为`native-creation.log`，截图位于`native/`。

上述证据是定向回归和受控原生创建窗口验收，未执行完整例行套件、平衡模拟或新成长入口的完整自然玩家旅程；不将其扩展为十色等强度或自然寿终玩法的证明。

同日另补充原生3840×2160应用输入流程：十色各建卡一次、独立进程冷读档一次，20流程全部退出0、输出错误与生命周期失败为0；六种龙息均通过真实UI施放并验证伤害、AP与次数扣除，白龙另完成正式3成本路径的移动点3→0消费。十色确认页及人物特性页已目视检查。实机还发现战斗底栏移动点圆点被标成“AP”，现将前缀更正为“移动”。完整过程、截图和覆盖边界见[原生流程验收](../../reviews/2026-10-05-dragonborn-native-acceptance.md)。

设计来源：[十色开局方案](../../proposals/progression/dragonborn_race_subrace_design.md)。
