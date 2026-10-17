# 风暴行者套装当前实现

> 代码与正式内容已落地，构建及 18 项聚焦回归通过。核对日期：2026-10-16。
> 采用版本：[详细设计 v2](../../proposals/inventory/storm_walker_set_detailed_design.md)。本页区分实现合同与执行证据；未以数值模拟或完整玩家流程验收平衡。
> 装备图标已于 2026-10-17 补齐；本次图标验证见下方独立记录，不代表重跑上述机制回归。

## 正式内容

`data/configs/json/items/storm_walker_set.json` 的十件传奇装备通过明确成员表组成 `storm_walker_set`，门槛为 3/5/7/10。每件耐久 200，整套买价 123500、卖价 61750；世界唯一获取与实例日用量沿现有注册和保存链。不是只按 tag 计数。

基础合计为护甲 AC +9、攻击 +2、MP +25、意志 +1、敏捷 +1、移动容量 +4。头冠、链甲、斗篷及三件奖励提供同一雷电 half 层级，多来源不连续减半。

| 单件 | 正式能力 |
|---|---|
| 头冠 | 雷暴感知检定 +3。 |
| 链甲 | 敌方主直接雷伤先结算抗性和护盾，原生雷伤 HP 余量有 50% 概率被吸收；同包转换形成的其他伤害不被吞掉。成功所得电荷在下一次自身行动激活时成熟。 |
| 护手 | 合格主直接近战段增加独立 1D4 雷骰，与五件同组取最高。 |
| 胫甲、斗篷 | 雷暴移动容量候选分别 +3、+2，同组取最高。斗篷还授予引雷。 |
| 项链 | 雷暴中每个实际雷伤父包最多共鸣一次 1D6；每日一次敌方雷电豁免优势，仅在改变最终骰分布时消费。 |
| 雷霆戒指 | 力量检定 +2；每日最多三个实际提交的近战段各附加独立 1D8，玩家在命令中选择 0–3 段。 |
| 疾风戒指 | 常驻移动已计入 +4；顺风准备下一次自身行动的 +2 容量。 |
| 风暴瓶 | 奥秘、自然检定 +2；显示未来 15 世界步天气；授予释放风暴。 |
| 徽章 | 威吓、说服检定 +2。 |

| 门槛 | 正式能力 |
|---:|---|
| 3 | 雷抗 half；开战行动进度 +5，重新装备和复活不补发。 |
| 5 | 护手基础近战雷骰替换为 1D6。 |
| 7 | 开战一层；普通未锁定移动净位移至少三格获得一层，成功增加后进入 80 TU 冷却；敌方雷击造成真实 HP 伤害且自身存活时获得一层。池容量三层，包括待成熟层。 |
| 10 | 风暴化身 1 AP、每战一次、240 TU；成熟并补满三层，移动容量 +2，半径两格敌方光环每目标每 120 TU 受击一次 1D6；雷暴中攻击和六类豁免 +2。 |

## 主动、来源和顺序

引雷消耗 2 AP、每日一次、仅雷暴可用，射程六格；造成 3D10 雷伤，敏捷 DC16 失败另麻痹 60 TU，成功仍全伤。释放风暴消耗 3 AP、每日一次，对自身半径三格内所有生物进行力量 DC16；失败 2D10 雷伤并倒地 60 TU，成功无伤。范围包括自己与盟友。两者实际雷伤包均可按项链规则共鸣；全豁免取消的伤害包不共鸣。

顺风消耗 1 AP、每日一次。本次行动不补点；下一次实际激活时 +2 容量，仅该次激活有效。控制导致跳过仍消费，时间静滞没有激活则继续等待。来源失效、死亡或战斗结束清理；存在准备或激活贡献时禁止再次准备。

放电由命令显式选择。首个主段造成真实 HP 伤害、目标存活时消费一层，并为本命令后续合格段持续附加 1D6。主段完成其同步反应后，独立附伤依次为放电、基础雷骰、戒指、共鸣；每包提交前重验来源与目标存活。主段击杀、未命中或全盾不启动放电；前包击杀停止后包，未提交的戒指不消耗日次数。附伤不再暴击翻倍，不反向给自身蓄电。

`BattleEquipmentChargeState` 保存 token 来源、成熟激活序号、移动冷却与命令预留；`BattleEquipmentTemporalState` 保存一次性开战标记、顺风准备与激活、光环目标时钟。均为 battle-only typed state，深复制到 detached preview 和诊断快照；不新增存档版本或旧格式迁移。日次数仍保存在真实装备实例。

化身填池先成熟原有 token 并保留来源，只对缺口创建化身 token。来源丢失或形态到期仅移除对应贡献；死亡清空电荷但保留本战开战/冷却/使用账本。形态按绝对 TU 到期，时间静滞不会延长；状态匹配单位、binding、有效实例键和来源类型。光环在形态启动、实际落点提交与时间推进检查，地形、边和实体屏障阻挡沿共有规则。原子换位完成后才扫描，救援传送在同一反应边界重新检查先前扫描过的光环。到期清理先于同 TU 的光环，因此稳定驻留目标在启动与 +120 TU 各承受一次，不在 +240 TU 再受击。落点光环导致死亡或救援转移时，保留已提交位置，停止原路径和原落点后续效果。

## 装备图标（2026-10-17）

十件装备均已绑定专属图标，统一使用深色钢铁、黄铜边饰、靛蓝织物和青蓝雷光。雷霆戒指采用闪电纹章，疾风戒指采用旋风镂空，风暴瓶以瓶内雷云区分于项链和徽章。内置 `image_gen` 逐件生成，最终 PNG 为 1254×1254 RGBA，保留原始透明通道；十件文件与所选生成源的 SHA-256 全部一致，未做裁切或重新绘制。完整提示词和来源文件名保存在 [generation.json](../../../assets/main/items/storm_walker_set/generation.json)。

| 装备 | 最终图标 | asset ID |
|---|---|---|
| 头冠 | [head.png](../../../assets/main/items/storm_walker_set/head.png) | `item.storm_walker.head` |
| 链甲 | [body.png](../../../assets/main/items/storm_walker_set/body.png) | `item.storm_walker.body` |
| 护手 | [hands.png](../../../assets/main/items/storm_walker_set/hands.png) | `item.storm_walker.hands` |
| 胫甲 | [feet.png](../../../assets/main/items/storm_walker_set/feet.png) | `item.storm_walker.feet` |
| 斗篷 | [cloak.png](../../../assets/main/items/storm_walker_set/cloak.png) | `item.storm_walker.cloak` |
| 项链 | [necklace.png](../../../assets/main/items/storm_walker_set/necklace.png) | `item.storm_walker.necklace` |
| 雷霆戒指 | [ring_1.png](../../../assets/main/items/storm_walker_set/ring_1.png) | `item.storm_walker.ring_1` |
| 疾风戒指 | [ring_2.png](../../../assets/main/items/storm_walker_set/ring_2.png) | `item.storm_walker.ring_2` |
| 风暴瓶 | [trinket.png](../../../assets/main/items/storm_walker_set/trinket.png) | `item.storm_walker.trinket` |
| 徽章 | [badge.png](../../../assets/main/items/storm_walker_set/badge.png) | `item.storm_walker.badge` |

物品 `icon_asset_id` 通过 `engine_asset_catalog.tres` 登记的 `Texture2D` 进入正式 `ContentSnapshot` 和 `PartyWarehouseWindow`。本次没有修改共享 UI 或玩法。图片留在正式素材目录并按仓库媒体规则排除 Git，文字配置及制作记录保留在版本管理范围。

本次执行 `dotnet build magic.csproj --nologo`（0 警告、0 错误），完成 Godot 素材导入；`run_item_icon_asset_catalog_validator_regression.cs` 与新增的 `run_storm_walker_item_icons_native_regression.cs` 均 PASS、退出码 0、生命周期失败 0。原生验收使用 Godot 4.6.2 Forward+ / Vulkan、1280×720，逐件检查正式仓库的 96×96 外框与 94×94 内容区绑定，并查看全部十件的 96px / 64px 总览：轮廓可辨，未见明显裁切、黑底或边缘污染。原生窗口输入来自受控测试数据，没有修改玩家仓库或存档；未重跑全量套件或完整玩家流程。

本次图标验收的临时截图、日志及接入脚本检查后已逐文件删除；最终十张 PNG 和制作记录保留在上表所列正式素材目录。最后的空目录删除被自动审批检查以 `blocked by policy` 拦截，因此 `%TEMP%\magic-animation\storm-walker-icons-20261017\` 及其 `captures/logs/work` 空目录仍在仓库外保留。

## 世界、界面与运行时入口

[世界天气与检定](../world/world_weather_and_ability_checks.md) 定义 seed、8×8 区域、三世界步时间段的确定性天气与独立检定。天气查看和预测不改变随机数或世界时间。开战由 `GameRuntimeFacade` → `IGameRuntimeBattleSessionPort` → `BattleSessionFacade.BuildBattleStartContext` 写入冻结环境；保留原有 `night`，室内/未提供区域元数据的子地图不自行获得 storm。

`BattleEquipmentAbilityRuntimeService` 接装备定义和来源；领域合同分别由 `BattleEquipmentMeleeCommandRules`、`BattleDamageResolver`、`BattleSaveResolver` 消费。`BattleEquipmentTemporalRuntimeService` 通过模块、时间线桥和格位提交回调协调生命周期。换装的 `BattleUnitFactory.RefreshEquipmentProjection` 同步清理来源与移动容量。

玩家近战技能选项与 AI 候选使用同一放电池和戒指额度规则，正式 command、detached preview 和执行携带相同字段。HUD 显示可用/待成熟电荷、戒指本次段数、顺风等待状态；队伍窗口的探索页提供天气序列和独立检定入口。普通基础移动为 2 时，整套晴天容量 6、雷暴 9、雷暴化身 11、再叠下一次行动顺风 13。

## 验证

2026-10-16 在当前共享工作区串行执行：`dotnet build magic.csproj --no-restore -v q` 成功，0 警告、0 错误。以下 18 个 runner 均完成、退出码 0，最终日志无 ERROR，生命周期报告无失败；曾出现的实现与夹具问题已修复后重跑，不把早期失败或中断当作通过。

| 范围 | 已通过 runner（均为 `tests/` 下路径） |
|---|---|
| 正式内容与唯一获取 | `progression/schema/run_storm_walker_content_regression.cs`；`equipment/run_storm_walker_unique_acquisition_regression.cs` |
| 十件套集成及日账本 | `battle_runtime/runtime/run_storm_walker_set_regression.cs`：四主动、整套属性、来源清理；装备实例日用量经正式 Party 序列化规范化往返，脱装重装不刷新，跨日恢复 |
| 蓄电、附伤与时限 | `battle_runtime/rules/run_equipment_charge_command_regression.cs`；`battle_runtime/runtime/run_equipment_temporal_regression.cs`；`battle_runtime/runtime/run_equipment_save_modifier_regression.cs` |
| 移动与救援重入 | `battle_runtime/runtime/run_equipment_aura_movement_regression.cs`；`battle_runtime/runtime/run_equipment_aura_rescue_regression.cs` |
| 共享伤害消费者 | `battle_runtime/rules/run_equipment_incoming_conversion_regression.cs`；`battle_runtime/rules/run_damage_application_projection_regression.cs`；`battle_runtime/runtime/run_equipment_bonus_damage_replacement_regression.cs`；`battle_runtime/runtime/run_equipment_fatal_intercept_runtime_regression.cs` |
| AI、状态和玩家命令 | `battle_runtime/ai/run_battle_ai_mutation_guard_regression.cs`；`battle_runtime/state_schema/run_battle_unit_state_schema_contract_regression.cs`；`runtime/facade/run_equipment_melee_selection_regression.cs` |
| 世界与界面 | `world_map/schema/run_world_weather_schedule_regression.cs`；`progression/core/run_ability_check_service_regression.cs`；`world_map/ui/run_party_exploration_tools_regression.cs` |

充能 runner 同时覆盖真实 AI 候选/评分、概率复活的分支附伤，以及真实读条/蓄力完成、取消和控制中断的预留释放。完整玩家流程、等级 1–20 平衡模拟、性能基准、全量常规套件及远端 CI 未执行；这些证据不由聚焦 PASS 替代。存档证据为序列化边界往返，没有修改玩家既有存档。

原生 UI 使用 Godot 4.6.2 Forward+ / Vulkan、1920×1080 运行同一界面 runner，退出码 0、生命周期无失败。实际检查天气与 15 步预测、滚动后的检定下拉/DC/按钮/结果，以及战斗中的电荷、待成熟、移动准备、放电开关和戒指附伤段数；文字清晰，无明显裁切或重叠。人物窗口和 BattleMapPanel 为正式场景，输入使用受控夹具；控件信号与选择进入正式命令分别由 UI/Facade 回归验证，不宣称单条原生端到端旅程。临时截图、日志及检查脚本已检查，清理请求（包括限定文件清单的逐文件清理）均被自动审批检查以 `blocked by policy` 拦截，暂留仓库外的 `%TEMP%\magic-animation\storm-walker-20261016-landing\`，未进入 Git。
