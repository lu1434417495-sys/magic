# 战士四向攻击素材

日期：2026-09-19。用于正式连击播放器的手绘 2D 战士动作，不改变技能数值或武器规则。

## 文件与来源

素材保存在 `assets/main/battle/units/player/warrior_attack/`：

| 图集 | 正式方向 | 屏幕朝向 |
| --- | --- | --- |
| `front_right.png` | East | 右前 |
| `front_left.png` | South | 左前 |
| `back_left.png` | West | 左后 |
| `back_right.png` | North | 右后 |

四张图分别由内置 `image_gen.imagegen` 生成，未使用 CLI。每张实际为 **1254 × 1254 RGBA**、透明背景、3 × 3 格；提示中的 2048 是请求尺寸，非实际输出尺寸。首张以项目已有 `basic_warrior_4way.png` 为角色与绘画参考，其他三张同时参考首张动作图及原四向站姿。四个方向分别绘制，没有用水平镜像代替背面。银色头盔与肩甲、红色纹章罩袍、剑和圆盾保持相同角色身份。

完整实际生成提示保存在同目录 `generation_prompts.json`，按上述四个方向索引；内容包括关节动作、挥击姿势、透明背景与方向约束。

## 帧与地面标定

每个方向登记 00–08 共 9 个 `BattleUnitSpriteTexture` 资源，对应 Guard、Raise、Backswing、Swing、Contact、FollowThrough、Retract、Recover、ReturnGuard。图集中 07 是回到抬剑位置的姿势，用于衔接下一击；最后一击回收后直接进入 ReturnGuard。08 资源有意引用 00 的同一图像，保证最终归位一致。生成图中的少量姿势经人工选帧：左前 / 右后在 Swing 段提前使用 Contact 绘图，左前 FollowThrough 使用 Retract 绘图，避免不朝向目标的剑势造成反向抽动；9 个时序资源不表示 9 张各不相同的画。

`tools/assets/build_player_attack_frames.py --kind warrior` 只读取 PNG 的 alpha、测量主体与双脚，生成 `.tres`、`atlas_metadata.json` 和 catalog 条目，不改动原始 PNG。按实际不透明人物边界裁取 AtlasTexture 区域，长剑超过规则格线时仍保留完整剑尖；每帧分别记录双脚接地点。播放依据脚点中点对齐地面，同一动作固定像素缩放，避免举剑改变包围盒后人物忽大忽小。

现有 `basic_warrior_{direction}.tres` 仍保留原 asset ID，但引用对应图集 00 帧，避免待机转入攻击时突然换形。原始 `basic_warrior_4way.png` 保留。PNG 导入开启 mipmap 和透明边缘修复；运行时贴图由 engine asset catalog 借用，播放器不创建或释放原图资源。

资源 ID 格式为 `battle.unit.player.warrior.attack.{direction}.{00..08}`。四向 36 个动作条目加上现有的四向站姿入口均由正式播放器消费。此页保留战士素材的制作细节；当前九种基础外观均已有各自的四向动作与 Guard 站姿配套。

## 验证入口

- `run_battle_unit_attack_art_regression.cs`：资源完整性、透明脚点、图集区域、动作像素不同、首尾与站姿一致。
- `run_battle_player_sprite_regression.cs`：既有人物贴图、四向尺度、脚锚与阴影。
- `run_combo_strike_presentation_regression.cs`：正式场景四向实际切帧、接触事实、锁向 / 取消恢复；可输出原生连续帧。

本次验证结果见 [连击实施记录](../../reviews/combo_strike_animation_2026-09-19.md)。

九种外观的当前目录、武器构型、资源数量和连击消费边界见 [基础角色四向攻击素材](battle_player_attack_art.md)。
