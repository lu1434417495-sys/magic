# 唤雷术攻击范围格标记

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

在用户确认云层和雷电外观后，仅添加逐格范围标记。Terra 子代理制作 `BattleStormCallRangeMarker`，主代理接入生产播放器并进行串行原生验证。

- 冷蓝半透明底色与清晰菱形边线从聚云起显示，接触时略亮，恢复时淡出。
- 标记只创建于冻结的 `AllowedCells`，按真实棋盘格尺寸与每格高度放置；被屏障裁剪的格子不显示为受击范围。装饰 effect scale 不改变格尺寸。
- 绘制深度在地面之上、角色之下，普通 alpha 混合。标记通过既有资源 owner 在结束或取消时清理。
- 云 shader、云节点、雷电特效文件的本轮前后 SHA-256 一致；玩法数据与接触时间未修改。

正常速度 GIF（历史文件：`docs/reviews/evidence/2026-09-23-storm-call-range/storm-call-realtime.gif`） · 1280×720 动态 WebP（历史文件：`docs/reviews/evidence/2026-09-23-storm-call-range/storm-call-realtime.webp`） · 阶段图（历史文件：`docs/reviews/evidence/2026-09-23-storm-call-range/storm-call-keyframes.png`）

`dotnet build magic.csproj` 退出 0，0 警告、0 错误。构建日志（历史文件：`docs/reviews/evidence/2026-09-23-storm-call-range/build.log`）

原生 `run_storm_call_presentation_regression.cs` 的 16 场景全部通过，退出 0：四方向、0 级、近距、远距、高差、豁免、护盾、击倒、屏障、中断、接触前/后取消及长帧。关闭报告 `failures=0 legacy_debt=0`。原生日志（历史文件：`docs/reviews/evidence/2026-09-23-storm-call-range/native.log`）

检查了聚云与接触的格线可读性，以及高差贴地和屏障裁剪画面。证据来自 Godot 4.6.2 / Vulkan Forward+ 的受控正式命令和生产渲染路径，原生 1280×720；没有执行全量回归或自然玩家旅程。
