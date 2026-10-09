# 力场墙原生动画设计样片

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

日期：2026-09-21。范围：`mage_force_wall` 玩法设计与独立动画样片。用户已要求调整数值或阻挡规则，正式玩法尚未批准，未修改该技能的生产条目。

## 交付范围

- [玩法提案](../proposals/battle/skills/mage_force_wall.md)：现状核实、推荐等级表、熟练度节奏、强度探针和正式落地范围。数值与阻挡语义均仍为草案。
- [原生场景](../../scenes/dev_tools/force_wall_animation_study.tscn)：复用正式 `BattleBoard2D` 与法师四向动作，支持3/5段、四向、高台、暂停、逐帧、循环和截图。
- [制作驱动](../../scripts/dev_tools/ForceWallAnimationStudy.cs)、[薄膜渲染组件](../../scripts/ui/BattleForceWallEffect.cs)：仅用制作几何和秒数驱动画面。未创建正式屏障实例，未执行技能命令，不消耗AP/MP或熟练度。

## 运行与捕获

```powershell
dotnet build magic.csproj
godot --path . --windowed --resolution 1280x720 scenes/dev_tools/force_wall_animation_study.tscn
```

可通过环境变量 `MAGIC_FORCE_WALL_STUDY_CAPTURE_DIR` 保存四向×两种长度×两种高台配置×六个阶段的96张PNG；`MAGIC_FORCE_WALL_STUDY_RECORD_DIR` 保存5段墙的30fps完整时间轴序列。环境捕获完成后经正式生命周期协调器退出，失败返回非零状态。

## 验证边界

本样片验证画面、方向、动作阶段、播放和清理。它不能证明提案里的阻路、攻击拦截、瞬移、AI、熟练度或技能正式接线已经完成。

## 本次结果

- `dotnet build magic.csproj --no-restore -v minimal`：退出0，0警告、0错误。此前一次被其他并行任务新写入的测试编译错误阻挡，该任务修复并冻结源代码后重建通过。
- 原生捕获：退出0，`FORCE_WALL_STUDY_CAPTURE count=198`；96张关键帧与102张连续帧。生命周期报告 `failures=0`、`legacy_debt=0`。
- 实际帧尺寸为3840×2160。抽查四方向的举杖、成墙、接触、常驻与收束画面；3/5段墙脚位于格边，高台样例整墙处于同一平台，人物在约1.15秒恢复站姿。
- MP4采用30fps，GIF采用20fps，均保持正常时间速度；不是慢放。样片为静音，未制作或接入专属音效。
- 原始捕获位于 `.tmp/force-wall-study/stills/` 与 `.tmp/force-wall-study/frames/`；日志为 `.tmp/force-wall-study/native.log`。没有执行力场墙正式命令回归、全量常规测试或数值模拟，因为此次未修改玩法规则。

## 媒体

- 正常速度动图（历史文件：`docs/reviews/evidence/2026-09-21-force-wall-study/force_wall_normal_speed.gif`）
- 正常速度视频（历史文件：`docs/reviews/evidence/2026-09-21-force-wall-study/force_wall_normal_speed.mp4`）
- 5段墙与接触涟漪，原生4K（历史文件：`docs/reviews/evidence/2026-09-21-force-wall-study/wall_front_5_contact_4k.png`）
- 背向施法与高台，原生4K（历史文件：`docs/reviews/evidence/2026-09-21-force-wall-study/wall_back_3_platform_4k.png`）

玩法仍等待用户提出具体数值或阻挡调整，生产技能目前仍沿用原来的定身效果；不能将本样片当作正式墙体已完成。
