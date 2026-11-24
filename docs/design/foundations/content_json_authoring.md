# Content JSON 作者与生成边界

> 状态：`Current / Implemented`
> 核对日期：`2026-08-24`

## 定位

全部 gameplay/config content 的 production authoring truth 位于
`data/configs/json/<domain>/*.json`。这些域共享同一条 plain C# 导入边界：

```text
JSON document
  -> file-local template merge
  -> strict source-generated DTO parse
  -> immutable plain ImportModel
  -> domain-local validator
  -> Definition projector
  -> ContentSnapshotBuilder cross-domain validation
  -> immutable ContentSnapshot
```

JSON 不构造 Godot `Resource`，ImportModel 和 Definition 不保存文件路径、Godot
collection、`JsonElement` 或 raw DTO。production 没有 content `.tres` discovery、Resource
adapter、Resource-to-Definition fallback 或 authored-path reverse lookup。`data/configs/` 下唯一
保留的 `.tres` 是 `engine_assets/engine_asset_catalog.tres`；它和四类 typed entry 是唯一
Godot Resource authoring 边界。

file-local template 必须从至少一个 entry 经父模板链可达；孤立声明由
`content.json.template.unused_template` 在 strict DTO parse 前 fail closed。当前 selector 仍是单个
`template` ID，不把多轴组合伪装为多个互不生效的声明；需要多模板组合时应作为 schema cutover
单独设计并全量迁移，而不是在 merger 中增加静默兼容格式。

## 当前域与所有权

| Domain group | Production owners |
|---|---|
| progression/equipment | skills、items、traits、equipment abilities、gear sets、recipes |
| enemy/battle | AI brains、enemy templates、encounter rosters、battle encounters、barriers/layers、special-profile manifest/profile |
| quest/identity | quests、contingency templates、gameplay configuration、professions、races、subraces、faith、age profiles、bloodlines、ascensions、stage advancements |
| tools/world | BattleSim profiles/scenarios、world presets/generations/shared |

`ContentJsonSchemaCatalog.All` 是当前 domain 清单的代码权威；当前规模由各 registry 的 focused
回归锁定，不在设计文档复制易漂移计数。

`gameplay_configuration` 是进程级规则配置域，集中拥有成就定义、据点商店目录、
新游戏队伍/起始武器标签规则与身体防具、`battle_skill_roles` 核心战斗技能角色，以及技能/装备生成
BattleSim 的基准角色 ID。基础攻击只在 `battle_skill_roles.basic_attack_skill_id` 声明一次，
两个生成 fixture 借用该投影。运行时只消费
投影后的 `GameplayConfigurationDefinition`；不得在 registry、session、商店服务或生成门禁中
保留同一批内容 ID、价格、概率或初始成员的代码种子。

`new_game_party.starting_body_armor_item_id` 必须引用可装备于身体槽位的防具。当前配置为
`leather_jerkin`（皮革短甲）；`GameSession` 创建新成员时以普通品质、满耐久生成独立实例并
自动装备，与按随机技能选择的起始武器并存。它提供基础护甲加值 +2，不增加生命值。
该配置只影响新档创建；已有存档直接恢复保存的装备，不重新发放。

物品 JSON 是旧 item-template 链的最终展开结果；production 不再执行模板继承或
`MergeWithTemplate`。装备能力的 condition/action payload 是 plain import model；kind
词表继续由现有 handler spec 定义，schema 不增加第二套 handler ID。

## 构建顺序与跨域引用

`ContentSnapshotBuilder` 显式保持依赖顺序，不把跨域构建塞进单域 descriptor：

```text
gameplay configuration (single import; achievements + battle skill roles)
  -> progression definitions (skills + traits + equipment abilities; achievements injected)
  -> items
  -> gear sets (item + trait + equipment binding IDs)
  -> recipes (item IDs)
  -> remaining snapshot domains
  -> gameplay/contingency cross-domain reference validation
```

单域 validator 只验证本域 shape、closed vocabulary 和局部不变量。item icon、item
trait/skill、equipment binding、gear-set member/trait、recipe input/output 等引用在组合
图上验证。contingency template 的充能材料同样必须在 snapshot publication 前解析为正式
item definition。`RecipeContentRegistry.Setup(itemDefinitions)` 明确表达 recipe 对 item
definition 的依赖。生成闭包的 cross-domain 层还复用正式
`ItemTraitContentValidator`、`SkillBookItemContentValidator` 与 gear-set definition
validator，避免只验证“ID 存在”却漏掉 trait source、skill learn-source、阈值顺序或
per-world-day usage-anchor 等 production business contract。

## 资产 ID

内容只传播稳定 engine-asset ID。item 的 `icon_asset_id`、skill 的 `icon_id` 与 enemy sprite
ID 在
snapshot publication 前必须由 `EngineAssetResolver` 解析为已发布 `Texture2D`；unknown
或 wrong-type ID 会使 publication 回滚。catalog 只提供 `asset_id -> typed Resource` 正向查询；
不存在 authored path 到 ID 的 migration seam。UI/HUD 不拼接或直接加载 authored 路径。

## Schema 与离线校验

`ContentJsonSchemaCatalog` 从 DTO metadata、nullability policy 和 closed-kind spec 导出
受版本控制的 schema。`tools/content_json_validation` 通过 linked compile 复用同一套
纯 CLR document、parser、ImportModel 和 domain validator；它不引用 Godot、不构建
snapshot，也不执行跨域或 BattleSim 校验。

技能域的完整本地 validator 与 immutable-value projector 由两端共享源码执行；独立编译以
纯 CLR `ContentValidationName` 承载标识值，正式构建保持 `Godot.StringName` API。
mastery、成长、combat profile、cast variant 与嵌套效果规则不因离线模式而跳过。
Godot `Expression.Parse` 仍是正式导入的引擎专属门禁：离线工具共享表达式边界、引号和括号校验，
其成功不代表已经验证完整 Godot 表达式语法。跨技能引用、资产及快照发布继续由正式门禁负责。

workspace 只关联 JSON 与 tracked schema。schema regression 对重新导出结果做
byte-exact 比较；离线 CLI 对每个域输出带 `source_label`、JSON pointer 和稳定 rule ID
的 JSON/NDJSON 诊断。

### 省略默认值

item、trait、gear_set、equipment_ability 域里，值等于字段默认值的 key 直接省略（`""`、`[]`、
`0`、`false`；`max_dex_bonus` 的默认值是 `-1`，trait 的 `charge_scope` /
`charge_reset_timing` 是 `"none"`）。显式写默认值仍合法，未知 key 仍被严格 DTO 拒绝。

可空字段的默认值是 `null`，同样省略，省略等同显式 `null`：item 的 `equip_requirement`、
`weapon_profile`；equipment_ability 中 reaction 和 action 的 `condition_group`、`roll_gate`，
reaction 的 `outcome_table`，granted action 的 `availability_conditions`，骰子项的
`count_bonus_fact`，fatal intercept 的 `roll_gate`、`recovery_dice`，以及召唤的
`natural_weapon_damage_dice`。显式 `null` 仍只在 nullability policy 列出的容器路径合法。
完整的空 condition group 是对象，不等同 `null`：AI 分类按对象处理，fatal success 会拒绝它。
`weapon_profile_overlays` 的 `condition_group` 不可空，仍然必填。

source-generated STJ 对缺失的 `init` 属性传 `default(T)`，属性初始值不生效。可省略的字符串、
列表和非零默认值字段因此用 `{ get; set; }`，否则省略后导入得到 `null`。
`run_content_json_omitted_defaults_regression` 同时固定省略后的导入值和生产文件不再写回空 key。

## 装备生成闭包

`EquipmentClosureGenerationCatalog` 是生成方的只读输入合同，只导出：

- 五个装备闭包 domain schema；
- 已发布的 skill、profession、item、trait、equipment pack/binding、gear-set、recipe 与 texture asset
  ID 列表。

它不导出路径或 `.tres`。候选闭包依次经过：

1. schema / strict DTO；
2. domain-local validator；
3. 与当前 snapshot 合并后的跨域 ID 和业务引用；
4. `EquipmentClosureGenerationBattleSimGate` 的真实战斗抽检。

前三层通过 `EquipmentClosureGenerationValidationProtocol` 输出机器可读 stage、稳定 rule
ID、`file.json#entry_id`、JSON pointer、expected 和 actual；每层有独立非零退出码。
BattleSim adapter 位于 `scripts/systems/battle/sim/generation/`，只消费组合后的 immutable
definitions，不修改或重新发布 process snapshot，也不进入 routine regression。

## 验证入口

- schema：`tests/runtime/validation/run_content_json_schema_export_regression.cs`
- item/trait/equipment/gear/recipe focused JSON runners：`tests/runtime/validation/` 与
  `tests/progression/schema/`
- 生成 catalog 和前三门：`run_equipment_closure_generation_*_regression.cs`
- BattleSim 门：`tests/battle_runtime/simulation/run_equipment_closure_generation_battle_sim_gate_regression.cs`
- Windows package：`tests/export/run_windows_export_smoke.py`，真实导出包内构建完整 snapshot、
  复读 production JSON domains 与 typed engine-asset catalog
