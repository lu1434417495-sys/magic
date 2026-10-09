# 破甲箭动画

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

正式 `archer_armor_piercer` 已接入四向拉弓、胸甲缝隙瞄准、细长箭头、金属冲击、裂纹与甲片碎屑反馈。制作工具新增“破甲箭”和“满级破甲”样例。生产技能只添加 `animation_profile_id: armor_piercer`；伤害、费用、成长、状态规则和存档格式保持原样。

原生录像：普通破甲 → 满级破甲（历史文件：`docs/reviews/evidence/2026-09-20-armor-piercer/final/armor-piercer.mp4`）。1280×720、50 fps、2.32 秒、无声，来自受控测试场景的正式战斗渲染链路。

## 表现与数据

预设为 0.42 秒起手、0.75 倍飞行时间和 0.62 秒收势。瞄准位置在胸甲区域，箭从四向 Contact 帧的实际弓口发出。破甲成功时出现短裂纹和少量金属碎屑；AC 减值更强时增加裂开幅度与碎屑数量。复用已登记的弓箭音效，金属接触借用阻挡音效资源。

`BattleRangedShotContentRules` 允许单次武器伤害追加一个 `armor_break` 效果，继续复用单发远程模板。`ArmorBreakAttempt` 只决定瞄准与箭头；`ArmorBreakAtImpact` 从本次 `StatusEffectIds` 和接触时实际状态冻结 AC 减值及持续时间。AC 减值共用 `BattleHitResolver.GetArmorBreakPenalty` 的既有公式，UI 不重新计算，也不读取实时单位。

等级 0 为 AC −2 / 40 TU，等级 1–2 为 AC −2 / 60 TU，等级 3–4 为 AC −2 / 80 TU，等级 5 为 AC −4 / 100 TU。护盾吸收伤害时仍按实际生效的破甲同时反馈；落空、屏障阻挡和击倒不显示破甲成功，已有状态不会让本次落空冒出破甲提示。

## 验证

`dotnet build magic.csproj --no-restore --nologo`：0 警告、0 错误，exit=0。

两项聚焦回归均 PASS、exit=0，使用 `--fail-on-output-error --lifecycle-correctness`，退出报告无生命周期故障：

- `run_aimed_shot_presentation_regression.cs`：正式 world / proxy / command / panel 验证精准射击、钉射与破甲箭；覆盖四向、1 / 3 / 5 格、高差、各命中分支、锁向、取消、拒绝、费用和资源清理；破甲箭增加等级 0 / 1 / 3 / 4 / 5、已有状态时落空、刷新与事实隔离。
- `run_battle_animation_preview_regression.cs`：实际控件选择破甲箭、普通 / 满级及护盾 / 击倒 / 屏障 / 落空 / 暴击样例，核对状态文字、时间定位和资源生命周期。

验证场景显式使用 `preserveZero: true` 保留技能 0 级；缺省写入 0 会清除等级记录并采用默认等级，原先无法区分破甲箭 0 / 1 级的 40 / 60 TU。

最终调整胸甲瞄准点和裂纹尺寸后重新构建，并完整执行原生远程动画回归：PASS、exit=0，生命周期报告 failures=0。逐帧检查起手、飞行、命中和收势，以及四向、高差、护盾、已有破甲时落空等画面。录像完整解码通过，共 116 帧。

关键画面：

- 拉弓瞄准（历史文件：`docs/reviews/evidence/2026-09-20-armor-piercer/final/hit_sequence_012.png`）、箭矢飞行（历史文件：`docs/reviews/evidence/2026-09-20-armor-piercer/final/hit_sequence_024.png`）、普通破甲命中（历史文件：`docs/reviews/evidence/2026-09-20-armor-piercer/final/hit_sequence_035.png`）、收势（历史文件：`docs/reviews/evidence/2026-09-20-armor-piercer/final/hit_sequence_049.png`）。
- 满级破甲（历史文件：`docs/reviews/evidence/2026-09-20-armor-piercer/final/max_level_sequence_034.png`）、护盾吸收且破甲生效（历史文件：`docs/reviews/evidence/2026-09-20-armor-piercer/final/armor_piercer_shield_East_3_4_36.png`）、已有破甲时落空（历史文件：`docs/reviews/evidence/2026-09-20-armor-piercer/final/armor_piercer_miss_existing_East_3_4_36.png`）。
- 向北且有高差（历史文件：`docs/reviews/evidence/2026-09-20-armor-piercer/final/armor_piercer_hit_North_3_5_36.png`）、向西（历史文件：`docs/reviews/evidence/2026-09-20-armor-piercer/final/armor_piercer_hit_West_3_4_36.png`）、向南（历史文件：`docs/reviews/evidence/2026-09-20-armor-piercer/final/armor_piercer_hit_South_3_4_36.png`）。

本次完成专项回归与 720p 原生受控场景验证，未执行全量例行套件、自然流程 E2E 或原生 4K 验证。
