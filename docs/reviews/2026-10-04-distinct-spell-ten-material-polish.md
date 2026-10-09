# 十项技能材质重绘（2026-10-04）

> 2026-10-10 规范迁移：历史截图、录屏等临时媒体已清理，少量历史元数据与一次性脚本已外置。下列“历史文件”只保留当时产物标识，不验证当前代码；见 [证据目录政策](evidence/README.md)。

用户指出首轮画面主要是形状、棱角过重。本轮移除主视觉中的实心多边形、等粗描边和硬放射线，以各自独立的连续渐变、透明厚薄、噪声纹理、柔光和细尘重新制作；保留原先十项的施法、轨迹和接触节奏。

修改范围为十个 `Battle{Name}Effect.cs` 与十个同名 shader。生产技能 JSON、独立播放器、共享事实/结算基类和测试代码均未修改。未增加弹射、驱散、额外命中或伤害。

## 逐项视觉

| 技能 | 新版主要材质与运动 |
| --- | --- |
| 衰弱诅咒 | 三股不同摆幅的枯紫雾丝，身体纵向侵染纹理与软孢尘；去除矩形纤维节段和线稿咒结。 |
| 冰枪术 | 冷蓝透明晶芯、窄柔高光、散射与方向性冰雾；穿刺后枪体快速消散。使用普通透明混合保留沙地上的冷色。 |
| 法涌爆裂 | 青紫椭球旋流、偏心亮核与双股尾流；接触内聚后扩散为不规则薄雾。 |
| 记忆针刺 | 细金针、柔光与紫色折射涟漪、断帧碎光；继续使用冻结的头部视觉落点。 |
| 棱镜碎反 | 柔边曲面薄膜碎片、流动虹彩与色散雾；沿偏移折光轨迹聚入。 |
| 幻刃诱杀 | 宽窄连续变化的半透明紫蓝刀光、柔亮刃芯与噪声残影；侧弧切入后雾化飘散。 |
| 暗蚀飞弹 | 不对称拉长烟核、内部密度变化、断续边缘光与流动长尾；去除完整洋红亮环。 |
| 碎晶枪 | 十一枚长宽、朝向不同的透明短晶片，聚拢后分片钻进、散射；附折射亮面和冰尘。 |
| 电矛术 | 金青电浆芯、弯曲流丝、软毛刺与短促导电分叉；去除等粗折线结构。 |
| 裂咒术 | 青金流光剪切、内部金色游丝与软边符文燃蚀脱落；符文仅为装饰。 |

每项依旧具有自己的效果脚本和材质；共有生命周期只管理接触事实与清理。新的材质都以局部 `elapsed` 和实际 phase 驱动，不依赖全局 `TIME`。材质载体复用，结束、取消、反向定位均由既有流程释放；未命中沿实际越过终点消散，屏障使用真实接触点。

## 验证记录

| 检查 | 结果 |
| --- | --- |
| 最新构建 | 退出码 0，0 警告、0 错误。 |
| 三项早期原生样片 | 3 / 3，退出码 0；用于确认材质方向及识别冰枪泛白、暗蚀亮圈问题。 |
| 十项重绘原生样片 | 10 / 10，退出码 0；另对冰枪、碎晶、电矛进行对比度标定后复录 3 / 3，退出码 0。 |
| 正式命令场景矩阵 | 180 / 180，退出码 0，无脚本或 shader 错误；清理报告 failures / duplicates / legacy_debt 均为 0。 |
| 编辑器预览与材质生命周期 | 10 项 × 7 结果，共 70 组，退出码 0；覆盖正反定位、唯一材质载体、终态清理，清理报告全零。参数由测试注入，未将其计为原生控件点击验收。 |
| 视频编码与解码 | 10 个 MP4 与 10 个 GIF，编码退出码 0，全部 MP4 完整解码成功；共 542 帧，每项 0.625–1.9 秒。 |

原生样片使用正式命令 → 冻结表现事实 → 生产棋盘，不以静态代码检查替代画面审阅。最终检查覆盖蓄势、飞行、接触、消散，以及四向、近远距、高差、命中结果、取消和长帧。

## 查看

- 前后同步播放画廊（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/soft-materials/gallery.html`）
- 当前入口（原画廊地址）（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/gallery.html`）
- 构建日志（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/soft-materials/build.log`）
- 十项样片日志（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/soft-materials/final-samples.log`）
- 对比度复录日志（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/soft-materials/contrast-samples.log`）
- 最终 180 场景日志（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/soft-materials/native.log`）
- 最终 70 组预览日志（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/soft-materials/editor-preview.log`）
- 视频帧数与时长（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/soft-materials/media-report.json`）
- 源文件变化边界与校验值（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/soft-materials/source-integrity.json`）：20 个专属视觉文件修改，前次验收清单中除另行更新的说明文档外，27 个文件逐字节保持一致；包含技能 JSON、所有播放器、共享接线和测试文件。
- 验收后源文件与画廊核验（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/soft-materials/final-integrity.json`）及本轮文件校验值（历史文件：`docs/reviews/evidence/2026-10-04-distinct-spell-ten/soft-materials/verified-files.json`）：确认最终视频对应冻结后的视觉代码；两个画廊各含 10 组前后视频，媒体链接完整。

录制为 1280×720 的受控原生场景，每帧推进 0.025 秒，视频 40 FPS 正常速度、无音轨。本轮不包括自然玩家旅程、完整例行套件、4K 或性能测量。首轮功能验证记录保留在[规范化验收](2026-10-04-distinct-spell-ten.md)，首轮画面作为对比基线。
