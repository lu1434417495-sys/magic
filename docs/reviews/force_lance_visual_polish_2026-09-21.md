# 力场矛画面美化验收记录

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

2026-09-21，接续首次动画制作。本轮仅调整呈现和截图采集，技能规则、数值、命中事实与逐段结算时点不变。

## 画面变化

- 矛头改为半透明叶形轮廓，青白细芯配蓝紫外层，替换原先的三角线框。
- 聚形环与内收粒子跟随法杖施法点；释放后保留既有冻结轨迹。
- 矛身加入流动能量丝、束缚环、渐淡拖尾和少量碎光。
- 命中采用短促穿刺与椭圆压力波，护盾使用闭合冷色波环，阻挡使用前侧弧面与向后碎光，落空使用擦过的细丝。
- 接触特效改用普通透明混合，缩短并降低角色闪光，减少连续贯穿时的遮挡。

## 本轮验证

| 检查 | 结果 |
| --- | --- |
| 最终 C# 构建 | `dotnet build magic.csproj --no-restore --nologo`，退出 0，0 警告 / 0 错误 |
| 原生专项场景 | `run_force_lance_presentation_regression.cs`，1280×720，Vulkan / Forward+，PASS，退出 0，lifecycle failures=0 |
| 画面检查 | 四方向起手、飞行、接触与收势；护盾、落空和屏障停止关键帧 |

专项场景执行四向贯穿、第二段落空、护盾、暴击、击倒后继续、友方停止、屏障停止、范围终点、近距、远距、高差，以及接触前后取消；保留逐段生命同步、不重复扣除资源和最终清理断言。本轮未重复运行首次交付中的独立规则与通用预览 runner，未运行全量常规回归。

## 原生证据

- 四方向 GIF（历史文件：`docs/reviews/evidence/2026-09-21-force-lance/polish/force_lance_native.gif`）
- 1280×720 / 60 fps MP4（历史文件：`docs/reviews/evidence/2026-09-21-force-lance/polish/force_lance_native.mp4`）
- 贯穿（历史文件：`docs/reviews/evidence/2026-09-21-force-lance/polish/West_038.png`）、护盾（历史文件：`docs/reviews/evidence/2026-09-21-force-lance/polish/shield_East_contact_1.png`）、落空消散（历史文件：`docs/reviews/evidence/2026-09-21-force-lance/polish/miss_second_East_terminal_06.png`）、屏障停止（历史文件：`docs/reviews/evidence/2026-09-21-force-lance/polish/barrier_stop_East_terminal_06.png`）
- 本轮原生日志（历史文件：`docs/reviews/evidence/2026-09-21-force-lance/native-polish.log`）

视频由原生场景以固定 60 fps 推进并截图后合成，方向切换处加入短暂停留。GIF 为 20 fps / 960×540，动作速度不变。证据使用正式战斗呈现路径和受控命令场景，不代表自然玩家旅程或 4K 验证；主观美术评价仍由用户决定。
