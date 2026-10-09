# 内容策划与制作资料

本目录保存剧情、任务、战斗模式、信仰、装备套装、武器、书籍和物品目录等内容资料。

这些文档可以指导生产 JSON 内容及引擎资产制作，但不定义 C# 运行时 owner、save schema、战斗结算或 AI 合同。实现状态发生冲突时，以 [`../design/project_context_units.md`](../design/project_context_units.md)、对应当前实现文档、源码和测试为准。

种族、身份与任务叙事的统一创作口径见[种族与身份设定基准](lore/race_identity_canon.md)。该基准区分作者事实、人物学说和尚未实现的玩法，不代表生产配置已同步变更。

内容状态通过子目录表达：已实现的单项武器设计记录放入 [`weapons/implemented/`](weapons/implemented/README.md)；尚未制作的任务内容放入 [`quests/planned/`](quests/planned/README.md)。内容文档即使标记“已实现”，也不是项目架构真相源。

战斗内容入口：

- [`battle/objective_modes.md`](battle/objective_modes.md)：九种战斗模式的当前正式样例、关卡节奏、制作约束、难度阶梯与后续内容池。
