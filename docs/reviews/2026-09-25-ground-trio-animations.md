# 2026-09-25 三项地面技能动画验收

本次为原先没有动画预设的 `mage_obsidian_shards`、`mage_rime_burst`、`mage_sandstorm` 接入正式动画。三项生产技能 JSON 与本次编辑前快照逐对象比较，除 `ground_presentation_style`、`animation_profile_id` 外完全一致。

## 最终画面

- 黑曜石碎群：斜向推进的不规则黑玻璃碎刃，分面、断口纹理、软阴影和落地砂屑；材质绑定局部坐标。
- 冻雾爆：浅层体积冷雾、冷白受光边缘、灰青雾卷、凝霜与细冰粒。
- 沙暴术：局部椭球密度与地图坐标噪声结合的低矮暖色卷尘，独立细砂、碎砾层及五段风噪音效。

三项均消费已经提交的地面范围、高度、屏障和目标结果。只对允许格创建范围效果，按棋盘深度排序，不生成持续地形或额外伤害。实际展示穿刺 / 寒冰 / 斩击，以及正式 `marked` / `slow`；没有把描述中的额外割裂或致盲写入玩法。

已检查原生蓄势、接触、恢复画面及高低地形截图，保留人物、血条与字幕可读性。早期过细几何碎片、平面雾和沙层三角化问题已修正，以下链接只展示最终捕获。

## 执行证据

全部日志及连续帧保存在工作区的 [`tmp/animation_trio_20260925`](../../tmp/animation_trio_20260925/)；这些是本机临时验收产物。

| 检查 | 结果 | 日志 |
|---|---|---|
| `dotnet build magic.csproj` | 退出 0，0 警告、0 错误 | [build-volume.log](../../tmp/animation_trio_20260925/build-volume.log) |
| 黑曜石原生 16 场景 | PASS，退出 0，生命周期失败 0 | [obsidian-final.log](../../tmp/animation_trio_20260925/obsidian-final.log) |
| 黑曜石最后局部材质修正后的四向重录 | PASS，退出 0，生命周期失败 0 | [obsidian-material-final.log](../../tmp/animation_trio_20260925/obsidian-material-final.log) |
| 冻雾最终原生 16 场景 | PASS，退出 0，生命周期失败 0 | [rime-volume.log](../../tmp/animation_trio_20260925/rime-volume.log) |
| 沙暴最终原生 16 场景 | PASS，退出 0，生命周期失败 0 | [sandstorm-material-final.log](../../tmp/animation_trio_20260925/sandstorm-material-final.log) |
| 动画预览专项回归 `MAGIC_ANIMATION_PREVIEW_NEW_SKILLS_ONLY=1` | PASS，退出 0，生命周期失败 0；包括三项新动画的六种结果及前后 seek | [preview-final.log](../../tmp/animation_trio_20260925/preview-final.log) |
| skills schema 导出及一致性检查 | 仅增加三个样式枚举值 | [schema-check.log](../../tmp/animation_trio_20260925/schema-check.log) |

每项原生 16 场景包括四向，以及低等级、近距离、远距离、高低地形、豁免、护盾、击倒、屏障、中断、接触前取消、接触后取消、长帧。检查正式命令到生产棋盘 / 播放器的事实、接触时生命同步、状态反馈、TU 门控、终态与清理。最终原生及预览日志未发现 renderer / script error。

验证范围为 **1280×720 受控原生场景**，不等同于自然玩家旅程、4K、性能基准或完整回归套件。本次没有运行完整套件。初次 editor import 退出 0，但旧任务留下的四个动画 WebP 被 Godot 静态图片导入器报解码错误；新音频已正常导入，该历史产物问题不计作干净的全局导入结果。

## 正常速度录制

[查看三项动图合集](../../tmp/animation_trio_20260925/index.html)。每帧来自生产棋盘原生截图，播放器每次推进 0.025 秒；GIF 交替 20 / 30 毫秒，保持正常速度。GIF 采用共享调色板压缩，未改变地形、对象或特效形态。

- [黑曜石碎群：1.97 秒](../../tmp/animation_trio_20260925/obsidian_shards.gif)
- [冻雾爆：2.07 秒](../../tmp/animation_trio_20260925/rime_burst.gif)
- [沙暴术：2.42 秒](../../tmp/animation_trio_20260925/sandstorm.gif)

实现细节见 [黑曜石](../design/ui/obsidian_shards_presentation.md)、[冻雾](../design/ui/rime_burst_presentation.md)、[沙暴](../design/ui/sandstorm_presentation.md)。
