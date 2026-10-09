# 技能进度快照证据

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

主交付：[`skill_progress_2026-09-20.html`](skill_progress_2026-09-20.html)。

2026-10-04 更新，保留原 HTML 路径及人工备注存储键。本次读取共享工作区生产 JSON，展开文件内模板并应用已核对的导入默认值。共 705 项、无重复 ID；694 主动 / 11 被动。动画归类为 47 项有当前接线及历史原生记录、20 项已接线待验收、627 项未发现专属接入、11 项施放动画不适用。书本技能静态复核候选为 140 项；提示可以重叠，不是确定缺陷。

- `skill-offline.json`：本次从当前源码构建独立 CLI 后执行，705 项、0 诊断、exit 0；构建退出 0、0 警告、0 错误。`offline-build.log` 保留首次生成时的历史构建日志。本次独立 CLI 不启动 Godot，不证明完整内容发布、跨域引用、资源、战斗或平衡通过。
- `skill-progress.json`：完整条目、来源位置、已展开配置、专项记录、现存画面、直接提及技能 ID 的测试/文档索引，以及本次来源文件 SHA-256。
- `current_routes.py`：按当前配置、事实捕获与正式播放器分派核对的动画分类；包括新范围样式、射击、轨道、换位及虹光法球。命中接线不等于运行通过。
- `history_updates.json`：明确关联技能与已核对的专项验收文档，补入截至 2026-10-02 的已有记录。未将仅制作样片、提案或普通源码提及计为验收完成。
- `report-checks.json`：21 项离线 HTML/DOM 检查通过，exit 0。包括筛选、搜索、分页、备注保存、记录恢复、导出、指纹过期提醒、全部文件引用和来源一致性；无脚本运行错误。
- 本次通过本机 HTTP 预览，在浏览器检查最新统计、球形闪电搜索及详情证据，并检查页面截图。未执行完整响应式矩阵或原生游戏视觉验收。

未修改游戏配置或运行时代码；未重跑游戏、历史专项回归、全量常规套件、BattleSim 或 CI。历史验收与本次检查在页面中分列。人工检查初始为空；浏览器自动保存只影响该浏览器的 localStorage，导出 JSON 可用于迁移。

## 当前可复核入口

旧 `generate_report.py`、`current_routes.py` 与 `report_template.html` 是生成本时点报告的一次性历史脚本，已经外置，不再是仓库维护入口。当前生产技能目录可从仓库根目录通过正式 runner 复核：

```powershell
dotnet build magic.csproj
python tests/run_regression_suite.py --pattern run_skill_json_directory_round_trip_regression --stop-on-failure
python tests/run_regression_suite.py --pattern run_skill_canonical_json_schema_regression --stop-on-failure
```

这些 runner 验证当前内容导入与 schema 契约，不会重建 2026-09-20 的 HTML、历史动画分类或当时的浏览器检查结果。

