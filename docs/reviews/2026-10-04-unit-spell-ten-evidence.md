# 十项单体法术规范化与动画验收 · 2026-10-04

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

已落地十项生产技能，按现有系统修正说明并绑定独立动画。伤害、命中加值、射程、消耗、冷却、状态、等级窗、熟练度曲线和属性成长值保持原值。逐字段对比结果见 content-preservation.json（历史文件：`docs/reviews/evidence/2026-10-04-unit-spell-ten/content-preservation.json`），原始选中条目保存在 content-before.json（历史文件：`docs/reviews/evidence/2026-10-04-unit-spell-ten/content-before.json`）。实现说明见 [unit_spell_ten_normalization.md](../design/battle/skills/unit_spell_ten_normalization.md)。

## 动画与录像

每项有独立 `PresentationPlayer`、`Effect` 和 shader，分别编写姿势、轮廓、轨迹、接触与收尾。共享基类只处理冻结事实、结果字幕、人物快照、资源和取消清理。动画不重新判定命中、伤害、状态或位移。

本页原曾提供视频画廊（历史文件：`docs/reviews/evidence/2026-10-04-unit-spell-ten/gallery.html`）和下表对应的正常速度 MP4；表内现只保留历史文件标识。素材全部来自生产棋盘的原生渲染，1280×720，固定步进 0.025 秒按 40 FPS 编码，无音轨；GIF 为 640×360、20 FPS。十段 MP4 当时均完整解码通过，合计 692 个连续帧；另有 230 张四向/距离/高差阶段图。元数据记录为 media-report.json（历史文件：`docs/reviews/evidence/2026-10-04-unit-spell-ten/media-report.json`）。

| 技能 / 视频 | 独立运动身份 | 样本时长 |
| --- | --- | --- |
| 烬痕烙印（历史文件：`docs/reviews/evidence/2026-10-04-unit-spell-ten/ashen_mark.mp4`） | 分段烙印合拢、热裂纹与炭火碎屑 | 1.375秒 |
| 冥火术（历史文件：`docs/reviews/evidence/2026-10-04-unit-spell-ten/black_flame.mp4`） | 贴地紫黑幽焰、卷烟上升与回吸 | 2.225秒 |
| 巨岩投射（历史文件：`docs/reviews/evidence/2026-10-04-unit-spell-ten/boulder_throw.mp4`） | 不对称重岩旋转抛射、地影与碎石 | 2.175秒 |
| 余烬飞弹（历史文件：`docs/reviews/evidence/2026-10-04-unit-spell-ten/cinder_bolt.mp4`） | 短起手、橙白细长彗核、湍流尾迹与弯曲火瓣 | 0.575秒 |
| 导电印记（历史文件：`docs/reviews/evidence/2026-10-04-unit-spell-ten/conductive_mark.mp4`） | 黄紫双丝缝合、符光与分枝放电 | 1.225秒 |
| 寒锁术（历史文件：`docs/reviews/evidence/2026-10-04-unit-spell-ten/cryo_lock.mp4`） | 双冰链延伸夹合、锁身冰环和低位冷光 | 1.625秒 |
| 地脉束缚（历史文件：`docs/reviews/evidence/2026-10-04-unit-spell-ten/earthen_grasp.mp4`） | 贴地裂隙、实心分节岩指升起并握合 | 2.050秒 |
| 以太牵引（历史文件：`docs/reviews/evidence/2026-10-04-unit-spell-ten/ether_pull.mp4`） | 连续编织丝索、收紧结与力场波，不移动目标 | 1.425秒 |
| 惊惧耳语（历史文件：`docs/reviews/evidence/2026-10-04-unit-spell-ten/fear_whisper.mp4`） | 离散口影飞行簇、头部短声波，不使用连续牵引索 | 2.125秒 |
| 冰牢术（历史文件：`docs/reviews/evidence/2026-10-04-unit-spell-ten/glacial_prison.mp4`） | 高冰板顺序合围、折射裂面与冷雾 | 2.500秒 |

时长属于东向、4格距离的受控样本，不是所有距离下的固定播放时长。阶段拼图位于 `phase-sheets/`；未改绘的源帧位于 `native/<profile>/`。

## 执行证据

| 检查 | 结果 | 日志 |
| --- | --- | --- |
| `dotnet build magic.csproj` | 退出0，0警告、0错误 | build.log（历史文件：`docs/reviews/evidence/2026-10-04-unit-spell-ten/build.log`） |
| 十项生产定义与0–7级文本/数值/成长规范 | PASS，退出0 | normalization.log（历史文件：`docs/reviews/evidence/2026-10-04-unit-spell-ten/normalization.log`） |
| 全技能JSON目录往返导入 | PASS，退出0 | directory-import.log（历史文件：`docs/reviews/evidence/2026-10-04-unit-spell-ten/directory-import.log`） |
| 单体法术冻结事实与资格边界 | PASS，退出0 | capture.log（历史文件：`docs/reviews/evidence/2026-10-04-unit-spell-ten/capture.log`） |
| 十项×七结果的制作预览、前后定位、资源释放 | 70场，PASS，退出0 | editor-preview.log（历史文件：`docs/reviews/evidence/2026-10-04-unit-spell-ten/editor-preview.log`） |
| 最终正式命令原生矩阵 | 180场，PASS，退出0 | verify.log（历史文件：`docs/reviews/evidence/2026-10-04-unit-spell-ten/verify.log`） |
| 余烬飞弹修复后重录 | 18场，PASS，退出0 | native-mage_cinder_bolt.log（历史文件：`docs/reviews/evidence/2026-10-04-unit-spell-ten/native-mage_cinder_bolt.log`） |
| 冰牢术修复后重录 | 18场，PASS，退出0 | native-mage_glacial_prison.log（历史文件：`docs/reviews/evidence/2026-10-04-unit-spell-ten/native-mage_glacial_prison.log`） |

上述 Godot 成功运行均以生命周期报告 `requested=0 effective=0 failures=0 duplicates=0 legacy_debt=0` 正常退出。原生渲染环境为 Godot 4.6.2 Mono、Vulkan Forward+、NVIDIA GeForce RTX 5090 D v2。

正式矩阵每项包含：东/西/北/南正常命中，以及0级、3级、近距离、最远距离、高差、未命中、暴击、护盾、击倒、屏障、真实扰咒中断、接触前取消、接触后取消和10秒长帧，共18场。验证了费用只支付一次、接触前后HP切换、字幕状态来自实际结果、表现期间TU不推进、取消恢复终态及临时节点清理。全量路径有精确180场断言；取消分支有实际执行取消的断言；0级夹具有显式等级存在性和数值断言。

## 发现与修复

- 初次180场结束时退出1，唯一断言失败来自0级夹具：`SetKnownSkillLevelTyped` 默认删除0级条目，已学会的技能因而回退1级。改用既有 `preserveZero: true` 并增加等级断言；没有改变生产规则。初始失败保留在 native-initial-fixture-failure.log（历史文件：`docs/reviews/evidence/2026-10-04-unit-spell-ten/native-initial-fixture-failure.log`）；`native.log` 也是初次运行，不代表最终验收。
- 预览最初把所有未命中路径硬限定为前向超过半格，与两项独立的较短过靶路径不符；修正为前向越过且总偏移超过0.4格，并保持各项实际参数。
- 原生画面复核后修整了冥火的尖三角轮廓、巨岩切面、细杆状岩手、寒锁矩形冰片以及耳语连续牵引感。
- 余烬彗核缺面定位为 `sin(π)` 浮点负误差进入分数次幂产生 `NaN`；输入钳制后真实多边形恢复，重新检查了中段飞行主体和四向样本。
- 冰牢 shader 的横板缺少横向限幅，导致贯穿载体的蓝线；按目标笼宽裁限后重录四向与高差，越界亮线消失。
- 冻结状态只补中文显示标签“冻结”；结束帧保留的窄冰壳属于实际 `frozen` 状态投影，不是本批临时效果泄漏。

## 当前复核入口与边界

旧 `run_checks.py`、`encode_media.py` 与 `make_phase_sheets.py` 是本批制作时的一次性历史脚本，已经外置。当前代码从项目根目录串行使用正式 runner 复核：

```powershell
dotnet build magic.csproj
python tests/run_regression_suite.py --pattern run_unit_spell_ten_normalization_regression --stop-on-failure
python tests/run_regression_suite.py --pattern run_unit_spell_capture_regression --stop-on-failure
python tests/run_regression_suite.py --pattern run_unit_spell_preview_regression --stop-on-failure
python tests/run_regression_suite.py --pattern run_unit_spell_ten_presentation_regression --stop-on-failure
```

这些 runner 不会重建历史录像、阶段图或 180 场景批次；新的原生视觉验收须按当前动画制作流程将捕获写到仓库外。不要并发运行共享输出目录的构建和 Godot 进程。

这是受控正式命令到生产棋盘的1280×720原生验收，包含真实结算并以固定命中器稳定覆盖结果分支。没有声称完成自然登录/行走/遭遇流程、完整常规回归、4K、性能/平衡测量、音轨验收或 deferred reaction wrapper 场景。没有新增存档字段、兼容分支或具体技能ID驱动的战斗规则。

