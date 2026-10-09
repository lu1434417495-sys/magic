# 影缝实现验证记录

日期：2026-09-19。范围：用户批准的影缝数值、锁向机制、AI、预览和动画，以及相关朝向与表现交叉路径。证据来自当前共享工作区，按受影响路径分批运行；不是全量回归、数值平衡模拟或完整玩家旅程，也不代表其他并行修改已完成验收。

## 实现结果

正式入口为 `data/configs/json/skills/warrior_11.json` 中的 `warrior_shadow_stitch`。保留审核数值：匕首/短剑、相邻1格、1AP；0–2级 W+1D4，3–5级 W+1D6；体力22/22/20/20/18/18，冷却80/80/80/80/80/60TU。熟练度曲线40/60/100/150/210，成长进度敏捷40、意志20。

命中且目标存活才施加锁向；护盾全吸收仍可施加，精准免疫可阻止。重复攻击仍结算伤害，但有效锁向不刷新、不替换方向、不追加状态熟练度或成功特效。锁向结束条件为下次正常行动结束或80TU，先到者生效；结束时先禁止选向再消费，硬控跳过不消费正常结束标记，提前到期/净化后恢复自由选向。

受影响者可移动和攻击任意合法目标。攻击动画临时转身，防御脚标和反击判定保持真实方向，收招还原；连击每段结束也恢复。针线仅在实际新增状态时收束，持续标记随单位移动，解除时短暂松线淡出。当前规则与所有权见[锁向与影缝](../design/battle/facing_lock.md)。

## 构建、导入和数据校验

- `dotnet build magic.csproj --no-restore -t:Rebuild`：PASS，0警告、0错误；最终日志 `.tmp/shadow_stitch_final_build.log`。
- skills schema 正式导出：exit 0；日志 `.tmp/shadow_stitch_schema_export_final.log`。
- 全域 schema `--check`：31/31、exit 0；日志 `.tmp/shadow_stitch_schema_check_final.log`。
- skills 离线 CLI：706项、0诊断、exit 0；日志 `.tmp/shadow_stitch_cli_final.log`。离线校验与正式 Godot 目录发布、战斗回归分别验证，不互相替代。
- `git diff --check`：PASS。

导出复现入口：`godot --headless -s res://scripts/tools/run_content_json_schema_export.cs -- --write --domain=skills`，检查时使用 `--check`。离线 CLI 使用 `tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj`，参数为 `--domain skills --input data/configs/json/skills`。

## 定向回归

以下20个独立 runner 均 PASS、进程退出码0。fixture/表现修正后重跑对应失败或受影响项；其余保留本轮已通过结果，没有将早期启动失败计作通过。Godot 测试均有正常生命周期报告，`failures=0`、`legacy_debt=0`。AI mutation guard / score adapter 会主动触发非法输入诊断，这是其负向断言的一部分。

| 范围 | Runner |
|---|---|
| 影缝内容、等级、命中、免疫、重复、熟练度、LOS、clone/codec、预览 | `tests/battle_runtime/skills/run_shadow_stitch_content_regression.cs` |
| 锁向四向/侧背、移动、冲锋、攻击反击、时限与正常结束 | `tests/battle_runtime/skills/run_shadow_stitch_facing_regression.cs` |
| AI 机会收益、零收益边界、trace、投影只读 | `tests/battle_runtime/ai/run_battle_ai_facing_lock_regression.cs` |
| 原朝向合同 | `tests/battle_runtime/runtime/run_battle_facing_regression.cs` |
| 影缝原生表现 | `tests/world_map/runtime/run_shadow_stitch_presentation_regression.cs` |
| 连击锁向收招与原有表现 | `tests/world_map/runtime/run_combo_strike_presentation_regression.cs` |
| JSON 导入 | `tests/runtime/validation/run_skill_json_import_contract_regression.cs` |
| canonical schema | `tests/runtime/validation/run_skill_canonical_json_schema_regression.cs` |
| 影袭方向机制 | `tests/battle_runtime/skills/run_shadow_strike_facing_regression.cs` |
| 逐步移动表现 | `tests/world_map/runtime/run_battle_movement_presentation_regression.cs` |
| 已有状态控制 | `tests/battle_runtime/skills/run_mage_sleep_dust_regression.cs` |
| AI adapter | `tests/battle_runtime/ai/run_battle_ai_score_context_adapter_regression.cs` |
| AI 变更守卫 | `tests/battle_runtime/ai/run_battle_ai_mutation_guard_regression.cs` |
| AI 决策选择 | `tests/battle_runtime/ai/run_battle_ai_score_selection_regression.cs` |
| AI 攻击预览 | `tests/battle_runtime/ai/run_battle_ai_unit_attack_preview_regression.cs` |
| 状态序列化 | `tests/battle_runtime/state_schema/run_battle_status_effect_state_schema_regression.cs` |
| 表现 delta | `tests/battle_runtime/presentation/run_battle_presentation_delta_regression.cs` |
| 连锁闪电表现 | `tests/world_map/runtime/run_chain_lightning_presentation_regression.cs` |
| 影袭表现 | `tests/world_map/runtime/run_shadow_strike_presentation_regression.cs` |
| 技能条件 | `tests/progression/schema/run_skill_requirements_typed_regression.cs` |

前8项日志分别为 `.tmp/shadow_stitch_content_final.log`、`.tmp/shadow_stitch_facing_regression_final.log`、`.tmp/battle_ai_facing_lock_regression_current.log`、`.tmp/battle_facing_regression_current.log`、`.tmp/shadow_stitch_native_final.log`、`.tmp/combo_facing_lock_native_final.log`、`.tmp/shadow_stitch_import_final.log`、`.tmp/shadow_stitch_canonical_final.log`。其余12项使用 `.tmp/stitch_verified_<runner文件名>.log`，由 `tests/run_regression_suite.py --jobs 2 --lifecycle-correctness --fail-on-output-error` 分别运行，并核对退出码与最终计数。

## 原生画面

原生 Godot Forward+ / Vulkan 分别在1280×720及3840×2160运行正式命令到 delta、WorldMapSystem、BattleMapPanel、BoardController 的表现链。影缝检查四向命中、落空、护盾、免疫、击杀、重施、锁向技能攻击、锁向普通攻击、移动、解锁及取消/销毁清理。最终产出76张PNG，目录 `.tmp/shadow_stitch_native_final/`；连击另产出133张PNG，目录 `.tmp/combo_facing_lock_native_final/`。

人工查看最终4K命中与松线图，确认针线收拢在脚下；核验锁向攻击的临时转身、固定脚标、收招还原，以及连击 Impact → Recovery 的还原。原生 runner 使用受控战斗夹具，不是从登录开始的应用E2E。截图和日志保留在临时证据目录，不作为正式美术素材。

代表帧：

- [4K影缝命中](../../.tmp/shadow_stitch_native_final/hit_East_3840x2160_23.png)
- [4K锁向普通攻击收招](../../.tmp/shadow_stitch_native_final/locked_basic_East_3840x2160_36.png)
- [连击锁向收招](../../.tmp/combo_facing_lock_native_final/locked_East_1280x720_Recovery_contact_4.png)

## 验证中修正与边界

修正了省略重施策略时的 DTO 默认值，并将“无额外豁免但需检查精准免疫”的正式定义校验限定到 typed 锁向状态。同步 schema 导出合约时，影袭表现的 None wire 值统一为 `none`，拒绝显式空字符串；移除已有非空 Windup 样式属性上冗余的 null 元数据，没有放宽导出器。

AI 仅估算当前站位下其他友军首次可支付攻击的侧背收益，不预测移动、净化或多回合最优行动。此次未执行完整例行回归、BattleSim、外部CI或完整应用E2E，未提交工作区。
