# 本地 Skills / AGENTS 优化记录

日期：2026-09-20。范围：本地指令维护，不修改游戏机制、生产资源或正式测试。

## 结果与证据边界

检查了仓库 13 个与个人目录 9 个普通 skill 的入口清单，结合 11 个近期 session、66 条用户消息和选取的相邻完成回复，修改其中 18 个 skill、两份 `AGENTS.md`、10 份参考文件及 3 份 UI 元数据，共 33 个指令文件。本报告另计。

18 个入口正文由 177,036 字符降至 89,557 字符，减少约 49.4%；行数由 2,608 降至 1,143。这是入口文本体积，不是实测 token 节省或任务提速。Godot 主题索引移到按需参考文件，原有主题库仍保留。

所抽样 session 的 `turn_context.model` 均记录为 `gpt-6-astra`。没有旧模型同题对照，因此不能把每次返工归因于模型升级。本次修改针对可直接检查的指令冲突、过时数据入口和明确的用户纠正。[OpenAI 官方提示指导](https://developers.openai.com/api/docs/guides/latest-model#prompting-best-practices)也建议检查技能与 AGENTS 中的冲突、重复确认、输出结构及过宽测试要求；这里按项目证据取舍，未照搬整套提示。

## 从 Session 得到的约束

以下引用是历史需求和反馈，不作为当前代码已经实现的证明。行号指对应原始 JSONL；完整路径保存在本机证据包。

| Session / 原始行 | 观察 | 本次处理 |
|---|---|---|
| `01a0a052-2115-7482-bbcc-61406b220dfc:253` | “不能每次都去查询全技能和全系统强度来判断技能强度” | 保留强度评估机制，复用未变依赖和少量相关锚点；单技能迭代不默认重扫目录。 |
| 同上 `:587,677` | 获准落地后，熟练度计算与成长节奏仍被指出缺失或不合理 | 完整重设计及收益/等级变化必须包含熟练度节奏；不把某个技能的 60–100 场目标泛化成所有技能规则。 |
| `01a0aabc-a382-7f03-86e2-efc83b865e42:226,357` | 换候选，以及“没什么特点，单纯位移么” | 保留候选排除与战术角色判断；不给所有非标准技能机械套用普通等级模板。 |
| `01a0b84a-8034-7ff1-b040-1f86706f00f1:1265,1278` | 回复已有专项与原生验证，随后用户仍指出“只有人物图片震动”，要求真实攻击动作 | 把运行成功与观感验收分开；动作检查起手、接触、回收、实际比例与遮挡。 |
| 同上 `:1429,1896` | 先要求四方向，后明确扩大到所有职业 | 已明确的朝向覆盖必须完成；全职业扩展按实际授权，不由局部动画任务自动触发。 |
| `01a0b812-9282-7ab3-b425-d5bace3b142a:2241,2315` | 伤害数字不明显、遮住人物 | 实际场景检查字幕可读性和人物净空，不用逻辑回归替代画面验收。 |
| `01a0b815-7c59-7df1-94f1-caaa0e34da7b:2244` | 蓄力格子高度、宽度不美观 | UI 调整复用现有风格，在运行比例下验收；取消通用营销页构图对 HUD 的强制套用。 |
| `01a0b7cb-921b-7583-8d5f-930c5f4f00e4:395` | AI 可以知道一些信息，但不应直接否决玩家决策 | 分离命令合法性、AI 战术排序与玩家可见信息。 |
| `01a0b943-571f-7200-a42f-c5d332b2fa31:9` | 用户提供的分析指出预算分支不可达、备用路径算法没有生产调用 | 决策前核实调用、分支可达性和实际合同，不把未验证的内部细节留给用户裁决。该材料本身仍是待核实输入。 |
| `01a0af15-c53a-7a00-8f18-8257049b0ed3:723,730,1133` | 先完成全量原因分析，用户再授权修复，并允许移除文本长度断言 | 保留全量任务完整执行与因果分析；区分诊断和修复授权，语义断言优先于偶然长度/hash。 |
| 多个动画与架构 session | “按你的意见来做吧”“改正式代码”“按你的方案做修复” | 既有批准跨轮次有效；从设计/审查切换到已批准实施，不再启动同一审批循环。 |

另外读取了 `01a0acd3-22a9-7c23-85de-94ef49549053`（全屏）、`01a0bae6-23b7-76b1-a81f-32ff289a9af8`（旋风斩）、`01a0bb3a-84cb-70f2-931f-a06489a249c9`（动画通用架构）。没有把历史截图、测试数量或历史 PASS 写成当前工作区事实。

## 修正的静态指令问题

- 仓库 `AGENTS.md` 同时要求 `dotnet build` 又声称无需单独构建，且仍以 GDScript 为主。改为 C#、先构建再运行 Godot，并保留 JSON → typed definition 的当前链路。
- 内容 skill 的开头已承认 JSON，后续步骤却仍要求编辑旧 `.tres`。技能、任务、装备与 AI 的相关入口及参考矩阵统一到生产导入链。
- `godot-master` 把所有 Godot 工作都吸收到自身，还强制 Signal Bus、Resource 数据真相和 RefCounted 容器。改为按需引擎参考；仓库 owner 与语言约定优先。
- 通用 `code-review` 无条件先询问五选一范围，按行数强制拆分，并把图片等二进制一概视为不宜入 Git。改为从请求和 Git 推定范围，以实际缺陷和资源用途判断。
- `gh-fix-ci` 在明确“修复”请求之后仍要求额外计划和批准，最后只建议重新跑测试。改为完成已授权的局部修复与验证，区分本地结果和远端 SHA 的 CI。
- Godot UI skill 强制七段输出和把编辑器检查交给用户。改为按能力完成原生检查，输出结果、画面与实际缺口。
- 通用前端设计要求 hero、强图片和固定动画数量，容易误用于游戏 HUD。把这些要求限定为适用的新页面设计，局部 UI 调整沿用现有风格。
- staged review 的空白/冲突检查原先固定检查工作文件；改为跟随 staged、unstaged 或 commit 边界。

## 修改清单

| 入口 | 主要调整 |
|---|---|
| `algorithm-design` | 小修复不强制多方案/完整设计包；先证实 owner 和可达路径。 |
| `design-godot-skill` | JSON 真相、模式与既有批准、有限评估、熟练度节奏、按需参考。 |
| `design-quest-content` | JSON 任务链；旧 TRES 扫描器不再作为生产盘点入口；保留奖励和事务约束。 |
| `weapon-ability-landing` | 生产 JSON、已有批准、明确 TU、真实装备/战斗链；去除文字小改的固定 TDD 流程。 |
| `battle-ai-engineering` | 清单扫描按需；JSON 导入；合法性、效用、玩家信息分离。 |
| `evolve-equipment-ability-runtime` | 框架清单按需；生产导入边界和全链路矩阵对齐。 |
| `godot-test-writing` | 测试与改动相称；保留确定性排序合同测试；全量请求和日志诊断独立。 |
| `godot-code-review` | 明确范围不再问卷；按所选 diff 检查；先问题和证据。 |
| `review-godot-design` | 单问题不强制 ledger；已授权修复不再套设计 gate。 |
| `mixed-worktree-delivery` | 辅助脚本可选；保留精确暂存；锁/权限阻塞解决后可继续原已授权操作。 |
| `battle-performance-evidence` | 未测假设与正式测量分开；只在请求覆盖率时查覆盖率链。 |
| `battle-sim-analysis` | 报告分析不自动重跑模拟；复用批准的规模和设置。 |
| `brainstorming-manual` | 保留 explicit-only 策略；删重复模板；获准实施即退出 brainstorming。 |
| 个人 `godot-master` | 从强制总入口改为按需引擎库；保留主题索引。 |
| 个人 `godot-ui-and-signals` | 尊重 C#/snapshot owner；实际动作、遮挡、输入和原生场景验收。 |
| 个人 `code-review` | 去范围问卷、行数门槛、全类别表；保留原作者元信息。 |
| 个人 `gh-fix-ci` | 明确修复授权即可推进；不重复认证和计划 gate。 |
| 个人 `frontend-skill` | 营销页与应用/HUD 分场景；取消通用固定动画数量。 |

仓库指令在 [AGENTS.md](../../AGENTS.md) 与 [.codex/skills](../../.codex/skills/)；个人指令在 [个人 AGENTS.md](C:/Users/lu/.codex/AGENTS.md) 与 [个人 skills](C:/Users/lu/.codex/skills/)。个人改动不在本仓库的 Git diff 中。

未改 `.system`、插件缓存、模型配置、记忆文件及其他四个普通个人 skill（`develop-web-game`、`jupyter-notebook`、`playwright`、`security-best-practices`）。现有 `brainstorming-manual` 的自动调用禁用设置保持不变。

## 验证

- 18/18 skill 通过系统 `quick_validate.py`：frontmatter、命名、description 及 scaffold 检查。
- 129 个修改文件中的 Markdown 相对链接存在；3 个修改后的 `agents/openai.yaml` 可解析，默认提示包含 skill 名，policy/dependencies 未改变。
- 修改内容与本次写入清单一致，无额外覆盖；无尾随空白；`git diff --check -- AGENTS.md .codex/skills` 通过。
- 按 `skill-creator` 的独立 forward-testing 指引做了五个场景的只读行为推演：批准动画实施、只做技能设计、全量原因分析、明确 CI 修复、staged review。未发现阻断；其中发现的 staged 检查边界歧义已修复。
- 该推演只检查下一步决策与完成证据，不是五项真实游戏/CI 工作的执行，也不是新旧提示的同题性能评测。
- 没有修改游戏代码或资源，因此本次没有运行游戏构建、Godot 回归、模拟或 CI。没有提交或推送。

## 本机备份与复核

原文件备份、SHA256、完整前后差异和校验结果保存在：

- [备份清单](C:/Users/lu/.codex/.tmp/skill-tuning-20260920/before.json)
- [完整修改对照](C:/Users/lu/.codex/.tmp/skill-tuning-20260920/changes.diff)
- [校验结果](C:/Users/lu/.codex/.tmp/skill-tuning-20260920/validation.json)
- [原始 session 抽取](C:/Users/lu/.codex/.tmp/skill-tuning-20260920/sessions.json)

本次确认的是磁盘指令及其内部一致性；未验证所有已打开任务是否重新加载了新入口。后续实际任务仍需观察重复确认次数、扫描范围、视觉返工和验证范围是否改善。
