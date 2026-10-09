# 十项技能规范化与独立动画验收（2026-10-04）

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

本批恰好处理骨寒术、生命虹吸、幻牢术、束缚印、灵魂囚笼、缓时术、奥术炮台、晶盾守卫、余烬灵、霜灵。每项都有独立的 PresentationPlayer、Effect 和 shader；六项单体仅复用既有冻结事实、飘字和清理基类，四项地格法术分别实现既有表现接口。

## 规范化结果

- 生产 JSON 补齐明确的动画配置、地格表现枚举、当前熟练度默认值和真实等级说明；严格导入、校验、不可变定义、正式分派与预览入口已接通。
- 与本任务开始时的文件副本比较，恰好10个技能条目变化；其他条目保持原样。10项原有 `effect_defs`、`level_overrides`、伤害、射程、消耗、状态规则、成长和熟练度语义均保持。
- 修正旧文本宣称但配置没有实现的回血、定身、封锁反击、取消位移、禁疗、禁复活等效果。四项地格法术的炮座、守卫、火灵和冰灵均是一次释放的短暂视觉形象，没有新增持续召唤或重复攻击。
- 地格说明明确单格→十字1格→十字2格的等级范围，以及伤害豁免与状态豁免的独立判定。单体继续走已有命中、未命中和屏障规则。
- 没有新增状态类型、存档字段或兼容分支。

详细机制见[当前设计说明](../design/battle/skills/spectral_ten_normalization.md)。任务基线差分与57个相关源文件散列见task-delta.patch（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/task-delta.patch`）和source-manifest.json（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/source-manifest.json`）。基线来自本任务开始时的共享工作区，包含既有未提交变更，不等同于 Git HEAD。

## 动作与媒体

| 技能 | 主体与运动 | 原生动画 | 分阶段画面 |
| --- | --- | --- | --- |
| 骨寒术 | 苍白骨指攀升、收扣，冥雾散落 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/bone_chill.gif`） | 六帧（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/bone_chill-motion.png`） |
| 生命虹吸 | 红紫丝带内收、花蕊脉动 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/life_drain.gif`） | 六帧（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/life_drain-motion.png`） |
| 幻牢术 | 多层幻幕错位折合，再剥离 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/phantom_cage.gif`） | 六帧（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/phantom_cage-motion.png`） |
| 束缚印 | 非闭合笔画书写、金痕压印、墨迹燃散 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/seal_of_binding.gif`） | 六帧（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/seal_of_binding-motion.png`） |
| 灵魂囚笼 | 竖向魂丝升起笼冠，锁扣泄光 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/soul_cage.gif`） | 六帧（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/soul_cage-motion.png`） |
| 缓时术 | 琥珀钟摆、停顿残影、追赶消散 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/time_dilate.gif`） | 六帧（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/time_dilate-motion.png`） |
| 奥术炮台 | 三脚炮座装配、矿晶炮芯压缩震发、拆散 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/arcane_turret.gif`） | 六帧（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/arcane_turret-motion.png`） |
| 晶盾守卫 | 透光晶盾站起、重盾压地、棱片沉降 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/crystal_sentinel.gif`） | 六帧（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/crystal_sentinel-motion.png`） |
| 余烬灵 | 火舌与卷尾游动、俯冲爆燃、暖光火屑 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/ember_wisp.gif`） | 六帧（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/ember_wisp-motion.png`） |
| 霜灵 | 柔弧翼与冷丝螺旋、合翼冷闪、晶尘下落 | GIF（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/frost_sprite.gif`） | 六帧（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/frost_sprite-motion.png`） |

十项实际原生样片总览（历史媒体文件：`docs/reviews/evidence/2026-10-04-spectral-ten/overview.png`）

媒体为生产播放器在原生 Godot 制作场景中按局部时间30 fps取样。原始棋盘纹理1208×665，预览窗口1600×900；GIF等比缩至960像素宽，无音频，保持近似正常时长（GIF时间粒度为10 ms）。它们使用可控样例事实，固定伤害用于检查画面，并非实际伤害数值演示。`peak`文件取总时长55%的代表帧，不表示所有技能的最大亮度。来源、帧数与时长见media-index.json（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/media-index.json`）。

已目视检查预备、主体形成、接触和消散阶段。初次原生验收发现晶盾轮廓自交导致 triangulation 错误，已改为固定顺序的六点轮廓；同时补齐四项地格材质载体 UV，并重做束缚印笔画、火灵火舌、霜灵柔翼及炮台/晶盾的材质层次。修订后5项原生预览退出码0，无绘制或 shader 错误。

## 执行证据

正式命令最终完成108个单体场景和68个地格场景，均PASS、退出码0，无绘制、shader或生命周期错误。地格矩阵的0级夹具原先会移除等级值，已改为显式保留0级并断言等级存在；重新编译后完整补跑68个场景通过。

| 检查 | 结果与证据 |
| --- | --- |
| 最终源代码编译 | PASS，退出0，0警告/0错误；build-final-fixture.log（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/build-final-fixture.log`） |
| 10项生产定义、0–7级说明与数据 | PASS，退出0；normalization.log（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/normalization.log`） |
| 骨寒减疗、叠层、目标排除 | PASS，退出0；bone-mechanics.log（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/bone-mechanics.log`） |
| 单体冻结表现捕获 | PASS，退出0；capture-contract.log（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/capture-contract.log`） |
| skills schema与当前导出器一致 | PASS，退出0；skills-schema-exact.log（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/skills-schema-exact.log`） |
| 生产技能目录导入往返 | PASS，退出0；round-trip.log（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/round-trip.log`） |
| 全内容离线严格验证 | PASS，退出0；offline-content.log（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/offline-content.log`） |
| 制作预览66种结果 | 首轮66种逻辑断言PASS，但晶盾绘制错误导致首轮整体不验收；修订后重跑变化的5项31种结果，PASS、退出0且无渲染错误，其余5项35种未改；首轮（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/preview-native.log`）、修订复验（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/preview-native-revised.log`） |
| 6项单体正式命令 | 108场景PASS，退出0，无渲染错误，生命周期失败0；unit-native.log（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/unit-native.log`） |
| 4项地格正式命令 | 修正0级夹具后68场景PASS，退出0，无渲染错误，生命周期失败0；ground-native-final.log（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/ground-native-final.log`） |

预览覆盖独立分派、材质生效、伤害/未命中/暴击/豁免/护盾/击倒/屏障/失败的适用分支、前后定位和临时资源释放。正式场景另从生产命令经过结算、冻结表现事实进入真实战斗面板，检查方向、近远距离、地形高度、接触时飘字与HP、战斗时间暂停、消耗只付一次及取消清理。

已检查全部10项近距、最远射程和高差的正式接触画面。保留1280×720原图，例如骨寒高差（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/formal/bone_chill-height-contact.png`）、晶盾高差（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/formal/crystal_sentinel-height-contact.png`）、霜灵高差（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/formal/frost_sprite-height-contact.png`）；同目录包含其余7项。所有格位仍使用各自冻结高度，主体和飘字未被画面边缘裁切。

广域 `run_content_json_schema_export_regression.cs` 退出1：`workspace fileMatch should consume registered domain origins`。当前工作区已有另一项 `origins` 注册，但 `magic.code-workspace` 缺少关联；二者均未被本批修改。保留这个可复现的外部失败，不把广域检查报告为通过；本批修改的 skills schema独立校验及实际内容导入均通过。失败日志（历史文件：`docs/reviews/evidence/2026-10-04-spectral-ten/schema-check.log`）

本记录证明受控原生渲染与所列回归；未执行完整常规套件、自然玩家流程、战斗模拟、4K或远程CI。动画声音使用已有音效资源，本批视觉差异由各自形体、动作、时序和材质承担。
