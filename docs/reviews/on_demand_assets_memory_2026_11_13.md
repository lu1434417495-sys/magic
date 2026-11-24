# 按需引擎资源与 256 图标导入：内存验证（2026-11-13）

当前 `E:/game/magic`，`main`，HEAD `3888b8a52b53493ce5ea4c68b350e97ee088df8d` 加共享工作区未提交内容。此记录只验证本次资源加载与导入优化；不代表平衡、AI 性能或覆盖率报告。

## 已落地行为

- 四类 typed engine-asset entry 只保存稳定 `asset_id` 与 `resource_path`。生产 catalog 的 1208 个 ID/路径逐项保留，根资源只外部引用五个 C# entry/catalog script。
- 发布阶段构建 plain immutable 描述索引，通过路径存在性、import 类型和文本资源根类型校验引用。技能／物品图标、敌人 sprite 与动画预设引用校验不解析媒体；核心回归验证 startup resolved-content count 为 0。
- 第一次资源请求才加载并锚定；code path 与 content ID 共用 canonical cache，动画帧复用底图。quiesce 后允许已缓存借用，禁止新加载；每个 resolver 的审计 key 独立，清理时不 Dispose 其他 owner 借用的共享资源。
- 动画图集的布局校验保留在显式完整诊断，并接到受尺寸约束的三个正式 player 首次使用路径。
- 703 张技能图标与 30 张物品图标的 `process/size_limit=256`。Godot 重新导入退出 0；逐项读取对应 `.ctex` 头确认 **733/733 为 256×256 像素**。733 张原 PNG 的 SHA-256 与修改前全部一致，原图未重采样、未移动。
- `project.godot` 关闭 text-resource binary conversion，使打包后仍能读取 `.tres` 根类型做轻量校验。asset ID 与存档 schema 无变化；不提供旧 catalog schema 兼容。

## 单进程测量

Godot `4.6.2.stable.mono.official.71f334935`，.NET 8，Debug。优化前后使用**同一临时项目路径、相同 runner 和启动参数**；每个 runner 各启动 3 个独立进程，隔离 `user://`，顺序运行。

优化前快照包含本次任务开始时的共享脏工作区和已存在的 `IgnoreDeep → Ignore` 改动。它是约 4GB 的可执行基线，不能冒充此前用户看到的 6GB 峰值。优化后同步配套源码、已构建程序集和真实重新导入的纹理。

使用 Win32 `GetProcessMemoryInfo`，20ms 轮询，并读取系统记录的 peak pagefile/private commit 与 peak working set。下表单位均为 **MiB**；私有内存列给 3 次峰值的中位数（最小–最大），工作集给峰值中位数。数据包含 native、CLR、测试及退出阶段，未测托管堆组成或 GPU 显存。

| Runner | 优化前峰值私有内存 | 优化后峰值私有内存 | 降幅 | 峰值工作集前 → 后 |
| --- | ---: | ---: | ---: | ---: |
| `run_process_content_host_regression.cs` | 4012.15（4012.11–4015.04） | 240.91（240.53–243.83） | 94.00% | 4127.76 → 363.64 |
| `run_battle_skill_tooltip_regression.cs` | 4044.01（4043.55–4044.30） | 331.32（328.82–332.98） | 91.81% | 4170.12 → 466.09 |

12 次测量进程均正常退出 0、断言 PASS、strict lifecycle report 无失败、无 Godot output error/fatal marker。操作系统文件缓存未清空；其他项目回归曾并行运行，因此不据这些数据宣称启动时间提升，也不推算全游戏峰值。

对应命令形状：

```powershell
dotnet build magic.csproj
godot --headless --editor --import --path .
godot --headless --path <isolated-project> --script tests/runtime/validation/run_process_content_host_regression.cs
godot --headless --path <isolated-project> --script tests/battle_runtime/presentation/run_battle_skill_tooltip_regression.cs
```

环境启用 `MAGIC_LIFECYCLE_STRICT=1`、`MAGIC_LIFECYCLE_TRACE=1`。测量工具、项目副本、原始日志与截图均为任务临时产物；此文保留统计与验证结论。首次清理时自动审批检查拒绝了目录递归删除命令。2026-11-14 已按用户后续要求，通过固定清单与逐项路径校验完成清理；原始临时文件不再保留。

## 验证

- 最终 C# build：0 warning、0 error，退出 0。
- engine asset catalog 回归：退出 0；覆盖发布零媒体加载、坏 ID／路径／类型、冻结描述、canonical 复用、跨 owner 图集共享、quiesce 与清理。
- 原生 Vulkan Forward+ 技能提示框回归：2560×1440，退出 0，已检查实际视口截图与图标／文字布局。
- 代码生成器工具测试：15 项通过、退出 0。Godot 自动创建且对应预期生成 C# 输出的 `.cs.uid` 不再被误判为 unmanaged；孤儿 UID 与其他未管理文件仍会拒绝，不改 UID 内容或生成输出。
- Windows 导出：Release 构建和打包成功；正向场景已完成 `AssertProductionCatalogPackaged`，实际解析纹理、技能／物品图标、场景、Shader 和十个独立 flame-mage 图标，并通过打包资源引用校验。随后完整 smoke 因**既有固定内容数量断言**失败：当前 items=398、diagnostics=0，旧断言仍要求170。完整 smoke 外层退出 1，后续负例未执行；不将其报告为完整打包 PASS。当时未更改该内容计数断言。2026-11-14 已修复为独立的导出前数量／哈希清单，并加固负例协议；冻结的当前源码副本上四个实际打包案例全部通过、外层退出 0，详见 `windows_export_validation_2026_11_14.md`。
- 完整 routine suite：`python -B tests/run_regression_suite.py --jobs 12 --fail-on-output-error --lifecycle-correctness --test-timeout-seconds 600 --user-data-root <task>/work/u --log-file <task>/logs/full.log`，**915/915 PASS、0 FAIL、外层退出 0**。所有 runner 正常完成；包含严格退出/lifecycle 与输出错误判定。该 suite 不包含平衡模拟、benchmark、应用 E2E 或 Windows 导出 smoke。

共享工作区原有全量回归在新 catalog 文本已切换、旧程序集尚未替换时受到 schema mismatch 影响；该轮启动失败不作为功能回归结论。本次配套构建后的完整重跑单独记录。


## 临时文件清理（2026-11-14 完成）

后续按用户明确要求完成清理，以下原先受阻的三个任务专用目标均已删除：

- `C:/Users/lu/AppData/Local/Temp/magic-animation/asset-demand-20261113-01a1d575/`：项目快照、测量／回归日志、截图与隔离 user data。
- `C:/Users/lu/AppData/Local/Temp/magic-icon-import-baseline-20261113.json`：原图与 import 修改前哈希基线。
- `C:/Users/lu/AppData/Roaming/Godot/mono/build_logs/d8b0abc8284f14a42de12f4150e96f4e_ExportRelease/`：隔离项目导出构建日志。

本轮新增的冻结副本与专用导出日志也已清理。实际清理清单、范围及最终完整打包证据见 [2026-11-14 Windows 打包验证](windows_export_validation_2026_11_14.md)。统计结论仍保留在本文；不再将已删除的临时产物作为可访问证据。
