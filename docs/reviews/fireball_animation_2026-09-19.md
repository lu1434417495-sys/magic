# 火球术动画实施与验证

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

日期：2026-09-19。范围为正式 `mage_fireball` 的即时地面施放。工作区同时存在其他技能和动作表现改动，本记录只归纳本次火球实现及实际运行证据；没有提交或暂存工作区。

## 实施结果

- 正式 JSON 只增加 `ground_presentation_style = fireball`；内容枚举、严格 DTO / import / schema、definition、诊断投影和独立内容验证 CLI 已接通。伤害、范围、敌我、消耗、TU、豁免与存档格式未改。
- 手动施法在扣费后、反应前捕获动作；自动施放使用正式 ground 入口。记录实际落点、单格 / 十字允许格、高度、屏障接触、两次独立豁免、直接 HP 伤害、护盾吸收、灼烧、反噬与法力返还。
- 同步反应复用公共动作聚合作用域。直接伤害结果与统一接触状态分开，额外反应参与者也在接触点更新；内部已聚合的动作不再重复播放，作用域外动作继续排队。回归包含第二个目标触发反应、反过来改变已解析目标的情况。
- 独立播放器使用透明火焰图集与四段原创合成 WAV，完成聚火、低弧飞行、接地压缩、爆发和余烬。常规时长 0.84–0.98 秒，同格投掷缩短飞行；保护取消和真实反应中断只聚火熄灭。
- 范围内真实目标同帧更新血条并反馈，死亡随后淡出；火浪只投影到允许地格。中心阻挡时主体在真实交点耗散，其他允许格仍爆发。文字使用固定前景层，火焰继续按棋盘深度遮挡。
- 隐藏、取消、棋盘重建与退出清除特效、浮字和音频，恢复单位投影并释放公共播放门控。

当前所有权说明见 [战斗地图表现](../design/ui/battle_map_presentation.md)，原批准设计保留在 [火球术动画方案](../proposals/battle/skills/fireball_animation.md)。CU18 读集已更新。

## 构建与聚焦回归

最终 `dotnet build magic.csproj --no-restore`：**PASS，0 警告、0 错误**，见 构建日志（历史文件：`docs/reviews/evidence/2026-09-19-fireball/build-final.log`）。Godot 使用本机 4.6.2 Mono。

两个新增入口与 14 个相邻入口，共 **16 个聚焦回归通过**。每个 headless 入口通过常规 runner 的 `--fail-on-output-error --lifecycle-correctness` 模式执行，正常退出；生命周期报告无失败。相邻 14 项在最后的文字层级与场景夹具调整前运行，最后构建后重新执行火球场景入口；这些调整没有改变相邻规则代码。

| 验证 | 结果与证据 |
|---|---|
| 火球 runtime facts | PASS：facts-final.log（历史文件：`docs/reviews/evidence/2026-09-19-fireball/facts-final.log`）。正式内容、独立豁免、只读快照、大体型、空地、保护、屏障、自动施法、同步反应聚合、真实已扣费扰咒中断 |
| 火球场景 | PASS：scene-accepted.log（历史文件：`docs/reviews/evidence/2026-09-19-fireball/scene-accepted.log`）。23 个播放组合，另含真实移动 / 火球 / 移动顺序、播放门控、取消 / 隐藏 / 重建和未付款失败 |
| 内容 import / canonical schema | 2 / 2 PASS，见下方汇总对应日志 |
| 反噬、豁免、ground typed sets | 3 / 3 PASS |
| 棱彩法球、特殊入口、屏障几何 | 3 / 3 PASS |
| delta、投影 lease、移动、闪电链、影袭、连击 facts | 6 / 6 PASS |

相邻测试的完整路径和退出码见 focused-summary.tsv（历史文件：`docs/reviews/evidence/2026-09-19-fireball/focused-summary.tsv`）；每个同名 `.log` 位于同一目录。内容验证 CLI 另完成构建及生产技能目录验证：706 条内容、0 条诊断。该次 CLI 结果为本轮实现过程中的单独检查。

可复现核心回归：

```powershell
dotnet build magic.csproj --no-restore
python tests/run_regression_suite.py --pattern tests/battle_runtime/skills/run_mage_fireball_presentation_facts_regression.cs --fail-on-output-error --lifecycle-correctness
python tests/run_regression_suite.py --pattern tests/world_map/runtime/run_fireball_presentation_regression.cs --fail-on-output-error --lifecycle-correctness
```

## 原生画面

最终原生复验：**PASS，退出码 0，生命周期失败 0**，见 native.log（历史文件：`docs/reviews/evidence/2026-09-19-fireball/native.log`）。原生入口与 headless 使用同一受控场景和真实命令链，Vulkan / Forward+，日志确认 1280 × 720 窗口与实际 3840 × 2160 全屏；全部场景组合及清理断言通过。

原生捕获位于 `C:/Users/lu/.codex/visualizations/2026/09/19/01a0b812-9282-7ab3-b425-d5bace3b142a/fireball/`。逐阶段 PNG 直接读取 Godot 根视口；`sequence_1280x720_*.png` 按播放器每步 0.01 秒采集，GIF / MP4 为原生帧按这一时间步合成的无声预览，末尾增加 0.5 秒停留。预览不作为实录音频证据。

已检查五格 / 九格十字、大体型与高台、中心阻挡及嵌套反应等原生帧。首次发现阻断提示被前景角色遮住，已将结果文字提升到前景层，最终截图确认“阻断”完整可读；特效本体仍保留深度关系。嵌套反应的额外死亡单位在共同接触帧显示“反应”并随后淡出，直接火球数字不混入反应伤害。

原生复现时设置 `MAGIC_FIREBALL_CAPTURE_DIR` 与可选 `MAGIC_FIREBALL_CAPTURE_SEQUENCE=720`，再执行：

```powershell
godot --path . --script res://tests/world_map/runtime/run_fireball_presentation_regression.cs
```

## 调试记录与证据边界

- 中间场景夹具曾将自动反应施法者放在射程外，且未解锁 / 提供法力；正式自动施法合法性验证因此拒绝动作。现已修正位置和施法属性，补充施法资格及 Fired / Applied 独立断言。混合队列夹具原先朝远离落点方向移动，也已修正合法射程。
- 真实扰咒测试最初缺少攻击输入属性，虽通过但产生错误日志；已补齐属性并断言正式攻击输入有效，最终 `facts-final.log` 无该错误。
- 实施期间首次场景进程曾出现全技能目录导入失败；后续内容检查与场景重跑未复现，不能据此确定具体原因。历史失败日志保留，最终结果以本报告指定日志为准。
- 本次没有运行完整常规回归、模拟或 CI；原生验证是受控场景集成，不是从正式主页开始的完整玩家 E2E。没有遍历全部镜头方向、地图美术和遮挡组合，也没有进行主观听感验收或录制系统音频。低帧率采用有界时间步，实际墙钟时长可以延长。

## 追加：五格距离预览

按用户要求，追加 6 级正式火球术的五格距离场景：施术者 `(4,5)`，落点 `(9,5)`，通过真实命令验证距离为 5 并造成实际伤害。仅扩展场景夹具与取景入口，没有修改生产技能或动画参数。最终采用 1920 × 1080 原生窗口，确认双方血条、飞行路径及完整爆炸均在画面内。

追加构建 0 警告 / 0 错误，见 build-distance5.log（历史文件：`docs/reviews/evidence/2026-09-19-fireball/build-distance5.log`）；五格场景 **PASS，退出 0，生命周期失败 0**，见 native-distance5.log（历史文件：`docs/reviews/evidence/2026-09-19-fireball/native-distance5.log`）。此追加只运行指定场景，不代表重新执行前述 16 项。原生帧及无声 GIF / MP4 位于上述可视化目录的同级 `fireball-distance5/` 文件夹；按 0.01 秒播放步长合成，开头 / 结尾各增加 0.5 / 0.8 秒停留。

## 追加：伤害数字可读性

根据五格预览反馈，将主伤害数字由 22 号增至 44 号，采用近白色文字与 8 像素深色描边，位置上移并加入 0.12 秒的轻微弹出。护盾 / 减伤 / 灼烧独立保留在下方。文字停留从 0.44 秒延至 0.70 秒，末段淡出；火焰与人物受击恢复仍为 0.44 秒，因此常规动作总长现在为 1.10–1.24 秒。

本次构建 **PASS，0 警告 / 0 错误**：build-damage-labels.log（历史文件：`docs/reviews/evidence/2026-09-19-fireball/build-damage-labels.log`）。完整火球场景入口的 24 个播放组合以及混合队列 / 取消检查 **PASS**：scene-damage-labels.log（历史文件：`docs/reviews/evidence/2026-09-19-fireball/scene-damage-labels.log`）。1920 × 1080 的五格原生场景 **PASS，退出 0，生命周期失败 0**：native-damage-labels.log（历史文件：`docs/reviews/evidence/2026-09-19-fireball/native-damage-labels.log`），已检查爆焰期间的数字、状态说明及血条间距。新预览位于同级 `fireball-distance5-readable/` 文件夹；其余 15 个聚焦入口未因这次纯表现调整重跑。

随后根据用户“伤害数字不应该挡住人物图片”的纠正，已把数字与状态说明的锚点改为目标实际 `HealthBarRoot` 顶端，整体排列在血条上方；标签矩形高度也按主数字 / 说明收紧。法力返还与额外反应说明使用相同的单位上方锚点。新增逐帧断言，检查每名直接目标的伤害与状态标签完整矩形都在其血条上方。

位置修正版构建 **PASS，0 警告 / 0 错误**：build-label-position.log（历史文件：`docs/reviews/evidence/2026-09-19-fireball/build-label-position.log`）；完整火球场景 **PASS**：scene-label-position.log（历史文件：`docs/reviews/evidence/2026-09-19-fireball/scene-label-position.log`）；五格原生场景 **PASS，退出 0，生命周期失败 0**：native-label-position.log（历史文件：`docs/reviews/evidence/2026-09-19-fireball/native-label-position.log`）。已检查实际渲染帧中数字、灼烧说明、血条与受击角色的分离位置。最终预览位于同级 `fireball-distance5-above/` 文件夹，替代此前两种数字布局。

## 追加：观感优化（2026-09-20）

先对上面的原生录制做了逐帧评估，然后按用户要求实施全部 12 项改动。所有改动都只在表现层：`BattleGroundImpactPresentation` 事实、runtime、伤害、范围、豁免、TU 与存档均未改动。

| # | 问题 | 处理 |
|---|---|---|
| 1 | 施术者不转身，也不用已有施法帧 | 播放期间视觉朝向落点，保留防御朝向标记。法师 36 帧新增 `CastPoint`（由 `build_player_attack_frames.py` 的 `CAST_TIPS` 测得蓝晶质心），火核跟随水晶，按 Guard → Raise → Backswing → Swing 聚火，在 Contact 帧从水晶出手，接触前收势回到站姿 |
| 2 | 伤害数字早于爆炸峰值 | 接触帧直接进入最亮爆焰帧并叠加白热闪光，随后特效时钟冻结 0.05 秒；结果在冻结开始时已应用 |
| 3 | 五格像五张相同贴纸 | 所有允许格同拍亮起。爆心由贴地冲击环、身体高度的明亮爆焰和上升烟团组成；外圈是沿十字方向朝外、按环距延迟 0.03 秒的地面火舌，只是视觉扩散 |
| 4 | 图集红边、中心漂移、噪点 | `tools/assets/process_fireball_atlas.py --input <仓库外原始图路径>` 从外部原始图重建。清除近透明纯红噪点，红边拉向深橙，按 alpha 质心整像素居中（原图漂移最大约 ±25 px）。输出 4 × 5 个 320 px 格 |
| 5 | 没有光 | 播放器持有的叠加混合 `CanvasItemMaterial`（由 lease 拥有）用于聚火光、尾迹外晕、落点地光、接触闪光和火星 |
| 6 | 尾迹分段叠加出接缝 | 共享顶点的渐细条带，从中线向两侧透明衰减，头部收窄，并有沿途火星 |
| 7 | 看不出高度 | 弧高 0.10–0.45 格；地面投影和暖色地光随高度变化；落点地光在后半程增强 |
| 8 | 余烬像泥渍 | 爆焰只保留明亮帧；冷却阶段改为向上漂散的浅灰烟团；各允许格留下焦痕，动作结束前淡出 |
| 9 | 火星聚在爆心成杂点 | 火星从爆焰外缘沿地面径向抛出并受重力下落，按格宽计算粗细，数量随等级增加 |
| 10 | 1.4 px 绝对抖动看不见 | 按格宽从爆心后仰 0.055 格（仅护盾受击 0.03），爆心上的单位上跳，冻结期间保持峰值 |
| 11 | 灼烧像胸口二次爆炸 | 脚下三道贴身火舌，持续 0.6 秒 |
| 12 | 等级无差异、无冲击感 | 范围半径决定火核、爆焰、烟团、火星与震动强度。实际爆开时棋盘震动 0.2 秒，经 `SetPresentationShake` 写入棋盘 SubViewport 的 `CanvasTransform`，不改动玩家镜头，取消、隐藏和重建时复位 |

时序：聚火由 0.16 秒增至 0.26 秒，常规总长 1.25–1.41 秒，熄灭分支 0.42 秒。

所有噪声都由事实坐标生成本地序列，不消费战斗随机数。

### 验证

- 构建：**PASS，0 警告 / 0 错误**，架构 analyzer 随构建执行：build-final.log（历史文件：`docs/reviews/evidence/2026-09-20-fireball-polish/build-final.log`）。
- 火球场景（headless）：**PASS**：scene-final.log（历史文件：`docs/reviews/evidence/2026-09-20-fireball-polish/scene-final.log`）。新增的断言包括：
  - 聚火期间使用施法帧；
  - 首个飞行帧离水晶不超过 0.4 格；
  - 只有实际爆开时才震动，结束后画布复位；
  - 受击单位后仰，结束后贴图位置复位；
  - 结束后恢复正式站姿；
  - 另加一个聚火中途取消的分支，检查站姿和画布复位。
- 原生：完整场景在 720p 窗口与 4K 全屏下 **PASS，退出 0，生命周期失败 0**：native-all.log（历史文件：`docs/reviews/evidence/2026-09-20-fireball-polish/native-all.log`）；五格 1920 × 1080 同样 PASS：native-distance5.log（历史文件：`docs/reviews/evidence/2026-09-20-fireball-polish/native-distance5.log`）。预览见 施法与飞行（历史文件：`docs/reviews/evidence/2026-09-20-fireball-polish/distance5-cast-flight.png`）、爆炸（历史文件：`docs/reviews/evidence/2026-09-20-fireball-polish/distance5-impact.png`） 和 各分支（历史文件：`docs/reviews/evidence/2026-09-20-fireball-polish/native-branches.png`）。
- 相邻回归（focused-summary.tsv（历史文件：`docs/reviews/evidence/2026-09-20-fireball-polish/focused-summary.tsv`））：
  - PASS：玩家贴图、攻击帧、engine asset 解析 API、NativeLeaseScope、火球 runtime facts。
  - FAIL：`run_engine_asset_catalog_regression`。原因是它写死 1074 个资产，而当前 catalog 有 1115 个，多出的 41 个正好是并行加入的巨剑战士条目。本次重跑法师切片后 catalog 逐字节不变，这个失败不是本次引入的。

### 未覆盖与边界

- 没有运行完整常规回归。
- 没有改动音效，也没有做主观听感验收。
- 原生验收仍是受控场景集成，不是从正式主页开始的完整 E2E。
- 更换图集后需要重新导入：`godot --headless --import --path .`。
- 工作区同时有其他主题的未提交改动；本次没有提交或暂存任何文件。
