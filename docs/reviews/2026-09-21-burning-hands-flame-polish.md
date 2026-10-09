# 焚掌喷流：火焰辨识度重做

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

用户反馈上一版“不够华丽，看不出是火焰”。本轮只调整表现，保留已有双掌动作、单次接触、伤害范围与玩法参数。

原版把火舌限制在地面菱形内，看起来像橙色光带。首轮改为升腾多边形后，实际棋盘仍呈现规则尖刺，因此未交付该版本。最终改用项目已有的 `battle.animation.fireball_atlas`：喷口叠加三股拉伸纹理火流，每个真实有效格产生三片错相翻卷火焰，辅以亮焰芯、热光与上升火星。火源仍在合法格内，空中焰体可自然升腾；纹理帧与透明度由原播放器时间驱动。

## 修改范围

- `BattleFlameConeEffect`：火焰纹理取帧、错相变形、升腾火舌及火星；移除原来的地面色带和尖刺。
- `BattleFlameConePresentationPlayer`：从命名预设借用同一张火焰纹理并传给特效，保持内容资产所有权。
- `BattleAnimationProfiles` 与 `BattleAnimationPreview`：`FlameCone` 使用必填的 4×5 图集，校验资源类型与排列，预览器可编辑图集槽。
- `burning_hands` 预设：图集槽指向已有火焰资产。无需新增图片或改变技能定义。

## 验证与画面

当前构建使用方向标记任务完成后的共享构建，源码在构建前已冻结。构建日志（历史文件：`docs/reviews/evidence/2026-09-21-burning-hands/flame-polish-v2/build-textured.log`） 记录 0 警告、0 错误，耗时 14.84 秒，进程 exit 0。

| 本轮检查 | 实际结果 | 证据 |
|---|---|---|
| 正式命令原生专项 | 20 个场景 PASS，exit 0；生命周期 failures=0、legacy_debt=0 | 完整终端日志（历史文件：`docs/reviews/evidence/2026-09-21-burning-hands/flame-polish-v2/native-textured.log`） |
| 动画预览器专项 | 1/1 PASS，exit 0；生命周期 failures=0、legacy_debt=0 | 日志（历史文件：`docs/reviews/evidence/2026-09-21-burning-hands/flame-polish-v2/preview-regression.log`） |
| 配置与差异检查 | 技能玩法与制作前快照一致；预设指向已登记火焰图集；限定路径 `git diff --check` 通过 | 本轮工具输出 |

正式场景覆盖四方向、0/5/7 级、豁免成功/失败、友军排除、护盾、免疫、空地、局部/完全阻挡、高差与大体型、击杀、接触前后取消和大帧间隔。按原生关键帧检查了四方向接触、喷流与收势，以及屏障边界：火焰能够辨认，人物上半身与伤害/灼烧字幕仍可读；完全阻挡时不会在后方生成地面火源。预览器回归耗时 48.66 秒，脚本提示 `SLOW`，最终正常成功退出。

首版 `first-native` 和 `encoder-test` 仅用于被否定的尖刺效果及转码工具调试，不能代表最终纹理版。

实际画面来自 1280×720 的受控正式世界地图战斗；不是自然玩家旅程。本轮不重复无变化的玩法专项，也不声称全量回归、4K 或远程 CI。

最终 MP4（历史文件：`docs/reviews/evidence/2026-09-21-burning-hands/flame-polish-v2/burning_hands_native.mp4`） 为 1280×720、40fps、208 帧、5.20 秒。录制沿用四方向各 40 张、40fps 的原始帧；每方向首尾各停留 0.15 秒。另保存 89 张原生关键状态图。

GIF 为 960×540、20fps、104 帧、5.20 秒，使用全局调色板，约 7.2MB。转码日志（历史文件：`docs/reviews/evidence/2026-09-21-burning-hands/flame-polish-v2/encode-final.log`） 与 元数据（历史文件：`docs/reviews/evidence/2026-09-21-burning-hands/flame-polish-v2/metadata.txt`） 单独保存。录像无音轨，五类游戏音效沿用上一轮实现。

纹理火焰四方向原速（历史媒体文件：`docs/reviews/evidence/2026-09-21-burning-hands/flame-polish-v2/burning_hands_native.gif`）
