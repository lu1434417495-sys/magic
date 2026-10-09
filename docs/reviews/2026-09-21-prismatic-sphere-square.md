# 虹光法球 5×5 正方形范围验证

日期：2026-09-21。按后续要求，将虹光法球改为以施法格为中心的 5×5 格正方形；这是[首次原生表现验证](2026-09-21-prismatic-sphere-presentation.md)之后的范围调整。验证对象为本地共享工作区。

## 实现范围

- 生产屏障 profile 与技能效果 payload 同步配置为 `square`、`radius_cells=2`。实际覆盖含四角共 25 格，地图边缘沿现有网格规则裁剪。
- 正式阻挡、穿越、预览、AI 范围投影和视觉快照继续使用相同的覆盖格规则。没有新增技能 ID 分支或另一套视觉范围计算。
- 技能说明、HUD 屏障摘要和创建日志显示 5×5 格正方形。地面边界随覆盖格调整，上方保留现有虹彩穹顶、符文和七槽晶冠。
- 1～7 层各有对应亮槽、暗槽和外层主色；消耗、持续时间和七层效果沿用原规则。

## 执行结果

`dotnet build magic.csproj --nologo -v:minimal` 最终构建成功，0 警告、0 错误，退出码 0。

以下 6 个专项 runner 在开启 `--fail-on-output-error --lifecycle-correctness` 后全部成功退出；生命周期报告均为 `failures=0`、`legacy_debt=0`。

| runner | 主要验证 |
| --- | --- |
| `run_prismatic_sphere_regression.cs` | 生产 profile 和 payload、25 格与四角、边角跨界、地图裁剪、实际阻挡和破解 |
| `run_prismatic_random_chain_breaker_preview_regression.cs` | 随机连锁的破解预览 |
| `run_prismatic_sphere_special_entry_regression.cs` | 闪现等特殊跨界入口 |
| `run_prismatic_sphere_presentation_regression.cs` | 正式命令创建的 25 格快照、全部层数、接触和取消/退场 |
| `run_barrier_profile_schema_contract_regression.cs` | 屏障配置契约 |
| `run_battle_hud_typed_projection_regression.cs` | HUD 类型化投影 |

本地日志目录为 `.tmp/prismatic-square-20260921/`：`build-final.log`、`prismatic.log`、`run_barrier_profile_schema_contract_regression.cs.log`、`run_battle_hud_typed_projection_regression.cs.log`。`prismatic.log` 为追加日志，以末次 `Passed: 4 / Failed: 0` 及对应的 4 条成功完成记录为准。

首轮专项曾因共享工作区新加入的冰锥 WAV 尚未导入，在引擎资源目录初始化阶段失败，未进入屏障断言；记录另存于 `prismatic-before-import.log`。Godot 正式导入完成后重跑通过。中间构建曾遇到另一项正在编辑的冰锥测试编译错误；该文件更新后，最终构建成功。

## 原生画面

相同原生 runner 分别以 1920×1080、3840×2160 运行，均 PASS 且进程退出码 0，日志为 `native-1080.log`、`native-4k.log`。使用正式 `WorldMapSystem → BattleMapPanel → BattleBoardController` 渲染路径和实际命令/屏障事实。

- 两种分辨率均生成 7、6、5、4、3、2、1、0 的全部 PNG，逐一核对尺寸并检查画面。5×5 地面边界、四角、七槽晶冠、主色交接和全破退场正常。
- 保留四向、高差、远景、双实例、创建者跨界和蓝层石化停止的检查。
- 1080p 动作序列按 0.075 秒视觉时间采样，生成 `cast.gif`、`break.gif` 和 `passage.gif`；按正常速度播放，末帧短暂停留后循环。`prismatic_layers.gif` 为静态状态对照，不是连续战斗录像。
- 交付图集位于 `.tmp/prismatic-square-20260921/gallery.html`，可切换全部层数、查看动作动图与对应的原生 4K PNG。

本次属于受控原生场景与专项回归验证；未运行自然游玩 E2E、全量常规套件、数值模拟、性能基准或远程 CI。
