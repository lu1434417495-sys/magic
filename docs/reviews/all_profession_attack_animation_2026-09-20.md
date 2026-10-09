# 九种职业外观四向连击动作验收

日期：2026-09-20。当前共享工作区的定向实现与验收记录；未提交，不代表完整回归、CI 或应用主页起步 E2E。

## 当前实现

战士、法师、弓箭手、长枪战士、持盾战士、术士、刺客、狂战士、骑士各有四向手绘动作图集，共 36 张真实 RGBA PNG、324 个姿势资源。相对战士首批，本次新增八种外观的 32 张图集和 288 个姿势资源。每种外观保留自身武器构型；各方向的 Guard 同时作为正式待机贴图，ReturnGuard 复用 Guard 的裁剪区和双脚点。

`BattleUnitFacingArt.Appearances` 与 `DirectionSuffixes` 统一九种外观、四向顺序；`BattleUnitAttackArt` 从该登记表构建动作 ID。既有 `BattleRepeatAttackPresentationPlayer` / `BattleBoardController.AttackArt` 使用逐帧图像、固定动作尺度和独立脚点。四向显式贴图 ID 解析同一外观自己的动作集，未登记外观不会冒用战士图片。

`tools/assets/build_player_attack_frames.py` 测量 alpha 并写出 AtlasTexture、脚点、Guard 与 catalog 条目，不修改 PNG。全部 36 张图集启用 mipmap；catalog 当前为 1072 个纹理条目、1074 个发布资产。同步更新资源计数断言，但没有声称运行 Windows 导出。

原生复查修正了以下素材问题：

- 骑士右前 02 以及持盾战士五帧的脚点曾误选衣摆或盾角；筛选增加贴近地面的条件，六处现已人工核对到真实鞋底，并在原生蓄势画面确认不再整身下跳。
- 长枪右前 05 换为保留完整金属枪尖的终稿；右后图缩小并重新标定，使四方向人体尺寸接近。
- 狂战士右后 04/05 的矩形裁剪区曾带入相邻人物边缘；通过内置 ImageGen 增加留白后重建。最终 36 张图的主体裁剪区加两像素边缘检查未发现相邻人物串入。

来源提示、实际图片尺寸与动作编号见 [基础角色攻击素材](../content/ui/battle_player_attack_art.md)。未改变技能数值、近战武器条件、命中规则、TU 或存档格式。

## 定向验证

`dotnet build magic.csproj --no-restore` 最终通过：0 警告、0 错误。Godot 导入完成；定向 `git diff --check` 通过。

以下八个入口通过正式 runner，启用 `--fail-on-output-error --lifecycle-correctness`：

- `run_battle_unit_attack_art_regression.cs`
- `run_battle_player_sprite_regression.cs`
- `run_combo_strike_presentation_facts_regression.cs`
- `run_combo_strike_presentation_regression.cs`
- `run_engine_asset_catalog_regression.cs`
- `run_battle_movement_presentation_regression.cs`
- `run_shadow_strike_presentation_regression.cs`
- `run_heavy_blow_presentation_regression.cs`

最终修图和脚点重建后，重新执行动作资产、玩家站姿及连击场景三项，全部通过。资产测试检查九种外观 × 四向 × 九姿势、真实贴图、透明脚点、姿势像素不同、Guard 与站姿一致，以及 catalog 借用身份。场景测试额外播放全部 36 组出手并采样抬手、蓄势、接触、回收；攻击方向期望来自源与目标的几何关系，避免用被测事实自身推导期望；直接取消在世界刷新前检查站姿恢复、脚点和生命周期基线。

原生最终验证采用 Godot 4.6.2 Mono / Vulkan Forward+ / 1280×720：九职业完整连击逐一执行，以及全部 36 组单次出手四向矩阵，两个进程均 exit=0、stderr 为空、生命周期 failures=0、legacy_debt=0。

四向复测中曾出现一次相机保持断言失败。测试原先在预录六帧前缓存相机基准；逐组读取原生起手/结束画面的空地背景未见变化，现有证据不能确定当时变化来自何种输入或布局事件。基准已移至预录及 Preview 完成后、正式 IssueBattleCommand 前，断言增加外观、实际方向、相机和视口尺寸；没有修改生产相机或增加等待，随后串行原生矩阵通过。一次构建后 Godot 脚本类缓存未刷新造成启动失败，正常 editor import 后恢复。

## 原生录像与复现

本机证据目录：`C:\Users\lu\.codex\visualizations\2026\09\19\01a0b84a-8034-7ff1-b040-1f86706f00f1\all-professions`。

- `nine-professions-combo-native.mp4`：九职业各一次完整连击，逐职业 116 帧、60 FPS，共 17.4 秒。每组包含三次真实命中、随后未命中停止和收势。
- `all-professions-four-directions-native.mp4`：九职业 × 四方向，逐组 52 帧、60 FPS，共 31.2 秒。单次出手由正式资源消耗自然停止，未裁断动作事实；另有明确标注的半速版本。
- `capture-combos/`、`capture-final/` 保存原生关键帧；`native-combos-*`、`native-final-*` 是最终原生日志。`focused-checks.json`、`final-checks.json` 与逐项日志保存定向测试结果；`asset-evidence.json` 保存最终 PNG 的尺寸、alpha、mipmap 和 SHA256。
- 最终三份视频均完整解码检查通过。无压缩 PPM 为制作中间文件，编码验证后已清理；保留 PNG 关键帧、分职业 MP4、合辑和日志。`video-evidence.json` 与 `combo-video-evidence.json` 记录当时输入目录及帧数，原始连续帧可通过同一受控入口重新生成。
- `native-camera-baseline-beforefix-*` 保留相机基准调整前的失败记录，不能作为通过证据；`capture/` 与初轮视频不是最终素材验收入口。

入口仍为 `godot --path . --script res://tests/world_map/runtime/run_combo_strike_presentation_regression.cs`。设置 `MAGIC_COMBO_APPEARANCE_DEMO=combo` 逐职业展示完整连击；设为 `1` 展示全部四向；`MAGIC_COMBO_CAPTURE_DIR` 指定目录，`MAGIC_COMBO_CAPTURE_FRAMES=1` 记录连续帧，`MAGIC_COMBO_CAPTURE_RAW=1` 将连续帧保存为无压缩 PPM，关键帧仍为 PNG。完整连击目录为 `frames-{appearance}-{actualFacing}`，四向目录为 `appearance-{appearance}-{actualFacing}`。

录像来自正式 world-map 棋盘、真实命令和播放器，连续帧以 1/60 秒推进后采集原生 viewport，编码为静音视频；它是受控生产场景证据。夹具保持合法近战装备与连击命令，只更换外观以检查全部资产，不表示弓类技能或法术已经接入连击播放器。当前素材覆盖本次连击出手动作，其他技能播放器及行走、受击、死亡动画不在本次覆盖范围。
