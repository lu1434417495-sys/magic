# 旋风斩动画落地与验证

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

日期：2026-09-20。工作区：`E:/game/magic` 的共享未提交 checkout。用户批准 [动画提案](../proposals/battle/skills/whirlwind_slash_animation.md) 后实施。现有其他战斗技能、方向系统和素材修改均保留，本记录只覆盖路径旋斩切片，不代表整棵工作区已审核。

## 已实现

正式 `warrior_whirlwind_slash` 命令同步完成规则结算，新增通用 typed 路径事实进入公共演出队列。画面按真实推挤、进格、接触与收尾顺序播放；支持空路、跨步再次攻击、大体型去重、护盾、暴击、击杀、锁向、屏障裁剪和提前中断。四次有效命中的踉跄提示在路径收尾出现。没有改动本技能 JSON、数值、AI 评分、熟练度或存档格式。

六种外观新增八相位回旋图集，共 6 张 PNG、48 个姿势资源；已核对 alpha 为 0..255，素材已导入并从正式播放器借用。起手和收势衔接本外观的四向普通攻击帧，未知回旋外观保留自身人物。程序刀光分片排序，音效由播放器持有瞬时音源；脚锚随真实路径插值，血条和防御朝向独立。首版依提案允许项省略尘土与水痕。

当前所有者与精确时序见 [战斗地图呈现](../design/ui/battle_map_presentation.md)，素材登记及复建见 [旋风斩素材](../content/ui/battle_whirlwind_art.md)。

## 本次验证

`dotnet build magic.csproj --no-restore`：成功，0 警告、0 错误。Godot 4.6.2 Mono 导入新素材成功。

专项 runner 均使用 `--lifecycle-correctness --fail-on-output-error`，六个入口全部通过：

| 入口 | 检查重点 | 原始日志 |
| --- | --- | --- |
| `run_whirlwind_presentation_facts_regression.cs` | 1/3/6 步四向、空路、命中分支、同格去重 / 跨格再击、零步 / 中途受阻、普通陷阱、进格后绊索中断无 AOE、大施术者、四击踉跄、局部高度、屏障裁剪、快照独立性 | 最终专项日志（历史文件：`docs/reviews/evidence/2026-09-20-whirlwind/whirlwind-final.log`） |
| `run_whirlwind_presentation_regression.cs` | world scene → command proxy → delta → panel → player，逐格插值、接触 HP、六种外观、锁向标记、站姿恢复、未知外观、跳帧、取消、镜头和临时节点清理 | 最终专项日志（历史文件：`docs/reviews/evidence/2026-09-20-whirlwind/whirlwind-final.log`） |
| `run_battle_ai_charge_path_aoe_behavior_regression.cs` | 既有正式路径攻击 AI 和熟练度行为 | AI 日志（历史文件：`docs/reviews/evidence/2026-09-20-whirlwind/charge-ai.log`） |
| `run_battle_movement_presentation_regression.cs` | 既有移动、方向选择和公共门控 | 移动日志（历史文件：`docs/reviews/evidence/2026-09-20-whirlwind/movement.log`） |
| `run_combo_strike_presentation_regression.cs` | 既有重复攻击与共享动作 / 素材清理 | 连击日志（历史文件：`docs/reviews/evidence/2026-09-20-whirlwind/combo.log`） |
| `run_shadow_stitch_presentation_regression.cs` | 既有近战锁向演出 | 影缝日志（历史文件：`docs/reviews/evidence/2026-09-20-whirlwind/shadow.log`） |

最终刀光高度 / 起始相位校准后，重新构建并运行两个旋风斩专项；其他四个既有入口此前通过，其后没有改动它们或共用运行时。

失败诊断与处理：最初夹具只设置斗气数值却没有解锁斗气，被正式施法门槛拒绝；补上 `UnlockCombatResource`。最初阻挡夹具只改 cell passable，没有构成正式冲锋使用的有效地形阻挡；改为真实不可跨越高差，并重建地形列 / runtime edges。未为通过测试放宽正式规则。

## 原生画面

同一受控正式场景入口在 Vulkan / NVIDIA GeForce RTX 5090 D v2 上运行，原生窗口实际为 1280×720 Windowed 和 3840×2160 Fullscreen，均 PASS。最终 原生日志（历史文件：`docs/reviews/evidence/2026-09-20-whirlwind/native.log`） 包含物理分辨率、结果以及 shutdown `failures=0 legacy_debt=0`。

逐帧检查了人物换帧、持续推进、前后人物遮挡、银白青蓝弧、接触后 HP / 飘字与站姿恢复；六种外观、四向及两种分辨率均通过场景断言。原生测试以受控正式命令驱动，没有覆盖从登录到学习技能的完整玩家旅程。

- 720p 原生画面回放（历史文件：`docs/reviews/evidence/2026-09-20-whirlwind/whirlwind-720p.mp4`）：53 帧按 50 fps 重组，三格 1.06 秒；未录制音轨。
- 720p 接触画面（历史文件：`docs/reviews/evidence/2026-09-20-whirlwind/whirlwind-contact-720p.png`）。
- 4K 原生画面（历史文件：`docs/reviews/evidence/2026-09-20-whirlwind/whirlwind-4k.png`）。

复现原生入口：设置 `MAGIC_WHIRL_CAPTURE_DIR` 后执行 `godot --path . -s res://tests/world_map/runtime/run_whirlwind_presentation_regression.cs`；设置 `MAGIC_WHIRL_CAPTURE_FRAMES=1` 会额外写三格逐帧图像。测试使用独享临时存档并清理。

本次是专项与受控原生场景验证；未执行全量常规回归、战斗数值模拟或 CI。尚未提交 Git。
