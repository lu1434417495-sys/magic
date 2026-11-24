# 七职业 6–20 阶补全方案

2026-11-14。已授权实施；本页记录选择依据，当前落地状态以 `docs/design/progression/profession_ranks_1_20.md` 与正式内容为准。

## 当前阻断与不变量

七职业原先 `max_rank=5`。每次成长必须消费一个达到 `non_core_max_level` 基础门槛、历史未用过的技能 ID；20 阶要求 20 个不同触发，不增加人物 EXP，也不伪造历史。核心总容量是人物等级，本职业核心容量是职业 rank，提交时允许新触发占用即将获得的一槽，因此单职业连续 20 次成长在容量上可达。

按当前 strict JSON 模板展开，排除装备、职业/身份授予、武器训练和修炼技能，原有技能书成长池为战士 `melee` 438、弓手 33、法师 150；其中战士 433 个没有学习前置，弓手与法师上述池均没有学习前置。狂战士与圣武士为 0，牧师仅 `priest_aid`，盗贼仅 `warrior_shadow_stitch` 与 `warrior_shadow_strike`。因此单改 max_rank 不能交付七职业 20 阶。缺省 learn_source 的实际值是 `book`，由 `SkillBookItemFactory` 生成书，而非忽略技能来源的手动学习入口。

最小修复是在既有语义吻合的技能上补充职业标签，保证四个缺池职业各有至少 20 个合法的独立触发技能；保留原技能 ID、效果、成长预算和熟练度曲线。不能把装备授予动作或武器训练算作成长触发。职业标签允许一项技能属于多种战术职业，但同一个人物仍只能消费该 ID 一次，不能通过跨职业重复触发绕过成长。

## 条件阶梯

1–5 阶的现有条件和授予保持不变。6–20 阶要求本职业标签的 `core_qualified` 数量等于目标 rank；战士继续使用 `melee`。来源均为 `unmerged_only`，选择角色均为 `assigned_core`。

| 目标阶 | 合格核心数 | 其中实际满级核心数 | 训练目标 |
| --- | --- | --- | --- |
| 6–7 | 等于目标阶 | 0 | 建立六至七项独立技巧 |
| 8–11 | 等于目标阶 | 2 | 确认两项当前满级技巧 |
| 12–15 | 等于目标阶 | 4 | 中段技能组合 |
| 16–19 | 等于目标阶 | 6 | 多角色应对与深练 |
| 20 | 20 | 8 | 完整职业与八项精通 |

`core_max` 沿用提交前当前可练上限：旧已晋升技能的 3/5 不算满级；新触发的 3/3 可以贡献一项，提交后解锁至 3/5 时不保证继续满级。因此四阶段最少分别需要 1/3/5/7 项旧核心满级。原生 3 级封顶技巧也可贡献，不强制每项技能都有扩展等级窗口。夹具调用正式规则统计已满级项，仅对缺口选择额外训练成本最低的旧核心，不人为多练一项。

每阶保留原有 HP 双骰、BAB、触发技能一次性属性成长。职业自动授予仅能引用 learn_source=profession；不改旧 Book 来源、不放松校验，也不制造技能别名副本，因此6–20阶不新增自动技能授予，技能能力通过正价书籍与正常培养获取。原有1阶弓手/战士被动保留。套装只通过任务与打怪获取，不作为职业晋升奖励。

## 验证与边界

回归必须从零历史开始，通过正式学习、熟练度授予、候选求解与 `PreparePromotion` 连续提交七职业 1–20 阶；检查未满足新触发/满级要求的拒绝、20 阶封顶、历史连续、核心容量、授予引用和存档往返。用于受控比较的夹具保留真实人类身份，通过 `CharacterHealthGrowthRules` 解析生命骰，复制同一已晋升状态作装备前后对照。

加速熟练度授予只验证规则可达，不证明技能书获取耗时、战斗数量或自然游玩节奏。每级曲线与累计门槛从 `SkillDefinition.GetMasteryRequiredForLevel` 读取；book 定义及已有训练/战斗/评级/任务奖励来源需分别核对。完整战斗平衡和自然游玩接受度不能由晋升回归替代。

## 复用技能清单

以下只补职业标签，原有技能内容与资源身份保持；已有标签行也列出作为完整可达池。

| 职业 | 技能 ID | family 文件 | 名称 |
| --- | --- | --- | --- |
| `berserker` | `warrior_berserk` | `warrior_02.json` | 狂暴 |
| `berserker` | `warrior_beast_roar` | `warrior_01.json` | 猛兽怒吼 |
| `berserker` | `warrior_mountain_roar` | `warrior_08.json` | 坠山威吓 |
| `berserker` | `warrior_bone_crush` | `warrior_02.json` | 碎骨震击 |
| `berserker` | `warrior_armor_crush` | `warrior_01.json` | 破甲锤击 |
| `berserker` | `warrior_armor_break_hammer` | `warrior_01.json` | 破甲锤击 |
| `berserker` | `warrior_blood_oath_mark` | `warrior_02.json` | 血纹誓杀 |
| `berserker` | `warrior_blood_rain_chain` | `warrior_02.json` | 血雨连环 |
| `berserker` | `warrior_frenzy_claw_dance` | `warrior_06.json` | 狂爪旋舞 |
| `berserker` | `warrior_frenzy_mode` | `warrior_06.json` | 狂暴 |
| `berserker` | `warrior_rip_and_tear` | `warrior_11.json` | 撕裂斩 |
| `berserker` | `warrior_rip_slash` | `warrior_11.json` | 撕裂斩 |
| `berserker` | `warrior_execution_cleave` | `warrior_05.json` | 断头斩 |
| `berserker` | `warrior_overhead_chop` | `warrior_09.json` | 重剑斩 |
| `berserker` | `warrior_heavy_strike` | `warrior_07.json` | 重击 |
| `berserker` | `warrior_earthquake` | `warrior_05.json` | 震地 |
| `berserker` | `warrior_ground_roar_combo` | `warrior_06.json` | 地鸣连击 |
| `berserker` | `warrior_skull_reverb_shock` | `warrior_12.json` | 震颅余波 |
| `berserker` | `warrior_twin_claw_rip` | `warrior_15.json` | 双爪开膛 |
| `berserker` | `warrior_spin_slash` | `warrior_13.json` | 旋斩 |
| `paladin` | `warrior_guard` | `warrior_06.json` | 格挡 |
| `paladin` | `warrior_iron_will` | `warrior_08.json` | 坚定意志 |
| `paladin` | `warrior_holy_oath_strike` | `warrior_07.json` | 圣誓打击 |
| `paladin` | `warrior_holy_shield_impact` | `warrior_07.json` | 圣盾冲击 |
| `paladin` | `warrior_guardian_judgment` | `warrior_06.json` | 守护审判 |
| `paladin` | `warrior_iron_wall_oath` | `warrior_07.json` | 铁壁誓言 |
| `paladin` | `warrior_oath_body_guard` | `warrior_08.json` | 誓魂护体 |
| `paladin` | `warrior_oath_domain` | `warrior_09.json` | 誓魂领域 |
| `paladin` | `warrior_purify_roar` | `warrior_09.json` | 净化怒吼 |
| `paladin` | `warrior_courage_resonance` | `warrior_03.json` | 勇气共鸣 |
| `paladin` | `warrior_guard_rotation` | `warrior_06.json` | 守备轮换 |
| `paladin` | `warrior_shelter_light` | `warrior_11.json` | 庇护余辉 |
| `paladin` | `warrior_shelter_afterglow` | `warrior_11.json` | 庇护余辉 |
| `paladin` | `warrior_shield_bash` | `warrior_12.json` | 盾击 |
| `paladin` | `warrior_shield_wall` | `warrior_12.json` | 护盾墙 |
| `paladin` | `warrior_shield_wall_aoe` | `warrior_12.json` | 护盾墙 |
| `paladin` | `warrior_shield_dash_save` | `warrior_12.json` | 环盾移防 |
| `paladin` | `warrior_hold_line_order` | `warrior_07.json` | 守线命令 |
| `paladin` | `warrior_rearguard_iron_law` | `warrior_10.json` | 后卫铁律 |
| `paladin` | `warrior_unbreakable_fortress` | `warrior_15.json` | 不灭堡垒 |
| `rogue` | `warrior_shadow_stitch` | `warrior_11.json` | 影缝 |
| `rogue` | `warrior_shadow_strike` | `warrior_11.json` | 影袭 |
| `rogue` | `warrior_backstep` | `warrior_01.json` | 后撤步 |
| `rogue` | `warrior_backstep_v2` | `warrior_01.json` | 后撤步 |
| `rogue` | `warrior_expose_weakness` | `warrior_05.json` | 破绽读取 |
| `rogue` | `warrior_flaw_read` | `warrior_05.json` | 破绽读取 |
| `rogue` | `warrior_shadow_rope_step` | `warrior_11.json` | 影绳牵步 |
| `rogue` | `warrior_shadow_sever` | `warrior_11.json` | 断影斩 |
| `rogue` | `warrior_short_blade_stitch` | `warrior_12.json` | 短刃缝针 |
| `rogue` | `warrior_short_hop_tendon_cut` | `warrior_12.json` | 短跳割筋 |
| `rogue` | `warrior_short_jump_tendon` | `warrior_12.json` | 短跳割筋 |
| `rogue` | `warrior_slide_step` | `warrior_12.json` | 滑步 |
| `rogue` | `warrior_light_retreat_cut` | `warrior_08.json` | 折光退切 |
| `rogue` | `warrior_refract_light_retreat` | `warrior_10.json` | 折光退切 |
| `rogue` | `warrior_mirror_stab` | `warrior_08.json` | 明镜刺 |
| `rogue` | `warrior_hamstring` | `warrior_06.json` | 断筋斩 |
| `rogue` | `warrior_throat_slit` | `warrior_14.json` | 裂喉打击 |
| `rogue` | `warrior_throat_seal_step` | `warrior_14.json` | 封喉定步 |
| `rogue` | `warrior_twin_shadow_shift` | `warrior_15.json` | 双影错身 |
| `rogue` | `warrior_thin_blade_strip_armor` | `warrior_14.json` | 薄刃拆甲 |
| `priest` | `priest_aid` | `misc_02.json` | 援助术 |
| `priest` | `mage_magic_shield` | `mage_03.json` | 魔力护盾 |
| `priest` | `mage_spellward` | `mage_06.json` | 法术结界 |
| `priest` | `mage_dispel_magic` | `mage_02.json` | 解除魔法 |
| `priest` | `mage_continual_light` | `mage_02.json` | 恒光术 |
| `priest` | `mage_prismatic_blue_ward` | `mage_04.json` | 虹光·湛蓝屏障 |
| `priest` | `mage_prismatic_green_ward` | `mage_04.json` | 虹光·翠绿屏障 |
| `priest` | `mage_prismatic_indigo_ward` | `mage_05.json` | 虹光·靛青屏障 |
| `priest` | `mage_prismatic_orange_ward` | `mage_05.json` | 虹光·橙耀屏障 |
| `priest` | `mage_prismatic_red_ward` | `mage_05.json` | 虹光·赤红屏障 |
| `priest` | `mage_prismatic_violet_ward` | `mage_05.json` | 虹光·紫晶屏障 |
| `priest` | `mage_prismatic_yellow_ward` | `mage_05.json` | 虹光·金黄屏障 |
| `priest` | `warrior_courage_resonance` | `warrior_03.json` | 勇气共鸣 |
| `priest` | `warrior_guard_rotation` | `warrior_06.json` | 守备轮换 |
| `priest` | `warrior_holy_oath_strike` | `warrior_07.json` | 圣誓打击 |
| `priest` | `warrior_oath_domain` | `warrior_09.json` | 誓魂领域 |
| `priest` | `warrior_purify_roar` | `warrior_09.json` | 净化怒吼 |
| `priest` | `warrior_shelter_afterglow` | `warrior_11.json` | 庇护余辉 |
| `priest` | `warrior_shelter_light` | `warrior_11.json` | 庇护余辉 |
| `priest` | `warrior_war_banner` | `warrior_15.json` | 战旗 |

## 低中阶选择补充

保留高阶技能作为自选方向，追加以下既有低中阶技能标签，避免20次成长强制学习终极技能。均有正式效果及Book来源，不调整技能数值。

| 职业 | 技能 ID | family 文件 | 名称 |
| --- | --- | --- | --- |
| `berserker` | `warrior_heavy_blow` | `warrior_07.json` | 重压斩 |
| `berserker` | `warrior_double_strike` | `warrior_03.json` | 双重打击 |
| `berserker` | `warrior_sweeping_slash` | `warrior_14.json` | 横扫 |
| `berserker` | `warrior_battle_recovery_v2` | `warrior_01.json` | 战斗回复 |
| `paladin` | `warrior_shield_push_ally` | `warrior_12.json` | 盾背推送 |
| `paladin` | `warrior_rescue_dodge` | `warrior_10.json` | 救援侧身 |
| `paladin` | `warrior_taunt` | `warrior_14.json` | 挑衅 |
| `paladin` | `warrior_formation_eye` | `warrior_06.json` | 阵眼加固 |
| `paladin` | `warrior_war_cry_v2` | `warrior_15.json` | 战吼 |
| `paladin` | `warrior_tactical_command` | `warrior_14.json` | 战术指令 |
| `priest` | `warrior_formation_eye` | `warrior_06.json` | 阵眼加固 |
| `priest` | `warrior_hold_line_order` | `warrior_07.json` | 守线命令 |
| `priest` | `warrior_shield_wall` | `warrior_12.json` | 护盾墙 |
| `priest` | `warrior_war_cry_v2` | `warrior_15.json` | 战吼 |
| `priest` | `warrior_tactical_command` | `warrior_14.json` | 战术指令 |
