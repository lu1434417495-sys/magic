# 影袭动画验证记录

日期：2026-09-19。范围：当前共享工作区中的影袭动画实现，不是全量回归或完整玩家旅程。

## 实现

正式内容通过 `rear_attack_profile.presentation_style = shadow_blink` 选择表现。不可变事实携带实际落位、接触时伤害、命中与背击追加结果；表现层只播放，不重复扣费、伤害或推进 TU。普通移动与影袭共用有序队列及输入门控。

跨格约 0.64 秒，原地约 0.40 秒。现有四向立绘配合溶解 shader、残影、非对称烟缕、短刀光、受击反馈和六个原创合成音效；原地不消失，落空保留落位，护盾全吸收不播放掉血受伤反馈。击杀目标保留到接触后再消失。

当前所有权和限制见 [战斗地图呈现](../design/ui/battle_map_presentation.md)。聚合影袭事实不逐段复现伤害内部的预置法术反应，最终刷新仍读取完整运行时结果。

## 验证结果

`dotnet build magic.csproj --no-restore`：通过，0 警告、0 错误。

以下 8 个定向 runner 均通过 `--fail-on-output-error --lifecycle-correctness`。最终日志无 ERROR / FATAL，生命周期报告 `failures=0`、`legacy_debt=0`。

- `tests/battle_runtime/skills/run_shadow_strike_facing_regression.cs`
- `tests/world_map/runtime/run_shadow_strike_presentation_regression.cs`
- `tests/battle_runtime/presentation/run_battle_presentation_delta_regression.cs`
- `tests/world_map/runtime/run_battle_movement_presentation_regression.cs`
- `tests/runtime/validation/run_skill_json_import_contract_regression.cs`
- `tests/runtime/validation/run_skill_canonical_json_schema_regression.cs`
- `tests/battle_runtime/rules/run_battle_damage_preview_range_contract_regression.cs`
- `tests/battle_runtime/runtime/run_battle_facing_regression.cs`

原生 Godot Forward+ / Vulkan 场景 runner 退出码 0：在 1280×720 和 3840×2160 下各执行四向背击、侧面、正面、落空、原地、护盾、暴击、击杀、大体型跨高差及落点高差，共 26 个场景。另检查取消、无资源拒绝、连续真实动作的队列顺序和一次完成刷新。测试使用受控单位和正式 `IssueBattleCommand → delta → WorldMapSystem → BattleMapPanel` 链；不是从角色创建开始的 application E2E。

人工查看最终原生帧，确认完整人物和血条入镜、溶解 alpha、实际落点、刀光接触、背击提示和大体型高度。连续原生帧导出无声 GIF，动作部分按 50 fps 播放，首尾额外停留用于观看。

本地证据在 `.tmp/shadow_strike_animation_*_final.log`、`.tmp/shadow_strike_animation/native_final/` 和 `.tmp/shadow_strike_animation/shadow_strike_preview.gif`。截图和日志不进入正式素材目录。原生复现可设置 `MAGIC_SHADOW_STRIKE_CAPTURE_DIR`；`MAGIC_SHADOW_STRIKE_CAPTURE_SEQUENCE=720` 额外保存 720p 连续帧。

验证中修正：显式 null 样式的严格导入检查、足迹逐格高度、刀光身体锚点、重复清理的幂等性、原地动画阶段，以及混合队列测试违反普通移动锁定规则的前置。最终共享工作区 `git diff --check` 通过。未执行全量回归、数值模拟或提交。
