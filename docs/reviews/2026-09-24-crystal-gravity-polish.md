# 晶簇突刺与重压塌陷视觉返工

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

本轮承接用户关于“晶簇不够、水晶质感不足”和“重压塌陷没有塌陷感”的反馈。两项效果由既有 Sol 子代理分别制作，主代理整合、修复构建与绘制顺序问题并串行运行原生验证。

## 晶簇突刺

- 每格增至 15 根晶体：3 根主晶、4 根副晶、8 根小晶，配合 10 片根部碎晶。
- 使用多棱柱身、短尖顶、明暗切面、亮棱、高光带和内部折光；主色为透明青蓝，辅以少量紫色折光。
- 主晶放在后排或侧面，并按根部深度排序，保留目标、血条和伤害字幕可读性。
- 本轮前后的技能 JSON 和播放器 SHA-256 相同；只返工绘制效果。

正常速度 GIF（历史文件：`docs/reviews/evidence/2026-09-24-crystal-pike-polish/crystal-pike-realtime.gif`） · 原分辨率动态 WebP（历史文件：`docs/reviews/evidence/2026-09-24-crystal-pike-polish/crystal-pike-realtime.webp`） · 阶段图（历史文件：`docs/reviews/evidence/2026-09-24-crystal-pike-polish/crystal-pike-keyframes.png`）

## 重压塌陷

- 地面蓄压开裂、碎石悬起，接触时快速下陷；同高度相邻格共享角点沉降和向心收拢，形成连续盆地。高差或屏障断开的片区各自下沉，窄片区减小深度；坑壁拆成防退化三角面，避免小范围多边形绘制错误。
- 仅在允许格集合外缘绘制断面，土层由亮到暗，底部为破碎岩面；碎石向共同中心落下，外缘附低矮尘浪。
- 坑面在恢复前半段保持不透明，后半段淡出，避免过早露出原格线。受击身体短暂压低，配合纵向震动表现重量。
- 原地砖按行排序，会遮住下移地表。特效按下沉后的位置动态排序，接触参与者暂时抬高两个绘制行；正式姿态投影在结束和取消时恢复排序。
- 技能 JSON SHA-256 与本轮基线相同。范围、伤害、接触时间、正式单位坐标及地形高度未改。

正常速度 GIF（历史文件：`docs/reviews/evidence/2026-09-24-gravity-sink-polish/gravity-sink-realtime.gif`） · 原分辨率动态 WebP（历史文件：`docs/reviews/evidence/2026-09-24-gravity-sink-polish/gravity-sink-realtime.webp`） · 阶段图（历史文件：`docs/reviews/evidence/2026-09-24-gravity-sink-polish/gravity-sink-keyframes.png`）

## 证据边界

最终 `dotnet build magic.csproj` 退出 0，0 警告、0 错误。最终构建日志（历史文件：`docs/reviews/evidence/2026-09-24-gravity-sink-polish/build.log`）

晶簇突刺原生四向加 12 分支共 16 场景通过，两次 runner 均退出 0。四向日志（历史文件：`docs/reviews/evidence/2026-09-24-crystal-pike-polish/directions.log`） · 分支日志（历史文件：`docs/reviews/evidence/2026-09-24-crystal-pike-polish/branches.log`）

重压塌陷最终原生完整 16 场景通过，runner 退出 0，日志无 `ERROR` / `SCRIPT ERROR` / 未处理异常。最终原生日志（历史文件：`docs/reviews/evidence/2026-09-24-gravity-sink-polish/native.log`）；当前截图以同目录 `accepted/` 为准，其余目录和日志保留迭代过程。

两项覆盖四方向、0 级、近距、远距、高差、豁免、护盾、击倒、屏障、中断、接触前后取消及长帧；关闭报告均为 `failures=0 legacy_debt=0`。检查了蓄势、接触、恢复、前景角色遮挡、小范围和高差画面。最终源文件 SHA-256 保存在 源码记录（历史文件：`docs/reviews/evidence/2026-09-24-gravity-sink-polish/validated-source-hashes.json`）。

预览通过正式技能命令、冻结 delta 和生产棋盘播放器生成，使用 Godot 4.6.2 / Vulkan Forward+，原生分辨率 1280×720，40 fps 帧序列。GIF 为正常速度 960×540 / 20 fps，WebP 保留原分辨率与 40 fps。阶段图仅辅助观察。

这是受控生产渲染场景，没有执行自然玩家旅程或全量回归。捕获辅助逻辑改用 NextFrameAsync 加 ForceDraw，避免终态截图等待无后续绘制的 FramePostDraw。

