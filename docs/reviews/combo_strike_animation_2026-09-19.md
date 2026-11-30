# 连击动画实施与验证

日期：2026-09-19。基于 `E:\game\magic` 的共享未提交工作区，检查时 HEAD 为 `9d71a0f4`；这是当前检出的验证记录，不是已提交版本或 CI 证明。

## 第二版：四向真实动作帧

用户否定了首版整张站姿抖动的表现，选择保留手绘 2D，并要求四个方向各有对应图。当前正式代码已替换为战士的独立抬臂、蓄势、挥剑、接触和回收姿势；不旋转或倾斜攻击者整张图片。原有事实、费用、伤害和停止规则保持不变。

- 四张透明图集已保存并登记 36 个时序资源；实际方向为右前 / 左前 / 左后 / 右后。待机与 Guard 共用画面；少量生成姿势经人工选帧，避免反向剑势，最终帧复用 Guard。来源与完整提示见 [素材说明](../content/ui/battle_warrior_attack_art.md)。
- `BattleUnitAttackArt` 选择外观和方向；`BattleBoardController.AttackArt` 从正式 catalog 借用帧，逐帧校准双脚，动作保持固定像素尺度。缓存随 board 清空；不创建逐帧纹理。
- 下一段存在时回收到抬剑姿势接续攻击；最后一段直接归位，避免回收后多抬一次剑。首段起手、零段屏障反馈均使用真实姿势；锁向单位在收势和直接取消时立即恢复正式朝向贴图。
- 当前只制作战士外观的动作。其他角色外观保留各自原素材。同步内部反应仍按首版的阶段聚合边界呈现。
- 新增四向资产回归，场景回归检查实际 `UnitSprite.Texture`、脚锚、尺度，以及四向 × 锁向/普通 × 接触前/后直接取消。catalog 计数同步为 784 张贴图、786 个总资产，Windows 导出 smoke 的对应合同同步；本轮没有运行导出包验证。

本轮构建为 0 警告、0 错误。新增资源测试首次失败源于错误地要求每个 catalog 子资源都登记 `BorrowedStaticContent`；正式 owner 只锚定 catalog 根、通过根图持有条目。修正为与 canonical catalog 条目和重复解析结果同实例，并检查根与生命周期计数不增长，保留像素与脚点检查。

本轮最终 **8/8 定向入口通过**，均启用 `--fail-on-output-error --lifecycle-correctness`：动作资产、既有人物贴图、连击事实、连击场景、engine asset catalog、移动场景、影袭场景和重击场景。对应入口分别为 `run_battle_unit_attack_art_regression.cs`、`run_battle_player_sprite_regression.cs`、`run_combo_strike_presentation_facts_regression.cs`、`run_combo_strike_presentation_regression.cs`、`run_engine_asset_catalog_regression.cs`、`run_battle_movement_presentation_regression.cs`、`run_shadow_strike_presentation_regression.cs`、`run_heavy_blow_presentation_regression.cs`。最终仅修正新资产测试，随后重新构建并补跑该入口；生产实现与其余通过入口之间没有再次修改。定向 `git diff --check` 通过。

第二版本机证据目录为 `C:\Users\lu\.codex\visualizations\2026\09\19\01a0b84a-8034-7ff1-b040-1f86706f00f1\native-v2`。首次原生完整场景矩阵通过 720p 与 4K，随后调整连续收招姿势；最终版本重新录制四向 720p，并完成 12 秒正常 `_Process(delta)` 的 4K 实时循环。最终原生进程 exit=0、stderr 为空、生命周期 failures=0 / legacy_debt=0。

`capture-final/frames-East|South|West|North` 按实际攻击方向分别保存 116 个原生帧；`combo-four-directions-native.mp4` 依次右前、左前、左后、右后，先正常速度，再按半速重复同一录像。视频为静音原生帧编码，半速部分不代表游戏播放速度。`native-demo-stdout.log` / `native-demo-stderr.log` 记录最终实机结果。受控生产场景验证仍不等于完整应用 E2E、全套回归或 CI。

## 首版已实施内容（历史）

- 正式重复近战攻击按真实出手发布逐段事实；正式 `warrior_combo_strike` 自动使用该表现，未修改其费用、伤害、命中、段数或停止规则。
- `BattleRepeatAttackPresentationCapture` / `BattleRepeatAttackPresentation` 区分段前、resolver 返回时与完整段末快照。`BattleEventBatch` 的聚合作用域保留真实结算和日志，收拢段内子表现，避免之后重新播放旧状态。组外反击保留原有时序。
- `BattleRepeatAttackPresentationPlayer` / `BattleRepeatAttackEffect` / `BattleRepeatAttackVisualProfile` 实现一次短起手、交替紧凑出手、逐段接触与扣血、真实停止原因和收势。支持护盾、暴击、未命中、资源不足、屏障、死亡与长连击；跳帧按事件游标消费全部阶段，最多两条伤害浮字和三路短音频。
- 播放器接入既有 `BattleBoardController.ActionPresentation` 队列和 world / proxy 门控；不二次结算、推进 TU 或写存档。没有新增内容 schema 或存档格式。
- 原生复查修复了弧迹零宽尖端重复顶点导致的多边形三角化错误，以及动作完成后 `BattleBoard2D.Configure` 无条件重居中导致的镜头跳动。同战斗重建保留视角；新战斗、焦点改变、窗口缩放与手动重置保留各自聚焦规则。

首版人物使用正式四向站姿的整体姿态变换与局部程序特效，没有手臂挥击帧，该表现已被上面的第二版替换。同步装备反应通过真实阶段快照体现；直接 `ResolveEffects` 的装备触发技能没有独立分镜。段伤害数字取 resolver 聚合结果，可能含明确合并的触发伤害。

## 首版历史验证证据

`dotnet build magic.csproj --no-restore`：通过，0 警告、0 错误。

首轮最终相关回归 14/14 通过，均通过正式 runner，启用 `--fail-on-output-error --lifecycle-correctness`：

| 范围 | 入口 |
| --- | --- |
| 新增事实与场景 | `run_combo_strike_presentation_facts_regression.cs`、`run_combo_strike_presentation_regression.cs` |
| 既有重复攻击规则 | `run_fixed_repeat_attack_execution_regression.cs`、`run_repeat_attack_decay_multiplier_regression.cs`、`run_warrior_repeat_attack_mastery_bonus_regression.cs`、`run_warrior_repeat_skill_tier_regression.cs` |
| 反击与 delta | `run_battle_counterattack_action_contract_regression.cs`、`run_battle_counterattack_queue_regression.cs`、`run_battle_presentation_delta_regression.cs` |
| 既有场景表现 | `run_battle_movement_presentation_regression.cs`、`run_shadow_strike_presentation_regression.cs`、`run_chain_lightning_presentation_regression.cs`、`run_shadow_stitch_presentation_regression.cs`、`run_heavy_blow_presentation_regression.cs` |

相机修正后追加 8/8 通过，同样启用输出错误与生命周期门槛：重跑连击、移动、影袭、连锁雷电、影缝、重击场景，并新增验证 `run_battle_board_regression.cs` 和 `run_fireball_presentation_regression.cs`。两轮共覆盖 16 个不同入口；后一次构建仍为 0 警告、0 错误。

最终原生完整矩阵通过：1280×720 窗口、3840×2160 全屏，Godot 4.6.2 Mono / Vulkan Forward+，进程 exit=0、stderr 为空，生命周期报告 failures=0、legacy_debt=0。逐帧检查命中、护盾以及收招帧，最终刷新保持构图；另在相机修正后运行 20 秒正常 `_Process(delta)` 的 4K 实时循环，exit=0、stderr 为空。代码与文档的定向 `git diff --check` 无空白错误。

新增事实覆盖实际停止分支、首付拒绝、32 段上限、固定重复攻击、快照冻结、真实装备逐段反伤、锁向子动作聚合、连击组后反击、`MergeFrom` 及 movement 旁路数组聚合。新增场景覆盖正式命令 → proxy → delta → panel → player、四向、护盾 / 暴击 / 击杀、大体型与高差、长连击、0.9 秒跨帧、隐藏 / 重建清理以及输入和 TU 门控。相机修正追加完成瞬间及两帧后的视角保持断言。

测试不等于完整回归套件或应用 E2E；未运行数值模拟，也未声称新增了 Move → Repeat → Move 同批混排的场景验收。

## 复现入口与首版历史原生证据

入口：

```powershell
godot --path . --script res://tests/world_map/runtime/run_combo_strike_presentation_regression.cs
```

`MAGIC_COMBO_CAPTURE_DIR` 指定截图目录，`MAGIC_COMBO_CAPTURE_FRAMES=1` 额外保存 720p 连续帧；`MAGIC_COMBO_DEMO_SECONDS=60` 在 4K 正式棋盘实时循环执行受控命令。

演示加载生产 `world_map.tscn` / `BattleMapPanel`、正式技能定义与真实命令；仅单位布置及命中结果由测试固定，以便稳定查看停止分支。连续帧来自 Godot 实际渲染、以 1/60 秒推进正式播放器，编码为静音 MP4。原生实时循环另走正常 `_Process(delta)`，保留游戏音效。不是独立网页动画，也不是从主页开始的完整存档旅程。

首版本机证据目录（不能代表当前人物动作）：`C:\Users\lu\.codex\visualizations\2026\09\19\01a0b84a-8034-7ff1-b040-1f86706f00f1\native`。

- `focused-checks.json` 与逐入口日志：14 项首轮通过记录。
- `camera-checks.json` 与 `after-camera-*.log`：相机修正后的复查记录。
- `native-validation-stdout.log` / `native-validation-stderr.log`：原生 1280×720、3840×2160 验证。
- `native-demo-stdout.log` / `native-demo-stderr.log`：正常逐帧实时演示记录。
- `capture/`：直接来自原生 viewport 的关键帧；`combo-strike-native-final.mp4`：116 个原生 720p 帧编码为 60 FPS，包含三次命中、第四次落空和稳定收招。

当前实现说明见 [战斗地图呈现](../design/ui/battle_map_presentation.md)，设计决策见 [原提案](../archive/implementation-plans/landed/combo_strike_animation.md)。
