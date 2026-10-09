# 战斗动画模板制作

`bone_chill`、`life_drain`、`phantom_cage`、`seal_of_binding`、`soul_cage`、`time_dilate` 分别使用独立单体播放器、效果和材质；`arcane_turret`、`crystal_sentinel`、`ember_wisp`、`frost_sprite` 分别使用独立地格播放器、效果和材质。前六项消费单次单位攻击事实，后四项消费单格/十字的冻结地格事实；均无图集，音效槽为 charge / flight / impact / blocked / fizzle。形态、实际机制和制作边界见[十项咒术与灵体现形技能](../../design/battle/skills/spectral_ten_normalization.md)。

`hex_of_frailty`、`ice_lance`、`mana_burst`、`memory_spike`、`mirror_shard`、`phantasmal_blade`、`shadow_bolt`、`shatter_lance`、`spark_javelin`、`spellbreaker` 分别使用独立播放器、效果节点和 shader，分别编排咒结、晶枪、压缩奥能、心灵针、旋镜、幻刃、暗蚀彗星、旋进碎晶、急投电矛和裂咒刃。它们消费立即单敌人攻击检定的 `BattleUnitSpellPresentation`，不引入弹射或驱散等额外机制；无图集，音效槽为 charge / flight / impact / blocked / fizzle。规则、状态与成长见[十项单体法术规范与动作差异](../../design/battle/skills/distinct_spell_ten_normalization.md)。

`ashen_mark`、`black_flame`、`boulder_throw`、`cinder_bolt`、`conductive_mark`、`cryo_lock`、`earthen_grasp`、`ether_pull`、`fear_whisper`、`glacial_prison` 各绑定独立播放器、效果节点、材质和动作节奏。资格为立即单敌人魔法投射、每级一个攻击伤害及可选状态；使用冻结的 `BattleUnitSpellPresentation`，不接受范围、连锁、位移或武器效果。无图集，音效槽为 charge / flight / impact / blocked / fizzle；详情见[十项单体法术](../../design/battle/skills/unit_spell_ten_normalization.md)。

`inferno_pillar`、`mud_wave`、`phoenix_arc`、`plasma_beam`、`stone_spike`、`thunder_lance`、`void_spike`、`ember_mine`、`runic_trap`、`mana_leech` 各自绑定独立播放器、效果节点和材质。前七项为立即 target 原点的 line / cone，后三项允许单格及等级覆盖后的 cross；每级一个直接伤害与可选状态。无图集，音效槽 charge / flight / impact / blocked / fizzle。三项局部爆发不会留下待触发陷阱或召唤物，详见[十项元素与符印技能](../../design/battle/skills/elemental_ten_normalization.md)。

`cold_snap`、`dispel_wave`、`permafrost_field`、`arcane_aegis`、`mana_font`、`mass_hypnosis`、`null_zone`、`sleep_dust`、`spell_totem`、`spellward` 各有独立材质和同名预设，复用 `BattleOrganicBurstPresentationPlayer`。前三项消费直接伤害及可选状态，后七项消费纯状态结果；均为立即单地格、target 原点、radius 范围。纯状态生效显示实际状态，不触发伤害反冲或震屏。接线、材质语义和制作边界见[支援与控制技能动画](../../design/ui/support_control_animations.md)，当前规则见[技能规范化](../../design/battle/skills/support_control_normalization.md)。

`apocalypse_word`、`hallucinatory_field`、`living_meteor`、`quicksand`、`silence_orb`、`skybreaker`、`starfall_gate`、`static_field`、`storm_nexus`、`wither_field` 各有独立程序材质和同名预设。十项使用 `BattleOrganicBurstPresentationPlayer` 共用已冻结的范围、高度、屏障、接触和最终状态，独立 shader 决定轮廓、流向、粒子、明暗与地面反光。资格为立即单地格、target 原点、radius、每级一个直接伤害和可选状态；图集为空，音效槽 charge / flight / impact / blocked / fizzle。每次只有一个接触，不产生持续地形或装饰粒子伤害。`BattleOrganicBurstEffect` 使用可定位的阶段 uniform，不使用全局 `TIME`；完成或取消先解除节点的材质借用，再释放局部材质租约。数值与成长见[十技能规范化](../../design/battle/skills/ten_skill_normalization.md)。

`ball_lightning`、`whiteout`、`glitter_dust` 分别用于球形闪电、暴雪迷界、炫尘术。三者要求立即释放、一个地面坐标、target 原点、radius 范围、每级一个直接伤害与可选状态；无图集，音效槽为 charge / flight / impact / blocked / fizzle。程序材质与微粒绘制电浆、背光风雪和棱彩粉尘，按冻结合法格、高度与深度呈现；结果统一在一次接触展示，不生成持续地形。规范与验证读集见 [三技能规范化](../../design/battle/skills/ball_whiteout_glitter_normalization.md)。

`arcane_cataclysm`、`grave_mist`、`tempest_ring` 分别用于奥能崩解、墓雾与风暴环。三者要求立即释放、一个地面坐标、target 原点、radius 范围、每级一个直接伤害及可选状态；图集为空，音效槽为 charge / flight / impact / blocked / fizzle。独立 shader 分别提供紫金能量、青绿幽雾与蓝紫等离子明暗层，按冻结合法格、高度及屏障裁剪绘制。风暴环内容射程为 0，制作入口也固定自身原点。三者均为一次接触，不产生持续地形。机制与成长见[三技能规范化](../../design/battle/skills/arcane_grave_tempest_normalization.md)，具体素材与时序见各表现文档。

`obsidian_shards`、`rime_burst`、`sandstorm` 分别用于黑曜石碎群、冻雾爆与沙暴术。三者要求立即释放、单地面锚点、target 原点、radius 范围和每级一个直接伤害，复用冻结的地面命中事实；后两者允许一个 `none` / `movement_cost` 地形段。碎刃、凝霜冷雾和沙尘按有效格高度与地图深度绘制。黑曜石按真实 `BonusConditionMet` 显示破甲联动；霜地和沙尘在接触时交给棋盘拥有的持续场控制器，伤害格与场地格分别读取正式裁剪。三者不再附加 marked / slow。图集为空，音效槽为 charge / flight / impact / blocked / fizzle；模板和预设同名。详见[持续控制场](../../design/battle/ground_trio_control_fields.md)、[黑曜石碎群](../../design/ui/obsidian_shards_presentation.md)、[冻雾爆](../../design/ui/rime_burst_presentation.md)、[沙暴术](../../design/ui/sandstorm_presentation.md)。

`crystal_pike`、`gravity_sink`、`storm_call` 分别用于晶簇突刺、重压塌陷与唤雷术。三者使用既有地面命中事实，要求立即释放、单地面锚点、target 原点、radius 范围、每级一个直接伤害效果及可选状态；程序绘制，图集为空，音效槽为 charge / flight / impact / blocked / fizzle。水晶、重力压缩和雷光只覆盖冻结的有效格，单次接触统一展示真实生命、护盾和状态结果。命名预设与模板同名；详见[晶簇突刺](../../design/ui/crystal_pike_presentation.md)、[重压塌陷](../../design/ui/gravity_sink_presentation.md)、[唤雷术](../../design/ui/storm_call_presentation.md)。

`meteor_fall` 与 `hail_storm` 消费既有地面命中事实，分别用于焰星坠与冰雹阵。两者均要求立即释放、单地面锚点、target 原点、radius 范围、每级一个直接伤害效果及可选状态；图集为空，音效槽为 charge / flight / impact / blocked / fizzle。装饰弹体不增加伤害次数，实际有效格、伤害和状态只来自冻结事实。详见[焰星坠](../../design/ui/comet_drop_presentation.md)与[冰雹阵](../../design/ui/hail_storm_presentation.md)。

`far_horizon` 为天际远射的 `ranged_shot` 预设：长蓄势、金色重箭和较快的远距离飞行。模板同时接受当前武器投射的固定伤害单击，保留原本攻击检定与固定伤害；不接受无攻击检定的直接效果或豁免伤害。详见[天际远射](../../design/ui/far_horizon_presentation.md)。

`aura_repeat_attack` 用于圣剑连斩：立即单目标武器连击，复用真实逐段结果，增加随人物起手、持续、接触脉冲和收势消散的斗气层。图集为空，音效槽 charge / flight / impact / blocked / fizzle，命名预设 `saint_blade_combo`。详见[圣剑连斩动画](../../design/ui/saint_blade_combo_presentation.md)。

`sequential_lance` 用于力场矛：一支长矛沿实际逐段结果连续飞行，命中才续行，落空或遇阻消散。无图集，音效槽 charge / flight / impact / blocked / fizzle；预设 `force_lance`。要求 `sequential_line_hit_profile` 与魔法直接伤害，不能用普通多枚飞弹模板代替。详见[力场矛动画](../../design/ui/force_lance_presentation.md)。

`arrow_rain` 用于 `archer_arrow_rain`：即时单地面锚点、`radius: 1` 与真实武器攻击结果。无图集，音效槽 charge / flight / impact / blocked / fizzle，命名预设 `arrow_rain`。低级变体以一个 2×2 四格角落分布释放，6 级起为完整 3×3 九格；实际落区、已结算的攻击结果与屏障接触来自冻结的 GroundImpact 事实；压制地带仍由地形运行时维护。残箭仅为短暂表现，不代表地形效果的剩余 TU。详见[箭雨表现](../../design/ui/arrow_rain_presentation.md)。

`flame_cone` 用于焚掌喷流：即时单地面锚点、target / target-vector / cone，一个直接伤害与可选状态效果。命名预设 `burning_hands`，使用 4 列 × 5 行火焰图集，音效槽为 charge / flight / impact / blocked / fizzle。实际有效格决定火源与扇面，火焰从合法格升腾；单次接触投影伤害和燃烧，法师使用独立双掌动作。详见[焚掌喷流动画](../../design/ui/burning_hands_presentation.md)。

`frost_cone` 用于寒冰锥：立即释放、单个地面锚点、target / target-vector / narrow_cone、一个直接伤害及可选状态效果。图集为空，音效槽为 charge / flight / impact / blocked / fizzle。按冻结有效格绘制近宽远窄的寒流，单次接触投影伤害及真实减速。详见[寒冰锥动画](../../design/ui/cone_of_cold_presentation.md)。

`radial_wave` 用于女妖哀嚎：自身单坐标、range 0、radius、即时直接伤害；必填命名预设及透明 apparition 纹理，音效槽 charge / flight / impact / blocked / fizzle。三圈只消费一次 ground-impact 接触，按冻结有效格裁剪，悬浮体的完整下摆位于施法者血条之上。详见[女妖哀嚎](../../design/battle/skills/mage_banshee_wail.md)。

`directional_beam` 用于苍龙贯日：施术者起点的一格宽直线、四向攻击动作、逐目标接触及屏障消散。配置 `ground_presentation_style: directional_beam`、显式 `animation_profile_id`；模板要求立即单锚点、caster / target-vector / line，每级一个直接伤害效果。`atlas` 为空，音效槽为 charge / flight / impact / blocked / fizzle。详见 [苍龙贯日表现](../../design/ui/azure_dragon_presentation.md)。

`energy_slash` 模板已用于斗气斩 `warrior_aura_slash`：四向挥剑、刃口聚气和单目标月牙斩波。在预览工具中选择“斗气斩”即可调整；正式射程仍服从原技能的装备武器策略。详见 [斗气斩表现](../../design/ui/aura_slash_presentation.md)。

`ordered_projectiles` 模板已用于奥术飞弹，支持保留重复目标的有序飞弹、逐发接触、屏障与消散；在预览工具中选择“奥术飞弹”，可编辑 1–6 枚飞弹。配置与事实边界见 [奥术飞弹表现](../../design/ui/arcane_missile_presentation.md)。

`orbit` 模板用于轨道法珠的召唤与独立反击，图集为空，音效槽与单发远程模板相同。根字段 `orbit_status_profiles` 显式映射状态 ID 到环绕预设，例如 `"arcane_orbit_ready": "arcane_orbit"`；该映射只由显示层读取。关联技能需具备对应 `ranged_weapon_reaction_profile`，并引用同一个动画预设。详见 [轨道法珠表现](../../design/ui/arcane_orbit_presentation.md)。

本文介绍 `projectile_burst`（投射物 → 落点爆发）、`chain`（多目标逐跳）和 `ranged_shot`（单发远程武器）模板。火球、连锁雷电、灼热法珠、精准射击、钉射与破甲箭使用这些模板；同类动画通过命名预设复用播放器。

## 在预览工具中制作

```powershell
godot --path . --windowed --resolution 1600x900 scenes/dev_tools/battle_animation_preview.tscn
```

1. 选择火球、连锁雷电或精准射击动作，再选择对应的动画预设。
2. 在“新预设名称”中输入小写蛇形名称，点击“复制为新预设”。副本保留模板与素材槽，编辑副本不修改原预设。
3. 调整聚集、飞行、收势、停顿、尺寸、颜色、震动和音量。图集与各音效槽接受已登记的 `asset_id`；点击“应用参数并重播”检查结果。
4. 通过方向、距离、高差和结果样例检查效果；暂停、逐帧和时间定位复用正式播放器。
5. 点击“保存参数”，写入 `data/configs/json/presentation/battle_animations.json`。临时试验可另存到 `user://` 路径。正式游戏在下一次进程启动时读取保存的预设。

预览仍然使用制作样例。选择 `searing_orb` 是选择它的视觉预设，工具中的五格十字样例不代表该技能的正式范围；正式范围和结果以战斗运行时事实为准。

## 配置结构

`fireball` 与 `chain_lightning` 是各模板的默认预设；其他命名预设位于 `variants`。每个预设完整声明模板、素材与参数，不通过隐式继承补字段。例如：

```json
"searing_orb": {
  "template": "projectile_burst",
  "assets": {
    "atlas": "battle.animation.fireball_atlas",
    "sounds": {
      "charge": "battle.animation.fireball_charge",
      "flight": "battle.animation.fireball_flight",
      "burst": "battle.animation.fireball_burst",
      "fizzle": "battle.animation.fireball_fizzle"
    }
  },
  "charge_seconds": 0.18,
  "flight_time_scale": 0.85,
  "recovery_seconds": 0.7,
  "impact_hold_seconds": 0.05,
  "effect_scale": 0.68,
  "shake_scale": 0.6,
  "volume_db": -3,
  "tint": "#ffc788"
}
```

投射爆发模板的图集采用 **4 列 × 5 行**：0–7 帧为弹体，8–14 帧为燃烧，15–19 帧为冷却烟雾。替换图集须遵循该排列；光晕、拖尾、地面投影、火花与范围覆盖仍由现有模板绘制。

链式模板使用程序绘制，`atlas` 必须为空字符串；音效槽为 `charge`、`arc`、`impact`、`blocked`、`tail`、`fizzle`。它可以替换音效、调整色彩、尺寸和节奏，不接受投射爆发图集。

新素材先登记在 `data/configs/engine_assets/engine_asset_catalog.tres` 的贴图或音频索引中。预设引用登记的资源 ID，不填写磁盘路径。缺失资源、类型错误、缺少音效槽、未知模板和越界参数会被拒绝。

## 接入已有技能

地面投射爆发动作在生产技能的 `combat_profile` 中声明：

```json
"ground_presentation_style": "fireball",
"animation_profile_id": "searing_orb"
```

`ground_presentation_style` 选择已有的地面动作事实捕获；`animation_profile_id` 选择该模板的视觉预设。地面动作仍要求单个地面锚点、目标中心范围、立即释放，且不含特殊结算、施放变体或准备读条。不能只靠加字段为其他结算类型接入此模板。

雷电连锁仍由既有的雷电伤害与链式效果组合产生逐跳事实，可用 `animation_profile_id` 选择一个 `chain` 预设。两类动作省略预设 ID 时使用相应默认预设；非空但不存在的 ID 或模板不匹配会在内容发布前失败。

本次灼热法珠只添加了上面的两个表现字段。伤害、目标、范围、消耗、成长及已有状态效果继续由原技能定义和正式运行时拥有。

## 实现与验证入口

- `scripts/systems/content/presentation/BattleAnimationProfiles.cs`：不可变配置、严格解析、命名预设和素材/技能引用校验。`ProcessContentHost` 在发布内容快照前执行校验。
- `scripts/ui/BattleAnimationTemplate.cs`：根据 typed 动作事实选择模板并解析预设；没有具体技能 ID 分支。
- `BattleFireballPresentationPlayer`、`BattleChainPresentationPlayer` 与 `BattleRangedShotPresentationPlayer`：各自拥有轨迹、阶段和结果投影。
- `scripts/ui/BattlePresentationResources.cs`：共用临时节点/音源管理、素材借用、材质 lease、命中停顿和震屏。先清理借用节点，再释放局部材质。
- `run_battle_animation_preview_regression.cs`：预设复制、参数隔离、素材替换、非法引用、保存重载、定位与资源清理。
- `run_fireball_presentation_regression.cs`：原有火球分支与灼热法珠正式命令的四方向、高差和阶段播放。
- `run_chain_lightning_presentation_regression.cs`：连锁事实引用、逐跳、阻断、反应与清理。

不同轮廓或动作机制仍需要相应的模板实现；这套配置覆盖上述三类动画，不是任意动画脚本语言。

## 十项方向技能独立模板

`arc_net`、`fault_line`、`flame_spear`、`glacier_edge`、`phase_beam`、`soul_chain`、`confusion_wave`、`prism_spray`、`scorch_wave`、`snowblind` 分别绑定自己的播放器、效果节点与 shader，同名预设位于 `variants`。前六项接收 target 原点的 line，后四项接收同原点的 cone；均为 target-vector 方向的立即单次伤害及可选状态。音效复用已登记素材，动作和材质由各模板独立拥有。制作入口及准确规则见 [十项方向技能](../../design/battle/skills/directional_ten_normalization.md)。

## 单发远程模板

`ranged_shot` 使用程序绘制的准星、箭杆、拖尾和接触火花，`atlas` 为空，声音槽为 `charge`、`flight`、`impact`、`blocked`、`fizzle`。正式 `archer_aimed_shot` 用 `animation_profile_id: aimed_shot` 选择该模板，未更改伤害、成长或消耗。`BattleRangedShotContentRules` 要求立即单目标、单次武器伤害或带攻击检定的固定伤害效果，可追加一个 `pinned` / `staggered` / `armor_break` 状态效果；使用 `current_weapon` 投射类型，无准备、施放变体、背袭、接近攻击、穿越攻击或特殊结算。固定伤害分支不接受豁免和直接效果模式。不符合这些条件的内容不能仅添加预设来接入。

`aimed_shot` 为 0.48 秒举弓拉弦 / 停准、0.12–0.42 秒随距离变化的飞行、0.44 秒结果收势。准星在目标身体上收紧；未命中擦身飞过，护盾与屏障使用蓝白冲击，暴击只追加短促反馈。箭从弓箭手四向 Contact 帧的 `ProjectilePoint` 出发。其他外观保留自身人物图，天生武器绘制短弹道光迹，不替换成弓箭手。

预览中的“未命中 / 暴击”仅用于射击；豁免 / 施放失败样例仅用于原有法术。参数编辑、复制预设、逐帧、定位、静音和保存沿用相同控件。音频由 `tools/assets/generate_aimed_shot_audio.py` 可重复生成；出手点保存在素材元数据及 `build_player_attack_frames.py`，重新切片不会丢失。

`archer_pinning_shot` 使用 `pinning_shot` 预设：0.34 秒起手、0.85 倍飞行时间、0.68 秒收势，暖铜色脚部瞄准。状态效果决定低位瞄准，本次实际状态结果决定插地箭 / 踉跄反馈及飘字，预设本身不能制造控制结果。预览新增“钉射”和专属“满级踉跄”样例，护盾样例同时显示控制，击倒 / 阻挡 / 落空样例不显示控制。声音借用已有弓箭音效。

`archer_armor_piercer` 使用 `armor_piercer` 预设：0.42 秒起手、0.75 倍飞行时间、0.62 秒收势，冷银色胸甲瞄准与细长金属箭头。实际破甲结果触发甲缝裂开、少量甲片碎屑与 AC 减值提示；满级破甲增加裂开幅度。预览提供普通与“满级破甲”样例。实体接触使用既有金属音效；护盾吸收与真实破甲可以同时反馈。单独更换预设不能伪造破甲状态。
