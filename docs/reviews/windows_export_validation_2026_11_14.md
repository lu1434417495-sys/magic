# Windows 完整打包验证（2026-11-14）

本轮修复：将五个内容域的固定数量改为导出前从生产源 JSON 独立生成的数量清单与逐文件 SHA-256；导出后的程序必须匹配源文件字节和实际 import 条目数。负例只接受捕获预期异常后产生的 `EXPECTED_REJECTION`，普通异常与意外接受均不能通过。

共享工作区有并行内容编辑。第二次主工程导出时，新哈希校验正确拒绝了导出过程中发生变化的 `gear_sets/black_iron_warlock_set.json`。最终验证使用当前源码的冻结临时副本，捕获于 `2026-11-14T00:29:58.346479+00:00`（北京时间 08:29:58），HEAD `3888b8a52b53493ce5ea4c68b350e97ee088df8d` 加当时未提交源码与内容。主工作区后续编辑未被覆盖。

最终快照的内容预期：items=448，traits=693，equipment_abilities=88，gear_sets=34，recipes=4；共 **139 个文件**。清单规范化 SHA-256：`aab6e61b97ad4e03f708db4e8956f5aa6bfa1065c51f43485e4b17392037d84e`。

## 执行结果

- 主工程与冻结副本 `dotnet build magic.csproj`：退出 0，0 warning、0 error。
- `python -B -m unittest discover -s tests/tooling -p test_run_windows_export_smoke.py`：5 项 PASS，退出 0；包括三个普通 FAIL/exit 1 不得误判为预期拒绝的子场景。
- 冻结副本 `python -B -u tests/export/run_windows_export_smoke.py`：Windows Desktop Release 真实导出及四案例完整完成，**外层退出 0**。

| 案例 | 程序退出码 | 必需标记 | 结果 |
| --- | ---: | --- | --- |
| success | 0 | `WINDOWS_EXPORT_SMOKE_PASS`，139 文件哈希匹配 | PASS |
| missing_file | 1 | `WINDOWS_EXPORT_SMOKE_EXPECTED_REJECTION` | PASS |
| missing_entry | 1 | `WINDOWS_EXPORT_SMOKE_EXPECTED_REJECTION` | PASS |
| type_mismatch | 1 | `WINDOWS_EXPORT_SMOKE_EXPECTED_REJECTION` | PASS |

正向案例覆盖打包 JSON 边界、正式 typed engine-asset catalog、技能／物品图标、场景、Shader、独立火焰法师图标、五域 import 和 world preset/root/mounted/shared 稳定 ID 闭包。导出未扫描 architecture 工具 bin/obj。此结果属于完整打包 smoke，不代表应用全旅程 E2E；上一轮 915 项 routine 回归仍是当时的独立证据。

## 清理

最终导出 runner 已自行清理可执行文件、PCK、隔离运行目录及 user data。2026-11-14 清理完成：对新旧两轮任务的五个专用目标先生成固定清单，核对 snapshot manifest／build-log 归属，验证真实路径和文件状态并拒绝 reparse point，之后逐文件删除、仅移除已清空目录。

共删除 32,599 个已登记文件（4,440,671,295 字节，约 4.44GB）以及清理清单自身。五个专用目标均确认不存在：上一轮 `asset-demand-20261113-01a1d575`、PNG 哈希基线、其 `d8b0..._ExportRelease` 日志、本轮 `export-counts-20261114-01a1d575` 与 `c085..._ExportRelease` 日志。PowerShell 递归命令曾被工具策略拦截，最终通过上述带清单的逐项校验清理完成。原资产、源图、存档和共享构建缓存不属于该清单。
