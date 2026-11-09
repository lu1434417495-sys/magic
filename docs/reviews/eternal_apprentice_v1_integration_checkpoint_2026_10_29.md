# 永恒学徒《未竟之课》集成检查点

日期：2026-10-29。此记录属于聊天 `01a184db-9340-7d00-be11-d1d931e4c921`，依据现已归档的[v1 设计](../archive/design/eternal_apprentice_set_detailed_design_v1.md)；不是《未完之书》v2 的验收。

> 2026-10-30 状态更新：用户明确选定加强版《未完之书》v2，版本归属冲突已解决。本文保留当时的通过与失败证据，不表示当前工作树仍处于冲突或启动失败。现行内容及 v2 验收见[实现文档](../design/inventory/eternal_apprentice_set.md)。

## 并发变更前的结果

已接入十件生产内容、3/6/9/10 阈值、个人观察、临摹/研习独立技能入口、共享冷却、成长隔离、严格状态投影、单件能力、AI、HUD、免费丢弃与日额度写回。

`dotnet build magic.csproj --no-restore` 退出 0，0 警告、0 错误。以下 20 个聚焦 runner 在分组串行执行中通过，均由 `tests/run_regression_suite.py --fail-on-output-error --lifecycle-correctness` 观察到正常退出 0：

- 本套新增 10 项：`run_eternal_apprentice_content_regression`、`run_eternal_apprentice_acquisition_regression`、`run_eternal_apprentice_actions_regression`、`run_eternal_apprentice_usage_persistence_regression`，以及 `run_temporary_skill_{runtime,progression,state_schema,discard,ai,hud}_regression`。
- 相邻 10 项：`run_mage_blur_regression`、`run_battle_status_source_contribution_regression`、`run_battle_status_effect_state_schema_regression`、`run_battle_unit_state_schema_contract_regression`、`run_battle_ai_equipment_granted_skill_regression`、`run_equipment_skill_usage_tooltip_regression`、`run_battle_skill_entry_identity_regression`、`run_equipment_granted_skill_selection_regression`、`run_battle_local_illumination_regression`、`run_lightbringer_usage_lifecycle_regression`。

约 22:07，HUD runner 使用 Vulkan / Forward+、1920×1080 运行并退出 0；已目检正式技能面板的等级、47 MP、160 TU 冷却、剩余两次、截止 300 TU 和丢弃按钮。持久化 runner 实际经 facade 结算、卸载与磁盘重载，确认戒指/书日额度及同日重装、次日恢复；临时状态未永久化。自然观察由独立 runtime runner 验证，持久化 runner 为创建授权预置观察事实。

未做全量 routine suite、BattleSim 平衡、自然 rank 12–20 获取旅程。异常事务只恢复资源、冷却与相关授权/次数账本，不回滚目标伤害、状态、随机数、时间轴或任意外部回调。

## 2026-10-29 22:24 后的工作树边界（历史）

另一活跃聊天 `01a184db-a479-7af2-9455-fc2e37518e60` 同时收到用户对《未完之书》v2 的落地指令，开始复用并修改同一套装的生产文件和通用机制。文件时间显示 `items/eternal_apprentice_set.json`、`skills/equipment_eternal_apprentice.json` 在 22:24:15 更新，`equipment_abilities/eternal_apprentice_set.json` 在 22:24:28 更新。目录出现 `copy_cinder_bolt`、`study_blink`、`study_dispel_magic` 等 v2 入口，已与本检查点的三法术书目不同。

最后一次原生 HUD 复验因此在内容启动阶段退出 1，报告 34 项内容校验错误，包括新内部技能的 `mastery_curve` 长度和启迪的 `forced_weapon_confusion` 配置。此时另一聊天仍在实施中，该失败不是它最终版本的验收结论。

以上通过结果只属于并发替换前已检查的实现，不能证明当时的混合工作树通过。没有覆盖或回退另一聊天的改动；当时已向用户询问最终采用哪份方案。2026-10-30 用户确认采用 v2，后续工作以 v2 为准。

已核实本任务目录 `C:\Users\lu\AppData\Local\Temp\magic-animation\eternal-apprentice-20261029-landing` 仅包含本次截图与日志；递归删除被工具自动审批拒绝，原因仅为 `blocked by policy`，改用核实后的绝对 `-LiteralPath` 仍被拒绝。未改用其他方式绕过，该目录暂时保留，后续需完成清理。
