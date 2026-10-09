# 四项法术动作分化与裂咒术咒文分裂

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

日期：2026-10-04。延续原十项批次，针对“技能都是发射类型，裂咒术没有体现咒文分裂”的反馈。

## 本次结果

源码与原生旧片确认，原十项虽然有不同材质，主体都存在源点至终点的移动。本次分别重做四项的效果节点、播放器姿势和 shader，共 12 个视觉文件；其余六项保留适合枪、矛、飞弹、能量团与镜片的投射主体。没有使用统一替换脚本改造这些动画。

| 技能 | 新动作 | 接触后的收势 |
| --- | --- | --- |
| 裂咒术 | 接触点处书写完整青玉咒文，锁定后沿曲折裂隙撕成左右两片 | 两片保留原咒文对应笔画，字母继承所属裂片位置后脱落并消散 |
| 衰弱诅咒 | 脚下暗雾浮起，三股紫红烟藤错时向上攀升 | 接触时才收紧和侵染，随后孢尘枯落 |
| 记忆针刺 | 头部附近三段记忆弧原地转动、向内收束成金色短针 | 一次接触闪光，折射碎光上浮消散 |
| 幻刃诱杀 | 弯月幻刃在目标侧旁显形、向外引刃，再作近身弧斩 | 两层残影分离后回收，弯刃淡出 |

裂咒从同一 `seal_lines` / `orbit_letters` 图案反向采样两半，不在命中后另造一堆无关联碎片。早期样片暴露了笔画粗重、幻刃近似宽光片、诅咒攀升过淡的问题；最终版本分别细化笔画、实现双端连续收尖的弯刃、增强烟藤前后侧光并减少感染底雾。裂咒最后又修正了细线颜色与透明度重复衰减，使细笔画在地图上仍可读。

## 事实与范围

四项仍消费已有冻结事实，保持各播放器原 `BattleUnitSpellTiming` 参数。未改共享接触投影、技能伤害、状态、射程、费用、冷却、成长、熟练度、魔法投射屏障规则或存档结构。`Flight` 在四个效果内部用于咒文锁定、局部收束、烟藤攀升或幻刃预备，不再要求跨地图飞行。

所有未命中使用偏离目标的 `Endpoint/EndpointGround`；屏障使用真实屏障接触点；未释放/失败只在施法者处消散。咒文、烟藤、幻刃残影均为装饰，不会新增伤害、驱散、束缚或护盾删除。每项继续复用一个材质载体，接触、取消、回放与资源清理由原所有者处理。

`mage_06.json` 只把裂咒说明中的“以裂咒刃攻击一名敌人”改为“在敌人身前具现咒文并将其撕裂”。JSON 结构对比要求除此句以外全部一致。

## 执行证据

| 检查 | 结果 |
| --- | --- |
| C# 构建 | 退出 0，0 警告、0 错误。后续校准仅改 shader。 |
| 第一组原生样片 | 4 个正常东方场景，退出 0，作为中间版本保留。 |
| 四项正式命令矩阵 | 72 / 72，退出 0；四向、等级、近远距、高差、未命中、暴击、护盾、击倒、屏障、失败、取消、长帧。 |
| 裂咒最终颜色合成复验 | 18 / 18，退出 0，覆盖相同单项矩阵；最终裂咒帧已写回 `native/spellbreaker`。 |
| 制作预览 | 10 项 × 7 结果，70 组通过，退出 0；包括正反定位、重建、单材质载体和资源释放。 |
| 十项技能规范回归 | 通过，退出 0；生产定义、等级说明、状态解锁与数值保留检查。 |
| 录像 | 4 个 MP4、4 个 GIF，206 帧；1280×720、40 FPS 正常速度、无音轨，全部 MP4 完整解码成功。 |

上述已完成 Godot 进程的清理报告均为 requested=0、effective=0、failures=0、duplicates=0、legacy_debt=0。最终核验确认 12 个视觉文件变更、1 个 JSON 的单句说明变更、32 个相关运行时/内容/测试文件未变，45 项采集来源校验值一致；4 个画廊各保留 10 项技能、14 个视频元素，媒体链接无缺失。页面脚本语法与差异空白检查通过。

- 本轮画廊与前一版对比（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/glyph-choreography/gallery-before-phantom-illusion.html`）
- 裂咒完整咒文至分离的关键帧（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/glyph-choreography/native-sheets/spellbreaker-detail.jpg`）
- 构建日志（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/glyph-choreography/build.log`）
- 72 场景日志（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/glyph-choreography/native.log`）
- 裂咒最终 18 场景日志（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/glyph-choreography/final-readability.log`）
- 70 组预览日志（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/glyph-choreography/editor-preview.log`）
- 规范回归日志（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/glyph-choreography/normalization.log`）
- 源文件边界核验（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/glyph-choreography/source-integrity.json`）
- 最终来源校验值（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/glyph-choreography/verified-files.json`）
- 视频元数据（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/glyph-choreography/media-report.json`）

`early-native-files.json` 对应首次样片，`matrix-files.json` 对应 72 场景版本，`capture-files.json` 对应最终源码。最后一轮只修改裂咒 shader；其余三项录像仍对应同一最终源码。较暗的裂咒中间帧保留于 `before-final-readability/spellbreaker`。

## 验收边界

检查了生产棋盘原生序列中成形、接触、恢复，以及四向、近远距离和高差截图。这是受控正式命令验收，未执行自然玩家完整流程、全量例行套件、4K 或性能测量。预览样例由测试注入，左侧控件的默认文字不是当前样例配置，不能用这些截图宣称原生控件点击验收。

浏览器自动化安全策略拒绝访问本地 `file://` 画廊。未绕过限制，未执行浏览器播放按钮的点击验收；画廊只完成脚本语法、媒体路径和编码解码检查。页面保留正常速度及明确标注的半速播放入口，供用户直接观看。
