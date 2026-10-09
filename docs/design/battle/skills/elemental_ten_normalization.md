# 十项元素与符印技能规范化及动画

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](../../../reviews/evidence/README.md)。

生产条目为 `mage_inferno_pillar`、`mage_mud_wave`、`mage_phoenix_arc`、`mage_plasma_beam`、`mage_stone_spike`、`mage_thunder_lance`、`mage_void_spike`、`mage_ember_mine`、`mage_runic_trap`、`mage_mana_leech`，分布在 `data/configs/json/skills/mage_02.json` 至 `mage_06.json`。

## 保持的机制与修正的说明

十项均选择一个地格、以目标为原点、立即对敌方结算一次伤害；3 级起另作状态豁免。动画只读取冻结的合法格、高度、屏障、目标结果及最终快照，不创建伤害、地形、召唤物或陷阱。

| 技能 | 真实范围 | 0 / 7 级伤害 | 伤害豁免 | 3 级起独立状态豁免 |
| --- | --- | --- | --- | --- |
| 炽柱爆发 | 目标中心直线 | 4D6 / 8D6 火焰 | 敏捷魔法 | 敏捷魔法，失败灼烧 |
| 泥潮术 | 从目标向前扇形 | 4D6 / 8D6 钝击 | 敏捷魔法 | 意志魔法，失败标记 |
| 凤焰弧 | 目标中心直线 | 4D6 / 8D6 火焰 | 敏捷魔法 | 敏捷魔法，失败灼烧 |
| 等离子光束 | 目标中心直线 | 5D6 / 9D6 雷电 | 敏捷魔法 | 体质魔法，失败感电 |
| 岩刺术 | 目标中心直线 | 3D6 / 7D6 穿刺 | 敏捷魔法 | 意志魔法，失败标记 |
| 惊雷贯枪 | 目标中心直线 | 4D6 / 8D6 雷电 | 敏捷魔法 | 体质魔法，失败感电 |
| 虚蚀尖刺 | 目标中心直线 | 4D6 / 8D6 负能量 | 体质魔法 | 意志魔法，失败标记 |
| 灰烬雷 | 单格，3 级起十字 | 3D6 / 7D6 火焰 | 敏捷魔法 | 敏捷魔法，失败灼烧 |
| 符印陷阱 | 单格，3 级起十字 | 3D6 / 7D6 力场 | 敏捷魔法 | 意志魔法，失败标记 |
| 蚀法孢子 | 单格，3 级起十字 | 4D6 / 8D6 力场 | 敏捷魔法 | 意志魔法，失败标记 |

所有伤害豁免成功均减半。直线以落点为中心双向展开，0–6 级长 3 格、7 级长 5 格；泥潮扇形包含落点并向前延伸 1 / 2 格，未裁剪时为 4 / 9 格。后三项 0–2 级只影响单格，3–6 级十字各臂延伸 1 格，7 级延伸 2 格，分别为 1 / 5 / 9 格。

伤害等级窗保持 0、1–2、3–4、5–6、7；状态在 3–4 / 5–6 / 7 级持续 80 / 100 / 120 TU，强度 2 / 2 / 3。原有伤害、资源、射程、范围、冷却、效果定义和等级覆盖均保留。等离子光束仍消耗 3 AP，其余为 2 AP。

文案修正了原来没有执行支撑的攻击检定、泥地加成、已行动目标踉跄、击杀咏唱、感电破抗、法盾或召唤物克制、陷阱等待触发、吸取法力及召唤承诺。尤其灰烬雷和符印陷阱当场爆发，蚀法孢子没有独立行动单位；名称不增加运行时机制。等级说明逐级显示实际伤害豁免、状态解锁、持续时间和范围。

普通上限 5、晋升上限 7，advanced 属性成长总额 180。熟练度曲线仍为 400 / 1000 / 2200 / 4000 / 6500 / 9500 / 13000；默认 `skill_damage_dice_max`、`per_target_rank` 和基础 1 保留。`BattleSkillMasteryService` 要求真实伤害或护盾吸收且有高骰事件；动画粒子和格数不会提供熟练度。本次没有调整成长速度或作平衡评价。

## 十种独立表现

每项拥有 `Battle{Name}PresentationPlayer.cs`、`Battle{Name}Effect.cs` 和 `assets/shaders/battle_{name}.gdshader`，使用同名表现预设。公共组件只负责姿势保存、音源、资源租约、飘字与生命投影。

| 名称 | 表现身份 |
| --- | --- |
| InfernoPillar | 多舌橙红体积火柱，窄热核、湍流、自阴影、烟与上扬余烬 |
| MudWave | 低矮厚重泥浪翻滚，不规则湿迹、卷曲泥峰、泡沫与泥团 |
| PhoenixArc | 红金分层焰羽展翼，胸核、尾羽、羽梗与脱落羽毛 |
| PlasmaBeam | 宽蓝紫电浆收束，连续白亮核心、双螺旋约束与分叉电丝 |
| StoneSpike | 高低宽窄不同的青灰岩簇，破碎断面、矿物纹理、琥珀裂缝与粉尘 |
| ThunderLance | 渐尖紫蓝雷枪，连续亮芯、枪头闪击与长短两级分叉放电 |
| VoidSpike | 三道高低错落的竖直黑紫裂隙，粗糙亮缘、内部逆流和向内收缩 |
| EmberMine | 炭床上低矮火团当场爆燃，橙红热核、火星与灰烟消散 |
| RunicTrap | 分笔显现的悬浮金色符文，断续地面光迹、合拢上升与碎片 |
| ManaLeech | 高低不同的半透明青绿孢囊，内部流光、自阴影与碎孢消散 |

十项各自编排形态、传播与节奏，共用一次 contact 事实。地面节点依照真实高度及深度放置；单位生命和状态在接触时投影。取消与结束恢复正式终态，先断开节点材质再释放局部 lease。没有新增存档字段或兼容分支。

接线沿 `BattleGroundPresentationStyle` → 严格导入与模板资格 → `BattleGroundImpactPresentationCapture` → `BattleAnimationTemplate` → 独立播放器。现有正式地面选敌、伤害、豁免、预览及 AI 规则不因表现改变。

## 制作与验证入口

原生制作场景 `scenes/dev_tools/battle_animation_preview.tscn` 新增十个入口。`BattleAnimationPreviewSample.Elemental.cs` 编写脱离结算的 7 级制作样例，支持四向、距离、高差、目标数、伤害、豁免、护盾、击倒、屏障、失败以及重播与正反定位。

- `run_elemental_ten_normalization_regression.cs`：生产导入、0–7 级范围/费用/说明、成长和独立状态豁免。
- `run_elemental_ten_presentation_regression.cs`：正式命令 → 冻结事实 → 生产棋盘；每技能四向与低级、3 级、近远距、高差、豁免、护盾、击倒、屏障、打断、接触前后取消和长帧，共 170 项。
- 制作预览专项：`MAGIC_ANIMATION_PREVIEW_ELEMENTAL_ONLY=1` 运行 `run_battle_animation_preview_regression.cs`，检查十个独立播放器、对应 shader、六种结果、定位与资源释放。

原生录制设置 `MAGIC_ELEMENTAL_TEN_CAPTURE_DIR`、`MAGIC_ELEMENTAL_TEN_SEQUENCE=1`。`MAGIC_ELEMENTAL_TEN_ID` 可选单项；`MAGIC_ELEMENTAL_TEN_EARLY=1` 与 `MAGIC_ELEMENTAL_TEN_SAMPLE_ONLY=1` 可运行一次东向早期样例。帧序列每帧推进 0.025 秒，按 40 FPS 编码。

首次规范化的历史结论见 [初版验收说明](../../../reviews/2026-10-04-elemental-ten-evidence.md)。后续仅表现美化的历史结论见 [美化验收说明](../../../reviews/2026-10-04-elemental-ten-polish-evidence.md)，记录十项各自材质与主体轮廓调整后的重新验证；临时媒体与日志现已按 2026-10-10 规范清理或外置，文中的历史文件标识不再是可打开的仓库附件。测试是受控生产渲染，不能代表自然玩家流程、完整常规套件、4K 或性能测量。
