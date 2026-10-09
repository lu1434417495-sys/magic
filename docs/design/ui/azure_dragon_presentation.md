# 苍龙贯日表现

`warrior_azure_dragon_pierce` 使用 `ground_presentation_style: directional_beam` 与 `animation_profile_id: azure_dragon`。确认数据已写入生产 JSON：0–9 级、2 AP / 120 斗气、射程 5→8 格、冷却 160→120 TU；逐级熟练度需求为 `[200,300,450,650,900,1150,1450,1800,2200]`。完整数表及设计背景见 [确认方案](../../proposals/battle/skills/warrior_azure_dragon_pierce.md)。

## 正式边界

技能选择同行或同列的终点，从自身相邻格到终点形成一格宽直线。各等级配置一个独立力场伤害效果，只作用于敌方；大体型按覆盖格收集并去重。`BattleGroundEffectCoordService` 为 caster / target-vector / line 模式按首次覆盖格距离、稳定单位 ID 排序，preview 与执行使用相同目标计划。

`SkillDefinitionCombatProfileValidator` 将该表现限定为立即释放、单地格锚点、施术者起点、target-vector 直线、每级一个直接伤害效果，要求显式动画预设，不接受武器攻击结算、施放变体、准备或特殊结算。新的枚举值同步到严格 importer 与 JSON Schema；表现参数由已有 `BattleAnimationProfiles` 发布前校验。

## 事实与时序

- `BattleGroundImpactPresentationCapture.Begin` 按 typed 风格创建 `BattleDirectionalBeamPresentationCapture`。正式命令与自动技能入口复用相同捕获接口。
- 捕获器冻结实际路径和逐格高度、屏障裁剪与交界点、每个目标的首个覆盖格索引、前后生命/护盾/免疫，以及参与者 Prelude / BeforeContact / Contact / Landing / Terminal。目标路径索引在前置反应前记录，不从事后的锚点猜测。
- `BattleDirectionalBeamPresentation` 经公共动作队列交给 `BattleDirectionalBeamPresentationPlayer`。播放器和 `BattleDirectionalBeamEffect` 仅消费 detached facts，不查运行时、不掷骰、不扣费或追加伤害。
- 默认 0.66 秒聚气/发力、0.24–0.60 秒随路径增长的贯穿、0.62 秒消散/收势；最长路径共 1.88 秒。四向使用现有真实攻击帧，Contact 帧标定刃口发出龙首，人物地格保持不变。
- 每个目标在龙首到达时更新血量、显示实际伤害/护盾/免疫；统一 `BattleDamageCaption` 位于实际血条上方。出刃、首个有效 HP 接触与屏障截断使用有衰减的冲击震动；不会按穿过的格数反复叠加震动。免疫或前方死亡不阻止事实中的后续接触。
- 力场被屏障截断时，路径止于正式交界点，显示“阻断”并消散。取消释放只散去源头聚气。空线仍释放和收势；拒绝命令不入队。
- 正常结束或取消通过公共参与者、姿态、资源和面板最终投影恢复正式朝向与状态，清理特效、飘字、声音和相机偏移后解除门控。

## 图形与制作

苍龙采用完整的透明绘制素材，包含鳞甲、鬃毛、角须、爪与长尾。`assets.atlas` 对定向贯穿模板代表朝右的横向整图，由严格 engine asset catalog 借用；4×5 图集约束仅属于投射爆发模板。苍龙映射到已提交路径上，最长约 3.9 个地格宽度的屏幕长度，以轻微游动叠加本体曲线；四向镜像保持龙角在上。每段跨越两个端点，使用两端较近一侧的正式地格深度，避免向后方贯穿时地面切开龙腹，也不把整条龙统一提升到前景层。刚出刃时仅显示已经越过起点的部分，切口渐隐。

龙身使用播放器资源租约中的加法混合材质，以通透的斗气光形呈现。纹理密度从躯干/尾部的 0.24 向龙首的 0.50 过渡，并随游动轻微起伏、随收势衰减；后方地格和人物能透过龙身看到，角须与鬃毛仍保持明亮。材质随既有表现资源统一释放。

五道聚气旋流与地面收束光环强化蓄势，出刃有压力闪光、细长尾流和气屑；各有效接触使用沿攻击轴的冲击环、贯穿闪线，护盾与屏障使用闭合受阻环。末端沿射线剥离消散，没有新增爆炸范围。所有等级保留完整龙形，等级仅增加气屑密度，不扩大伤害范围。五个独立合成音效分别用于聚气、出龙、命中、阻挡和取消，素材及生成提示见 [素材说明](../../../assets/main/battle/effects/azure_dragon/README.md)。

动画预览工具新增“苍龙贯日”，默认战士外观，距离 1–8 格，目标数不超过路径格数；支持伤害、护盾、击倒、屏障和失败制作样例，以及四向、高差、调参、逐帧和回拖。制作样例不运行战斗结算。

## 验证入口

`tests/world_map/runtime/run_azure_dragon_presentation_regression.cs` 驱动正式内容、预览/命令、世界地图面板和正式棋盘。涵盖四向、0–9 级、近远接触、友军、空线、护盾、免疫、击倒、大体型与高差、前景树木、锁向、费用不足、斜向拒绝、取消、相机/资源清理和制作工具回拖。

屏障有两项不同证据：已有屏障经正式命令预检拒绝且不扣费；提交后截断通过正式屏障/伤害 owner 在共享反应根中的专项夹具产生真实事实，再交由正式面板播放。这不声称玩家能对已知屏障后合法施放。

`MAGIC_AZURE_DRAGON_CAPTURE_DIR` 指定原生截图目录；`MAGIC_AZURE_DRAGON_CAPTURE_SEQUENCE=1` 保存东向完整阶段序列；`MAGIC_AZURE_DRAGON_4K=1` 将原生 viewport 设为 3840×2160，并断言实际渲染纹理尺寸；`MAGIC_AZURE_DRAGON_VISUAL_ONLY=1` 只运行东向制作迭代，不能作为完整专项通过的证据。初版记录见 [动画验证记录](../../reviews/2026-09-20-azure-dragon-animation.md)，终极版本见 [4K 验证记录](../../reviews/2026-09-20-azure-dragon-ultimate.md)，当前通透质感见 [斗气形态 4K 验证](../../reviews/2026-09-20-azure-dragon-spirit.md)。受控战斗画面不代表自然游玩 E2E 或完整成长/平衡验收。
