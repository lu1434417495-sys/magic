# 奥术飞弹动画验证

已接入正式有序目标槽结算、公共动作队列与动画制作工具。表现包含四向施法、紫蓝法球聚集、逐枚弧线飞弹、真实接触时的生命与护盾反馈、击倒后的剩余槽位消散，以及取消后的最终状态同步。

本次验证：

- `dotnet build magic.csproj --no-restore`：退出 0，0 警告、0 错误。
- `run_mage_arcane_missile_regression.cs` 与 `run_arcane_missile_presentation_regression.cs`：专项套件 2/2 通过，退出 0；启用输出错误与生命周期严格检查。
- `run_battle_animation_preview_regression.cs`：通过，退出 0；验证奥术飞弹的选择、1–6 发样例、重复定位、击倒消散，以及长接触停顿配合短收势的时序边界，并覆盖已有模板的预览流程。
- 原生 1280×720、3840×2160：正式世界/战斗棋盘专项均通过，退出 0，日志无 ERROR/WARNING，生命周期 `failures=0`、`legacy_debt=0`。检查了四方向起手/飞行、命中、收势和击倒画面；4K PNG 文件头尺寸为 3840×2160。

原生验证使用真实战斗命令和生产渲染路径的受控场景；不是自然玩家旅程。未执行完整常规套件、远程 CI 或数值模拟。

本地证据保存在忽略目录 `.tmp/arcane-missile/`：`regression-fixed.log`、`preview-final.log`、`native720.log`、`native4k.log`、`native720/`、`native4k/`，以及由原生阶段截图组成的 `arcane-missile.mp4` / `arcane-missile.gif`。复现方式与所有权说明见 `docs/design/ui/arcane_missile_presentation.md`。
