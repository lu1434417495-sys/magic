# Tools

这个目录放仓库级的开发与编排脚本。

适合放在这里的脚本：

- AI 编排器
- 开发辅助 CLI 包装器
- 与具体运行时模块无关的 repo-level 自动化

不适合放在这里的脚本：

- Godot 运行时会加载或依赖的脚本
- 明显绑定某个游戏子系统、资源流水线或场景数据的脚本

当前示例：

- `dev_check.py`
- `run_ralph_loop.py`
- `run_ralph_review_loop.py`
- `architecture_checks.py`
- `content_json_inventory.py`
- `export_config_html.py`

`dev_check.py` 是早期实验入口，不是 Codex 或日常开发的规范入口。

`architecture_checks.py` 目前是 report-only 架构边界扫描器。动态 `.Call/.Set` 检查会跳过已知 typed helper 与 AI stable snapshot builder，保留真正的 Godot 动态属性写入。`ToDictionary` 检查会跳过明确处在投影/输出边界的文件名片段，例如 `Projection`、`Payload`、`Snapshot`、`Summary`、`Trace`、`Registry`、`Def.cs` 和 `State.cs`。`GDictionary` 字段检查会跳过 UI、dev tools、persistence/headless、battle sim、内容 catalog/registry 和投影类文件，把注意力留给更可能泄漏 Godot 字典的核心运行时代码。

`scripts/utils/` 不承载 C# runtime owner；内容资源、状态、presentation 与平台基础设施分别放入对应 `scripts/systems/**` / `scripts/ui/` 目录。此目录保留的内容生产脚本包括书籍生成/校验、配置清单和资源辅助工具；使用前先阅读脚本的参数与输出位置，避免把生成物写入不该跟踪的位置。
