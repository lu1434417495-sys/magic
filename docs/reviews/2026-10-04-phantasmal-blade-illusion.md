# 幻刃诱杀：幻象诱饵与虚实转换

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

日期：2026-10-04。承接十项技能规范化与四项动作分化，针对“幻刃诱杀没有体现出幻，需要加强幻术感”的反馈。

## 修改范围与动作

上一版虽然已把弯刃放到目标旁召唤，残影仍紧贴主刃同步移动，容易读成实体武器的高速拖影。本轮只改幻刃的 Effect、PresentationPlayer 与独立 shader：

- 目标端点左右两翼出现冷青、冷紫两枚透空弯月诱饵；位置、朝向、摆动、断续纹理与显隐窗各自变化，内部可见地图。薄透明刀腹和珍珠色窄边帮助在沙地上辨认轮廓。
- 两枚假刃先虚晃，在接触前分别化雾消失；后段由对侧真刃显形，接触阶段短暂凝实并完成一次弧斩。
- 斩后刀身消散，留下两条朝向不同、错位漂移的空心轮廓。
- 前摇与恢复的播放器倍率由 0.82 / 0.80 调为 1.18 / 0.92，为虚实转换留出辨识时间。距离系数、飞行时长上下限和其他 timing 参数不变。

没有使用批量替换重做其他技能。仍为一个效果节点、一个 Polygon2D 材质载体，逐帧输入来自播放器本地时钟。

首次原生样片暴露了 Charge 诱饵太淡、Flight 窗口太短的问题，未通过美术验收。第二轮把诱饵显形提前到 Charge 中段并持续到 Flight，左右拉开，增强冷色轮廓；同一局部动作时钟连续跨越两个相位，避免切换时重置位置。首次样片及其源码校验值保留，最终素材单独采集。

## 事实边界

伤害、状态、攻击判定、射程、费用、冷却、成长、熟练度和存档结构均未修改。装饰诱饵不会生成额外命中；HP 与状态仍由共用播放器在唯一接触时刻投影冻结结果。

前摇的端点幻象严格受 `released` 控制，未释放/失败只在源点消散。全部假刃、真刃、切弧与地影使用已有 `Endpoint/EndpointGround`：未命中沿用偏离目标的端点，屏障沿用实际阻挡点。未命中不显示命中闪光，屏障压缩切入幅度。取消、重播与临时资源释放沿用原所有者。

## 执行证据

| 检查 | 结果 |
| --- | --- |
| C# 构建 | 退出 0，0 警告、0 错误；20.52 秒。之后仅校准 shader。 |
| 第一轮原生样片 | 1 个正常东方场景，退出 0；45.96 秒。逻辑通过但诱饵可读性不足，保留为中间证据。 |
| 第二轮原生样片 | 1 个正常东方场景，退出 0；44.65 秒。双侧幻象、透空刀身、触前消散与单真刃可辨。 |
| 幻刃正式命令矩阵 | 18 / 18，退出 0；54.08 秒。四向、等级、近远距离、高差、未命中、暴击、护盾、击倒、屏障、失败、接触前后取消、长帧。 |
| 制作预览 | 10 项 × 7 结果，70 组通过，退出 0；54.34 秒。包括正反定位、重建、单载体和资源释放。 |
| 录像 | 50 帧，1280×720、40 FPS、1.25 秒，无音轨；MP4 编码及完整解码通过，另附正常速度 GIF。 |

已完成的 Godot 进程清理报告均为 requested=0、effective=0、failures=0、duplicates=0、legacy_debt=0。最终核验确认只有三个幻刃视觉文件变更，其余 42 个相关运行时、内容和测试文件与本轮起点一致；45 项采集源码校验值与当前文件一致。五个画廊入口均保留 10 项、14 个视频元素，媒体路径无缺失，页面 JavaScript 语法通过。

原生序列显示，正常东方样例的第 010 / 015 / 019 帧可同时辨认两个透空诱饵，第 020 / 021 帧逐渐消散，第 023 帧已由唯一较实真刃切入。四向释放与接触、近远距离及高差截图已检查；血条和接触飘字保留可读。HUD 继续覆盖其下方地图与特效，未调整 UI 遮挡关系。

- 当前画廊与上一版对比（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/phantom-illusion/gallery.html`）
- 正常速度原生 MP4（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/phantom-illusion/phantasmal_blade.mp4`）
- 幻象与真刃关键帧（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/phantom-illusion/native-sheets/phantasmal_blade-detail.jpg`）
- 四向、距离与高差（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/phantom-illusion/native-sheets/phantasmal_blade-surfaces.jpg`）
- 构建日志（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/phantom-illusion/build.log`）
- 18 场景日志（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/phantom-illusion/native.log`）
- 70 组预览日志（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/phantom-illusion/editor-preview.log`）
- 源文件边界核验（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/phantom-illusion/source-integrity.json`）
- 最终文件校验值（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/phantom-illusion/verified-files.json`）
- 录像元数据（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/phantom-illusion/media-report.json`）

`early-native-files.json` 对应第一轮样片；`capture-files.json` 对应第二轮样片、最终 18 场景及预览。旧画廊保存为各自目录中的 `gallery-before-phantom-illusion.html`，旧录像未覆盖。

## 验收边界

这是使用生产棋盘、正式命令和实际播放器的受控原生验证，未执行自然玩家完整流程、全量例行套件、4K 或性能测量。70 组制作预览由测试注入，不代表预览面板控件的手工点击验收。没有改动生产玩法 JSON，因此本轮未重复技能规范与数值回归；范围核验确认这些内容文件未变。

沿用上一轮已确认的本地 `file://` 浏览器自动化访问限制，未重试或绕过。画廊完成脚本语法、媒体路径及视频编码解码检查，未执行浏览器播放按钮的点击验收。页面保留正常速度与明确标注的半速入口供查看。
