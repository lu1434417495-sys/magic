# 基础角色四向攻击素材

日期：2026-09-20。本文记录当前十种基础角色外观的手绘 2D 动作资产、切片与待机配套。动作图集由 `BattleRepeatAttackPresentationPlayer`、路径旋斩起手 / 收势、部分法术以及精准射击消费；素材覆盖十种外观，不表示所有技能、武器或角色都已接入动作播放。

## 外观与武器

素材目录为 `assets/main/battle/units/player/{kind}_attack/`，角色身份参考同级的 `basic_{kind}_4way.png`。以下构型来自当前图集与各目录保存的生成提示，不由技能名称推断。

| kind | 外观 | 图中武器与动作 |
| --- | --- | --- |
| `warrior` | 银色头盔与肩甲、红色纹章罩袍 | 单手剑、圆盾；抬剑、挥击与回收 |
| `mage` | 灰发长须、深蓝金边长袍、腰间皮袋 | 蓝晶长木杖；抬杖、前推与空手施法手势 |
| `archer` | 绿色兜帽短披风、棕色皮甲、背部箭袋 | 木制反曲弓与箭；举弓、拉弦、释放与取箭 |
| `spear_warrior` | 钢盔和胸甲、土黄色围巾与短袍 | 木杆金属枪头长枪；双手架枪、前刺与回收 |
| `shield_warrior` | 封闭钢盔、锁甲、蓝色罩袍 | 单手剑、大型蓝色鸢形盾；持盾挥剑 |
| `warlock` | 深紫兜帽长袍、金属胸扣与腰坠 | 短紫晶魔杖、怀抱皮面魔典；举杖、前推与回收 |
| `assassin` | 深色兜帽面罩、层叠皮甲、暗青腰布 | 双匕首；主手斩刺、另一手防护与回收 |
| `berserker` | 红发胡须、赤膊皮带、单肩皮毛与毛边靴 | 双手双刃战斧；举斧、劈砍与回收 |
| `greatsword_warrior` | 深色钢甲、封闭头盔、暗红围巾与腰布、皮靴 | 单把宽刃巨剑，全程双手握柄，无盾；普通单格人形 |
| `knight` | 金边银色全身板甲、蓝披风、蓝白纹章罩袍 | 双手长剑，无盾；蓄剑、挥斩与回收 |

每种外观包含四张 3 × 3 图集，共 **40 张 RGBA PNG、360 个姿势 `.tres` 资源**。当前 36 张图为 **1254 × 1254**；狂战士的 `front_right`、`back_left`、`back_right` 为 **1230 × 1278**，`front_left` 为 **1224 × 1285**。40 张均保留实际透明 alpha，范围为 0–255。生成提示中的请求尺寸不代替文件实际尺寸，切片脚本按实际宽高测量。

## 方向与姿势

四向文件和正式 `BattleFacing` 的对应关系由 `BattleUnitFacingArt.DirectionSuffixes` 统一维护，攻击帧沿用同一顺序。

| 正式方向 | 图集文件 | 屏幕朝向 |
| --- | --- | --- |
| East | `front_right.png` | 右前 |
| South | `front_left.png` | 左前 |
| West | `back_left.png` | 左后 |
| North | `back_right.png` | 右后 |

图集按行从左到右读取。每方向的资源编号为 **00–08**，对应 `BattleUnitAttackPose`：

| 编号 | 姿势 | 素材含义 |
| --- | --- | --- |
| 00 | Guard | 原始待机持械姿势 |
| 01 | Raise | 举起或架起武器 |
| 02 | Backswing | 蓄势、后摆或拉弦 |
| 03 | Swing | 挥出、前推或满弓 |
| 04 | Contact | 接触或释放姿势 |
| 05 | FollowThrough | 动作顺势延续 |
| 06 | Retract | 手臂与武器回收 |
| 07 | Recover | 回到准备姿势 |
| 08 | ReturnGuard | 回到与 00 完全相同的待机绘图 |

08 资源有意复用 00 的裁剪区和脚点，不使用生成图右下格的近似站姿，避免收势时角色形体跳变。360 表示时序资源数，不表示 360 张互不重复的绘图。战士还有定点选帧：左前、右后的 03 复用 04，左前的 05 复用 06；规则保存在切片脚本中，其余外观按测得的行列姿势登记。

## 切片、脚点与待机

`tools/assets/build_player_attack_frames.py` 需要 Pillow，仅用于素材制作。运行 `python tools/assets/build_player_attack_frames.py --kind mage` 可重建指定外观；`--kind` 可重复，省略时处理十种已登记外观。

脚本只读取 PNG，不重绘、缩放或修改原图。它按 alpha ≥ 128 的主体连通区域识别九个角色，以主体重心确定姿势序号；裁剪区保留透明边缘，长武器跨越规则格线时按完整主体区域测量。双脚从人物下部逐步收窄的采样带中识别，过滤窄杖尖及底端离地过高的衣摆、盾角，记录 `LeftFootContact`、`RightFootContact`；长袍、武器靠近地面的帧仍应人工核对脚点确实落在鞋底。在 `CAST_TIPS` 中登记了施法焦点颜色的外观，还会在每个姿势里取该颜色像素的质心，写入 `cast_point` / `CastPoint`（同样使用裁剪区坐标，零表示没有）。目前只登记了法师的蓝晶杖头，火球播放器据此让火核跟随水晶聚集，并从 Contact 帧出手；未登记的外观不会借用攻击帧来施法。

每次重建写出同目录 `{direction}_{00..08}.tres`、`atlas_metadata.json`，补齐 `data/configs/engine_assets/engine_asset_catalog.tres` 中缺少的条目，并更新同级 `basic_{kind}_{direction}.tres` 为对应 Guard 裁剪区。四向待机 asset ID 保持不变，原 `basic_{kind}_4way.png` 保留作为身份参考。每种外观有 36 个动作资源与 4 个配套四向待机入口。

动作资源 ID 为 `battle.unit.player.{kind}.attack.{direction}.{00..08}`。`BattleBoardController.AttackArt` 借用正式 catalog 贴图，以双脚接地点中点对齐地面，按 Guard 与站姿的尺寸关系计算一次缩放；后续姿势沿用该尺度，举高武器不会令人物自动缩小。资源由进程级 engine asset owner 持有，播放器不修改或释放借用的贴图。

## 来源记录与当前消费范围

各目录的 `generation_prompts.json` 保存内置 `image_gen` 的身份、方向、姿势与透明背景提示；部分目录还记录了定点修图过程及最终来源。刺客和狂战士另有 `generation_edits.json`，记录轮廓留白等修图提示；狂战士的 `generation_overlap_fix.json` 记录右后图集相邻姿势边缘串入的修正。素材保留各自武器构型，不在 PNG 内绘制命中特效、伤害数字或技能规则。

`BattleUnitAttackArt` 从 `BattleUnitFacingArt.Appearances` 建立十种外观的动作索引，既接受基础外观 ID，也接受同套四向站姿 ID。`BattleRepeatAttackPresentationPlayer` 是当前动作切帧的消费方：按段事实的 `AttackFacing` 选择方向，接触时消费真实结算快照，收势和取消时恢复正式朝向站姿。路径旋斩用它做起手和收势；`BattleFireballPresentationPlayer` 只在 Contact 帧带施法焦点时，用它表现法师的聚火与出手。未登记外观不借用其他角色的动作图。

是否进入该播放器仍由 `BattleRepeatAttackPresentationRules` 的重复攻击效果、武器伤害和近战武器条件决定；外观资产不会增加弓类连击、施法动作入口或改变命中、费用、TU。弓箭手与施法者图集具备自身武器动作，不等于其他远程技能或法术已接入本播放器。正式展示调用链见 [战斗地图呈现](../../design/ui/battle_map_presentation.md)，战士首批素材细节见 [战士四向攻击素材](battle_warrior_attack_art.md)。

## 弓箭手精准射击接线

弓箭手的四向 Contact（04）资源额外登记 `ProjectilePoint`，定位松弦帧的弓握处。标定使用原图像素：右前 `(760,576)`、左前 `(540,570)`、左后 `(523,520)`、右后 `(763,510)`，切片时扣除 region 原点。`BattleRangedShotPresentationPlayer` 只为有该标记的弓类外观切换拉弓帧，独立于 `CastPoint`，不影响法师施法素材资格。该字段同步保存在 `atlas_metadata.json` 与 `tools/assets/build_player_attack_frames.py`，源 PNG 未改动。

## 巨剑战士接线

`battle.unit.player.greatsword_warrior` 及四向 ID 已登记到正式 engine asset catalog，36 个普通动作和 8 个回旋相位分别在 `greatsword_warrior_attack/`、`greatsword_warrior_whirl/`。身份参考是 `basic_greatsword_warrior_4way.png`；参考和动作生成提示集中在攻击目录的 `generation_prompts.json`。`BattleBoardSnapshotBuilder` 对没有固定外观的队员按当前武器 `ProfileTypeId = greatsword` 选择本套贴图；完整刷新和单位增量走同一入口，显式外观优先。此选择不修改角色占地、属性或存档。原生画面和测试见 [巨剑战士验证](../../reviews/greatsword_warrior_art_2026-09-20.md)。
