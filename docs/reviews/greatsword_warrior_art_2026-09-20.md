# 单格巨剑战士与旋风斩素材验证

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

日期：2026-09-20。范围：当前共享工作区中的巨剑战士外观追加，不代表其他并行修改已全部验证。

## 已落地

- 新增普通 1×1 人形巨剑战士：深色钢甲、暗红围巾、宽刃双手巨剑，无盾。四向身份参考及五张动作图集保留生成器原始透明像素；生成提示与来源见 `assets/main/battle/units/player/greatsword_warrior_attack/generation_prompts.json`。
- 配齐四向待机、36 个普通攻击姿势资源和 8 个回旋相位。四向攻击图集为 1254×1254，回旋图集为 1774×887，均为 RGBA、alpha 0–255。ReturnGuard 复用 Guard 的裁切与脚点。
- 正式 catalog 新增 41 个公开入口（基础外观、四向待机、36 个攻击姿势）。`BattleUnitFacingArt` 与 `BattleBoardController.WhirlArt` 登记新外观，旋风斩起手、回旋和收势保持同一人物与武器。
- `BattleBoardSnapshotBuilder.ResolveUnitSpriteAssetId` 根据当前武器 `ProfileTypeId = greatsword` 为未指定固定外观的队员选图；完整快照和增量刷新共用该入口，显式外观优先，不修改规则占地或写回存档。

当前实现说明：[攻击素材](../content/ui/battle_player_attack_art.md)、[旋风斩素材](../content/ui/battle_whirlwind_art.md)、[战斗地图呈现](../design/ui/battle_map_presentation.md)。

## 当前验证

`dotnet build magic.csproj --no-restore` 成功，0 警告、0 错误。随后 `godot --headless --editor --path . --quit` 导入成功。

三个专项入口分别通过 `python tests/run_regression_suite.py --pattern <文件名> --lifecycle-correctness --fail-on-output-error --log-file <日志路径>` 执行；各自外层 runner 为 1/1 成功，生命周期 failures=0、legacy_debt=0。

| 入口 | 结果与检查范围 | 本地日志 |
| --- | --- | --- |
| `run_battle_unit_attack_art_regression.cs` | PASS，27.11 秒；十种外观的实际目录资源、姿势、透明像素、脚点及 Guard 一致性 | `evidence/2026-09-20-greatsword/attack-art.log` |
| `run_battle_player_sprite_regression.cs` | PASS，27.46 秒；巨剑装备增量选图、四向显示、单格占地、固定外观优先且不写回状态 | `evidence/2026-09-20-greatsword/player-sprite.log` |
| `run_whirlwind_presentation_regression.cs` | PASS，32.36 秒；增加巨剑四向、锁向、取消及 4K 用例，检查整个动作保留巨剑贴图、移动脚锚、最终站姿和结算不重复 | `evidence/2026-09-20-greatsword/whirlwind.log` |

另以非 headless Godot 运行正式场景回归入口，Vulkan Forward+ / RTX 5090 D v2；日志确认先运行 1280×720 窗口，再运行 3840×2160 全屏，最终 PASS。人工检查了起手、回旋接触和 4K 截图，巨剑造型、双手握柄和透明轮廓可辨。此入口通过受控场景与正式命令代理验证，不是从登录开始的完整应用 E2E；本次未执行全量测试或 CI。

## 画面证据

- 720p 原生画面回放（历史文件：`docs/reviews/evidence/2026-09-20-greatsword/greatsword-whirlwind-720p.mp4`）：53 张原生渲染帧，每步推进 0.02 秒，按 50 fps 合成约 1.06 秒视频，无音轨。
- 720p 接触帧（历史文件：`docs/reviews/evidence/2026-09-20-greatsword/greatsword-contact-720p.png`）。
- 3840×2160 原生全屏帧（历史文件：`docs/reviews/evidence/2026-09-20-greatsword/greatsword-whirlwind-4k.png`）。
- 原生日志：`evidence/2026-09-20-greatsword/native.log`。日志保存在本地，受现有日志忽略规则约束。
