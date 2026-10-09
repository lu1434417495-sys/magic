# 十项技能规范化与独立动画验收（2026-10-04）

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

本记录保留首次规范化和功能验证证据。用户随后指出首轮画面棱角过重，材质已进一步重绘；当前原画廊入口提供前后对比，后续执行证据见[材质重绘记录](2026-10-04-distinct-spell-ten-material-polish.md)。

本批选择当前尚未接入专属动画的十项生产技能，已落地严格 JSON 配置、准确的等级说明、独立动画模板与预览入口。以任务开始时的工作区内容为基线，十项的伤害、命中加值、射程、资源、冷却、状态、成长和熟练度配置均保持一致；同四个 JSON 文件中的其他技能条目也保持一致。

## 十项动作身份

| 技能 / ID 后缀 | 施法、轨迹与接触差异 |
| --- | --- |
| 衰弱诅咒 / `hex_of_frailty` | 较长的牵引施法；断续枯萎纤维束向目标缠绕；开放、不对称的咒结与枯雾消退。 |
| 冰枪术 / `ice_lance` | 长晶枪凝结；窄直线加速刺入；低温霜裂与冰屑收尾。 |
| 法涌爆裂 / `mana_burst` | 双侧奥能压缩；不规则多层能量团前推；向内压缩后分段外涌。 |
| 记忆针刺 / `memory_spike` | 短促精确施法；细金紫针和断帧残像；头部裂纹与记忆片消退。 |
| 棱镜碎反 / `mirror_shard` | 旋转镜片拆合；折光片沿偏移轨迹聚入；彩色碎镜散落。 |
| 幻刃诱杀 / `phantasmal_blade` | 假动作后出刃；侧弧切入；月牙斩痕回收。 |
| 暗蚀飞弹 / `shadow_bolt` | 吞光蓄势；烟彗星推进；少量短核心与前推、内卷烟团。 |
| 碎晶枪 / `shatter_lance` | 棱片聚合成枪；多面枪体旋进；碎裂晶片散开。 |
| 电矛术 / `spark_javelin` | 急促抬手投矛；短电矛快速穿行；分枝电流短闪后收束。 |
| 裂咒术 / `spellbreaker` | 撕裂手势；锯齿状咒刃推进；符文剥落与切口消退。 |

每项都有独立的 `Battle{Name}PresentationPlayer.cs`、`Battle{Name}Effect.cs` 与 `battle_{id}.gdshader`，共 30 个专属文件。既有基类仅承担冻结结果的接触投影、飘字、角色恢复和资源清理；本批没有用同一个效果脚本换色替换十项动画。

## 规范化范围

- 显式补齐既有单敌人、单位目标、单目标选择字段，并绑定各自的动画预设。
- 重写 0–7 级说明，展示真实伤害、射程、命中加值、AP/MP、冷却和状态解锁窗口。
- 清除原说明中没有生产配置支持的免冷却、额外加费、第二目标折射、条件增伤、奥脆和驱散承诺。棱镜、幻刃和符文碎片只承担画面表现。
- 保留普通上限 5、晋升上限 7、180 属性成长预算和既有熟练度规则；衰弱诅咒补充中文状态标签。
- 不增加状态或存档字段，不修改共享伤害、AI 评分或战斗结算规则。

具体状态和等级数据见 [当前设计说明](../design/battle/skills/distinct_spell_ten_normalization.md)。逐项基线对照见 numeric-preservation.json（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/numeric-preservation.json`）。

## 执行证据

| 检查 | 实际结果 |
| --- | --- |
| 最新 C# 构建 | 退出码 0；0 警告、0 错误。 |
| 本批规范回归 | PASS，退出码 0；十项独立模板、0–7 级说明与实际状态、成长和熟练度规则。 |
| 生产技能目录 round-trip | PASS，退出码 0。 |
| 单体法术事实捕获回归 | PASS，退出码 0。 |
| 编辑器制作样例 | 70 / 70，PASS，退出码 0；七种结果、正反向定位、一次释放仅有一个材质载体、完成后清理。 |
| 首轮正式命令原生矩阵 | 180 / 180，PASS，退出码 0。 |
| 打磨后受影响七项复验 | 126 / 126，PASS，退出码 0；其余三项使用首轮 54 场结果，最终十项各有完整的 18 场有效证据。 |
| 正常速度媒体 | 10 个 MP4 + 10 个 GIF；共 542 帧，每项 0.625–1.9 秒；编码脚本退出码 0，所有 MP4 完整解码通过。 |

正式命令矩阵每技能 18 场：四向普通命中、0/3 级、近距、最大射程、高差、未命中、暴击、护盾、击倒、屏障、失败、接触前取消、接触后取消和长帧。检查正式命令捕获的事实、状态 ID/持续时间、资源、接触时血量、取消与清理，不把播放时间换算为额外战斗 TU。

本次原生复核修复了四项效果在释放时重复建立材质载体的问题；还修正了记忆针刺的头部落点，使用冻结的身体中心与脚底投影确定高度，避免特效缩放改变接触位置。未命中保留实际越过偏移，屏障仍终止于原接触点。法涌、诅咒和暗蚀的材质与硬线轮廓也经过二次打磨。

所有成功 Godot 日志均正常退出，生命周期报告为 `failures=0`、`duplicates=0`、`legacy_debt=0`。原始失败日志保留以供追溯：首次构建发现证据目录中的 `.cs` 快照被编译，已改为 `.cs.txt`；首次早期原生启动发现模板 wire 白名单遗漏，补齐后重建并完成上述验证。它们不计入成功场数。

## 查看与复现

- 十项原生视频画廊（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/gallery.html`）
- 媒体元数据（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/media-report.json`）；最终文件校验值（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/verified-files.json`）。
- 执行脚本（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/run_checks.py`）
- 日志：build（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/build.log`）、normalization（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/normalization.log`）、directory-import（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/directory-import.log`）、capture（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/capture.log`）、editor-preview（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/editor-preview.log`）、native（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/native.log`）、native-polished（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/native-polished.log`）。

原生素材来自正式命令到生产棋盘的受控场景，分辨率 1280×720；序列每帧推进 0.025 秒，视频以 40 FPS 正常速度编码，无音轨。编辑器样例为 1600×900，通过测试直接注入预览参数，左侧控件选择文字不作为本次 UI 交互验收依据。

这组证据覆盖受控原生渲染与定向回归，未执行自然玩家旅程、完整例行测试套件、4K、战斗平衡模拟或性能测量。
