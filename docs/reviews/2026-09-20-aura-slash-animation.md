# 斗气斩动画交付记录

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

日期：2026-09-20。目标为 `warrior_aura_slash`，保留共享工作区其他动画和战斗改动。

## 结果

正式命令已接入四向引刃聚气、挥剑、离刃月牙、命中碎光与收势。结果分别覆盖落空、暴击、护盾吸收、屏障阻挡及击倒；取消会恢复已结算的最终状态。接触快照更新后立即重投影当前动作帧，避免出现一帧待机姿势。动画制作工具中可选择“斗气斩”。

生产技能 JSON 仅新增 `animation_profile_id: aura_slash`。正式规则原先是 `melee` + `current_weapon`，实际距离随当前武器；配置 `range_value: 3` 并不意味着普通短兵器能攻击三格。未修改这个机制。原生回放中的远距样例使用攻击距离为三格的测试武器投影，相邻距离与四向另外验证。

战士四向 36 个动作资源新增刃口元数据，PNG 保持原样。其他外观保留其既有攻击帧；没有刃口标定时使用身体前方短光迹。音频复用既有重击素材，通过新增 catalog ID 借用。

## 执行证据

- `dotnet build magic.csproj --no-restore`：最终构建 exit=0，0 警告、0 错误。
- `run_aura_slash_presentation_regression.cs`：最终 headless 专项 PASS，外层退出码 0，`failures=0`、`legacy_debt=0`。包含 15 个正常/分支场景、接触前后取消、费用不足拒绝、预览回拖；覆盖四向、近距、扩展武器距离、高差、锁向、等级费用及相邻单位不受穿透伤害。
- 动画预览、攻击图集、engine asset catalog、既有射击（精准/钉射/破甲箭）四个相关 runner 全部 PASS，各自外层退出码 0，生命周期报告无失败。
- 最终原生 1280×720/Vulkan 运行相同斗气斩专项：PASS、进程 exit=0、生命周期 failures=0、legacy_debt=0。检查引刃、离刃、接触及收势序列，包含正向、背向、高差与结果反馈。
- 局部 `git diff --check`、新增源码空白/冲突标记检查、相关 JSON 解析和素材生成脚本语法检查通过。

日志：最终斗气斩专项（历史文件：`docs/reviews/evidence/2026-09-20-aura-slash/regression-final.log`）、相关专项（历史文件：`docs/reviews/evidence/2026-09-20-aura-slash/related-regressions.log`）。首次测试夹具将一格武器放在三格外，合法性检查拒绝；修正夹具的武器距离后通过，未以修改生产射程规避该限制。

## 原生画面

- 原速回放（历史文件：`docs/reviews/evidence/2026-09-20-aura-slash/aura-slash-native.mp4`）
- 半速回放（历史文件：`docs/reviews/evidence/2026-09-20-aura-slash/aura-slash-half-speed.mp4`）
- 近距离斩波（历史文件：`docs/reviews/evidence/2026-09-20-aura-slash/native-final/hit_East_015.png`）
- 背向与高差（历史文件：`docs/reviews/evidence/2026-09-20-aura-slash/native-final/hit_North_015.png`）
- 接触飘字（历史文件：`docs/reviews/evidence/2026-09-20-aura-slash/native-final/hit_East_019.png`）
- 护盾反馈（历史文件：`docs/reviews/evidence/2026-09-20-aura-slash/native-final/shield_East_020.png`）

回放由最终原生截图序列按固定表现时钟编码，增加首尾静止帧便于观看；没有录制声音。这些是正式渲染路径的受控夹具，不是自然游玩 E2E。未执行全量常规回归、4K 验收或远程 CI。

实现说明见 [斗气斩表现](../design/ui/aura_slash_presentation.md)。
