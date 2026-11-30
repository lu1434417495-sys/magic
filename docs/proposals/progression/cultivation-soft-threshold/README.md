# 修炼软阈值交互方案

[打开交互 HTML](index.html)。这是项目长期维护的设计文件，保存在本目录；不要将唯一副本移到用户目录、`.codex/visualizations/` 或临时缓存。

2026-11-22 恢复说明：旧用户目录中的原文件已不存在。本页从历史创建及修改记录恢复动态源码，v16 的部分成熟池/换法比较按项目保留规则和数据重建，再接回找回的 v17 原始章节代码。它不是原文件的逐字副本；旧浏览器物化的静态表改由页面运行时生成。阅读和运行不依赖恢复时使用的会话记录或临时文件。

页面保留 v16 资源和 v17 战斗候选的历史试算，参数与 [v17 设计记录](../practice_combat_parameters_v17.md)及 [v17 参数 JSON](../practice_combat_v17.json)配套。当前生产公式、词条与战斗规则见 [v18.7 修炼资源闭环](../../../design/progression/practice_growth.md)。

从项目根目录运行：

```powershell
python tools/design/assess_practice_combat.py
```

该命令默认检查本目录的 HTML 是否存在、内嵌 v17 参数是否与项目 JSON 一致，并核验费用算术。修改候选参数时，应同步维护页面与 JSON；交付链接使用本目录路径，文档内部使用相对链接。
