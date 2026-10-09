# 十项方向技能：原生动画与规范化证据

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

2026-10-04，Godot 4.6.2 C#，1280×720、Forward+。正式技能命令通过冻结事实进入生产棋盘和各自播放器；这是隔离存档内的受控场景，不是自然玩家旅程。

## 动画

十项接触阶段（历史媒体文件：`docs/reviews/evidence/2026-10-04-directional-ten/media/ten-skills-contact-sheet.jpg`）

正常速度动画总览（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/media/ten-skills-motion.gif`）。单项 MP4 40 FPS；GIF 每两帧采样一次、20 FPS 正常播放，不足两帧的尾帧取 30 ms，最多多出 5 ms。都来自每步 0.025 秒的原生捕获，媒体无音轨。完整帧数和时长见 媒体记录（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/media-metadata.json`）。短动作在总览中完成后保持末帧。

| 技能 | 视觉身份 | MP4 | GIF |
| --- | --- | --- | --- |
| 电网术 | 暴蓝电弧横向编织、断丝闪流 | 视频（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/media/arc_net.mp4`） | 动图（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/media/arc_net.gif`） |
| 地裂线 | 琥珀裂隙、错位岩片与落尘 | 视频（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/media/fault_line.mp4`） | 动图（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/media/fault_line.gif`） |
| 炎枪术 | 长焰贯刺、火星烧蚀 | 视频（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/media/flame_spear.mp4`） | 动图（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/media/flame_spear.gif`） |
| 冰棱穿刺 | 青白晶棱生长、折射碎晶 | 视频（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/media/glacier_edge.mp4`） | 动图（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/media/glacier_edge.gif`） |
| 相位射线 | 紫白薄束、错位重影与分频剥离 | 视频（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/media/phase_beam.mp4`） | 动图（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/media/phase_beam.gif`） |
| 魂锁术 | 绿黑幽焰、断续链扣收束 | 视频（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/media/soul_chain.mp4`） | 动图（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/media/soul_chain.gif`） |
| 乱心波 | 紫红精神丝带、错位波纹 | 视频（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/media/confusion_wave.mp4`） | 动图（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/media/confusion_wave.gif`） |
| 棱镜喷射 | 饱和七彩折射束、棱彩晶尘 | 视频（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/media/prism_spray.mp4`） | 动图（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/media/prism_spray.gif`） |
| 灼流波 | 贴地橙红火浪、火舌余烬 | 视频（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/media/scorch_wave.mp4`） | 动图（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/media/scorch_wave.gif`） |
| 雪幕致盲 | 冰蓝斜向雪帘、背光雪粒 | 视频（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/media/snowblind.mp4`） | 动图（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/media/snowblind.gif`） |

历史 `keyframes/<skill>/` 曾保存东向起手、行程、接触、收势，其他三方向接触，以及近距、远距与高差画面；完整逐帧原始图当时位于 `.tmp/directional-ten-20261004/native/`。这些临时媒体现已按 2026-10-10 规范清理，路径只用于说明当时的验收材料。

## 验证

- 构建（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/logs/build-final.log`）：退出 0，零警告、零错误。
- 技能规范（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/logs/run_directional_ten_normalization_regression.log`）、目录导入（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/logs/run_skill_json_directory_round_trip_regression.log`）、canonical JSON（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/logs/run_skill_canonical_json_schema_regression.log`）、Schema 导出回归（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/logs/schema-export-regression.log`） 均 PASS，退出 0。
- 制作预览（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/logs/run_battle_animation_preview_regression.log`）：十类独立播放器、实际 shader 引用、六类结果、前后定位及资源释放，PASS，退出 0。
- 原生完整批次（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/logs/native.log`）：160 场景 PASS，退出 0；每项包含四方向、低等级、近距、远距、高差、豁免、护盾、击杀、屏障、打断、接触前后取消、长帧。
- 最终补验：棱镜（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/logs/final-mage_prism_spray.log`）、魂锁（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/logs/final-mage_soul_chain.log`）、雪幕（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/logs/final-mage_snowblind.log`）、乱心（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/logs/final-mage_confusion_wave.log`），各 16 场景 PASS、退出 0。补验覆盖后续材质修正和显式无攻击检定检查；雪幕日志及截图来自正确引用独立雪幕 shader 后的运行。
- 上述成功记录均无渲染、shader 或生命周期错误。开发中曾修复冰晶非法多边形、材质 UV 缺失、雪幕引用错误及预览豁免标注错误；早期失败输出不作为验收结果。
- 内容快照比较（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/content-audit.json`）：恰好十个条目改变，效果、等级窗口及玩法数值保持。最终源码 SHA256（历史文件：`docs/reviews/evidence/2026-10-04-directional-ten/source-sha256.json`） 用于标识交付版本；完整批次之后改过的路径由对应补验覆盖。

范围和实际规则见 [规范化文档](../design/battle/skills/directional_ten_normalization.md)。未执行全量常规套件、4K、自然流程、性能或数值平衡测试。

