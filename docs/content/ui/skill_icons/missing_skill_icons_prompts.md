# 缺失与共用技能图标全量生成提示词清单

> 盘点基准：扫描 `data/configs/json/skills/` 下全部 79 个技能配置文件（共 961 个技能），核对 `data/configs/engine_assets/engine_asset_catalog.tres` 与 `assets/main/battle/skills/`。
> 本清单汇总全部 **243 个**需要补绘独立专属图标的技能（其中 **15 个** `icon_id` 为空，**228 个**当前与其他技能共用/借用同一个 `icon_id`），供执行 Agent（如 GPT 调用 Gemini 网页端）逐张生图并落盘至指定位置。

---

## 一、执行与落盘规范（给执行 Agent）

1. **一技能一图**：严格逐张生成 **243 张独立 1:1 正方形图片**，严禁合并为拼图或宫格图。
2. **目标落盘路径**：所有验收合格的最终图片统一保存到仓库内的 `assets/main/battle/skills/<skill_id>.png`（不要修改或覆盖该目录下任何已有文件；如果目标文件已存在，说明已生成过，可跳过以支持断点续跑）。
3. **直接粘贴完整 Prompt**：下方每一条的 `Prompt` 代码块均已包含完整画风前缀与专属主体描述，**直接整段复制发送给 Gemini 网页端即可**，无需手工拼接，避免长对话丢失风格约束。
4. **Gemini 网页端输出格式与清洗检查**：
   - 最终写入 `assets/main/battle/skills/<skill_id>.png` 的文件**必须是真正的 PNG 编码**（文件头 `89 50 4E 47`）。若 Gemini 网页端下载的是 `.jpg` / `.jpeg` / `.webp`，请先转为无损 PNG 再保存为 `<skill_id>.png`。
   - 保持 **1:1 正方形**（推荐 `1024x1024` 或同等高分辨率正方图）。
   - 检查右下角是否带有 Gemini 网页端可见星形水印/角标；如有可见角标，需用纯底色 `#F3F1EB` 清理干净或重新生成，确保四角干净无水印。
   - 不要将任何临时下载原图、废图、候选图或截图留在仓库目录中；临时文件请放 `%TEMP%` 并在完成后清理。
   - **Git 策略**：本项目 Git 仅跟踪文本文件，`assets/main/battle/skills/*.png` 由 `.gitignore` 忽略且仅保留在磁盘本地，**严禁使用 `git add -f` 强行提交图片**。
5. **分批断点续跑建议**：总量 243 张，建议按下方编号顺序或按套装分组执行，每次写入前检查 `assets/main/battle/skills/<skill_id>.png` 是否已存在有效 PNG，已存在则跳过继续下一项。

---

## 二、统一画风与验收标准

每张生成图必须同时满足以下条件，不合格则重绘后再落盘：
- **画风一致**：粗炭黑色外轮廓线（bold charcoal-black contours）、简洁利落的几何切面着色（simple angular faceted shading）、银灰/深铁主材质 + 克制高亮魔法点缀色，与 `assets/main/battle/skills/` 现有技能图标（参考 `weapon_morningstar_viper_venom_injection.png`、`warrior_tiger_leap_assault.png`）保持一致。
- **纯色背景**：整张画布（包括所有负空间与镂空区域）必须为完全平坦的**暖象牙色 `#F3F1EB`**；严禁透明棋盘格、渐变、纸纹、场景背景、边框、UI 框。
- **构图与留白**：居中单个大徽记，主体占画布约 70%，**四边均保留至少 15% 空白边距**；毒雾、火焰、液滴、气流、锋尖等任何细节都不得贴边或被裁切；缩小到 `48x48` 像素时剪影清晰可辨。
- **无多余元素**：严禁出现任何文字、字母、数字、水印、标签或照片写实质感。
- **同套装强区分度**：同一装备套装内的多个技能已按器物、法术形态与动作姿态拉开差异，生成后需确保小缩略图下互不雷同。

---

## 三、待生成技能总表（共 243 项）

| 序号 | 类型 | `skill_id` | 中文名 | 当前 `icon_id` | 来源配置文件 | 目标输出路径 |
| --- | --- | --- | --- | --- | --- | --- |
| 001 | 无图标 | `equipment_scorpion_antidote` | 拔毒 | （空） | `data/configs/json/skills/equipment_desert_scorpion.json` | `assets/main/battle/skills/equipment_scorpion_antidote.png` |
| 002 | 无图标 | `equipment_green_viper_domain` | 蛇毒之域 | （空） | `data/configs/json/skills/equipment_green_viper.json` | `assets/main/battle/skills/equipment_green_viper_domain.png` |
| 003 | 无图标 | `equipment_viper_toxin_paralysis` | 麻痹毒触 | （空） | `data/configs/json/skills/equipment_vipers_kiss.json` | `assets/main/battle/skills/equipment_viper_toxin_paralysis.png` |
| 004 | 无图标 | `equipment_viper_toxin_sleep` | 睡眠毒触 | （空） | `data/configs/json/skills/equipment_vipers_kiss.json` | `assets/main/battle/skills/equipment_viper_toxin_sleep.png` |
| 005 | 无图标 | `equipment_viper_toxin_lethal` | 致命毒触 | （空） | `data/configs/json/skills/equipment_vipers_kiss.json` | `assets/main/battle/skills/equipment_viper_toxin_lethal.png` |
| 006 | 无图标 | `equipment_viper_antidote` | 以毒为药 | （空） | `data/configs/json/skills/equipment_vipers_kiss.json` | `assets/main/battle/skills/equipment_viper_antidote.png` |
| 007 | 无图标 | `equipment_viper_paralysis_cloud` | 麻痹毒雾 | （空） | `data/configs/json/skills/equipment_vipers_kiss.json` | `assets/main/battle/skills/equipment_viper_paralysis_cloud.png` |
| 008 | 无图标 | `equipment_viper_fang_bite` | 毒牙撕咬 | （空） | `data/configs/json/skills/equipment_vipers_kiss.json` | `assets/main/battle/skills/equipment_viper_fang_bite.png` |
| 009 | 无图标 | `equipment_viper_shedding` | 蜕皮 | （空） | `data/configs/json/skills/equipment_vipers_kiss.json` | `assets/main/battle/skills/equipment_viper_shedding.png` |
| 010 | 无图标 | `equipment_viper_call_snakes` | 唤蛇 | （空） | `data/configs/json/skills/equipment_vipers_kiss.json` | `assets/main/battle/skills/equipment_viper_call_snakes.png` |
| 011 | 无图标 | `equipment_viper_snake_bind` | 蛇群缠绕 | （空） | `data/configs/json/skills/equipment_vipers_kiss.json` | `assets/main/battle/skills/equipment_viper_snake_bind.png` |
| 012 | 无图标 | `equipment_viper_command_snakes` | 驭蛇 | （空） | `data/configs/json/skills/equipment_vipers_kiss.json` | `assets/main/battle/skills/equipment_viper_command_snakes.png` |
| 013 | 无图标 | `equipment_viper_toxic_domain` | 毒蛇领域 | （空） | `data/configs/json/skills/equipment_vipers_kiss.json` | `assets/main/battle/skills/equipment_viper_toxic_domain.png` |
| 014 | 无图标 | `equipment_viper_snake_bite` | 魔蛇撕咬 | （空） | `data/configs/json/skills/equipment_vipers_kiss.json` | `assets/main/battle/skills/equipment_viper_snake_bite.png` |
| 015 | 无图标 | `racial_rabbit_leap` | 蹬地跃 | （空） | `data/configs/json/skills/racial_rabbit_leap.json` | `assets/main/battle/skills/racial_rabbit_leap.png` |
| 016 | 共用图标 | `equipment_abyss_gazer_abyssal_domain` | 深渊领域 | `mage_grave_mist` | `data/configs/json/skills/equipment_abyss_gazer.json` | `assets/main/battle/skills/equipment_abyss_gazer_abyssal_domain.png` |
| 017 | 共用图标 | `equipment_abyss_gazer_abyssal_gaze` | 深渊凝视 | `mage_banshee_wail` | `data/configs/json/skills/equipment_abyss_gazer.json` | `assets/main/battle/skills/equipment_abyss_gazer_abyssal_gaze.png` |
| 018 | 共用图标 | `equipment_abyss_gazer_abyssal_image` | 深渊映像 | `mage_mirror_image` | `data/configs/json/skills/equipment_abyss_gazer.json` | `assets/main/battle/skills/equipment_abyss_gazer_abyssal_image.png` |
| 019 | 共用图标 | `equipment_abyss_gazer_abyssal_touch` | 深渊之触 | `mage_memory_spike` | `data/configs/json/skills/equipment_abyss_gazer.json` | `assets/main/battle/skills/equipment_abyss_gazer_abyssal_touch.png` |
| 020 | 共用图标 | `equipment_abyss_gazer_abyssal_whisper` | 深渊低语 | `mage_fear_whisper` | `data/configs/json/skills/equipment_abyss_gazer.json` | `assets/main/battle/skills/equipment_abyss_gazer_abyssal_whisper.png` |
| 021 | 共用图标 | `equipment_abyss_gazer_gaze_into_abyss` | 凝视深渊 | `mage_grand_conjuration` | `data/configs/json/skills/equipment_abyss_gazer.json` | `assets/main/battle/skills/equipment_abyss_gazer_gaze_into_abyss.png` |
| 022 | 共用图标 | `equipment_abyss_gazer_stored_rebuke` | 储能回击 | `mage_memory_spike` | `data/configs/json/skills/equipment_abyss_gazer.json` | `assets/main/battle/skills/equipment_abyss_gazer_stored_rebuke.png` |
| 023 | 共用图标 | `equipment_abyss_gazer_stunning_gaze` | 震慑凝视 | `mage_banshee_wail` | `data/configs/json/skills/equipment_abyss_gazer.json` | `assets/main/battle/skills/equipment_abyss_gazer_stunning_gaze.png` |
| 024 | 共用图标 | `equipment_abyss_gazer_tentacle` | 异体触须 | `basic_attack` | `data/configs/json/skills/equipment_abyss_gazer.json` | `assets/main/battle/skills/equipment_abyss_gazer_tentacle.png` |
| 025 | 共用图标 | `equipment_abyss_stalker_cataclysm` | 深渊压迫 | `mage_banshee_wail` | `data/configs/json/skills/equipment_abyss_stalker.json` | `assets/main/battle/skills/equipment_abyss_stalker_cataclysm.png` |
| 026 | 共用图标 | `equipment_abyss_stalker_pulse` | 寒触束缚 | `mage_banshee_wail` | `data/configs/json/skills/equipment_abyss_stalker.json` | `assets/main/battle/skills/equipment_abyss_stalker_pulse.png` |
| 027 | 共用图标 | `equipment_amethyst_psychic_mental_break` | 心灵破壁 | `mage_banshee_wail` | `data/configs/json/skills/equipment_amethyst_psychic.json` | `assets/main/battle/skills/equipment_amethyst_psychic_mental_break.png` |
| 028 | 共用图标 | `equipment_amethyst_psychic_mind_spike` | 思维尖刺 | `mage_banshee_wail` | `data/configs/json/skills/equipment_amethyst_psychic.json` | `assets/main/battle/skills/equipment_amethyst_psychic_mind_spike.png` |
| 029 | 共用图标 | `equipment_ancient_emperor_domain` | 不落王庭 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_ancient_emperor.json` | `assets/main/battle/skills/equipment_ancient_emperor_domain.png` |
| 030 | 共用图标 | `equipment_ancient_emperor_edict` | 帝王敕令·合击 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_ancient_emperor.json` | `assets/main/battle/skills/equipment_ancient_emperor_edict.png` |
| 031 | 共用图标 | `equipment_ancient_emperor_edict_assault` | 临时法令·征伐 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_ancient_emperor.json` | `assets/main/battle/skills/equipment_ancient_emperor_edict_assault.png` |
| 032 | 共用图标 | `equipment_ancient_emperor_edict_guard` | 临时法令·赦免 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_ancient_emperor.json` | `assets/main/battle/skills/equipment_ancient_emperor_edict_guard.png` |
| 033 | 共用图标 | `equipment_ancient_emperor_edict_heal` | 临时法令·赈济 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_ancient_emperor.json` | `assets/main/battle/skills/equipment_ancient_emperor_edict_heal.png` |
| 034 | 共用图标 | `equipment_black_iron_warlock_domain` | 黑铁领域 | `mage_grave_mist` | `data/configs/json/skills/equipment_black_iron_warlock.json` | `assets/main/battle/skills/equipment_black_iron_warlock_domain.png` |
| 035 | 共用图标 | `equipment_black_iron_warlock_siphon` | 代价汲取 | `mage_life_drain` | `data/configs/json/skills/equipment_black_iron_warlock.json` | `assets/main/battle/skills/equipment_black_iron_warlock_siphon.png` |
| 036 | 共用图标 | `equipment_blood_knight_blood_mist` | 血雾 | `mage_grave_mist` | `data/configs/json/skills/equipment_blood_knight.json` | `assets/main/battle/skills/equipment_blood_knight_blood_mist.png` |
| 037 | 共用图标 | `equipment_blood_knight_blood_reserve_lance` | 血能倾泻 | `warrior_blood_rain_chain` | `data/configs/json/skills/equipment_blood_knight.json` | `assets/main/battle/skills/equipment_blood_knight_blood_reserve_lance.png` |
| 038 | 共用图标 | `equipment_blood_knight_blood_reserve_mend` | 血能回流 | `warrior_blood_vein_guard_heart` | `data/configs/json/skills/equipment_blood_knight.json` | `assets/main/battle/skills/equipment_blood_knight_blood_reserve_mend.png` |
| 039 | 共用图标 | `equipment_blood_knight_blood_siphon` | 血吸 | `mage_life_drain` | `data/configs/json/skills/equipment_blood_knight.json` | `assets/main/battle/skills/equipment_blood_knight_blood_siphon.png` |
| 040 | 共用图标 | `equipment_blood_knight_heart_resonance` | 心脉共振 | `warrior_blood_mark` | `data/configs/json/skills/equipment_blood_knight.json` | `assets/main/battle/skills/equipment_blood_knight_heart_resonance.png` |
| 041 | 共用图标 | `gear_set_blood_knight_blood_frenzy` | 血之狂怒 | `warrior_bloodthirst` | `data/configs/json/skills/equipment_blood_knight.json` | `assets/main/battle/skills/gear_set_blood_knight_blood_frenzy.png` |
| 042 | 共用图标 | `equipment_blood_moon_borrow_form` | 银痕借形 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_blood_moon_hunter.json` | `assets/main/battle/skills/equipment_blood_moon_borrow_form.png` |
| 043 | 共用图标 | `equipment_blood_moon_call_wolves` | 狼牙召唤 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_blood_moon_hunter.json` | `assets/main/battle/skills/equipment_blood_moon_call_wolves.png` |
| 044 | 共用图标 | `equipment_blood_moon_curse` | 血月诅咒 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_blood_moon_hunter.json` | `assets/main/battle/skills/equipment_blood_moon_curse.png` |
| 045 | 共用图标 | `equipment_blood_moon_designate_prey` | 锁定猎物 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_blood_moon_hunter.json` | `assets/main/battle/skills/equipment_blood_moon_designate_prey.png` |
| 046 | 共用图标 | `equipment_blood_moon_flute_fear` | 猎笛·狼嚎 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_blood_moon_hunter.json` | `assets/main/battle/skills/equipment_blood_moon_flute_fear.png` |
| 047 | 共用图标 | `equipment_blood_moon_flute_heal` | 猎笛·疗护 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_blood_moon_hunter.json` | `assets/main/battle/skills/equipment_blood_moon_flute_heal.png` |
| 048 | 共用图标 | `equipment_blood_moon_flute_summon` | 猎笛·呼援 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_blood_moon_hunter.json` | `assets/main/battle/skills/equipment_blood_moon_flute_summon.png` |
| 049 | 共用图标 | `equipment_blood_moon_flute_track` | 猎笛·追踪 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_blood_moon_hunter.json` | `assets/main/battle/skills/equipment_blood_moon_flute_track.png` |
| 050 | 共用图标 | `equipment_blood_moon_hunt_form` | 血月猎形 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_blood_moon_hunter.json` | `assets/main/battle/skills/equipment_blood_moon_hunt_form.png` |
| 051 | 共用图标 | `equipment_blood_moon_hunting_domain` | 狩猎领域 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_blood_moon_hunter.json` | `assets/main/battle/skills/equipment_blood_moon_hunting_domain.png` |
| 052 | 共用图标 | `equipment_blood_moon_silver_fang` | 银牙攻击 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_blood_moon_hunter.json` | `assets/main/battle/skills/equipment_blood_moon_silver_fang.png` |
| 053 | 共用图标 | `equipment_blood_moon_sprint` | 月光冲刺 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_blood_moon_hunter.json` | `assets/main/battle/skills/equipment_blood_moon_sprint.png` |
| 054 | 共用图标 | `equipment_blood_moon_wolf_bite` | 术式猎狼撕咬 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_blood_moon_hunter.json` | `assets/main/battle/skills/equipment_blood_moon_wolf_bite.png` |
| 055 | 共用图标 | `equipment_bounty_hunter_eye` | 赏金之眼 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_bounty_hunter.json` | `assets/main/battle/skills/equipment_bounty_hunter_eye.png` |
| 056 | 共用图标 | `equipment_bounty_hunter_manacles` | 锁链镣铐 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_bounty_hunter.json` | `assets/main/battle/skills/equipment_bounty_hunter_manacles.png` |
| 057 | 共用图标 | `equipment_bounty_hunter_mark` | 赏金标记 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_bounty_hunter.json` | `assets/main/battle/skills/equipment_bounty_hunter_mark.png` |
| 058 | 共用图标 | `equipment_bounty_hunter_net` | 追踪网 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_bounty_hunter.json` | `assets/main/battle/skills/equipment_bounty_hunter_net.png` |
| 059 | 共用图标 | `equipment_bounty_hunter_rope` | 缚索 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_bounty_hunter.json` | `assets/main/battle/skills/equipment_bounty_hunter_rope.png` |
| 060 | 共用图标 | `equipment_chaos_herald_cataclysm` | 混沌爆发 | `mage_banshee_wail` | `data/configs/json/skills/equipment_chaos_herald.json` | `assets/main/battle/skills/equipment_chaos_herald_cataclysm.png` |
| 061 | 共用图标 | `equipment_chaos_herald_pulse` | 混沌弹 | `mage_banshee_wail` | `data/configs/json/skills/equipment_chaos_herald.json` | `assets/main/battle/skills/equipment_chaos_herald_pulse.png` |
| 062 | 共用图标 | `equipment_chrono_walker_glide` | 时间滑行 | `mage_mirror_image` | `data/configs/json/skills/equipment_chrono_walker.json` | `assets/main/battle/skills/equipment_chrono_walker_glide.png` |
| 063 | 共用图标 | `equipment_chrono_walker_repair` | 时光修复 | `mage_mirror_image` | `data/configs/json/skills/equipment_chrono_walker.json` | `assets/main/battle/skills/equipment_chrono_walker_repair.png` |
| 064 | 共用图标 | `equipment_chrono_walker_slow` | 时间减缓 | `mage_fear_whisper` | `data/configs/json/skills/equipment_chrono_walker.json` | `assets/main/battle/skills/equipment_chrono_walker_slow.png` |
| 065 | 共用图标 | `equipment_dawn_paladin_avatar` | 晨光化身 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_dawn_paladin.json` | `assets/main/battle/skills/equipment_dawn_paladin_avatar.png` |
| 066 | 共用图标 | `equipment_dawn_paladin_dread` | 黎明威压 | `mage_sunflare_bomb` | `data/configs/json/skills/equipment_dawn_paladin.json` | `assets/main/battle/skills/equipment_dawn_paladin_dread.png` |
| 067 | 共用图标 | `equipment_death_reaper_ring_drain` | 生命收割 | `mage_life_drain` | `data/configs/json/skills/equipment_death_reaper.json` | `assets/main/battle/skills/equipment_death_reaper_ring_drain.png` |
| 068 | 共用图标 | `equipment_death_reaper_soul_release` | 释放灵魂 | `mage_grave_mist` | `data/configs/json/skills/equipment_death_reaper.json` | `assets/main/battle/skills/equipment_death_reaper_soul_release.png` |
| 069 | 共用图标 | `gear_set_death_reaper_fear_pulse` | 恐惧脉冲 | `mage_banshee_wail` | `data/configs/json/skills/equipment_death_reaper.json` | `assets/main/battle/skills/gear_set_death_reaper_fear_pulse.png` |
| 070 | 共用图标 | `gear_set_death_reaper_harvest_mark` | 收割标记 | `mage_black_flame` | `data/configs/json/skills/equipment_death_reaper.json` | `assets/main/battle/skills/gear_set_death_reaper_harvest_mark.png` |
| 071 | 共用图标 | `gear_set_death_reaper_reaper_manifest` | 收割者显形 | `mage_banshee_wail` | `data/configs/json/skills/equipment_death_reaper.json` | `assets/main/battle/skills/gear_set_death_reaper_reaper_manifest.png` |
| 072 | 共用图标 | `equipment_scorpion_claw` | 爪刺 | `equipment_phoenix_rebirth_gauntlet_fire_strike` | `data/configs/json/skills/equipment_desert_scorpion.json` | `assets/main/battle/skills/equipment_scorpion_claw.png` |
| 073 | 共用图标 | `equipment_scorpion_coating` | 蝎毒淬刃 | `warrior_shadow_hide_stance` | `data/configs/json/skills/equipment_desert_scorpion.json` | `assets/main/battle/skills/equipment_scorpion_coating.png` |
| 074 | 共用图标 | `equipment_scorpion_fang` | 毒牙一刺 | `mage_generated_force_needle` | `data/configs/json/skills/equipment_desert_scorpion.json` | `assets/main/battle/skills/equipment_scorpion_fang.png` |
| 075 | 共用图标 | `equipment_scorpion_heat_recovery` | 热息回生 | `warrior_combat_recovery_heal` | `data/configs/json/skills/equipment_desert_scorpion.json` | `assets/main/battle/skills/equipment_scorpion_heat_recovery.png` |
| 076 | 共用图标 | `equipment_scorpion_hide` | 伏沙藏刺 | `warrior_shadow_hide_stance` | `data/configs/json/skills/equipment_desert_scorpion.json` | `assets/main/battle/skills/equipment_scorpion_hide.png` |
| 077 | 共用图标 | `equipment_scorpion_prepare` | 蝎王蓄刺 | `warrior_shadow_hide_stance` | `data/configs/json/skills/equipment_desert_scorpion.json` | `assets/main/battle/skills/equipment_scorpion_prepare.png` |
| 078 | 共用图标 | `equipment_scorpion_sand_hide` | 扬沙藏刺 | `warrior_shadow_hide_stance` | `data/configs/json/skills/equipment_desert_scorpion.json` | `assets/main/battle/skills/equipment_scorpion_sand_hide.png` |
| 079 | 共用图标 | `equipment_dream_weaver_invasion` | 梦境入侵 | `mage_sleep_dust` | `data/configs/json/skills/equipment_dream_weaver.json` | `assets/main/battle/skills/equipment_dream_weaver_invasion.png` |
| 080 | 共用图标 | `equipment_dream_weaver_sleep` | 织梦入眠 | `mage_sleep_dust` | `data/configs/json/skills/equipment_dream_weaver.json` | `assets/main/battle/skills/equipment_dream_weaver_sleep.png` |
| 081 | 共用图标 | `equipment_earth_fortress` | 山岳堡垒 | `warrior_calm_shield_focus` | `data/configs/json/skills/equipment_earth_warden.json` | `assets/main/battle/skills/equipment_earth_fortress.png` |
| 082 | 共用图标 | `equipment_earth_grasp` | 大地束缚 | `warrior_calm_shield_focus` | `data/configs/json/skills/equipment_earth_warden.json` | `assets/main/battle/skills/equipment_earth_grasp.png` |
| 083 | 共用图标 | `equipment_earth_healing_flower` | 治疗之花 | `warrior_calm_shield_focus` | `data/configs/json/skills/equipment_earth_warden.json` | `assets/main/battle/skills/equipment_earth_healing_flower.png` |
| 084 | 共用图标 | `equipment_earth_stone_skin` | 磐石岩甲 | `warrior_calm_shield_focus` | `data/configs/json/skills/equipment_earth_warden.json` | `assets/main/battle/skills/equipment_earth_stone_skin.png` |
| 085 | 共用图标 | `equipment_earthquake_seer_fault` | 裂地 | `mage_magic_shield` | `data/configs/json/skills/equipment_earthquake_seer.json` | `assets/main/battle/skills/equipment_earthquake_seer_fault.png` |
| 086 | 共用图标 | `equipment_earthquake_seer_quake` | 地震踏击 | `mage_magic_shield` | `data/configs/json/skills/equipment_earthquake_seer.json` | `assets/main/battle/skills/equipment_earthquake_seer_quake.png` |
| 087 | 共用图标 | `equipment_earthquake_seer_stance` | 先知驻足 | `mage_magic_shield` | `data/configs/json/skills/equipment_earthquake_seer.json` | `assets/main/battle/skills/equipment_earthquake_seer_stance.png` |
| 088 | 共用图标 | `equipment_earthquake_seer_tremor` | 震荡 | `mage_magic_shield` | `data/configs/json/skills/equipment_earthquake_seer.json` | `assets/main/battle/skills/equipment_earthquake_seer_tremor.png` |
| 089 | 共用图标 | `equipment_eternal_apprentice_copy_arcane_missile` | 临摹·奥术飞弹 | `mage_blur` | `data/configs/json/skills/equipment_eternal_apprentice.json` | `assets/main/battle/skills/equipment_eternal_apprentice_copy_arcane_missile.png` |
| 090 | 共用图标 | `equipment_eternal_apprentice_copy_blink` | 临摹·闪现术 | `mage_blur` | `data/configs/json/skills/equipment_eternal_apprentice.json` | `assets/main/battle/skills/equipment_eternal_apprentice_copy_blink.png` |
| 091 | 共用图标 | `equipment_eternal_apprentice_copy_blur` | 临摹·幻身术 | `mage_blur` | `data/configs/json/skills/equipment_eternal_apprentice.json` | `assets/main/battle/skills/equipment_eternal_apprentice_copy_blur.png` |
| 092 | 共用图标 | `equipment_eternal_apprentice_copy_cinder_bolt` | 临摹·余烬飞弹 | `mage_blur` | `data/configs/json/skills/equipment_eternal_apprentice.json` | `assets/main/battle/skills/equipment_eternal_apprentice_copy_cinder_bolt.png` |
| 093 | 共用图标 | `equipment_eternal_apprentice_copy_crystal_pike` | 临摹·晶簇突刺 | `mage_blur` | `data/configs/json/skills/equipment_eternal_apprentice.json` | `assets/main/battle/skills/equipment_eternal_apprentice_copy_crystal_pike.png` |
| 094 | 共用图标 | `equipment_eternal_apprentice_copy_dispel_magic` | 临摹·解除魔法 | `mage_blur` | `data/configs/json/skills/equipment_eternal_apprentice.json` | `assets/main/battle/skills/equipment_eternal_apprentice_copy_dispel_magic.png` |
| 095 | 共用图标 | `equipment_eternal_apprentice_experiment_ac` | 稳定实验·防护 | `mage_blur` | `data/configs/json/skills/equipment_eternal_apprentice.json` | `assets/main/battle/skills/equipment_eternal_apprentice_experiment_ac.png` |
| 096 | 共用图标 | `equipment_eternal_apprentice_experiment_heal` | 稳定实验·恢复 | `mage_blur` | `data/configs/json/skills/equipment_eternal_apprentice.json` | `assets/main/battle/skills/equipment_eternal_apprentice_experiment_heal.png` |
| 097 | 共用图标 | `equipment_eternal_apprentice_experiment_move` | 稳定实验·疾行 | `mage_blur` | `data/configs/json/skills/equipment_eternal_apprentice.json` | `assets/main/battle/skills/equipment_eternal_apprentice_experiment_move.png` |
| 098 | 共用图标 | `equipment_eternal_apprentice_inspiration` | 智慧闪光 | `mage_blur` | `data/configs/json/skills/equipment_eternal_apprentice.json` | `assets/main/battle/skills/equipment_eternal_apprentice_inspiration.png` |
| 099 | 共用图标 | `equipment_eternal_apprentice_read_mp` | 重读旧页 | `mage_blur` | `data/configs/json/skills/equipment_eternal_apprentice.json` | `assets/main/battle/skills/equipment_eternal_apprentice_read_mp.png` |
| 100 | 共用图标 | `equipment_eternal_apprentice_shared_reading` | 共同研读 | `mage_blur` | `data/configs/json/skills/equipment_eternal_apprentice.json` | `assets/main/battle/skills/equipment_eternal_apprentice_shared_reading.png` |
| 101 | 共用图标 | `equipment_eternal_apprentice_study_blink` | 研习·闪现术 | `mage_blur` | `data/configs/json/skills/equipment_eternal_apprentice.json` | `assets/main/battle/skills/equipment_eternal_apprentice_study_blink.png` |
| 102 | 共用图标 | `equipment_eternal_apprentice_study_blur` | 研习·幻身术 | `mage_blur` | `data/configs/json/skills/equipment_eternal_apprentice.json` | `assets/main/battle/skills/equipment_eternal_apprentice_study_blur.png` |
| 103 | 共用图标 | `equipment_eternal_apprentice_study_dispel_magic` | 研习·解除魔法 | `mage_blur` | `data/configs/json/skills/equipment_eternal_apprentice.json` | `assets/main/battle/skills/equipment_eternal_apprentice_study_dispel_magic.png` |
| 104 | 共用图标 | `equipment_flame_mage_ash_bottle` | 灰烬之瓶 | `mage_fireball` | `data/configs/json/skills/equipment_flame_mage.json` | `assets/main/battle/skills/equipment_flame_mage_ash_bottle.png` |
| 105 | 共用图标 | `equipment_flame_mage_origin_burst` | 原点复生爆发 | `mage_fireball` | `data/configs/json/skills/equipment_flame_mage.json` | `assets/main/battle/skills/equipment_flame_mage_origin_burst.png` |
| 106 | 共用图标 | `equipment_flame_mage_ring_2_ready` | 回焰准备 | `mage_fireball` | `data/configs/json/skills/equipment_flame_mage.json` | `assets/main/battle/skills/equipment_flame_mage_ring_2_ready.png` |
| 107 | 共用图标 | `equipment_frost_warden_shelter` | 冰封庇护 | `mage_absolute_zero` | `data/configs/json/skills/equipment_frost_warden.json` | `assets/main/battle/skills/equipment_frost_warden_shelter.png` |
| 108 | 共用图标 | `gear_set_frost_warden_dragon_breath` | 霜龙吐息 | `mage_absolute_zero` | `data/configs/json/skills/equipment_frost_warden.json` | `assets/main/battle/skills/gear_set_frost_warden_dragon_breath.png` |
| 109 | 共用图标 | `gear_set_frost_warden_dragon_form` | 霜龙披覆 | `mage_absolute_zero` | `data/configs/json/skills/equipment_frost_warden.json` | `assets/main/battle/skills/gear_set_frost_warden_dragon_form.png` |
| 110 | 共用图标 | `equipment_golden_butterfly_bewilder` | 迷蝶幻觉 | `mage_fear_whisper` | `data/configs/json/skills/equipment_golden_butterfly.json` | `assets/main/battle/skills/equipment_golden_butterfly_bewilder.png` |
| 111 | 共用图标 | `equipment_golden_butterfly_phantasmal_cage` | 万花牢笼 | `mage_mirror_image` | `data/configs/json/skills/equipment_golden_butterfly.json` | `assets/main/battle/skills/equipment_golden_butterfly_phantasmal_cage.png` |
| 112 | 共用图标 | `equipment_highland_eagle_ascent` | 振翼登高 | `warrior_jump_slash` | `data/configs/json/skills/equipment_highland_eagle.json` | `assets/main/battle/skills/equipment_highland_eagle_ascent.png` |
| 113 | 共用图标 | `equipment_highland_eagle_steady` | 稳弦待发 | `warrior_shadow_hide_stance` | `data/configs/json/skills/equipment_highland_eagle.json` | `assets/main/battle/skills/equipment_highland_eagle_steady.png` |
| 114 | 共用图标 | `equipment_highland_eagle_wind_blade` | 鹰啸风刃 | `mage_memory_spike` | `data/configs/json/skills/equipment_highland_eagle.json` | `assets/main/battle/skills/equipment_highland_eagle_wind_blade.png` |
| 115 | 共用图标 | `gear_set_highland_eagle_mark` | 鹰眼锁敌 | `warrior_shadow_hide_stance` | `data/configs/json/skills/equipment_highland_eagle.json` | `assets/main/battle/skills/gear_set_highland_eagle_mark.png` |
| 116 | 共用图标 | `equipment_iron_bulwark_cover` | 斗篷·掩护 | `warrior_crisis_shield_protect` | `data/configs/json/skills/equipment_iron_bulwark.json` | `assets/main/battle/skills/equipment_iron_bulwark_cover.png` |
| 117 | 共用图标 | `equipment_iron_bulwark_fortress_form` | 移动要塞 | `warrior_unbreakable_fortress` | `data/configs/json/skills/equipment_iron_bulwark.json` | `assets/main/battle/skills/equipment_iron_bulwark_fortress_form.png` |
| 118 | 共用图标 | `equipment_iron_bulwark_hold_ground` | 坚守阵地 | `warrior_calm_shield_focus` | `data/configs/json/skills/equipment_iron_bulwark.json` | `assets/main/battle/skills/equipment_iron_bulwark_hold_ground.png` |
| 119 | 共用图标 | `equipment_iron_bulwark_raise_guard` | 举铠格挡 | `warrior_calm_shield_focus` | `data/configs/json/skills/equipment_iron_bulwark.json` | `assets/main/battle/skills/equipment_iron_bulwark_raise_guard.png` |
| 120 | 共用图标 | `equipment_iron_bulwark_rally` | 军旗·鼓舞 | `warrior_war_banner` | `data/configs/json/skills/equipment_iron_bulwark.json` | `assets/main/battle/skills/equipment_iron_bulwark_rally.png` |
| 121 | 共用图标 | `equipment_iron_bulwark_sacrifice` | 牺牲 | `warrior_shelter_light` | `data/configs/json/skills/equipment_iron_bulwark.json` | `assets/main/battle/skills/equipment_iron_bulwark_sacrifice.png` |
| 122 | 共用图标 | `equipment_iron_bulwark_shield_wall` | 坚守·盾墙号召 | `warrior_shield_wall_aoe` | `data/configs/json/skills/equipment_iron_bulwark.json` | `assets/main/battle/skills/equipment_iron_bulwark_shield_wall.png` |
| 123 | 共用图标 | `equipment_panther_chain_hunt` | 猎豹连猎 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_jungle_panther.json` | `assets/main/battle/skills/equipment_panther_chain_hunt.png` |
| 124 | 共用图标 | `equipment_panther_claw` | 豹爪击 | `basic_attack` | `data/configs/json/skills/equipment_jungle_panther.json` | `assets/main/battle/skills/equipment_panther_claw.png` |
| 125 | 共用图标 | `equipment_panther_followup` | 猎豹追击 | `basic_attack` | `data/configs/json/skills/equipment_jungle_panther.json` | `assets/main/battle/skills/equipment_panther_followup.png` |
| 126 | 共用图标 | `equipment_panther_roar` | 豹吼 | `mage_banshee_wail` | `data/configs/json/skills/equipment_jungle_panther.json` | `assets/main/battle/skills/equipment_panther_roar.png` |
| 127 | 共用图标 | `equipment_panther_sidestep` | 掠影回身 | `basic_attack` | `data/configs/json/skills/equipment_jungle_panther.json` | `assets/main/battle/skills/equipment_panther_sidestep.png` |
| 128 | 共用图标 | `equipment_panther_summon` | 召唤豹灵 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_jungle_panther.json` | `assets/main/battle/skills/equipment_panther_summon.png` |
| 129 | 共用图标 | `equipment_panther_tail` | 豹尾击 | `basic_attack` | `data/configs/json/skills/equipment_jungle_panther.json` | `assets/main/battle/skills/equipment_panther_tail.png` |
| 130 | 共用图标 | `equipment_lightbringer_burst` | 圣光爆发 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_lightbringer.json` | `assets/main/battle/skills/equipment_lightbringer_burst.png` |
| 131 | 共用图标 | `equipment_lightbringer_burst_exalted` | 圣光爆发·不灭 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_lightbringer.json` | `assets/main/battle/skills/equipment_lightbringer_burst_exalted.png` |
| 132 | 共用图标 | `equipment_lightbringer_candle_heal` | 续燃 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_lightbringer.json` | `assets/main/battle/skills/equipment_lightbringer_candle_heal.png` |
| 133 | 共用图标 | `equipment_lightbringer_cleanse` | 护持之光 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_lightbringer.json` | `assets/main/battle/skills/equipment_lightbringer_cleanse.png` |
| 134 | 共用图标 | `equipment_lightbringer_domain` | 不灭灯域 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_lightbringer.json` | `assets/main/battle/skills/equipment_lightbringer_domain.png` |
| 135 | 共用图标 | `equipment_lightbringer_mass_heal` | 圣光治愈 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_lightbringer.json` | `assets/main/battle/skills/equipment_lightbringer_mass_heal.png` |
| 136 | 共用图标 | `equipment_lightbringer_purification` | 净化之光 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_lightbringer.json` | `assets/main/battle/skills/equipment_lightbringer_purification.png` |
| 137 | 共用图标 | `equipment_lightbringer_rescue` | 持灯救护 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_lightbringer.json` | `assets/main/battle/skills/equipment_lightbringer_rescue.png` |
| 138 | 共用图标 | `equipment_lightbringer_touch` | 圣光触摸 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_lightbringer.json` | `assets/main/battle/skills/equipment_lightbringer_touch.png` |
| 139 | 共用图标 | `equipment_nature_warden_bind` | 根须缠绕 | `mage_banshee_wail` | `data/configs/json/skills/equipment_nature_warden.json` | `assets/main/battle/skills/equipment_nature_warden_bind.png` |
| 140 | 共用图标 | `equipment_nature_warden_bloom` | 生命绽放 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_nature_warden.json` | `assets/main/battle/skills/equipment_nature_warden_bloom.png` |
| 141 | 共用图标 | `equipment_nature_warden_touch` | 药草萌生 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_nature_warden.json` | `assets/main/battle/skills/equipment_nature_warden_touch.png` |
| 142 | 共用图标 | `equipment_natures_whisper_bind` | 精灵缠绕 | `mage_banshee_wail` | `data/configs/json/skills/equipment_natures_whisper.json` | `assets/main/battle/skills/equipment_natures_whisper_bind.png` |
| 143 | 共用图标 | `equipment_natures_whisper_bloom` | 精灵绽放 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_natures_whisper.json` | `assets/main/battle/skills/equipment_natures_whisper_bloom.png` |
| 144 | 共用图标 | `equipment_natures_whisper_heal` | 精灵治愈 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_natures_whisper.json` | `assets/main/battle/skills/equipment_natures_whisper_heal.png` |
| 145 | 共用图标 | `equipment_natures_whisper_rite_10` | 万物回响 | `mage_grand_conjuration` | `data/configs/json/skills/equipment_natures_whisper.json` | `assets/main/battle/skills/equipment_natures_whisper_rite_10.png` |
| 146 | 共用图标 | `equipment_natures_whisper_rite_8` | 翠绿仪式 | `mage_grand_conjuration` | `data/configs/json/skills/equipment_natures_whisper.json` | `assets/main/battle/skills/equipment_natures_whisper_rite_8.png` |
| 147 | 共用图标 | `equipment_natures_whisper_spirit_attack` | 根卫拍击 | `basic_attack` | `data/configs/json/skills/equipment_natures_whisper.json` | `assets/main/battle/skills/equipment_natures_whisper_spirit_attack.png` |
| 148 | 共用图标 | `equipment_natures_whisper_storm` | 精灵风暴 | `mage_banshee_wail` | `data/configs/json/skills/equipment_natures_whisper.json` | `assets/main/battle/skills/equipment_natures_whisper_storm.png` |
| 149 | 共用图标 | `equipment_natures_whisper_touch` | 药草萌生 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_natures_whisper.json` | `assets/main/battle/skills/equipment_natures_whisper_touch.png` |
| 150 | 共用图标 | `equipment_night_bard_chime` | 震弦 | `mage_magic_shield` | `data/configs/json/skills/equipment_night_bard.json` | `assets/main/battle/skills/equipment_night_bard_chime.png` |
| 151 | 共用图标 | `equipment_night_bard_chorus` | 夜幕合奏 | `mage_magic_shield` | `data/configs/json/skills/equipment_night_bard.json` | `assets/main/battle/skills/equipment_night_bard_chorus.png` |
| 152 | 共用图标 | `equipment_night_bard_finale` | 终曲鼓舞 | `mage_magic_shield` | `data/configs/json/skills/equipment_night_bard.json` | `assets/main/battle/skills/equipment_night_bard_finale.png` |
| 153 | 共用图标 | `equipment_night_bard_lament` | 挽歌 | `mage_magic_shield` | `data/configs/json/skills/equipment_night_bard.json` | `assets/main/battle/skills/equipment_night_bard_lament.png` |
| 154 | 共用图标 | `equipment_northwind_departure` | 出发信号 | `mage_magic_shield` | `data/configs/json/skills/equipment_northwind_traveler.json` | `assets/main/battle/skills/equipment_northwind_departure.png` |
| 155 | 共用图标 | `equipment_northwind_ice_guard` | 冰晶庇护 | `mage_magic_shield` | `data/configs/json/skills/equipment_northwind_traveler.json` | `assets/main/battle/skills/equipment_northwind_ice_guard.png` |
| 156 | 共用图标 | `equipment_northwind_tailwind` | 顺风而行 | `mage_blink` | `data/configs/json/skills/equipment_northwind_traveler.json` | `assets/main/battle/skills/equipment_northwind_tailwind.png` |
| 157 | 共用图标 | `equipment_northwind_wind_blade` | 风刃 | `mage_magic_shield` | `data/configs/json/skills/equipment_northwind_traveler.json` | `assets/main/battle/skills/equipment_northwind_wind_blade.png` |
| 158 | 共用图标 | `equipment_northwind_wolf_escort` | 冰狼引路 | `mage_magic_shield` | `data/configs/json/skills/equipment_northwind_traveler.json` | `assets/main/battle/skills/equipment_northwind_wolf_escort.png` |
| 159 | 共用图标 | `gear_set_northwind_break_free` | 行者脱缚 | `mage_magic_shield` | `data/configs/json/skills/equipment_northwind_traveler.json` | `assets/main/battle/skills/gear_set_northwind_break_free.png` |
| 160 | 共用图标 | `gear_set_northwind_following_step` | 余风续步 | `mage_blink` | `data/configs/json/skills/equipment_northwind_traveler.json` | `assets/main/battle/skills/gear_set_northwind_following_step.png` |
| 161 | 共用图标 | `gear_set_northwind_freedom` | 自由之风 | `mage_blink` | `data/configs/json/skills/equipment_northwind_traveler.json` | `assets/main/battle/skills/gear_set_northwind_freedom.png` |
| 162 | 共用图标 | `gear_set_northwind_step` | 北风闪步 | `mage_blink` | `data/configs/json/skills/equipment_northwind_traveler.json` | `assets/main/battle/skills/gear_set_northwind_step.png` |
| 163 | 共用图标 | `equipment_pirate_black_flag` | 黑帆升旗 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_pirate_captain.json` | `assets/main/battle/skills/equipment_pirate_black_flag.png` |
| 164 | 共用图标 | `equipment_pirate_boarding_command` | 接舷号令 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_pirate_captain.json` | `assets/main/battle/skills/equipment_pirate_boarding_command.png` |
| 165 | 共用图标 | `equipment_pirate_flask` | 烈酒壮胆 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_pirate_captain.json` | `assets/main/battle/skills/equipment_pirate_flask.png` |
| 166 | 共用图标 | `equipment_pirate_hook` | 接舷钩索 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_pirate_captain.json` | `assets/main/battle/skills/equipment_pirate_hook.png` |
| 167 | 共用图标 | `equipment_plague_anatomy` | 精确解剖 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_plague_doctor.json` | `assets/main/battle/skills/equipment_plague_anatomy.png` |
| 168 | 共用图标 | `equipment_plague_culture` | 培养感染 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_plague_doctor.json` | `assets/main/battle/skills/equipment_plague_culture.png` |
| 169 | 共用图标 | `equipment_plague_disinfect` | 消毒雾 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_plague_doctor.json` | `assets/main/battle/skills/equipment_plague_disinfect.png` |
| 170 | 共用图标 | `equipment_plague_infection_10` | 瘟疫专精 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_plague_doctor.json` | `assets/main/battle/skills/equipment_plague_infection_10.png` |
| 171 | 共用图标 | `equipment_plague_infection_8` | 定向感染 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_plague_doctor.json` | `assets/main/battle/skills/equipment_plague_infection_8.png` |
| 172 | 共用图标 | `equipment_plague_medical_touch` | 医者之触 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_plague_doctor.json` | `assets/main/battle/skills/equipment_plague_medical_touch.png` |
| 173 | 共用图标 | `equipment_plague_potion_heal` | 药剂·治疗 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_plague_doctor.json` | `assets/main/battle/skills/equipment_plague_potion_heal.png` |
| 174 | 共用图标 | `equipment_plague_potion_sleep` | 药剂·麻醉 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_plague_doctor.json` | `assets/main/battle/skills/equipment_plague_potion_sleep.png` |
| 175 | 共用图标 | `equipment_plague_soothe` | 安抚 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_plague_doctor.json` | `assets/main/battle/skills/equipment_plague_soothe.png` |
| 176 | 共用图标 | `equipment_plague_stitch` | 缝合 | `warrior_holy_oath_strike` | `data/configs/json/skills/equipment_plague_doctor.json` | `assets/main/battle/skills/equipment_plague_stitch.png` |
| 177 | 共用图标 | `equipment_red_fox_step` | 狐影步 | `weapon_axe_lunareclipse_eclipse_shadowstep` | `data/configs/json/skills/equipment_red_fox.json` | `assets/main/battle/skills/equipment_red_fox_step.png` |
| 178 | 共用图标 | `equipment_red_fox_veil` | 狐隐 | `mage_blur` | `data/configs/json/skills/equipment_red_fox.json` | `assets/main/battle/skills/equipment_red_fox_veil.png` |
| 179 | 共用图标 | `equipment_rune_smith_quake` | 符文震爆 | `mage_magic_shield` | `data/configs/json/skills/equipment_rune_smith.json` | `assets/main/battle/skills/equipment_rune_smith_quake.png` |
| 180 | 共用图标 | `equipment_rune_smith_stance` | 符文铭刻 | `mage_magic_shield` | `data/configs/json/skills/equipment_rune_smith.json` | `assets/main/battle/skills/equipment_rune_smith_stance.png` |
| 181 | 共用图标 | `equipment_rusted_gear_emergency_plating` | 应急装甲 | `warrior_crisis_shield_protect` | `data/configs/json/skills/equipment_rusted_gear.json` | `assets/main/battle/skills/equipment_rusted_gear_emergency_plating.png` |
| 182 | 共用图标 | `equipment_rusted_gear_life_support` | 应急维生 | `warrior_combat_recovery_heal` | `data/configs/json/skills/equipment_rusted_gear.json` | `assets/main/battle/skills/equipment_rusted_gear_life_support.png` |
| 183 | 共用图标 | `equipment_rusted_gear_overdrive` | 不息机心 | `mage_overcharge` | `data/configs/json/skills/equipment_rusted_gear.json` | `assets/main/battle/skills/equipment_rusted_gear_overdrive.png` |
| 184 | 共用图标 | `equipment_rusted_gear_pressure_guard` | 压力护板 | `warrior_crisis_shield_protect` | `data/configs/json/skills/equipment_rusted_gear.json` | `assets/main/battle/skills/equipment_rusted_gear_pressure_guard.png` |
| 185 | 共用图标 | `equipment_rusted_gear_pressure_vent` | 破城排汽 | `dragon_breath_fire_cone` | `data/configs/json/skills/equipment_rusted_gear.json` | `assets/main/battle/skills/equipment_rusted_gear_pressure_vent.png` |
| 186 | 共用图标 | `equipment_rusted_gear_prime` | 手动装填 | `equipment_phoenix_rebirth_flame_charge` | `data/configs/json/skills/equipment_rusted_gear.json` | `assets/main/battle/skills/equipment_rusted_gear_prime.png` |
| 187 | 共用图标 | `equipment_rusted_gear_raven_strike` | 乌鸦啄击 | `warrior_shadow_dagger_throw` | `data/configs/json/skills/equipment_rusted_gear.json` | `assets/main/battle/skills/equipment_rusted_gear_raven_strike.png` |
| 188 | 共用图标 | `equipment_rusted_gear_steam_boost` | 蒸汽推进 | `warrior_charge_horn` | `data/configs/json/skills/equipment_rusted_gear.json` | `assets/main/battle/skills/equipment_rusted_gear_steam_boost.png` |
| 189 | 共用图标 | `equipment_shadow_garrote` | 钢丝 | `warrior_shadow_chain` | `data/configs/json/skills/equipment_shadow_assassin.json` | `assets/main/battle/skills/equipment_shadow_garrote.png` |
| 190 | 共用图标 | `equipment_shadow_hide` | 藏锋 | `warrior_shadow_hide_stance` | `data/configs/json/skills/equipment_shadow_assassin.json` | `assets/main/battle/skills/equipment_shadow_hide.png` |
| 191 | 共用图标 | `equipment_shadow_poison_needle` | 毒针 | `mage_generated_force_needle` | `data/configs/json/skills/equipment_shadow_assassin.json` | `assets/main/battle/skills/equipment_shadow_poison_needle.png` |
| 192 | 共用图标 | `equipment_shadow_presence_veil` | 存在稀释 | `mage_blur` | `data/configs/json/skills/equipment_shadow_assassin.json` | `assets/main/battle/skills/equipment_shadow_presence_veil.png` |
| 193 | 共用图标 | `equipment_shadow_silence_field` | 寂静领域 | `mage_silence_orb` | `data/configs/json/skills/equipment_shadow_assassin.json` | `assets/main/battle/skills/equipment_shadow_silence_field.png` |
| 194 | 共用图标 | `equipment_shadow_silent_step` | 寂静行凶 | `warrior_shadow_rope_step` | `data/configs/json/skills/equipment_shadow_assassin.json` | `assets/main/battle/skills/equipment_shadow_silent_step.png` |
| 195 | 共用图标 | `equipment_shadow_smoke_bomb` | 烟雾弹 | `mage_grave_mist` | `data/configs/json/skills/equipment_shadow_assassin.json` | `assets/main/battle/skills/equipment_shadow_smoke_bomb.png` |
| 196 | 共用图标 | `gear_set_shadow_assassin_form` | 第二十七次寂静 | `warrior_hundred_shadow_final_dance` | `data/configs/json/skills/equipment_shadow_assassin.json` | `assets/main/battle/skills/gear_set_shadow_assassin_form.png` |
| 197 | 共用图标 | `gear_set_shadow_step` | 掠影步 | `weapon_axe_lunareclipse_eclipse_shadowstep` | `data/configs/json/skills/equipment_shadow_assassin.json` | `assets/main/battle/skills/gear_set_shadow_step.png` |
| 198 | 共用图标 | `gear_set_shadow_veil` | 收刀入影 | `mage_blur` | `data/configs/json/skills/equipment_shadow_assassin.json` | `assets/main/battle/skills/gear_set_shadow_veil.png` |
| 199 | 共用图标 | `equipment_silvermoon_moon_flash` | 月光致盲 | `mage_continual_light` | `data/configs/json/skills/equipment_silvermoon_ranger.json` | `assets/main/battle/skills/equipment_silvermoon_moon_flash.png` |
| 200 | 共用图标 | `equipment_silvermoon_moonlight` | 唤月之光 | `mage_continual_light` | `data/configs/json/skills/equipment_silvermoon_ranger.json` | `assets/main/battle/skills/equipment_silvermoon_moonlight.png` |
| 201 | 共用图标 | `equipment_solar_paladin_guard` | 日冕庇护 | `mage_magic_shield` | `data/configs/json/skills/equipment_solar_paladin.json` | `assets/main/battle/skills/equipment_solar_paladin_guard.png` |
| 202 | 共用图标 | `equipment_solar_paladin_ray` | 日轮裁决 | `mage_magic_shield` | `data/configs/json/skills/equipment_solar_paladin.json` | `assets/main/battle/skills/equipment_solar_paladin_ray.png` |
| 203 | 共用图标 | `equipment_soul_reaper_release` | 灵魂释放 | `mage_life_drain` | `data/configs/json/skills/equipment_soul_reaper.json` | `assets/main/battle/skills/equipment_soul_reaper_release.png` |
| 204 | 共用图标 | `equipment_star_gazer_cataclysm` | 陨星坠落 | `mage_banshee_wail` | `data/configs/json/skills/equipment_star_gazer.json` | `assets/main/battle/skills/equipment_star_gazer_cataclysm.png` |
| 205 | 共用图标 | `equipment_star_weaver_11_galaxy_gravity` | 银河引力 | `mage_voltage_hook` | `data/configs/json/skills/equipment_star_weaver_11.json` | `assets/main/battle/skills/equipment_star_weaver_11_galaxy_gravity.png` |
| 206 | 共用图标 | `equipment_star_weaver_11_meteor_fall` | 流星坠 | `mage_sunflare_bomb` | `data/configs/json/skills/equipment_star_weaver_11.json` | `assets/main/battle/skills/equipment_star_weaver_11_meteor_fall.png` |
| 207 | 共用图标 | `equipment_star_weaver_11_northern_light` | 北极星光 | `priest_aid` | `data/configs/json/skills/equipment_star_weaver_11.json` | `assets/main/battle/skills/equipment_star_weaver_11_northern_light.png` |
| 208 | 共用图标 | `equipment_star_weaver_11_star_step` | 星辰步 | `mage_blink` | `data/configs/json/skills/equipment_star_weaver_11.json` | `assets/main/battle/skills/equipment_star_weaver_11_star_step.png` |
| 209 | 共用图标 | `equipment_star_weaver_11_starlight_shelter` | 星光庇护 | `priest_aid` | `data/configs/json/skills/equipment_star_weaver_11.json` | `assets/main/battle/skills/equipment_star_weaver_11_starlight_shelter.png` |
| 210 | 共用图标 | `equipment_storm_walker_call_lightning` | 引雷 | `mage_chain_lightning` | `data/configs/json/skills/equipment_storm_walker.json` | `assets/main/battle/skills/equipment_storm_walker_call_lightning.png` |
| 211 | 共用图标 | `equipment_storm_walker_storm_bottle` | 释放风暴 | `mage_chain_lightning` | `data/configs/json/skills/equipment_storm_walker.json` | `assets/main/battle/skills/equipment_storm_walker_storm_bottle.png` |
| 212 | 共用图标 | `equipment_storm_walker_tailwind` | 顺风 | `mage_chain_lightning` | `data/configs/json/skills/equipment_storm_walker.json` | `assets/main/battle/skills/equipment_storm_walker_tailwind.png` |
| 213 | 共用图标 | `gear_set_storm_walker_avatar` | 风暴化身 | `mage_chain_lightning` | `data/configs/json/skills/equipment_storm_walker.json` | `assets/main/battle/skills/gear_set_storm_walker_avatar.png` |
| 214 | 共用图标 | `equipment_thunder_god_cataclysm` | 雷神之怒 | `mage_storm_call` | `data/configs/json/skills/equipment_thunder_god.json` | `assets/main/battle/skills/equipment_thunder_god_cataclysm.png` |
| 215 | 共用图标 | `equipment_thunder_god_pulse` | 召唤雷电 | `mage_thunder_lance` | `data/configs/json/skills/equipment_thunder_god.json` | `assets/main/battle/skills/equipment_thunder_god_pulse.png` |
| 216 | 共用图标 | `equipment_void_walker_absorb_spell` | 吞法封印 | `mage_magic_shield` | `data/configs/json/skills/equipment_void_walker.json` | `assets/main/battle/skills/equipment_void_walker_absorb_spell.png` |
| 217 | 共用图标 | `equipment_void_walker_distortion_touch` | 扭曲之触 | `mage_voltage_hook` | `data/configs/json/skills/equipment_void_walker.json` | `assets/main/battle/skills/equipment_void_walker_distortion_touch.png` |
| 218 | 共用图标 | `equipment_void_walker_end_void_incarnation` | 结束虚空化身 | `mage_grave_mist` | `data/configs/json/skills/equipment_void_walker.json` | `assets/main/battle/skills/equipment_void_walker_end_void_incarnation.png` |
| 219 | 共用图标 | `equipment_void_walker_release_force` | 虚空释能 | `mage_arcane_missile` | `data/configs/json/skills/equipment_void_walker.json` | `assets/main/battle/skills/equipment_void_walker_release_force.png` |
| 220 | 共用图标 | `equipment_void_walker_toggle_evasion` | 自动闪步 | `mage_blink` | `data/configs/json/skills/equipment_void_walker.json` | `assets/main/battle/skills/equipment_void_walker_toggle_evasion.png` |
| 221 | 共用图标 | `equipment_void_walker_void_black_hole` | 虚空黑洞 | `mage_gravity_sink` | `data/configs/json/skills/equipment_void_walker.json` | `assets/main/battle/skills/equipment_void_walker_void_black_hole.png` |
| 222 | 共用图标 | `equipment_void_walker_void_devour` | 虚空吞噬 | `mage_life_drain` | `data/configs/json/skills/equipment_void_walker.json` | `assets/main/battle/skills/equipment_void_walker_void_devour.png` |
| 223 | 共用图标 | `equipment_void_walker_void_gaze` | 虚空凝视 | `mage_banshee_wail` | `data/configs/json/skills/equipment_void_walker.json` | `assets/main/battle/skills/equipment_void_walker_void_gaze.png` |
| 224 | 共用图标 | `equipment_void_walker_void_incarnation` | 虚空化身 | `mage_grave_mist` | `data/configs/json/skills/equipment_void_walker.json` | `assets/main/battle/skills/equipment_void_walker_void_incarnation.png` |
| 225 | 共用图标 | `equipment_void_walker_void_step` | 虚空步 | `mage_blink` | `data/configs/json/skills/equipment_void_walker.json` | `assets/main/battle/skills/equipment_void_walker_void_step.png` |
| 226 | 共用图标 | `equipment_void_walker_void_touch` | 虚无之触 | `mage_generated_force_needle` | `data/configs/json/skills/equipment_void_walker.json` | `assets/main/battle/skills/equipment_void_walker_void_touch.png` |
| 227 | 共用图标 | `equipment_void_walker_void_veil` | 无形帷幕 | `mage_blur` | `data/configs/json/skills/equipment_void_walker.json` | `assets/main/battle/skills/equipment_void_walker_void_veil.png` |
| 228 | 共用图标 | `equipment_void_warden_fault` | 虚空斥力 | `mage_magic_shield` | `data/configs/json/skills/equipment_void_warden.json` | `assets/main/battle/skills/equipment_void_warden_fault.png` |
| 229 | 共用图标 | `gear_set_void_warden_step` | 虚空折跃 | `mage_blink` | `data/configs/json/skills/equipment_void_warden.json` | `assets/main/battle/skills/gear_set_void_warden_step.png` |
| 230 | 共用图标 | `equipment_wave_walker_blade` | 水刃 | `mage_magic_shield` | `data/configs/json/skills/equipment_wave_walker.json` | `assets/main/battle/skills/equipment_wave_walker_blade.png` |
| 231 | 共用图标 | `equipment_wave_walker_recede` | 回潮 | `mage_magic_shield` | `data/configs/json/skills/equipment_wave_walker.json` | `assets/main/battle/skills/equipment_wave_walker_recede.png` |
| 232 | 共用图标 | `equipment_wave_walker_surge` | 翻浪 | `mage_magic_shield` | `data/configs/json/skills/equipment_wave_walker.json` | `assets/main/battle/skills/equipment_wave_walker_surge.png` |
| 233 | 共用图标 | `equipment_wave_walker_tidal_wave` | 海潮冲击 | `mage_magic_shield` | `data/configs/json/skills/equipment_wave_walker.json` | `assets/main/battle/skills/equipment_wave_walker_tidal_wave.png` |
| 234 | 共用图标 | `equipment_white_raven_flock` | 群鸦护送 | `mage_magic_shield` | `data/configs/json/skills/equipment_white_raven.json` | `assets/main/battle/skills/equipment_white_raven_flock.png` |
| 235 | 共用图标 | `equipment_white_raven_safe_passage` | 安全传信 | `mage_magic_shield` | `data/configs/json/skills/equipment_white_raven.json` | `assets/main/battle/skills/equipment_white_raven_safe_passage.png` |
| 236 | 共用图标 | `equipment_white_raven_sight` | 识隐 | `mage_magic_shield` | `data/configs/json/skills/equipment_white_raven.json` | `assets/main/battle/skills/equipment_white_raven_sight.png` |
| 237 | 共用图标 | `equipment_white_raven_step` | 鸦步 | `mage_blink` | `data/configs/json/skills/equipment_white_raven.json` | `assets/main/battle/skills/equipment_white_raven_step.png` |
| 238 | 共用图标 | `equipment_wind_whisperer_blade` | 风刃 | `mage_magic_shield` | `data/configs/json/skills/equipment_wind_whisperer.json` | `assets/main/battle/skills/equipment_wind_whisperer_blade.png` |
| 239 | 共用图标 | `equipment_wind_whisperer_gale` | 贯空风刃 | `mage_magic_shield` | `data/configs/json/skills/equipment_wind_whisperer.json` | `assets/main/battle/skills/equipment_wind_whisperer_gale.png` |
| 240 | 共用图标 | `equipment_wind_whisperer_gust` | 驱风 | `mage_magic_shield` | `data/configs/json/skills/equipment_wind_whisperer.json` | `assets/main/battle/skills/equipment_wind_whisperer_gust.png` |
| 241 | 共用图标 | `equipment_wind_whisperer_tailwind` | 顺风领域 | `mage_magic_shield` | `data/configs/json/skills/equipment_wind_whisperer.json` | `assets/main/battle/skills/equipment_wind_whisperer_tailwind.png` |
| 242 | 共用图标 | `warrior_battle_recovery_v2` | 战斗回复 | `warrior_battle_recovery` | `data/configs/json/skills/warrior_01.json` | `assets/main/battle/skills/warrior_battle_recovery_v2.png` |
| 243 | 共用图标 | `warrior_war_cry_v2` | 战吼 | `warrior_war_cry` | `data/configs/json/skills/warrior_15.json` | `assets/main/battle/skills/warrior_war_cry_v2.png` |

---

## 四、逐条完整提示词（直接复制提交给 Gemini 网页端）

### Part A：完全无图标技能（001–015，共 15 项）

#### 001. `equipment_scorpion_antidote` — 拔毒
- **状态**：无图标（`icon_id` 为空）
- **来源**：`data/configs/json/skills/equipment_desert_scorpion.json`（1 AP，为自身或相邻友方恢复2D8生命并移除一个可移除的中毒来源；每日一次。）
- **保存路径**：`assets/main/battle/skills/equipment_scorpion_antidote.png`
- **自检要点**：银灰/沙铜蝎尾针与金白净化光芒抽出并驱散暗绿毒滴，明确传达“拔毒/治疗”而非攻击。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A faceted silver-gray and sandy-bronze curved scorpion stinger being purified by a bright warm golden-white healing cross-spark and upward cleansing swirl, pulling dark muted-green venom droplets out and dissolving them into clean golden healing light. Clear antidote and toxin-extraction metaphor.
```

#### 002. `equipment_green_viper_domain` — 蛇毒之域
- **状态**：无图标（`icon_id` 为空）
- **来源**：`data/configs/json/skills/equipment_green_viper.json`（2 AP每日一次，随身2格毒域120 TU；t0/t60各1D6毒，体质豁免半伤，失败中毒120 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_green_viper_domain.png`
- **自检要点**：俯斜视角的环形绿蛇衔尾毒阵与毒雾波纹，与毒蛇之吻套装的毒蛇领域（立姿蛇王化身）构图明显不同。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A top-down angled circular poison aura emblem formed by an ouroboros-like emerald-accented silver-gray green viper coiled into a closed ring, with angular muted-green toxic mist waves and tiny venom bubbles radiating inward and outward inside the ring boundary. Distinct aura-field silhouette.
```

#### 003. `equipment_viper_toxin_paralysis` — 麻痹毒触
- **状态**：无图标（`icon_id` 为空）
- **来源**：`data/configs/json/skills/equipment_vipers_kiss.json`（毒爪手套装备技能。消耗1 AP，以敏捷接触相邻敌人；命中后目标进行成长体质豁免，失败麻痹30 TU。与其他混合毒和解毒共享每日三次。）
- **保存路径**：`assets/main/battle/skills/equipment_viper_toxin_paralysis.png`
- **自检要点**：银灰铁爪手套前探触击，指尖带毒绿与淡黄麻痹神经电弧，与睡眠/致命毒触清晰区分。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A sleek dark-silver armored clawed gauntlet reaching forward in a precise touch gesture, its needle-like metal claws coated in muted green venom crackling with sharp pale-yellow numbing nerve-spark arcs radiating from the fingertips to convey paralysis.
```

#### 004. `equipment_viper_toxin_sleep` — 睡眠毒触
- **状态**：无图标（`icon_id` 为空）
- **来源**：`data/configs/json/skills/equipment_vipers_kiss.json`（毒爪手套装备技能。消耗1 AP，以敏捷接触相邻敌人；命中后目标进行成长体质豁免，失败睡眠120 TU，受到实际生命伤害时醒来。与其他混合毒和解毒共享每日三次。）
- **保存路径**：`assets/main/battle/skills/equipment_viper_toxin_sleep.png`
- **自检要点**：铁爪手套轻垂指尖散出毒绿与柔薰衣草紫催眠雾气+新月纹样，严禁出现字母 Zzz。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A dark-silver clawed gauntlet with graceful downward-curved fingers releasing a drowsy swirl of muted-green and soft lavender-violet soporific mist curling around a small crescent-moon motif above the fingertips, clearly symbolizing sleep-inducing venom touch.
```

#### 005. `equipment_viper_toxin_lethal` — 致命毒触
- **状态**：无图标（`icon_id` 为空）
- **来源**：`data/configs/json/skills/equipment_vipers_kiss.json`（毒爪手套装备技能。消耗1 AP，以敏捷接触相邻敌人；命中造成2D6毒伤。与其他混合毒和解毒共享每日三次。）
- **保存路径**：`assets/main/battle/skills/equipment_viper_toxin_lethal.png`
- **自检要点**：铁爪斜向猛击挥出三道锐利毒爪斩弧与剧毒液滴，攻击感最强。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An aggressive dark-silver clawed gauntlet striking diagonally downward with three razor-sharp slash arcs dripping heavy glowing toxic-green venom drops, with a small stylized fanged skull glint formed in the corrosive splash at the claw tips. Lethal poison strike silhouette.
```

#### 006. `equipment_viper_antidote` — 以毒为药
- **状态**：无图标（`icon_id` 为空）
- **来源**：`data/configs/json/skills/equipment_vipers_kiss.json`（毒爪手套装备技能。消耗1 AP，移除自身或相邻友方的全部可驱散毒素负面状态，并恢复2D6生命。与三种混合毒共享每日三次。）
- **保存路径**：`assets/main/battle/skills/equipment_viper_antidote.png`
- **自检要点**：缠绕小银蛇的银边炼金药瓶，底部暗绿毒液向上转化为清亮薄荷青/暖金灵药与星芒。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A faceted silver-rimmed alchemical teardrop vial coiled by a tiny silver viper; dark toxic-green droplets enter from the bottom while transforming inside the upper half of the vial into bright luminous mint-cyan and warm-gold restorative elixir with a small glowing four-point healing star above the cork. Turning poison into medicine metaphor.
```

#### 007. `equipment_viper_paralysis_cloud` — 麻痹毒雾
- **状态**：无图标（`icon_id` 为空）
- **来源**：`data/configs/json/skills/equipment_vipers_kiss.json`（潜行靴装备技能。消耗2 AP，使自身1格内所有其他存活生物进行成长体质豁免，失败麻痹30 TU；可能误伤友军。每日一次。）
- **保存路径**：`assets/main/battle/skills/equipment_viper_paralysis_cloud.png`
- **自检要点**：银黑甲潜行靴踏地居中偏上，脚下环形扩散浓密毒绿雾云与淡黄麻痹折线电弧。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A sleek dark-silver armored stealth boot stomping down at the center-top of an expanding angular ring of dense muted-green billowing poison vapor clouds, laced with crisp pale-yellow paralyzing static zigzags spreading around the boot's perimeter.
```

#### 008. `equipment_viper_fang_bite` — 毒牙撕咬
- **状态**：无图标（`icon_id` 为空）
- **来源**：`data/configs/json/skills/equipment_vipers_kiss.json`（毒牙项链装备技能。消耗2 AP，以敏捷近战攻击相邻敌人；命中造成2D8穿刺与3D8毒伤。毒伤实际入血且目标仍存活时进行成长体质豁免，失败中毒120 TU并麻痹30 TU。每日一次。）
- **保存路径**：`assets/main/battle/skills/equipment_viper_fang_bite.png`
- **自检要点**：重银项链扣座上垂下巨型双毒牙向下刺咬，滴落亮绿毒液与穿刺碎片，区别于魔蛇撕咬的完整蛇头。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A dramatic pair of giant twin curved silver-ivory viper fangs mounted on a heavy dark-silver ornate necklace clasp snapping downward into a sharp bite impact, dripping vivid toxic-green venom with angular piercing impact shards and tiny numbing yellow sparks at the puncture point.
```

#### 009. `equipment_viper_shedding` — 蜕皮
- **状态**：无图标（`icon_id` 为空）
- **来源**：`data/configs/json/skills/equipment_vipers_kiss.json`（蜕皮之戒装备技能。消耗1 AP，移除自身所有可驱散有害状态，并恢复最大生命值20%的生命；缺血或存在可净化状态时可用。每日一次。）
- **保存路径**：`assets/main/battle/skills/equipment_viper_shedding.png`
- **自检要点**：银色蛇鳞指环内，焕新碧青微光银蛇从下方裂开剥落的暗灰旧蛇蜕中蜕出。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A stylized silver serpent emerging renewed and glowing with clean bright jade-cyan vitality out of a cracked, dull dark-gray shed snakeskin husk peeling away below it, framed neatly around a faceted silver serpent-scale ring band. Clear molting, cleansing, and self-renewal metaphor.
```

#### 010. `equipment_viper_call_snakes` — 唤蛇
- **状态**：无图标（`icon_id` 为空）
- **来源**：`data/configs/json/skills/equipment_vipers_kiss.json`（蛇笛装备技能。消耗2 AP，在自身2格内合法空位召唤2D4条魔法蛇，持续180 TU，每个来源至多8条。与蛇群缠绕共享每日一次。）
- **保存路径**：`assets/main/battle/skills/equipment_viper_call_snakes.png`
- **自检要点**：左下斜置银黑蛇笛吹出翠绿音波弧线，三条银灰翠绿魔法蛇呈扇形向上升起。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An ornate dark-silver enchanted snake-charmer flute angled diagonally at the lower-left, emitting curved glowing emerald-green sound waves from which three sleek faceted silver-and-venom-green magical vipers rise upward in a fan formation. Clear summoning-snakes silhouette.
```

#### 011. `equipment_viper_snake_bind` — 蛇群缠绕
- **状态**：无图标（`icon_id` 为空）
- **来源**：`data/configs/json/skills/equipment_vipers_kiss.json`（蛇笛装备技能。消耗2 AP，使3格内敌人进行成长力量豁免；失败束缚120 TU，并在60与120 TU前各尝试挣脱，失败受到2D6毒伤。与唤蛇共享每日一次。）
- **保存路径**：`assets/main/battle/skills/equipment_viper_snake_bind.png`
- **自检要点**：两条强壮银灰毒蛇交叉紧缠住中央深灰六棱柱剪影，绞紧张力线清晰。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Two muscular faceted silver-gray magical vipers with glowing green eyes and venomous green belly-scales tightly coiling in a criss-cross knot around a central dark-gray hexagonal pillar silhouette, squeezing it with angular constriction lines and small green venom droplets. Unmistakable root-and-bind control metaphor.
```

#### 012. `equipment_viper_command_snakes` — 驭蛇
- **状态**：无图标（`icon_id` 为空）
- **来源**：`data/configs/json/skills/equipment_vipers_kiss.json`（蛇笛装备技能。消耗1 AP，指定6格内佩戴者可见的敌人，使本次召唤的存活蛇优先攻击该目标；不会追加攻击、补充行动点或提供额外感知。）
- **保存路径**：`assets/main/battle/skills/equipment_viper_command_snakes.png`
- **自检要点**：银灰几何准星+四向尖牙箭头中央为绿光竖瞳蛇眼，纤细毒蛇剪影疾射向准星中心。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A sharp stylized vertical slit-pupil glowing green viper eye centered inside a geometric silver-gray targeting reticle with four inward-pointing fang-shaped chevrons and a sleek serpent silhouette darting toward the crosshair center. Clear focus-fire command metaphor.
```

#### 013. `equipment_viper_toxic_domain` — 毒蛇领域
- **状态**：无图标（`icon_id` 为空）
- **来源**：`data/configs/json/skills/equipment_vipers_kiss.json`（消耗2 AP，每战一次展开随身毒域。单件：半径2格、持续120 TU，敌人接触时受到1D6毒伤。8件：持续240 TU，接触及每60 TU造成2D6毒伤，体质豁免成功减半，失败中毒120 TU，域内移动点上限-1。10件：扩大至3格，并进入万毒化身，AC+2、基础近战附毒3D6，免疫阻止的敌方毒伤有50%转为治疗。各档共享一次使用机会。）
- **保存路径**：`assets/main/battle/skills/equipment_viper_toxic_domain.png`
- **自检要点**：地面六边形毒纹法阵中央升起戴冠兜帽银甲蛇王剪影，两侧昂首双毒蛇与鲜明毒绿能量带。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An imposing crowned silver-armored serpent-hooded sovereign silhouette rising at the center of a layered angular hexagonal poison sigil on the ground, flanked by two rearing twin viper heads and swirling vivid toxic-green domain energy ribbons contained cleanly within the emblem boundary. Grand toxic avatar domain metaphor.
```

#### 014. `equipment_viper_snake_bite` — 魔蛇撕咬
- **状态**：无图标（`icon_id` 为空）
- **来源**：`data/configs/json/skills/equipment_vipers_kiss.json`（魔法蛇的近战攻击。命中造成1D6+2穿刺伤害，并追加1D4毒伤。）
- **保存路径**：`assets/main/battle/skills/equipment_viper_snake_bite.png`
- **自检要点**：侧面特写的银鳞魔法毒蛇头张口前扑，翠绿眼眸、分叉信子与滴毒双尖牙配合前咬弧线。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A fierce close-up side-angled profile of a faceted silver-scaled magical viper head lunging forward with jaws wide open, glowing emerald eyes, forked tongue flicking, and two sharp fangs gleaming with bright green venom drops along a crisp forward strike arc.
```

#### 015. `racial_rabbit_leap` — 蹬地跃
- **状态**：无图标（`icon_id` 为空）
- **来源**：`data/configs/json/skills/racial_rabbit_leap.json`（以强健后肢跃向选定的合法空地；跃起后本回合不能继续普通移动。）
- **保存路径**：`assets/main/battle/skills/racial_rabbit_leap.png`
- **自检要点**：兔人后肢蹬离裂石向右上跃起的动势剪影清晰，有银白/淡琥珀风轨，无文字与边框。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A powerful stylized armored hare's muscular hind leg kicking off a cracked angular stone chunk at the bottom-left, launching diagonally upward to the top-right along crisp dynamic silver-white and pale amber wind-arc motion trails, with small faceted rock dust chips flying off the launch point. Clean iconic athletic leap silhouette.
```

---

### Part B：共用/借用图标技能（016–243，共 228 项，按来源文件分组）

#### 分组：`data/configs/json/skills/equipment_abyss_gazer.json`（9 项）

##### 016. `equipment_abyss_gazer_abyssal_domain` — 深渊领域
- **状态**：共用图标（当前借用 `mage_grave_mist`）
- **来源**：`data/configs/json/skills/equipment_abyss_gazer.json`（2 AP，每世界日一次。开启随本人移动的2格领域120 TU；t0与t60各使域内敌人承受1D6心灵伤害，域内敌人攻击-1。）
- **保存路径**：`assets/main/battle/skills/equipment_abyss_gazer_abyssal_domain.png`
- **自检要点**：四枚内指铁刺锚定双层暗铁同心法阵环绕紫晶核心，表现随身领域

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Concentric faceted dark-iron sigil rings anchored by four inward-pointing silver-gray spikes surrounding a hovering deep-violet prism core. Wisps of translucent magenta abyssal haze swirl steadily inside the circular emblem boundary, casting cool metallic highlights across the beveled ring facets.
```

##### 017. `equipment_abyss_gazer_abyssal_gaze` — 深渊凝视
- **状态**：共用图标（当前借用 `mage_banshee_wail`）
- **来源**：`data/configs/json/skills/equipment_abyss_gazer.json`（2 AP，每世界日两次。6格内一名可见敌人进行智力施术的意志豁免（DC额外+2）；失败承受4D10心灵伤害并恐惧120 TU，成功伤害减半且不恐惧。此动作实际施加的恐惧提供同源非致死资格。）
- **保存路径**：`assets/main/battle/skills/equipment_abyss_gazer_abyssal_gaze.png`
- **自检要点**：竖直猫眼竖瞳与双角眉甲向下射出深紫凝视光束，强化重击与恐惧感

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A narrow vertical slit-pupil eldritch eye housed inside heavy layered dark-iron brow plates and twin downward-curving shadow horns. A concentrated deep-violet gaze beam spears straight downward from the blazing slit, edged with sharp magenta rim light and silver metallic facets.
```

##### 018. `equipment_abyss_gazer_abyssal_image` — 深渊映像
- **状态**：共用图标（当前借用 `mage_mirror_image`）
- **来源**：`data/configs/json/skills/equipment_abyss_gazer.json`（2 AP，每世界日一次。6格内一名可见敌人进行智力施术的意志豁免（DC额外+3）；失败震慑60 TU，自然到期后恐惧120 TU，成功全免。）
- **保存路径**：`assets/main/battle/skills/equipment_abyss_gazer_abyssal_image.png`
- **自检要点**：三道错位扇形展开的银灰幻影轮廓与品红裂隙线，突出镜像定身概念

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A trio of overlapping faceted silver-gray phantom silhouettes fanning sideways like fractured mirror reflections from one dark-iron core. Thin glowing magenta rift seams trace the staggered edges of each ghostly figure as the outer echoes dissolve into restrained deep-violet mist.
```

##### 019. `equipment_abyss_gazer_abyssal_touch` — 深渊之触
- **状态**：共用图标（当前借用 `mage_memory_spike`）
- **来源**：`data/configs/json/skills/equipment_abyss_gazer.json`（1 AP，每世界日三次。对相邻可交互目标进行智力施术的意志豁免；失败只读取作者登记的情绪、意图和记忆片段，成功不提供信息。世界与战斗共用次数。）
- **保存路径**：`assets/main/battle/skills/equipment_abyss_gazer_abyssal_touch.png`
- **自检要点**：下探的暗铁利爪轻触紫晶球并抽离三条记忆光丝，突出近距离读取意图

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A sharp articulated dark-iron gauntlet claw reaching downward to press firmly against a faceted deep-violet crystal sphere. Three luminous magenta memory threads peel upward from the glowing orb surface and coil delicately around the cold silver-gray metallic fingertips.
```

##### 020. `equipment_abyss_gazer_abyssal_whisper` — 深渊低语
- **状态**：共用图标（当前借用 `mage_fear_whisper`）
- **来源**：`data/configs/json/skills/equipment_abyss_gazer.json`（2 AP，每世界日一次。6格内一名可见敌人进行智力施术的意志豁免（DC额外+2）；失败混乱120 TU，并在正常激活开始时至多两次承受1D10心灵伤害，成功全免。）
- **保存路径**：`assets/main/battle/skills/equipment_abyss_gazer_abyssal_whisper.png`
- **自检要点**：侧面裂开的铁质面具唇间溢出螺旋紫红音波丝带与尖刺，体现混乱低语

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A split dark-iron face mask sculpted in sharp side profile with slightly parted metallic lips and hollow cheekbone bevels. Swirling deep-violet sound ribbons and barbed magenta whisper needles spiral outward from the open mouth into tight, hypnotic coils around the silver edge.
```

##### 021. `equipment_abyss_gazer_gaze_into_abyss` — 凝视深渊
- **状态**：共用图标（当前借用 `mage_grand_conjuration`）
- **来源**：`data/configs/json/skills/equipment_abyss_gazer.json`（3 AP，每世界日一次。选择3格内完整合法空格，召唤一只异体300 TU；仪式期间佩戴者6格内看破隐形与魔法黑暗并获得水下呼吸，实体遮挡与烟雾仍有效。）
- **保存路径**：`assets/main/battle/skills/equipment_abyss_gazer_gaze_into_abyss.png`
- **自检要点**：圆形暗铁漩涡传送门中升起带角深渊异体轮廓，点明仪式召唤主体

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A sunken circular dark-iron portal vortex churning with deep-violet currents as a horned shadowy aberration rises upward from the swirling center. A single glowing magenta eye shines sharply beneath its jagged brow ridge amid small rising silver-gray air bubbles.
```

##### 022. `equipment_abyss_gazer_stored_rebuke` — 储能回击
- **状态**：共用图标（当前借用 `mage_memory_spike`）
- **来源**：`data/configs/json/skills/equipment_abyss_gazer.json`（1 AP。消耗深渊铠甲的一份储能；3格锥形内敌人各进行一次智力施术的意志豁免，失败承受2D10心灵伤害并恐惧60 TU，成功伤害减半且不恐惧。）
- **保存路径**：`assets/main/battle/skills/equipment_abyss_gazer_stored_rebuke.png`
- **自检要点**：裂开胸甲核心向前喷发扇形品红心灵冲击锥，明确对应消耗铠甲储能

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A heavy chiseled dark-iron chestplate core splitting open along its center seam to unleash a wide fan-shaped magenta psychic blast forward. Glowing deep-violet energy veins pulse brightly across the recessed silver-gray armor plates as sharp recoil sparks scatter cleanly.
```

##### 023. `equipment_abyss_gazer_stunning_gaze` — 震慑凝视
- **状态**：共用图标（当前借用 `mage_banshee_wail`）
- **来源**：`data/configs/json/skills/equipment_abyss_gazer.json`（1 AP，每战一次。4格内一名可见敌人进行智力施术的意志豁免（DC额外+2）；失败承受2D8心灵伤害并恐惧60 TU，成功伤害减半且不恐惧。）
- **保存路径**：`assets/main/battle/skills/equipment_abyss_gazer_stunning_gaze.png`
- **自检要点**：横向睁开的铁质巨眼被品红心灵震波横穿，区分于竖瞳射线与面具低语

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A wide-open faceted dark-iron eye emblem pierced horizontally by a jagged magenta psychic shockwave bolt across its glowing core. Sharp brushed silver-gray eyelid plates frame the trembling pupil as splintered deep-violet energy needles burst outward symmetrically in crisp metallic contrast.
```

##### 024. `equipment_abyss_gazer_tentacle` — 异体触须
- **状态**：共用图标（当前借用 `basic_attack`）
- **来源**：`data/configs/json/skills/equipment_abyss_gazer.json`（深渊异体以天生触须攻击2格内一名敌人。）
- **保存路径**：`assets/main/battle/skills/equipment_abyss_gazer_tentacle.png`
- **自检要点**：斜向抽击的铁紫分节触须与银质利齿吸盘，与召唤传送门形成明显区分

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A thick segmented dark-iron and bruised-violet tentacle whipping diagonally across the emblem in a fierce coiled lash. Razor-edged faceted silver-gray sucker rings line its curved underside while sharp magenta impact sparks crackle brightly around the tapered tip.
```

#### 分组：`data/configs/json/skills/equipment_abyss_stalker.json`（2 项）

##### 025. `equipment_abyss_stalker_cataclysm` — 深渊压迫
- **状态**：共用图标（当前借用 `mage_banshee_wail`）
- **来源**：`data/configs/json/skills/equipment_abyss_stalker.json`（2 AP每日1次，3格单敌3D8寒冰；力量豁免成功半伤，失败束缚60 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_abyss_stalker_cataclysm.png`
- **自检要点**：双獠牙与深铁巨碑下压碎冰晶，区别于爪握形态，突出重压与更高威能。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A massive downward-crushing dark-iron monolith flanked by twin curved abyssal fangs slamming heavily onto a cracked faceted frost orb. Dense deep-indigo pressure waves and jagged ice-blue crystal splinters burst outward from the compressed center in stark, oppressive symmetry.
```

##### 026. `equipment_abyss_stalker_pulse` — 寒触束缚
- **状态**：共用图标（当前借用 `mage_banshee_wail`）
- **来源**：`data/configs/json/skills/equipment_abyss_stalker.json`（1 AP每战1次，2格单敌2D8寒冰；力量豁免成功半伤，失败束缚60 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_abyss_stalker_pulse.png`
- **自检要点**：铁爪握冰核与深靛触须缠绕，区别于同套下压巨石，突出近距抓取束缚感。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A centered dark-iron clawed gauntlet reaching inward to grip a faceted silver-ice core while coiling deep-indigo abyssal tendrils snap tightly around the wrist. Sharp ice-blue frost shards jut cleanly from the armored knuckles, radiating a crisp freezing pulse across the dark metal.
```

#### 分组：`data/configs/json/skills/equipment_amethyst_psychic.json`（2 项）

##### 027. `equipment_amethyst_psychic_mental_break` — 心灵破壁
- **状态**：共用图标（当前借用 `mage_banshee_wail`）
- **来源**：`data/configs/json/skills/equipment_amethyst_psychic.json`（2 AP，每世界日1次。6格内一名可见敌人承受4D10心灵伤害；智力施术的意志豁免成功减半且不恐惧，失败恐惧120 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_amethyst_psychic_mental_break.png`
- **自检要点**：裂开的铁壁与后仰面甲伴随紫青冲击波，突出破防与恐惧效果。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A thick faceted dark-iron mental barrier wall split wide open at center by an erupting violet-and-cyan psychic shockwave. Jagged amethyst crystal splinters scatter outward while a horned silver-gray armored visor silhouette recoils sharply behind the shattered breach.
```

##### 028. `equipment_amethyst_psychic_mind_spike` — 思维尖刺
- **状态**：共用图标（当前借用 `mage_banshee_wail`）
- **来源**：`data/configs/json/skills/equipment_amethyst_psychic.json`（1 AP，每战1次。4格内一名可见敌人承受2D8心灵伤害，智力施术的意志豁免成功减半。）
- **保存路径**：`assets/main/battle/skills/equipment_amethyst_psychic_mind_spike.png`
- **自检要点**：紫晶尖矛斜穿银灰头冠，单点穿刺构图，区别于另一技能的破壁震荡。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A single razor-sharp faceted amethyst crystal spear piercing diagonally through a sleek silver-gray cranial crown crest at center. Crisp violet and cyan psychic needles streak cleanly behind the angled spearhead, concentrating bright arcane energy into one surgical mental strike.
```

#### 分组：`data/configs/json/skills/equipment_ancient_emperor.json`（5 项）

##### 029. `equipment_ancient_emperor_domain` — 不落王庭
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_ancient_emperor.json`（常驻王旗4格、攻击+2、六类豁免+1。每日一次以2 AP开启300 TU王域：攻击+3、豁免+2、低CR敌方AC-2，自身近战主段附加2D6光耀，开启时合击一次。）
- **保存路径**：`assets/main/battle/skills/equipment_ancient_emperor_domain.png`
- **自检要点**：高耸王旗配残缺红金旗帜与王冠基座，体现常驻王庭光环与王域

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A tall spiked dark-iron imperial battle standard flying a notched crimson-and-gold pennant above a crown-shaped silver bastion pedestal. Warm royal-gold radiance pours outward from the banner core, illuminating the chiseled metallic filigree and rigid royal crest.
```

##### 030. `equipment_ancient_emperor_edict` — 帝王敕令·合击
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_ancient_emperor.json`（1 AP，每战两次，冷却120 TU；4格内至多3名其他友军向6格内指定敌方各进行一次合法标准武器攻击。）
- **保存路径**：`assets/main/battle/skills/equipment_ancient_emperor_edict.png`
- **自检要点**：展开的金铁帝王诏书与三枚向心聚拢的银矛尖，直观表现合击敕令

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An unfurled royal-gold and dark-iron imperial decree scroll stamped with a faceted crimson wax seal, flanked by a trio of converging silver spearheads. Sharp golden command streaks align the three gleaming blades cleanly toward a central strike point.
```

##### 031. `equipment_ancient_emperor_edict_assault` — 临时法令·征伐
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_ancient_emperor.json`（每日与赈济、赦免共用一次：120 TU内下次普通主动武器命令命中后，对其命中的合法存活敌人追加一次标准攻击。）
- **保存路径**：`assets/main/battle/skills/equipment_ancient_emperor_edict_assault.png`
- **自检要点**：交叉银铁巨剑斩裂金环并拖出猩红连斩弧光，明确区分追击征伐

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Twin crossed faceted silver-iron greatswords cleaving cleanly through a shattered royal-gold imperial seal ring. Fierce crimson slash arcs and bright golden ember streaks trail tightly behind both heavy blades, emphasizing relentless forward momentum and follow-up strike power.
```

##### 032. `equipment_ancient_emperor_edict_guard` — 临时法令·赦免
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_ancient_emperor.json`（每日与赈济、征伐共用一次：120 TU内免疫下一次敌方主直接伤害包。）
- **保存路径**：`assets/main/battle/skills/equipment_ancient_emperor_edict_guard.png`
- **自检要点**：厚重六边形暗铁塔盾配金质太阳王冠浮雕与赤红护环，突出免伤赦免

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A heavy hexagonal dark-iron tower shield embossed with a raised royal-gold sun-crown relief across its faceted silver-gray center. An unbroken glowing crimson ward halo wraps tightly around the beveled shield edges to deflect incoming direct strikes.
```

##### 033. `equipment_ancient_emperor_edict_heal` — 临时法令·赈济
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_ancient_emperor.json`（每日与赦免、征伐共用一次：恢复目标最大生命的25%。）
- **保存路径**：`assets/main/battle/skills/equipment_ancient_emperor_edict_heal.png`
- **自检要点**：镶嵌王冠纹章的皇家金爵溢出红金治愈液滴，区分于攻击与护盾法令

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An ornate faceted royal-gold chalice resting on a dark-iron stem, crowned with a crisp imperial silver crest along its rim. Luminous crimson-gold restorative droplets brim over the beveled lip and curl gently upward in warm, cohesive vitality ribbons.
```

#### 分组：`data/configs/json/skills/equipment_black_iron_warlock.json`（2 项）

##### 034. `equipment_black_iron_warlock_domain` — 黑铁领域
- **状态**：共用图标（当前借用 `mage_grave_mist`）
- **来源**：`data/configs/json/skills/equipment_black_iron_warlock.json`（2 AP每日一次，2格随身负能领域120 TU，t0/t60各1D6负能伤害，域内敌人攻击-1。）
- **保存路径**：`assets/main/battle/skills/equipment_black_iron_warlock_domain.png`
- **自检要点**：悬浮黑铁王冠与下压铁刺围绕冷紫雾盘，区分于汲取爪

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A floating heavy black-iron warlock crown forged with sharp angular prongs hovering centered above a flat swirling disc of pale violet-cyan mist. Downward-pointing faceted iron spikes pin the circular outer edge of the cursed aura tightly around a cold, shadowed metallic core.
```

##### 035. `equipment_black_iron_warlock_siphon` — 代价汲取
- **状态**：共用图标（当前借用 `mage_life_drain`）
- **来源**：`data/configs/json/skills/equipment_black_iron_warlock.json`（1 AP每战2次，对相邻敌人造成2D6负能伤害并按实际伤害治疗；不死、构装、元素、软泥无治疗且反噬1D6心灵。）
- **保存路径**：`assets/main/battle/skills/equipment_black_iron_warlock_siphon.png`
- **自检要点**：黑铁钩爪攥紫魂球，一吸一反噬，区分于领域圆盘

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A hooked dark-iron warlock gauntlet with sharp faceted armor plates clenching a glowing violet-cyan soul-orb wrapped in twin siphoning tendrils. One luminous energy stream drains downward into a cracked iron vessel while a jagged recoil spike snaps sharply upward against the armored wrist.
```

#### 分组：`data/configs/json/skills/equipment_blood_knight.json`（6 项）

##### 036. `equipment_blood_knight_blood_mist` — 血雾
- **状态**：共用图标（当前借用 `mage_grave_mist`）
- **来源**：`data/configs/json/skills/equipment_blood_knight.json`（血骑士斗篷装备技能。消耗 2 AP，以自身为中心半径 2 格释放血雾：范围内敌方获得 120 TU「血雾遮蔽」（攻击检定 -2），区域成为 120 TU 困难地形。每日一次。）
- **保存路径**：`assets/main/battle/skills/equipment_blood_knight_blood_mist.png`
- **自检要点**：残破银铁斗篷领口涌出浓密低伏猩红血雾

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A billowing faceted dark-iron and tattered silver cloak collar dispersing dense swirling clouds of crimson vapor across low jagged iron spurs. Restrained scarlet mist coils tightly around the folded metallic mantle folds without spilling past the compact central cluster.
```

##### 037. `equipment_blood_knight_blood_reserve_lance` — 血能倾泻
- **状态**：共用图标（当前借用 `warrior_blood_rain_chain`）
- **来源**：`data/configs/json/skills/equipment_blood_knight.json`（血骑士链甲装备技能。消耗 1 AP 与全部血能（至少 1 层），对相邻的有血敌人每层造成 1D6 negative_energy。每场战斗两次。）
- **保存路径**：`assets/main/battle/skills/equipment_blood_knight_blood_reserve_lance.png`
- **自检要点**：碎裂铁链环中三支银红血枪向外齐射爆发

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Three converging razor-sharp faceted crimson-and-silver lances bursting outward in a fierce forward fan from a shattered dark-iron chain ring. Bright scarlet energy trails cling tightly to the beveled spear tips and jagged broken iron links in dramatic forward thrust.
```

##### 038. `equipment_blood_knight_blood_reserve_mend` — 血能回流
- **状态**：共用图标（当前借用 `warrior_blood_vein_guard_heart`）
- **来源**：`data/configs/json/skills/equipment_blood_knight.json`（血骑士链甲装备技能。消耗 1 AP 与全部血能（至少 1 层），每层恢复 1D8 HP。每场战斗两次。）
- **保存路径**：`assets/main/battle/skills/equipment_blood_knight_blood_reserve_mend.png`
- **自检要点**：锁甲铁环托起银红心形圣杯与上涌愈合血丝

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Interlocked faceted dark-iron chainmail rings cradling a radiant crimson-and-silver heart chalice squarely at the center. Smooth upward-curling ribbons of bright blood-red light spiral cleanly out of the armored basin, knitting together the fractured metallic links around its rim.
```

##### 039. `equipment_blood_knight_blood_siphon` — 血吸
- **状态**：共用图标（当前借用 `mage_life_drain`）
- **来源**：`data/configs/json/skills/equipment_blood_knight.json`（血骑士手套装备技能。消耗 1 AP 对相邻一名敌人造成 2D6 negative_energy，无需命中检定，并恢复等同实际造成伤害的 HP；对无血生物使用时不恢复，并受到 1D6 psychic 反噬。每场战斗两次。）
- **保存路径**：`assets/main/battle/skills/equipment_blood_knight_blood_siphon.png`
- **自检要点**：仰掌刺甲手套自破开血滴螺旋吸入鲜红生机

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An open spiked dark-iron gauntlet held palm-up as glowing crimson life-streams spiral inward from a pierced floating droplet into the armored wrist guard. A slender faceted silver backlash needle angles sharply back against the heavy beveled knuckle plates.
```

##### 040. `equipment_blood_knight_heart_resonance` — 心脉共振
- **状态**：共用图标（当前借用 `warrior_blood_mark`）
- **来源**：`data/configs/json/skills/equipment_blood_knight.json`（血骑士项链装备技能。消耗 1 AP，使 4 格内一名有血敌人进行体质豁免（DC 14），失败获得「放血」120 TU：每 40 TU 受到 1D6 negative_energy。每场战斗一次。）
- **保存路径**：`assets/main/battle/skills/equipment_blood_knight_heart_resonance.png`
- **自检要点**：暗铁颈坠镶红宝石发散脉冲环与三枚垂落放血针

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A heavy dark-iron collar pendant cradling a faceted crimson ruby shard that emits crisp concentric pulsing shockwave rings. Three slender silver-and-scarlet bleeding needles hang symmetrically beneath the vibrating geometric gemstone, each tipped with a bright ruby glint.
```

##### 041. `gear_set_blood_knight_blood_frenzy` — 血之狂怒
- **状态**：共用图标（当前借用 `warrior_bloodthirst`）
- **来源**：`data/configs/json/skills/equipment_blood_knight.json`（血骑士6件套装备技能。仅能在自身 HP 不高于 50% 时使用，消耗 1 AP：120 TU 内吸血提升为 30%（每击最多 10），血怒固定按最高档结算。每场战斗一次。）
- **保存路径**：`assets/main/battle/skills/gear_set_blood_knight_blood_frenzy.png`
- **自检要点**：裂开的有角银灰战盔吐出猩红怒焰与交错利齿

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A jagged silver-gray horned knight visor splitting violently apart at the brow to unleash a roaring crimson battle aura. Twin crossed serrated fangs glow fiercely inside the cracked dark-iron helm crest, radiating sharp metallic blood-red energy from its beveled cheek plates.
```

#### 分组：`data/configs/json/skills/equipment_blood_moon_hunter.json`（13 项）

##### 042. `equipment_blood_moon_borrow_form` — 银痕借形
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_blood_moon_hunter.json`（2 AP，每日一次，持续120 TU；攻击检定+2，移动容量+2，徒手狼爪1D8斩击。与满套猎形共用披风每日一次。）
- **保存路径**：`assets/main/battle/skills/equipment_blood_moon_borrow_form.png`
- **自检要点**：三道弧形银灰狼爪斜劈暗铁猎风披风

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Three curved razor-sharp faceted silver wolf claws slashing diagonally downward across a heavily folded dark-iron hunter mantle. Crisp glowing crimson slash arcs trace the sweeping metallic talons as they carve cleanly through the angular silver-trimmed cloak fabric.
```

##### 043. `equipment_blood_moon_call_wolves` — 狼牙召唤
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_blood_moon_hunter.json`（3AP，每日一次，召唤1D4+1只术式猎狼120 TU，按召唤者最高单职业rank成长。）
- **保存路径**：`assets/main/battle/skills/equipment_blood_moon_call_wolves.png`
- **自检要点**：昂首长啸的银狼侧影居中，两侧陪衬两只暗铁小狼

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A howling faceted silver wolf head in raised side profile positioned squarely beneath a crisp crimson crescent moon. Two smaller shadowy dark-iron wolf silhouettes flank the central armored pack leader in tight, balanced heraldic symmetry with glowing eyes.
```

##### 044. `equipment_blood_moon_curse` — 血月诅咒
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_blood_moon_hunter.json`（3D10负能量，感知施法DC的体质豁免半伤；失败另流血180 TU，每60 TU 1D6。）
- **保存路径**：`assets/main/battle/skills/equipment_blood_moon_curse.png`
- **自检要点**：裂纹暗铁满月向下垂落猩红紫咒丝与荆棘倒刺

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A cracked dark-iron full-moon disc weeping thick crimson-violet curse tendrils downward from its fractured lower lunar rim. Sharp faceted silver-tipped barbed thorns coil tightly beneath the weeping metallic orb, catching dim scarlet reflections along their jagged edges.
```

##### 045. `equipment_blood_moon_designate_prey` — 锁定猎物
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_blood_moon_hunter.json`（1 AP（接猎凭证可免除），锁定8格内可观察敌人。标记240 TU，十件300 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_blood_moon_designate_prey.png`
- **自检要点**：银灰准星十字锁定中心狭长猩红狼瞳

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A sharp faceted silver hunter reticle framing a fierce glowing crimson wolf-eye slit squarely at the center. Clean notched dark-iron crosshairs lock tightly onto the vertical pupil inside a sleek metallic crescent ring with crisp angular sighting fins.
```

##### 046. `equipment_blood_moon_flute_fear` — 猎笛·狼嚎
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_blood_moon_hunter.json`（四种笛声共享每日一次；2格内敌人意志豁免失败恐惧60 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_blood_moon_flute_fear.png`
- **自检要点**：喇叭口猎笛向前喷出锯齿猩红音波与幽影利牙

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A flared faceted silver war-flute mouthpiece blasting jagged crimson sonic shockwaves outward in a fierce forward-facing cone. Spectral dark-iron fangs tear sharply through the red-rimmed acoustic ripples with menacing, razor-edged metallic contours and flying silver sparks.
```

##### 047. `equipment_blood_moon_flute_heal` — 猎笛·疗护
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_blood_moon_hunter.json`（四种笛声共享每日一次；2格内友方恢复2D8 HP。）
- **保存路径**：`assets/main/battle/skills/equipment_blood_moon_flute_heal.png`
- **自检要点**：竖直银猎笛缠绕上涌的银白与暗红暖光治愈丝带

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An upright silver hunting flute entwined with soft rising ribbons of warm silver-white light and muted crimson-gold motes. The gentle luminous streams curl gracefully around the beveled metallic pipe into a calm, balanced restorative halo.
```

##### 048. `equipment_blood_moon_flute_summon` — 猎笛·呼援
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_blood_moon_hunter.json`（四种笛声共享每日一次；召唤1D4只术式猎狼120 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_blood_moon_flute_summon.png`
- **自检要点**：斜置银铁猎笛吹出红银音环化作跃出银狼首

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A slender silver-gray dark-iron hunting flute angled diagonally across the emblem, emitting bright glowing crimson-silver sound rings. The concentric acoustic waves coalesce cleanly at the upper beveled tip into a leaping, sharp-jawed faceted silver wolf head.
```

##### 049. `equipment_blood_moon_flute_track` — 猎笛·追踪
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_blood_moon_hunter.json`（2 AP，四种笛声共享每日一次；120 TU内获得4格受作用线限制的反隐观察感知。）
- **保存路径**：`assets/main/battle/skills/equipment_blood_moon_flute_track.png`
- **自检要点**：横置暗铁猎笛上方悬银质棱镜睁眼射出侦测光束

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A horizontal dark-iron hunting flute with silver tone-rings positioned cleanly beneath an open faceted silver prism eye with sharp angular lids. Focused crimson-and-silver scanning rays project outward from the crystalline iris in a crisp, narrow detection wedge.
```

##### 050. `equipment_blood_moon_hunt_form` — 血月猎形
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_blood_moon_hunter.json`（2AP，进入血月猎形300 TU：移动容量+2格，对当前猎物的银焰额外增加1D6与非负感知调整值。与披风借形共享每日一次；将仍有效的猎物标记至少延长至300 TU后，不自动创建标记。）
- **保存路径**：`assets/main/battle/skills/equipment_blood_moon_hunt_form.png`
- **自检要点**：银灰铠甲狼人半身像背后高悬猩红弯月光环

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A sleek werewolf-like upper bust forged from overlapping faceted silver-gray armor plates, fierce clawed gauntlets, and sharp dark-iron shoulder spurs. A blazing crimson-and-silver crescent moon halo rises tightly behind its lifted metallic snout and swept-back armored lupine ears.
```

##### 051. `equipment_blood_moon_hunting_domain` — 狩猎领域
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_blood_moon_hunter.json`（2AP，每日一次；建立随自身移动的2格狩猎领域120 TU。范围内友方攻击自身锁定且可观察的猎物时攻击+1，与同类专注取最高；猎物最终死亡时，为范围内的实际击杀者恢复1D6生命。）
- **保存路径**：`assets/main/battle/skills/equipment_blood_moon_hunting_domain.png`
- **自检要点**：四柄猎匕锚定的银质罗盘圆阵中心亮起红银信标

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A circular faceted silver compass plate anchored symmetrically by four outward-pointing dark-iron hunting daggers. A bright crimson-and-silver beacon ring pulses steadily at the center of the low metallic tactical disc, linking the engraved cardinal blades.
```

##### 052. `equipment_blood_moon_silver_fang` — 银牙攻击
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_blood_moon_hunter.json`（每日3次；1D8穿刺+1D6光耀，对正式变形者该主动的两伤害包均加倍。）
- **保存路径**：`assets/main/battle/skills/equipment_blood_moon_silver_fang.png`
- **自检要点**：垂直下刺的巨型白银狼牙矛尖带圣白锋芒与血槽

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A single massive downward-striking faceted silver wolf-fang spearhead glowing fiercely along its crisp, radiant silver-white cutting edges. A slender crimson blood-groove runs straight down the heavy beveled blade spine from a notched dark-iron socket collar and cross-lug.
```

##### 053. `equipment_blood_moon_sprint` — 月光冲刺
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_blood_moon_hunter.json`（1AP，每日一次；120 TU内移动容量+2格，与借形及猎形的临时移动加值取最高。）
- **保存路径**：`assets/main/battle/skills/equipment_blood_moon_sprint.png`
- **自检要点**：带弯月马刺的银翼猎靴水平疾冲与双道红银尾迹

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A winged silver-gray hunting boot thrusting forward in a sharp horizontal dash, fitted with a dark-iron crescent heel spur. Twin sleek crimson-and-silver velocity streaks stream cleanly off the faceted ankle armor and swept-back metallic wing feathers.
```

##### 054. `equipment_blood_moon_wolf_bite` — 术式猎狼撕咬
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_blood_moon_hunter.json`（猎狼普通武器攻击。）
- **保存路径**：`assets/main/battle/skills/equipment_blood_moon_wolf_bite.png`
- **自检要点**：左右张开猛咬合拢的银灰狼颚与猩红尖牙

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Wide-open faceted silver-gray wolf jaws snapping inward from left and right in an aggressive clamping bite pose. Bare dark-iron fangs converge sharply toward the center with crisp crimson glints gleaming cleanly on every pointed tooth tip.
```

#### 分组：`data/configs/json/skills/equipment_bounty_hunter.json`（5 项）

##### 055. `equipment_bounty_hunter_eye` — 赏金之眼
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_bounty_hunter.json`（1 AP，自身半径4格获得反隐120 TU；每日一次。）
- **保存路径**：`assets/main/battle/skills/equipment_bounty_hunter_eye.png`
- **自检要点**：竖瞳机械单片镜发射青白光束劈开暗影幕，反隐侦测主题，造型唯一。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A faceted silver-steel mechanical monocle lens shaped like a predator slit eye hovering boldly at center. Crisp cyan-white revealing light beams project forward from the sharp iris, slicing cleanly through a jagged dark-iron shadow veil.
```

##### 056. `equipment_bounty_hunter_manacles` — 锁链镣铐
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_bounty_hunter.json`（1 AP，1格内敌人敏捷豁免DC19/21/23，失败定身120 TU；每日一次。）
- **保存路径**：`assets/main/battle/skills/equipment_bounty_hunter_manacles.png`
- **自检要点**：闭合的厚重铁腕铐与粗短锁链，近距锁死感，区别于飞绳与捕网。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Heavy hinged dark-iron wrist shackles snapped tightly shut around an empty center space, joined securely by thick angular silver-gray chain links. A glowing amber-orange locking pin seals the central armored clasp with rigid, inescapable mechanical weight and forged strength.
```

##### 057. `equipment_bounty_hunter_mark` — 赏金标记
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_bounty_hunter.json`（1 AP，标记6格内可见敌人300 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_bounty_hunter_mark.png`
- **自检要点**：交叉猎刃环抱菱形准星与红琥珀标靶点，明确锁定标记意象。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Crossed dark-iron hunter daggers framing a sharp diamond-shaped silver-gray crosshair reticle centered cleanly between their beveled steel blades. A pulsing crimson-amber target pip glows brightly inside the crisp sightlines, locking decisively onto a single marked quarry.
```

##### 058. `equipment_bounty_hunter_net` — 追踪网
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_bounty_hunter.json`（2 AP，3格锥形敌人敏捷豁免DC17/19/21，失败定身60 TU；每日一次。）
- **保存路径**：`assets/main/battle/skills/equipment_bounty_hunter_net.png`
- **自检要点**：扇形展开的菱格铁网配带刺坠角，宽域覆盖感，区别于单股绳索。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A fanned dark-iron capture net spreading wide open in a crisp diamond-mesh cone weighted by barbed silver corner hooks. Subtle cyan tracking glints dot the knotted metallic intersections as the broad snare sweeps diagonally across center.
```

##### 059. `equipment_bounty_hunter_rope` — 缚索
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_bounty_hunter.json`（1 AP，2格内敌人敏捷豁免DC17/19/21，失败定身60 TU；每战两次。）
- **保存路径**：`assets/main/battle/skills/equipment_bounty_hunter_rope.png`
- **自检要点**：紧绷绳圈配双端铁钩锤，单目标套索剪影，区别于扇形网与镣铐。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A coiled dark-iron weighted lasso snapping swiftly into a tight circular noose loop in mid-swing. Faceted silver-steel hooks anchor both heavy swinging ends while a crisp amber-gold metallic glint traces along the taut binding cord.
```

#### 分组：`data/configs/json/skills/equipment_chaos_herald.json`（2 项）

##### 060. `equipment_chaos_herald_cataclysm` — 混沌爆发
- **状态**：共用图标（当前借用 `mage_banshee_wail`）
- **来源**：`data/configs/json/skills/equipment_chaos_herald.json`（2 AP每日1次，6格单敌3D8闪电；体质豁免成功半伤，失败等概率目眩、失衡或感电，持续最多60 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_chaos_herald_cataclysm.png`
- **自检要点**：碎裂混沌核心向四周炸出分叉紫红雷弧与旋转碎刃，表现爆发与随机异常

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A fractured dark-iron chaos core bursting radially into forked violet-magenta lightning arcs and spinning faceted silver-gray crescent shards. Crackling electric bolts branch sharply across the emblem center in violent, unpredictable symmetry while glowing sparks illuminate the iron fragments.
```

##### 061. `equipment_chaos_herald_pulse` — 混沌弹
- **状态**：共用图标（当前借用 `mage_banshee_wail`）
- **来源**：`data/configs/json/skills/equipment_chaos_herald.json`（1 AP每战1次，4格单敌2D6火焰；敏捷豁免成功半伤。）
- **保存路径**：`assets/main/battle/skills/equipment_chaos_herald_pulse.png`
- **自检要点**：锯齿暗铁混沌星包裹紫边炽焰弹丸斜射而出，突出单体火焰弹道

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A jagged dark-iron chaos star encasing a dense fiery orb rimmed with unstable magenta energy, hurtling diagonally like a blazing meteoric bolt. Sharp silver-gray sparks and twisted deep-violet embers stream tightly behind its volatile, crackling metallic core.
```

#### 分组：`data/configs/json/skills/equipment_chrono_walker.json`（3 项）

##### 062. `equipment_chrono_walker_glide` — 时间滑行
- **状态**：共用图标（当前借用 `mage_mirror_image`）
- **来源**：`data/configs/json/skills/equipment_chrono_walker.json`（1 AP每战1次，自身移动容量额外+1且免借机120 TU；来源解除即撤销。）
- **保存路径**：`assets/main/battle/skills/equipment_chrono_walker_glide.png`
- **自检要点**：银灰护胫跨过两道错位青色残影环与紫罗兰轨迹

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A sleek faceted silver-gray armored greave stepping swiftly forward through two staggered translucent cyan afterimage rings. Thin glowing violet motion trails curve gracefully behind the beveled metallic heel and ankle plates without breaking the clean silhouette.
```

##### 063. `equipment_chrono_walker_repair` — 时光修复
- **状态**：共用图标（当前借用 `mage_mirror_image`）
- **来源**：`data/configs/json/skills/equipment_chrono_walker.json`（2 AP每日一次，自疗3D8 HP，护甲AC+2持续60 TU；防护来源解除即撤销。）
- **保存路径**：`assets/main/battle/skills/equipment_chrono_walker_repair.png`
- **自检要点**：碎裂银甲片围绕青钻核心被紫青时空丝线拉拢弥合

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Shattered silver-gray breastplate shards pulling seamlessly back together around a glowing faceted cyan diamond core at center. Bright violet-and-cyan spiral time-threads weave across the sharp metallic fractures to fuse the heavy dark-iron armor plates back into alignment.
```

##### 064. `equipment_chrono_walker_slow` — 时间减缓
- **状态**：共用图标（当前借用 `mage_fear_whisper`）
- **来源**：`data/configs/json/skills/equipment_chrono_walker.json`（1 AP每战2次，4格单敌意志豁免；失败移动成本+1、攻击-1，60 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_chrono_walker_slow.png`
- **自检要点**：斜置裂纹暗铁沙漏内紫砂凝滞，外绕停滞银环

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A heavy dark-iron hourglass tilted sharply sideways with glowing violet sand grains suspended mid-fall inside cracked cyan crystal bulbs. Faint faceted silver stasis rings lock tightly around the narrow metallic waist to arrest its sluggish flow.
```

#### 分组：`data/configs/json/skills/equipment_dawn_paladin.json`（2 项）

##### 065. `equipment_dawn_paladin_avatar` — 晨光化身
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_dawn_paladin.json`（2 AP，每世界日一次。进入晨光化身 300 TU，并为 3 格内至多 4 名存活友方授予临时生命。化身期间强化反邪攻击、团队豁免与自身光耀伤害。）
- **保存路径**：`assets/main/battle/skills/equipment_dawn_paladin_avatar.png`
- **自检要点**：展开光翼的银铁胸甲与胸前暖金日核，呈现守护升华姿态，区别于威压面甲。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An ascendant faceted silver-gray paladin breastplate flanked by sweeping upright blade-wings, cradling a radiant warm gold sun-core set into the sculpted chest plate. Luminous golden aura ribbons spiral cleanly upward around the raised armored shoulders in triumphant protective poise without overflowing the centered emblem.
```

##### 066. `equipment_dawn_paladin_dread` — 黎明威压
- **状态**：共用图标（当前借用 `mage_sunflare_bomb`）
- **来源**：`data/configs/json/skills/equipment_dawn_paladin.json`（2 AP，每世界日一次。自身 6 格内至多 4 名邪魔或亡灵敌人进行意志豁免：失败承受 3D8 光耀伤害并恐惧 60 TU，成功承受一半伤害。没有合法目标时不消耗行动力与次数；恐惧免疫不免疫光耀伤害。）
- **保存路径**：`assets/main/battle/skills/equipment_dawn_paladin_dread.png`
- **自检要点**：黎明圣武士威压面甲向下怒视，金色日冕光辉劈散下方暗影，区别于化身翼甲。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A stern faceted silver-gray paladin visor crowned with raised golden sun-crests, glaring downward in rigid frontal symmetry with sharp beveled brow ridges. Bright warm gold radiance flares behind the helmet plates, cleaving and vaporizing jagged dark shadow wisps curled tightly beneath the angled cheek guards.
```

#### 分组：`data/configs/json/skills/equipment_death_reaper.json`（5 项）

##### 067. `equipment_death_reaper_ring_drain` — 生命收割
- **状态**：共用图标（当前借用 `mage_life_drain`）
- **来源**：`data/configs/json/skills/equipment_death_reaper.json`（亡灵收割者戒指·收割装备技能。消耗 1 AP，触碰一个生物造成 2D6 negative_energy（无需命中检定），并恢复等同实际造成伤害的 HP（最多 12）。每日 3 次，次数跟戒指实例走。死灵系伤害对无形亡灵（尸妖、幽灵、幽魂）无效。）
- **保存路径**：`assets/main/battle/skills/equipment_death_reaper_ring_drain.png`
- **自检要点**：暗铁骨质印戒汲取下方红光转为向上流动的幽青生命丝，突出戒指吸血

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A heavy faceted signet ring forged of dark iron and pale bone clasping a sharp dark gemstone. Luminous spectral-teal life threads siphon upward from a waning crimson spark below directly into the ornate silver-edged ring setting.
```

##### 068. `equipment_death_reaper_soul_release` — 释放灵魂
- **状态**：共用图标（当前借用 `mage_grave_mist`）
- **来源**：`data/configs/json/skills/equipment_death_reaper.json`（亡灵收割者灵魂沙漏装备技能。消耗 1 AP，选择 3 格内一个目标翻转沙漏：敌方受到 3D10 negative_energy，友方恢复 3D10 HP。灵魂的转化可以是破坏，也可以是治愈。每日 1 次，次数跟沙漏实例走。死灵系伤害对无形亡灵（尸妖、幽灵、幽魂）无效。）
- **保存路径**：`assets/main/battle/skills/equipment_death_reaper_soul_release.png`
- **自检要点**：倾斜翻转的骨铁灵魂沙漏倾泻幽青灵沙，表现沙漏转换伤害或治愈

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A tilted pale-bone and dark-iron hourglass caught mid-inversion as luminous spectral-teal soul sand pours swiftly between its faceted silver-edged crystal chambers. Delicate ghostly mist curls cleanly out from a hairline fracture along the lower glass bulb.
```

##### 069. `gear_set_death_reaper_fear_pulse` — 恐惧脉冲
- **状态**：共用图标（当前借用 `mage_banshee_wail`）
- **来源**：`data/configs/json/skills/equipment_death_reaper.json`（收割者显形的恐惧光环脉冲：以自身为中心半径 2 格，范围内敌人进行意志豁免（DC=8+意志修正+熟练），失败则恐惧 60 TU（攻击劣势、不能反击）。仅由收割者显形的恐惧光环触发，恐惧免疫目标不受影响。）
- **保存路径**：`assets/main/battle/skills/gear_set_death_reaper_fear_pulse.png`
- **自检要点**：正面咆哮骨颅向四周扩散锯齿状幽青震荡波环，表现两格恐惧脉冲

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A roaring pale-bone skull emblem centered inside jagged concentric spectral-teal shockwave rings and dark-iron crescent ribs. Sharp silver-gray bone splinters radiate evenly outward from the hollow screaming jaw to represent a pulsing close-range terror aura.
```

##### 070. `gear_set_death_reaper_harvest_mark` — 收割标记
- **状态**：共用图标（当前借用 `mage_black_flame`）
- **来源**：`data/configs/json/skills/equipment_death_reaper.json`（亡灵收割者套装6件装备技能。消耗 1 AP，选择 6 格内一个目标施加「收割标记」180 TU：目标受到的一切治疗减半（技能与装备治疗均生效），穿戴者对其攻击检定 +1；同一时间只能维持一个标记。每场战斗一次。标记本身不携带数值效果，死亡或换目标即清除。）
- **保存路径**：`assets/main/battle/skills/gear_set_death_reaper_harvest_mark.png`
- **自检要点**：弯曲骨镰环抱幽青骷髅准星并锁住红血滴，点明减疗与标记加命中

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A curved pale-bone scythe blade sweeping around a cracked dark-iron and spectral-teal skull-target sigil. A single crimson blood droplet suspended inside the sharp silver crosshairs is pinched by pale teal needles, signifying severed healing and lethal focus.
```

##### 071. `gear_set_death_reaper_reaper_manifest` — 收割者显形
- **状态**：共用图标（当前借用 `mage_banshee_wail`）
- **来源**：`data/configs/json/skills/equipment_death_reaper.json`（亡灵收割者套装8件装备技能。消耗 2 AP，进入 300 TU「收割者显形」形态（每日一次，次数跟套装锚点长袍实例走）：4件套的残血附伤升级为 1D8 negative_energy；2 格内敌人进入时触发恐惧脉冲（意志豁免，失败恐惧 60 TU，120 TU 节流）。形态结束或套装失效立即关闭，恐惧脉冲不返还次数。死灵系恐惧对无形亡灵（尸妖、幽灵、幽魂）无效。8件签名主动「死亡之握」因技能内容模型限制（airborne_pull 为纯控制，不能与伤害同技能）延期落地。）
- **保存路径**：`assets/main/battle/skills/gear_set_death_reaper_reaper_manifest.png`
- **自检要点**：高大兜帽骸骨披风显形张开双爪，与单颗骷髅或戒指形状明显区分

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A tall hooded dark-iron and pale-bone wraith mantle rising upright with outstretched skeletal silver gauntlets. Cold spectral-teal soul flames billow beneath the empty shadowed cowl and curl cleanly along the jagged, faceted shoulder armor plates.
```

#### 分组：`data/configs/json/skills/equipment_desert_scorpion.json`（7 项）

##### 072. `equipment_scorpion_claw` — 爪刺
- **状态**：共用图标（当前借用 `equipment_phoenix_rebirth_gauntlet_fire_strike`）
- **来源**：`data/configs/json/skills/equipment_desert_scorpion.json`（主手为空时，1 AP敏捷近战攻击，命中造成1D6穿刺及2D6毒伤。）
- **保存路径**：`assets/main/battle/skills/equipment_scorpion_claw.png`
- **自检要点**：斜向咬合的锯齿黄铜双蝎钳，钳尖挂幽绿毒滴

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Twin interlocking jagged sandy-bronze scorpion pincers clamping diagonally toward the center in a crushing ambush strike. Bright muted-green venom droplets bead cleanly along the serrated dark-iron claw teeth, faceted hinges, and heavy beveled outer shells.
```

##### 073. `equipment_scorpion_coating` — 蝎毒淬刃
- **状态**：共用图标（当前借用 `warrior_shadow_hide_stance`）
- **来源**：`data/configs/json/skills/equipment_desert_scorpion.json`（1 AP，120 TU内最多三次合格近战命中附加1D6毒伤；每日三次。）
- **保存路径**：`assets/main/battle/skills/equipment_scorpion_coating.png`
- **自检要点**：斜置银铜弯刀刃面上顺流而下的浓稠幽绿蝎毒

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A curved silver-and-bronze assassin kukri blade tilted diagonally as thick glowing muted-green venom slides cleanly down its beveled fuller. Sleek sandy-bronze crossguard fins cradle the poisoned dark-iron edge with crisp metallic contrast along the spine.
```

##### 074. `equipment_scorpion_fang` — 毒牙一刺
- **状态**：共用图标（当前借用 `mage_generated_force_needle`）
- **来源**：`data/configs/json/skills/equipment_desert_scorpion.json`（1 AP敏捷接触攻击，命中造成2D6毒伤；毒伤入血后体质豁免失败中毒120 TU。每日一次。）
- **保存路径**：`assets/main/battle/skills/equipment_scorpion_fang.png`
- **自检要点**：高高拱起的节段蝎尾垂直向下刺出幽绿毒刺

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An arched segmented dark-iron and sandy-bronze scorpion tail curving tightly overhead to drive a single needle-sharp muted-green venom stinger straight down. A bright viscous droplet of glowing green poison gathers heavily at the piercing metallic needle tip.
```

##### 075. `equipment_scorpion_heat_recovery` — 热息回生
- **状态**：共用图标（当前借用 `warrior_combat_recovery_heal`）
- **来源**：`data/configs/json/skills/equipment_desert_scorpion.json`（1 AP，生命不高于一半时恢复2D8生命；每战一次。）
- **保存路径**：`assets/main/battle/skills/equipment_scorpion_heat_recovery.png`
- **自检要点**：裂纹黄铜圣甲虫药瓶升起热浪波纹与幽绿生机雾

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A cracked sandy-bronze scarab flask venting rising shimmering amber heat waves and faint muted-green vitality wisps from its narrow neck. Layered bronze plates frame the upright armored vessel as rejuvenating desert vapor curls softly upward.
```

##### 076. `equipment_scorpion_hide` — 伏沙藏刺
- **状态**：共用图标（当前借用 `warrior_shadow_hide_stance`）
- **来源**：`data/configs/json/skills/equipment_desert_scorpion.json`（1 AP，在有效遮蔽中尝试隐匿120 TU；每次正常行动至多尝试一次。）
- **保存路径**：`assets/main/battle/skills/equipment_scorpion_hide.png`
- **自检要点**：伏于金属沙丘脊下的黄铜背甲与一枚幽绿窥视眼

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A low-profile faceted sandy-bronze carapace plate partially tucked beneath rippled metallic dune ridges forged from dark iron. A single watchful muted-green eye slit gleams quietly from under the shadowed angular brow crest in patient ambush.
```

##### 077. `equipment_scorpion_prepare` — 蝎王蓄刺
- **状态**：共用图标（当前借用 `warrior_shadow_hide_stance`）
- **来源**：`data/configs/json/skills/equipment_desert_scorpion.json`（0 AP，准备一次增强伏击；每战两次，冷却120 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_scorpion_prepare.png`
- **自检要点**：盘踞蓄势、蝎尾前弓拉满的暗铁黄铜蝎王剪影

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A coiled dark-iron and sandy-bronze scorpion crouched tightly over a glowing muted-green ambush sigil, its segmented tail cocked forward like a spring. Sharp faceted pincers hug its armored flanks cleanly in taut, motionless strike readiness.
```

##### 078. `equipment_scorpion_sand_hide` — 扬沙藏刺
- **状态**：共用图标（当前借用 `warrior_shadow_hide_stance`）
- **来源**：`data/configs/json/skills/equipment_desert_scorpion.json`（1 AP，每战两次，在身边生成60 TU沙幕并尝试隐匿120 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_scorpion_sand_hide.png`
- **自检要点**：黄铜沙粒旋风漏斗内隐约露出暗铁蝎尾毒针

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A swirling conical vortex of faceted sandy-bronze grit concealing a poised dark-iron scorpion stinger curved inside the dust spiral. Faint muted-green glints shimmer cleanly along the hidden tail tip peering out of the metallic sand funnel.
```

#### 分组：`data/configs/json/skills/equipment_dream_weaver.json`（2 项）

##### 079. `equipment_dream_weaver_invasion` — 梦境入侵
- **状态**：共用图标（当前借用 `mage_sleep_dust`）
- **来源**：`data/configs/json/skills/equipment_dream_weaver.json`（2 AP每日一次，只可选择4格内睡眠敌人，3D8心灵伤害；智力动态DC意志豁免成功减半，正伤害唤醒。）
- **保存路径**：`assets/main/battle/skills/equipment_dream_weaver_invasion.png`
- **自检要点**：暗铁锯齿匕首刺裂深靛梦球并迸发尖刺灵光，突出强行入侵睡梦。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A jagged dark-iron nightmare dagger plunging straight down into a cracked deep-indigo dream orb at center. Spiked violet and cyan psychic wisps erupt violently from the split sphere halves, turning peaceful mist into sharp mental intrusion.
```

##### 080. `equipment_dream_weaver_sleep` — 织梦入眠
- **状态**：共用图标（当前借用 `mage_sleep_dust`）
- **来源**：`data/configs/json/skills/equipment_dream_weaver.json`（1 AP每战2次，4格单敌意志睡眠豁免；失败睡眠120 TU，正伤害醒来；醒后清醒至正常行动结束。）
- **保存路径**：`assets/main/battle/skills/equipment_dream_weaver_sleep.png`
- **自检要点**：新月摇篮、紫罗兰香炉与柔和梦雾，平静入眠感，区别于利刃破梦。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A curved silver-gray crescent cradle woven with delicate deep-indigo silk threads holding a softly glowing violet lotus censer. Pale lavender-blue dream mist swirls gently upward around the balanced emblem, evoking tranquil slumber through restrained magical wisps.
```

#### 分组：`data/configs/json/skills/equipment_earth_warden.json`（4 项）

##### 081. `equipment_earth_fortress` — 山岳堡垒
- **状态**：共用图标（当前借用 `warrior_calm_shield_focus`）
- **来源**：`data/configs/json/skills/equipment_earth_warden.json`（2 AP，每战一次，持续240 TU。自身额外AC+1，2格内友方物理主直接伤害同组固定减伤3，至少留1；其他友方免疫倒地与强制位移。）
- **保存路径**：`assets/main/battle/skills/equipment_earth_fortress.png`
- **自检要点**：厚重山岳垛口造型的巨型石盾矗立，底部锚固稳重，区别于护甲鳞片与裂石巨拳。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A massive monolithic stone-gray tower shield planted upright with jagged mountain-peak battlements, riveted dark-iron crossbars, and heavy anchor brackets along the base. Warm ochre earthlight reinforces the thick lower bastion seams, conveying unyielding defensive weight and steadfast protection.
```

##### 082. `equipment_earth_grasp` — 大地束缚
- **状态**：共用图标（当前借用 `warrior_calm_shield_focus`）
- **来源**：`data/configs/json/skills/equipment_earth_warden.json`（2 AP，每世界日一次，仅山岳堡垒形态可用。自身3格内敌方力量豁免，失败定身60 TU。DC=8+力量调整值+人物等级熟练。）
- **保存路径**：`assets/main/battle/skills/equipment_earth_grasp.png`
- **自检要点**：破土向上紧握的裂石巨拳与赭石裂纹，攻击束缚姿态区别于静止的山岳巨盾。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A craggy gauntleted stone-gray fist erupting upward at a fierce angle, its articulated dark-iron and chiseled rock fingers clenching tightly shut around empty air. Glowing warm ochre fissure lines crackle sharply across the heavy stone knuckles as if seizing prey.
```

##### 083. `equipment_earth_healing_flower` — 治疗之花
- **状态**：共用图标（当前借用 `warrior_calm_shield_focus`）
- **来源**：`data/configs/json/skills/equipment_earth_warden.json`（2 AP，每世界日一次。自身中心1格内存活友方恢复2D8 HP。）
- **保存路径**：`assets/main/battle/skills/equipment_earth_healing_flower.png`
- **自检要点**：石质花瓣绽放的莲花主体与中心暖赭花蕊，柔美生命意象区别于同套盾拳岩甲。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A blooming symmetrical lotus sculpted from faceted stone-gray rock petals and sturdy dark-iron sepals opening upward in calm balance. Nestled inside its carved stone cup rests a glowing warm ochre nectar core radiating delicate golden mineral dust around the inner petals.
```

##### 084. `equipment_earth_stone_skin` — 磐石岩甲
- **状态**：共用图标（当前借用 `warrior_calm_shield_focus`）
- **来源**：`data/configs/json/skills/equipment_earth_warden.json`（1 AP，每世界日一次。获得12临时生命，持续120 TU；保留更强的既有临时生命池。）
- **保存路径**：`assets/main/battle/skills/equipment_earth_stone_skin.png`
- **自检要点**：层叠嵌合的石灰岩甲鳞片核心，缝隙透出赭石矿脉，强调护甲覆盖而非盾牌或花朵。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Interlocking chiseled dark-iron and rough stone-gray armor scales layered tightly into an angular, compact shoulder-guard core. Warm ochre mineral veins pulse steadily along the beveled plate seams and thick stone rivets, forming an immovable, heavy-plated defensive carapace silhouette.
```

#### 分组：`data/configs/json/skills/equipment_earthquake_seer.json`（4 项）

##### 085. `equipment_earthquake_seer_fault` — 裂地
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_earthquake_seer.json`（1 AP裂地：4格单敌力量DC16失败击退2格，每世界日1次，至多大型。）
- **保存路径**：`assets/main/battle/skills/equipment_earthquake_seer_fault.png`
- **自检要点**：两块错动板块与明亮琥珀裂隙将石楔撞飞，突出单向击退感。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Two jagged dark-iron tectonic plates shearing sharply apart diagonally along a bright glowing amber fissure line at center. The violent fault shift launches a faceted silver-iron stone wedge sideways and upward with crisp directional impact force.
```

##### 086. `equipment_earthquake_seer_quake` — 地震踏击
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_earthquake_seer.json`（2 AP，每战1次：4格目标半径2敌方4D6钝击，敏捷DC16成功减半，同次失败倒地60 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_earthquake_seer_quake.png`
- **自检要点**：重甲战靴垂直踏碎石盘并溅起倾斜岩柱，大范围倒地冲击感。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A heavy faceted dark-iron armored boot slamming straight down onto a cracked octagonal silver-gray stone disc at center. Radiating amber-orange impact wedges and tilting faceted rock spires erupt violently outward around the crushing armored heel.
```

##### 087. `equipment_earthquake_seer_stance` — 先知驻足
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_earthquake_seer.json`（2 AP，每世界日1次，120 TU内自己驻足时斩/刺/钝每次伤害减2；元素伤害不减，真实移动使驻足条件失效，来源失效清理。）
- **保存路径**：`assets/main/battle/skills/equipment_earthquake_seer_stance.png`
- **自检要点**：扎根地面的八角石柱与顶部平稳晶棱，静止防御姿态，与另外三招动态破坏区分。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A grounded silver-gray octagonal stone pillar anchored firmly by heavy dark-iron root braces around its wide stepped base. A steady emerald and amber crystal prism gleams calmly atop the solid monolith, projecting unwavering physical stillness and defense.
```

##### 088. `equipment_earthquake_seer_tremor` — 震荡
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_earthquake_seer.json`（2 AP震荡：4格目标半径1敌方3D6钝击，敏捷DC16成功减半，每世界日2次。）
- **保存路径**：`assets/main/battle/skills/equipment_earthquake_seer_tremor.png`
- **自检要点**：同心圆铁石震波向外扩散，紧凑小范围震荡，区别于线性裂地与踏击。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Concentric faceted dark-iron earth rings rippling steadily outward from a glowing amber stone core at center. Sharp silver-gray rock chips lift slightly along the circular shockwave crests, maintaining tight radial symmetry across the compact emblem.
```

#### 分组：`data/configs/json/skills/equipment_eternal_apprentice.json`（15 项）

##### 089. `equipment_eternal_apprentice_copy_arcane_missile` — 临摹·奥术飞弹
- **状态**：共用图标（当前借用 `mage_blur`）
- **来源**：`data/configs/json/skills/equipment_eternal_apprentice.json`（确认消耗一页，获得一次原法术访问权限，300TU内有效；施法仍支付原费用。）
- **保存路径**：`assets/main/battle/skills/equipment_eternal_apprentice_copy_arcane_missile.png`
- **自检要点**：羽笔与折页上方飞出三枚聚拢的紫青奥术飞矢，与单发余烬及晶簇区分。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A silver-tipped ink quill sweeping swiftly across a folded dark-iron folio tab while launching three converging violet and cyan arcane darts. The slender faceted energy bolts fly upward together in a tight, crisp rising fan formation.
```

##### 090. `equipment_eternal_apprentice_copy_blink` — 临摹·闪现术
- **状态**：共用图标（当前借用 `mage_blur`）
- **来源**：`data/configs/json/skills/equipment_eternal_apprentice.json`（确认消耗一页，获得一次原法术访问权限，300TU内有效；施法仍支付原费用。）
- **保存路径**：`assets/main/battle/skills/equipment_eternal_apprentice_copy_blink.png`
- **自检要点**：卷角纸页上方双菱形传送门以紫青折线闪现相连。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Twin offset silver-gray geometric portal diamonds springing cleanly upward from a curled parchment scroll edge at the lower corner. A sharp zig-zagging cyan and violet teleportation arc snaps instantaneously between the two faceted spatial diamonds.
```

##### 091. `equipment_eternal_apprentice_copy_blur` — 临摹·幻身术
- **状态**：共用图标（当前借用 `mage_blur`）
- **来源**：`data/configs/json/skills/equipment_eternal_apprentice.json`（确认消耗一页，获得一次原法术访问权限，300TU内有效；施法仍支付原费用。）
- **保存路径**：`assets/main/battle/skills/equipment_eternal_apprentice_copy_blur.png`
- **自检要点**：羊皮纸角配横向错位重影人像，临摹幻身术，区别于研习版的棱镜书本。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A curved silver-white parchment corner resting beneath a split faceted hooded figure dissolving sideways into overlapping translucent cyan and violet afterimages. Crisp staggered silhouette edges convey shimmering optical misdirection drawn straight from copied study notes.
```

##### 092. `equipment_eternal_apprentice_copy_cinder_bolt` — 临摹·余烬飞弹
- **状态**：共用图标（当前借用 `mage_blur`）
- **来源**：`data/configs/json/skills/equipment_eternal_apprentice.json`（确认消耗一页，获得一次原法术访问权限，300TU内有效；施法仍支付原费用。）
- **保存路径**：`assets/main/battle/skills/equipment_eternal_apprentice_copy_cinder_bolt.png`
- **自检要点**：卷角羊皮纸与钢羽笔绘出橙红余烬飞弹，突出临摹+火焰投射。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A curled silver-edged parchment corner tucked neatly beneath a sleek steel quill nib sketching an active fire spell. A blazing orange-red faceted ember bolt streaks diagonally upward from the wet nib, trailing crisp fiery sparks behind it.
```

##### 093. `equipment_eternal_apprentice_copy_crystal_pike` — 临摹·晶簇突刺
- **状态**：共用图标（当前借用 `mage_blur`）
- **来源**：`data/configs/json/skills/equipment_eternal_apprentice.json`（确认消耗一页，获得一次原法术访问权限，300TU内有效；施法仍支付原费用。）
- **保存路径**：`assets/main/battle/skills/equipment_eternal_apprentice_copy_crystal_pike.png`
- **自检要点**：绘图铁笔与卷轴边角引出向上迸发的冰蓝晶簇尖刺。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A faceted steel drafting stylus angled crisply beside a rolled silver-trimmed scroll edge at the base. A jagged cluster of sharp ice-blue and cyan crystal pikes erupts upward from the sketched center with clean geometric facets.
```

##### 094. `equipment_eternal_apprentice_copy_dispel_magic` — 临摹·解除魔法
- **状态**：共用图标（当前借用 `mage_blur`）
- **来源**：`data/configs/json/skills/equipment_eternal_apprentice.json`（确认消耗一页，获得一次原法术访问权限，300TU内有效；施法仍支付原费用。）
- **保存路径**：`assets/main/battle/skills/equipment_eternal_apprentice_copy_dispel_magic.png`
- **自检要点**：刻刀与羽笔斜斩切断紫青法环，临摹解除魔法，强调切割解构。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A sleek steel scribe knife and silver quill slicing cleanly across a knotted violet and cyan magical ring at center. The severed spell loop splits apart in sharp diagonal motion directly above a crisp curled parchment corner.
```

##### 095. `equipment_eternal_apprentice_experiment_ac` — 稳定实验·防护
- **状态**：共用图标（当前借用 `mage_blur`）
- **来源**：`data/configs/json/skills/equipment_eternal_apprentice.json`（1AP，自身AC+2，持续180TU；与实验其他分支共享每战一次。）
- **保存路径**：`assets/main/battle/skills/equipment_eternal_apprentice_experiment_ac.png`
- **自检要点**：卡尺夹具固定六角铁盾并覆青蓝护盾膜，炼金实验防护分支。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A hexagonal faceted silver-iron shield plate clamped tightly inside an apprentice dark-steel caliper rig at center. A crisp translucent cyan-blue protective ward layer seals cleanly across the beveled metallic face, clearly depicting stabilized armor reinforcement.
```

##### 096. `equipment_eternal_apprentice_experiment_heal` — 稳定实验·恢复
- **状态**：共用图标（当前借用 `mage_blur`）
- **来源**：`data/configs/json/skills/equipment_eternal_apprentice.json`（1AP，自身恢复最大HP20%，向下取整并钳制缺失值；与实验其他分支共享每战一次。）
- **保存路径**：`assets/main/battle/skills/equipment_eternal_apprentice_experiment_heal.png`
- **自检要点**：铁架烧瓶内盛翠绿恢复药液与叶形气泡，炼金实验恢复分支。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A rounded dark-iron alchemical flask seated securely inside a three-pronged silver-steel laboratory stand at center. Calm emerald-green restorative elixir glows brightly within the faceted glass belly, releasing a single steady leaf-shaped luminous bubble rising upward.
```

##### 097. `equipment_eternal_apprentice_experiment_move` — 稳定实验·疾行
- **状态**：共用图标（当前借用 `mage_blur`）
- **来源**：`data/configs/json/skills/equipment_eternal_apprentice.json`（1AP，自身移动容量+2，持续180TU；与实验其他分支共享每战一次。）
- **保存路径**：`assets/main/battle/skills/equipment_eternal_apprentice_experiment_move.png`
- **自检要点**：校准铁环内的银钢翼靴与青蓝气流尾迹，炼金实验疾行分支。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A sleek silver-steel winged heel spur mounted firmly inside a calibrated dark-iron ring at center. Crisp cyan and ice-blue aerodynamic slipstream ribbons curve smoothly backward from the feathered metallic wingtips, emphasizing swift measured propulsion forward.
```

##### 098. `equipment_eternal_apprentice_inspiration` — 智慧闪光
- **状态**：共用图标（当前借用 `mage_blur`）
- **来源**：`data/configs/json/skills/equipment_eternal_apprentice.json`（2AP，4格内可见敌人智力豁免，失败混乱120TU；每日两次。）
- **保存路径**：`assets/main/battle/skills/equipment_eternal_apprentice_inspiration.png`
- **自检要点**：八面体星芒爆出白青电光震碎铁屑，智慧闪光混乱敌意，无书页元素。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A sharp faceted silver octahedron burst radiating blinding white and cyan lightning rays outward from a central luminous star spark. Tiny dark-iron cognitive shards fracture outward around the sudden flash, capturing a jolt of disorienting insight.
```

##### 099. `equipment_eternal_apprentice_read_mp` — 重读旧页
- **状态**：共用图标（当前借用 `mage_blur`）
- **来源**：`data/configs/json/skills/equipment_eternal_apprentice.json`（1AP，自身恢复最大MP20%，向下取整并钳制缺失值；每日一次。）
- **保存路径**：`assets/main/battle/skills/equipment_eternal_apprentice_read_mp.png`
- **自检要点**：旧笔记翻开升起青蓝魔力水滴聚于上方晶滴，回蓝重读意象。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A weathered silver-clasped notebook flipped open at center as luminous cyan-blue mana droplets rise gracefully from its creased pages. The glowing arcane droplets converge neatly into a faceted crystal tear suspended directly above the spine.
```

##### 100. `equipment_eternal_apprentice_shared_reading` — 共同研读
- **状态**：共用图标（当前借用 `mage_blur`）
- **来源**：`data/configs/json/skills/equipment_eternal_apprentice.json`（1AP，自身及2格内至多三名其他存活友方获得30临时生命，持续180TU；其他友方按HP百分比和unit ID排序，每战一次。）
- **保存路径**：`assets/main/battle/skills/equipment_eternal_apprentice_shared_reading.png`
- **自检要点**：三枚小盾徽环绕中心法典以金青光丝相连，群体共读临时生命意象。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Three small faceted silver-gray shield-folios arranged cleanly in a tight protective triad around one central open spellbook. Warm golden and cyan light threads link the central tome smoothly to all three emblems, forming a shared barrier.
```

##### 101. `equipment_eternal_apprentice_study_blink` — 研习·闪现术
- **状态**：共用图标（当前借用 `mage_blur`）
- **来源**：`data/configs/json/skills/equipment_eternal_apprentice.json`（确认消耗一页，获得一次原法术访问权限，300TU内有效；施法仍支付原费用。）
- **保存路径**：`assets/main/battle/skills/equipment_eternal_apprentice_study_blink.png`
- **自检要点**：法典上罗盘透镜触发上下两点瞬移跃迁，区别于临摹版双菱形折线。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An open dark-iron tome bearing a hovering faceted compass lens that projects a sudden upward cyan and violet warp flash. One small spatial node vanishes below while a bright twin node materializes cleanly above the spine.
```

##### 102. `equipment_eternal_apprentice_study_blur` — 研习·幻身术
- **状态**：共用图标（当前借用 `mage_blur`）
- **来源**：`data/configs/json/skills/equipment_eternal_apprentice.json`（确认消耗一页，获得一次原法术访问权限，300TU内有效；施法仍支付原费用。）
- **保存路径**：`assets/main/battle/skills/equipment_eternal_apprentice_study_blur.png`
- **自检要点**：翻开的暗铁法典与中央棱镜折射出三重幻影，研习版明显区别于临摹羊皮纸。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An open dark-iron spellbook framing a suspended faceted crystal prism that refracts a central silver figure into triple shimmering cyan and violet phantom reflections. The heavy hardbound tome anchors the symmetrical optical illusion firmly from below.
```

##### 103. `equipment_eternal_apprentice_study_dispel_magic` — 研习·解除魔法
- **状态**：共用图标（当前借用 `mage_blur`）
- **来源**：`data/configs/json/skills/equipment_eternal_apprentice.json`（确认消耗一页，获得一次原法术访问权限，300TU内有效；施法仍支付原费用。）
- **保存路径**：`assets/main/battle/skills/equipment_eternal_apprentice_study_dispel_magic.png`
- **自检要点**：厚重法典与星盘校准环震碎法术网格，研习解除魔法。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An open silver-bound grimoire topped by an angular dark-iron astrolabe ring shattering a suspended violet spell lattice at center. Crisp white and cyan sparks scatter cleanly outward as the mechanical calibration ring neutralizes the arcane knot.
```

#### 分组：`data/configs/json/skills/equipment_flame_mage.json`（3 项）

##### 104. `equipment_flame_mage_ash_bottle` — 灰烬之瓶
- **状态**：共用图标（当前借用 `mage_fireball`）
- **来源**：`data/configs/json/skills/equipment_flame_mage.json`（2 AP，0 MP，世界日一次。选择6格内落点，半径3格内敌人承受3D10火焰伤害；敏捷DC16成功减半。）
- **保存路径**：`assets/main/battle/skills/equipment_flame_mage_ash_bottle.png`
- **自检要点**：倾斜泼洒的黑铁烧瓶喷出灰烬云与橘红烈焰

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A faceted dark-iron alchemical flask tilted sharply mid-spill, erupting forcefully with churning orange-red fire and billowing silver-gray ash plumes. Glowing incandescent cinder shards spiral tightly around the cracked metallic bottle neck and heavy angular shoulder plates.
```

##### 105. `equipment_flame_mage_origin_burst` — 原点复生爆发
- **状态**：共用图标（当前借用 `mage_fireball`）
- **来源**：`data/configs/json/skills/equipment_flame_mage.json`（复生时以原点为中心，半径3格敌人承受3D6火焰伤害；敏捷DC16成功减半。）
- **保存路径**：`assets/main/battle/skills/equipment_flame_mage_origin_burst.png`
- **自检要点**：中心裂开的火种核心向四周放射爆发橘红焰刺

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A faceted dark-iron phoenix spark-core cracking violently open at center to blast radial spikes of incandescent orange-red flame outward. Sharp silver-gray cinder shards and bright embers shoot symmetrically in all directions from the glowing molten heart.
```

##### 106. `equipment_flame_mage_ring_2_ready` — 回焰准备
- **状态**：共用图标（当前借用 `mage_fireball`）
- **来源**：`data/configs/json/skills/equipment_flame_mage.json`（1 AP，0 MP，每日一次。进入120 TU回焰准备。）
- **保存路径**：`assets/main/battle/skills/equipment_flame_mage_ring_2_ready.png`
- **自检要点**：竖立暗铁印戒外环绕向内回旋收束的橘红火焰环

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An ornate dark-iron signet ring floating upright, encircled by a tight swirling loop of bright orange-red flame. The curling fire tongues spiral inward toward a faceted silver-rimmed ember jewel set cleanly in the heavy metallic band.
```

#### 分组：`data/configs/json/skills/equipment_frost_warden.json`（3 项）

##### 107. `equipment_frost_warden_shelter` — 冰封庇护
- **状态**：共用图标（当前借用 `mage_absolute_zero`）
- **来源**：`data/configs/json/skills/equipment_frost_warden.json`（冰封保护 60 TU；不能行动，结束时恢复 2D8 HP。）
- **保存路径**：`assets/main/battle/skills/equipment_frost_warden_shelter.png`
- **自检要点**：立式半透明冰蓝晶茧包裹静止银甲核心，突出禁锢庇护与结束回血

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A tall translucent faceted ice-blue crystal cocoon encasing a still silver-gray armored knight core. Delicate frost fractures catch crisp white highlights along the angular outer edges while a soft, steady glacial glow mends the protected figure within.
```

##### 108. `gear_set_frost_warden_dragon_breath` — 霜龙吐息
- **状态**：共用图标（当前借用 `mage_absolute_zero`）
- **来源**：`data/configs/json/skills/equipment_frost_warden.json`（1 AP，披覆期间一次。4 格锥形内敌人承受 6D8 寒冷伤害，敏捷豁免 DC 18：成功减半，失败减速 120 TU。）
- **保存路径**：`assets/main/battle/skills/gear_set_frost_warden_dragon_breath.png`
- **自检要点**：侧面张口银龙首向前喷吐宽幅冰蓝寒霜锥，与正面龙盔和冰茧明显区别

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An angular silver-gray dragon head in fierce side profile exhaling a wide, jagged cone of ice-blue frost shards and dense freezing vapor. Razor-sharp glacial needles and dark-iron scale ridges fan forward cleanly from the glowing cold jaws.
```

##### 109. `gear_set_frost_warden_dragon_form` — 霜龙披覆
- **状态**：共用图标（当前借用 `mage_absolute_zero`）
- **来源**：`data/configs/json/skills/equipment_frost_warden.json`（1 AP，每战一次。240 TU 内 AC +2，近战附加寒冷伤害升为 2D6，并可释放一次霜龙吐息。）
- **保存路径**：`assets/main/battle/skills/gear_set_frost_warden_dragon_form.png`
- **自检要点**：带角银铁龙盔与龙鳞护肩组合的冰纹半身护甲，体现披覆形态与加防

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A horned faceted silver-iron dragon helm crest locked tightly over layered dark-iron scale pauldrons. Brilliant ice-blue frost veins glow crisply inside the beveled armor seams, forming an impenetrable draconic vanguard bust edged with pale glacial highlights.
```

#### 分组：`data/configs/json/skills/equipment_golden_butterfly.json`（2 项）

##### 110. `equipment_golden_butterfly_bewilder` — 迷蝶幻觉
- **状态**：共用图标（当前借用 `mage_fear_whisper`）
- **来源**：`data/configs/json/skills/equipment_golden_butterfly.json`（2 AP，6格内一名可见敌人意志（幻术）豁免；失败混乱120 TU，成功全免。与万花牢笼共享每日1次额度。）
- **保存路径**：`assets/main/battle/skills/equipment_golden_butterfly_bewilder.png`
- **自检要点**：不对称碎裂的金白镂空蝶翼散出眩晕螺旋光尘

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An asymmetric pair of ornate faceted gold-and-white filigree butterfly wings fracturing into swirling hypnotic spiral motes around a sleek silver-gray visor. Delicate luminous dust trails scatter in disorienting arcs without obscuring the broken wing profile.
```

##### 111. `equipment_golden_butterfly_phantasmal_cage` — 万花牢笼
- **状态**：共用图标（当前借用 `mage_mirror_image`）
- **来源**：`data/configs/json/skills/equipment_golden_butterfly.json`（2 AP，6格内一名可见敌人意志（幻术）豁免；失败震慑60 TU，自然到期后恐惧60 TU，成功全免。与迷蝶幻觉共享每日1次额度。）
- **保存路径**：`assets/main/battle/skills/equipment_golden_butterfly_phantasmal_cage.png`
- **自检要点**：金色细光柱棱镜牢笼内囚禁着振翅银金蝴蝶

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A tall geometric prism cage woven tightly from slender golden-white light bars enclosing a trapped, fluttering silver-gold butterfly silhouette. Sharp faceted metallic corner posts anchor the glowing illusionary bars cleanly around the quivering sculpted wings.
```

#### 分组：`data/configs/json/skills/equipment_highland_eagle.json`（4 项）

##### 112. `equipment_highland_eagle_ascent` — 振翼登高
- **状态**：共用图标（当前借用 `warrior_jump_slash`）
- **来源**：`data/configs/json/skills/equipment_highland_eagle.json`（每战两次，10体力，首次0 AP、第二次1 AP，最多跳跃4格，冷却40 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_highland_eagle_ascent.png`
- **自检要点**：双翼陡然向上振翅配收拢铁爪与青色气流，突出跳跃登高位移

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A sweeping pair of articulated silver-iron eagle wings thrusting steeply upward above tucked dark-iron talons. Crisp sky-cyan wind trails and subtle pale-gold feather highlights curve beneath the primary blades, capturing an explosive vertical leap into high ground.
```

##### 113. `equipment_highland_eagle_steady` — 稳弦待发
- **状态**：共用图标（当前借用 `warrior_shadow_hide_stance`）
- **来源**：`data/configs/json/skills/equipment_highland_eagle.json`（0 AP，120 TU内下一条合格远程命令的首次攻击检定+2，每战一次。）
- **保存路径**：`assets/main/battle/skills/equipment_highland_eagle_steady.png`
- **自检要点**：拉满弦的暗铁反曲弓与闪光银箭矢，表现稳弦待发与远程加命中

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A braced dark-iron recurve bow stave drawn taut with a gleaming silver broadhead arrow resting squarely along the riser. A crisp golden-cyan pinpoint flare illuminates the faceted arrowhead tip, capturing poised stillness before a lethal ranged shot.
```

##### 114. `equipment_highland_eagle_wind_blade` — 鹰啸风刃
- **状态**：共用图标（当前借用 `mage_memory_spike`）
- **来源**：`data/configs/json/skills/equipment_highland_eagle.json`（2 AP，4格锥形，6D6挥砍，敏捷DC18成功半伤，每日两次。）
- **保存路径**：`assets/main/battle/skills/equipment_highland_eagle_wind_blade.png`
- **自检要点**：三道楔形排列的银铁弯月风刃向前攒射，区别于翅膀和弓箭造型

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A tight wedge of glowing crescent silver-iron wind blades slicing diagonally forward in crisp formation. Luminous sky-cyan gale streaks, pale-gold edge glints, and fine silver air-shear lines trail tightly behind the curved, razor-sharp cutting wings.
```

##### 115. `gear_set_highland_eagle_mark` — 鹰眼锁敌
- **状态**：共用图标（当前借用 `warrior_shadow_hide_stance`）
- **来源**：`data/configs/json/skills/equipment_highland_eagle.json`（0 AP，锁定12格内可观察敌人300 TU，每战一次；观察目标死亡后可手动转标。）
- **保存路径**：`assets/main/battle/skills/gear_set_highland_eagle_mark.png`
- **自检要点**：侧面铁雕鹰首与十字准星融合并亮起金青瞳孔，体现远程锁敌标记

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A sharp faceted silver-iron eagle head carved in side profile and merged seamlessly with a four-pronged dark-iron targeting reticle. A piercing golden-cyan iris glows brightly at the exact center of the metallic crosshairs, locking onto distant prey.
```

#### 分组：`data/configs/json/skills/equipment_iron_bulwark.json`（7 项）

##### 116. `equipment_iron_bulwark_cover` — 斗篷·掩护
- **状态**：共用图标（当前借用 `warrior_crisis_shield_protect`）
- **来源**：`data/configs/json/skills/equipment_iron_bulwark.json`（1 AP，每世界日一次。选择1格内一个其他存活友方，预备至穿戴者下一次正常行动开始；取消目标下一次实际命中的敌方直接攻击及该次命中附带的有害效果。）
- **保存路径**：`assets/main/battle/skills/equipment_iron_bulwark_cover.png`
- **自检要点**：重甲披风环抱掩护小型友方剪影并弹开红刃，掩护主题。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A sweeping dark-iron armored cloak curving protectively around a smaller silver-gray ally silhouette tucked safely at center. A bright gold and white ward arc deflects an incoming jagged crimson blade tip cleanly away from the sheltered figure.
```

##### 117. `equipment_iron_bulwark_fortress_form` — 移动要塞
- **状态**：共用图标（当前借用 `warrior_unbreakable_fortress`）
- **来源**：`data/configs/json/skills/equipment_iron_bulwark.json`（2 AP，每战一次。进入移动要塞300 TU：2格内其他友方AC+1并免疫强制位移与倒地；穿戴者每60 TU第一次合格前方攻击自动保护自身及附近同次受击友方，并获得50%暴击降级。）
- **保存路径**：`assets/main/battle/skills/equipment_iron_bulwark_fortress_form.png`
- **自检要点**：城垛肩堡构成的巨型铁堡垒半身像，化身要塞形态，体量感最强。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A colossal tiered dark-iron citadel torso forged from interlocking armored battlements and heavy silver-steel shoulder bastions at center. A luminous gold and white fortress aura frames the towering iron silhouette cleanly like an unyielding walking keep.
```

##### 118. `equipment_iron_bulwark_hold_ground` — 坚守阵地
- **状态**：共用图标（当前借用 `warrior_calm_shield_focus`）
- **来源**：`data/configs/json/skills/equipment_iron_bulwark.json`（1 AP，自身。预备至下一次自身正常行动开始；下一次来自前方的合格敌方攻击使自身主直接伤害减50%，并使2格内至多3名同次受击友方的主直接伤害减25%。成功保护后冷却120 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_iron_bulwark_hold_ground.png`
- **自检要点**：钉地重盾向前张开半圆金白护罩护住后方三枚友方徽记，区别于移动盾墙。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A wide dark-iron bulwark shield anchored into a spiked floor cleat, projecting a semicircular front-facing gold and white barrier dome. Three compact silver-gray chevron crests shelter tightly behind the grounded shield arc in steady armored formation.
```

##### 119. `equipment_iron_bulwark_raise_guard` — 举铠格挡
- **状态**：共用图标（当前借用 `warrior_calm_shield_focus`）
- **来源**：`data/configs/json/skills/equipment_iron_bulwark.json`（1 AP，自身。预备至下一次自身正常行动开始；自动格挡下一次实际命中的近战主直接攻击，使该伤害减半。每个正常行动周期最多成功一次。）
- **保存路径**：`assets/main/battle/skills/equipment_iron_bulwark_raise_guard.png`
- **自检要点**：斜举鸢盾配重肩甲与盾缘格挡火花，个人举盾迎敌。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A heavy faceted dark-iron kite shield angled sharply forward beside a broad silver-steel pauldron. A bright gold-white deflection spark bursts cleanly off the beveled shield rim as the armored guard braces firmly against melee impact.
```

##### 120. `equipment_iron_bulwark_rally` — 军旗·鼓舞
- **状态**：共用图标（当前借用 `warrior_war_banner`）
- **来源**：`data/configs/json/skills/equipment_iron_bulwark.json`（2 AP，每世界日一次。施放时为3格内全部其他存活友方授予300 TU鼓舞：攻击检定及六类属性豁免+2；离开范围或卸下装备后仍持续到期。）
- **保存路径**：`assets/main/battle/skills/equipment_iron_bulwark_rally.png`
- **自检要点**：矛尖军旗配红金战旗飘扬与金色激励光束，无盾牌，军旗号召。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A tall faceted silver-iron war standard topped with a sharp spearhead finial standing boldly at center. Its heavy crimson and gold armored banner unfurls across the emblem, radiating crisp golden light streaks of battlefield encouragement.
```

##### 121. `equipment_iron_bulwark_sacrifice` — 牺牲
- **状态**：共用图标（当前借用 `warrior_shelter_light`）
- **来源**：`data/configs/json/skills/equipment_iron_bulwark.json`（1 AP，每世界日一次。选择1格内一个其他存活友方，准备为其承担下一次正值外部父伤害包；穿戴者实际损失生命后攻击+2至下一次自身正常行动结束。）
- **保存路径**：`assets/main/battle/skills/equipment_iron_bulwark_sacrifice.png`
- **自检要点**：裂纹胸甲挡在金心前代受红刃，燃起红金反攻灵光，突出牺牲承伤。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A cracked silver-steel chestplate stepping directly before a glowing golden heart core, intercepting jagged crimson blades in its place. A fierce red and gold aura flares boldly outward from the scarred armor plates after absorbing the blow.
```

##### 122. `equipment_iron_bulwark_shield_wall` — 坚守·盾墙号召
- **状态**：共用图标（当前借用 `warrior_shield_wall_aoe`）
- **来源**：`data/configs/json/skills/equipment_iron_bulwark.json`（2 AP，每世界日一次。施放时为3格内全部其他存活友方授予300 TU盾墙：AC+1并免疫推搡；离开范围或卸下装备后仍持续到期。）
- **保存路径**：`assets/main/battle/skills/equipment_iron_bulwark_shield_wall.png`
- **自检要点**：三面塔盾并排扣合形成弧形盾墙，群体列阵防御，区别于单盾。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Three interlocking dark-iron tower shields planted upright side by side in a tight curved bastion wall at center. Riveted silver-steel crossbars bind the heavy armored formation cleanly together beneath a steady gold and white protective glow.
```

#### 分组：`data/configs/json/skills/equipment_jungle_panther.json`（7 项）

##### 123. `equipment_panther_chain_hunt` — 猎豹连猎
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_jungle_panther.json`（每战一次消耗1 AP进入240 TU形态，扑击升级为3/4/4/5D6加非负敏捷；可追击至多两个不同目标。）
- **保存路径**：`assets/main/battle/skills/equipment_panther_chain_hunt.png`
- **自检要点**：交叉猎刃、金色锁链与双目泛翠的豹徽组合，体现连环追猎形态，区别于单体突刺。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Twin crossed faceted silver-gray hunting daggers linked by taut golden chain links behind a sleek angular dark-iron panther crest. Keen emerald eyes flare sharply atop the metallic crest, evoking relentless sequential pursuit and lethal coordination.
```

##### 124. `equipment_panther_claw` — 豹爪击
- **状态**：共用图标（当前借用 `basic_attack`）
- **来源**：`data/configs/json/skills/equipment_jungle_panther.json`（消耗1 AP，对相邻敌人进行近战命中检定，命中造成1D6斩击伤害；每日三次。）
- **保存路径**：`assets/main/battle/skills/equipment_panther_claw.png`
- **自检要点**：四道斜向撕裂的银铁豹爪与翠金斩痕，纯爪击剪影区别于同套豹首、长尾或匕首。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Four curved faceted silver-gray panther claws raking diagonally across the center in a sharp, aggressive predatory swipe. Bright emerald and warm gold energy arcs trail closely behind each razor metallic tip, emphasizing sudden close-range tearing force within a compact silhouette.
```

##### 125. `equipment_panther_followup` — 猎豹追击
- **状态**：共用图标（当前借用 `basic_attack`）
- **来源**：`data/configs/json/skills/equipment_jungle_panther.json`（移动至多2格，使用当前近战武器攻击一个不同目标。）
- **保存路径**：`assets/main/battle/skills/equipment_panther_followup.png`
- **自检要点**：化作前扑猎豹轮廓的银铁矛头与双道加速流光，突出追击冲刺而非回身闪避。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A forward-lunging faceted silver-gray spearhead forged like a streamlined pouncing panther head with swept-back dark-iron ears. Twin bright gold and emerald velocity streaks surge swiftly from its beveled flanks toward an implied forward strike point.
```

##### 126. `equipment_panther_roar` — 豹吼
- **状态**：共用图标（当前借用 `mage_banshee_wail`）
- **来源**：`data/configs/json/skills/equipment_jungle_panther.json`（消耗2 AP，使3格锥形内其他生物进行DC14意志豁免，失败恐惧60 TU；每日一次。）
- **保存路径**：`assets/main/battle/skills/equipment_panther_roar.png`
- **自检要点**：侧脸张口怒吼的暗铁豹头与前方翠金音波，与爪击、尾击和召唤豹灵明显区分。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An angular dark-iron and silver-gray panther skull shown in fierce side profile with hinged jaws snapped wide open in a primal roar. Jagged emerald and bright gold sonic shockwaves burst forward from its metallic fangs in tight, focused concentric arcs.
```

##### 127. `equipment_panther_sidestep` — 掠影回身
- **状态**：共用图标（当前借用 `basic_attack`）
- **来源**：`data/configs/json/skills/equipment_jungle_panther.json`（命中后移动至多2格。）
- **保存路径**：`assets/main/battle/skills/equipment_panther_sidestep.png`
- **自检要点**：绕过豹爪印的急转残影弧线与翠金流光，主打灵巧闪避位移而非直接攻击。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A swift curving silver-gray wind-ribbon weaving cleanly past a faceted dark-iron pawprint in a sharp evasive pivot. Crisp emerald and bright gold afterimage darts flicker briskly along the sweeping arc to convey agile footwork and instant repositioning.
```

##### 128. `equipment_panther_summon` — 召唤豹灵
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_jungle_panther.json`（消耗2 AP，每日一次；在身边2格内合法空格召唤一只豹灵，持续300 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_panther_summon.png`
- **自检要点**：端坐凝聚的翠绿晶灵猎豹全身像与金色项圈纹饰，召唤剪影区别于武器与爪尾。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A proud seated spectral panther sculpted from translucent faceted emerald crystal, dark-iron collar rings, and brushed silver-gray shoulder plates. Delicate golden spirit filigree swirls gently upward around its arched neck and alert ears in a compact summoning pose.
```

##### 129. `equipment_panther_tail` — 豹尾击
- **状态**：共用图标（当前借用 `basic_attack`）
- **来源**：`data/configs/json/skills/equipment_jungle_panther.json`（消耗1 AP，对相邻敌人进行近战命中检定，命中造成1D6钝击伤害并使目标进行DC14敏捷豁免，失败定身60 TU；每日三次。）
- **保存路径**：`assets/main/battle/skills/equipment_panther_tail.png`
- **自检要点**：盘绕甩出的暗铁节鞭豹尾与带刺锤头，曲折鞭状轮廓区别于直刺矛头与爪痕。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A coiled articulated dark-iron whip-tail curving dynamically around a spiked faceted silver-gray mace tip with sharp beveled flanges. Glowing emerald impact sparks and faint gold streaks crackle around the heavy tail-club as it snaps forward to snare and strike.
```

#### 分组：`data/configs/json/skills/equipment_lightbringer.json`（9 项）

##### 130. `equipment_lightbringer_burst` — 圣光爆发
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_lightbringer.json`（每战一次；3格内敌人受6D6光耀伤害，体质豁免成功半伤、失败致盲60 TU；至多四名友方恢复20%最大生命。）
- **保存路径**：`assets/main/battle/skills/equipment_lightbringer_burst.png`
- **自检要点**：八角金星爆发锐利光针，外围环抱柔和弧形光带

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A compact eight-pointed faceted gold starburst exploding outward symmetrically with crisp white-gold light needles from a silver core. Smooth curved healing arcs of soft silver-gold radiance embrace the outer perimeter of the symmetrical burst in clean geometric balance.
```

##### 131. `equipment_lightbringer_burst_exalted` — 圣光爆发·不灭
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_lightbringer.json`（每战一次；3格内敌人受8D6光耀伤害，体质豁免成功半伤、失败致盲60 TU；至多四名友方恢复30%最大生命。）
- **保存路径**：`assets/main/battle/skills/equipment_lightbringer_burst_exalted.png`
- **自检要点**：多层银金冠冕圣十字双环迸发翼状烈阳圣光

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A towering crowned solar-cross sunburst forged in layered silver-gold plates, radiating dense twin rings of blinding white-gold rays and ascending wing-like light plumes. Intricate beveled metal facets catch intense radiance across its grand central crest.
```

##### 132. `equipment_lightbringer_candle_heal` — 续燃
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_lightbringer.json`（每日一次；3格友方恢复35%最大生命，清除恐惧、中毒和致盲；与不灭灯域共享次数。）
- **保存路径**：`assets/main/battle/skills/equipment_lightbringer_candle_heal.png`
- **自检要点**：银金长柄圣烛高燃细长金白烛焰并驱散周遭微雾

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A tall ornate silver-and-gold sanctuary candle burning steadily with an elongated white-gold flame at its wick. Warm luminous halos expand softly around the fluted metallic wax-cup to dissolve faint dark mist clinging near its base.
```

##### 133. `equipment_lightbringer_cleanse` — 护持之光
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_lightbringer.json`（每战一次；清除3格友方恐惧、中毒和致盲。）
- **保存路径**：`assets/main/battle/skills/equipment_lightbringer_cleanse.png`
- **自检要点**：银金鸢盾刻白金十字星，光波正涤去盾缘三缕黑气

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An upright kite-shaped silver-and-gold paladin shield etched squarely at center with a pure white-gold cross-star. Clean radiant ripples wash outward across the beveled metal surface, peeling away three dark curling wisps along its sharp edges.
```

##### 134. `equipment_lightbringer_domain` — 不灭灯域
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_lightbringer.json`（每日一次；建立3格随身领域300 TU，友方DR6、负能量及毒伤减半，恐惧和魅惑豁免+2，圣光压制魔法黑暗。与续燃共享次数。）
- **保存路径**：`assets/main/battle/skills/equipment_lightbringer_domain.png`
- **自检要点**：悬浮金环底座竖起白金光柱穹顶领域抵御外围阴影

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A floating circular golden sanctuary brazier-ring supporting an upright protective dome of glowing white-gold light pillars. The radiant silver-gold colonnade stands firm at center, repelling faint dark-iron shadow curls sharply back from its luminous base.
```

##### 135. `equipment_lightbringer_mass_heal` — 圣光治愈
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_lightbringer.json`（每日一次；2格内至多四名友方恢复20%最大生命并清除恐惧，优先有恐惧者。）
- **保存路径**：`assets/main/battle/skills/equipment_lightbringer_mass_heal.png`
- **自检要点**：银金圣杯底座升起四道拱形金白光带组成穹顶

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Four arched golden-white light ribbons rising symmetrically from an ornate faceted silver-and-gold chalice base to form a domed healing canopy. Soft luminous motes drift gently upward beneath the curved metallic sanctuary arcs in calm harmony.
```

##### 136. `equipment_lightbringer_purification` — 净化之光
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_lightbringer.json`（每日一次；3格锥形敌对亡灵或邪魔受4D8光耀伤害，体质豁免成功半伤，失败致盲60 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_lightbringer_purification.png`
- **自检要点**：金色日矛尖向下扇形喷射锐利光柱击碎暗影碎片

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A broad fan-shaped cone of razor-sharp white-gold rays flaring downward from a heavy faceted golden sun-spear tip. The radiant beam cleanly shatters jagged dark-iron shadow shards scattered beneath its crisp, luminous cutting edge and beveled spearhead.
```

##### 137. `equipment_lightbringer_rescue` — 持灯救护
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_lightbringer.json`（每战两次，冷却60 TU；3格友方恢复25%最大生命，清除恐惧和中毒。）
- **保存路径**：`assets/main/battle/skills/equipment_lightbringer_rescue.png`
- **自检要点**：倾斜悬提的银金提灯向下投射一束聚焦金色救护光柱

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A swinging faceted silver-and-gold hooded lantern tilted cleanly at an angle, casting a focused golden-white rescue beam downward onto a small rising spark. Crisp beveled metallic handle chains and roof vents frame the glowing open-cage sanctuary core.
```

##### 138. `equipment_lightbringer_touch` — 圣光触摸
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_lightbringer.json`（每日3次；1格友方恢复15%最大生命。）
- **保存路径**：`assets/main/battle/skills/equipment_lightbringer_touch.png`
- **自检要点**：前伸张开的银金铠甲手掌托起一枚泪滴状圣光火种

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An open armored silver-and-gold gauntlet hand extended palm-forward, cradling a gentle teardrop spark of warm white-gold light at its center. Clean faceted plate edges catch soft golden highlights around the steady luminous ember without heavy outward rays.
```

#### 分组：`data/configs/json/skills/equipment_nature_warden.json`（3 项）

##### 139. `equipment_nature_warden_bind` — 根须缠绕
- **状态**：共用图标（当前借用 `mage_banshee_wail`）
- **来源**：`data/configs/json/skills/equipment_nature_warden.json`（2 AP，每战1次：4格单敌2D8钝击，意志DC16成功减半，失败束缚60 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_nature_warden_bind.png`
- **自检要点**：绞紧成环的暗铁粗根与翠绿金刺，呈现缠绕绞杀感，区别于单手药草与花冠。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Knotted dark-iron and silver-gray tree roots twisting tightly inward into an interlocking constricting snare with rugged bark facets. Bright emerald sap veins and sharp golden thorns lace cleanly through the tangled coils, radiating firm binding tension.
```

##### 140. `equipment_nature_warden_bloom` — 生命绽放
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_nature_warden.json`（2 AP，每世界日1次：自身周围2格内最多四名友方各恢复10%最大生命，优先生命比例最低者。）
- **保存路径**：`assets/main/battle/skills/equipment_nature_warden_bloom.png`
- **自检要点**：四瓣对称盛放的翠金生命大花与中心金石，群体绽放构图区别于掌心嫩芽。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A symmetrical crown of four wide emerald-veined silver-gray petals unfolding gracefully outward around a faceted golden heart-gem. Radiant emerald healing waves and fine gold sparkles ripple softly from the open blossom in balanced radial harmony.
```

##### 141. `equipment_nature_warden_touch` — 药草萌生
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_nature_warden.json`（1 AP；每日三次，1格友方恢复12%最大生命。）
- **保存路径**：`assets/main/battle/skills/equipment_nature_warden_touch.png`
- **自检要点**：银灰铁手掌托举翠绿新芽与金色孢点，单体抚愈意象区别于多瓣大花与缠绕根须。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A cupped faceted silver-gray and dark-iron armored gauntlet palm gently cradling a freshly sprouted three-leaf emerald herb sprig. Warm golden pollen motes and soft emerald mist drift upward above the unfurling leaves, suggesting calm close-range restorative touch.
```

#### 分组：`data/configs/json/skills/equipment_natures_whisper.json`（8 项）

##### 142. `equipment_natures_whisper_bind` — 精灵缠绕
- **状态**：共用图标（当前借用 `mage_banshee_wail`）
- **来源**：`data/configs/json/skills/equipment_natures_whisper.json`（2 AP；4格内敌人进行意志施术的力量豁免，失败受2D8钝击伤害并束缚60 TU，成功半伤；共享瓶子每日次数。）
- **保存路径**：`assets/main/battle/skills/equipment_natures_whisper_bind.png`
- **自检要点**：带刺铁木荆棘绞成紧绷套索，锋锐束缚感区别于风暴漩涡与根卫面具。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Barbed dark-iron bramble vines coiled tightly into a taut grasping noose around a fractured faceted silver-gray wooden core. Pale emerald thorns and bright golden tension sparks glint sharply along the snapping, twisted metallic vine loops.
```

##### 143. `equipment_natures_whisper_bloom` — 精灵绽放
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_natures_whisper.json`（2 AP；2格内至多四友各恢复10%最大生命，与瓶子其他选项共享每日一次。）
- **保存路径**：`assets/main/battle/skills/equipment_natures_whisper_bloom.png`
- **自检要点**：四朵翠绿森花环绕的敞口银盖药瓶，以环形花冠体现群体治疗，区别于倾倒单束药液。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An uncorked silver-capped crystal essence flask nestled upright inside a radiant ring of four blooming emerald forest blossoms. Fine golden mist petals and soft emerald dew lift outward around the central vessel in balanced harmony.
```

##### 144. `equipment_natures_whisper_heal` — 精灵治愈
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_natures_whisper.json`（2 AP；4格内友方恢复20%最大生命，与瓶子其他选项共享每日一次。）
- **保存路径**：`assets/main/battle/skills/equipment_natures_whisper_heal.png`
- **自检要点**：倾斜倾倒单束翠金药液的修长精灵药瓶，主打单体精准灌注，区别于群花环绕药瓶。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A slender faceted crystal phial fitted with a dark-iron stopper and silver collar, tilted gently downward in a clean diagonal. A single concentrated ribbon of glowing emerald and gold elixir pours smoothly from its narrow lip.
```

##### 145. `equipment_natures_whisper_rite_10` — 万物回响
- **状态**：共用图标（当前借用 `mage_grand_conjuration`）
- **来源**：`data/configs/json/skills/equipment_natures_whisper.json`（3 AP；召唤一只根卫，并在施法处建立固定治疗阵地180 TU，消耗瓶子每日次数。）
- **保存路径**：`assets/main/battle/skills/equipment_natures_whisper_rite_10.png`
- **自检要点**：扎根多层金色阵地环的雕纹根卫图腾柱，兼具召唤与治疗阵地，区别于单独面具。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A carved dark-iron and silver-gray guardian totem pillar planted upright inside concentric golden sanctuary rings. Twin emerald spirit plumes rise from its horned crown while soothing golden-green healing ripples spread neatly across the rooted base.
```

##### 146. `equipment_natures_whisper_rite_8` — 翠绿仪式
- **状态**：共用图标（当前借用 `mage_grand_conjuration`）
- **来源**：`data/configs/json/skills/equipment_natures_whisper.json`（3 AP；召唤一只根卫180 TU，消耗瓶子每日次数。）
- **保存路径**：`assets/main/battle/skills/equipment_natures_whisper_rite_8.png`
- **自检要点**：单层翠绿符环上方悬浮的鹿角根卫面具，简洁召唤仪式区别于带治疗阵地的图腾柱。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A horned dark-iron and carved silver-gray wooden root-guardian mask hovering upright above a single glowing emerald spirit ring. Branching metallic antlers with fine silver bevels curve gracefully upward along both sides, framing twin brightly glowing emerald eye slits.
```

##### 147. `equipment_natures_whisper_spirit_attack` — 根卫拍击
- **状态**：共用图标（当前借用 `basic_attack`）
- **来源**：`data/configs/json/skills/equipment_natures_whisper.json`（2 AP；1格自然武器攻击。）
- **保存路径**：`assets/main/battle/skills/equipment_natures_whisper_spirit_attack.png`
- **自检要点**：重重拍落的巨型铁木树根臂掌与飞溅翠金木屑，近战拍击动作区别于其他法术。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A heavy gnarled treant forearm and thick iron-bark palm plated in faceted dark-iron armor slamming downward in a forceful sweeping arc. Cracked emerald sap streaks and sharp golden wood splinters burst cleanly from the massive striking fist.
```

##### 148. `equipment_natures_whisper_storm` — 精灵风暴
- **状态**：共用图标（当前借用 `mage_banshee_wail`）
- **来源**：`data/configs/json/skills/equipment_natures_whisper.json`（2 AP；4格内敌人进行意志施术的敏捷豁免，失败受2D8闪电伤害，成功半伤；共享瓶子每日次数。）
- **保存路径**：`assets/main/battle/skills/equipment_natures_whisper_storm.png`
- **自检要点**：翠叶旋风卷动金色闪电与中央尖晶，狂暴元素漩涡区别于荆棘套索与阵地柱。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Jagged golden lightning bolts spiraling tightly inside a whirling vortex of emerald leaves and faceted dark-iron wind splinters. A sharp pointed silver-gray crystal anchors the spinning eye of the turbulent storm cleanly within the centered emblem.
```

##### 149. `equipment_natures_whisper_touch` — 药草萌生
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_natures_whisper.json`（1 AP；每日三次，1格友方恢复12%最大生命。）
- **保存路径**：`assets/main/battle/skills/equipment_natures_whisper_touch.png`
- **自检要点**：银色采药弯镰旁萌发的翠绿嫩芽与金露，区别于瓶装药剂与缠绕荆棘。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A curved faceted silver-gray apothecary sickle with a wrapped dark-iron grip resting calmly beside a tender sprouting emerald herb bud. Luminous golden dew droplets cling delicately to the young unfolded leaves, capturing quiet close-range herbal tending.
```

#### 分组：`data/configs/json/skills/equipment_night_bard.json`（4 项）

##### 150. `equipment_night_bard_chime` — 震弦
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_night_bard.json`（1 AP震弦：5格单敌2D6雷鸣，体质DC16成功减半，每世界日2次。）
- **保存路径**：`assets/main/battle/skills/equipment_night_bard_chime.png`
- **自检要点**：绷断震颤的单根银色琴弦与靛金雷鸣波纹，极简线性构图区别于合奏鲁特琴与面具。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A single taut faceted silver-gray harp string snapped into violent diagonal vibration between two dark-iron tuning pegs. Sharp royal indigo and warm gold thunder ripples radiate briskly outward along the quivering metallic chord in crisp contrast.
```

##### 151. `equipment_night_bard_chorus` — 夜幕合奏
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_night_bard.json`（2 AP，每战2次：施放时2格内其他可见友方攻击与豁免各+1，持续120 TU；与终曲同组取最高，不含自己，无人数上限。）
- **保存路径**：`assets/main/battle/skills/equipment_night_bard_chorus.png`
- **自检要点**：银质琴颈、音叉与新月交织的靛金谐波，体现团队合奏增益，区别于哀伤挽歌面具。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A slender faceted silver-gray lute neck paired symmetrically with resonant dark-iron tuning forks beneath a crisp upturned silver crescent moon. Soft royal indigo soundwaves and bright golden harmonic sparks weave gracefully through the aligned metallic instruments.
```

##### 152. `equipment_night_bard_finale` — 终曲鼓舞
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_night_bard.json`（2 AP，每世界日1次：施放时2格内其他可见友方攻击+2、豁免+1，120 TU；替换合奏入口，同组取最高，不含自己，无人数上限，已授予快照离开或卸装不撤销。）
- **保存路径**：`assets/main/battle/skills/equipment_night_bard_finale.png`
- **自检要点**：双翼舒展的桂冠银铁大竖琴与盛大靛金强音光束，终曲华彩区别于前三个乐器。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A grand winged silver-gray and dark-iron lyre raised upright at full resonance, crowned with sculpted golden laurel crests. Sweeping royal indigo and bright gold crescendo beams fan skyward from its taut strings inside a poised emblem.
```

##### 153. `equipment_night_bard_lament` — 挽歌
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_night_bard.json`（2 AP，每战1次：5格目标半径2敌方3D6心灵，意志DC16成功减半，同次失败恐惧60 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_night_bard_lament.png`
- **自检要点**：裂纹流泪的银色戏剧面具与靛紫心灵丝带，哀怨恐惧氛围明显区别于激昂终曲竖琴。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A cracked weeping faceted silver-gray theater mask tilted downward with hollow dark-iron eye sockets and solemn brow ridges. Jagged royal indigo psychic ribbons and fading golden teardrops trail sharply downward from its parted metallic lips.
```

#### 分组：`data/configs/json/skills/equipment_northwind_traveler.json`（9 项）

##### 154. `equipment_northwind_departure` — 出发信号
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_northwind_traveler.json`（1 AP，每战1次。自身及2格内可见友方攻击与豁免+1，持续120 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_northwind_departure.png`
- **自检要点**：银钢猎角向右侧吹出同心冰蓝声波环，出发信号角声意象。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A curved silver-steel hunting horn bound with dark-iron bands angled cleanly outward toward the right at center. Concentric ice-blue and crisp white acoustic shock rings radiate forward from its flared bell like a rallying departure call.
```

##### 155. `equipment_northwind_ice_guard` — 冰晶庇护
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_northwind_traveler.json`（1 AP，每世界日2次。4格内自己或一名可见友方获得其最大生命15%的临时生命与AC+2，持续120 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_northwind_ice_guard.png`
- **自检要点**：六角冰晶穹顶包裹圆盾，静止防护感，区别于风与脚步。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A faceted hexagonal ice-blue crystal dome encasing a compact silver-gray traveler buckler squarely at the emblem center. Sharp silver frost needles rim the geometric ice shell cleanly, sealing the defender inside a crisp protective chill.
```

##### 156. `equipment_northwind_tailwind` — 顺风而行
- **状态**：共用图标（当前借用 `mage_blink`）
- **来源**：`data/configs/json/skills/equipment_northwind_traveler.json`（1 AP，每战1次。准备下一次正常行动，届时额外获得1点移动容量；不补当前移动点，不解除移动锁。）
- **保存路径**：`assets/main/battle/skills/equipment_northwind_tailwind.png`
- **自检要点**：迎风鼓动的旅者披风下摆与羽翼靴刺，顺风蓄势待发感。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A streamlined silver-gray traveler cloak hem billowing sharply forward beside a feathered dark-iron boot spur at center. Curved ice-blue tailwind currents surge briskly behind the angled armored heel, poised to propel the next rapid stride.
```

##### 157. `equipment_northwind_wind_blade` — 风刃
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_northwind_traveler.json`（1 AP，每世界日3次。6格内一名可见敌人承受3D6挥砍伤害，敏捷DC16成功减半。）
- **保存路径**：`assets/main/battle/skills/equipment_northwind_wind_blade.png`
- **自检要点**：弯月形冰银风镰斜劈带出冰蓝风带，纯攻击风刃剪影。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A crescent-shaped razor-thin silver and ice-steel wind scythe slicing cleanly diagonally across the center of the emblem. Swirling pale ice-blue and crisp white gale ribbons trail sharply behind the curved edge, conveying swift cutting wind force.
```

##### 158. `equipment_northwind_wolf_escort` — 冰狼引路
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_northwind_traveler.json`（2 AP，每战1次。4格内一名其他可见友方解除束缚、钉固和缓慢的可净化贡献，并获得120 TU额外移动容量+3；不补当前点，不解除移动锁。）
- **保存路径**：`assets/main/battle/skills/equipment_northwind_wolf_escort.png`
- **自检要点**：银铁狼头侧影引路并震断后方铁索环，冰狼意象唯一。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An angular faceted silver-iron wolf head in crisp forward profile with sharp jaws slightly parted at center. Bright ice-blue frost mist streams backward from its spiked mane, cleanly snapping a dark-iron snare ring behind it.
```

##### 159. `gear_set_northwind_break_free` — 行者脱缚
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_northwind_traveler.json`（1 AP，每战2次。主动解除自身束缚、钉固和缓慢的可净化贡献。）
- **保存路径**：`assets/main/battle/skills/gear_set_northwind_break_free.png`
- **自检要点**：抬腿挣断暗铁脚镣与碎冰枷锁，专注自身脱缚，无狼头无披风。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A rising silver-gray armored greave kicking sharply upward at center as snapped dark-iron ankle chains and shattered frost shackles burst outward. Bright ice-blue frost sparks fly cleanly from the broken heavy steel links, emphasizing sudden agile self-liberation from bindings.
```

##### 160. `gear_set_northwind_following_step` — 余风续步
- **状态**：共用图标（当前借用 `mage_blink`）
- **来源**：`data/configs/json/skills/equipment_northwind_traveler.json`（1 AP，每战2次。选择6格内一名敌人及远离它的正交方向，自身沿直线撤步至多3格；不消耗普通移动点，受阻停止，正常触发地形。）
- **保存路径**：`assets/main/battle/skills/gear_set_northwind_following_step.png`
- **自检要点**：铁靴沿直线风轨后撤并留三道淡影，强调直线撤步。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A single faceted dark-iron boot stepping sharply backward along a straight horizontal ice-blue wind streak running cleanly across center. Three fading silver-blue silhouette trail outlines mark the brisk linear retreat path clearly behind the raised armored heel.
```

##### 161. `gear_set_northwind_freedom` — 自由之风
- **状态**：共用图标（当前借用 `mage_blink`）
- **来源**：`data/configs/json/skills/equipment_northwind_traveler.json`（2 AP，每世界日1次。自己及2格内可见友方解除束缚、钉固和缓慢的可净化贡献，并获得240 TU自由之风：额外移动容量+1，免疫这三种状态与借机攻击；不补当前点，不解除移动锁。）
- **保存路径**：`assets/main/battle/skills/gear_set_northwind_freedom.png`
- **自检要点**：展开的双银鹰翼上方盘旋冰蓝飓风与断链，套装终极自由意象。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Sweeping twin silver-steel eagle pinions unfurling wide above severed dark-iron chains resting broken beneath them at center. Bright ice-blue and crisp white whirlwind currents encircle the soaring wings, projecting boundless unhindered motion without any restraints.
```

##### 162. `gear_set_northwind_step` — 北风闪步
- **状态**：共用图标（当前借用 `mage_blink`）
- **来源**：`data/configs/json/skills/equipment_northwind_traveler.json`（1 AP，每战2次。主动传送至3格内可见、可站立的合法空格；不进行攻击前自动改位。）
- **保存路径**：`assets/main/battle/skills/gear_set_northwind_step.png`
- **自检要点**：连帽旅者身形碎成冰屑并在旁侧闪现凝形，空间瞬移感。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A silver-gray hooded traveler silhouette dissolving into crisp frost-blue wind shards on the left while snapping cleanly into a sharp faceted stance beside it. A bright ice-blue flash bridges the sudden short-range spatial blink across center.
```

#### 分组：`data/configs/json/skills/equipment_pirate_captain.json`（4 项）

##### 163. `equipment_pirate_black_flag` — 黑帆升旗
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_pirate_captain.json`（2 AP，每战一次；240 TU内4格旗域攻击+2、豁免+1，立即发放登船步并将其上限强化至3格。）
- **保存路径**：`assets/main/battle/skills/equipment_pirate_black_flag.png`
- **自检要点**：船桅升起带银骷髅徽的破烂黑帆战旗，环绕红金气场。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A dark-iron ship mast spar hoisting a tattered black and slate triangular pirate pennant bearing a silver skull crest. A bold crimson and gold battle aura halos the fluttering banner cleanly from tall finial to tip.
```

##### 164. `equipment_pirate_boarding_command` — 接舷号令
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_pirate_captain.json`（1 AP，指定6格内敌人；自身及3格内至多三名友军获得180 TU登船步，每战两次，冷却120 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_pirate_boarding_command.png`
- **自检要点**：斜举海盗弯刀伴随三枚红琥珀前冲箭头，群体登船突击号令。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A curved silver-steel pirate cutlass raised boldly forward at an angle alongside three sharp crimson and amber directional arrow wedges surging together. Clean angular metal edges convey decisive boarding charge momentum across the centered emblem.
```

##### 165. `equipment_pirate_flask` — 烈酒壮胆
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_pirate_captain.json`（1 AP，每世界日一次；移除一份可解除恐惧，获得120 TU恐惧豁免+2。）
- **保存路径**：`assets/main/battle/skills/equipment_pirate_flask.png`
- **自检要点**：倾斜扁酒壶泼出琥珀烈酒击散寒惧幽雾，烈酒壮胆唯一造型。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A faceted dark-iron and pewter captain hip flask tilted sharply at center as warm amber-gold spiced rum splashes from its uncorked spout. The bright golden splash cleanly shatters a pale icy dread wisp curling menacingly beside the heavy flask.
```

##### 166. `equipment_pirate_hook` — 接舷钩索
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_pirate_captain.json`（1 AP，4格内力量DC18；失败拉近最多3格，体型上限3；每战两次，冷却60 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_pirate_hook.png`
- **自检要点**：四爪暗铁飞钩带粗铁链斜飞，抓钩拖拽感，区别于刀旗酒壶。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A heavy four-pronged dark-iron boarding grappling hook flying forward diagonally on a taut twisted steel chain at center. Sharp silver barbs glint cleanly along the splayed flukes with a crisp amber friction spark at the ring.
```

#### 分组：`data/configs/json/skills/equipment_plague_doctor.json`（10 项）

##### 167. `equipment_plague_anatomy` — 精确解剖
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_plague_doctor.json`（1 AP，每日3次；相邻敌人受到1D6斩击。）
- **保存路径**：`assets/main/battle/skills/equipment_plague_anatomy.png`
- **自检要点**：交叉的锐利银质手术刀与暗铁卡尺，锋利外科器械剪影区别于缝合针和各种瓶罐。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A razor-edged faceted silver-gray surgical scalpel crossed cleanly over a hinged dark-iron anatomical caliper in tight equilibrium. A crisp metallic glint and fine muted amber edge highlight trace the precision blade tip for deadly surgical accuracy.
```

##### 168. `equipment_plague_culture` — 培养感染
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_plague_doctor.json`（2 AP，对4格内单个可见敌人施加有限感染；与套装感染共享每日一次。）
- **保存路径**：`assets/main/battle/skills/equipment_plague_culture.png`
- **自检要点**：银框放大镜下的铁质培养皿与暗绿菌斑群落，单体培养意象区别于爆裂毒瓶。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A faceted dark-iron petri dish tilted cleanly toward the viewer beneath a silver-rimmed magnifying lens. Inside the shallow metallic basin, a creeping cluster of glowing muted green fungal spores spreads with subtle amber rim highlights.
```

##### 169. `equipment_plague_disinfect` — 消毒雾
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_plague_doctor.json`（2 AP，每日一次；自身2格内至多3友方恢复2D8并净化中毒与本套感染。）
- **保存路径**：`assets/main/battle/skills/equipment_plague_disinfect.png`
- **自检要点**：孔洞风箱香炉喷涌暖琥珀消毒雾驱散绿孢，净化群疗意象区别于毒雾烧瓶。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A perforated dark-iron and brushed silver-gray bellows censer angled slightly upward, puffing bright muted amber purifying mist clouds. Clean golden-amber vapor wisps swirl outward through the emblem, visibly dissolving smaller dark muted green spores nearby.
```

##### 170. `equipment_plague_infection_10` — 瘟疫专精
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_plague_doctor.json`（3 AP，共用烧瓶每日一次；4格可见地格半径2内敌方体质毒素豁免，失败感染120 TU，每60 TU受2D6毒伤。）
- **保存路径**：`assets/main/battle/skills/equipment_plague_infection_10.png`
- **自检要点**：碎裂大口蒸馏瓶爆开浓密暗绿毒云穹顶，狂暴大范围效果明显区别于定向喷射锥瓶。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A shattered wide-mouthed dark-iron plague alembic erupting violently upward into a billowing dome of dense muted green miasma. Swirling toxic clouds and warm muted amber embers expand outward in a heavy, enveloping crown of spreading contagion.
```

##### 171. `equipment_plague_infection_8` — 定向感染
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_plague_doctor.json`（3 AP，共用烧瓶每日一次；4格可见地格半径1内敌方体质毒素豁免，失败感染120 TU，每60 TU受1D6毒伤。）
- **保存路径**：`assets/main/battle/skills/equipment_plague_infection_8.png`
- **自检要点**：前倾尖锥烧瓶喷射窄束定向暗绿毒雾，精准小范围轮廓区别于炸裂的大范围烧瓶。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A pointed conical dark-iron flask angled sharply forward, jetting a narrow focused stream of sizzling muted green toxic vapor. Sharp muted amber spark flecks trace the directional caustic spray tightly toward a single targeted spot.
```

##### 172. `equipment_plague_medical_touch` — 医者之触
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_plague_doctor.json`（1 AP，每日共享3次；相邻存活友方恢复2D6并净化中毒与本套感染。）
- **保存路径**：`assets/main/battle/skills/equipment_plague_medical_touch.png`
- **自检要点**：皮带缠绕的暗铁医者手套二指轻触并放琥珀净光，人体手势区别于所有瓶罐器械。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A sleek dark-iron gauntlet wrapped neatly in silver-gray leather straps with two extended armored fingers gently poised together in a healer gesture. A crisp muted amber cleansing pulse radiates softly outward from the gloved fingertips.
```

##### 173. `equipment_plague_potion_heal` — 药剂·治疗
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_plague_doctor.json`（1 AP，与麻醉共享每日一次；相邻友方恢复2D8。）
- **保存路径**：`assets/main/battle/skills/equipment_plague_potion_heal.png`
- **自检要点**：直立圆腹铁箍药水瓶盛满暖琥珀治疗液，正面饱满轮廓区别于倾倒的麻醉滴瓶。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An upright round-bellied apothecary glass bottle caged in faceted dark-iron straps and sealed with a heavy silver-gray wax cap. Inside the thick vessel body, luminous muted amber restorative draught swirls steadily with soft rising bubbles.
```

##### 174. `equipment_plague_potion_sleep` — 药剂·麻醉
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_plague_doctor.json`（1 AP，与治疗共享每日一次；相邻敌方DC14体质毒素豁免，失败睡眠60 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_plague_potion_sleep.png`
- **自检要点**：倾斜细颈滴瓶滴落沉重暗绿麻醉液滴，配弯月瓶盖暗示睡眠，区别于圆腹治疗瓶。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A tilted narrow-necked dark-iron dropper vial pouring three heavy muted green narcotic droplets downward beneath a silver-gray crescent cap. Faint drowsy green vapor and subtle amber highlights curl lazily around the falling droplets in heavy, quiet stillness.
```

##### 175. `equipment_plague_soothe` — 安抚
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_plague_doctor.json`（2 AP，每日一次；自身2格内至多3友方恢复1D10并净化恐惧。）
- **保存路径**：`assets/main/battle/skills/equipment_plague_soothe.png`
- **自检要点**：铁链悬垂的球形镂空香囊与袅袅暖琥珀熏烟，安神镇定剪影区别于风箱消毒炉。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A spherical faceted silver-gray and dark-iron filigree herb pomander hanging gently from short linked metal chains, softly venting warm muted amber incense spirals. Its calm, balanced, ornate metallic silhouette conveys quiet relief from lingering dread.
```

##### 176. `equipment_plague_stitch` — 缝合
- **状态**：共用图标（当前借用 `warrior_holy_oath_strike`）
- **来源**：`data/configs/json/skills/equipment_plague_doctor.json`（1 AP，每日2次；相邻存活友方恢复2D6。）
- **保存路径**：`assets/main/battle/skills/equipment_plague_stitch.png`
- **自检要点**：弯曲银质缝合针牵引黑线缝合皮革创面，透出微弱琥珀药膏光，区别于手术刀与药瓶。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A curved faceted silver-gray surgical suture needle threading dark-iron cord cleanly through two overlapped iron-trimmed leather flaps. Warm muted amber salve glows neatly along the tight metallic stitches, evoking precise battlefield mending and careful closure.
```

#### 分组：`data/configs/json/skills/equipment_red_fox.json`（2 项）

##### 177. `equipment_red_fox_step` — 狐影步
- **状态**：共用图标（当前借用 `weapon_axe_lunareclipse_eclipse_shadowstep`）
- **来源**：`data/configs/json/skills/equipment_red_fox.json`（1 AP，每战2次，传送至3格内可见合法空位。）
- **保存路径**：`assets/main/battle/skills/equipment_red_fox_step.png`
- **自检要点**：修长银铁狐尾呈游走弧线并在尾端碎散为赤红残影火花，突出瞬移

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A sleek faceted silver-iron and dark-iron fox tail sweeping swiftly through a curved serpentine dash across the emblem center. Its tapered tip dissolves cleanly into sharp crimson spark streaks and angular silver afterimage shards during an instant blink.
```

##### 178. `equipment_red_fox_veil` — 狐隐
- **状态**：共用图标（当前借用 `mage_blur`）
- **来源**：`data/configs/json/skills/equipment_red_fox.json`（1 AP，每战一次获得隐形60 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_red_fox_veil.png`
- **自检要点**：半遮在流动赤红烟纱后的银灰狐狸面具单眼微亮，表现隐形匿踪

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A sharp faceted silver-gray and dark-iron fox mask half-obscured behind curling translucent crimson smoke ribbons across its muzzle. Only one narrow gleaming red slit eye peers silently through the shifting veil of shadow, conveying stealthy invisibility.
```

#### 分组：`data/configs/json/skills/equipment_rune_smith.json`（2 项）

##### 179. `equipment_rune_smith_quake` — 符文震爆
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_rune_smith.json`（2 AP，每战1次：4格目标半径2敌方4D6力场伤害，敏捷DC16成功减半，失败倒地60 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_rune_smith_quake.png`
- **自检要点**：重锤垂直砸裂地面并迸发青色震波与锻橙火星，动态砸击区别于静态符文铁砧。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A massive faceted dark-iron and silver-gray smithing hammer slamming vertically downward onto cracked dark basalt stone plates. Glowing bright cyan shockwave fissures and hot forged orange impact sparks burst cleanly outward around the heavy flat hammerhead.
```

##### 180. `equipment_rune_smith_stance` — 符文铭刻
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_rune_smith.json`（2 AP，每世界日1次，120 TU内自身驻足时斩刺钝每次伤害减2；移动使驻足条件失效，来源失效清理。）
- **保存路径**：`assets/main/battle/skills/equipment_rune_smith_stance.png`
- **自检要点**：铭刻橙青双色符文的八角暗铁砧与立凿，稳固驻足形态区别于俯冲砸地的战锤。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A heavy octagonal dark-iron anvil etched along its beveled flank with a glowing cyan and forged orange protective geometric ward. A sturdy vertical silver-gray forging chisel rests firmly upright atop the flat horn in grounded stance.
```

#### 分组：`data/configs/json/skills/equipment_rusted_gear.json`（8 项）

##### 181. `equipment_rusted_gear_emergency_plating` — 应急装甲
- **状态**：共用图标（当前借用 `warrior_crisis_shield_protect`）
- **来源**：`data/configs/json/skills/equipment_rusted_gear.json`（1 AP；自身获得 16 临时生命，持续 120 TU；每战两次，冷却 120 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_rusted_gear_emergency_plating.png`
- **自检要点**：带铆钉的锈铁护板斜向咬合并迸出橙琥珀焊花，突出应急临时护甲

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Interlocking riveted rusty-iron armor plates snapping tightly together across the emblem center over dark-iron struts. Bright orange-amber weld sparks flare crisply along the bolted diagonal seam as the heavy metallic emergency shell locks into place.
```

##### 182. `equipment_rusted_gear_life_support` — 应急维生
- **状态**：共用图标（当前借用 `warrior_combat_recovery_heal`）
- **来源**：`data/configs/json/skills/equipment_rusted_gear.json`（1 AP；自身恢复 4D8 HP；每世界日两次，冷却 60 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_rusted_gear_life_support.png`
- **自检要点**：立式锈铁黄铜维生罐与冒泡橙液玻璃管，清晰区别于盾牌与武器部件

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An upright brass-and-rusty-iron pressure canister fitted with a thick glass sight tube and coiled dark-iron copper pipes. Warm orange-amber restorative fluid bubbles steadily inside the armored cylinder, venting tiny white steam puffs from an upper valve.
```

##### 183. `equipment_rusted_gear_overdrive` — 不息机心
- **状态**：共用图标（当前借用 `mage_overcharge`）
- **来源**：`data/configs/json/skills/equipment_rusted_gear.json`（十件套：1 AP，消耗 4 压力，每战一次；启动过载 180 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_rusted_gear_overdrive.png`
- **自检要点**：啮合黑锈齿轮包裹炽热橙红涡轮炉心，突出十件套终极机心过载

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An exposed mechanical clockwork heart forged of dark interlocking rusted gears spinning around an incandescent orange-amber furnace core. White-hot sparks and pressurized steam jets radiate cleanly from the central turbine blades in furious perpetual motion.
```

##### 184. `equipment_rusted_gear_pressure_guard` — 压力护板
- **状态**：共用图标（当前借用 `warrior_crisis_shield_protect`）
- **来源**：`data/configs/json/skills/equipment_rusted_gear.json`（1 AP；花费 2 压力。三件套自身获 16 临时生命；五件套可使 3 格内友方获得 24，持续 120 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_rusted_gear_pressure_guard.png`
- **自检要点**：双肋加固弧形锅炉盾牌两侧喷出对称橙色护汽弧，区分于平直应急护板

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A curved rusty-iron boiler-plate buckler reinforced with twin bolted dark-iron ribs across its scarred face. Twin controlled jets of bright orange-amber steam vent symmetrically from its side brass valves to form a protective pressurized defensive arc.
```

##### 185. `equipment_rusted_gear_pressure_vent` — 破城排汽
- **状态**：共用图标（当前借用 `dragon_breath_fire_cone`）
- **来源**：`data/configs/json/skills/equipment_rusted_gear.json`（2 AP；花费 3 压力；所选方向 3 格锥形内敌人受 4D8 火焰，敏捷 DC18 成功半伤。）
- **保存路径**：`assets/main/battle/skills/equipment_rusted_gear_pressure_vent.png`
- **自检要点**：喇叭形锈铁炉口向前倾泻宽幅高温橙焰锥，明确对应排汽锥形火焰

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A wide flared rusty-iron furnace nozzle unleashing a roaring conical blast of pressurized orange-amber flame and glowing cinders forward. Dark soot-stained iron baffles frame the recessed high-pressure aperture as intense mechanical heat ripples cleanly outward.
```

##### 186. `equipment_rusted_gear_prime` — 手动装填
- **状态**：共用图标（当前借用 `equipment_phoenix_rebirth_flame_charge`）
- **来源**：`data/configs/json/skills/equipment_rusted_gear.json`（1 AP；自身压力 +2（最多至 6），冷却 60 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_rusted_gear_prime.png`
- **自检要点**：带辐条的手动铁曲柄带动齿轮压缩活塞橙光，突出手动装填加压

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A heavy spoked rusty-iron hand-crank wheel turning a notched dark-iron gear cog over a sealed brass piston chamber. Glowing orange-amber steam compresses visibly inside the central gauge core as mechanical pressure builds toward peak capacity.
```

##### 187. `equipment_rusted_gear_raven_strike` — 乌鸦啄击
- **状态**：共用图标（当前借用 `warrior_shadow_dagger_throw`）
- **来源**：`data/configs/json/skills/equipment_rusted_gear.json`（1 AP；6 格内可见敌人承受 3D6 穿刺；敏捷 DC18 成功半伤，失败时 AC −1 持续 120 TU；每日三次，冷却 60 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_rusted_gear_raven_strike.png`
- **自检要点**：机械铰链锈铁乌鸦尖喙斜刺俯冲，点明远程穿刺与削甲效果

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A hinged mechanical rusty-iron raven beak lunging sharply downward at a steep diagonal angle. Serrated dark-iron jaw plates and a glowing orange-amber hinge bolt leave a fierce piercing trail of metallic sparks behind the pointed tip.
```

##### 188. `equipment_rusted_gear_steam_boost` — 蒸汽推进
- **状态**：共用图标（当前借用 `warrior_charge_horn`）
- **来源**：`data/configs/json/skills/equipment_rusted_gear.json`（1 AP；花费 1 压力，准备下一次正常行动移动容量 +3；冷却 60 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_rusted_gear_steam_boost.png`
- **自检要点**：带后置喷口的锈铁战靴向后喷射橙色推进气浪，直观表现加移动力

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An articulated rusty-iron armored greave boot fitted with twin rear dark-iron thruster nozzles along the heel. Bright orange-amber exhaust flames and tight pressurized steam rings blast backward, propelling the heavy mechanical boot sharply forward across the emblem.
```

#### 分组：`data/configs/json/skills/equipment_shadow_assassin.json`（10 项）

##### 189. `equipment_shadow_garrote` — 钢丝
- **状态**：共用图标（当前借用 `warrior_shadow_chain`）
- **来源**：`data/configs/json/skills/equipment_shadow_assassin.json`（暗影之匣工具。消耗2 AP，仅可对1格内未察觉自己且当前HP严格低于20%的敌人进行敏捷近战攻击；命中后尝试普通致死。与毒针、烟雾弹共用每日一次。）
- **保存路径**：`assets/main/battle/skills/equipment_shadow_garrote.png`
- **自检要点**：双铁环拉紧的锋利银色绞喉钢丝与中央赤红火花，近身处决工具区别于飞针。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A taut razor-thin silver-gray wire pulled tightly between two faceted dark-iron ring grips, coiled sharply around a bright central crimson spark. The strained metallic assassination loop evokes ruthless close-range execution with a crisp, unmistakable silhouette.
```

##### 190. `equipment_shadow_hide` — 藏锋
- **状态**：共用图标（当前借用 `warrior_shadow_hide_stance`）
- **来源**：`data/configs/json/skills/equipment_shadow_assassin.json`（装备技能。消耗1 AP，在掩体、暗光、黑暗或浓烟中尝试隐匿120 TU；每次正常行动至多尝试一次，失败也消耗本次机会。）
- **保存路径**：`assets/main/battle/skills/equipment_shadow_hide.png`
- **自检要点**：兜帽压低掩面并藏住匕柄的潜伏披风剪影，强调隐匿藏身，区别于长靴或烟雾弹。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A sharp dark-obsidian hooded cowl pulled low over a tucked faceted silver-gray dagger hilt in deep silent concealment. Layered dark-iron cloak folds shelter the lower silhouette completely, rimmed subtly along the edges by faint violet shadow wisps.
```

##### 191. `equipment_shadow_poison_needle` — 毒针
- **状态**：共用图标（当前借用 `mage_generated_force_needle`）
- **来源**：`data/configs/json/skills/equipment_shadow_assassin.json`（暗影之匣工具。消耗1 AP，对4格内一个敌人进行敏捷远程攻击；命中造成2D6毒素伤害，目标体质豁免失败则中毒180 TU。与钢丝、烟雾弹共用每日一次。）
- **保存路径**：`assets/main/battle/skills/equipment_shadow_poison_needle.png`
- **自检要点**：齐射飞驰的暗铁毒针与紫红毒液滴，远程散射剪影区别于绞杀钢丝与烟雾弹。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A tight three-pronged fan of faceted dark-iron throwing needles angled in swift forward flight with grooved silver-gray shafts. Each razor metallic needle tip drips steadily with vivid violet-crimson venom, leaving crisp silver trajectory streaks closely behind.
```

##### 192. `equipment_shadow_presence_veil` — 存在稀释
- **状态**：共用图标（当前借用 `mage_blur`）
- **来源**：`data/configs/json/skills/equipment_shadow_assassin.json`（装备技能。消耗1 AP，持续180 TU；6格内观察者针对自己的感知检定与被动感知-3。每日一次。）
- **保存路径**：`assets/main/battle/skills/equipment_shadow_presence_veil.png`
- **自检要点**：碎裂成半透明黑紫残片的瘦削刺客剪影，体现存在感稀释，区别于实体的收刀入鞘。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A narrow dark-obsidian hooded figure silhouette fracturing vertically into drifting translucent shadow shards and faint swirling violet haze. Subtle crimson rim highlights dissolve smoothly into thin air, blurring the faceted metallic outline completely out of sight.
```

##### 193. `equipment_shadow_silence_field` — 寂静领域
- **状态**：共用图标（当前借用 `mage_silence_orb`）
- **来源**：`data/configs/json/skills/equipment_shadow_assassin.json`（装备技能。消耗1 AP，开启随自身移动的1格消音领域180 TU；领域内所有单位不产生脚步、呼吸和普通武器声线索。每日一次。）
- **保存路径**：`assets/main/battle/skills/equipment_shadow_silence_field.png`
- **自检要点**：被紫红消音同心环包裹的悬浮黑曜石法球与竖直短刃，球形领域区别于脚底水面。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A floating faceted black-obsidian sphere encircled tightly by concentric violet sound-dampening rings and beveled dark-iron bands. A slender silver-gray stiletto points vertically across the quiet orb, hushed gently by a faint crimson core glow pulsing inside.
```

##### 194. `equipment_shadow_silent_step` — 寂静行凶
- **状态**：共用图标（当前借用 `warrior_shadow_rope_step`）
- **来源**：`data/configs/json/skills/equipment_shadow_assassin.json`（装备技能。消耗1 AP，压制自身脚步、呼吸和普通武器声线索，效果在下一次正常行动结束后消失。每日三次。）
- **保存路径**：`assets/main/battle/skills/equipment_shadow_silent_step.png`
- **自检要点**：悬停于绝对静止紫影镜面上的双靴鞋底，无声潜行对比掠影步的裂隙单靴。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Paired dark-obsidian and iron-shod assassin boot soles hovering weightlessly just above an unbroken mirror of dark violet shadow. Not a single ripple or stray crimson spark disturbs the calm metallic surface beneath the poised silent heels.
```

##### 195. `equipment_shadow_smoke_bomb` — 烟雾弹
- **状态**：共用图标（当前借用 `mage_grave_mist`）
- **来源**：`data/configs/json/skills/equipment_shadow_assassin.json`（暗影之匣工具。消耗1 AP，在4格内合法地面格制造半径3格浓烟60 TU。与毒针、钢丝共用每日一次。）
- **保存路径**：`assets/main/battle/skills/equipment_shadow_smoke_bomb.png`
- **自检要点**：裂开喷涌黑紫浓烟与赤红火星的球形烟雾弹，膨大烟云轮廓区别于法球与刀针。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A cracked spherical dark-iron canister bursting open at its riveted seams to vent dense billowing obsidian and deep violet smoke clouds. Bright crimson embers flicker tightly inside the swirling plume within a compact centered metallic silhouette.
```

##### 196. `gear_set_shadow_assassin_form` — 第二十七次寂静
- **状态**：共用图标（当前借用 `warrior_hundred_shadow_final_dance`）
- **来源**：`data/configs/json/skills/equipment_shadow_assassin.json`（套装技能。每战一次，消耗1 AP进入240 TU形态并影遁60 TU；背刺在人物1/5/11/17级起为3/4/5/6D6负能量并加两倍非负敏捷调整值。掠影步降为0 AP；普通移动可穿过单位但不能停在占用格。每次正常行动首次背刺造成HP损失且根命令结束后再影遁60 TU。）
- **保存路径**：`assets/main/battle/skills/gear_set_shadow_assassin_form.png`
- **自检要点**：鬼面黑曜刺客面具配交叉赤刃苦无，终极形态霸气徽记区别于普通潜行工具。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A fierce faceted dark-obsidian demon assassin mask flanked symmetrically by crossed crimson-edged phantom kunai and curling violet shadow blades. Piercing violet-crimson eye slits gleam ominously from beneath the angular metallic brow of the lethal crest.
```

##### 197. `gear_set_shadow_step` — 掠影步
- **状态**：共用图标（当前借用 `weapon_axe_lunareclipse_eclipse_shadowstep`）
- **来源**：`data/configs/json/skills/equipment_shadow_assassin.json`（套装技能。消耗1 AP，闪现至曼哈顿4格内可见合法空位，冷却60 TU且每次正常行动至多一次；第二十七次寂静形态中改为0 AP。）
- **保存路径**：`assets/main/battle/skills/gear_set_shadow_step.png`
- **自检要点**：迈步穿过紫红空间裂隙的黑曜石刺客短靴，瞬间闪现感区别于无波水面的静步双靴。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A sleek dark-obsidian and iron-strapped assassin boot mid-stride stepping straight through a jagged vertical violet-crimson spatial tear. Sharp faceted silver-gray motion shards trail cleanly behind the lifted heel to convey instantaneous shadow blink through dark air.
```

##### 198. `gear_set_shadow_veil` — 收刀入影
- **状态**：共用图标（当前借用 `mage_blur`）
- **来源**：`data/configs/json/skills/equipment_shadow_assassin.json`（套装技能。0 AP，冷却120 TU，立即获得60 TU魔法隐形；已有本组隐形时不可重复施放。）
- **保存路径**：`assets/main/battle/skills/gear_set_shadow_veil.png`
- **自检要点**：入鞘瞬间化作紫影消散的细银刺刃，收刀隐形意象区别于兜帽藏锋与分片隐身。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A slender faceted silver-gray stiletto sliding cleanly into a dark-obsidian scabbard whose lower half dissolves silently into translucent violet shadow mist. A faint crimson glint lingers briefly along the vanishing beveled metallic blade spine in mid-sheathe.
```

#### 分组：`data/configs/json/skills/equipment_silvermoon_ranger.json`（2 项）

##### 199. `equipment_silvermoon_moon_flash` — 月光致盲
- **状态**：共用图标（当前借用 `mage_continual_light`）
- **来源**：`data/configs/json/skills/equipment_silvermoon_ranger.json`（1 AP，每日一次。对6格内敌人造成2D8光耀伤害；体质DC14豁免成功减半，失败则致盲60 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_silvermoon_moon_flash.png`
- **自检要点**：银月中心炸开锐利金白刺芒，强光致盲冲击感，区别于柔和月光。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A radiant silver-white crescent moon exploding outward into sharp needle-like gold and white blinding rays squarely at center. Faceted dark-iron crescent tips frame the dazzling starburst flash directed boldly outward with stark, high-contrast metallic clarity and glare.
```

##### 200. `equipment_silvermoon_moonlight` — 唤月之光
- **状态**：共用图标（当前借用 `mage_continual_light`）
- **来源**：`data/configs/json/skills/equipment_silvermoon_ranger.json`（1 AP，每日一次。在6格内可见落点创造固定的月光区域，照亮半径3格，持续300 TU。月光不会穿过遮光实体。）
- **保存路径**：`assets/main/battle/skills/equipment_silvermoon_moonlight.png`
- **自检要点**：银新月悬于圆形柔光月池上方垂直照亮，区域照明感。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A serene faceted silver crescent moon hovering peacefully above a wide circular pool of pale silver-white and soft ice-blue light at center. Gentle vertical beams descend steadily onto the tranquil illuminated disc resting calmly directly below it.
```

#### 分组：`data/configs/json/skills/equipment_solar_paladin.json`（2 项）

##### 201. `equipment_solar_paladin_guard` — 日冕庇护
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_solar_paladin.json`（1 AP，每世界日1次：4格内自己或一名可见友方获得其最大生命15%的临时生命与AC+2，持续120 TU，来源失效清理。）
- **保存路径**：`assets/main/battle/skills/equipment_solar_paladin_guard.png`
- **自检要点**：弧形半圆日冕金甲盾墙与上方闪耀的白金护盾弧

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A curved semicircular solar-corona shield wall forged from interlocking golden armor plates braced firmly by faceted silver ribs. A bright white-gold protective arc gleams cleanly along the upper beveled crest like a rising defensive halo.
```

##### 202. `equipment_solar_paladin_ray` — 日轮裁决
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_solar_paladin.json`（1 AP，每战1次：6格单敌3D6光辉，敏捷DC16成功减半。）
- **保存路径**：`assets/main/battle/skills/equipment_solar_paladin_ray.png`
- **自检要点**：旋转金色锯齿日轮向下斜射出一道凝聚圣光裁决束

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A spinning toothed golden sun-wheel disk firing a single concentrated white-gold judgment lance straight diagonally downward across the emblem. Faceted silver-gray inner spokes reinforce the glowing solar rim as intense light flares sharply off the beam tip.
```

#### 分组：`data/configs/json/skills/equipment_soul_reaper.json`（1 项）

##### 203. `equipment_soul_reaper_release` — 灵魂释放
- **状态**：共用图标（当前借用 `mage_life_drain`）
- **来源**：`data/configs/json/skills/equipment_soul_reaper.json`（2 AP每日一次，4格内半径1敌人3D6负能；智力动态DC体质豁免，成功减半。）
- **保存路径**：`assets/main/battle/skills/equipment_soul_reaper_release.png`
- **自检要点**：敞开铁栅的暗铁收魂提灯喷涌出螺旋紫靛灵雾，单技能主题鲜明。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A curved dark-iron reaper lantern cage with its slotted metallic grille swinging wide open at the emblem center. Spiraling pale violet and deep-indigo spectral wisps surge outward from the hollow iron core in fluid ethereal motion.
```

#### 分组：`data/configs/json/skills/equipment_star_gazer.json`（1 项）

##### 204. `equipment_star_gazer_cataclysm` — 陨星坠落
- **状态**：共用图标（当前借用 `mage_banshee_wail`）
- **来源**：`data/configs/json/skills/equipment_star_gazer.json`（2 AP每日1次，6格目标点半径1格的敌人受到3D8光耀；敏捷豁免成功半伤。）
- **保存路径**：`assets/main/battle/skills/equipment_star_gazer_cataclysm.png`
- **自检要点**：单颗锯齿银铁陨星拖曳青紫尾焰垂直砸向裂纹落点

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A jagged dark-iron and silver star-shard meteor plummeting steeply downward with a blazing cyan-and-violet plasma wake behind its tail. A small faceted metallic impact ring cracks open brightly beneath the sharp falling celestial rock at the base.
```

#### 分组：`data/configs/json/skills/equipment_star_weaver_11.json`（5 项）

##### 205. `equipment_star_weaver_11_galaxy_gravity` — 银河引力
- **状态**：共用图标（当前借用 `mage_voltage_hook`）
- **来源**：`data/configs/json/skills/equipment_star_weaver_11.json`（2 AP，每世界日三次。8格内一名敌人受到8D8钝击伤害，力量DC22成功减半；失败且存活则被拉近至多3格。）
- **保存路径**：`assets/main/battle/skills/equipment_star_weaver_11_galaxy_gravity.png`
- **自检要点**：暗铁环与紫青星尘构成向心紧缩的旋涡银河引力球

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A dense spiraling galaxy vortex of dark-iron rings and glowing violet-cyan stardust pulling fiercely inward toward a heavy central gravity sphere. Curved faceted silver arcs tighten smoothly around the dark core like crushing orbital bands.
```

##### 206. `equipment_star_weaver_11_meteor_fall` — 流星坠
- **状态**：共用图标（当前借用 `mage_sunflare_bomb`）
- **来源**：`data/configs/json/skills/equipment_star_weaver_11.json`（2 AP，每世界日三次。8格内落点半径2格的敌人受到10D6光耀伤害，敏捷DC22成功减半；失败且存活则倒地120 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_star_weaver_11_meteor_fall.png`
- **自检要点**：三颗错落晶石流星斜向齐坠，拖曳青白与紫星尾

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A cluster of three staggered faceted crystal meteors streaking diagonally downward together in tight parallel formation. Fierce cyan-white and violet starlight tails trail cleanly behind the jagged dark-iron celestial rock cores in crisp dynamic unison.
```

##### 207. `equipment_star_weaver_11_northern_light` — 北极星光
- **状态**：共用图标（当前借用 `priest_aid`）
- **来源**：`data/configs/json/skills/equipment_star_weaver_11.json`（1 AP，每世界日三次。治疗6格内自身或一名存活友方6D8+20生命，并移除恐惧、疯狂与致盲。）
- **保存路径**：`assets/main/battle/skills/equipment_star_weaver_11_northern_light.png`
- **自检要点**：银白四角北极星悬于飘动青紫极光绸带之上

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A sharp four-pointed polar star forged in pale faceted silver hovering steadily above undulating ribbons of glowing cyan-and-violet aurora curtains. Soft luminous star-dust drifts gently upward from the flowing celestial bands toward the bright central star crest.
```

##### 208. `equipment_star_weaver_11_star_step` — 星辰步
- **状态**：共用图标（当前借用 `mage_blink`）
- **来源**：`data/configs/json/skills/equipment_star_weaver_11.json`（1 AP，每世界日三次。瞬移到8格内可见、可站立的空格。）
- **保存路径**：`assets/main/battle/skills/equipment_star_weaver_11_star_step.png`
- **自检要点**：银灰兜帽剪影跨出倾斜紫边裂隙并化作青色星尘

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A stylized silver-gray hooded silhouette mid-stride dissolving into bright cyan star-sparkles as it steps cleanly out of a tilted violet-rimmed portal slit. Crisp geometric facets define the sweeping armored cloak edges and lifted trailing boot heel.
```

##### 209. `equipment_star_weaver_11_starlight_shelter` — 星光庇护
- **状态**：共用图标（当前借用 `priest_aid`）
- **来源**：`data/configs/json/skills/equipment_star_weaver_11.json`（1 AP，每世界日两次。3格内自身与存活友方各获得40临时生命，持续360 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_star_weaver_11_starlight_shelter.png`
- **自检要点**：八角银色星盘骨架交织青紫星光穹顶护罩

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A faceted octagonal silver astrolabe lattice forming a protective arched dome woven from crisp cyan and violet starlight threads. Bright tiny node-stars anchor every sculpted dark-iron and silver intersection cleanly around the balanced, symmetrical celestial shelter.
```

#### 分组：`data/configs/json/skills/equipment_storm_walker.json`（4 项）

##### 210. `equipment_storm_walker_call_lightning` — 引雷
- **状态**：共用图标（当前借用 `mage_chain_lightning`）
- **来源**：`data/configs/json/skills/equipment_storm_walker.json`（2 AP，每世界日一次，仅在雷暴中使用。6 格内一名敌人承受 3D10 雷电伤害；敏捷豁免 DC 16 失败时麻痹 60 TU，成功仍承受全额伤害。）
- **保存路径**：`assets/main/battle/skills/equipment_storm_walker_call_lightning.png`
- **自检要点**：紧凑暗铁雷云劈下一道垂直黄白闪电击爆青色电花

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A single jagged vertical bolt of brilliant yellow-white lightning striking straight down from a compact dark-iron storm cloud cluster. Sharp cyan electrical sparks flare brightly around the pointed ground strike without spilling outside the centered emblem.
```

##### 211. `equipment_storm_walker_storm_bottle` — 释放风暴
- **状态**：共用图标（当前借用 `mage_chain_lightning`）
- **来源**：`data/configs/json/skills/equipment_storm_walker.json`（3 AP，每世界日一次。自身及周围 3 格内所有单位进行力量豁免 DC 16；失败承受 2D10 雷电并倒地 60 TU，成功不受伤害。）
- **保存路径**：`assets/main/battle/skills/equipment_storm_walker_storm_bottle.png`
- **自检要点**：开口银铁风暴瓶竖直喷出青色风旋与分叉黄电弧

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A cracked faceted silver-and-glass storm bottle uncorked upright, erupting forcefully with swirling cyan gale spirals and branching yellow lightning arcs. Heavy dark-iron collar bands and rivets clasp the volatile metallic vessel securely around its base.
```

##### 212. `equipment_storm_walker_tailwind` — 顺风
- **状态**：共用图标（当前借用 `mage_chain_lightning`）
- **来源**：`data/configs/json/skills/equipment_storm_walker.json`（1 AP，每世界日一次。准备下一次自身行动，届时移动容量 +2。）
- **保存路径**：`assets/main/battle/skills/equipment_storm_walker_tailwind.png`
- **自检要点**：一对流线银灰疾风羽伴随青黄气流带水平前冲

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A sweeping pair of sleek silver-gray gale feathers surging forward alongside curved cyan-and-yellow wind ribbons and beveled vanes. Crisp metallic feather barbs convey swift horizontal momentum cleanly across the streamlined, wind-swept emblem without extra clutter.
```

##### 213. `gear_set_storm_walker_avatar` — 风暴化身
- **状态**：共用图标（当前借用 `mage_chain_lightning`）
- **来源**：`data/configs/json/skills/equipment_storm_walker.json`（1 AP，每战一次，持续 240 TU。成熟并补满三层电荷，移动容量 +2；两格内敌人受到 1D6 雷电光环伤害，同一目标每 120 TU 一次。雷暴中攻击与六类属性豁免 +2。）
- **保存路径**：`assets/main/battle/skills/gear_set_storm_walker_avatar.png`
- **自检要点**：银灰风暴骑士头盔与肩甲环绕黄电冠与三枚青色电荷球

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An armored silver-gray storm-knight helm and broad beveled pauldrons wreathed tightly in a crackling crown of bright yellow lightning bolts. Three glowing cyan charge-orbs orbit steadily in clean triangular balance around the dark-iron shoulder plates.
```

#### 分组：`data/configs/json/skills/equipment_thunder_god.json`（2 项）

##### 214. `equipment_thunder_god_cataclysm` — 雷神之怒
- **状态**：共用图标（当前借用 `mage_storm_call`）
- **来源**：`data/configs/json/skills/equipment_thunder_god.json`（2 AP，每世界日1次。选取3格内可见目标格，对其半径1格内的敌人各造成3D8闪电伤害，敏捷豁免成功减半。）
- **保存路径**：`assets/main/battle/skills/equipment_thunder_god_cataclysm.png`
- **自检要点**：暗铁雷鼓劈下三股分叉黄电击碎星芒落点，表现范围雷暴轰击

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A faceted dark-iron thunder drum crowned with crackling cyan arcs, unleashing three forked yellow lightning bolts smashing into a shattered silver-gray impact star below. High-voltage plasma splinters radiate brightly around the violent central strike zone.
```

##### 215. `equipment_thunder_god_pulse` — 召唤雷电
- **状态**：共用图标（当前借用 `mage_thunder_lance`）
- **来源**：`data/configs/json/skills/equipment_thunder_god.json`（1 AP，每战1次。对3格内一名可见敌人造成2D8闪电伤害，敏捷豁免成功减半。）
- **保存路径**：`assets/main/battle/skills/equipment_thunder_god_pulse.png`
- **自检要点**：单道垂直黄青雷枪贯穿暗铁风暴环，突出单体精准落雷

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A single vertical jagged lightning spear forged of bright yellow-cyan plasma striking cleanly downward through a suspended dark-iron storm ring. Sharp silver-gray sparks flare crisply where the concentrated electric bolt pierces the beveled metallic halo.
```

#### 分组：`data/configs/json/skills/equipment_void_walker.json`（12 项）

##### 216. `equipment_void_walker_absorb_spell` — 吞法封印
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_void_walker.json`（1 AP，每世界日一次。准备120 TU；拦截下一个敌方单目标正常主动法术的首个合格主直接伤害包，在护盾与临时生命前吸收最多60点，并将实际吸收值储存120 TU供虚空释能使用。）
- **保存路径**：`assets/main/battle/skills/equipment_void_walker_absorb_spell.png`
- **自检要点**：内凹八角暗铁印盘以品红钩纹向中心吞吸碎裂法术碎片，突出吞法

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A concave octagonal dark-iron seal disc lined with inward-curling magenta rune hooks along its beveled silver rim. Sharp glowing deep-violet energy streams pull a shattered spell shard directly into the sunken abyssal basin at the center.
```

##### 217. `equipment_void_walker_distortion_touch` — 扭曲之触
- **状态**：共用图标（当前借用 `mage_voltage_hook`）
- **来源**：`data/configs/json/skills/equipment_void_walker.json`（1 AP，每世界日三次。对1格内一名可见敌人造成4D8力场伤害，体质DC20成功减半；失败且存活则推离至多2格。）
- **保存路径**：`assets/main/battle/skills/equipment_void_walker_distortion_touch.png`
- **自检要点**：前推的银铁张开手掌震出多层品红空间波纹，体现近身击退力场

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An open silver-iron gauntlet palm thrusting decisively forward as jagged concentric magenta space-ripples warp violently outward from its fingertips. The expanding deep-violet distortion rings visibly shove fractured air shards and dark dust away from the hand.
```

##### 218. `equipment_void_walker_end_void_incarnation` — 结束虚空化身
- **状态**：共用图标（当前借用 `mage_grave_mist`）
- **来源**：`data/configs/json/skills/equipment_void_walker.json`（1 AP。提前结束虚空化身，不返还每日次数；已施加的疯狂仍按自身规则持续。）
- **保存路径**：`assets/main/battle/skills/equipment_void_walker_end_void_incarnation.png`
- **自检要点**：碎裂暗铁光环下坠消散且紫芯熄灭，清晰与开启虚空化身形成反差

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A cracked dark-iron halo collapsing inward as detached silver-gray armor shards drop cleanly downward around a dimming deep-violet core spark. Fading magenta wisps drift gently upward, signaling the deliberate release of an ethereal void form.
```

##### 219. `equipment_void_walker_release_force` — 虚空释能
- **状态**：共用图标（当前借用 `mage_arcane_missile`）
- **来源**：`data/configs/json/skills/equipment_void_walker.json`（1 AP。消耗吞法封印储存的全部力量，对4格内一名可见敌人造成等同储能值的力场伤害；敏捷DC20成功减半。没有储能时不可用。）
- **保存路径**：`assets/main/battle/skills/equipment_void_walker_release_force.png`
- **自检要点**：六角紫晶棱镜裂开向前射出凝实品红射线，对应释放储存力场能量

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A cracking hexagonal deep-violet prism splitting open to fire a tight, razor-sharp beam of pure magenta force energy diagonally forward. Faceted dark-iron emitter fins and silver plates focus the concentrated blast cleanly along one relentless vector.
```

##### 220. `equipment_void_walker_toggle_evasion` — 自动闪步
- **状态**：共用图标（当前借用 `mage_blink`）
- **来源**：`data/configs/json/skills/equipment_void_walker.json`（0 AP。在自己的正常行动中切换虚空闪步自动反应；关闭时不寻找落点或消耗每战次数。）
- **保存路径**：`assets/main/battle/skills/equipment_void_walker_toggle_evasion.png`
- **自检要点**：暗铁与亮紫半明半暗的双弯月环绕菱形开关，清晰表达闪步切换

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Twin curved silver-iron crescent blades orbiting a small central diamond switch, split evenly into a glowing deep-violet active half and a muted dark-iron dormant half. Fine magenta phase sparks highlight the crisp seam of an instant evasion toggle.
```

##### 221. `equipment_void_walker_void_black_hole` — 虚空黑洞
- **状态**：共用图标（当前借用 `mage_gravity_sink`）
- **来源**：`data/configs/json/skills/equipment_void_walker.json`（2 AP，每世界日一次。指定6格内可见地格，半径2格敌人受到6D8力场伤害，敏捷DC20成功减半；失败且存活则向指定中心拉近至多2格。）
- **保存路径**：`assets/main/battle/skills/equipment_void_walker_void_black_hole.png`
- **自检要点**：漆黑引力球体配扭曲紫红吸积盘向内拽拉碎石，表现范围黑洞牵引

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A dense pitch-black void sphere ringed by a violently warped deep-violet and glowing magenta accretion disc. Curved spiral arms drag shattered silver-gray rock splinters and bright dust relentlessly inward toward the collapsing event horizon at the center.
```

##### 222. `equipment_void_walker_void_devour` — 虚空吞噬
- **状态**：共用图标（当前借用 `mage_life_drain`）
- **来源**：`data/configs/json/skills/equipment_void_walker.json`（2 AP，每世界日一次。3格内一名可见敌人进行体质DC20豁免并承受一次4D8吞噬：有法力上限时转移实际法力，否则造成负能量伤害并按实际生命损失恢复生命。）
- **保存路径**：`assets/main/battle/skills/equipment_void_walker_void_devour.png`
- **自检要点**：环形锯齿暗铁虚空巨口向内吞吸螺旋紫红灵流，明确区分噬法印盘

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A circular dark-iron maw formed by interlocking jagged silver void fangs, violently inhaling spiraling streams of pale-violet and magenta essence inward. Fractured luminous energy droplets twist tightly toward the pitch-black abyssal gullet at the emblem center.
```

##### 223. `equipment_void_walker_void_gaze` — 虚空凝视
- **状态**：共用图标（当前借用 `mage_banshee_wail`）
- **来源**：`data/configs/json/skills/equipment_void_walker.json`（2 AP，每世界日一次。4格内一名可见敌人受到6D6力场伤害，意志DC20成功减半；失败且存活则恐惧120 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_void_walker_void_gaze.png`
- **自检要点**：尖锐暗铁假面双目射出刺目品红骇人尖芒，突出凝视造成伤害与恐惧

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An angular dark-iron void helm with twin hollow eye-slits glaring fiercely straight ahead at the viewer. Terrifying magenta gaze spikes lance outward from both glowing sockets, fracturing the surrounding space with cold deep-violet psychic pressure.
```

##### 224. `equipment_void_walker_void_incarnation` — 虚空化身
- **状态**：共用图标（当前借用 `mage_grave_mist`）
- **来源**：`data/configs/json/skills/equipment_void_walker.json`（2 AP，每世界日一次。进入300 TU虚空化身：维持相位权限，免疫合格非魔法物理主直接伤害，12格内识破隐形与隐匿；TU+120与+240各进行意志DC15，失败获得疯狂60 TU。成功自愿传送准备的+30%仅由下一次正常伤害法术消费。）
- **保存路径**：`assets/main/battle/skills/equipment_void_walker_void_incarnation.png`
- **自检要点**：悬浮断片铁甲的无面虚空化身托举品红第三眼圣环，凸显高阶变身

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: An ascendant faceless dark-iron avatar torso framed by floating angular silver shoulder shards and crowned with a radiant magenta third-eye halo. Deep-violet phase light blazes steadily outward from its upright, transcendent astral silhouette in pure stillness.
```

##### 225. `equipment_void_walker_void_step` — 虚空步
- **状态**：共用图标（当前借用 `mage_blink`）
- **来源**：`data/configs/json/skills/equipment_void_walker.json`（1 AP，每战两次。传送到6格内可见、可站立的合法空格。）
- **保存路径**：`assets/main/battle/skills/equipment_void_walker_void_step.png`
- **自检要点**：暗铁战靴迈步穿过竖直紫光裂隙并剥落空间碎片，表现虚空步传送

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A sleek pair of faceted dark-iron boots caught mid-stride stepping cleanly through a narrow vertical glowing deep-violet slit portal. Crisp silver-gray spatial fragments and bright magenta sparks flake away behind the trailing heel as the front armored foot emerges.
```

##### 226. `equipment_void_walker_void_touch` — 虚无之触
- **状态**：共用图标（当前借用 `mage_generated_force_needle`）
- **来源**：`data/configs/json/skills/equipment_void_walker.json`（2 AP，每世界日一次。选择攻击、施法、移动之一；2格内一名可见敌人受到4D10力场伤害，体质DC20成功减半，失败且存活则封锁所选类别60 TU。虚空化身期间升级为6D10、DC22、120 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_void_walker_void_touch.png`
- **自检要点**：针尖铁指刺入缠绕锁链的品红封锁符印，表现封锁攻击施法或移动

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A slender needle-tipped dark-iron gauntlet finger piercing a glowing magenta padlock-sigil wrapped tightly in heavy silver-gray binding chains. Sharp deep-violet force sparks erupt crisply around the sealed point of contact, locking away motion and magic.
```

##### 227. `equipment_void_walker_void_veil` — 无形帷幕
- **状态**：共用图标（当前借用 `mage_blur`）
- **来源**：`data/configs/json/skills/equipment_void_walker.json`（1 AP，每世界日一次。自身获得120 TU普通魔法隐形；攻击会按正式隐形规则解除。）
- **保存路径**：`assets/main/battle/skills/equipment_void_walker_void_veil.png`
- **自检要点**：兜帽斗篷轮廓横向分解为紫红相位条纹而消隐，区分于纯瞬移裂隙

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A draped dark-iron hood and shoulder silhouette dissolving horizontally into banded deep-violet phase lines and translucent magenta shadow ribbons. The upper cowl profile remains crisp while the lower armored form fades smoothly into weightless darkness.
```

#### 分组：`data/configs/json/skills/equipment_void_warden.json`（2 项）

##### 228. `equipment_void_warden_fault` — 虚空斥力
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_void_warden.json`（1 AP，每战2次：4格单敌力量DC16失败击退2格，至多大型。）
- **保存路径**：`assets/main/battle/skills/equipment_void_warden_fault.png`
- **自检要点**：向前猛推击碎空间并释放深紫斥力波的暗铁重拳，击退力场区别于双环折跃。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A heavy faceted dark-iron and silver-gray armored gauntlet thrust forcefully forward against a jagged vertical void fracture. Rippling deep purple repulsion waves blast sharply outward from the open metallic palm to hurl enemies forcefully back.
```

##### 229. `gear_set_void_warden_step` — 虚空折跃
- **状态**：共用图标（当前借用 `mage_blink`）
- **来源**：`data/configs/json/skills/equipment_void_warden.json`（1 AP，每世界日1次：传送至3格内可见且合法的可站立空格。）
- **保存路径**：`assets/main/battle/skills/gear_set_void_warden_step.png`
- **自检要点**：错位悬浮的双层银质裂隙环与深紫奇点裂缝，空间传送意象区别于斥力推掌。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: Two fractured silver-gray and dark-iron portal rings suspended slightly misaligned in midair, bridged cleanly by a piercing deep purple singularity tear. Jagged metallic fragments orbit closely around the narrow vertical dimensional rift in tight equilibrium.
```

#### 分组：`data/configs/json/skills/equipment_wave_walker.json`（4 项）

##### 230. `equipment_wave_walker_blade` — 水刃
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_wave_walker.json`（1 AP水刃：5格单敌2D6寒冷，敏捷DC16成功减半，每世界日2次。）
- **保存路径**：`assets/main/battle/skills/equipment_wave_walker_blade.png`
- **自检要点**：流线型海青水刃边缘带银白浪沫弧光斩击，体现单体水寒斩切

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A sleek curved crescent blade forged of pressurized ocean-cyan water and edged with crisp silver frost foam. Swirling sea-mist trails tightly behind the razor arc as it cleaves cleanly through the center in one decisive stroke.
```

##### 231. `equipment_wave_walker_recede` — 回潮
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_wave_walker.json`（1 AP回潮：4格单敌力量DC16失败拉近2格，每世界日1次，至多大型。）
- **保存路径**：`assets/main/battle/skills/equipment_wave_walker_recede.png`
- **自检要点**：铁锚倒钩卷动回拉的海青暗流旋涡向内拖拽，突出回潮拉近目标

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A heavy hooked dark-iron anchor-barb wrapped in a curling ocean-cyan undertow spiral pulling forcefully back toward the center. Frothing silver-gray wave tendrils yank steadily inward along the taut metallic curve of the jagged iron hook.
```

##### 232. `equipment_wave_walker_surge` — 翻浪
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_wave_walker.json`（2 AP，每战1次：4格目标半径1敌方3D6钝击，敏捷DC16成功减半；另独立力量DC16失败倒地60 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_wave_walker_surge.png`
- **自检要点**：银海印上垂直喷涌的螺旋海青激浪柱，表现以目标为圆心的翻浪震倒

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A tall erupting whirlpool column of ocean-cyan water bursting swiftly upward from a faceted silver-iron sea-sigil base. Churning liquid crests toss sharp white foam droplets and cool spray outward in a violent, swirling vertical upheaval.
```

##### 233. `equipment_wave_walker_tidal_wave` — 海潮冲击
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_wave_walker.json`（2 AP，每世界日1次：3格锥形敌方4D6钝击，力量DC16成功减半，同次失败倒地60 TU。）
- **保存路径**：`assets/main/battle/skills/equipment_wave_walker_tidal_wave.png`
- **自检要点**：高耸前卷的海青巨浪墙带银灰浪尖斜向拍击，突出扇形海潮冲击

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A massive forward-curling ocean-cyan tsunami wall studded with jagged silver-gray crest spikes crashing diagonally across the emblem center. Frothing pale-blue undertow curls tightly beneath the towering wave front with unstoppable, crushing hydrodynamic weight and force.
```

#### 分组：`data/configs/json/skills/equipment_white_raven.json`（4 项）

##### 234. `equipment_white_raven_flock` — 群鸦护送
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_white_raven.json`（2 AP，每战1次：施放时2格内可见友方含自己获得120 TU移动容量+1及借机免疫，与安全传信同组取最高，不补当前移动点；来源失效撤销。）
- **保存路径**：`assets/main/battle/skills/equipment_white_raven_flock.png`
- **自检要点**：白银渡鸦紧密编队飞行并环绕冰青护航气流，群体护送感明显区别于单翼或单卷轴。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A tight diamond formation of faceted white-silver ravens flying swiftly forward together with sleek metallic wings swept cleanly back. Interconnected frost-cyan slipstream ribbons weave crisply around the coordinated flock like a protective silver-rimmed escorting crest.
```

##### 235. `equipment_white_raven_safe_passage` — 安全传信
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_white_raven.json`（1 AP，每战2次：自己获得120 TU移动容量+1及借机免疫，不补当前移动点；来源失效撤销。）
- **保存路径**：`assets/main/battle/skills/equipment_white_raven_safe_passage.png`
- **自检要点**：带翼白银信使卷轴滑过两支偏折铁矛，表现单体安全传信与免借机，区别于群鸦编队。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A slender winged white-silver messenger scroll glowing softly with frost-cyan light, gliding smoothly past two deflected dark-iron spear tips. Clean icy air streams curve safely around the protected metallic scroll clasp without snagging on obstacles.
```

##### 236. `equipment_white_raven_sight` — 识隐
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_white_raven.json`（1 AP识隐：4格内识破隐形120 TU，每世界日1次，仍遵守个人观察和作用线；生效时不可重复。）
- **保存路径**：`assets/main/battle/skills/equipment_white_raven_sight.png`
- **自检要点**：白银羽眉簇拥的锐利寒瞳与冰青侦测光束，反隐侦查意象区别于翅膀与信使卷轴。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A piercing faceted white-silver raven eye framed cleanly by layered frost-cyan and dark-iron metallic feather brows. A sharp luminous cyan detection beam projects straight outward from the cold crystalline ice pupil in focused, unwavering vigilance.
```

##### 237. `equipment_white_raven_step` — 鸦步
- **状态**：共用图标（当前借用 `mage_blink`）
- **来源**：`data/configs/json/skills/equipment_white_raven.json`（移动容量+1；1 AP鸦步传送至3格内可见合法空格，每战2次。）
- **保存路径**：`assets/main/battle/skills/equipment_white_raven_step.png`
- **自检要点**：单只白银鸦翼斜穿冰青裂隙并飘落寒羽，传送瞬移感区别于单眼、单卷轴与群鸦。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A single sleek white-silver raven wing slicing cleanly through a crystalline frost-cyan rift with sharp faceted metallic feather blades. Drifting ice-rimmed feathers trail swiftly behind the sweeping silver pinion in crisp, rapid diagonal upward motion.
```

#### 分组：`data/configs/json/skills/equipment_wind_whisperer.json`（4 项）

##### 238. `equipment_wind_whisperer_blade` — 风刃
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_wind_whisperer.json`（1 AP风刃：6格单敌2D6斩击，敏捷DC16成功减半，每世界日2次。）
- **保存路径**：`assets/main/battle/skills/equipment_wind_whisperer_blade.png`
- **自检要点**：细长银风匕首斜切青绿微风带，轻巧单体斩击，区别于北风弯镰。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A slender silver-steel curved wind dagger slicing cleanly diagonally across a crisp pale cyan-green zephyr ribbon squarely at center. The nimble single-edge metallic blade silhouette emphasizes swift precision cutting strikes without any heavy storm clutter around it.
```

##### 239. `equipment_wind_whisperer_gale` — 贯空风刃
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_wind_whisperer.json`（2 AP，4格直线敌方4D6斩击，敏捷DC16成功减半，每战1次。）
- **保存路径**：`assets/main/battle/skills/equipment_wind_whisperer_gale.png`
- **自检要点**：银尖风枪裹紧螺旋气旋直线贯空突刺，直线穿透感。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A piercing needle-like silver-steel spearhead encased tightly inside a helical cyan and white wind vortex shooting straight forward. Sharp aerodynamic fins along the whirling wind spiral emphasize long-range linear penetration squarely across the dark-iron emblem center.
```

##### 240. `equipment_wind_whisperer_gust` — 驱风
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_wind_whisperer.json`（1 AP驱风：4格单敌力量DC16失败击退2格，每世界日1次，至多大型。）
- **保存路径**：`assets/main/battle/skills/equipment_wind_whisperer_gust.png`
- **自检要点**：喇叭状铁旋风口水平喷出推进风环，单向吹飞击退感。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A flared dark-iron spiral horn funneling a forceful horizontal blast of pale cyan and white gale rings outward across center. Compact curved shockwave arcs push steadily forward to shove targets backward in a crisp, focused directional burst.
```

##### 241. `equipment_wind_whisperer_tailwind` — 顺风领域
- **状态**：共用图标（当前借用 `mage_magic_shield`）
- **来源**：`data/configs/json/skills/equipment_wind_whisperer.json`（2 AP，每战1次：施放时2格内可见友方含自己获得120 TU顺风，移动容量+1、借机免疫；不补当前移动点，来源失效撤销。）
- **保存路径**：`assets/main/battle/skills/equipment_wind_whisperer_tailwind.png`
- **自检要点**：圆形罗盘风域内三枚羽箭徽随青翠顺风滑翔，群体增益领域。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A broad circular silver-gray compass aura swirling smoothly with horizontal cyan and emerald wind streams right across center. Three sleek faceted chevron-wing emblems glide effortlessly forward together inside the uplifting aerodynamic current with clean metallic grace.
```

#### 分组：`data/configs/json/skills/warrior_01.json`（1 项）

##### 242. `warrior_battle_recovery_v2` — 战斗回复
- **状态**：共用图标（当前借用 `warrior_battle_recovery`）
- **来源**：`data/configs/json/skills/warrior_01.json`（集中意志恢复自身生命。）
- **保存路径**：`assets/main/battle/skills/warrior_battle_recovery_v2.png`
- **自检要点**：坚固银铁先锋盾徽嵌立剑柄并迸发暖红金生机弧光，升级重装战士自愈感

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A fortified faceted silver-iron vanguard shield-crest split vertically down the center by an upright dark-iron broadsword hilt. Warm crimson-gold vitality pulses and upward flame-like vigor arcs radiate crisply from the armored heart, symbolizing battle-hardened martial recovery.
```

#### 分组：`data/configs/json/skills/warrior_15.json`（1 项）

##### 243. `warrior_war_cry_v2` — 战吼
- **状态**：共用图标（当前借用 `warrior_war_cry`）
- **来源**：`data/configs/json/skills/warrior_15.json`（鼓舞周围友军，提升攻击力。）
- **保存路径**：`assets/main/battle/skills/warrior_war_cry_v2.png`
- **自检要点**：怒吼张颌的角盔战徽向外迸发锐利红银音波弧，凶猛战吼气势区别于其他普通技能。

```text
Use case: stylized-concept. Asset type: ONE individual square RPG skill icon. Match the project's crisp fantasy ability symbols: bold charcoal-black contours, simple angular faceted shading, silver-gray main materials, restrained bright magic accents. One clear large centered emblem, 70 percent canvas occupancy, at least 15 percent completely empty padding on ALL FOUR sides; EVERY tip and particle must end inside this padded area, readable silhouette at 48 pixels. Square 1024x1024 composition. The entire background MUST be one perfectly flat solid warm ivory color (#F3F1EB), including all negative spaces. No checkerboard, transparency grid, texture, scenery, frame, UI, letters, text, numbers, captions, watermark or photographic detail. Subject: A fierce horned faceted silver-gray war-helm facing slightly sideward with its angular dark-iron visor jaw roaring wide open. Sharp crimson and bright silver sonic shockwave arcs radiate fiercely outward from the screaming metallic helm crest.
```

---

## 五、素材落盘后的接入清单（供后续集成阶段使用）

当上述 243 个 PNG 全部（或分批）落盘至 `assets/main/battle/skills/<skill_id>.png` 后：
1. 在对应的 **51 个**技能 JSON 中将对应技能的 `"icon_id"` 补写/更新为各自的 `"<skill_id>"`（涉及 48 个 `equipment_*.json`、`racial_rabbit_leap.json`、`warrior_01.json`、`warrior_15.json`）。
2. 在 `data/configs/engine_assets/engine_asset_catalog.tres` 中注册新落盘的 `TextureEntry_<skill_id>`（以及对应的 `ext_resource`、`texture_assets` 数组项与 `load_steps`）。
3. 运行 `dotnet build magic.csproj` 与内容/技能图标校验回归测试，确认 `SkillIconAssetCatalogValidator` 全部通过。
