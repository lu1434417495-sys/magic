# 全量回归定位与修复记录

状态：2026-11-13 完成统一源码版本的完整复验，902/902 通过、0 失败，总驱动退出码 0。首轮 65 项失败全部复验通过。

## 范围与基线

- 工作区：`E:/game/magic`，`main`，起始 HEAD `4ab8f04`，保留既有共享脏树，未提交。
- 首轮正常回归集合为 901 个 Godot runner；新增悬停拆卸信号回归后为 902 项。不包含 BattleSim、平衡、基准或应用 E2E。
- 构建后使用 `tests/run_regression_suite.py --fail-on-output-error --lifecycle-correctness`；每个 runner 保留 180 秒上限，错误输出和异常退出均计失败。
- 全量首轮 `scan1`：901 项完成，836 通过、65 失败，16 个分片均正常完成并返回非零总结果。分片使用源码、资源、程序集和用户目录相互隔离的 NVMe 副本。
- 首轮程序集 SHA256：`39138ff81fb3e03000744b72da2de2a943b944b89cefd79b33916df4ea9c06ee`。
- 先前机械盘上并发加载资源的中断轮次属于测试基础设施诊断，不计作完整测试或游戏缺陷证据。

## 已定位的生产缺陷

| 问题 | 修复与回归证据 |
| --- | --- |
| 预览异常发生于 trace span 建立前 | 把 detached read view 访问放入 trace 作用域；既有异常回归检查结束事件。 |
| 普通攻击预估的默认技能 ID 触发字典空键异常 | 复用现有技能查询的空 ID 语义；检查正常伤害及真实 HP 不变。 |
| 复起预览对 detached 副本做 canonical roster 身份校验 | 通过只读视图查询正式目标资格，继续在副本计算；检查复起事实、行动阈值及资源不变。 |
| 换装预览未复制战斗背包 | 同一 detached snapshot 深拷贝背包与实例；检查重复预览、耐久和列表隔离。 |
| 穿单位移动把整段普通许可与实时相位许可混为一谈 | 冻结本段实际普通资格；相位与墙体预算逐步复核；覆盖同时持有、失效和新段重新资格。 |
| 保留原到期时间的猎物标记可被活跃重标替换 | 仅 `PreserveMarkExpiry` 策略拒绝替换活标记，保留普通策略付费刷新。 |
| 地面装备技能仅按单位效果判为空，付费后跳过地形或冲锋 | 用本次施放的完整有效效果集分类，继续正式执行路径。 |
| 屏障筛空目标后补充投影又生成伤害范围 | 中间及最终远程投影均遵守 canonical 目标和随机链候选集合。 |
| Burst 固定补包来源键与活跃来源查询不一致 | 统一使用 binding-source 键，保留来源失效门禁。 |
| 蓄力后的伤害预览被后续重投影覆盖回基础 W 倍率 | 各重投影共享同一命令有效效果列表，保留预览与正式最大伤害对等检查。 |
| 无 W 固定箭执行时丢失显式远程武器投送类别 | 使用包含技能定义的 canonical 投送解析，复用原资格规则。 |
| 场景退出的悬停输入触发新的 HUD 工作 | 在两个输入边界拒绝离树棋盘及待删除面板；新增真实场景生命周期回归，保留正常 hover/clear。 |

## 测试夹具与契约维护

- 移动力夹具同时声明容量，避免正式 reconcile 正确截断后把资源门禁误判为移动机制失败。
- 跳跃和高地夹具显式建立高度基准，并通过 grid setter 同步高度、列和边缓存。
- 固定命中、武器骰或生产有效武器在正式初始化后保持正确夹具条件；不放宽技能门禁。
- 冷却与每正常行动次数分别测试，推进 TU 不等于开始下一次正常行动。
- 内容测试按实际 DTO、不可变定义、目录身份与 handler/schema 闭合检查；保留确有意义的完整序列化和诊断 golden。
- Resource 仅为诊断输入；完整生产 JSON DTO 与 import model 对等，不能要求所有新增 JSON 字段回填 Resource 导出。
- 直接反应入口测试使用正式 root 和对应 timeline/activation/auto-cast 来源；静态清单登记真实入口。

## 已执行验证

- 最新统一构建通过，0 警告、0 错误；程序集 SHA256 为 `5afce6e54aa855a57523a3bed76817670760f0300b15d34c8c36e819b80ed2b9`。
- `batch1` 定向复测：17/17 通过，均正常退出且生命周期检查通过。
- 首轮 65 项失败均先完成针对性复测，再在同一冻结版本的完整复验中全部通过；新增 hover 拆卸回归也已通过。
- 当前源码 Python tooling：91 项通过、退出码 0；架构 analyzer：9 项通过、退出码 0。二者独立于 Godot runner，不相加声称 Godot 测试数量。
- 5 项重型回归已在原 180 秒上限下串行完成：方向 160 分支约 140 秒、生命周期 110 轮约 120 秒、元素 170 分支约 148 秒、通用 160 分支约 155 秒、完整动画预览约 102 秒。动画的两条旧时长阈值已替换为真实播放器完整时长合同。
- 晋升测试按真实人类熟练度倍率修正临界夹具；全部 75 组技能诊断 golden 严格比较通过。没有降低失败检查或修改生产成长数值。
- 完整复验对 897 个普通 runner 使用独立副本，对 5 个重型 runner 使用单进程串行；每项均由正式 runner 检查输出错误、生命周期、退出码和 180 秒上限。

最终清单与结果逐项核对：902 个唯一 runner，无漏项、无重复；897 项普通测试与 5 项重型测试全部正常退出。源码 SHA256 核对只发现本报告更新，生产源码、测试源码、生产内容及程序集均与执行快照一致。

这次验证为例行 headless 回归；不代表 BattleSim、数值平衡、性能基准、应用 E2E 或人工原生画面验收。没有调整 180 秒时限、屏蔽错误输出或降低生命周期检查。

## 首轮 65 项失败逐项记录

下表与 `scan1-monitor.json` 的 65 个唯一 runner 一一对应。生产缺陷、测试夹具、契约维护和运行调度分别标明；表中只归纳能够由首轮诊断、当前相关差异及定向结果确认的原因，不把共享脏树的全部变化归为本轮修复。定向通过属于不同批次证据，统一源码的完整复验状态单列。

| # | Runner（仓库路径） | 具体原因与修复 | 状态 |
| --- | --- | --- | --- |
| 1 | `tests/battle_runtime/runtime/run_dragon_scale_set_regression.cs` | **夹具**：正式入场重建武器投影，覆盖预先设置的固定 D6，逐段伤害变成 12 而非 14；把确定性武器安装移至入场后。 | 通过（退出码 0） |
| 2 | `tests/battle_runtime/runtime/run_heartbane_weapon_ability_regression.cs` | **夹具**：次数资格查询缺少当前战斗上下文，失败与重试又经辅助方法重建战斗；建立同一正式战斗，向 availability 传入 `BattleState`，直接提交两次命令，验证失败不消费、成功消费。 | 通过（退出码 0） |
| 3 | `tests/progression/schema/run_equipment_defense_schema_regression.cs` | **契约/夹具**：防御种类已增至 13，旧测试仍固定 12 且假设每个 binding 都有防御数组；补远程武器 AC typed 夹具及非法载荷检查，以枚举/schema/registry 闭合校验，安全跳过无数组的 binding。 | 通过（退出码 0） |
| 4 | `tests/text_runtime/commands/run_battle_equipment_text_command_regression.cs` | **生产缺陷**：换装 detached 预览漏复制战斗背包，HUD 获得“找不到实例”而非泛化需求失败；在 detached snapshot 复制背包，恢复同一实例的正式需求预览。 | 通过（退出码 0） |
| 5 | `tests/world_map/runtime/run_prismatic_sphere_presentation_regression.cs` | **夹具**：只给 10 点当前移动力，未给相同容量，正式 reconcile 后穿越路径无法发生，公共队列为空；显式给 10 点容量并增加命令/事实诊断。 | 通过（退出码 0） |
| 6 | `tests/battle_runtime/rules/run_lightbringer_healing_rules_regression.cs` | **生产缺陷**：复起预览拿 detached 单位做 canonical roster 身份校验，误判尸体不可复起；资格查询使用正式只读目标，治疗计算继续使用副本。 | 通过（退出码 0） |
| 7 | `tests/battle_runtime/runtime/run_highland_eagle_burst_regression.cs` | **生产缺陷及夹具**：高度直写未同步 grid；Burst 固定伤害补包来源键与活跃来源查询不同；后续伤害重投影丢失蓄力 W 倍率，无 W 固定箭又丢失显式远程投送类别。改用高度 setter、统一 binding-source 键、共用有效效果列表和 canonical 投送解析，保留普通/Burst 最大伤害与执行对等检查。 | 通过（退出码 0） |
| 8 | `tests/runtime/validation/run_skill_canonical_json_schema_regression.cs` | **契约**：CombatEffect DTO/writer 已有 229 字段，旧断言固定 225；改为字段名称唯一、数量相等及完整名称集合对等，保留其他稳定合同的固定数量检查。 | 通过（退出码 0） |
| 9 | `tests/world_map/runtime/run_world_map_runtime_log_dock_regression.cs` | **契约**：日志 tooltip 已使用可观察日志条数，旧断言要求 `text_budget`；改为核对 `log_entries` 与正式 `BattleObservedLogProjection` 数量一致。 | 通过（退出码 0） |
| 10 | `tests/battle_runtime/rules/run_status_effect_semantics_regression.cs` | **夹具**：手工状态 payload 缺当前 schema 的 progression eligibility/remaining TU，反序列化先整体拒绝，掩盖 StringName ID 检查；补齐必需字段并先验证完整夹具合法。 | 通过（退出码 0） |
| 11 | `tests/battle_runtime/runtime/run_battle_projection_lease_regression.cs` | **契约**：预览、伤害、状态/单位快照已增加潜伏、治疗、临时 HP、资源转移等字段，固定键序和 JSON golden 过期；更新完整键序和 golden，补充新增字段载荷/隔离断言。 | 通过（退出码 0） |
| 12 | `tests/battle_runtime/runtime/run_blood_knight_set_regression.cs` | **夹具**：入场重建武器覆盖固定 D6，实际生命伤害不足 10，20% 吸血只有 1；入场后安装固定武器，先断言确实造成 10 伤害再检查吸血 2。 | 通过（退出码 0） |
| 13 | `tests/battle_runtime/runtime/run_frostbite_weapon_ability_regression.cs` | **生产缺陷**：地面装备技能仅按单位效果判断为空，付费后跳过冰封之路地形效果；以本次施放完整有效效果分类并走正式地面执行，补未选地格不变和变更事实检查。 | 通过（退出码 0） |
| 14 | `tests/battle_runtime/terrain/run_ground_field_lifecycle_payment_regression.cs` | **夹具**：6 点移动力缺相应容量，reconcile 后付不起两步冻结费用，移动事实为零；显式增加移动容量，保持逐步付费断言。 | 通过（退出码 0） |
| 15 | `tests/runtime/lifecycle/run_application_lifecycle_soak_regression.cs` | **运行调度**：首轮在 180 秒内未完成；复验时单进程串行调度该重型 runner，保留 110 轮及原 180 秒限制，定向约 120 秒正常退出。首轮超时本身不能证明生命周期缺陷。 | 通过（退出码 0） |
| 16 | `tests/world_map/ui/run_party_character_details_regression.cs` | **契约**：人物档案已增加“探索”页，旧夹具仍列八页；更新九页名称、数量与逐页检查。 | 通过（退出码 0） |
| 17 | `tests/battle_runtime/ai/run_battle_ai_melee_charge_behavior_regression.cs` | **生产缺陷**：普通攻击伤害预估的默认空技能 ID 进入字典查询，抛空键异常；复用现有技能查询的空 ID 语义，保留正常攻击预估。 | 通过（退出码 0） |
| 18 | `tests/runtime/validation/run_full_combat_effect_import_contract_regression.cs` | **契约**：把诊断 Resource 导出当作完整生产 JSON 合同，新 JSON-only 字段导致错误报不等；改为生产 DTO/import model 完整对等、Resource 字段可表达的子集，并检查 JSON-only 字段投射到不可变定义。 | 通过（退出码 0） |
| 19 | `tests/runtime/validation/run_world_map_content_validator_typed_regression.cs` | **夹具**：依赖旧 JSON 排版的字符串替换不再命中，所谓循环夹具实际没构成循环；按 JSON 节点定位 generation 并显式建立自身引用。 | 通过（退出码 0） |
| 20 | `tests/progression/schema/run_skill_validator_diagnostic_golden_regression.cs` | **契约**：execute 等新增/调整的校验诊断未登记，首个失败提前中止其余 golden；审核并补齐 rule inventory 与精确诊断 golden，收集全部夹具差异后统一失败，仍做完整多重集合比较。 | 通过（退出码 0） |
| 21 | `tests/world_map/runtime/run_directional_ten_presentation_regression.cs` | **运行调度**：首轮 180 秒超时；复验时串行调度该重型 runner，保留 160 分支与原时限，定向约 140 秒正常退出。 | 通过（退出码 0） |
| 22 | `tests/battle_runtime/ai/run_battle_ai_trace_projection_lease_regression.cs` | **契约**：UnitCodec 增加 typed relic/summon 等状态，旧测试固定历史键表；按捕获的正式 snapshot 键序检查 lease，并补 relic/summon 值和脱离原 owner 的隔离验证。 | 通过（退出码 0） |
| 23 | `tests/battle_runtime/rules/run_highland_eagle_mark_schema_regression.cs` | **夹具**：手工 pack 未给 `schema_version=1`，校验上下文又缺 `KnownStatusIds`；补当前 schema 和完整上下文后测试猎物标记 lifetime ABI。 | 通过（退出码 0） |
| 24 | `tests/battle_runtime/runtime/run_phoenix_rebirth_single_item_behavior_regression.cs` | **生产缺陷**：地面装备技能空效果分类忽略冲锋的有效效果，付费后未执行，火焰冲锋停在原点；以完整有效效果集判断，恢复正式冲锋执行并增加路径停止原因诊断。 | 通过（退出码 0） |
| 25 | `tests/equipment/run_abyss_gazer_acquisition_regression.cs` | **夹具**：每日冥想增长测试缺 MP 解锁、有效种族年龄、生产身份/潜修配置，且未接近正式计价门槛；补正式条件并把投入设为增长前一单位，再经每日入口检查基础 MP 增长。 | 通过（退出码 0） |
| 26 | `tests/runtime/validation/run_resource_validation_regression.cs` | **测试基础设施**：内容验证总入口未装配 racial growth registry，16 个合法种族/亚种引用被误报缺失；构建并验证该 registry，将定义传入正式身份校验上下文。 | 通过（退出码 0） |
| 27 | `tests/world_map/runtime/run_elemental_ten_presentation_regression.cs` | **运行调度**：首轮 180 秒超时；复验时串行调度该重型 runner，保留 170 分支与原时限，定向约 148 秒正常退出。 | 通过（退出码 0） |
| 28 | `tests/battle_runtime/rules/run_highland_eagle_opening_jump_regression.cs` | **夹具**：把 `current_height` 直写当绝对高度，未同步 grid 列/边缓存，落差判断失真；先建立平地基准，用 grid setter 按 base height 设置绝对高度，障碍案例先断言无障碍跳跃合法。 | 通过（退出码 0） |
| 29 | `tests/battle_runtime/runtime/run_equipment_unit_transit_regression.cs` | **生产缺陷**：整段普通穿单位许可被错误改为逐步活跃判断，来源到期后中途失效；冻结本段已取得的普通许可，相位/墙体预算继续实时检查，补同时持有、失效及新段不能复用旧许可案例。 | 通过（退出码 0） |
| 30 | `tests/battle_runtime/skills/run_archer_tripwire_arrow_regression.cs` | **夹具**：机关移动案例声明 6 点移动力但容量不足，尚未走到机关就停止；补容量并对不足的事实列表防越界，保留实际触发、消耗和 Boss 熟练度断言。 | 通过（退出码 0） |
| 31 | `tests/static_analysis/run_battle_reaction_contract_static_regression.cs` | **契约/夹具**：新辅助夹具直接反应入口未登记 root manifest，部分直接调用还缺正式 root/来源；补真实入口清单，并使对应夹具使用正式反应 root 与 timeline/activation/auto-cast 来源。 | 通过（退出码 0） |
| 32 | `tests/world_map/runtime/run_azure_dragon_presentation_regression.cs` | **夹具/播放契约**：直接播放原始 batch，把已嵌入贯穿动作的屏障事实重复排队，固定 100 帧也未跟随正式播放器时长；改用生产 delta 去重投影并按播放器完整时长推进，验证屏障端点和释放。 | 通过（退出码 0） |
| 33 | `tests/battle_runtime/presentation/run_battle_animation_preview_regression.cs` | **运行调度及契约**：首轮超时；串行后发现中断片段实际可短于旧固定 0.5 秒阈值。保留原 180 秒限制，以真实播放器完整时长和小幅时钟余量校验对应片段，最终定向约 102 秒正常退出。 | 通过（退出码 0） |
| 34 | `tests/battle_runtime/presentation/run_lightbringer_healing_preview_regression.cs` | **生产缺陷**：复起资格对 detached 尸体做 canonical 身份检查，治疗事实未包含目标，hover 缺尸体 ID；资格改查正式只读目标，补复起 HP/恢复 TU 与真实 HP/AP/移动/进度不变断言。 | 通过（退出码 0） |
| 35 | `tests/battle_runtime/runtime/run_highland_eagle_first_use_cost_regression.cs` | **夹具**：仅清单位冷却即期待第二次跳跃，忽略实例 40 TU 冷却及每正常行动一次门禁；显式验证实例截止时间、同 activation 仍耗尽，再开始新 activation 测第二次消耗。 | 通过（退出码 0） |
| 36 | `tests/battle_runtime/schema/run_stage6_battle_json_contract_regression.cs` | **契约**：encounter 已从 11 增至 15，旧断言固定内容数量；改查导入 ID 唯一、与 ContentSnapshot 完整集合相等，并逐项核对 roster 与 objective 投射。 | 通过（退出码 0） |
| 37 | `tests/progression/schema/run_trait_json_content_regression.cs` | **契约**：新增 movement tag 校验后规则数为 63；更新清单预期并补合法、重复、未知 movement tag 三类断言。 | 通过（退出码 0） |
| 38 | `tests/runtime/validation/run_item_json_content_regression.cs` | **契约**：装备家族 JSON 改为紧凑排版，旧测试要求与格式化 canonical 字节完全一致；家族文件改查所有字段语义和数组顺序对等，基线 items 文件仍保留 byte golden。 | 通过（退出码 0） |
| 39 | `tests/world_map/runtime/run_battle_height_skill_presentation_regression.cs` | **生产缺陷**：子棋盘先退出并释放 controller，父 viewport 随后的 MouseExited 仍通过订阅启动 hover/HUD 工作；断言已 PASS，退出异常仍被严格 runner 判失败。两个 hover 输入边界检查在树中、未待删且 controller 存活，新增真实拆卸信号回归。 | 通过（退出码 0） |
| 40 | `tests/battle_runtime/runtime/run_ancient_emperor_coordinated_attacks_regression.cs` | **夹具**：正式初始化后命中 resolver 未固定，协同攻击的伤害断言受随机命中影响；初始化后配置确定性 resolver，继续验证同距按 ID 选择友军。 | 通过（退出码 0） |
| 41 | `tests/battle_runtime/runtime/run_encounter_roster_builder_typed_boundary_regression.cs` | **契约**：装备技能使用次数归属已统一为 usage owner stable key，旧测试仍拼 effective instance key；通过正式 `ResolveOwner(...).StableKey` 检查 charge，保留敌方 battle-only 来源与消费验证。 | 通过（退出码 0） |
| 42 | `tests/battle_runtime/runtime/run_highland_eagle_mark_regression.cs` | **生产缺陷及夹具**：保留原到期策略仍可重标活猎物；canonical writer 对该策略拒绝替换活标记。观察遮挡夹具改用真实高度阻挡而非仅改 passable，并核对本人不可见、队友仍可见。 | 通过（退出码 0） |
| 43 | `tests/battle_runtime/runtime/run_tremor_weapon_ability_regression.cs` | **夹具**：施法者基础生命过低，在自身范围伤害后死亡，后续目标不再结算；给案例合法的 100 HP 基础/当前值并先断言施法者存活，保留目标豁免与 thunder 伤害检查。 | 通过（退出码 0） |
| 44 | `tests/equipment/run_party_equipment_regression.cs` | **契约**：正式金属武器已增加 `metal` 标签；在青铜剑、民兵斧、守卫锤的完整标签序列中补齐该标签。 | 通过（退出码 0） |
| 45 | `tests/progression/schema/run_trait_save_tag_bonus_schema_regression.cs` | **契约**：正式合同允许负数 additive penalty，零值提示已变为 non-zero；更新零值/错误堆叠诊断，并新增合法负数投射检查。 | 通过（退出码 0） |
| 46 | `tests/world_map/runtime/run_battle_movement_presentation_regression.cs` | **夹具**：绕路演示只设当前 10 移动力，正式刷新截为默认容量导致目标不可达；显式给 10 点容量并在刷新后验证容量和当前预算。 | 通过（退出码 0） |
| 47 | `tests/runtime/validation/run_item_validator_diagnostic_golden_regression.cs` | **契约**：新增 weapon material 校验规则，golden 只有 31 例而清单为 32；增加未知材质 `mithril` 的单规则案例和字段路径，恢复一规则一案例。 | 通过（退出码 0） |
| 48 | `tests/runtime/validation/run_skill_definition_projector_parity_regression.cs` | **契约**：不可变技能定义增加 `MasteryUnitScale`，30 组完整 golden 未声明该字段；逐组补当前默认值 1，保留完整定义精确比较。 | 通过（退出码 0） |
| 49 | `tests/battle_runtime/presentation/run_battle_hud_typed_projection_regression.cs` | **契约**：HUD 新增伏击状态、hover 新增治疗/复起字段，旧固定键序过期；更新键序并补类型、值、恢复 TU 及重复 lease 隔离检查。 | 通过（退出码 0） |
| 50 | `tests/battle_runtime/runtime/run_highland_eagle_opening_regression.cs` | **夹具**：高地直写 `current_height` 未更新 grid 缓存，开场伤害未识别高地；统一通过 grid setter 设置相对/绝对高度，保留每档完整候选伤害检查。 | 通过（退出码 0） |
| 51 | `tests/battle_runtime/runtime/run_storm_walker_set_regression.cs` | **夹具**：伪造武器投影不对应正式装备，初始化后技能“需要有效武器”门禁正确拒绝；在队伍与战斗装备视图装同一真实青铜剑实例并刷新投影，保留三段、共享放电及日用写回检查。 | 通过（退出码 0） |
| 52 | `tests/battle_runtime/skills/run_archer_backstep_shot_regression.cs` | **夹具**：预设 3 点移动力缺容量，reconcile 截为 2，被误认为后撤消耗；补 3 点容量，继续验证缩短后撤不扣移动力。 | 通过（退出码 0） |
| 53 | `tests/runtime/validation/run_enemy_content_registry_typed_regression.cs` | **契约**：brain/template/roster 内容已增至 12/41/7，旧测试固定 9/40/6；改查严格导入无诊断、ID 非空且唯一、与正式 snapshot 集合完全相等。 | 通过（退出码 0） |
| 54 | `tests/battle_runtime/runtime/run_battle_barrier_move_cost_regression.cs` | **夹具**：预设移动点缺容量，普通路径先被资源门禁拒绝，零移动事实又引发测试索引越界；补容量并先断言合法可付路径，列表访问加防护，保留已走路径和付费断言。 | 通过（退出码 0） |
| 55 | `tests/battle_runtime/runtime/run_battle_map_panel_schema_regression.cs` | **契约/夹具**：技能区已改为每页 20 项，旧测试期待 36 项滚动并直接取索引 35；使用真实下一页输入检查 20/16 项、分页按钮和原技能索引，继续核对输入不穿透棋盘。 | 通过（退出码 0） |
| 56 | `tests/battle_runtime/runtime/run_prismatic_sphere_regression.cs` | **生产缺陷**：屏障清空 canonical 目标后，装备/远程补充伤害投影再次生成范围；中间及最终投影尊重实际目标和随机链候选集合，恢复预览与红/黄层正式阻挡一致。另把召唤夹具写入当前 typed owner。 | 通过（退出码 0） |
| 57 | `tests/runtime/validation/run_skill_generation_stage3_admission_regression.cs` | **契约**：正式 force needle 已显式声明 projectile spell 投送，旧 admission 只允许加图标；保留接受候选的原 hash，逐例声明这一生产新增字段并校验投射，其他字段仍完整相等。 | 通过（退出码 0） |
| 58 | `tests/battle_runtime/ai/run_battle_ai_score_input_metrics_regression.cs` | **生产缺陷**：普通攻击预估以默认空技能 ID 查询字典，抛空键异常；复用技能查询的空 ID 语义，保留预估伤害和真实 HP 不变验证。 | 通过（退出码 0） |
| 59 | `tests/runtime/facade/run_game_runtime_snapshot_builder_regression.cs` | **契约**：潜修服务事实增加 `track`，旧测试要求所有服务都恰为五字段；按服务类型保持精确字段顺序，并按 action ID 核对 meditation/cultivation。 | 通过（退出码 0） |
| 60 | `tests/world_map/runtime/run_ten_skill_presentation_regression.cs` | **运行调度**：首轮 180 秒超时；复验时串行调度该重型 runner，保留 160 分支与原时限，定向约 155 秒正常退出。 | 通过（退出码 0） |
| 61 | `tests/battle_runtime/runtime/run_battle_change_equipment_requirement_regression.cs` | **生产缺陷**：detached 换装预览缺 battle-local 背包，需求满足后仍找不到装备实例；复制背包及实例，补重复预览、耐久和列表隔离验证。 | 通过（退出码 0） |
| 62 | `tests/battle_runtime/runtime/run_silvermoon_items_regression.cs` | **生产缺陷**：地面装备技能按单位效果误判为空，月光场付费后未生成，照明、防御和强化箭分支连锁失败；按完整有效效果集分类并执行正式地面技能。 | 通过（退出码 0） |
| 63 | `tests/runtime/validation/run_equipment_ability_json_content_regression.cs` | **契约**：新增 `prepare_targeted_movement` 后 action 为 31、schema payload 为 34，旧测试固定 30/33；以 catalog/schema/handler 完整种类集合闭合替代数量常量，并显式检查新动作 DTO/import/handler/schema 类型一致。 | 通过（退出码 0） |
| 64 | `tests/battle_runtime/runtime/run_silvermoon_ranged_lifecycle_regression.cs` | **生产缺陷**：月光场因地面装备技能空效果误判未落地，散射一直使用普通档；同地面有效效果分类修复恢复人工月光与强化散射，保留锚点及次目标独立骰伤检查。 | 通过（退出码 0） |
| 65 | `tests/text_runtime/headless/run_promotion_auto_prompt_regression.cs` | **夹具**：固定熟练度奖励未考虑真实人类双倍奖励，所谓里程碑前已经触发晋升窗口；按正式定义建立差一单位的 typed ledger，经公开 battle gateway 跨线，并核对回执与实际储存增量，未改成长数值。 | 通过（退出码 0） |

覆盖检查：65 行、65 个唯一 runner，路径集合与首轮失败元数据完全相等。重型超时行只记录已观察到的超时与串行完成事实，不把并发资源压力推断写成已证明的游戏根因。

## 最终重型回归

| Runner | 秒数 | 结果 |
| --- | ---: | --- |
| `tests/world_map/runtime/run_directional_ten_presentation_regression.cs` | 143.15 | 退出码 0 |
| `tests/runtime/lifecycle/run_application_lifecycle_soak_regression.cs` | 117.86 | 退出码 0 |
| `tests/battle_runtime/presentation/run_battle_animation_preview_regression.cs` | 111.55 | 退出码 0 |
| `tests/world_map/runtime/run_elemental_ten_presentation_regression.cs` | 148.06 | 退出码 0 |
| `tests/world_map/runtime/run_ten_skill_presentation_regression.cs` | 155.81 | 退出码 0 |

## 执行与交付说明

构建命令：`dotnet build magic.csproj`。每个隔离副本通过正式 `python tests/run_regression_suite.py --pattern <完整 runner 路径> --fail-on-output-error --lifecycle-correctness --log-file <外部日志>` 执行；清单取自主工作区正式 runner 的 `--list`。16 个普通测试副本拥有独立输出和用户目录，5 项重型测试在普通组结束后串行执行。

Python 工具验证：`python -m unittest discover -s tests/tooling`，91 项，退出码 0。CLI artifacts 定向到外部临时目录。架构分析器验证：`dotnet run --project tools/architecture/Magic.ArchitectureAnalyzers.Tests/Magic.ArchitectureAnalyzers.Tests.csproj`，9 项，退出码 0。

保留既有共享工作区改动，未暂存、未提交。

临时副本递归清理被自动审批拦截；工具只返回 `blocked by policy`，未提供更具体原因，删除未执行。以下均为本任务创建的目录，当前仍保留：

- `E:/magic-test-399c2995`：早期诊断副本和工具输出。
- `C:/magic-test-399c2995`：最终测试副本与独立用户目录。
- `C:/Users/lu/AppData/Local/Temp/full-20261112-399c2995`：调度脚本。
- `C:/Users/lu/AppData/Local/Temp/magic-animation/full-20261112-399c2995`：测试日志和元数据。
