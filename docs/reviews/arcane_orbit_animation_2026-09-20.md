# 轨道法珠动画验证

## 红色瞬时反击调整

按反馈将反击改为来袭箭接触同帧启动：取消等待射击收势及独立法珠起手，红色力场脉冲后直线高速返回。生产预设飞行约 64–119ms，接触配合红白爆闪、力场冲击环、后仰、短停顿及短震；来袭飘字转交序列继续显示。召唤和常驻珠色同步为红色。

本轮验证：编译退出 0，0 警告/错误；1280×720 原生世界专项通过、退出 0，覆盖四向、命中/落空、护盾、击倒、长帧与取消。新增断言确认来袭接触同帧已发出反击、近距返回在 160ms 内完成、转交飘字不丢失且清理完整。预览专项 1/1 通过、退出 0；两项均启用严格生命周期，`failures=0`、`legacy_debt=0`。本轮没有重新运行全量套件或 4K 场景。

本轮证据在 `.tmp/arcane-orbit-red/`：`native720-current.log`、`preview.log`、`native720/` 及 `arcane-orbit-red.gif/mp4`。演示由原生截图按实际表现时钟间隔合成。第一次构建遇到并行写入的其他动画类型尚未生成；其后完整编译和以上检查通过。旧程序集启动失败的 `native720.log` 不属于本轮成功证据。

## 初版证据（调整前）

已接入正式自施、状态层数与弓弩反击结算。表现包括四向聚光结珠、按剩余数量环绕、补满、来袭射击后的独立法珠飞行，以及实际命中、护盾、落空和击倒反馈。动画制作工具提供召唤与反击样例。

本次执行证据：

- `dotnet build magic.csproj --no-restore`：退出 0，0 警告、0 错误。
- `run_mage_arcane_orbit_regression.cs`、`run_arcane_orbit_presentation_regression.cs`：专项 2/2 通过，套件退出 0。覆盖原有规则、冻结事实、四向/等级数量、补满、最后一珠、父箭和反击血量时序、长帧、取消、状态移除与拒绝命令。
- `run_battle_animation_preview_regression.cs`、`run_combo_strike_presentation_facts_regression.cs`、`run_battle_action_participant_playback_regression.cs`：各 1/1 通过，串行执行退出 0。验证预览暂停/定位与现有聚合、参与者投影。
- 以上 headless 检查均开启 `--fail-on-output-error --lifecycle-correctness`，生命周期 `failures=0`、`legacy_debt=0`。
- 原生世界专项分别在 1280×720 与 3840×2160 通过，退出 0；同样启用严格生命周期，无 ERROR/WARNING。检查四向召唤、环绕层次、飞行、接触、飘字和收势画面。4K 原始截图实际为 3840×2160。

原生验证采用真实命令与生产世界/棋盘的受控场景，不代表自然玩家旅程。未执行完整常规套件、远程 CI 或数值模拟。

忽略目录 `.tmp/arcane-orbit/` 保存 `regression.log`、`shared-regression.log`、`native720.log`、`native4k.log` 及截图目录。`arcane-orbit.mp4` 和 `arcane-orbit.gif` 由 48 张原生阶段截图按表现时序组成，无音轨。

所有权、制作入口与复现变量见 [轨道法珠表现](../design/ui/arcane_orbit_presentation.md)。
