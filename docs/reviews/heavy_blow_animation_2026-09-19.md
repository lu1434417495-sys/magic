# 蓄力重击动画实施与验证记录

状态：本次首版专项验证及 720p / 3840×2160 两分辨率原生验收已完成，范围限于本文列出的行为和画面。日期：2026-09-19。未执行全量回归或完整应用 E2E；人物仍使用静态四向贴图与程序姿态。

后续用户要求将头顶提示改为每 5 TU 一格的蓄力格子。该修改与重新验证记录见本文末尾“蓄力格子调整”；此前文字 / 细进度条截图仅表示首版历史画面。

核对工作区为 `E:/game/magic`，分支 `main`，基线 HEAD 为 `9d71a0f425e82c4412c7f36b046e555c29a47c9e`。本次实施和验证发生在共享脏工作区；同期还有面向、影袭、连锁雷电、地面攻击和其他动作内容的修改。本报告只说明下面列出的重击行为、相关窄修复及实际执行证据，不把整个工作区当作已通过验收的交付版本。

## 实施范围

用户已授权实施 `warrior_heavy_blow` 的动画首版。该技能当前显示名为“重压斩”，正式配置位于 `data/configs/json/skills/warrior_07.json`。具体当前所有权见 [战斗地图呈现：蓄力重击](../design/ui/battle_map_presentation.md#蓄力重击)，原始目标与尚待核验的细节保留在 [获批动画提案](../proposals/battle/skills/heavy_blow_animation.md)。

- 内容显式声明 `windup_profile.presentation_style = heavy_weapon`，经 strict DTO、normalizer、typed import、immutable `CombatWindupDefinition.PresentationStyle`、canonical schema 和诊断 StringName 边界同步投影。`none / heavy_weapon` 是闭集，不按技能 ID 推断样式。
- `BattleCastingTimeService` 与 `BattleSkillExecutionOrchestrator` 在真实 pending 生命周期和攻击结算处产生 `BattleWindupPresentation`；共同动作队列保留 started / interrupted / released 的实际顺序、cast sequence 和接触阶段快照。
- `BattleMapPanel` 借用 `ISkillCatalog`，board snapshot 从 pending 与显式样式构建 detached `BattleWindupVisualSnapshot`。持续 indicator 显示实际剩余准备量、挡位、缓慢 / 静滞状态，呼吸效果不推进 TU，不占 `IsPresentationPlaying` 门控。
- 短动作由 `BattleHeavyBlowPresentationPlayer` 消费事实：起手 / 停止 0.18 秒，攻击释放 0.65 秒，0.08 秒重挥，0.20 秒接触，有效接触约 0.07 秒局部停顿。未执行攻击的完成失败只收势；未命中、护盾、免疫、伤害、暴击和死亡分别读取真实事实。
- 首版复用人物现有四向静态贴图，以小幅程序姿态和 draw-only `BattleHeavyBlowEffect` 表达重量。没有新增角色肢体帧、武器骨骼、真实位移、范围冲击波或伤害机制。临时攻击朝向只切画面，正式 facing / 防御标记保留；受击目标的持续蓄力姿态暂挂后恢复。
- 六段原创合成 WAV 使用 PCM16 / 44.1 kHz / mono，经 process owner 的 `ResolveCodeAssetBorrowed<AudioStream>` 借用；不登记新的内容 catalog 条目。脚本 `tools/assets/generate_heavy_blow_audio.py` 使用固定随机种子复现。动画临时状态、声音和图形不进入存档。

正式技能 JSON 的语义对照确认：本次重击配置只增加表现样式。费用、伤害、等级曲线、TU 规则和 AI 规则未随动画修改；共享工作区其他任务的规则改动不属于这一结论。

## 构建证据与中间排除

最新 `dotnet` 完整强制 `Rebuild` 已成功，**0 warning / 0 error**，日志保存在 `.tmp/heavy_blow_animation/build-rebuild-final.log`，包含所有当前测试且没有编译排除。此前 `build-final.log` 的标准完整构建也成功，但新地形夹具只以本次强制重建及 `ground-verified` 日志为证据。

`build-terrain-fixture-final.log` 虽报告构建成功，后续 `native-720-terrain-final.log` 实际未识别新 `--branch` 参数，仍运行旧完整矩阵。并行源码写入与增量构建不能仅凭 DLL 修改时间证明新代码已编入；因此 `presentation-terrain-final.log` 的 PASS 也不算新夹具验证。强制重建后的原生日志明确打印 `selected branches: hit,height,large`，用于确认此次实际运行入口。

中途曾使用 `.tmp/heavy_blow_animation/verify.targets` 临时排除正在由另一任务编写的 `tests/world_map/runtime/run_combo_strike_presentation_regression.cs`，继续构建全部 production 源码和重击测试以开展定位。该 targets 文件仍保留排除内容；它只属于中间诊断，不能表述为当时全项目标准构建成功。之后标准构建已成功，不再依赖这项排除。

另一次构建曾被同期 `run_shadow_stitch_content_regression.cs` 中对非 `IDisposable` 返回值使用 `using var` 阻断；主任务将该局部声明改为普通 `var`。这一构建阻断和后续标准构建恢复均属于共享工作区执行事实，不隐去或归因为重击机制问题。

## 已读取的验证日志

以下日志均位于 `.tmp/heavy_blow_animation/`。表中 PASS 仅对应所列入口和当次源码 / DLL；较早结果不自动证明最后字体、排版与相机调整之后的全部行为。通过的 routine 单项记录含 runner `DONE`、`Passed: 1 / Failed: 0` 及 lifecycle effective=0、failures=0；原生直接启动日志则独立检查其测试和 shutdown 终态。

| 检查 | 证据 | 已确认结果与边界 |
| --- | --- | --- |
| strict JSON / typed import | `content-import-final.log` | PASS，19.61 秒；字段闭集、默认值、诊断 fixture 与投影契约 |
| canonical schema | `canonical.log` | PASS，19.23 秒；字段清单和 canonical 往返 |
| 既有重击机制 | `mechanics.log` | PASS，20.72 秒；该入口覆盖蓄力、费用、武器门禁、打断和既有 AI 行为 |
| 强制重建后的完整重击矩阵（strict） | `presentation-ground-verified.log` | PASS / `DONE`，40.40 秒，1 通过 / 0 失败；lifecycle effective=0、failures=0。超过 30 秒慢测试阈值，但未超时 |
| 普通移动回归修复后 | `movement-verified.log` | PASS，23.54 秒；日志含 720p / 4K 布局下的面向 HUD 检查，不能据此替代原生 4K 重击验收 |
| 连锁雷电相邻动作回归 | `chain.log` | PASS，27.65 秒；共同队列相邻入口的聚焦检查 |
| 影袭相邻动作回归 | `shadow-strike.log` | PASS / `DONE`，34.97 秒；日志含多个分支及 720p / 4K 布局，不是本技能原生像素证据 |
| 旧地形夹具原生 720p 整组 | `native-720-delivered.log` | Vulkan / Forward+，真实窗口 `(1280, 720), Windowed`；测试 PASS，终端 exit=0，lifecycle requested/effective=0、failures=0 |
| 旧地形夹具原生 3840×2160 整组 | `native-4k-delivered.log` | 真实窗口 `(3840, 2160), Fullscreen`；整组测试 PASS，主任务终端 session 95314 exit=0，lifecycle requested/effective=0、failures=0；不作为修复后地形视觉证据 |
| 新地形夹具原生 720p 复验 | `native-720-ground-verified.log` | `(1280, 720), Windowed`，明确选择 hit / height / large；PASS，session 34237 exit=0，lifecycle requested/effective=0、failures=0 |
| 新地形夹具原生 3840×2160 复验 | `native-4k-ground-verified.log` | `(3840, 2160), Fullscreen`，明确选择 hit / height / large；PASS，session 16689 exit=0，lifecycle requested/effective=0、failures=0 |

此前 `presentation-verified.log`、`presentation-layout-final.log`、`presentation-delivered.log`、`native-720.log` 与 `native-720-final.log` 也到达 PASS，仅作为中间定位证据。最终完整 strict 矩阵以 `presentation-ground-verified.log` 为准；原生动画整组结果和修复后的地形视觉复验分开记录。

主任务已直接观察同一取景的 720p holding / hit / critical / shield 截图：两行标签、进度与 HP 清楚，没有互相重叠，人物脚底保持在原格，弧光位于画内。此前疑似“双影”实际是顶部时间线覆盖；原生诊断记录 `sourceTokens=1`。这些阶段截图保存在 `.tmp/heavy_blow_animation/native-720-delivered/`；上述观察只覆盖实际审阅的阶段。

旧地形夹具 4K 截图位于 `.tmp/heavy_blow_animation/native-4k-delivered/`。主任务已直接观察 holding / hit / miss / shield / large / height 阶段，确认动作及标签定位可见且无重叠。不过 fixture 的 `Prepare` 统一设置 `BaseHeight=4` 后，画面仍有随机崖面，large / height 接触图出现地面菱形补丁。该问题已定位为测试夹具未重建地形派生数据，修复与新截图复验见下文；旧图不作为地形视觉验收依据。

主任务已直接观察修正夹具后的 720p 与 4K 截图：height 场景基底平整，目标所在单格按真实高度升高，脚底落在平台顶部，接触弧光随目标高度；large 场景真实占地内的不同高度平台正确，接触点位于身体附近，没有旧随机崖面或破面。地形视觉验收只采用下列新图，不采用此前 `terrain-final` 截图。最终 strict 与两份原生日志均未匹配 ERROR / SCRIPT ERROR / FATAL、泄漏或 shutdown-failure 输出。

最终截图目录及代表接触帧：

- 720p：`E:/game/magic/.tmp/heavy_blow_animation/native-720-ground-verified/`；[高差接触](E:/game/magic/.tmp/heavy_blow_animation/native-720-ground-verified/height_North_1280x720_tier1_contact_peak.png)。
- 4K：`E:/game/magic/.tmp/heavy_blow_animation/native-4k-ground-verified/`；[高差接触](E:/game/magic/.tmp/heavy_blow_animation/native-4k-ground-verified/height_North_3840x2160_tier1_contact_peak.png)、[大体型接触](E:/game/magic/.tmp/heavy_blow_animation/native-4k-ground-verified/large_North_3840x2160_tier1_contact_peak.png)。

重击通过日志列出了四向普通命中，以及未命中、全部护盾吸收、暴击、击杀、大体型、高差、超距、2 / 3 / 5 挡和模拟停顿帧的动作阶段。未命中缺少 Impact，超距只有 Recovery；这些阶段事实不表示凭文字已检查所有像素质量。场景 runner 同时通过正式 world / facade 时间推进检查持续蓄力、普通受击、缓慢 / 静滞、多个 pending、短动作输入门控及清理；setup 使用受控战斗，不是从主页开始的完整玩家旅程。

独立离线 CLI 先由当前源码重新构建，再执行：

```text
dotnet run --no-build --project tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj -- --domain skills --input data/configs/json/skills --format json
```

结果为 `validated_entry_count = 706`、`diagnostic_count = 0`。该 host 以 `CONTENT_JSON_OFFLINE` 编译，明确只共享 strict parser / import 契约，跳过 Godot-bound Definition domain validators；不能用这项结果声称 production 内容发布门通过。后续真正的内容启动与 domain 检查证据来自上述 Godot 回归日志。

## 复现最终验证

在 `E:/game/magic` 依次执行下列命令；先完成构建，再启动各 runner。原生 4K 全屏需当前显示器为 3840×2160。三分支原生日志应明确打印 `selected branches`；去掉 `--branch` 参数可运行原生完整动画矩阵。截图写入独立 `repro` 目录以保留本次验收证据。

```powershell
dotnet build magic.csproj -t:Rebuild
python tests/run_regression_suite.py --pattern run_heavy_blow_presentation_regression.cs --fail-on-output-error --lifecycle-correctness
godot --path . --script res://tests/world_map/runtime/run_heavy_blow_presentation_regression.cs -- --visual --resolution=1280x720 --branch=hit --branch=height --branch=large --capture-dir=E:/game/magic/.tmp/heavy_blow_animation/repro/native-720
godot --path . --script res://tests/world_map/runtime/run_heavy_blow_presentation_regression.cs -- --visual --resolution=3840x2160 --branch=hit --branch=height --branch=large --capture-dir=E:/game/magic/.tmp/heavy_blow_animation/repro/native-4k
```

## 遇到的故障与窄修复

### 内容启动失败掩盖原始技能错误

`presentation-initial.log` 首次停止在 process content startup，且测试继续取 `GameSession` 时出现缺失节点错误；`content-import.log` 的纯 import 入口同样启动失败，排除了“仅重击表现 runner setup 错误”的解释。日志最终报告大量 Enemy skill missing。

实际扩散链为：`SkillContentRegistry.ScanDirectory` 发现任一 import / domain 错误即不发布该批技能；`ContentSnapshotBuilder` 在集中汇总 `progression.ValidateTyped()` 之前调用 `enemies.ProjectDefinitions()`，后者先因空技能表抛异常，因此打印的是大量下游引用缺失，原始技能诊断被遮住。

同期 GroundPresentation 校验曾不接受地面技能沿用的 `SingleUnit` 默认选择模式，而正式 `mage_fireball` 的 ground profile 省略了该字段。初次复测使用的 DLL 时间为 14:29，允许既有 `SingleUnit` / `SingleCoord` 单地面锚点语义的 validator 修正时间为 14:30；旧 DLL 未包含后者。使用修正后的标准构建后，`content-import-final.log` 与 `canonical.log` 已通过。没有通过修改所有 Enemy 引用、删除技能校验或给重击加入兼容别名绕过错误。

### 弧光多边形退化

`presentation-final.log` 出现 `Invalid polygon data, triangulation failed.`。`BattleHeavyBlowEffect.Ribbon` 原先在带状多边形两侧重复保存零宽端点，部分方向 / 高差下形成退化轮廓。修复为每个尖端只写一次，内部两侧点保持独立；没有关闭错误输出或跳过绘制分支。随后 `presentation-verified.log` 和初版原生 720p 均通过。

### 测试把渲染回调误当完整 timeline tick

同一失败日志出现持续蓄力推进与缓慢状态断言失败，包含 `actual=3000 expected=2750`。facade 先累积墙钟回调，达到真实约 1 秒节拍后才提交离散 TU tick；一次较短 `_Process(0.2)` 不保证推进 TU。原测试直接在不足一个真实 tick 后断言准备量，产生假失败。

`AdvanceOneTimelineTick` 现在有界调用真实 `_world._Process(0.2)`，观察 `current_tu` 确实增加后再取 delta、检查准备量；若多次回调仍不推进则明确失败。修复没有强制改 pending 数值、缩短正式节拍或绕过 proxy 动作门控。

### 移动播放的索引职责混用

`movement.log` 中逐段面向断言失败，例如 `actual=3 expected=1`。插值期间用于占位深度和空间标记的“最近端点索引”曾同时被用来选择人物面向，导致前半段仍画上一段方向。

`BattleBoardController.Movement.SetMovementPose` 现在分别接收空间 `index` 与当前已执行路径段的 `facingIndex`：面向在插值前取当前段，空间索引继续拥有位置 / 深度 / node metadata。该窄修复只影响移动展示；`movement-verified.log` 后续 PASS，未改真实路径、消耗或朝向规则。

### 原生测试取景未覆盖双方脚底

`native-720-accepted.log` 曾在 out_of_range 场景触发 3 次“人物脚底仍位于原生棋盘视口内”断言，最终 FAIL。测试 `FrameActors` 原先只按人物中点下移取景，没有给相距较远的双方脚底保留足够边距。

最终只调整测试取景：按双方脚底垂直跨度自适应目标中点，保留原有视口边界断言。生产动画代码未因这次取景修复改动；`native-720-delivered.log` 随后 PASS，终端 exit=0。不能把前一次失败日志表述为成功，也没有删除断言掩盖越界。

### 地形夹具修改未同步堆叠列与边面

测试直接调用 `BattleCellState.SetBaseHeight` / `SetHeightOffset`，只改变 cell 当前高度，没有同步 `BattleState.cellColumns` 或使 runtime edges 失效。生成地图的旧堆叠列与崖面因此仍进入真实棋盘快照，造成等高夹具中的随机崖面和接触图菱形补丁。

修复仅在测试 `Prepare` 写完全部高度后调用 `RebuildCellColumns()` 和 `MarkRuntimeEdgesDirty()`。新增断言直接读取 `Board._pending_snapshot`，检查表面高度、边面起点高度与当前 state 一致，且等高相邻地格没有旧崖面；另增加重复 `--branch` 参数用于聚焦捕获。动画生产代码和音频没有改动。强制重建后的完整 strict 矩阵和两种原生分辨率的三分支复验均通过；未因此重复运行未变化的全部原生动画分支。

## 音频与静态检查

六个 WAV 经脚本回读验证格式、时长、波形首尾静音和峰值余量；固定种子重新生成后 SHA-256 完全一致，总计 114,040 字节。`prepare / interrupt / critical` 峰值为约 −2.85 dBFS，`swing / impact / shield` 为约 −1.51 dBFS，无 clipping。`prepare / swing / impact / shield / interrupt / critical` 时长依次为 0.16000、0.14499、0.31000、0.28499、0.15000、0.24000 秒。该验证证明格式与可复现性，不代替原生听感检查。

实施与当前文档已执行 `git diff --check`。这是格式检查，不是 C# 运行行为或视觉验收。

## 验收范围与保留边界

- 本次首版专项验收由完整 strict 矩阵、两种原生分辨率的动画整组结果，以及修正地形夹具后的 hit / height / large 局部复验共同支持；最终地形画面采用新夹具证据。
- 未运行完整常规回归套件，也未运行数值 battle simulation / balance。相邻移动、连锁和影袭的聚焦 PASS 不能替代全量结论。
- 这些表现 runner 使用真实 runtime 命令和场景但带受控战斗前置，不是从正式主页、新建人物开始的完整 application E2E。
- 本实现没有把所有同步装备 / 预置法术内部反应拆为独立接触时间线。接触消费已冻结事实，队列结束仍重新投影全部外层反应后的正式 runtime。
- 共享工作区仍有并行修改。最终测试之后若相关源码或资源继续变化，须按影响范围重新判断既有证据是否仍覆盖当前 checkout。

## 蓄力格子调整

按用户直接实施要求，将头顶普通蓄力文字和细进度条替换为方格。每 5 TU 准备量占一格，只有完整完成 5 TU 才从暗底变为橙金填色；10 TU 为两格，30 TU 为六格，50 TU 为十格。格子显示于血条上方，每行最多十格。缓慢按实际准备量推进，静滞不填色，二者附短状态文字；普通受击保留格子。真实释放事实到达时以同一 cast sequence 填满，保留到挥击开始后清除。UI 不触发或重复结算攻击，未改费用、伤害、TU 或内容 schema。

涉及文件：`scripts/ui/BattleWindupChargeCells.cs`、`BattleWindupIndicator.cs`、`BattleBoardController.Windup.cs`、`BattleHeavyBlowPresentationPlayer.cs`，以及既有 `run_heavy_blow_presentation_regression.cs`。继续消费既有快照和动作队列，没有增加 / 改接 Godot 信号，也没有编辑器节点绑定或资源配置步骤。当前架构与读集同步到 `docs/design/ui/battle_map_presentation.md`、`docs/design/project_context_units.md`；提案标明旧文字方案已被替换。

本次强制 `dotnet build magic.csproj --nologo -t:Rebuild` 成功，0 警告 / 0 错误（11.36 秒）。既有完整重击场景矩阵新增格数、逐格递增、未满不攻击、到期满格、挥击清除、普通受击保留，以及缓慢累计 / 静滞不提前填格断言；使用 `--fail-on-output-error --lifecycle-correctness` 执行，`cells-presentation.log` PASS / DONE，41.91 秒，1 通过 / 0 失败，lifecycle effective=0、failures=0、legacy_debt=0。没有执行完整常规回归。

原生 1280×720 检查执行 hit / tier3 / tier5（三种长度 2 / 6 / 10 格），`cells-native-720.log` PASS，进程 exit=0，lifecycle effective=0、failures=0。直接检查六格半满和满格帧，确认空格 / 填色分明、血条无重叠、满格衔接挥击。

原生 3840×2160 Fullscreen 执行同三种长度，`cells-native-4k.log` PASS，进程 exit=0，lifecycle effective=0、failures=0。直接检查六格半满和十格满格帧，位置、间距与填色正常。上述三份本次日志均无 ERROR / SCRIPT ERROR / FATAL / leaked / shutdown-failure 匹配。

- [720p 六格半满](E:/game/magic/.tmp/heavy_blow_animation/cells-native-720/tier3_North_1280x720_tier3_charge_3.png)
- [720p 六格填满](E:/game/magic/.tmp/heavy_blow_animation/cells-native-720/tier3_North_1280x720_tier3_full.png)
- [4K 六格半满](E:/game/magic/.tmp/heavy_blow_animation/cells-native-4k/tier3_North_3840x2160_tier3_charge_3.png)
- [4K 十格填满](E:/game/magic/.tmp/heavy_blow_animation/cells-native-4k/tier5_North_3840x2160_tier5_full.png)

复现入口：

```text
dotnet build magic.csproj --nologo -t:Rebuild
python tests/run_regression_suite.py --pattern run_heavy_blow_presentation_regression.cs --jobs 1 --fail-on-output-error --lifecycle-correctness --verbose --log-file .tmp/heavy_blow_animation/cells-presentation.log
godot --path . --script res://tests/world_map/runtime/run_heavy_blow_presentation_regression.cs -- --visual --resolution=1280x720 --branch=hit --branch=tier3 --branch=tier5 --capture-dir=E:/game/magic/.tmp/heavy_blow_animation/cells-native-720
godot --path . --script res://tests/world_map/runtime/run_heavy_blow_presentation_regression.cs -- --visual --resolution=3840x2160 --branch=hit --branch=tier3 --branch=tier5 --capture-dir=E:/game/magic/.tmp/heavy_blow_animation/cells-native-4k
```

这些仍是使用真实命令与场景的受控战斗测试，非完整应用 E2E。编辑器复核可运行该场景入口，观察 10 TU 两格从空、单格填色到满格后挥击；无需手动连信号或添加节点。
