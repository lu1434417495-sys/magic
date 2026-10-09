# 苍龙贯日斗气形态与 4K 验证

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

2026-09-20，针对“应该虚一点，现在太实了”调整已批准动画。龙身纹理改用表现资源持有的加法混合材质，躯干和尾部密度降低，龙首、角须与鬃毛保留亮度；密度沿龙身流动并随收势淡出。技能数值、动作时序和结算不变。

## 当前执行证据

- `dotnet build magic.csproj --no-restore`：exit 0，0 警告 / 0 错误。
- 原生 `run_azure_dragon_presentation_regression.cs` 完整专项：PASS，exit 0；生命周期 failures=0 / legacy_debt=0，无 `ERROR:`。
- `MAGIC_AZURE_DRAGON_4K=1`、`VISUAL_ONLY=0`、`CAPTURE_SEQUENCE=0`，开启严格生命周期检查。Godot 4.6.2 / Vulkan Forward+ / RTX 5090 D v2。
- 37 张原生关键帧逐张核验为 3840×2160，没有放大或重绘。人工检查四向贯穿，以及东向聚气、出刃、消散和高差/前景树木遮挡：龙身透出地格与人物，前景树木仍遮挡龙身。

完整专项同时覆盖 0–9 级、逐目标接触、护盾、免疫、击倒、空线、屏障、取消、相机/资源恢复和预览回拖。这里是受控战斗场景的生产渲染检查，不代表自然游玩 E2E、全量回归或实时帧率验收。此前终极版本视频使用调整前的实体材质；当前质感以本次截图为准。

- 原生日志（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon-spirit/native-4k.log`）
- 编译日志（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon-spirit/build.log`）
- 逐图尺寸和源文件 SHA-256（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon-spirit/media-verification.json`）
- 东向贯穿（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon-spirit/4k/East_062.png`）
- 西向贯穿（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon-spirit/4k/West_052.png`）
- 北向贯穿（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon-spirit/4k/North_062.png`）
- 南向贯穿（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon-spirit/4k/South_072.png`）
- 高差与树木遮挡（历史文件：`docs/reviews/evidence/2026-09-20-azure-dragon-spirit/4k/large_height_050.png`）
