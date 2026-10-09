# 钉射动画

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

正式 `archer_pinning_shot` 已接入四向拉弓、脚部瞄准、低位箭矢、钉地与满级踉跄反馈，并加入原生动画制作工具。生产技能只添加 `animation_profile_id: pinning_shot`，伤害、费用、成长、状态规则与存档格式没有改变。

钉足与满级踉跄，原生无声录像（历史媒体文件：`docs/reviews/evidence/2026-09-20-pinning-shot/final/pinning-shot.mp4`）

录像前半为等级 0 的五格钉足，后半为等级 5 的三格踉跄。Godot 4.6.2 / Vulkan 原生 1280×720，117 帧、50 fps、2.34 秒；由最终帧序列直接编码，未录声音。游戏内借用已有的拉弦、离弦、命中、阻挡与落空音效。

## 表现与事实

- `pinning_shot` 预设采用 0.34 秒起手、0.85 倍飞行时间和 0.68 秒收势。脚边括线收紧后，从四向弓口发出实体箭矢；钉足生效时，同一箭杆短暂留在落脚点。满级踉跄采用失衡回稳和短地面痕迹。
- 复用 `ranged_shot` 模板。定义接入允许单次武器伤害追加一个钉足 / 踉跄效果，没有具体技能 ID 的规则分支。
- 捕获器从当前等级的实际效果保存瞄准意图，从本次结算的 `StatusEffectIds` 与接触状态保存控制种类及持续 TU；已有钉足不能让本次落空显示控制成功。UI 只消费冻结事实。
- 等级 0–2 显示钉足 40 TU，等级 3–4 显示钉足 60 TU，等级 5 显示踉跄 40 TU。护盾吸收伤害时仍按现有规则施加控制，画面同时显示两个结果；屏障、落空和击倒不留下控制效果。
- 原生制作工具提供钉射及“满级踉跄”样例，沿用四向、距离、高差、逐帧、定位、参数编辑与资源清理。

## 验证

`dotnet build magic.csproj --nologo`：0 警告、0 错误，exit=0。

四项聚焦回归均 PASS、exit=0，使用 `--fail-on-output-error --lifecycle-correctness`，退出报告无生命周期故障：

| 入口 | 验证内容 |
| --- | --- |
| `run_aimed_shot_presentation_regression.cs` | 共用正式 world / proxy / command / panel，验证精准射击与钉射四向、距离、高差、护盾、暴击、击倒、屏障、锁向、取消、拒绝命令及临时资源清理；钉射覆盖等级 0 / 3 / 5、刷新、已有状态时落空，核对实际费用和控制结果 |
| `run_battle_animation_preview_regression.cs` | 四种动作选择、钉射与满级样例、结果文字、末尾完成、倒退恢复及预览资源生命周期 |
| `run_battle_action_participant_playback_regression.cs` | 共用远程播放器的参与者接触 / 最终同步与取消恢复 |
| `run_battle_damage_caption_regression.cs` | 公共飘字的血条上方定位与排版 |

最终原生射击 runner 同样 PASS、exit=0。检查起手、松弦、飞行、接触与收势，四向及高差的落脚点，以及护盾与控制并存、已有状态时落空。实拍后收细了脚边标记，命中后的箭杆与飞行箭矢共用绘图。

关键帧：瞄准（历史文件：`docs/reviews/evidence/2026-09-20-pinning-shot/final/hit_sequence_010.png`）、飞行（历史文件：`docs/reviews/evidence/2026-09-20-pinning-shot/final/hit_sequence_020.png`）、钉足（历史文件：`docs/reviews/evidence/2026-09-20-pinning-shot/final/hit_sequence_035.png`）、高差（历史文件：`docs/reviews/evidence/2026-09-20-pinning-shot/final/pinning_shot_hit_North_3_5_36.png`）、踉跄（历史文件：`docs/reviews/evidence/2026-09-20-pinning-shot/final/stagger_sequence_028.png`）、护盾与钉足（历史文件：`docs/reviews/evidence/2026-09-20-pinning-shot/final/pinning_shot_shield_East_3_4_36.png`）。

这是受控战斗场景的生产渲染验证；未执行全量常规套件、4K 或自然游戏流程 E2E。自动施放入口共用捕获器，但本次未单独执行自动施放场景。当前钉射没有豁免分支，本次没有增加豁免或免疫规则。
