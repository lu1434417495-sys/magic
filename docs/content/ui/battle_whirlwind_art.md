# 旋风斩动作素材

2026-09-20 已接入正式棋盘播放器；当前实现见 [战斗地图呈现](../../design/ui/battle_map_presentation.md)。

## 资源与登记

七种外观各使用一张 RGBA 图集与八个 `BattleUnitSpriteTexture` 相位：`warrior`、`berserker`、`knight`、`shield_warrior`、`spear_warrior`、`assassin`、`greatsword_warrior`。资源位于 `assets/main/battle/units/player/{kind}_whirl/`：

- `spin.png`：保留生成器原始透明像素，实际 1774×887，4 列×2 行。
- `spin_00.tres` 至 `spin_07.tres`：独立裁切矩形、左右脚点；借用同一 PNG。
- `atlas_metadata.json`：可复查的图集尺寸、区域和脚点标定。

`BattleBoardController.WhirlArt` 按已有外观 asset ID 及其四向别名登记回旋能力，不读取职业或技能 ID。七种以外的外观保持自身人物，仍可播放通用位移、刀光与结果。起手和收势复用同外观的四向普通攻击帧。

一圈由八个姿势相位组成，周期 0.36 秒；推进方向决定相位偏移，转身不写规则 `Facing`。缩放从站姿与首相位的可见高度校准一次，后续相位保持同一像素尺度；脚点中点始终对齐当时移动中的脚锚，血条和防御方向标记不随身体旋转。

## 来源与复建

图集由内置 imagegen 依据各自现有 `basic_{kind}_4way.png` 参考图生成，首批六种的完整提示及原始来源记录在 `tools/assets/whirlwind_generation.json`；巨剑战士记录在 `greatsword_warrior_attack/generation_prompts.json`。正式资源均已复制进项目，不依赖生成目录加载。

`python tools/assets/build_whirlwind_frames.py` 只读取 alpha 连通分量并生成区域 / 脚点元数据，不修改 PNG 像素。它要求八个独立人物和有效透明通道；只有缺少 `.png.import` 时才写初始导入设置，保留已有 Godot 导入 UID。新增 PNG 导入开启 mipmap 和 alpha border 修正。

`--audio` 额外生成 `assets/main/battle/effects/whirlwind/` 中的六段原创合成 WAV：prepare、sweep、impact、shield、recover、blocked。均为 44.1 kHz 单声道；推进音 1.6 秒，同步接触最多叠加一次实体和一次护盾音。播放器拥有瞬时音源并负责停止 / 释放，资源由 engine asset owner 借用。

首版统一省略地面尘土和水痕；刀光是分段程序图形，不将装饰圆弧当作攻击格或命中判定。

## 验证

巨剑战士追加验证见 [巨剑战士记录](../../reviews/greatsword_warrior_art_2026-09-20.md)；首批实际运行与画面记录见 [旋风斩验证](../../reviews/whirlwind_animation_2026-09-20.md)。图集 alpha、资源导入、动作切帧、脚锚及七种外观均经过核对；原生场景入口支持 720p / 4K。
