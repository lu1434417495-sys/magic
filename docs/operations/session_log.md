# 开发会话纪要

仅记录开发正式项目交付物的会话，例如项目代码、玩法内容、正式动画和其他游戏资源。临时操作、随手检查、问答和常规代理规则调整无需记录。开发会话即使只完成部分工作、受阻或取消，也要记录已推进到的状态。

每个开发会话只留一条记录，最新记录放在最上方。同一会话有多次回复或后续进展时，更新原条目。一次会话涉及多项任务时，在同一条目内逐项写清目标和进展。新会话接手同一任务时，在新条目里链接上次纪要。

## 记录模板

```markdown
### YYYY-MM-DD · 任务名称

- **任务目标**　写明本次要解决的问题或交付的内容。接续任务时链接上次记录。
- **模块与改动**
  - **模块名称**　列出相关仓库路径、类、场景、配置项或资源，写明具体改了什么以及改动后的行为。
- **进展**　写明已完成、部分完成、阻塞或取消，并说明本次实际推进到哪一步。
- **验证**　记录实际执行的检查及结果，列出待验证事项。没有运行检查时写明原因。
- **剩余事项**　说明待办、具体阻塞原因和下一步。全部完成时写“无”。
```

## 会话记录

### 2026-12-01 · Gemini 技能图标补绘

- **任务目标**　按[技能图标提示词清单](../content/ui/skill_icons/missing_skill_icons_prompts.md)逐张生成、验收、落盘并接入 243 个技能图标。
- **模块与改动**　已在 assets/main/battle/skills/ 写入第 001、002、003、005、007 项的独立 1024×1024 PNG。在 equipment_desert_scorpion.json、equipment_green_viper.json、equipment_vipers_kiss.json 更新 5 个 icon_id，在 engine_asset_catalog.tres 登记对应的 resource_path。
- **进展**　已完成 5/243。第 015 项既有文件 racial_rabbit_leap.png 实际编码为 WebP，按原文件保留要求未覆盖。并行打开 Gemini 会话时触发 Google 验证。用户已指定使用一个 Chrome 标签页切换会话，浏览器控制因无法确认前台网址而中止。
- **验证**　5 张通过 PNG 解码、正方形、背景和边距检查，逐张审阅成品及 48px 缩略图。C# 构建和 Godot 导入退出 0。修正目录字段后，图标校验 2 项、引擎资产目录和战斗面板 schema 各 1 项全部退出 0，生命周期失败 0。原生画面检查待完成。
- **剩余事项**　恢复浏览器控制后优先在单一 Gemini 标签页切回已生成的会话并下载原图，然后继续补绘。第 015 项待确认是否允许将现有图无损转为 PNG。

### 2026-12-01 · 战斗状态 ID 排序分配优化

- **任务目标**　接续 [50×50 完整战斗的 GC 归因](../reviews/2026-11-30-50x50-perfview-complete.md#gc-停顿和分配细查)，去掉状态 ID 排序比较器内的重复字符串转换。
- **模块与改动**　scripts/systems/battle/core/BattleStatusEffectCollection.cs 的 GetSortedStatusEffectIds 对空集合和单项直接返回，两项直接比较；三项及以上为每个 ID 转换一次字符串并按 ordinal 同步排序 ID。tests/battle_runtime/status/run_battle_status_effect_typed_state_regression.cs 新增空、单项、双项、大小写和非 ASCII 顺序及状态对应关系的回归。
- **进展**　状态排序优化与聚焦回归已完成。
- **验证**　dotnet build magic.csproj 退出 0、0 警告、0 错误。以 --fail-on-output-error --lifecycle-correctness 串行跑完状态域 8 项、状态回放完整性、战斗单位状态 schema 和 AI 变异守卫共 11 项，所有进程退出 0、生命周期失败 0。AI 变异守卫按预期输出负例诊断。
- **整局实测**　种子 16811 的无采集 Release 配对两场均在 5,813 次决策、4,695 TU 自然结束，22 个中间战况检查点相同。主线程分配 142.208 → 140.845 GiB（−1.363 GiB，−0.96%），Gen0/1/2 为 9,187 / 4,863 / 100 → 9,108 / 4,937 / 109，整局 381.880 → 413.983 秒（+32.103 秒，+8.41%）。两个进程均退出 0，生命周期失败 0。[配对结果及原始数据](../reviews/2026-12-01-50x50-status-sort-release-pair.md)
- **反向复测**　复用相同 Release 产物，新版先跑、旧版后跑，种子 16811。两场自然结束、退出 0，四场检查点和终局一致。旧版／新版为 393.773／409.453 秒（+15.680 秒，+3.98%），主线程分配下降 1.363 GiB（−0.96%），Gen0/1/2 为 9,191 / 4,866 / 104 → 9,108 / 4,909 / 109。两组均观察到分配下降与墙钟上升。
- **剩余事项**　两组配对已完成。GC 暂停时长和墙钟慢化的机制未测。

### 2026-11-30 · 50×50 完整战斗的装备防御预览与观察刷新

- **任务目标**　接续[战斗热路径两轮修复](#2026-11-30--5050-战斗热路径互操作cow-与分配两轮修复)，按[完整战斗 PerfView 归因](../reviews/2026-11-30-50x50-perfview-complete.md)处理长尾选招、整局命令提交和三处高分配点。
- **模块与改动**　`BattleEquipmentDefenseCommandPreviewRules` 在同根且符合旧键合同的分支上共用签名范围。`BattleEquipmentDefenseRules` 每次刷新收集一次有效堡垒来源。`BattleConcealmentService` 使用单位对几何缓存，按原顺序更新隐匿发现、声音、最后位置和阵营标签。`BattleRootDamageCommandState` 冻结构造时的起始事实并供分支共享。减伤预览及移动区域、空间、治疗、时序装备对账复用局部绑定列表，`BattleEquipmentHuntRules` 用值类型枚举器检查正式特性集合。
- **基准与技能**　`run_battle_ai_large_scale_50x50_benchmark` 新增可选 `AI_LARGE_BENCH_FIXED_SEED`，逐次重置 Godot 和战斗随机源，随报告写出种子。按本次实测校正了 `battle-performance-evidence` 的配对入口、JSON 主线程字节字段和 GC 计数口径。三个源码子任务使用 `gpt-5.6-sol`，协调端串行执行构建、回归和整局对照。
- **进展**　五处有证据支持的性能问题已处理。种子 16811 的配对整局从 771.575 秒缩短至 478.733 秒（37.95%），选招 P95 从 147.660 降至 126.307 ms，最大值从 33.438 降至 7.953 秒。提交累计 346.774 → 139.065 秒，主线程分配 172.436 → 142.208 GiB。两局均在 5,813 次决策、4,695 TU 自然结束，敌方存活 29，22 个战况检查点一致。[修复和实测报告](../reviews/2026-11-30-50x50-release-paired-fixes.md)
- **验证**　当前工作树 Debug 和离线内容 CLI 均退出 0、0 警告。19 项严格 Godot 回归全部退出 0，两场无采集 Release 均退出 0，生命周期失败均为 0。隔离副本的 Release 编译有相同的 CS8034 和 CS0649 警告。独立重建与修复侧实测三文件的 SHA-256 一致。
- **剩余事项**　项目修复与验证已完成。临时配对副本 `%TEMP%/magic-50x50-paired-da6f2e42` 部分清理后余约 2.0 GiB，本机自动审批阻止了递归强制清理。两份基准原始 JSON 和验证记录均已在项目内归档。

### 2026-11-30 · 大地图 P2 质感打磨与架构收口（图标语言、烛火迷雾、样式归一、弹窗语义与渲染快照）

- **任务目标**　接续[大地图 P1 核心体验跃升](#2026-11-30--大地图-p1-核心体验跃升遥测顶栏分区命令坞悬停浮层与大地图导航)与[编年史浮层美化](#2026-11-30--大地图编年史浮层美化悬停卡缩略图全图总览图例)，落地 P2 质感打磨与架构收口：多格据点统一城墙/领地外框与已访问/未访问等级徽记、暗黑编年史风格遭遇/NPC/事件图章（含 CR 危险度色环、巢穴成长点数、资源充能点与已探索弱化残影）、邻格 bitmask 羽化战争迷雾与暖金烛火视野等高线、`chronicle_hud_bar.tres` / `chronicle_hud_card.tres` 样式归一与 `WorldMapSystem` C# 皮肤代码移除、typed 通知队列取代 `QuestToastPanel` 字符串前缀匹配、`SubmapEntryWindow` 按场景切换/隐藏顶部插画与 `GameOver` 主次按钮层级纠正，以及 `WorldMapView` 单帧只读 `WorldMapRenderSnapshot` 与残留 `Dict*` 辅助清理。
- **模块与改动**
  - **运行时契约与通知队列**　`scripts/systems/world/WorldMapFogFactionState.cs` 与 `WorldMapFogSystem.cs` 新增零分配 `GetFactionFogSets(...)`；`scripts/systems/game_runtime/WorldRuntimeViewModel.cs` 新增 `WorldNotificationKind`、`WorldNotificationEntry`、`LatestWorldNotificationSequence` 与 `EncounterRiskLevels`；`GameRuntimeFacade.Exploration.cs` 新增 `BuildVisibleEncounterRiskLevelsTyped()` 预解析可见遭遇 CR 风险档位；`GameRuntimeFacade.cs` / `Commands.cs` / `QuestCommandPort.cs` / `RewardFlowPort.cs` / `Promotion.cs` / `WorldSubmap.cs` / `QuestJournal.cs` 与 `WorldMapRuntimeProxy.cs` 建立 32 条有界 typed 通知队列，启动载入与常规选格/开关日志标为 `enqueueToast: false`，彻底消除前缀匹配。
  - **渲染快照、暗黑图章与烛火迷雾**　新增 `scripts/ui/WorldMapRenderSnapshot.cs`（每帧 `_Draw()` 开头一次捕获阵营迷雾集合、邻格 bitmask、任务目标、据点任务角标、已访问状态与可见遭遇 CR 档位）；更新 `scripts/ui/WorldMapView.cs`（删除原末尾未用 `Dict*`/`ReadDictionaryItems`/`TryRead` 辅助与 `GArray`/`GDictionary` 别名；统一 19 项默认导出配色为暗黑编年史色板；实现多格据点统一双层城墙/角楼外框、已访问暖金 vs 未访问风化灰铁区分与左上角 `I`–`VI` 等级盾徽；替换遭遇/巢穴/任务/压制/NPC/事件占位几何为暗黑编年史图章并绘制 CR 色环、巢穴成长点数、资源充能点与已探索区域弱化褐调残影；新增 `_draw_fog_atmosphere` 绘制邻格 bitmask GPU 顶点渐变羽化迷雾与当前视野边缘暖金烛火双线等高线）；同步对齐 `scripts/ui/WorldMapLegendOverlay.cs` 图例色样。
  - **样式资产归一与弹窗语义对齐**　新增 `scenes/ui/styles/chronicle_hud_bar.tres` 与 `scenes/ui/styles/chronicle_hud_card.tres`，在 `scenes/ui/styles/chronicle_theme.tres` 增补 6 组 `ChronicleHud*` 按钮变体；更新 `scenes/main/world_map.tscn` 移除 5 个内联 `StyleBoxFlat` 改引共享 `.tres` 资产并绑定按钮 `theme_type_variation`；在 `WorldMapSystem.cs` 与 `WorldMapSystem.Hud.cs` 移除 `_apply_promotion_reminder_skin()` 及全部 C# HUD 按钮 `StyleBoxFlat` 覆写代码，改由 `ThemeTypeVariation` 切换天气/图例/日志高亮态；`QuestToastPanel` 改为按序消费 typed 通知队列；扩展 `ChronicleWindowDecoration.SetArtwork(...)`、`ModalWindowShell.SetHeaderArtwork/ResetHeaderArtwork`、`SubmapEntryWindow`（`SubmapPromptScenario` 与 `ResourceHarvestHeaderArtwork = travel_kit_vignette.png`，开战与阵亡隐藏顶部插画）及 `scenes/ui/submap_entry_window.tscn`；纠正 `WorldMapSystem` `game_over` 弹窗在有最近存档时以「读取最近存档」为主按钮（`ChroniclePrimary`）、「返回标题」为次按钮（`ChronicleQuiet`），无档时仅保留主按钮「返回标题」。
  - **测试与文档**　同步更新 `tests/world_map/runtime/run_world_map_view_color_config_regression.cs`（暗黑编年史色板基准 + `chronicle_hud_bar.tres`/`chronicle_hud_card.tres` 与零 C# StyleBox 覆写断言）；新增 `tests/world_map/ui/run_world_map_p2_polish_and_closure_regression.cs` 与原生 Vulkan 采集脚本 `tests/world_map/ui/capture_world_map_p2_preview.cs`；更新 `docs/design/project_context_units.md` CU-07 读集。
  - **协作**　Swarm 5 路并行推进：`runtime-contracts-dev`、`map-render-dev`、`styles-modal-dev`、`hud-integration-dev`、`verify-p2-dev`（均使用 Gemini 4 Neon High）；协调端串行构建、回归、两轮原生 Vulkan 视觉验收与临时目录清理。
- **进展**　已完成。
- **验证**
  - `dotnet build magic.csproj -v minimal`：退出码 0（0 警告、0 错误，`Magic.ArchitectureAnalyzers` 全过）。
  - 聚焦无头回归（7/7 经 `python tests/run_regression_suite.py --godot godot_console --jobs 1 --fail-on-output-error --lifecycle-correctness`，全部 PASS，`duplicates=0`、`lifecycle failures=0`）：`run_world_map_view_color_config_regression.cs`、`run_world_map_p0_hud_menu_and_render_regression.cs`、`run_world_map_p1_hud_nav_and_pathfind_regression.cs`、`run_world_map_p2_polish_and_closure_regression.cs`、`run_chronicle_window_presentation_regression.cs`、`run_world_map_runtime_log_dock_regression.cs`、`run_quest_tracker_delivery_handoff_scenario_regression.cs`。
  - 原生 Vulkan Forward+ 实机采集（`godot_console --path . --script tests/world_map/ui/capture_world_map_p2_preview.cs`，退出码 0，`lifecycle failures=0`）：两轮逐张审阅 6 帧实机截图（已访问暖金城墙+V徽记+裂隙/NPC图章+烛火迷雾、未访问灰铁虚线城墙+已探索农田弱化残影与充能点、128px 巢穴成长点/CR色环/野怪图章+typed 任务 Toast、采集弹窗 `travel_kit_vignette.png`、阵亡弹窗隐藏插画且「读取最近存档」为主按钮、H 键编年史图例），临时目录 `%TEMP%\magic-animation\world_map_p2_20261130` 已清理。
- **剩余事项**　无。

### 2026-11-30 · 50×50 战斗热路径互操作、CoW 与分配两轮修复

- **任务目标**　承接 `2026-11-30` 50×50 战斗性能诊断审查及随后 PerfView ETW 混合栈二次采集，在严格零逻辑变更的前提下，连续完成两轮实证热点修复（一轮消除 CoW 全图写私有化、`DuplicateCell` `GDictionary` 往返与主要 `StringName` 互操作；二轮消除 `HasClearTargetLine` 高频集合分配与逐格重扫标签、残留 `UTF32Encoding`/`.ToString()`、构造器与克隆路径残留 `Godot.StringName` 分配及 `ResolveCellMoonlight` `CellEntries`）。
- **模块与改动**
  - **一轮（19 文件）**：
    - **CoW 与核心状态**　`BattleTerrainAttackDisadvantageRules.cs`（`CollectFields` 改 `EnumerateCellEntriesReadOnly` + `FirstCoord` 等价定型）、`BattleTerrainEffectState.cs`（`DuplicateList` 改纯 C# `TryDuplicateValid` + 静态默认 `StringName`）、`BattleCellState.cs`（`DuplicateStringNameList` 直接复制不可变 `StringName`）、`BattleTerrainRules.cs`（`ToTerrainKind` 改 `IsEmpty`）、`BattleState.cs`（`GetUnitIdsTyped` 实例级 `_unitIdStringCache` + `"taunted"`/`"hp_max"` 静态常量）。
    - **装备、技能、校验与射线桥接**　`BattleEquipmentDefenseRules.cs`（`FortressAuras` 缓存 `"ally"`）、`BattleSkillSpellClassificationRules.cs`、`BattleEquipmentSpellEffectRules.cs`、`BattleEquipmentSpellRules.cs`、`BattlePracticeAffixRules.cs`、`DamageTagContentRules.cs`、`BattleEquipmentHuntRules.cs`、`EquipmentRules.cs`、`BattleSkillTargetPlanRules.cs`、`BattleUnitKnownSkillState.cs`、`BattleRangeService.cs`、`BattleSkillTargetValidationService.cs`、`BattleAttackCheckPolicyService.cs`、`BattleAiSanitizedNavBridge.cs`。
  - **二轮（30 文件，含与一轮重叠的 3 个文件，合计 46 个源码文件）**：
    - **视线零分配与月光 CoW**　`BattleStateReadView.cs`（新增零装箱值类型 `GetOccupiedCoordsView()`）、`BattleEdgeService.cs`（`GetRuntimeEdgeFacesReadOnly` + 纯 `int` `GetEdgeFaceInCache`/`IsTraversableInCache`）、`BattleGridService.cs`（`GetCellStateReadOnly` + 预提单格地形进入能力 `SingleCellEntryCapability`）、`BattleSkillLineOfSightRules.cs`（`HasClearTargetLine`/`HasClearLineFromCellToUnit` 去掉 `SortCoords` 与装箱枚举，纯 `int` 步进并预提边表与移动能力）、`BattleLocalIlluminationRules.cs`（`ResolveCellMoonlight` 改 `EnumerateCellEntriesReadOnly` + `GetCellStateReadOnly` 消除 CoW 私有化与 `36.5 MiB` 分配，纯 `int` 步进）。
    - **残留 `UTF32Encoding` / `.ToString()`**　`BattleStringNameMaps.cs`（`IsEmpty` 改 `value.IsEmpty`、`Clone`/`ReplaceWithTyped` 零装箱优化）、`BattleUnitKnownSkillState.cs`（单次 `TryGetValue`）、`BattleEquipmentAbilityRuntimeService.cs`（新增实例级 `ChargeSourceKey`/`DefenseSourceKey`/`SpellStateKey` 缓存与空源早退）、`BattleEquipmentSpellRules.cs`、`BattleEquipmentHuntRules.cs`（6 处只读路径改 `resolveStringKey: false` 与 `EnumerateUnitsReadOnly`）、`BattleEquipmentDefenseRuntime.cs`（复用 `bindingBuffer` + 实例级键缓存）、`BattleRuntimeModule.Stealth.cs`（按需解析 `ChargeSourceKey`）、`BattleEquipmentIlluminationRules.cs`（改 `EnumerateUnitsReadOnly` + 空源早退）。
    - **残留 `Godot.StringName` 分配（17 文件）**　`EquipmentState.cs`、`EquipmentEntryState.cs`、`BattleBarrierStore.cs`、`BattleBarrierLayerState.cs`、`BattleBarrierOutcomeState.cs`、`WeaponProjection.cs`、`BattleUnitWeaponProjectionState.cs`（`BattleWeaponProjectionValues.Clear` 改静态只读缓存）、`BattleEquipmentSpellCast.cs`、`BattleUnitEquipmentAbilityProjectionState.cs`、`BattleEquipmentAbilitySourceState.cs`、`BattleUnitState.cs`、`BattleAiBlackboard.cs`、`CombatWeaponRangePolicy.cs`（兼容 `CONTENT_JSON_OFFLINE`）、`BattleAiTypedActionHelper.cs`、`BattleUnitShieldState.cs`、`BattleAttackRollModifierSpec.cs`（兼容 `CONTENT_JSON_OFFLINE`）、`BattleCommand.cs`。
- **进展**　两轮修复、PerfView ETW 混合栈诊断、回归验收与 50×50 Release 短跑复测全部完成，本地 Debug 构建已恢复。
- **验证**
  - 编译（二轮后）：`dotnet build magic.csproj -v minimal`（Debug）0 警告 0 错误；`Magic.ContentJsonValidation.Cli.csproj` 0 警告 0 错误；`dotnet build magic.csproj -c Release -v minimal` 1 条既有 CS0649 警告、0 错误（二轮 Release DLL SHA-256：`4788142E0756564B8A16DF990689BE8130DAAE3504531A0E7E9644AB74346847`）。
  - 回归（二轮后，`--fail-on-output-error --lifecycle-correctness`）：`terrain/` 10/10（含 `run_battle_local_illumination_regression.cs`、`run_battle_edge_face_service_regression.cs`）、`core/` 1/1、`state_schema/` 11/11、`rules/` 57/57、`ai/` 77/77、`equipment` 3/3（`equipment_rules` / `equipment_defense_profile_ownership` / `party_equipment`），合计 **159/159 PASS**，生命周期失败均为 0。
  - 一轮后 PerfView ETW 混合栈采集（`C:\Temp\magic-etw\after-50x50.etl.zip`，55.19s / 54,409 硬件 CPU 样本）：证实 `Native:godot.exe` 仅剩 `0.97%`（无需自编译 Godot C++），GC STW 由 `28.38%` 降至 `7.84%`，并识别出无头编辑器加载的是未内联的 `Api\Debug\GodotSharp.dll`（占 38.85% CPU）及二轮 4 大热点。
  - 50×50 Release 256 决策短跑三阶段对照（同夹具 v3、默认随机源；一轮与二轮均无采样附加）：
    - `elapsed`：`195.50s`（原版含 45s 采样）→ `96.40s`（一轮）→ **`58.35s`**（二轮，较一轮再降 **-39.5% / 1.65×**，累计 **-70.2% / 3.35×**）。
    - `overall.choose_command`：`112.94s` → `45.51s` → **`25.51s`**（-77.4%）；`advance:issue_ai_command`：`76.46s` → `47.47s` → **`30.46s`**（-60.2%）；`preview:skill`：`53.40s` → `20.18s` → **`11.25s`**（-78.9%）；`score_input:ground_control`：`41.31s` → `9.89s` → **`6.52s`**（-84.2%）。
    - 总线程堆分配（不受采样影响）：`39.67 GiB`（`158.8 MB/d`）→ `18.83 GiB`（`74.9 MB/d`）→ **`12.09 GiB`（`48.0 MB/d`）**（较一轮再降 **-35.8%**，累计 **-69.5%**）；GC `gen0/1/2` 由 `2584/2465/41` → `1215/749/10` → **`781/232/7`**（Gen1 累计 **-90.6%**，Gen2 **-82.9%**），退出 0，生命周期失败 0。验证后已恢复原 Debug 构建并核对 SHA-256 一致。
- **剩余事项**　`RefreshObservations` 外层遍历 `_state.Units()` 涉及已阵亡单位观察/复活语义未改动；此外无头编辑器实测加载的是 `GodotSharp\Api\Debug\GodotSharp.dll`，正式导出包（`Api\Release\GodotSharp.dll`）下性能会进一步提升。

### 2026-11-30 · 双方战斗 AI 主动接敌与自然胜负

- **最终验收**　[最终版 Release 原始报告](../reviews/evidence/50x50-release-aggressive-engagement-2026-11-30/final-benchmark.json)在第 6,555 次决策、TU 6,370 自然结束，`battle_ended=true`、`termination_reason=battle_ended`、`winner_faction_id=hostile`。玩家阵营承伤 12,230、阵亡 60、存活 0，敌方承伤 11,046、阵亡 43、存活 17。用时 1,445.273 秒，共 10,483 次循环，进程退出 0，生命周期失败 0。该场未触发僵局采样。原场与最终版每 100 次决策实际承伤分别为 85.84、355.09，阵亡分别为 0.260、1.571，对应 4.14 倍和 6.05 倍。
- **证据核对**　逐项比对地图、单位数量、夹具版本、预热、采样次数、停止上限与程序集配置。最终报告的 Release 程序集 SHA-256 `b9d998cba67edda6209dba0465c384dda978f1ec1fdb507382a608748552a08a` 与启动前和结束时读取的 DLL 完全一致。两次复测均按生产全灭目标裁出敌方胜利，各自使用默认随机源。
- **任务目标**　接续[50×50 僵局诊断](#2026-11-30--5050-战斗僵局诊断)和[撤退折返修复](#2026-11-30--战斗-ai-撤退双格折返修复)。在相同的 120 单位全 AI 夹具中，用实际击倒和自然胜负验证杀伤效率。
- **决策与执行**　`EnemyAiBrainDefinition` 识别具有接敌行为的战斗脑。`BattleAiDecisionEngine` 让两方的有效攻击、可兑现的恢复和主动接敌优先于空等和原地防御。`BattleAiHostileAttackPolicy` 通过单位和地面评估器检查单敌、免疫与友伤。`BattleAiEngagementPolicy` 验证目标和攻击位置，按实际可走路径提交当回合移动。`BattleAiCombatRecovery` 读取主动休整和下一次激活前的有效治疗。`BattleAiSafetyGate` 允许立即打出有效伤害的单位承受预计反击。`BattleAiContext` 将跨动作优先级和安全淘汰写入详细 trace。
- **诊断工具**　`run_battle_ai_large_scale_50x50_benchmark.cs` 写出生产胜方、各方实际承伤、阵亡和存活数，支持按决策数输出进度。原夹具版本、编成、胜利条件和停止阈值沿用。
- **设计与技能**　[行动排序说明](../design/battle/balance_simulation.md#候选动作比较顺序)记录双方共用的比较顺序。[AI 评估器指引](../../.agents/skills/battle-ai-engineering/references/ai-pipeline.md#evaluator-design)补充地面技能的默认选取和可伤双方的效果筛选。正式火球单敌命中、免疫反例及跨回合地面接敌回归覆盖这条约束。
- **中间版本复测**　[中间版本原始报告](../reviews/evidence/50x50-release-aggressive-engagement-2026-11-30/benchmark.json)记录夹具 v3、零预热、单场、100,000 次决策与 200,000 次循环上限。第 5,435 次 AI 决策、TU 4,325 自然达成全灭目标，`battle_ended=true`、`termination_reason=battle_ended`、`winner_faction_id=hostile`。玩家阵营实际承伤 12,444、60 阵亡、0 存活；敌方实际承伤 8,143、28 阵亡、32 存活。执行 1,388.255 秒，runner 退出 0，生命周期失败 0。已核对启动前 DLL、报告内 Release SHA-256 和结束时 DLL 相同。对照[原僵局报告](../reviews/evidence/50x50-release-stalemate-2026-11-30-1559/benchmark.json)及[原伤亡检查点](../reviews/evidence/50x50-release-stalemate-2026-11-30-1559/stalemate.jsonl)，每 100 次决策实际承伤从 85.84 到 378.79，阵亡从 0.260 到 1.619。两次均使用默认随机源。
- **专项回归反馈**　首轮战斗 AI 专项 73/77 通过，新增的高优先级自护与攻击竞争用例通过。四项失败涉及纯位移冲锋、路径范围伤害、施法走位和弓手射程。修复后 `BattleAiDecisionEngine` 将有效冲锋与从射程外进入攻击范围的配置走位计为接敌，`BattleAiScoreService.Position` 记录起点距离，`BattleAiScoreService.Scoring` 按沿途命中的目标归集预计敌伤和友伤。复验发现红龙在能恐惧敌群时仍优先走近，现将作用于敌方的有效控制置于接敌之前、有效伤害之后。
- **回归验证**　Debug 构建退出 0。使用 `python tests/run_regression_suite.py --godot godot_console --jobs 1 --fail-on-output-error --lifecycle-correctness --pattern tests/battle_runtime/ai/`，最终版 77/77 通过，生命周期失败 0。Release 构建退出 0，禁用预览借用诊断后 `BattleState._rootWriteEpoch` 有一条 CS0649 警告。验证终局后已恢复本地 Debug 构建，0 警告、0 错误。
- **协作分工**　`gpt-5.6-sol` 处理攻击、接敌及对应回归，`gpt-5.6-luna` 提取恢复事实，`gpt-5.6-terra` 核对胜负统计。主线程串行构建、运行 Godot、核对原始报告。

### 2026-11-30 · 战斗 AI 撤退双格折返修复

- **任务目标**　接续[50×50 战斗僵局诊断](#2026-11-30--5050-战斗僵局诊断)，修复固定威胁和移动威胁引起的两格撤退折返。
- **模块与改动**
  - `BattleAiRetreatActionEvaluator` 预览到自身当前锚点的零成本移动，用与落点相同的威胁、动作和评分服务建立原地基准。仅把严格胜过原地的可达移动交给外层决策。trace 记录原地分数与无改善原因。
  - `BattleTypedEnums.cs` 和 `BattleAiScoreService` 的 Position、Helpers partial 增加 `distance_floor_progress`。沿用距离进展评分，只给缩小安全距离缺口的步数计进展。达到下限后距离项持平，各落点仍使用真实占地、移动费用和行动后威胁投影。对应行为已同步到[评分说明](../design/battle/balance_simulation.md#位置目标)。
  - `run_battle_ai_retreat_behavior_regression.cs` 用正式脑定义、可达查询及指令预览回放报告中的两对坐标。`run_battle_ai_score_selection_regression.cs` 的撤退移动锁用例接入夹具既有的真实评分服务。AI 技能的[评估器指引](../../.agents/skills/battle-ai-engineering/references/ai-pipeline.md#evaluator-design)补充了可选走位的原地比较与最低距离语义。
- **验证**　各组均先执行 `dotnet build magic.csproj`（退出 0），再执行 `godot_console --headless --path . --script tests/battle_runtime/ai/run_battle_ai_retreat_behavior_regression.cs`。旧撤退逻辑退出 1，两组坐标均折返。仅改距离下限退出 1，两组仍折返。仅修复原地比较退出 1，近战从 27 到 28 的回程消失，28 到 27 的无效靠近和法师 7 到 6 的回头仍在。合并修复退出 0，法师 5 到 6 的脱险移动通过正式提交并落位，射手换格后法师守住原地。
- **相关回归**　使用 `python tests/run_regression_suite.py --godot godot_console --jobs 1 --fail-on-output-error --lifecycle-correctness --pattern <脚本路径>` 逐个运行 `tests/battle_runtime/ai/` 下的 `run_battle_ai_score_selection_regression.cs`、`run_battle_ai_score_ordering_regression.cs`、`run_move_to_range_progress_regression.cs`、`run_battle_ai_unit_attack_preview_regression.cs`、`run_battle_ai_wait_behavior_regression.cs`、`run_battle_ai_mutation_guard_regression.cs`、`run_battle_ai_decision_lifetime_regression.cs`，以及 `tests/battle_runtime/terrain/run_terrain_movement_cost_preview_parity_regression.cs`。八项均退出 0，生命周期失败均为 0。mutation guard 的故意写入样本按预期触发诊断。
- **追加验证**　最终 Debug 构建与撤退 headless 回归均退出 0，生命周期失败为 0。固定威胁用例在两个起点分别通过完整 AI 决策选出等待；法师的 5 → 6 撤退通过正式移动预览并执行，随后射手换格及返回均未引发折返。把移动成本权重设为 0 后，原地与另一安全格总分相同，原地仍胜出。另验证配置下限为 2、实际敌方射程为 7 时，1 HP 的单位能从距离 7 撤至 8 并脱离射程；邻接濒死敌人时仍能选出合法的 `basic_attack`。`dotnet build magic.csproj -c Release` 退出 0，有 1 条 `BattleState.PreviewBacking.cs` 的 CS0649 警告。
- **进展**　已完成本次撤退修复及聚焦验收。
- **剩余事项**　两组已知行为已在受控双格中作独立对照。本次跳过默认随机源的 50×50、120 单位 Release 长跑，完整对局是否还会因其他行为僵持尚未验证。

### 2026-11-30 · 50×50 战斗僵局诊断

- **任务目标**　接续 [50×50 Release 压测](../reviews/2026-11-30-50x50-release-performance.json)，让新一局持续留下真实指令、HP 变化和阵亡，以便判断末段是否空转。
- **模块与改动**　`BattleRuntimeModule` 在提交 AI 指令时提供可选观察入口。`run_battle_ai_large_scale_50x50_benchmark.cs` 通过 `AI_LARGE_BENCH_JOURNAL_FILE` 启用 `BattleLargeScaleJournal`。连续无伤害、无阵亡达到 2,000 TU 与 1,024 次 AI 决策且仍有两个阵营存活时才创建日志并启用正式 AI 追踪。记录指令、执行、状态转换、候选分数和阻断原因，每 64 次决策或经过 15 秒后的首个战斗步边界刷盘。期间恢复交战则关闭追踪，持续僵局则收满 128 个详细决策后结束本次诊断。`BattleAiRetreatActionEvaluator` 在 trace 中补充原地评分与威胁坐标。
- **进展**　第一轮带日志的 Release 诊断复现了僵局，并按用户要求停止。末段 36,175 次已落盘指令未造成新增伤害或阵亡。七名单位反复在两格之间撤退。详见[分析报告](../reviews/2026-11-30-50x50-ai-stalemate.md)。仅在僵局期输出详细追踪的 Release 复现已启动。
- **验证**　`dotnet build magic.csproj -c Release` 退出 0，1 条已有 CS0649 警告。降低阈值的 Release 冒烟运行退出 0，已核对触发、详细候选、执行结果和伤害恢复后退出追踪。
- **追加验证**　正式 Release 在 18,730 TU 触发追踪，采集 128 条详细决策，于 18,980 TU 退出 0，生命周期正常。确认固定威胁下可折返、移动威胁可带动折返，以及空指令使原地基准未进入排序。完整日志已存入上述报告关联的证据目录。
- **剩余事项**　当前未调整 AI 评分或胜负规则。
- **夹具后续**　50×50 夹具版本升至 2。凡预置正 MP 上限的单位，先读取正式 `basic_meditation` 和其 0 级固定词条，初始化冻结功法状态，再解锁 MP 并验证技能可用性。保留原测试的起始资源池，运行报告记录功法 ID。Release 构建退出 0，有 1 条既有 CS0649 警告。32 次决策的 Release 冒烟退出 0，生命周期正常，报告确认版本 2 和功法 ID。
- **战斗自然回蓝**　`BattleMeditationRecoveryRules` 接入 `BattlePracticeLifecycleHook`，以冻结的主修冥想回复系数每 100 TU 恢复有效 MP 上限的 1%，基础最低 1，按结算前严格高于 50%／90% 分别乘二／三。小数跨结算累计，时钟和余数进入战斗快照与 AI 变异检查，回复时通知单位变化。50×50 夹具版本升至 3。Debug 构建退出 0，0 警告。两项战斗功法回归和一项世界功法运行回归均退出 0，生命周期正常。尚未用新版夹具重跑整场。

### 2026-11-30 · 大地图编年史浮层美化（悬停卡、缩略图/全图总览、图例）

- **任务目标**　接续[大地图 P1 核心体验跃升](#2026-11-30--大地图-p1-核心体验跃升遥测顶栏分区命令坞悬停浮层与大地图导航)中新增的独立编年史 UI 组件，改善其平铺色块、灰方块迷雾与扁平面板的观感，允许用 Gemini 生成素材。
- **模块与改动**
  - **共享皮肤**　新增 `scripts/ui/WorldMapChronicleSkin.cs`（配色、面板/按钮样式工厂、标题字体与描边/阴影辅助、素材路径；不在静态字段缓存 Godot 资源）、`WorldMapChronicleFrame.cs`（作为 PanelContainer 首个子节点绘制面板纹理、顶部暖光、底部压暗、内嵌细线、可选左侧强调条与镜像金丝四角，忽略鼠标）、`WorldMapChronicleDivider.cs`（两端渐隐的金线分隔，可带中心菱饰）。
  - **素材**　Gemini 生成羊皮纸、罗盘、角饰、黑曜皮革纹理四张原图，经新增 `tools/assets/process_chronicle_ui_textures.py`（亮度抠 alpha、裁切、缩放）输出到 `assets/ui/world_map/`（媒体仅存磁盘，`.import` 开启 mipmaps）；提示词与处理记录见 `docs/content/ui/world_map_chronicle_art.md`。
  - **悬停卡 `WorldMapHoverTooltip`**　面板换为纹理框饰，左侧强调条随风险/任务着色，标题改用 Chronicle 衬线标题字体，徽章改为圆角胶囊，页脚分隔改为菱饰金线；高度估算同步新的左右内边距与标题高度。
  - **缩略图与总览 `WorldMapMinimap` / `WorldMapMinimapCanvas`**　地图底层改为羊皮纸；迷雾由逐行色块改为每格一个像素的复用 `Image`/`ImageTexture` 线性放大绘制（墨色未知、烟熏已探索、清晰可见，边缘柔化），加罗盘、四边暗角、墨线+金线双层边框；据点/资源/事件/遭遇/NPC 加墨色描边，视野框加阴影描边与角标，总览据点名改为横幅铭牌。总览标题改为衬线大标题+副标题，分隔改为菱饰金线，底部文字图例改为图形色样条目；面板尺寸按新标题高度调整。
  - **图例 `WorldMapLegendOverlay`**　纹理框饰、衬线标题+副标题、带渐隐金线的分节标题、色样圆角徽章槽、立体键帽；`WorldMapLegendSwatchKind` 新增 `TrackedQuest`、`CameraView` 供总览图例复用。
  - **文档**　`docs/design/project_context_units.md` CU-07 文件清单补充共享皮肤与素材。
- **进展**　已完成。
- **验证**
  - `dotnet build magic.csproj -v minimal`：成功，无警告/错误输出。
  - 聚焦回归（`python tests/run_regression_suite.py --jobs 1 --fail-on-output-error --lifecycle-correctness`）：`run_world_map_p1_hud_nav_and_pathfind_regression.cs`、`run_world_map_p0_hud_menu_and_render_regression.cs`、`tests/world_map/runtime/run_world_map_runtime_log_dock_regression.cs` 均 PASS，lifecycle failures=0。
  - 原生 Vulkan 采集（`godot_console --path . --script tests/world_map/ui/capture_world_map_p1_preview.cs`，退出码 0，PASS）：改前/两轮改后逐张审阅 1280×720 与 1920×1080 的悬停卡、缩略图、全图总览与图例，并放大检查细节；临时目录 `%TEMP%\magic-animation\chronicle_ui_polish_20261130` 已清理。
  - 未做 3840×2160 原生验收。
- **剩余事项**　无；如需 4K 观感确认，可在原生 4K 下复跑采集脚本。

### 2026-11-30 · 大地图 P1 核心体验跃升（遥测顶栏、分区命令坞、悬停浮层与大地图导航）

- **任务目标**　接续[大地图 P0 止血修复](#2026-11-29--大地图-p0-止血修复系统菜单hud-布局与地图视觉)与[据点扩容重制](#2026-11-29--大地图据点扩容2266与暗黑风格世界背景六档据点重制)，交付大地图 P1 体验跃升：遵守 ViewModel 边界的结构化 5 分区顶栏遥测条、三分区 World Command Dock（含仓库直连与上下文主动作槽）、悬停高亮与就地 Chronicle 信息卡、`QuestTrackerPanel` 文案顺序修正与直达定位按钮，以及四档缩放、拖拽平移、安全区居中、可折叠编年史小地图/`M` 全图总览、`H` 图例、离屏任务方向箭头、顺滑连移与悬停虚线寻路/点击自动寻路。
- **模块与改动**
  - **ViewModel 与世界交互命令契约**　在 `scripts/systems/game_runtime/WorldRuntimeViewModel.cs`、`GameRuntimeFacade.cs`、`GameRuntimeFacade.Exploration.cs`、`GameRuntimeFacade.Commands.cs` 与 `WorldMapRuntimeProxy.cs` 扩充只读遥测字段（`WorldDay`/`DayStep`/`IsNight`/`IsDawn`、`PartyGold`、`PartyMembers` 紧凑 HP/状态摘要、`CurrentCellSummary`、`CurrentWeather`、`HasPartyWeatherForecast`/`WeatherForecastMemberId`、`ContextAction`）；新增按需只读 `GetWorldHoverCellInfoTyped(Vector2I)`（按据点/可见遭遇 CR 风险与巢穴/压制/任务标记/资源剩余次数/世界事件/NPC/未探索分层投影）与统一 `CommandTriggerWorldContextActionTyped()`（按选中/站立据点、可采集资源点、可触发子地图入口分发）；在 `scripts/ui/PartyManagementWindow.Exploration.cs` 新增 `SelectExplorationTab()` 供顶栏天气预测徽章直跳探索页。
  - **大地图导航与空间指引渲染**　重构 `scripts/ui/WorldMapView.cs`（保持全部既有 `[Export]` 默认配色与贴图不变）：支持滚轮四档缩放（`48`/`72`/`96`/`128`，图标、铭牌、角标与字号等比联动）、左键（≥6px 阈值）与中键拖拽平移、扣除 HUD 安全区（`SetCameraSafeInsets`）的镜头居中及 `RecenterOnPlayer()` 清除 `_focusHighlightCoord`、`InputEventMouseMotion` 悬停高亮框、古金虚线路径与步数预览（`SetPreviewPath`）、以及离屏追踪任务边缘方向箭头（含 Toast 防遮挡自动避让 `SetQuestToastExclusionRect` 与点击直达聚焦）。
  - **独立编年史 UI 组件**　新增 `scripts/ui/WorldMapHoverTooltip.cs`（就地悬停浮层，显式按宽度换行防首帧拉伸并按安全区自动翻转夹紧）、`scripts/ui/WorldMapMinimap.cs`（右下角可折叠编年史缩略图 + `M` 键全图总览弹窗，采用零分配行游程迷雾批绘与总览据点铭牌防重叠）、`scripts/ui/WorldMapLegendOverlay.cs`（`H` 键地图标识图例与快捷键速查浮层）。更新 `docs/design/project_context_units.md` CU-07 读集。
  - **场景、命令坞、任务追踪与自动寻路集成**　更新 `scenes/main/world_map.tscn` 并拆分 `scripts/systems/game_runtime/WorldMapSystem.Hud.cs` 与 `scripts/systems/game_runtime/WorldMapSystem.Navigation.cs`（同步在 `tools/architecture/layer_rules.json` 补充 `WorldMapSystem.*.cs` 归属 `composition` 层）：顶栏保留隐藏兼容 `StatusLabel` 同时渲染 5 分区 `%TelemetryBar`（地点+坐标 | 天数·昼/夜 | 天气预测徽章 | 金币 | 队伍状态点）；底栏升级为左（`队伍·P`/`仓库·I`/`任务·J`/条件`可晋升·G`）、中（高光上下文主按钮 `Enter`）、右（`回中·Space`/`图例·H`/`日志·L`/`菜单·Esc`）三分区命令坞；`QuestTrackerPanel` 将 `%QuestTrackerHint` 移至 `%QuestTrackerObjectives` 上方并新增带轻轮廓按钮的 `%QuestTrackerLocationRow`（`◎ 定位`）；缩短键盘连移间隔至 `0.16s`（首步保持 `0.24s`），接入避开可见敌对遭遇与触发事件的四方向 BFS 悬停虚线预览与点击寻路自动停步；右下小地图与展开态 `RuntimeLogDock` 动态保持 ≥12px 垂直间距。
  - **回归与实机预览**　新增 `tests/world_map/ui/run_world_map_p1_hud_nav_and_pathfind_regression.cs`（覆盖 P1 全部遥测、命令坞、悬停浮层含紧凑高度断言、任务追踪定位、四档缩放/平移/安全区/图例/总览/小地图无重叠/离屏箭头、连移与自动寻路停步）及 `tests/world_map/ui/capture_world_map_p1_preview.cs`（6 组 1280×720 与 1920×1080 原生 Vulkan 实机镜头）。
  - **协作**　使用 Swarm 模式并行推进 5 路协作者：`viewmodel-runtime-dev`、`map-nav-dev`、`hud-widgets-dev`、`hud-integration-dev`、`verify-p1-dev`（均为 Gemini 4 Neon High）；协调端完成架构层规则登记、串行构建与回归、两轮原生 Vulkan 实机截图核验（定位并修复悬停卡首帧换行拉高、离屏任务箭头与 Toast 轻触、总览临近据点铭牌轻触 3 处视觉缺陷）及临时目录清理。
- **进展**　已完成。
- **验证**
  - `dotnet build magic.csproj -v minimal`：退出码 0（0 警告、0 错误，`Magic.ArchitectureAnalyzers` 全过）。
  - 聚焦无头回归（均经 `python tests/run_regression_suite.py --jobs 1 --fail-on-output-error --lifecycle-correctness`，全部 PASS 且 `lifecycle failures=0`、`duplicates=0`）：`run_world_map_p1_hud_nav_and_pathfind_regression.cs`、`run_world_map_p0_hud_menu_and_render_regression.cs`、`run_world_map_view_color_config_regression.cs`、`run_quest_tracker_delivery_handoff_scenario_regression.cs`、`run_world_map_runtime_log_dock_regression.cs`、`run_party_exploration_tools_regression.cs`；前期亦通过 `run_world_submap_regression.cs`、`run_world_map_settlement_entry_regression.cs`、`run_promotion_window_flow_regression.cs`。
  - 原生 Vulkan Forward+ 实机采集（`godot_console --path . --script tests/world_map/ui/capture_world_map_p1_preview.cs`，退出码 0，`lifecycle failures=0`）：两轮逐张审阅 6 帧实机截图（总览/离屏箭头/命令坞、悬停卡+虚线寻路、48px 缩放+小地图与展开日志零重叠、128px 特写、M 全图总览、H 图例浮层），确认全部布局与视觉达标，临时目录 `%TEMP%\magic-animation\world_map_p1_20261130` 已清理。
  - `git diff --check`（改动范围）：退出码 0。
- **剩余事项**　无。

### 2026-11-30 · 战斗布尔视线查询提前返回

- **任务目标**　接续[逐边单格通行优化](../reviews/2026-11-30-sight-single-cell-50x50.json)，以候选 1 为基线，单独验证候选 2 对战斗观察与指令提交成本的影响。
- **模块与改动**　`BattleSkillLineOfSightRules` 的布尔查询在首条畅通射线返回。布尔查询和完整枚举共用逐边遍历，完整枚举继续生成有序的超覆盖格，供烟幕等规则读取。
- **进展**　候选 2 已完成。种子 16810 的 50×50、120 单位夹具每侧运行 1280 次 AI 决策，均到 725 TU 后正常退出。相对候选 1，`IssueCommand` 累计从 766.40 秒降到 403.51 秒（−47.35%），当前线程托管分配从 75.15 GB 降到 43.52 GB（−42.08%）。十个连续 128 条指令区间的耗时和分配均下降，观察刷新次数在两侧均为 2781。[配对数据、区间明细与验证范围](../reviews/2026-11-30-boolean-sight-50x50-1280.json)
- **差分验证**　与旧完整枚举跨版本逐字节比对 23 个用例，覆盖多格单位后一对端点才可见、四条对角边分别阻挡、完整射线穿越烟幕。永久回归另核对连续 1×2 足迹及足迹外的投射起点。战斗轨迹逐条匹配 1280 条指令、307,200 个单位观察签名、21,776 个有序反应事件、95 条战报和 1588 条日志。大夹具观察对的几何路径全部畅通，未触发实际反击。确定成功的反击专项另行对齐 22 个事件及反击伤害结果。
- **构建与夹具**　首次冻结时，世界地图两个文件触发 56 条架构错误。为对齐候选 1，两个隔离版本都使用其上一轮验证过的 14 项世界地图输入，受测程序集的 C# 源码只相差视线规则文件。基线前 128 条完整轨迹与上次候选 1 相同。最终在当前工作区执行默认构建，零警告、零错误，沙尘射线、观察感知和战斗隐匿三项回归全部退出 0。根据烟幕用例实测，在 `godot-test-writing` 补记了 `SetUnit` 会按体型重新规范化足迹，需在安装后确认端点。
- **剩余事项**　无。

### 2026-11-29 · 战斗视线逐边单格通行优化

- **任务目标**　在 50×50、120 单位夹具中降低 `IssueCommand` 成本，以旧方法、逐决策观察状态及有序反应作配对验证。
- **模块与改动**　`BattleSkillLineOfSightRules.ClearEdge` 先检查跨边通行，再用 `BattleGridService.CanFitSingleCellIgnoringOccupants` 检查目的格。单格直接检查边界、地格存在和来源单位的地形准入，空单位读取地格的 `passable`。`run_sandstorm_attack_ray_disadvantage_regression.cs` 使用原通用足迹入口作差分对照。
- **进展**　候选 1 已完成。在同一份冻结工作区、同一种子 16810 上，新旧版本各执行 128 次 AI 决策，均在 15 TU 正常结束。`IssueCommand` 累计从 167.066 秒降至 110.905 秒（−33.6%），当前线程托管分配从 40.075 GB 降至 9.577 GB（−76.1%，十进制）。两侧各执行 368 次观察刷新，含 128 次命令尾刷新。1,618,351 次抽样逐边单格检查从 328 B/次降至 32 B/次。
- **验证**　工作区构建零警告、零错误。沙尘射线、战斗隐匿、观察感知三项回归退出 0，生命周期正常。新旧版本在 12 个几何用例中的完整有序射线与布尔输出逐字节相同。短测逐条指令、30,720 个单位观察状态签名、2,176 个反应边界及队列处理事件、批次战报与日志顺序一致。短测的观察对全部几何畅通且未触发实际反击。另用确定成功的反击回归驱动正式反应根，两个版本的 22 个有序事件相同，原攻击者在根结束前受到反击伤害。[配对数据与验证范围](../reviews/2026-11-30-sight-single-cell-50x50.json)
- **剩余事项**　无。

### 2026-11-29 · 大地图据点扩容（2×2–6×6）与暗黑风格世界背景/六档据点重制

- **任务目标**　接续[大地图 P0 止血修复](#2026-11-29--大地图-p0-止血修复系统菜单hud-布局与地图视觉)，解决 1×1 村庄被主角遮蔽的问题：将村庄扩大为 2×2（4 格）并同步扩大其余 5 档据点占地，按游戏暗黑奇幻编年史风格重制无缝世界地面纹理与全部 6 档据点立绘，升级大地图整图切片渲染并完成构建、回归与实机验收。
- **模块与改动**
  - **据点占地扩容与世界生成校准**　在 `scripts/systems/world/SettlementDefinition.cs` 将 6 档据点占地统一边长 +1：村 `2×2`（4 格）、镇 `3×3`（9 格）、城市 `3×3`（9 格）、主城 `4×4`（16 格）、世界据点 `5×5`（25 格）、都会 `6×6`（36 格）；在 `data/configs/json/world_generations/core.json` 将 `ashen_intersection` 的 `embershrine_nexus` 原点从 `(48,48)` 调整至 `(47,47)`（5×5 覆盖 `[47..51, 47..51]`，居中包含 `(49,49)` 出生点并保持 `(52,49)` 裂隙出口紧邻东缘不重叠）、`silverlight_metropolis` 原点从 `(66,18)` 调整至 `(64,16)`（与 `drowned_archive` 保持安全间隔）；修复 `scripts/systems/world/WorldMapSpawnSystem.cs` 中 `FindSettlementResourceCoord` 扫描包围盒以适配 5×5/6×6 大型据点；同步更新 `docs/design/world/world_map_module.md` 与 `docs/content/world/ashen_intersection/world_map.md`。
  - **暗黑奇幻世界背景与六档据点美术重制**　按游戏暗黑中世纪奇幻画风重制 7 张 `1024×1024` 正式纹理（仅保留在本地磁盘，遵循文本入库策略）：无缝非重复暗灰岩/枯苔荒原地面 `assets/main/basic_map/basic_map_dark.png`，以及去白底、去白边色偏并附柔和接触阴影的 6 档独立俯视据点 `village_dark.png`、`town_dark.png`、`city_dark.png`、`capital_dark.png`、`world_stronghold_dark.png`、`metropolis_dark.png`；全部 7 个 `.png.import` 开启 `mipmaps/generate=true` 并经 Godot 编辑器重导 `.ctex`。
  - **大地图整图切片与无缝宏平铺渲染**　在 `scripts/ui/WorldMapView.cs` 新增 5 档据点贴图导出属性（保留原有 `village_settlement_texture` 与全部配色默认值）及 `_get_settlement_texture(int tier)`，将 `_draw_settlement_footprint_cells` 从逐格重复平铺升级为跨整个 `footprintSize` 的零接缝 `DrawTextureRectRegion` 切片绘制（保留逐格 `Visible`/`Explored`/`Unexplored` 迷雾遮罩与贴图缺失色块回退，按占地比例缩放古金折角边框）；将 `_draw_cell_background` 升级为 `4×4` 连续无缝宏平铺采样（`PosMod`），默认 `cell_background_trim = 0`，微调网格线透明度；在 `scenes/main/world_map.tscn` 绑定全部 6 档据点贴图。
  - **回归与实机预览扩展**　在 `tests/world_map/runtime/run_world_map_view_color_config_regression.cs` 补充 6 档据点贴图绑定、`_get_settlement_texture` 与 6 档 `GetFootprintSize()` 断言；在 `tests/world_map/ui/run_world_map_p0_hud_menu_and_render_regression.cs` 补充 `ashen_intersection` 6 处固定据点无重叠及 `(52,49)` 裂隙门校验；在 `tests/world_map/ui/capture_world_map_p0_preview.cs` 扩展 `06`–`09` 号 1920×1080 实机镜头，覆盖全部 6 档据点与新世界地面。
  - **协作**　使用 Swarm 模式并行推进：`footprint-dev`、`map-render-dev`、`art-postproc-dev`、`verify-dev`（均为 Gemini 4 Neon High），配合 7 路并行原画生成子代理；协调端完成逐图初审与后处理验收、Godot mipmap 导入、串行编译与回归、原生 Vulkan 实机 9 图核验及临时产物清理。
- **进展**　已完成。
- **验证**
  - `godot_console --headless --editor --path . --import`：退出码 0，7 张新纹理及全量 `mipmaps/generate=true` `.ctex` 导入完成。
  - `dotnet build magic.csproj -v minimal`：退出码 0（0 警告、0 错误）。
  - 10 项聚焦无头回归（均经 `python tests/run_regression_suite.py --jobs 1 --fail-on-output-error --lifecycle-correctness`，全部 PASS 且 `lifecycle failures=0`）：`run_world_map_view_color_config_regression.cs`、`run_world_map_p0_hud_menu_and_render_regression.cs`、`run_world_submap_regression.cs`、`run_submap_transaction_text_regression.cs`、`run_world_map_spawn_typed_regression.cs`、`run_world_map_shared_content_injection_regression.cs`、`run_world_map_settlement_entry_regression.cs`、`run_world_movement_persistence_transaction_scenario_regression.cs`、`run_settlement_forge_service_regression.cs`、`run_world_map_content_validator_typed_regression.cs`。
  - 原生 Vulkan Forward+ 实机采集（`godot_console --path . --script tests/world_map/ui/capture_world_map_p0_preview.cs`，退出码 0，`lifecycle failures=0`）：逐张核验 9 张实机截图，确认 2×2 村庄在主角站立时 3/4 清晰可见、全 6 档据点整图无接缝无白边、4×4 宏平铺暗黑荒原地面无缝自然，临时采集与处理目录已清理。
  - `git diff --check`（改动范围）：通过。
- **剩余事项**　无。

### 2026-11-29 · 战斗 AI 近战冲锋折返与射手射程契约修复

- **任务目标**　独立评审 50×50 压测暴露的近战冲锋折返与射手超距走位问题，并按确认的改动包 A（近战纯位移冲锋局部防折返与接敌意图对齐）与改动包 B（`move_to_range` 双路径射程解析收敛、带内地面 AoE 原地基线与 `ranged_suppressor` 配置修复）落地代码、配置与聚焦回归。
- **模块与改动**
  - **近战冲锋防折返（改动包 A）**　修改 `scripts/systems/battle/ai/BattleAiChargeActionEvaluator.cs`：新增 `IsPureDisplacementChargeVariant` / `HasOnlyPureDisplacementChargeVariants` 将抑制严格限定在纯位移冲锋变体（带伤害/状态/路径 AOE 冲锋不受影响）；当首选目标距离 `<= MinimumChargeMoveDistance` 时，经 `CanEngagePrimaryTargetWithNormalMove` 复用 L2 缓存 `BattleAiSanitizedNavBridge.CollectReachableAnchorCosts`、分层屏障路径/预览复核及 `BattleRearAttackRules.ProjectSource` + `projected_skill_target_allowed_callback` 做只读移动后可攻击校验，且要求当前状态 `runtime_action_plan` 含 `MoveToRange` 动作、存在移动预算与可用非冲锋敌对单体技能；命中即记 `primary_target_engageable_by_normal_move` 并 `break`，保持 `BattleAiDecisionEngine` 流式比较与 `charge_open` 优先级不变。同步将 `data/configs/json/enemies/brains/frontline_bulwark.json`（`vanguard_close_in`）与 `data/configs/json/enemies/brains/pack_leader.json`（`pack_leader_close_in`）的 `action_intent` 由 `positioning` 对齐为 `offense`，避免近战贴身移动被 `BattleAiSafetyGate` 的 `positioning_introduces_threat` 误拒。
  - **射手射程契约与带内稳定（改动包 B）**　修改 `scripts/systems/battle/ai/BattleAiMoveToRangeActionEvaluator.cs`：在 `BuildCandidateRequest` 中修复 `effectiveAttackRange < desired_min_distance` 时未向下夹紧下限的缺陷，统一经 `ResolveCastableRangeSkillEntries` 对 `candidate_request` 与 `inline_decide` 执行技能拥有权及 `GetSkillCastBlockReason` 过滤（同步传给 `HasGroundAoeSetupSkill`、`ResolveEffectiveAttackRange` 与 `tacticalParams.RangeSkillIds`），并修复 `inline_decide` 中地面 AoE 射程覆盖更长非 AoE 技能的分歧。修改 `scripts/systems/battle/ai/BattleAiMoveToRangeCandidateEvaluator.cs`：在已处于目标距离带且 `AoeSetupEnabled == true` 时引入当前格 stay-put 基线，消除 0 收益带内移动晃动。修改 `data/configs/json/enemies/brains/ranged_suppressor.json`：为 `harrier_take_cover` 与 `harrier_keep_range` 配置 `range_skill_ids: ["archer_pinning_shot", "basic_attack"]`，为 `harrier_close_for_basic_attack` 配置 `range_skill_ids: ["basic_attack"]` 并将回退 `desired_max_distance` 调整为 `5`，防止弓手在缺体力/冷却时被拉向 1 格近战。
  - **聚焦回归**　扩展 `tests/battle_runtime/ai/run_battle_ai_melee_charge_behavior_regression.cs`（新增三单位 `(21,31)/(21,43)/(21,37)` 防折返并造成伤害、`MP == 0` 仍冲锋远敌、深水地形与多层屏障阻断近敌仍评估远敌、非纯位移冲锋 `warrior_whirlwind_slash` 不被抑制、无 `move_to_range` 状态不被抑制、`frontline_bulwark`/`pack_leader` 距离 2 贴身及 `FullSnapshotDiagnostic` 只读变异守卫与绑定释放 7 项测试）；新增 `tests/battle_runtime/ai/run_ranged_suppressor_range_contract_regression.cs`（覆盖 `ranged_suppressor` + 长弓射程 4 接敌并攻击、双模式有效射程低于下限夹紧、多技能取最大值与冷却/未拥有过滤、地面 AoE 带内 0 收益不晃动与正收益仍走位、`harrier_close_for_basic_attack` 缺体力不进近战而近战武器仍贴身 5 项测试）。
  - **协作**　使用 Swarm 模式并行推进评审与实施：`charge-reviewer`（改动包 A）、`ranged-reviewer`（改动包 B）、`preview-auditor`（只读预览/变异安全与 50×50 开销审计），均运行在 Gemini 4 Neon (High)；协调端完成测试夹具修复、diff 复核、串行构建与全部聚焦回归验收。
- **进展**　已完成（改动包 A 与改动包 B 代码、配置及回归均已落地并验收通过）。
- **验证**
  - `dotnet build magic.csproj -v minimal`：退出码 0（0 警告、0 错误，`Magic.ArchitectureAnalyzers` 通过）。
  - 聚焦无头回归（均经 `python tests/run_regression_suite.py --jobs 1 --fail-on-output-error --lifecycle-correctness` 串行运行，全部 PASS、退出码 0、`lifecycle failures=0`、`duplicates=0`）：`run_battle_ai_melee_charge_behavior_regression.cs`、`run_ranged_suppressor_range_contract_regression.cs`、`run_move_to_range_progress_regression.cs`、`run_ground_aoe_positioning_ai_scenario_regression.cs`、`run_battle_ai_decision_lifetime_regression.cs`、`run_battle_ai_action_intent_safety_gate_regression.cs`、`run_enemy_ai_generation_slots_content_regression.cs`、`run_enemy_ai_action_skill_compatibility_regression.cs`、`run_battle_ai_charge_path_aoe_behavior_regression.cs`、`run_battle_ai_mutation_guard_regression.cs`、`run_battle_ai_melee_screening_behavior_regression.cs`、`run_mist_harrier_level_regression.cs`、`run_wolf_alpha_content_regression.cs`、`run_wolf_alpha_runtime_behavior_regression.cs`、`run_move_to_range_terrain_cost_choice_scenario_regression.cs`、`run_battle_ai_query_service_regression.cs`、`run_battle_ai_runtime_action_plan_regression.cs`、`run_enemy_template_runtime_start_regression.cs`（共 18 项）。
  - 受影响文件 `git diff --check` 通过，无新增临时文件或 `.uid` 污染。
- **剩余事项**　历史 50×50 压测中射手的 `(20,7)↔(21,7)` 横向往返尚缺当时的逐回合 `action_id` 与状态 trace，未盲加黑板防抖；同构的 `ranged_controller.json` 与 `healer_controller.json` 仍为 `range_skill_ids: []`（本次范围外未改），后续可按需排查。

### 2026-11-29 · 大地图 P0 止血修复（系统菜单、HUD 布局与地图视觉）

- **任务目标**　完成大地图 P0 止血：补齐大地图系统菜单（`菜单 · Esc`）与输入门控；彻底消除大地图/子地图 HUD 布局碰撞并优化 `RuntimeLogDock` 与 `StatusPanel`；清理资源点白底资产、开启 mipmap、统一迷雾着色与据点铭牌/角标/主角缩放；去除未探索区网格并改用暗金青铜网格、贴图确定性哈希变化、弱化被压制遭遇以及 typed 任务目标投射，并完成实机截图验收。
- **模块与改动**
  - **通用系统菜单与输入门控**　新建 `scripts/ui/SystemMenuOverlay.cs` 抽离可复用编年史系统菜单，重构 `scripts/ui/BattleMapPanel.SystemMenu.cs` 复用该组件并保留既有战中菜单节点名与信号；在 `scenes/main/world_map.tscn` 底栏新增 `MenuButton`（`菜单 · Esc`），在 `scripts/systems/game_runtime/WorldMapSystem.cs` 接入 `WorldSystemMenuOverlay`（继续探索 / 手动保存 `FlushCanonicalRuntimeState("runtime.manual_save")` / 显示设置 `EnsureDisplaySettingsWindow` / 读取存档 `EnsureSaveListWindow` / 返回标题 `_return_to_startup_scene` 二次确认），并在 `_handle_world_input`、`_UnhandledInput` 与 `_Process` 补齐系统菜单、显示设置与读档弹窗的输入屏蔽与 `L` 键日志切换。
  - **HUD 布局、子地图出口、日志与状态条**　删除 `scenes/main/world_map.tscn` 与 `WorldMapSystem.cs` 中被遮挡的 `WorldMapBackground`；新增左侧 `%LeftHudColumn`（`VBoxContainer`）容纳移出 `MapViewport` 的 `%SubmapHintPanel`（统一套用 `chronicle_theme.tres` 并新增显式 `%SubmapReturnButton`「返回大地图」）与 `%QuestTrackerPanel`，按 `StatusPanel` 实际底边动态锚定；移除 `GameRuntimeFacade.Commands.cs` 与 `GameRuntimeFacade.cs` 中“子地图点击任意格退出”逻辑并同步 `WorldMapDataContext.cs` 与 `data/configs/json/world_generations/core.json` 的提示文案；将 `StatusPanel` 收敛为 42px 单行不换行遥测条并将瞬态提示分流到 `QuestToastPanel`（同步修复首帧 `AutowrapMode` 导致的高度异常拉伸）。升级 `scripts/ui/RuntimeLogDock.cs` 与 `scenes/ui/runtime_log_dock.tscn`：大地图默认折叠为紧凑胶囊（`日志 · L`），正文调至 15px、默认隐藏毫秒时间戳（保留悬停 `[hint=...]` 与展开态 `时间` 调试开关），并通过 `GetLineOffset` 行对齐与底部留白消除展开态首行裁切。
  - **地图资产、迷雾着色、铭牌与状态渲染**　就地清理 `assets/main/basic_map/farm.png`、`herb_garden.png`、`mine.png` 白底与外投影并做暖暗低饱和分级，将 `assets/main/basic_map/**/*.png.import`（16 个）开启 `mipmaps/generate=true` 并经 Godot 编辑器重导 `.ctex`；改造 `scripts/ui/WorldMapView.cs`：拆分据点底图与顶层铭牌/角标双通道（居中深墨据点铭牌跨多格宽度、`!`/`?` 固定独立右上角标），主角按 `cell_size * 0.96f` 等比缩放并绘制暗金脚底锚点环，统一 `Visible`/`Explored` 迷雾着色链（资源点与世界事件在已探索迷雾同步柔和羊皮纸暗化，资源点配暗金编年史圆形徽章），未探索纯黑区不再画网格、探索/可见区改为暗金青铜低透明网格，对 `basic_map_dark.png` 做坐标确定性哈希 90° 旋转/翻转/子 UV 变化；通过 `WorldRuntimeViewModel`、`GameRuntimeFacade.QuestJournal.cs` 与 `SetWorldRenderMetadata` 投射 `WorldStep` 与 typed `ActiveQuestEncounterAnchorIds`，替换 `StartsWith("quest_")` 并弱化 `suppressed_until_step > WorldStep` 的被压制遭遇。
  - **回归与实机验收**　新增 `tests/world_map/ui/run_world_map_p0_hud_menu_and_render_regression.cs` 与 `tests/world_map/ui/capture_world_map_p0_preview.cs`；更新 `tests/world_map/runtime/run_world_map_runtime_log_dock_regression.cs` 适配大地图折叠胶囊、14–15px 正文字号与默认隐藏时间戳断言。
  - **视觉与编年史界面美化（二轮实机调优）**　针对首轮实机反馈完成第二轮精修：保留 `farm.png`/`herb_garden.png`/`mine.png` 透明通道同时提亮增强 RGB 饱和与对比并重导 `.ctex`；在 `WorldMapView.cs` 中将资源点放大至 `0.80 × cell_size` 并配类型专属柔光底晕、四角纤细折角与带类型色菱形的深墨铭牌，适当抬高 `Explored` 迷雾系数至 `(0.72, 0.68, 0.60)`；彻底移除 `_selectedCoord == _playerCoord`（及定位重合）时主角周围的实心黄色方框，其余格选中改用鎏金 L 形折角，主角改为三层暖金径向地光 + 古金椭圆底座环（带四向菱形刻度）+ `1.06 × cell_size` 立绘，据点/遭遇/NPC 升级为外围古金框与暗黑纹章。在 `world_map.tscn`、`WorldMapSystem.cs`、`RuntimeLogDock.cs`、`SystemMenuOverlay.cs` 全面统一编年史视觉（顶底栏 2px 古金边线、投影与四角鎏金装饰，底栏立体曜石青铜按钮，左侧任务追踪/子地图卡片 2px 金顶边、分隔线与投影，Toast 双金边 `✦` 装饰，日志面板分隔线与投影，系统菜单挂载 `ChronicleWindowDecoration` 鎏金双折角与卡片式按钮）。
  - **协作**　使用 Swarm 模式并行推进：首轮 `menu-log-dev`、`map-visual-dev`、`hud-runtime-dev`，二轮 `map-polish-dev`、`hud-beautify-dev`（均为 Gemini 4 Neon High）；协调端完成内容配置同步、编辑器重导、问题修复、串行构建与回归及两轮实机截图验收。
- **进展**　已完成。
- **验证**
  - `godot_console --headless --editor --path . --import`：退出码 0，两轮纹理与 mipmap `.ctex` 重导完成。
  - `dotnet build magic.csproj -v minimal`：退出码 0（0 警告、0 错误）。
  - 聚焦无头回归（均经 `--jobs 1 --fail-on-output-error --lifecycle-correctness`，全部 PASS 且 `lifecycle failures=0`）：`run_world_map_p0_hud_menu_and_render_regression.cs`、`run_world_map_runtime_log_dock_regression.cs`、`run_battle_p2_layout_docks_logs_and_skills_regression.cs`、`run_battle_p1_menu_cancel_cast_and_speed_regression.cs`、`run_world_submap_regression.cs`、`run_quest_tracker_delivery_handoff_scenario_regression.cs`。
  - 原生实机渲染采集（`godot_console --path . --script tests/world_map/ui/capture_world_map_p0_preview.cs`，退出码 0，`lifecycle failures=0`）：二轮美化后重新采集并逐图核验 1280×720（总览、系统菜单、展开日志、子地图）与 1920×1080（村落与资源点对照）5 张实机截图。
- **剩余事项**　无。

### 2026-11-29 · P2 棋盘扫描与伤害预览分支分配

- **任务目标**　接续 [P1 伤害预算](#2026-11-29--p1-行动后威胁投影与伤害预算) 和 [P3 技能预览](#2026-11-29--p3-决策分配与技能预览瘦身)，减少多段技能的棋盘扫描、分支签名和组件复制开销。
- **模块与改动**
  - **光环与防守**　`BattleEquipmentAttackModifierResolver`、`BattleEquipmentTemporaryHitPointResolver` 和 `BattleDamageResolver.DefensePacket` 借用棋盘单位单趟筛选。减伤光环只排序命中结果，阈值护盾按替换组和原有优先级选赢家。重定向存在性检查命中即停，提交仍按单位 ID 和来源键的 ordinal 顺序选赢家。零 HP 伤害跳过阈值护盾，空账本跳过免疫恢复。
  - **豁免与装备伤害查询**　`BattleSaveResolver` 按需收集一次装备豁免修正，供优势与首次失败后的重掷复用。伤害预览透传输入伤害转化与序贯附伤能力。无重掷且两路效果等价的豁免只模拟一次，保留免疫恢复、转化和附伤可能分歧的路径。
  - **分支与复制**　`BattleDamagePreviewBranchSignature` 合并写时复制的改动和删除 ID 后再排序，每个 ID 预取一次文本。通过 `BattlePreviewSignatureWriter` 复用 `UnitCodec` 字段声明流式计算 128 位签名，包含冻结观察侧数据和单位装备账本。状态效果共享字段写入逻辑，签名可同步借用剩余参数。常见状态直接读取类型化字段，少数复杂的非空装备子账本沿用其已有投影。`BattleState.CloneComponentsForPreviewFrom` 直接调用组件 owner。
  - **回归与技能指引**　单位状态回归覆盖等价映射、嵌套状态差异和借用护盾隔离。装备豁免回归检查失败重掷只收集一次候选。铁壁堡垒专项将雷鸣弓夹具改为正式的主手与副手占用，并在 `godot-test-writing` 记录直接构建多槽装备夹具时使用的 API。
  - **协作**　两位 `gpt-5.6-terra` 协作者负责棋盘扫描和豁免/伤害查询切片，一位 `gpt-5.6-luna` 协作者负责签名回归、冻结观察写入和微基准探针。协调端完成集成与串行验证。
- **进展**　实现、配对微基准和聚焦回归完成。临时探针及输出已清理。
- **验证**　`dotnet build magic.csproj -p:MagicEnablePreviewCopyDiagnostics=true -p:UseSharedCompilation=false` 最终零警告、零错误。两轮覆盖 22 项聚焦回归，铁壁堡垒夹具修复和扫描收口后的 8 项复验逐项退出 0。全部回归通过 `--fail-on-output-error --lifecycle-correctness` 验收。受影响范围的 `git diff --check` 通过。
  - **签名微基准**　以 `main` 的 `591bcc57` 签名实现为对照，在同一 Debug 程序集和同一 Godot 进程比较。两种 120 单位夹具每侧预热 8 次，再交替执行 4 批，每批 12 次完整签名。最小单位夹具的中位分配为 70.903 → 1.387 KiB/单位，单次 120 单位签名为 14.705 → 2.030 ms。含护盾、已知技能和状态效果的夹具为 84.903 → 1.409 KiB/单位，17.991 → 3.514 ms。探针退出 0，生命周期正常。这组数据度量签名路径。
  - **6v40 整场配对**　两个种子共 2,551 条有序指令及终局单位摘要一致。平均选招 6.549 → 6.053 ms，分配 1.790 → 1.361 MB/决策，两场合计墙钟 121.936 → 126.921 s。原阵容的显式多段和实际多续算分支样本为零，正式项链夹具的双伤害段补测每侧 240 次，逐目标预期投影一致。[整场与分支补测](../reviews/2026-11-29-battle-ai-p2-preview-performance.md)
  - **命令提交分段复测**　相反版本顺序的两轮 6v40 双种子配对均逐条确认 2,551 条决策和终局一致，四个采样进程退出 0。提交累计减少 3.79 s 和 2.84 s，两段之外减少 0.80 s 和 0.32 s。细探针定位观察刷新和装备防御对账为共同热点。[调用分段与优化优先级](../reviews/2026-11-29-battle-ai-p2-command-submit-profile.md)
  - **位置提交观察刷新去重**　`BattleConcealmentService` 保留首次刷新和脚步，通过位置提交局部检查点在普通可见棋盘的输入不变时省掉装备时效中的重复刷新。隐匿、光环救援、装备救援回归均退出 0。6v40 双种子 2,551 条指令与终局一致，整场刷新 10,350 → 8,319 次，分配 30.883 → 27.270 GB，墙钟 128.624 → 102.454 s。[实现与配对验收](../reviews/2026-11-29-battle-ai-position-observation-refresh.md)
- **剩余事项**　无。

### 2026-11-29 · P3 决策分配与技能预览瘦身

- **任务目标**　接续 [P1 威胁投影与伤害预算](#2026-11-29--p1-行动后威胁投影与伤害预算)，用双种子 6v40 配对测量确认动作组合与同类动作分配的变化，降低中选前的技能预览和提交门禁成本。
- **模块与改动**
  - **配对探针**　`BattleAiDecisionProbe`、`BattleAiDecisionEngine` 与 6v40 基线采集器记录五段决策、分类型调用与候选中选、技能预览子段，以及单独的命令提交。采集器同时固定 Godot 和 `TrueRandomSeedService`。
  - **技能预览**　`BattleCommandPreviewService` 和 `BattleAiPreviewPortBridgeService` 按决策缓存技能可用视图。提交保留前置合法性和装备技能反应校验并跳过后置投影。`BattleSkillPreviewService` 在无临时远程或收网覆盖时复用技能预览的脱离单位，在一般命中预览中按空间反应绑定决定是否构造棋盘分支。
  - **计划与掩护**　`BattleAiRuntimeActionPlan` 在同来源、同脑定义、同单位修订时复用计划，情境相关技能使用原指纹比较。`BattleAiDecisionBindingService` 绑定本次决策的掩护缓存，`BattleAiMoveToRangeActionEvaluator` 在距离超过接敌范围上界时省去威胁技能查询。
  - **协作**　三位 `gpt-5.6-sol` 协作者实现技能预览、动作计划和掩护路径，`gpt-5.6-luna` 起草配对报告校验器。协调端完成探针、快路径边界复核、配对构建和串行验证。
- **进展**　实现、聚焦回归与三侧双种子测量完成。P3 使平均 `decision_wall` 从 8.149 降至 6.522 ms，托管分配从 2.428 降至 1.791 MB/决策，仍高于 600 µs 目标。[配对测量](../reviews/2026-11-29-battle-ai-p3-decision-preview-performance.md)
- **验证**　诊断构建零错误、零警告，18 项聚焦回归逐项退出 0。最终采样构建零错误，出现已有的 `_rootWriteEpoch` 诊断关闭警告。单遍掩护筛选、决策生命周期及命中和装备预览的 5 项补充回归均退出 0。6 项采集工具测试通过。
  - **全场采样**　每侧一场预热和两场实测，三个采集进程均退出 0 且完成正常关闭。P3 前后两个种子的决策数、终局指标和动作分桶计数一致。核对了加载程序集 MVID、SHA-256 与采样前后源码清单。
  - **提交复验**　`d1049c03` 与独立暂存快照的 Git 树一致。快照诊断构建零错误、零警告，补齐本地媒体的导入描述后，动作计划、掩护、统一预期结果、装备首用费用和精准强化五项回归逐项退出 0，六项采集工具测试通过。
- **剩余事项**　无。600 µs 仍为后续性能目标，当前剩余耗时以技能预览和选择阶段为主。

### 2026-11-29 · P1 行动后威胁投影与伤害预算

- **任务目标**　接续[装备绑定与预览写时复制](#2026-11-29--装备能力绑定索引与战斗预览写时复制)，按可达范围和伤害种类减少 AI 预览，保持候选评分、格挡和连续伤害语义。
- **模块与改动**
  - **威胁评分**　`BattleAiScoreService.Projection` 按敌人缓存 `UnitThreatReach`，同一决策按攻击者、防守者和技能复用可达伤害。`Guard`、`BattleResources`、`EquipmentDefense` 与换位投影共用射程元数据，保留各自的距离与时间窗规则。纯控制仍贡献威胁 ID。格挡按需读取逐段物理伤害。
  - **伤害预览**　`BattleDamagePreviewWorkingSet` 对零或一个有效分支省去签名。多个分支延迟归并，直接读取来源、目标、棋盘或根伤害状态时仍能获得已确定的唯一分支。`BattleSkillExpectedOutcomeCalculator` 与 `BattleDamageResolver` 给单伤害段提供预算查询，共用空间反应、伤害结算与豁免规则。多段、MP 虹吸、伤害转化及潜在装备附伤等情形回退完整预览。虹吸对无 MP 容量目标的生命伤害可走预算路径。`ActiveBindingIndex` 发布时记录状态激活的序贯附伤能力，覆盖主伤害反应可能新激活来源的情形。
  - **观测**　`BattleAiDecisionProbe` 与 `AiBenchmarkDecisionEvidence` 增加行动后投影内的耗时、托管分配、冷建档案、距离筛除及估算调用计数。
  - **开发指引**　`battle-ai-engineering` 补记延迟合并后直接读取确定态的检查。对照 `ResolveDamagePreviewCoreSinglePathResolved` 的实际读取与 CoW 测试中四个状态持有者的提升断言验证。`battle-performance-evidence` 补记配对探针须核对早退位置和计数作用域；本次将两侧的计时起点对齐到投影资格检查之后。
- **进展**　生产代码、聚焦回归和配对测量均完成。
- **验证**　`dotnet build magic.csproj -p:MagicEnablePreviewCopyDiagnostics=true` 零警告、零错误。15 项聚焦回归经 `--fail-on-output-error --lifecycle-correctness` 串行执行，逐项退出 0。覆盖射程与缓存失效、守卫逐击伤害、单段与多段预算、CoW 归并、致死拦截、伤害转化、装备附伤、资源 AI、换位、统一预期结果、mutation guard、状态绑定、虹吸与装备定义。多段夹具首次使用了无效寒冰伤害标签，按正式 `freeze` 修正并重跑。
  - **配对测量**　统一探针后，50×50 前 48 个决策的命令采集字段逐条一致。完整决策均值 931.76 → 518.29 ms，每决策分配 301.79 → 141.05 MB，行动后投影累计 19.975 → 0.575 s。6v40 每侧一轮预热、两轮整场实测，决策均值 9.295 → 8.603 ms，两场墙钟累计 144.232 → 142.597 s。比对了双种子、计数、PDB 文档哈希和实际加载程序集。六个成功采样进程均退出 0，生命周期正常。由 `gpt-5.6-luna` 辅助盘点历史冻结副本及日志。[配对结果](../reviews/2026-11-29-battle-ai-p1-threat-budget-performance.md)
- **剩余事项**　无。

### 2026-11-29 · 文档同步与失效旧稿清理

- **任务目标**　根据项目文档审计结果同步现行实现说明，删除已撤回或被明确取代的失效稿，保留可追溯的设计与验收材料。
- **模块与改动**
  - **存档、成长与战斗**　现行说明与 `SaveSchemaVersions`、`UnitProgress`、七职业 `max_rank` 和单位 codec 对齐。更新战斗 runtime 和上下文读集、九种目标索引、套装获取前提以及建卡返回语义。
  - **内容与维护入口**　更新根 README、工具清单、灰烬交界和遭遇内容的 strict JSON 入口。更新 v18.7 修炼规则入口、v16–v17 历史试算、AI 架构方案的阶段现状和动画截图路径。
  - **旧稿**　删除翻滚卸力 v1、霜爆 50% 方案、熔爆 v4、深渊凝视首版及古代帝王首版。25 份旧设计与完成计划移入 `docs/archive/`，另有 3 份历史审查移入 `docs/reviews/`。更新迁移后的相对链接和重构后的战斗源码链接。
  - **审查技能**　`review-godot-design` 的 `build_review_scope.ps1` 现在能识别位于递归 glob 根目录的直接子文件。两位 `gpt-5.6-terra` 协作更新内容入口和职业文档，一位 `gpt-5.6-luna` 审核旧稿引用。
- **进展**　文档更新、归档和失效稿清理完成。
- **验证**　改动范围的 `git diff --check` 通过。复核文档链接和 33 个迁移或删除的源路径。修炼历史试算参数校验通过，包含 9,600 次记账探针。审查技能覆盖递归根文件、嵌套文件、缺失文件、普通通配符和直接路径五项检查，并复测原误报路径。此次只涉及文档和审查辅助脚本，未运行 Godot 回归。
- **剩余事项**　无。

### 2026-11-29 · 装备能力绑定索引与战斗预览写时复制

- **任务目标**　接续[战斗 AI Phase 1 性能验收](#2026-11-28--战斗-ai-phase-1-性能验收)，将活动装备绑定的全目录扫描移到内容发布期，并将伤害与寻路预览的名册读取迁入只读路径。
- **模块与改动**
  - **装备绑定发布**　`BattleRuntimeModule.ContentSync` 一次替换原始定义视图与 `BattleEquipmentAbilityRuntimeService.ActiveBindingIndex`，同步清理借用旧目录的寻路缓存。索引缓存最小反应优先级、ordinal ID、能力和触发器掩码。常规装备从单位已投影的 `StringName` 直接查询，状态绑定仅在单位持有状态时检查。新增可复用列表收集入口，存在性检查命中即返回。状态来源的有效实例键推迟到消费者首次读键时生成。
  - **写时复制**　检定/减伤光环、装备条件、共享事实、指令支援、护卫候选、命令伤害预览及移动查询用只读 API 扫描单位。转移准备、临时生命、护卫拦截和狩猎账本在提交有实际状态变更时获取可写单位。首轮 13 单位回归定位到狩猎进度的空扫描也会私有化整张名册，改为跳过无实际进度分组的单位。
  - **回归**　`run_battle_state_cow_preview_regression.cs` 加入 10 个旁观单位并核对普通伤害、转移和阈值临时生命的私有化范围及根棋盘完整快照。`run_equipment_status_binding_trait_gate_regression.cs` 补最小优先级、ordinal 排序、同数量目录替换和清空的断言。原来直接修改绑定表的测试改走发布入口。
  - **协作**　三个 `gpt-5.6-terra` 协作者分别实现首批 CoW 查询修复、旁观单位回归初稿和测试发布入口迁移，协调端完成索引、调用链扩查、集成及串行验证。
- **进展**　实现和聚焦验证完成。
- **验证**　启用 `MAGIC_PREVIEW_BORROW_DIAGNOSTICS` 与 AI 完整快照诊断构建，零警告、零错误。29 项严格输出及生命周期回归逐项退出 0。外层 PowerShell 汇总曾误读多行输出，逐项复核成功状态后，修正的汇总脚本串行复跑 9 项核心回归并退出 0。13 单位回归中三个场景均保持 `OwnedUnitOverlayCount == 2`，根棋盘完整快照无差异。`git diff --check` 通过。
  - **绑定查询采样**　加载正式发布的 732 条绑定，确认其中 7 条为状态激活。复用列表并逐场景预热 20,000 次后，各采样 100,000 次。空来源为 0.102 µs、0 托管 B/次，单装备绑定为 0.326 µs、0 B/次，装备与状态各一条时为 1.013 µs、80 B/次。临时采样代码已移除。
  - **专项性能验收**　同种子配对完成 6v40 各一轮预热和两轮整场实测，以及 50×50 各 12 个复杂决策的前缀。四个采样进程均退出 0，复核程序集指纹及生命周期。6v40 的 `preview:skill` 累计 31.857 → 14.272 s，分配 5.453 → 2.037 MB/次。50×50 的 `preview:skill` 累计 78.647 → 5.083 s，`BoardFork` 16.727 → 0.250 s，`BranchSignature` 48.945 → 1.322 s。1,356 次 fork 和签名从全部私有化 120 个单位变为 1,296 次私有化 2 个和 60 次私有化 1 个。两个 `gpt-5.6-terra` 协作者准备源码副本和串行启动脚本。本次生产源码保持不变。[性能验收](../reviews/2026-11-29-equipment-binding-preview-cow-performance.md)
  - **50×50 扩展复验**　沿用同一对冻结程序集、探针和双随机源种子 16810，各跑满 48 个决策，均为 25 个常规、23 个复杂单位决策，进程退出 0。两侧的 MVID 和 SHA-256 与初测一致。`preview:skill` 累计耗时 142.319 → 8.776 s，托管分配 19.701 → 1.295 MB/次。`BoardFork` 41.735 → 0.743 s，`BranchSignature` 130.764 → 3.432 s。3,420 次 fork 和签名的私有单位数从全为 120 变成 3,310 次为 2、110 次为 1。[更新后的验收报告](../reviews/2026-11-29-equipment-binding-preview-cow-performance.md)
- **剩余事项**　无。

### 2026-11-28 · 战斗 AI Phase 1 性能验收

- **任务目标**　完成 T1.6 的运行环境记录、正确性回归、生产路径性能采样和绝对 SLA 检查。
- **模块与改动**
  - **运行时探针**　`BattleRuntimeModule.advance` 与 `BattleAiDecisionProbe` 采集完整决策耗时和同边界线程分配字节。导航查询分段计时，`BattleMovementQueryService` 和 `MacroNavigationField` 提供拓扑、距离场和路径结果的实际命中与首查跨步命中。
  - **验收工具与回归**　两个现有 benchmark 输出运行时来源和探针数据。`check_battle_ai_phase1_sla.py` 验证原始报告、实际加载程序集和进程结束，再判定绝对指标。`run_actor_navigation_grid_equivalence_regression.cs` 补强占位释放后的生产跨回合查询，`run_battle_ai_sanitized_view_regression.cs` 覆盖连续决策、观察者隔离及扩容后的复制规模。
  - **择路断言**　`run_ground_aoe_positioning_ai_scenario_regression.cs` 在验证原地面 AOE 行为的同时按后续目的地的实际移动合法性和距离带断言。HEAD 和候选的后续锚点不同，实际移动、选中的施法中心和命中集合一致。
  - **审查记录**　[Phase 1 验收](../reviews/2026-11-28-battle-ai-phase1-acceptance.md)记录口径、择路变化和复跑入口。
  - **威胁投影续查**　[行动后威胁投影性能分析](../reviews/2026-11-28-battle-ai-threat-projection-profile.md)和配套隔离探针细分 `PopulatePostActionThreatProjection` 到 canonical 基础伤害结算、最终装备反应、分支签名和棋盘 fork。性能证据技能补记 `GD.Seed` 与 `TrueRandomSeedService` 需独立固定并复核样本数。探针只在冻结副本内接线。
- **进展**　验证工作完成，T1.6 未达到验收门槛。6v40 完整决策均值 12.005 ms，固定种子的每决策分配增加 51.38%。50×50 原配置完成预热后达 45 分钟上限并返回 124。48 决策的短诊断取得分段和缓存数据。
- **验证**　诊断构建、架构 11 项、内容 CLI、八项聚焦回归及 MoveToRange、Concealment 回归通过。新增首查计数回归、AOE 合同断言和六项绝对门禁工具测试通过。完整 routine/lifecycle 执行 1,047 项，1,028 通过、19 失败，退出 1。参考检出复现 17 项失败，另两项在同一候选诊断构建单独复跑通过。实际 Debug 程序集通过 MVID 和 SHA-256 核验。
  - **正确性回归**　使用 [`tests/run_regression_suite.py`](../../tests/run_regression_suite.py)，传入 `--jobs 1 --fail-on-output-error --lifecycle-correctness`，聚焦运行时额外传 `--pattern`。绝对门禁工具测试使用 [`tests/tooling/test_check_battle_ai_phase1_sla.py`](../../tests/tooling/test_check_battle_ai_phase1_sla.py)。
  - **性能采样**　6v40 和 4v8 使用 [`run_battle_ai_performance_baseline_check.py`](../../tests/battle_runtime/benchmarks/run_battle_ai_performance_baseline_check.py)，分别传 `--scenarios large_6v40 --repeat-count 6` 和 `--scenarios small_4v8 --repeat-count 2`，分配采样传 `--allocation-only`。50×50 使用 Godot headless 执行 [`run_battle_ai_large_scale_50x50_benchmark.cs`](../../tests/battle_runtime/benchmarks/run_battle_ai_large_scale_50x50_benchmark.cs)，短诊断将 `AI_LARGE_BENCH_MAX_AI_TURNS` 设为 48 或 12。续查使用 [`instrument.py`](../reviews/evidence/threat-projection-2026-11-28/instrument.py) 安装隔离探针，并通过 [`check_battle_ai_phase1_sla.py capture`](../../tests/battle_runtime/benchmarks/check_battle_ai_phase1_sla.py) 记录实际程序集和进程退出。
  - **续查验证**　隔离 Debug 构建、两次双种子 4v8 冒烟、50×50 的 48 决策短诊断与 12 决策前缀、6v40 参考与候选五轮完整对照均退出 0。测量程序集和进程退出已核验。48 决策确认投影占时 73.03%，前缀定位到基础伤害结算与最终装备反应。双种子 6v40 每决策分配上涨 59.45%，投影仅占净增量 0.134%。
- **剩余事项**　仍需根据现有测试结果做进一步性能分析。正式 50×50 采样与全量回归零失败结果仍待验证。

### 2026-11-28 · 游戏开始建卡流程与界面优化

- **任务目标**　盘点并优化游戏开始入口（登录壳、世界预设选择）、五阶段角色创建流程（姓名、属性、种族/亚种/出身、年龄、最终确认）与人类开局奇遇呈报的交互流转和视觉呈现，在严格遵守反刷骰草稿、渐进揭示、payload 与回归契约的前提下消除排版缺陷与单向死胡同。
- **模块与改动**
  - **开局入口与世界预设弹窗**　在 `scenes/ui/world_preset_picker_window.tscn` 与 `scripts/ui/WorldPresetPickerWindow.cs` 移除误导性开发备注（“开发验证默认推荐使用测试地图”），将确认按钮由“创建存档”改为“继续建卡”，将双取消统一为顶栏紧凑 `×` 与页脚「返回」，并补充各世界尺度的探索节奏说明；在 `scripts/ui/LoginScreen.cs` 的空闲状态提示中反馈保留中的未完成建卡草稿进度，并在取消世界预设/建卡后恢复主按钮焦点；在 `scripts/ui/UiDisplayLabels.cs` 新增 `ItemDisplayName(...)` 统一本地化武器配套显示名（`iron_dagger` → `铁制匕首`）。
  - **命运之书主题开局奇遇呈报**　新建 `scripts/ui/StartingBoonReceiptOverlay.cs`（复用 `character_creation_theme.tres`）与 `assets/ui/character_creation/boon_receipt_surface.gdshader`，以平滑径向光晕暗墨遮罩与居中仪轨感鎏金呈报卡片替换原有默认灰框 `AcceptDialog`：内置着色器顶部星光光晕与细微星仪同心圆纹、程序绘制双层金边与四角阶梯 L 形花角/上下菱形顶饰、居中 `76×76` 星仪徽章（支持技能实装图标借用及按奖励类型绘制矢量纹章）、居中运势档位胶囊、34px 衬线鎏金奇遇名与类型徽标、`astral_rule.svg` 分隔纹饰、居中叙事正文、带 `◆ 效果说明` 的高对比内嵌框、居中存档归档提示以及鎏金外发光居中主按钮「确认并进入世界」（附键盘提示，自动聚焦并支持 `Enter`/`Space`/`Esc` 确认）；在 `scripts/ui/LoginScreen.cs` 接入该组件并保留已持久化校验门禁。
  - **建卡流程可逆流转与五阶段界面重塑**　在 `scripts/ui/CharacterCreationWindow.cs`、`CharacterCreationWindow.Layout.cs`、`CharacterCreationWindow.Appearance.cs`、`scenes/ui/styles/character_creation_theme.tres` 与 `assets/ui/character_creation/reading_veil.gdshader` 中：新增安全可逆返回按钮（`attribute_back_button`「修改姓名」、`race_back_button`「回看天赋」、`age_back_button`「重选血脉」、`options_back_button`「调整岁月」），回退改名或复核均保留已掷 RAW 与重掷次数且不违背渐进揭示契约；姓名页新增「随机姓名」按钮与 `0 / 24` 字数计数；属性页移除固定 `700px` 宽限制（改为全宽 `ExpandFill` 消除 1080p/4K 右侧留白与 720p 溢出隐患），紧致整合角色名、六维总和与「重置下限」单行元信息条，每行嵌入 4–14 比例色条，重开活跃草稿保留预期下限，优化主/次/禁用按钮视觉层级与运势提示框，调整 `reading_veil.gdshader` 过渡区并改用各卷独立眉标消除「命运之书」重复；种族页约束下拉宽度、以项目符号消除特性双标点 `。；` 并新增实时「当前血脉属性影响」预览卡；年龄页精简重复阶段行并增加单阶段种族启程说明；最终确认页重排为「双栏角色档案（身份脉络 + 最终属性）」首屏置顶、「命运转折」三选一奇遇卡片紧随其下并升级奖励徽章与中文武器展示。同步更新 `docs/design/ui/character_creation_presentation.md`。
  - **回归扩展与实机预览**　更新 `tests/world_map/ui/capture_human_starting_boon_creation_preview.cs` 适配 `StartingBoonReceiptOverlay` 并扩展至世界预设弹窗与建卡全五阶段 720p/1080p/4K 截图采集；在 `tests/world_map/ui/run_character_creation_window_payload_regression.cs` 新增可逆回退不消耗重掷回归；在 `tests/world_map/ui/run_human_starting_boon_creation_draft_regression.cs` 新增下限保留与重置、`StartingBoonReceiptOverlay` 持久化门禁与键盘确认、以及 R=1 奇遇卡中文武器名回归。
  - **协作**　使用 Swarm 模式并行推进：`contract-auditor`、`visual-auditor`（Gemini 4 Neon Medium）、`login-receipt-dev`、`creation-ui-dev`（Gemini 4 Neon High）与 `test-verify`（Gemini 4 Neon Medium）；协调端负责基线与交付实机逐图核验、契约边界裁定与汇总落档。
- **进展**　已完成。
- **验证**
  - `dotnet build magic.csproj -v minimal`：退出码 0（0 警告、0 错误）。
  - `python tests/run_regression_suite.py --fail-on-output-error --lifecycle-correctness`：10 项聚焦无头回归全部 PASS（退出码 0、0 引擎错误、0 生命周期失败），覆盖 `run_login_shell_flow_regression.cs`、`run_character_creation_window_payload_regression.cs`、`run_human_starting_boon_creation_draft_regression.cs`、`run_elf_creation_window_regression.cs`、`run_half_giant_creation_window_regression.cs`、`run_orc_creation_window_regression.cs`、`run_character_creation_service_regression.cs`、`run_starting_boon_creation_regression.cs`、`run_starting_boon_state_regression.cs` 与 `run_human_starting_boon_content_regression.cs`。
  - 原生 Vulkan Forward+（`godot_console.exe`，隔离 `%TEMP%` 用户数据）运行 `capture_human_starting_boon_creation_preview.cs`：PASS（退出码 0、0 生命周期失败），协调端已逐张核查世界预设弹窗、姓名、属性（720p/4K）、种族、年龄、最终确认（R=0 档案置顶 / R=1 奇遇卡中文武器）与开局奇遇呈报（720p/4K）共 10 张关键实机截图，排版清晰、无裁切溢出；临时隔离用户数据目录已清理，仓库内无媒体或临时文件残留。
  - `git diff --check` 通过。
- **剩余事项**　无。

### 2026-11-28 · 战斗寻路缓存修复与生产 AI 距离带接线

- **任务目标**　修复宏拓扑达到容量上限后单位导航网格引用已释放位面，以及占位变化后宏距离场复用旧目标集合。将生产 AI 的普通距离带查询接入有界跨回合寻路。消除隐匿观察和伤害预览随无关单位增加触发的单位写时复制，保留观察规则与分支隔离。
- **模块与改动**
  - **宏导航缓存**　`MacroNavigationField` 释放宏拓扑前通知 `BattleMovementQueryService` 清理借用其位面的单位导航网格，随后查询按需重建。距离场在同一个目标范围下核对实际目标格集合，成员变化时替换旧场并归还缓冲区，集合仅改变顺序时复用。
  - **回归**　在 `tests/battle_runtime/runtime/run_actor_navigation_grid_equivalence_regression.cs` 覆盖第 33 种移动特性触发拓扑淘汰后的重复查询、阻挡单位移开后热冷距离一致，以及目标格重排时的缓存命中。回归初稿由 `gpt-5.6-terra` 编写，协调端集成及串行验证。
  - **生产 AI 距离带**　`BattleAiSanitizedNavBridge` 和 `BattleAiMoveToRangeCandidateEvaluator` 经 `BattleMovementQueryService` 启用 `ActorNavigationGrid` 的跨回合 A*，限定最多展开 384 个节点。同估价优先靠近目标的节点。远端规划才施加友军拥挤代价。候选保留当前回合预算内可站立的截断落点，同一个落点继续按原排序选代表路径。超预算保留已找到的候选并标记未完成搜索。Phase、自定义步耗及虚拟占位继续使用各自查询规则。更新 `docs/design/battle/runtime_module.md`。
  - **生产接线路径回归**　`run_move_to_range_progress_regression.cs` 通过两种生产评估模式证明进入有界搜索并在友军前合法落脚。`run_movement_query_contract_matrix_regression.cs` 验证单节点预算、50×50 对角线、两种查询的缓存隔离与 Phase 规则。回归初稿由 `gpt-5.6-terra` 编写。
  - **隐匿观察预览**　`BattleObservationRules` 在裁剪名册前冻结保留单位的阵营观察结果。`BattleState.PreviewBacking` 让分支共用借用单位的不可变观察数据，写入、显式克隆或完整复制时将对应数据带入单位。分支签名比较观察结果并保持未修改单位的只读借用。隐藏名册和占位仍裁剪，烟雾、黑暗与照明按原规则保留。
  - **伤害与移动预览**　`BattleRootDamageCommandState` 只读收集命令起始状态与职业死亡序号。移动预览的观察扫描、借机提示和装备移动费用光环查询也使用只读访问，避免后续把整支名册物化。`gpt-5.6-terra` 分别负责伤害快照修改及反向察觉测试初稿，协调端集成和验证。
- **进展**　两处缓存正确性修复、生产 AI 距离带接线和隐匿预览性能修复均已完成。
- **验证**　旧实现构建成功，新增用例复现热距离 `2` 对冷距离 `0`、重查旧单位抛出 `ObjectDisposedException`，测试退出 `1`。修复后 `dotnet build magic.csproj` 退出 `0`，零警告零错误。导航等价、移动查询三项、寻路不变量、Phase 拦截、接近射程和隐匿视图共八项聚焦回归启用严格输出及生命周期检查，全部退出 `0`。改动路径的 `git diff --check` 通过。
- **复测**　按用户要求在当前工作树再次构建并串行运行同一组八项聚焦回归。构建零警告零错误，八项均通过严格输出及生命周期检查，退出 `0`。
- **缓存复测**　在当前工作树再次构建并串行运行同一组八项聚焦回归。构建零警告零错误，八项均通过严格输出及生命周期检查，退出 `0`。
- **接线验证**　标准构建因并行界面改动遗留的 `capture_human_starting_boon_creation_preview.cs:209` 参数类型不匹配而退出 `1`。通过 MSBuild 参数仅排除该截图脚本后构建退出 `0`，零警告零错误。串行执行 MoveToRange 进展及地形费用、移动查询矩阵及 typed 结果、Phase 拦截、导航等价、移动查询生命周期、隐匿、AI 决策生命周期和 mutation guard 共十项聚焦回归，严格输出及生命周期检查全部通过，退出 `0`。
- **隐匿预览复测**　用原诊断脚本在固定 12×12 棋盘，分别增设 0、12、36 个无关单位，交叉开启和关闭隐匿。每场景热身一次并重复三次，结果一致。开启隐匿时观察视图单位写时复制从 `3/15/39` 降为 `0/0/0`，分叉从 `2/14/38` 降为 `1/1/1`，伤害工作集从 `2/14/38` 降为 `2/2/2`，传入已有伤害根时结果相同。未开启隐匿时默认伤害工作集从 `3/15/39` 降为 `2/2/2`。六个场景的移动阶段单位复制均为 0，格子复制与原基线一致。诊断构建及探针退出码均为 0。隐匿、观察感知、照明、伏击、AI 隐匿视图与 mutation guard、CoW 分支、默认伤害命令根/致死分支、移动费用和装备移动等共 15 项聚焦回归均通过严格输出和生命周期检查，退出码为 0。
- **标准构建**　复测后恢复默认构建配置，`dotnet build magic.csproj -v minimal` 退出 0，零警告零错误。
- **剩余事项**　无。

### 2026-11-28 · 人物管理职业界面美化与可晋升职业显式展示

- **任务目标**　美化人物管理窗口（`PartyManagementWindow`）的「职业」页签，并明确展示当前已触发、满足晋升条件的全部职业（包括尚未就职的 0→1 阶新职业与已就职的 N→N+1 阶进阶职业）及其触发技能与收益预览。
- **模块与改动**
  - **可晋升职业 detached 快照投影**　在 `scripts/systems/game_runtime/PartyManagementViewData.cs` 新增不可变 DTO `PartyPromotionTriggerPreview` 与 `PartyPromotionReadyProfessionSnapshot`，并在 `PartyManagementMemberView` 扩展可选属性 `PromotionReadyProfessions`（保持既有构造签名与 `PromotionOfferCount` 兼容）；在 `scripts/systems/progression/CharacterManagementModule.PartyPresentation.cs` 复用单次 `GetPromotionOffers(memberId)` 调用按职业聚合投影触发技能、目标阶位、种族/职业生命骰、下阶授予技能及新解锁/升级的职业特性摘要；同步更新 `docs/design/ui/party_management_data_boundary.md`。
  - **职业页签 Chronicle 美化与置顶可晋升区块**　在 `scripts/ui/components/PartyUiStyleFactory.cs` 新增通用样式组件 `CreateAccentRecessStyle`、`CreateBannerStyle` 与 `CreateProfessionCrestBox`；新建 `scripts/ui/PartyManagementWindow.VisualTabs.Professions.cs` 并从 `scripts/ui/PartyManagementWindow.VisualTabs.cs` 迁移重构 `BuildProfessionsVisualTab`，采用基于 `ProfessionDefinition` 属性（基础攻击成长/生命骰）的通用纹章配色与严格 `MouseFilter` 滚轮卫生，包含顶部 3 列 KPI 概览条（`ProfessionSummaryBanner` + 直达按钮）、置顶高亮的「当前可晋升职业」区块（`PromotionReadySection`，0 阶首升同样可见，展示新职/进阶徽章、已达门槛触发技能芯片与 Tooltip、人物等级/生命骰/授予技能/下阶特性预览及直达晋升按钮）、以及美化后的「已就职职业」卡片（`48×48` 职业纹章、20 阶进度条、可晋升联标、职业特性卡、下阶条件进度条、核心/授予技能等级标签与晋升历程时间线）；在 `scripts/ui/PartyManagementWindow.cs` 为顶部英雄横幅新增 `HeroPromotionReadyBadge` 徽章，并在隐藏文本镜像 `professions_label` 前置「当前可晋升职业」摘要以保持既有文本契约。
  - **回归验证**　新增 `tests/world_map/ui/run_party_professions_ui_regression.cs`（覆盖 0 阶多新职业触发、混合已就职进阶+新职触发+未就绪职业、空态切人、720p/1080p 视口约束与 `MouseFilter` 卫生、晋升信号发射及原生 Vulkan 720p/4K 截图与真实滚轮），并扩展 `tests/progression/core/run_party_management_capture_regression.cs` 验证 `PromotionReadyProfessions` 的 detached 隔离与重捕获同步。
  - **协作**　使用 Swarm 模式并行推进：`snapshot-dev`（Gemini 4 Neon High）、`profession-ui`（Gemini 4 Neon High）与 `test-verify`（Gemini 4 Neon Medium）；协调端负责契约对齐、串行构建、无头套回归与 720p/4K 原生实机逐图验收。
- **进展**　已完成。
- **验证**
  - `dotnet build magic.csproj -v minimal`：退出码 0（0 警告、0 错误，含 `Magic.ArchitectureAnalyzers` 与 13 份契约检查）。
  - `python tests/run_regression_suite.py --fail-on-output-error --lifecycle-correctness`：10 项聚焦无头回归全部 PASS（退出码 0、0 引擎错误、`failures=0`），包括 `tests/world_map/ui/run_party*` 全部 7 项（含新增 `run_party_professions_ui_regression.cs`）、`run_party_management_capture_regression.cs`、`run_promotion_window_flow_regression.cs` 与 `run_chronicle_window_presentation_regression.cs`。
  - 原生 Vulkan 1.4.341 Forward+（`godot_console.exe`，隔离 `%TEMP%` 用户数据）运行 `run_party_professions_ui_regression.cs`：PASS（退出码 0、0 引擎错误、`failures=0`），已人工逐张核查 1280×720（0 阶新职业触发、混合态顶部、真实滚轮滚至已就职职业与晋升历程）与 3840×2160（4K 原生混合态双可晋升职业同屏展示）共 4 张实机截图，排版清晰、无裁切溢出；临时隔离用户数据目录已清理，仓库内无未忽略媒体或临时文件残留。
  - `git diff --check` 通过。
- **剩余事项**　无。

### 2026-11-28 · 仓库单件套装完整信息展示与滚轮支持

- **任务目标**　在共享仓库界面（`PartyWarehouseWindow` / `PartyWarehouseItemTooltipPanel`）中，参考人物管理界面的装备信息结构化卡片展示逻辑，即使仓库内仅有单件套装装备且未穿戴，悬停时也完整展示该装备词条与所属套装的全部信息（套装总览、全部成员清单及全部档位阈值，不折叠），超长时通过共享滚动容器支持鼠标滚轮浏览。
- **模块与改动**
  - **仓库快照与装备/套装投影**　在 `scripts/systems/inventory/WarehouseInventoryEntry.cs` 与 `scripts/systems/inventory/PartyWarehouseService.cs` 保留 detached `EquipmentInstanceState`；新增 `scripts/systems/game_runtime/EquipmentDisplayProjection.cs` 统一武器伤害/特性、防具敏捷上限、属性修正、固有特性、随机词条与按单件反查全部所属 `GearSetDefinition`（含全成员清单与按件数升序排列的全部阈值）的纯 C# 投影逻辑；在 `scripts/systems/game_runtime/IGameRuntimeWarehousePort.cs` 新增 detached 不可变 DTO（`WarehouseEquipmentDetailsSnapshot`、`WarehouseGearSetSnapshot` 等）并挂接至 `WarehouseInventoryEntrySnapshot`；在 `scripts/systems/game_runtime/GameRuntimeFacade.WarehousePort.cs` 捕获仓库快照时填充上述明细与套装信息（仍保留 `Description` 与现有纯文本兼容）；在 `scripts/systems/game_runtime/WarehouseWindowData.cs` 的 `BuildSnapshotPlain()` 追加 `gear_sets` 单向投影。
  - **仓库悬浮提示与套装卡片样式**　在 `scripts/ui/components/ItemSlotVisualData.cs` 新增 `ItemTooltipEntryTone.GearSet` 与 `ItemTooltipEntryTone.GearSetThreshold`；在 `scripts/ui/components/ItemTooltipPanel.cs` 补充对应 Chronicle 配色，优化长卡片徽章宽度测算、`BodyScroll` 扣除滚动条基高及 `BodyScroll`/`VScrollBar` 的 `MouseEntered` 悬停宽限取消；在 `scripts/ui/PartyWarehouseItemTooltipPanel.cs` 按人物管理界面装备悬停逻辑渲染武器/防具/属性/固有特性/随机词条/去重装备效果卡及完整 `套装` 总览卡（标注当前/在库部件与 `仓库 X/N`）和全部 `N件套` 阈值卡（含必需件标注与空说明回退），结构化条目存在时隐藏纯文本 `DescriptionLabel`，无结构化数据时保持既有合成条目兼容；在 `scripts/ui/PartyWarehouseWindow.cs` 清理冗余的 `MouseFilter = Ignore` 初始化。
  - **回归验证**　扩展 `tests/warehouse/run_party_warehouse_window_schema_regression.cs`，新增真实 `GameRuntimeFacade` 零穿戴单件套装投影（`armor_phoenix_rebirth_body` 10件 3/5/7/10 档与 `armor_plague_doctor_head` 必需件标注）、双固定特性+随机词条（`armor_dragon_scale_head`）与非套装武器（`ash_longbow`）隔离、720p/4K 超长滚轮与 `E2eInputDriver` 真实指针交接及底层 `slot_scroll` 防穿透，以及原生 720p/4K 截图验收分支。
  - **协作**　使用 Swarm 模式并行推进：`runtime-snapshot`（Gemini 4 Neon High）、`warehouse-ui`（Gemini 4 Neon High）与 `test-verify`（Gemini 4 Neon Medium）；协调端负责契约对齐、集成修剪、串行构建、无头套回归与 720p/4K 原生实机逐图验收。
- **进展**　已完成。
- **验证**
  - `dotnet build magic.csproj -v minimal`：退出码 0（0 警告、0 错误，含 `Magic.ArchitectureAnalyzers` 与 13 份契约检查）。
  - `python tests/run_regression_suite.py --fail-on-output-error --lifecycle-correctness`：13 项聚焦无头回归全部 PASS（退出码 0、0 引擎错误、`failures=0`），包括 `tests/warehouse/*` 全部 10 项、`run_party_equipment_slots_ui_regression.cs`、`run_settlement_shop_window_schema_regression.cs` 与 `run_battle_loot_settlement_window_schema_regression.cs`。
  - 原生 Vulkan 1.4 Forward+（`godot_console.exe`，隔离 `%TEMP%` 用户数据）运行 `run_party_warehouse_window_schema_regression.cs`：PASS（退出码 0、0 引擎错误、`failures=0`），人工逐张核查 1280×720（凤凰板甲顶部/滚轮底部、瘟疫医生面具必需件）与 3840×2160（顶部/滚轮底部）共 5 张实机截图，完整展示 10 件成员与全部档位、固定页脚提示“滚轮查看完整内容”、无裁切或穿透滚动。
  - `git diff --check` 通过；临时隔离用户数据目录已清理，仓库内无未忽略媒体或临时文件残留。
- **剩余事项**　无。

### 2026-11-28 · 长物品提示框滚动与悬停交接修复

- **任务目标**　修复未提交 UI 美化代码中长装备词条撑出提示框及屏幕的问题，并展示修复后的原生 720p、4K 效果。
- **模块与改动**
  - **共享提示框**　`scripts/ui/components/ItemTooltipPanel.cs` 将数值、提示块、词条和说明统一放入限高滚动正文，标题与底部提示固定；预留滚动条宽度，展开宽度后刷新 RichTextLabel 排版高度，使中短说明维持自然尺寸。增加 150ms 悬停离开宽限，使用 GUI 实际命中控件判定提示框/锚点归属，处理滚动区与滚动条的离开信号；切换物品重置滚动与待关闭状态，锚点失效清理，滚轮到底也不传给底层页面。
  - **调用接线**　`PartyManagementWindow.VisualTabs.GearAndRecords.cs`、`PartyWarehouseWindow.cs`、`PartyWarehouseItemTooltipPanel.cs`、`ShopWindow.cs`、`BattleLootSettlementWindow.cs` 传入来源控件并区分悬停离开与立即关闭。
  - **回归与文档**　扩展 `tests/world_map/ui/run_party_equipment_slots_ui_regression.cs` 与 `tests/warehouse/run_party_warehouse_window_schema_regression.cs`，移除旧截断断言，覆盖正式内容“噬忆血蔓”“龙鳞之斧”、超长纯文本、正文末尾可达、固定页脚、切换滚动复位及旧关闭请求失效；原生分支增加鼠标移入/移出、滚动到底和底层页面不动的断言。更新 `docs/design/ui/party_management_data_boundary.md`。由 `gpt-5.6-terra` 完成调用接线、`gpt-5.6-sol` 完成测试扩展及独立只读复核；协调端实现组件并串行执行验证。
- **进展**　修复与验收已完成，保留用户要求展示的 720p 顶部/底部及 4K 原生截图；临时目录清理被自动审批策略拦截。
- **验证**
  - `dotnet build magic.csproj -v minimal`：最终退出 0，0 警告、0 错误。
  - 4 项聚焦 headless 回归：`run_party_equipment_slots_ui_regression.cs`、`run_party_warehouse_window_schema_regression.cs`、`run_settlement_shop_window_schema_regression.cs`、`run_battle_loot_settlement_window_schema_regression.cs` 均 PASS、退出 0，启用 `--fail-on-output-error --lifecycle-correctness`，无生命周期失败。未运行全量回归。
  - 隔离用户目录的原生 Vulkan Forward+ 运行装备 UI runner：退出 0，0 引擎错误、0 生命周期失败；检查了实际 1280×720、3840×2160 截图，长词条末尾与页脚均可读，指针交接、额外滚轮不冒泡与离开后关闭全部通过。
  - 聚焦 `git diff --check` 通过；未新增仓库内截图、日志或临时脚本。本次技能使用未发现需要修改共享指引的缺陷。
- **剩余事项**　修复无待办。已核对绝对路径、目录内无重解析点，并验证三张最终截图复制后的 SHA-256 一致；但清理 `%TEMP%/magic-animation/tipfix-1128` 的 `Remove-Item -LiteralPath ... -Recurse -Force` 被自动审批拒绝（仅返回 `blocked by policy`），目录内临时捕获、日志与隔离用户数据仍保留，待允许清理后删除。

### 2026-11-28 · 人物修炼界面功法独立图标与视觉层级升级

- **任务目标**　接续[实装人物修炼模块功法切换与自由拓印槽交互界面](#2026-11-27--实装人物修炼模块功法切换与自由拓印槽交互界面)，为人物修炼界面的全部功法补齐独立 RPG 技能图标（替代此前共用的 `basic_meditation` 占位图标），并重排修炼区块视觉层级，使主修功法、核心数值与已学功法差异不再被纯文本淹没。
- **模块与改动**
  - **16 张独立功法图标与资产注册**　按项目技能图标画风（粗黑轮廓、几何棱面银灰材质、克制魔力/斗气高光、`#F3F1EB` 暖白底）在 `assets/main/battle/skills/` 落地 16 张 1024×1024 无损 PNG（磁盘媒体，不入库）及对应 `process/size_limit=256` 的 `.png.import` 元数据：7 门冥想功法（`meditation_single_flame`、`meditation_deep_reservoir`、`meditation_clear_stream`、`meditation_ordered_mind`、`meditation_returning_tide`、`meditation_unified_mind`、`meditation_boundless_vault`）、8 门斗气功法（`basic_cultivation`、`cultivation_quick_breath`、`cultivation_tempered_breath`、`cultivation_flowing_breath`、`cultivation_inner_furnace`、`cultivation_returning_breath`、`cultivation_unbroken_cycle`、`cultivation_mountain_sea`）与 `aura_activation`；更新 `data/configs/engine_assets/engine_asset_catalog.tres` 注册全部 16 条 `TextureEntry_*` 资产（`load_steps=1240`），并更新 `data/configs/json/skills/practice_methods.json` 将全部 16 条 `icon_id` 指向各自独立资产 ID（连同既有 `basic_meditation` 共 17 项唯一图标）。
  - **修炼快照与人物界面图标化层级重构**　在 `scripts/systems/progression/PracticeGrowthService.Settlement.cs` 为 `PracticeTrackSnapshot` 与 `PracticeMethodCandidateSnapshot` 补充 `IconId`、`Description` 投影；在 `scripts/ui/components/PartyUiStyleFactory.cs` 新增紧凑标签构建器 `CreateCompactPill`；在 `scripts/ui/PartyManagementWindow.VisualTabs.cs` 重构双轨修炼卡片（`BuildPracticeTrackCard`）与已学功法条目（`BuildPracticeMethodCandidateRow`）：主修头部新增 `56×56` 边框图标（`PracticeTrackIcon_{trackKey}`）、轨道徽章、17px 亮金功法名、等级/品阶胶囊及主辅属性与本命摘要，将核心数值收拢为 22px 可用池进度条与等高 3 列 KPI 卡片（`PracticeStatTile_{trackKey}_capacity` / `recovery` / `work`）；同轨已学功法升级为 `44×44` 图标框（`PracticeMethodIcon_{trackKey}_{skillId}`，主修金框、其余按品阶着色）+ 属性/功量/回复（>100% 翠绿、<100% 琥珀）/本命彩色微标签 + 右侧「当前主修」/「设为主修」操作区与完整悬浮提示，同时精简槽位标题层级并保持全部既有节点名、信号、`MouseFilter` 规范与隐藏 `attributes_label` 镜像不变。
  - **回归扩展**　更新 `tests/world_map/ui/run_party_practice_switching_ui_regression.cs`，新增 `CheckPracticeIconCatalogCompleteness()` 校验 16 门功法与 `aura_activation` 的 17 个唯一 `IconId`，并在测试夹具中扩充至双轨各 3 门功法（含终极/高阶），断言 `PracticeTrackIcon_*`、`PracticeMethodIcon_*` 均渲染非空且互异的 `Texture2D`、换法后主修图标即时同步，以及 `PracticeTrackHero_*` / `PracticeStatTile_*` 节点完整存在。
  - **协作**　使用 Swarm 模式并行推进：`icons-mp`（Gemini 4 Neon Medium）、`icons-aura`（Gemini 4 Neon Medium）、`ui-redesign`（Gemini 4 Neon High）与 `test-verify`（Gemini 4 Neon Medium）；协调端负责调用 `image-generator` 并行出图与逐张质检、注册 `engine_asset_catalog.tres` / `practice_methods.json`、执行 `size_limit=256` 导入、串行构建与无头/原生 720p & 4K 实机复核。
- **进展**　已完成。
- **验证**
  - `dotnet build magic.csproj -v minimal`：退出码 0（0 警告、0 错误，含 `Magic.ArchitectureAnalyzers` 与 13 份契约检查）。
  - `godot_console.exe --headless --path . --import`：16 张新功法图标完成 `process/size_limit=256` 重导入。
  - `python tests/run_regression_suite.py --fail-on-output-error --lifecycle-correctness`：9 项聚焦无头回归全部 PASS（退出码 0、0 引擎错误、`failures=0`），包括 `run_party_practice_switching_ui_regression.cs`、`run_party_character_details_regression.cs`、`run_party_equipment_slots_ui_regression.cs`、`run_party_exploration_tools_regression.cs`、`run_party_management_refresh_regression.cs`、`run_party_management_window_regression.cs`、`run_settlement_practice_regression.cs`、`run_chronicle_window_presentation_regression.cs`、`run_party_management_capture_regression.cs`。
  - 原生 Vulkan Forward+（`godot_console.exe`，隔离 `%TEMP%` 用户数据）运行 `run_party_practice_switching_ui_regression.cs`：PASS（退出码 0、0 引擎错误、`failures=0`），已人工逐张核查 1280×720 与 3840×2160 换法前、换法后与自由槽拓印后实机截图（6 枚功法独立图标清晰、KPI 与标签层级分明、无裁切溢出）；临时生成图与隔离 `%TEMP%` 目录已清理，仓库内无未忽略媒体或临时文件残留。
- **剩余事项**　无。

### 2026-11-27 · 实装人物修炼模块功法切换与自由拓印槽交互界面

- **任务目标**　排查人物修炼模块功法切换现状，在人物管理窗口（`PartyManagementWindow`）实装安全据点内的主修功法切换与自由拓印槽配置交互界面，并打通 detached 视图投影、正式事务提交与原生 720p/4K 实机验证。
- **模块与改动**
  - **修炼规则与 detached 视图投影**　在 `scripts/systems/progression/PracticeGrowthService.Settlement.cs` 新增 `PracticeMethodCandidateSnapshot`、`PracticeAffixOptionSnapshot`，扩展 `PracticeSlotSnapshot.AllowedOverrides` 与 `PracticeTrackSnapshot` 的 `LearnedMethods`、`ComprehendedAffixes`、`SwitchAttunementSteps`（将 `ResolveSwitchAttunementSteps` 下沉至 `PracticeGrowthService` 作为单一规则源，并复用 `PracticeSlotRules.ValidateSlotOverride` 过滤自由槽合法覆写候选）；同步更新 `scripts/systems/progression/CharacterManagementModule.Practice.cs` 消费该单一出处。在 `scripts/systems/game_runtime/PartyManagementViewData.cs` 新增 detached `PartyPracticeManagementContext` 挂接于 `PartyManagementViewData.PracticeManagement`。
  - **运行时事务命令与场景接线**　在 `scripts/systems/game_runtime/GameRuntimeFacade.Practice.cs` 新增 `CapturePartyPracticeManagementContext()`、`CommandPartySwitchPracticeMethodTyped(...)`、`CommandPartyConfigurePracticeSlotTyped(...)`；在 `scripts/systems/game_runtime/GameRuntimeSettlementCommandHandler.cs` 新增人物管理入口的同事务换法/改槽命令（由后端按脚下坐标重新校验可见安全据点、非战斗、弹窗类型、无待领奖励与存活在队，持久化失败完整回滚，同时保留既有 `CommandSwitchPracticeMethodTyped` / `CommandConfigurePracticeSlotTyped` 据点门禁不变）；在 `scripts/systems/game_runtime/WorldMapRuntimeProxy.cs` 与 `scripts/systems/game_runtime/WorldMapSystem.cs` 接通上下文捕获、命令转发与 `practice_method_switch_requested` / `practice_slot_configure_requested` 信号及操作反馈刷新。
  - **人物管理修炼工作台 UI**　在 `scripts/ui/PartyManagementWindow.cs` 新增换法/配槽信号、`SetPracticeFeedback` 与安全延迟分发 `DeferPracticeUiAction`；在 `scripts/ui/PartyManagementWindow.VisualTabs.cs` 升级「属性」页「修炼 · 六维容器与拓印词条」区块，新增安全据点状态条（`PracticeLocationBanner`）、操作反馈横幅（`PracticeFeedbackBanner`）、双轨「同轨已学功法」卡片与一键「设为主修」按钮（附切法调息步数与禁用原因 Tooltip）、已解锁自由槽 Chronicle 风格下拉拓印选择器（`PracticeSlotOption_*`，含恢复功法原配项）以及底部「个人已领悟词条库」胶囊流（秘传亮金高亮）；保留 9 页签索引与隐藏 `attributes_label` 文本镜像。同步更新 `docs/design/progression/practice_growth.md` 与 `docs/design/ui/party_management_data_boundary.md`。
  - **新增回归**　新增 `tests/world_map/ui/run_party_practice_switching_ui_regression.cs`，覆盖野外禁用态/据点启用态/延迟信号发射、真实 `GameRuntimeFacade` 换法调息/自由槽覆写与恢复/野外拒绝/持久化失败回滚，以及原生 Vulkan 720p 与 4K 点击换法与自由槽拓印实机截图。
  - **协作**　使用 Swarm 模式并行推进：`runtime-dev`（Gemini 4 Neon High）、`ui-dev`（Gemini 4 Neon High）与 `test-dev`（Gemini 4 Neon Medium）；协调端负责契约对齐、架构分层修正、串行构建、无头套回归与 720p/4K 截图逐帧验收。
- **进展**　已完成。
- **验证**
  - `dotnet build magic.csproj -v minimal`：退出码 0（0 警告、0 错误，含 `Magic.ArchitectureAnalyzers` 检查）。
  - `python tests/run_regression_suite.py --fail-on-output-error --lifecycle-correctness`：9 项聚焦无头回归全部 PASS（退出码 0、0 引擎错误、`failures=0`），包括 `run_party_practice_switching_ui_regression.cs`、`run_settlement_practice_regression.cs`、`run_party_character_details_regression.cs`、`run_party_equipment_slots_ui_regression.cs`、`run_party_exploration_tools_regression.cs`、`run_party_management_refresh_regression.cs`、`run_party_management_window_regression.cs`、`run_party_management_capture_regression.cs`、`run_chronicle_window_presentation_regression.cs`。
  - 原生 Vulkan Forward+（`godot_console.exe`，隔离 `%TEMP%` 用户数据）运行 `run_party_practice_switching_ui_regression.cs`：PASS（退出码 0、0 引擎错误、`failures=0`），已人工逐张核查 1280×720 与 3840×2160 换法前、换法后、自由槽拓印覆写后共 5 张实机截图；临时隔离目录已清理，仓库内无媒体或临时文件残留。
- **剩余事项**　无。

### 2026-11-27 · 人物管理界面装备效果改为独立词条悬停展示（移除静态详情框与内嵌仓库区）

- **任务目标**　接续[美化人物管理界面并实装 12 槽位可见装备栏与仓库直换](#2026-11-27--美化人物管理界面并实装-12-槽位可见装备栏与仓库直换)，移除人物管理界面装备页的静态装备信息方框与内嵌「仓库可替换装备」区（换装统一走「打开仓库」），并将每条属性、每个固有特性、每个随机词条与多段装备效果以独立词条卡片在鼠标悬停时展示。
- **模块与改动**
  - **共享悬浮提示独立词条卡片**　在 `scripts/ui/components/ItemSlotVisualData.cs` 新增 `ItemTooltipEntryTone`（`Stat` / `FixedTrait` / `RandomAffix` / `EffectNote`）、`ItemTooltipEntryData` 与 `ItemTooltipData.Entries`；在 `scripts/ui/components/ItemTooltipPanel.cs` 新增 `EntriesSection`，为每条词条渲染独立带 3px 左侧色条与类别徽章（`属性` / `防具` / `武器伤害` / `固有特性` / `随机词条` / `装备效果`）的 `TooltipEntry_*` 卡片，并在 `Entries` 非空且 `Description` 为空时隐藏纯文本段落，同时完全兼容既有仓库/商店/战利品弹窗。
  - **人物管理装备页精简与数据边界回正**　在 `scripts/ui/PartyManagementWindow.VisualTabs.GearAndRecords.cs` 移除静态详情框（`SelectedSlotInspector`）、内嵌仓库替换区（`WarehouseReplacementDrawer`）及槽位 `+N` 仓库角标；在 12 槽位面板右侧 `EquipmentBoardSummary` 收拢紧凑操作行（可悬停当前装备芯片 + `卸下` + `打开仓库`，或联动占用快捷操作）；新增 `BuildEquipmentTooltipEntries` 将装备的武器/防具项、每条属性修正、每个固定特性、每个随机词条与分号拆分的多段效果分别映射为独立词条卡片；同步在 `scripts/ui/PartyManagementWindow.VisualTabs.cs`、`scripts/ui/PartyManagementWindow.cs`、`scripts/systems/game_runtime/PartyManagementViewData.cs`、`scripts/systems/game_runtime/WorldMapSystem.cs` 及 `docs/design/ui/party_management_data_boundary.md` 移除多余的 `WarehouseEquipmentInstances` / `equip_from_warehouse_requested` 桥接，保留概览页装备芯片悬停与隐藏 `equipment_label` 文本镜像。
  - **回归测试**　更新 `tests/world_map/ui/run_party_equipment_slots_ui_regression.cs`，断言 `SelectedSlotInspector` 与 `WarehouseReplacementDrawer` 均不存在、`EquipmentOpenWarehouseButton` 触发 `warehouse_requested`、`UnequipSlotButton_*` 闭环卸装回库，并用双固定特性龙鳞头盔、多属性/多效果/双随机词条烈焰法袍、武器/联动副手/空置槽位与概览芯片验证 `EntriesSection` 独立词条卡片，以及 720p / 4K 原生实机截图。
  - **协作**　使用 Swarm 模式并行推进：首轮 `ui-dev` / `test-dev`，次轮 `tooltip-dev`（Gemini 4 Neon High）、`party-ui-dev`（Gemini 4 Neon High）与 `test-dev-2`（Gemini 4 Neon Medium）；协调端负责需求确认、集成、串行构建与无头/4K 实机验收。
- **进展**　已完成。
- **验证**
  - `dotnet build magic.csproj -v minimal`：退出码 0（0 警告、0 错误）。
  - `python tests/run_regression_suite.py --fail-on-output-error --lifecycle-correctness`：`tests/world_map/ui/run_party` 5/5 PASS、`run_chronicle_window_presentation_regression.cs` PASS、`run_party_management_capture_regression.cs` PASS、`run_party_warehouse_window_schema_regression.cs` PASS（共 8 项，均退出码 0、0 错误、`failures=0`）。
  - 原生 Vulkan 1.4 Forward+（`godot_console.exe`）隔离用户数据运行 `run_party_equipment_slots_ui_regression.cs`：PASS（退出码 0、0 引擎错误、`failures=0`），已核查 1280×720 及 3840×2160 实机截图（无静态框、无内嵌仓库区、双特性龙鳞头盔与烈焰法袍逐条独立卡片渲染）；临时捕获目录已清理。
- **剩余事项**　无。

### 2026-11-27 · 整理世界设定与任务背景

- **任务目标**　将游戏的世界背景、现有任务与部分设计中的故事整理成一份 Markdown。按追加要求，扩写帝国战争、《留名之林》、双骰镇、灰烬交界主线与亡灵天灾，并展开「其他设计中的故事」的八个专题，使同一文件可以独立阅读。
- **模块与改动**
  - **世界设定**　新增[世界设定与任务背景](../content/world/world_setting_and_quest_backgrounds.md)，汇总界幕、界火和迷雾、烬历年表、地理政体、种族与神系、灰烬交界及主角身份。以世界设定总纲和专题基准确认创作口径，并注明教义与传闻。
  - **任务背景**　对照生产任务与世界配置，记录教程、边境主线、灰烬任务和跨界配置现状。扩写帝国战争的征召、十轮战事、皇帝终局和古神分支，《留名之林》的五章、证人与终章代价，以及双骰镇短篇和《命运纺线》十五章的三种尾声。正文保留世界设定和任务编号口径，移除所有跳转链接。两名 `gpt-5.6-luna` 协助核对生产内容、设计稿及扩写内容，协调端负责成文与验收。
  - **灰烬主线与亡灵天灾**　同一文件新增边地篇、余烬觉醒、大教堂、沉钟书库、坠墓镇、断桥与深渊裂界 53 个章节节点，写明《终焉之门》暂时闭合及第三幕三种候选方向。整理亡灵天灾 11 个详写节点、七位黯影领主、四类结局及各自尾声，并写入早期选择的回响。两名 `gpt-5.6-luna` 并行核对灰烬地区章节，协调端核对年表、终局与亡灵回响并整合正文。
  - **专题故事**　将「其他设计中的故事」原八行概述展开为古根、矮人深路、血喉与静语、龙祖、战火尊、四神信仰、时光龙与远古神孽、万战圆环八节。补入人物与动机、事件次序、分支代价、终局及草案口径差异。古根共收录 93 个具名节点，四神四篇收录各 70 条主线、支线和隐藏任务提纲。三名 `gpt-5.6-terra` 分别整理古根与矮人、血喉与龙祖、四神专题，协调端整理战火尊、神孽与圆环，合并并核验。
- **进展**　单份 Markdown 已完成，主线及八个专题都包含人物、经过与分支。原稿只列方向或尚无正文的部分标明设计进度。
- **验证**　初稿核对 21 项生产任务、9 条前置关系、12 个种族、2 个信仰定义、灰烬预设、7 个据点模板和 6 个固定首选原点、子图事件及《灰烬之门》的委托板目标。扩写后检查通过 UTF-8、8 个章节、16 张表、十轮／五章／十五章及五种／三种／三种结局，全文无跳转链接。最新版本复核 UTF-8、8 个章节、30 张表、无跳转链接及 53 个灰烬和 11 个亡灵任务标题，核对三种灰烬候选结局、四类亡灵结局与七位领主。验证帝国战争、《留名之林》与双骰镇扩写正文原样保留。本次追加核对八个专题、93 个古根节点、280 条四神提纲、19 个战火尊节点、神孽四线、圆环七章及八位守护者。验证全篇 UTF-8、72 张表、无跳转链接，「其他设计中的故事」之前和任务编号说明原样保留。仅整理文档，未运行构建或游戏回归。
- **剩余事项**　无。

### 2026-11-27 · 归位书籍工具与 Godot 生命周期文档

- **任务目标**　将根目录中的冥想书籍工具和 Godot 生命周期文档归入对应目录。
- **模块与改动**
  - **书籍工具**　将 `generate_meditation_books.py`、`patch_meditation_books.py`、`verify_meditation_books.py` 移至 `tools/`，与现有战士书籍工具并列。
  - **平台文档**　将原 `life.md` 移至 [`docs/discussions/godotsharp_lifecycle_ownership.md`](../discussions/godotsharp_lifecycle_ownership.md)，更新 [`godotsharp_lifecycle.md`](../design/platform/godotsharp_lifecycle.md) 的引用。`gpt-5.6-luna` 只读核查了根目录子目录与原稿的归属。
- **进展**　整理完成。四份移动文件的 SHA-256 与移动前一致。
- **验证**　文档本次更新的相对链接可解析。三个 Python 工具在隔离临时目录中依次退出 0，生成并验证 50 本书，标题和技能 ID 均唯一，正文长度检查无异常。`git diff --check` 通过。本次没有运行时改动，未执行 Godot 构建或回归。
- **剩余事项**　无。

### 2026-11-27 · 修炼 v18.7 主干与 v18.7.2 补丁落地

- **任务目标**　对照 `v18_7_2.md` 补齐修炼主干的编译门禁、外部乘区、斗气激发、开局绑定、秘传领悟和敌方初始斗气，并按功能提交主干、补丁和回归。接续[修炼回归核实](#2026-11-27--审查并提交本地回归测试)。
- **模块与改动**
  - **架构与离线内容**　`PracticeAffixCatalogDefinition.cs` 持有曲线位与掩码校验，`CharacterPracticeState.cs` 在 player 层完成相关存档验证。离线 CLI 显式链接词条定义和 `EnemyPracticeProfileDefinition.cs`。
  - **永久成长与斗气激发**　`AttributeContentRules.cs` 按 `practice_*_bonus_permil` 注册四个增量键，沿用永久属性快照和以 1000 为基准、最低 100‰ 的乘区。`PracticeGrowthService.Unlock.cs` 记录基础三级、进阶已学及永久容量 120 三条来源。`practice_methods.json` 中现有的唯一 `aura_activation` 条目继续走正式的内部自施放通路。
  - **建卡与招募**　`StartingSkillEligibilityRules.cs` 和 `RandomStartingSkillResourceSupportService.cs` 对起始消耗提供 100 MP、80 斗气支持。`GameSession.CharacterCreation.cs`、`CharacterCreationService.cs` 和 `RecruitmentService.cs` 为预置已学功法登记方法状态、补齐空主修，并把双轨锚定到创建时的世界步，初始调息为零。
  - **秘传与仓库**　`practice_affix_scrolls.json` 定义八份秘卷，`gameplay_configuration/core.json` 把它们列入大拍卖行随机货源，单份买价 2400、卖价 1200、权重 1。`ContentSnapshotBuilder` 校验物品引用的世界秘传词条。`PartyItemUseService`、`CharacterManagementModule.PracticeAffixLearning` 和共享仓库窗口支持为指定角色领悟，重复领悟和暂存失败均保留库存。自动生成的技能书在 `ItemDefinition` 将可选词条键归一化为空 `StringName`。
  - **敌方入战**　`EncounterRosterBuilder.cs` 在解析实际技能等级后初始化斗气。显式修炼档案沿用身份、阶段和双轨比例。无档案且无正值斗气上限的耗斗气敌人按默认阈值的 85% 获得容器，并以可用斗气入战。
  - **提交**　`4edcfac3` 提交 v18.7 成长、存档、据点事务、战斗投影和回写，以及相关内容、文档和回归。曲线位归层与离线 CLI 链接随主干入库，使主干可独立构建。`c14344e5` 提交开局与解锁，`53874a1e` 提交敌方入战斗气，`3621abd1` 提交心印秘卷。`BattleUnitFactory.cs` 与 `CharacterManagementModule.cs` 只暂存修炼相关改动。
  - **协作**　编译及离线规则和敌方 roster 使用 `gpt-5.6-terra`，秘传内容及仓库入口使用 `gpt-5.6-sol`，提交前的独立差异核查使用 `gpt-5.6-luna`。协调端负责开局、成长、暂存、串行验证和提交。
- **进展**　实现完成并通过聚焦回归。四项提交已写入本地 `main`，累计涉及 120 个路径。暂存区为空，隔离验证目录已清理。
- **验证**
  - 实现验证时离线 CLI 与主项目编译均退出 0，0 警告、0 错误。CLI 对修炼、物品、技能、敌方模板和 gameplay 配置分别校验 113、753、961、101、1 条记录，均为零诊断。20 个 Godot headless 聚焦 runner 均退出 0，生命周期 `failures=0`，覆盖修炼与 v34 存档、战斗和预览、随机开局、敌方 roster、离线校验、秘卷领悟与回滚、仓库窗口和文本命令、招募及 MP 预留。自动生成技能书的空键异常已修正，随机开局回归的无候选日志来自预期拒绝用例。
  - 提交验证从 Git 暂存树逐笔导出构建，提交后核对 tree hash。四笔主项目构建和主干、秘卷两笔离线 CLI 构建均退出 0，0 警告、0 错误。四个快照分别通过 13、5、3、5 项 Godot headless 聚焦回归，均退出 0，生命周期 `failures=0`。首次隔离启动缺少根目录离线媒体 `icon.svg`，补齐本地媒体与导入元数据后复验通过。最终 CLI 校验 753 条物品记录，零诊断。`git diff --check` 通过。
- **剩余事项**　无。

### 2026-11-27 · 美化人物管理界面并实装 12 槽位可见装备栏与仓库直换

- **任务目标**　对人物管理界面（`PartyManagementWindow`）进行 Chronicle 暗黑奇幻档案视觉美化，并按用户追加需求将装备页升级为 12 个真实可见装备槽位（带装备图标展示、稀有度框、联动占位与空槽铭文）且支持直接从共享仓库拉取装备穿戴/替换。
- **模块与改动**
  - **Chronicle 人物窗口共享组件与探索页**　新增 `scripts/ui/components/PartyUiStyleFactory.cs`，提供统一 Chronicle 色板、卡片/凹槽/徽章/进度条/图标框构建器、安全借用纹理加载（`TryLoadContentTexture`）与释放（`ClearVisualContainer`/`ReleaseBorrowedTextures`），以及紧凑 9 页签样式；美化 `scripts/ui/PartyManagementWindow.Exploration.cs`，保留全部 4 个既有 `ExplorationContent/*` 直系节点路径并将检定控件收拢至卡片式控制台。
  - **窗口布局壳、英雄横幅、底部操作坞与换装信号**　重构 `scenes/ui/party_management_window.tscn` 与 `scripts/ui/PartyManagementWindow.cs`，改为 Header + 全宽 `%HeroBanner` + 双栏 `Body`（左侧黑曜石凹槽成员列表与人数角标、右侧 9 页签详情区，720p 无溢出箭头）+ 底部 `%ActionDock`（状态栏与横向紧凑操作按钮，`promotion_button` 就绪时启用 `ChroniclePrimary` 金色高亮）；保留既有面板尺寸公式、全部 `%UniqueName`、隐藏同步的 `RichTextLabel` 文本镜像及原有工作区中 `PartyManagementWindow.Details.cs` 未提交改动；新增 `equip_from_warehouse_requested` 信号、`_warehouseEquipmentInstances`、`_selectedEquipmentSlotId` 与 `SelectEquipmentSlot` / `RequestEquipFromWarehouse`。
  - **9 页签可视化卡片与紧凑 12 槽位装备/仓库直换工作台**　新增 `scripts/ui/PartyManagementWindow.VisualTabs.cs` 与 `scripts/ui/PartyManagementWindow.VisualTabs.GearAndRecords.cs`，实现概览、属性（含双轨修炼与命运）、种族、职业、技能、装备、特性、成就卡片化展示；装备页将 12 个槽位收紧为 `56×56` 紧凑正方形图标槽（`武·防` / `饰·佩` 双排，渲染真实 `IconAssetId` 图标、稀有度框、耐久条、联动角标 `联`、空槽铭文与仓库可换角标 `+N`），右侧并排展示配装与套装速览，鼠标悬停任意槽位弹出 `ItemTooltipPanel`（`equipment_hover_tooltip`）展示槽位用途、当前装备/联动状态与仓库可换件数；下方为左右双栏工作台（选中槽位详情与 `卸下` + 按槽位筛选的共享仓库一键 `装备`/`替换`）与套装进度卡；动态按钮回调经 `DeferEquipmentUiAction` 延迟分发，避免信号发出期同步释放节点触发引擎错误。
  - **数据边界与运行时接线**　在 `scripts/systems/game_runtime/PartyManagementViewData.cs` 为 `PartyManagementViewData` 增加可选 detached `WarehouseEquipmentInstances`（`PartyManagementViewBuilder.Capture` 通过 `DuplicateState()` 复制）；在 `scripts/systems/game_runtime/WorldMapSystem.cs` 订阅 `equip_from_warehouse_requested` 并转发至 `_runtime_proxy.CommandPartyEquipItem` + `RenderFromRuntime(true)`；更新 `docs/design/ui/party_management_data_boundary.md`。
  - **新增回归**　新增 `tests/world_map/ui/run_party_equipment_slots_ui_regression.cs`，覆盖 detached 仓库快照隔离、12 个紧凑槽位（`≤64×64`）与彩绘图标渲染、悬停用途/详情弹窗（已穿戴/空置/联动占用及视口边界）、按槽位筛选仓库候选、`equip_from_warehouse_requested` 信号与实机换装回写，并内置隔离原生 720p / 4K 与悬停弹窗截图检查。
- **进展**　已完成。
- **验证**
  - `dotnet build magic.csproj`：退出码 0（0 警告、0 错误）。
  - `python tests/run_regression_suite.py --fail-on-output-error --lifecycle-correctness --pattern tests/world_map/ui/run_party`：5/5 PASS（含新增 `run_party_equipment_slots_ui_regression.cs`，0 错误、0 泄漏）。
  - 其余 4 项关联回归（`run_chronicle_window_presentation_regression.cs`、`run_party_management_capture_regression.cs`、`run_settlement_practice_regression.cs`、`run_contingency_setup_window_regression.cs`）在 `--fail-on-output-error --lifecycle-correctness` 下 4/4 PASS（0 错误、0 泄漏）。
  - 原生 Vulkan Forward+ 1280×720 与 3840×2160 实机渲染及点击仓库「替换」实测 PASS（0 引擎错误、0 泄漏，临时用户数据已清理，仓库内无临时文件残留）。
- **剩余事项**　无。

### 2026-11-27 · 修复 7 项装备/战斗/商店 P1 Bug 与架构违规

- **任务目标**　修复用户审查报告中的 7 项 P1 确定 Bug 与架构违规：破损/错槽装备仍生效、商店 `BuyTyped` 刷新泄漏唯一池、仓库/战利品结算丢弃销毁唯一装备、套装每战/持久用法锚点与换装刷次数漏洞、战斗选择状态/敌方武器刷新/Detached Preview/PredeterminedRolls 隔离漏洞、共享战斗规则硬编码套装名与风味文案、以及装备能力契约横向膨胀与死 fact。
- **模块与改动**
  - **破损与错槽装备生效门控**　在 `scripts/player/equipment/EquipmentRules.cs` 新增共享入口 `IsActiveEquipmentEntry`（校验非空、装备类型、`current_durability > 0` 与 `HasValidEquipmentPlacement`），接入 `GearSetEvaluationService.cs`、`CharacterTraitService.cs`、`BattleEquipmentAbilityProjectionService.cs`（玩家与敌方，且避免损坏的已装备 `AttackEquipmentItemId` 被模板兜底复活）、`EquipmentExplorationModifierResolver.cs`、`PartyEquipmentService.cs`、`EnemyBattleEquipmentProjectionService.cs` 及 `CharacterManagementModule.cs`（主手破损/错槽回退徒手）。
  - **商店唯一池回滚与仓库/战利品唯一装备丢弃保护**　`SettlementShopService.cs` 在 `BuyTyped` 刷新前保存 `WorldUniqueEquipmentPoolState` 快照，任何失败路径自动回滚防止 `LocationKind.Shop` 泄漏；`GameRuntimeServiceWindowCommandHandler.cs` 在 `CommandShopBuyTyped` 失败时恢复回滚快照。`BattleLootSettlementService.cs`、`GameRuntimeFacade.BattleLootSettlement.cs`、`IGameRuntimeWarehousePort.cs`、`GameRuntimeWarehouseHandler.cs`、`GameRuntimeFacade.WarehousePort.cs` 禁止丢弃 `allow_random_acquisition: false` 唯一装备（`ErrorDiscardUniqueProtected` / `UniqueEquipmentCannotDiscard`），并将可随机获取的唯一装备实例退回 `WorldUniqueEquipmentPoolState` 的 `Reserve` 且同步提交/回滚世界数据。
  - **套装持久/每战用法锚点校验**　在 `data/configs/json/equipment_abilities/death_reaper_set.json`（`grant.death_reaper.6.harvest_mark`）与 `blood_knight_set.json`（`grant.blood_knight.blood_frenzy`）补充 `usage_owner_kind: gear_set_battle` 与显式 `usage_group_id`。`GearSetContentRegistry.cs` 补齐 `PerWorldMonth`、`FatalIntercepts`、`Reactions`（`OnceScope` 与写入持久状态的 `ModifyAbilityState`）、全部周期性 profile，以及未声明 `gear_set_battle` 的实例锚定 `per_battle` 套装门槛校验。
  - **战斗选择清理、敌方武器刷新、Preview 隔离与 PredeterminedRolls 次数**　`GameRuntimeBattleSelection.cs` 清理 `SelectedEquipmentInsightTargetId` 与 `ClearSelectedEquipmentMelee()`；`WeaponProjection.cs` 提取 `CreateUnarmed()` 并由 `CharacterManagementModule.cs` 与 `BattleUnitFactory.cs` 共用；`BattleUnitFactory.cs` 在 `RefreshEnemyEquipmentProjection` 调用 `RefreshWeaponProjection` 与 `ClampCurrentMovePointsToCapacity()`（保留无模板单位的手动武器投影，仅在模板配备武器破损时回退徒手），同时在 `BattleRuntimeModule.StatusWeaponOverlays.cs` 避免无状态叠层时首回合误刷新；`EquipmentAbilityUsageRuntime.Period.cs` 与 `BattleRuntimeModule.PredeterminedRolls.cs` 新增并接入 `GetRemainingPeriodUses(..., battleState)`；`BattleEquipmentAbilityRuntimeService*.cs`（`ReactionPhases` / 主体 / `ReactionRunner` / `Ambush` / `PreparedMovement` / `TemporarySkills` / `CoordinatedAttacks`）优先使用上下文传入的 `BattleState` 并在 detached preview 下隔离实时 `CurrentRootBatch` / `CurrentRootDamageState`。
  - **消除共享战斗规则中的套装名与风味文案硬编码**　将 `BattleDamageResolver.VoidWalker.cs` 重命名为 `BattleDamageResolver.SpatialReactions.cs`，重命名 `BattleVoidWalkerDamageHook` / `BattleVoidWalkerSpatialLifecycleHook` / `AppendVoidWalkerSpatialMitigationSource`；`BattleEquipmentSpatialRules.cs` 与 `BattleDamageResolver.Mitigation.cs` 改为数据驱动来源 ID（移除 `"void_walker_*"`）；`BattlePreparedMovementRules.cs`、`BattleEquipmentAbilityRuntimeService.PreparedMovement.cs`、`BattleRuntimeModule.PreparedMovement.cs`、`BattleAiPreparedMovementPolicy.cs`、`BattleCommandPreviewService.cs` 改用通用“预备移动/移动准备”文案；为 `EquipmentRangedModifierDefinition` / `EquipmentRangedModifierJson` / `EquipmentAbilityDefinitionProjection.Ranged.cs` 与 `data/schemas/content/equipment_abilities.schema.json` 增加 `mark_display_label` / `volley_display_label`，在 `silvermoon_ranger_set.json` 配置“月标”/“月神齐射”，`BattleEquipmentRangedRuntimeService.cs`、`BattleHudStatusEffectProjector.cs`、`BattleAiEquipmentAugmentSearcher.cs` 移除硬编码银月文案。
  - **装备能力契约收拢与死 fact 清理**　新增 `EquipmentAbilityBindingProfileSet.cs`，将 `EquipmentAbilityBindingDefinition` 的 38 个特化 profile 列表收拢至 `Profiles`（`GetProfiles<T>()`）并移除 0 使用的 `WorldEffects` 投影（顶层属性从 56 缩减至 18）；将 23 个碎片化的 `EquipmentAbilityBindingValidator.*.cs` 合并为 4 个领域模块（`CombatProfiles`、`DefenseAndRollProfiles`、`SpatialAndAuraProfiles`、`RecoveryAndResourceProfiles`）并在 `EquipmentAbilityBindingValidator.cs` 引入声明式 `BindingSectionValidator` 管线；从 `equipment_ability_contract.json` 与运行时移除 0 使用的 `skill_moved_target_count` 和 `entered_unit_id` 并重生成 13 份契约代码。
  - **新增回归**　新增 `tests/equipment/run_p1_audit_fixes_regression.cs` 覆盖上述 7 项 P1 修复。
- **进展**　已完成。7 项问题全部落地并编译、验证通过。
- **验证**
  - `python tools/equipment_ability_contract_codegen/generate_equipment_ability_contract.py --check` 与 `python -m unittest tests/tooling/test_equipment_ability_contract_codegen.py`：15 tests OK。
  - `dotnet build magic.csproj -v minimal`：0 警告、0 错误（含 `Magic.ArchitectureAnalyzers` 与 13 份生成文件校验）。
  - 27 个 Godot headless 回归（均退出 0 且 lifecycle `failures=0`）：`run_p1_audit_fixes_regression.cs`、`run_gear_set_evaluation_regression.cs`、`run_world_unique_pool_p0_fixes_regression.cs`、`run_character_trait_service_regression.cs`、`run_equipment_ability_content_registry_regression.cs`、`run_equipment_ability_publish_contract_regression.cs`、`run_gear_set_json_content_regression.cs`、`run_equipment_ability_json_content_regression.cs`、`run_content_json_omitted_defaults_regression.cs`、`run_warehouse_discard_transaction_regression.cs`、`run_battle_loot_settlement_regression.cs`、`run_equipment_ability_preview_integrity_regression.cs`、`run_equipment_ability_dispatch_contract_regression.cs`、`run_equipment_unit_enter_radius_regression.cs`、`run_predetermined_roll_command_regression.cs`、`run_prepared_targeted_movement_regression.cs`、`run_silvermoon_ranged_lifecycle_regression.cs`、`run_silvermoon_ranged_runtime_regression.cs`、`run_silvermoon_ranged_ai_regression.cs`、`run_void_walker_runtime_regression.cs`、`run_void_walker_damage_regression.cs`、`run_death_reaper_set_regression.cs`、`run_blood_knight_set_regression.cs`、`run_star_weaver_fatal_protection_regression.cs`、`run_iron_bulwark_damage_contract_regression.cs`、`run_iron_bulwark_passives_regression.cs`、`run_equipment_weapon_profile_overlay_regression.cs`。
  - 未运行全量回归套（按需可执行 `python tests/run_regression_suite.py --fail-on-output-error --lifecycle-correctness`）。
- **剩余事项**　无。

### 2026-11-27 · 审查并提交本地回归测试

- **任务目标**　核实新增测试能否捕获实际回归，提交有效用例，移除重复或缺少行为断言的用例。
- **模块与改动**
  - **战斗与装备**　保留冲锋侧推坠落、地形消耗预览一致性、状态回放、装备条目所有权和世界唯一装备流转回归。删除转换器自回环、重复投影和冗长文案断言，精简装备校验矩阵。
  - **成长、任务与运行时**　保留信仰扣款回滚、复合技能独立门槛、职业进阶可达性、任务批次去重、任务事务回滚、内容拒绝、文本命令和地图状态边界用例。自动接取夹具通过正式事件载荷设置 `auto_accept`。
  - **修炼 v18.7**　保留依赖当前实现的 13 个 runner 和相应共享夹具。收紧敌方资源填充和练功目录拒绝断言，移除重复的存档枚举和分配量检查。
  - **工作区交付指引**　补充独立检出验证时所需的媒体、导入元数据和缓存说明。[mixed-worktree-protocol.md](../../.agents/skills/mixed-worktree-delivery/references/mixed-worktree-protocol.md)
- **进展**　移除 19 个未跟踪 runner。31 个可独立运行的 runner 已按行为提交为 `56b328fa`、`09d9ce4a`、`150dfc80`、`eb1ac60c`、`e2e1f852`。
- **验证**　独立检出构建成功，31 个保留 runner 均通过 Godot headless 生命周期检查并退出 0。临时取消退款、复合技能知识门槛和任务汇总去重后，三个对应断言均失败并退出 1。当前检出的 13 个修炼 runner 同样通过并退出 0。复验构建通过 `DefaultItemExcludesInProjectFolder` 临时排除了并行新增、当时无法编译的装备 P1 runner。
- **剩余事项**　当时待入库的修炼测试和共享夹具已随[修炼主干](#2026-11-27--修炼-v187-主干与-v1872-补丁落地)提交。会话期间出现的两份并行新增 runner 保留在本地。
