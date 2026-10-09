# 苍龙贯日终极表现与 4K 验证

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

2026-09-20，当前共享工作区，未提交。用户要求终极技能更有分量，并明确要求原生 4K 验证。本次仅强化已批准动画，数值与熟练度沿用已确认方案。

## 结果

苍龙由扁平的程序龙首更换为完整的透明绘制素材，包含鳞甲、角须、鬃毛、爪与长尾。0.66 秒聚气、最长 0.60 秒贯穿、0.62 秒消散组成最长 1.88 秒动作。新增旋流聚气、地面光环、出刃压力闪光、分目标冲击、衰减震动和五个独立合成音效。正式四向攻击帧、刃口出手、事实驱动的命中/阻挡与最终状态同步保持共用生产路径。

龙身按实际路径分段，使用两端较近一侧的地格深度，既避免后退方向的地面切开龙腹，也保留前景树木遮挡。素材和完整 imagegen 提示词见 [素材说明](../../assets/main/battle/effects/azure_dragon/README.md)，实现契约见 [当前设计](../design/ui/azure_dragon_presentation.md)。

## 执行证据

| 检查 | 结果 |
|---|---|
| `dotnet build magic.csproj --no-restore` | exit 0，0 警告 / 0 错误 |
| 原生 3840×2160 完整苍龙专项 | PASS，exit 0 |
| 最终原生进程生命周期 | failures=0 / legacy_debt=0，正常退出 |
| engine asset catalog / animation preview 共享回归 | 2/2 PASS；两个子进程及外层脚本 exit 0；failures=0 / legacy_debt=0 |
| 原生关键帧 | 最终重验 37 张，逐张 PNG IHDR 均为 3840×2160 |
| 连续东向回放 | 94 帧，H.264 / 3840×2160 / 50 fps / 1.88 秒，静音 |

专项驱动真实内容、命令、世界地图面板和正式棋盘。涵盖四向起手/接触/收势、0–9 级、近远逐目标生命投影、友军、空线、护盾、免疫、击倒、锁向、大体型首覆盖格、高差与前景树木、费用与斜向拒绝、取消前后、时间门控、相机和临时资源清理，以及预览工具回拖。屏障分为已有屏障预检拒绝，以及正式屏障/伤害 owner 夹具生成提交后截断事实两项，后者不表示玩家能合法穿过已知屏障施放。

原生采集使用 Godot 4.6.2 / Vulkan Forward+ / RTX 5090 D v2。图像直接读取渲染结果，未重绘或放大。连续回放来自 `final-4k/sequence_*.png`；随后的修正仅改变向画面后方移动时的分段深度，东向深度不变；最终四向与分支图片在 `verified-4k/`。最终重验的 8 张东向阶段图片与录像源目录对应图片 SHA-256 全部一致。视频没有录入音轨，不能替代听感验收；五段音效已登记并用于正式播放。

迭代中修复了纹理上下镜像、出刃切边、转折处宽条带折叠和北/西方向的地面遮挡缺口。第一轮试验日志及最终前一轮截图不作为当前视觉通过证据。窗口切换早期的 `ViewportTexture.GetSize()` 曾返回旧尺寸，最终以实际 `GetImage()` 输出和 PNG 尺寸断言验证 4K。

- 4K 回放（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon-ultimate/azure-dragon-ultimate-native-4k.mp4`）
- 最终原生日志（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon-ultimate/native-4k-final.log`）
- 编译日志（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon-ultimate/build.log`）
- 两项共享回归日志（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon-ultimate/shared-regressions.log`）（逐项执行 `tests/run_regression_suite.py --pattern <runner> --fail-on-output-error --lifecycle-correctness`）
- 媒体尺寸核验（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon-ultimate/media-verification.json`）
- 北向完整龙身（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon-ultimate/verified-4k/North_062.png`）
- 西向完整龙身（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon-ultimate/verified-4k/West_062.png`）
- 高差与前景树木（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon-ultimate/verified-4k/large_height_050.png`）
- 屏障截断（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon-ultimate/verified-4k/barrier_050.png`）

本次为受控场景的生产渲染与专项验证，没有执行全量回归、自然游玩 E2E、平衡模拟或完整成长流程，也不据此声称实时帧率性能已经验收。
