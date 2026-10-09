# 唤雷术云层与雷电返工

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

用户指出旧版本乌云像叠圆、雷电缺少质感。本轮集中返工 `mage_storm_call` 的生产表现；晶簇突刺和重压塌陷未在本轮调整。复用原 Sol 子代理制作雷电分形与光层，主代理负责云 shader、播放器接线、原生画面迭代和最终验收。

## 最终画面

- 逐格圆片云替换为一整片灰蓝体积云：三维密度、多尺度扰动、内部遮蔽、软边与受播放时间驱动的缓慢流动。雷击时云内透出冷光；深色云腹与亮侧形成厚度。
- 雷源抬高到落区上方，并为每条雷加入横向偏移。主雷采用 32 段多尺度折转、逐段亮度/粗细变化、收尖侧枝和蓝紫光晕；目标格保持近白蓝亮芯，空格电丝减弱，消除等亮竖直排列。
- 接触时增加脚底柔散光，随后主雷脉冲余闪、地表电弧和云层逐步消散。施法帧、单次接触、飘字、伤害、范围、状态、消耗及成长数据保持原样。
- 制作预览与验收镜头增加顶部空间。云材质有独立 native lease，节点释放后关闭；shader 使用播放器时间，不依赖全局 `TIME`。

正常速度 GIF（历史文件：`docs/reviews/evidence/2026-09-23-storm-call-polish/storm-call-realtime.gif`） · 完整 1280×720 / 40 fps 动态 WebP（历史文件：`docs/reviews/evidence/2026-09-23-storm-call-polish/storm-call-realtime.webp`） · 四阶段图（历史文件：`docs/reviews/evidence/2026-09-23-storm-call-polish/storm-call-keyframes.png`）

已检查聚云、先导、主雷、余闪及消散帧，并检查高低地形和屏障接触画面。原始连续帧按 0.025 秒播放步长捕获，GIF 保持约 1.88 秒总时长，见 media.json（历史文件：`docs/reviews/evidence/2026-09-23-storm-call-polish/media.json`）。

## 最终执行证据

| 验证 | 结果 |
| --- | --- |
| `dotnet build magic.csproj` | 退出 0，0 警告、0 错误；日志（历史文件：`docs/reviews/evidence/2026-09-23-storm-call-polish/build.log`） |
| 原生 `run_storm_call_presentation_regression.cs` | 16 场景 PASS，退出 0；日志（历史文件：`docs/reviews/evidence/2026-09-23-storm-call-polish/native.log`） |
| `run_battle_animation_preview_regression.cs`，`MAGIC_ANIMATION_PREVIEW_NEW_SKILLS_ONLY=1` | 所选六技能预览结果/正反定位重建检查 PASS，退出 0；日志（历史文件：`docs/reviews/evidence/2026-09-23-storm-call-polish/preview.log`） |

原生场景包含四方向正常施法、0 级、近距、远距、高差、豁免、护盾、击倒、屏障、真实施法中断、接触前后取消、长帧。断言覆盖真实允许格、接触生命/状态、单次提交、TU 不推进、终态及临时节点清理。最终两份 runner 日志没有 ERROR / SCRIPT ERROR，关闭报告均为 `failures=0 legacy_debt=0`。

第一轮仅检查四方向并通过；第二轮在正常方向末帧捕获后等待下一次重绘信号而停住，已终止本任务进程，该轮不计完整通过。截图入口改为等待 process frame 后显式 `RenderingServer.ForceDraw()`，最终完整重跑通过。捕获调整只在专项 runner，不改变生产游戏的 render loop。

这些是 Godot 4.6.2 / Vulkan Forward+、1280×720 的受控正式 command → delta → board → player 场景。未执行完整例行回归、自然玩家旅程、原生 4K 或性能基准；headless 预览结果不作为美术验收证据。

当前实现：[唤雷术表现说明](../design/ui/storm_call_presentation.md)。
