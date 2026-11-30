# context_bundle.md — 冥想与斗气 v18.7

- 代码基线：`main`，HEAD `899669bfd0228a8605306b75afee7ace394cb9f2`，使用当前工作区（有未提交修改）。源码路径相对仓库根，行号对应打包时工作区。附件为目标规格。当前生产修炼为 v16、存档版本 33。
- 项目约束：玩法内容 strict JSON → typed immutable definition → `ContentSnapshot`。运行时状态用 typed C#，Godot collection 用于边界投影。职业设计上限 20，现有配置至 5。旧档兼容或迁移须经确认。
- 附件：`冥想与斗气_六维三次方容器与B1自由拓印槽方案_v18_7.html`。下列附件行号用于追溯需求。

## 1. 目录结构树

```text
magic/
├─ scripts/
│  ├─ player/
│  │  ├─ progression/     # 角色、技能熟练度、基础属性、修炼与身份定义
│  │  └─ warehouse/       # 技能书、物品与消耗入口
│  ├─ systems/
│  │  ├─ content/         # strict JSON 导入、跨表校验、进程快照
│  │  ├─ progression/     # 学法、容量算法、逐步修炼、年龄/G、战斗写回
│  │  ├─ inventory/       # 技能书消费与学习网关
│  │  ├─ attributes/      # 属性来源合成、有效资源池与 MP 预留
│  │  ├─ world/           # 世界时钟、据点与遭遇
│  │  ├─ game_runtime/    # UI/headless 网关、据点与世界步事务
│  │  ├─ persistence/    # GameSession、存档版本、原子提交
│  │  ├─ lifecycle/      # 进程内容与系统关闭顺序
│  │  └─ battle/         # roster、资源、行动/TU、执行/预览、AI、HUD 与快照
│  ├─ enemies/
│  │  └─ definitions/    # 敌方模板与 AI 定义
│  └─ ui/                 # 队伍人物、据点、战斗 HUD
├─ scenes/
│  ├─ main/              # 登录、世界入口
│  └─ ui/                # 角色与据点窗口
├─ data/
│  └─ configs/
│     └─ json/           # practice、skills、种族/年龄/G、道具与敌方内容
├─ tests/
│  ├─ progression/
│  │  └─ core/           # 定点积分、状态、导入、学习与逐步修炼
│  ├─ world_map/
│  │  └─ runtime/        # 正式据点、存档失败回滚
│  ├─ battle_runtime/
│  │  ├─ rules/          # 战斗规则及预览契约
│  │  └─ runtime/        # 战斗运行时回归
│  └─ runtime/
│     └─ persistence/   # 存档、开局支持
└─ tools/
   ├─ architecture/     # Roslyn 分层 analyzer
   ├─ content_json_validation/  # 离线内容校验
   └─ equipment_ability_contract_codegen/  # 生成契约漂移检查
```

## 2. 工程与构建配置

- Godot 4.6 C# / Forward Plus，`Godot.NET.Sdk/4.6.2`，`net8.0`，动态加载，程序集 `magic`，根命名空间 `Magic`。启动场景 `scenes/main/login_screen.tscn`，autoload 依序为 ApplicationLifetimeCoordinator、GameSession。Godot worker pool 2 / low-priority 1。
- Debug 默认启用 `MAGIC_AI_MUTATION_DIAGNOSTICS`、`MAGIC_PREVIEW_BORROW_DIAGNOSTICS`，其余配置默认关闭，可按 MSBuild 属性覆盖。`MAGIC_PREVIEW_COPY_DIAGNOSTICS` 默认关闭。
- Roslyn analyzer 为独立 `netstandard2.0` / C# 12 / `Microsoft.CodeAnalysis.CSharp 4.8.0`，消费 `layer_rules.json` 和 `layer_baseline.json`。主项目从 Compile 中剔除 analyzer 与离线 CLI。离线 CLI `net8.0`，链接内容校验共享源码，定义 `CONTENT_JSON_OFFLINE`。
- 装备能力契约生成器在 CoreCompile 前用 Python 3.9+ 跑 `--check`，IDE design-time build 跳过。可用 `MagicEquipmentAbilityContractPython` 指定解释器。
- 验证入口：先 `dotnet build magic.csproj`，再 `godot --headless --script tests/<domain>/run_<behavior>_regression.cs`。生产入口：`godot --path . scenes/main/login_screen.tscn`。

### 2.1 工程配置

```ini
; project.godot
; Engine configuration file.
; It's best edited using the editor UI and not directly,
; since the parameters that go here are not all obvious.
;
; Format:
;   [section] ; section goes between []
;   param=value ; assign values to parameters

config_version=5

[application]

config/name="magic"
run/main_scene="res://scenes/main/login_screen.tscn"
config/features=PackedStringArray("4.6", "C#", "Forward Plus")
config/icon="res://icon.svg"

[autoload]

ApplicationLifetimeCoordinator="*res://scripts/systems/lifecycle/ApplicationLifetimeCoordinator.cs"
GameSession="*res://scripts/systems/persistence/GameSession.cs"

[display]

window/size/viewport_width=1280
window/size/viewport_height=720
window/size/mode=3
window/stretch/mode="canvas_items"

[editor]

export/convert_text_resources_to_binary=false

[dotnet]

project/assembly_name="magic"

[threading]

worker_pool/max_threads=2
worker_pool/max_threads_low_priority=1
```

```xml
<!-- magic.csproj -->
<Project Sdk="Godot.NET.Sdk/4.6.2">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <EnableDynamicLoading>true</EnableDynamicLoading>
    <RootNamespace>Magic</RootNamespace>
    <MagicEnableAiMutationDiagnostics
      Condition="'$(MagicEnableAiMutationDiagnostics)' == '' and '$(Configuration)' == 'Debug'">true</MagicEnableAiMutationDiagnostics>
    <MagicEnableAiMutationDiagnostics
      Condition="'$(MagicEnableAiMutationDiagnostics)' == ''">false</MagicEnableAiMutationDiagnostics>
    <DefineConstants
      Condition="'$(MagicEnableAiMutationDiagnostics)' == 'true'">$(DefineConstants);MAGIC_AI_MUTATION_DIAGNOSTICS</DefineConstants>
    <MagicEnablePreviewBorrowDiagnostics
      Condition="'$(MagicEnablePreviewBorrowDiagnostics)' == '' and '$(Configuration)' == 'Debug'">true</MagicEnablePreviewBorrowDiagnostics>
    <MagicEnablePreviewBorrowDiagnostics
      Condition="'$(MagicEnablePreviewBorrowDiagnostics)' == ''">false</MagicEnablePreviewBorrowDiagnostics>
    <DefineConstants
      Condition="'$(MagicEnablePreviewBorrowDiagnostics)' == 'true'">$(DefineConstants);MAGIC_PREVIEW_BORROW_DIAGNOSTICS</DefineConstants>
    <MagicEnablePreviewCopyDiagnostics
      Condition="'$(MagicEnablePreviewCopyDiagnostics)' == ''">false</MagicEnablePreviewCopyDiagnostics>
    <DefineConstants
      Condition="'$(MagicEnablePreviewCopyDiagnostics)' == 'true'">$(DefineConstants);MAGIC_PREVIEW_COPY_DIAGNOSTICS</DefineConstants>
  </PropertyGroup>
  <ItemGroup>
    <!-- Architecture analyzer projects are independent tooling, not game/runtime sources. -->
    <Compile Remove="tools/architecture/**/*.cs" />
    <!-- Standalone content authoring CLI links shared pure-CLR sources into its own executable. -->
    <Compile Remove="tools/content_json_validation/**/*.cs" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference
      Include="tools/architecture/Magic.ArchitectureAnalyzers/Magic.ArchitectureAnalyzers.csproj"
      OutputItemType="Analyzer"
      ReferenceOutputAssembly="false" />
    <AdditionalFiles Include="tools/architecture/layer_rules.json" />
    <AdditionalFiles Include="tools/architecture/layer_baseline.json" />
  </ItemGroup>
  <!-- Fails the build before CoreCompile when the generated equipment-ability contract drifts from its manifest. -->
  <Import Project="tools/equipment_ability_contract_codegen/EquipmentAbilityContractCodegen.targets" />
</Project>
```

```xml
<!-- tools/architecture/Magic.ArchitectureAnalyzers/Magic.ArchitectureAnalyzers.csproj -->
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>netstandard2.0</TargetFramework>
    <LangVersion>12.0</LangVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>disable</ImplicitUsings>
    <IsRoslynComponent>true</IsRoslynComponent>
    <EnforceExtendedAnalyzerRules>true</EnforceExtendedAnalyzerRules>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.CodeAnalysis.CSharp" Version="4.8.0" PrivateAssets="all" />
  </ItemGroup>
</Project>
```

```xml
<!-- tools/equipment_ability_contract_codegen/EquipmentAbilityContractCodegen.targets -->
<Project>
  <!--
    Read-only drift check for the generated equipment-ability contract, shared by magic.csproj
    and the offline content JSON CLI. Every normal build (including Godot editor builds) runs
    the generator's check mode before CoreCompile, so Python is a build prerequisite; only
    IDE design-time builds skip it. The check never writes; fix drift by running the generator
    in write mode (see README.md next to this file; XML comments cannot spell the double-dash flag).
    Set MagicEquipmentAbilityContractPython to a Python 3.9+ executable path when "python" on
    PATH is not the right interpreter.
  -->
  <PropertyGroup>
    <MagicEquipmentAbilityContractPython
      Condition="'$(MagicEquipmentAbilityContractPython)' == ''">python</MagicEquipmentAbilityContractPython>
    <_MagicEquipmentAbilityContractRepoRoot>$([System.IO.Path]::GetFullPath('$(MSBuildThisFileDirectory)../..'))</_MagicEquipmentAbilityContractRepoRoot>
    <_MagicEquipmentAbilityContractScript>$(MSBuildThisFileDirectory)generate_equipment_ability_contract.py</_MagicEquipmentAbilityContractScript>
  </PropertyGroup>

  <Target
    Name="CheckEquipmentAbilityContractGeneration"
    BeforeTargets="CoreCompile"
    Condition="'$(DesignTimeBuild)' != 'true'">
    <!-- Forward slashes keep a trailing separator from escaping the closing quote on Windows. -->
    <Exec
      Command="&quot;$(MagicEquipmentAbilityContractPython)&quot; &quot;$(_MagicEquipmentAbilityContractScript.Replace('\', '/'))&quot; --check --repo-root &quot;$(_MagicEquipmentAbilityContractRepoRoot.Replace('\', '/'))&quot;"
      WorkingDirectory="$(_MagicEquipmentAbilityContractRepoRoot)" />
  </Target>
</Project>
```

## 3. v18.7 目标契约

```text
# 附件 216–230、269–272。STR/AGI/CON/PER/INT/WIL 来自永久自身六维。
S_MP   = round((110 + 1.25 × (5 INT³ + 5 WIL³ + 2 PER³)/12) × (80 + 3 CON + STR + AGI)/100 × R_MP × M_MP × H_MP)
S_Aura = round(( 88 +        (5 STR³ + 5 CON³ + 2 AGI³)/12) × (80 + 3 WIL + PER + INT)/100 × R_Aura × M_Aura × H_Aura)
G0 = seed × (R × M)^0.75 × [1, 1.35, 1.80, 2.40][tier] × (1 + 0.10 × methodLevel) × V_m × (A_bind/5)² × T_growth
seed = 0.60 MP | 0.48 Aura
A_bind = 主属性 | 0.7 × 主属性 + 0.3 × 辅属性
masteryMultiplier = (A_bind/5) × (1 + 0.5 × max(0, t_peak − tier))
t_peak = 同轨已学、达到 3 级的最高品阶
G = G0 × E(B/S)
E(x) = 1 [x≤0.8] | 1 − 3.5(x−0.8) [0.8<x<1] | 0.01/x² [x≥1]
```

- 亚种 R 覆盖种族值。M 取 G 阶段或生理年龄阶段。换法/换槽 `ΔS≡0`，保持 B、下一点投入 I、当前资源。S 真正变化时按旧价保留下一点完成比例，再按新价重标；阶段更新只影响随后收益。保持整数容量与定点投入、跨段累计及软阈值上方可成长。
- 首学消耗教材/学费。人物等级门槛按品阶为 1/5/10/15，永久主属性门槛无/12/14/16。上一品阶同轨至少一门达到 3 级。每门独立保留 0–5 级、熟练度和配槽；每轨一个主修；角色共享个人感悟库。重新选用已学功法无需教材。
- 品阶槽数 1/2/3/4。第 1 槽锁定本命，自由槽默认用原配，可存覆写。5 级永久拓印基础法本命或进阶以上的原配自由槽；高品本命独占。另有 8 个世界秘传。校验解锁等级、轨道、来源、重复与槽等级；跨法双刃/化境进终极第 4 槽（工坊还展示原配例外与第 2 槽残烛特许，4699–4727）。
- 城镇据点/旅店/营地休整或潜修可操作；行进和战斗中禁改。仅编辑同法自由槽即时生效。普切调息 15 步，人类或万流归宗 3 步；调息期间本命有效，自由槽及高阶共鸣暂停。旅店整备 5 步、潜修 3 步路径可清调息，和当前两轨共享的潜修冷却分别处理。
- 冥想全被动，灵台盈定按可用 MP 水位；斗气唯一激发技能，斗气功法入门进阶或永久容量达标可解锁（1122–1123），按真实当前池开/续，叠加护持、硬控/抑制与失效边界。心气相通为角色被动，不占槽，双池修为、和谐带与双主修等级共同决定阶层；四重境界与 8×8 混元法相。战斗需冻结主修、调息、有效词条、激发/水位与共鸣；热度、缓伤、站立层数、绝对 TU 冷却和根命令/目标去重属于战斗局部态（1215–1252）。敌方模板需显式映射成熟阶段和标志词条（1186–1214）。
- 附件第 14 节的 SaveVersion 34、`LearnedMethodRecord`、`PracticeTrackState`、`CharacterPracticeBook`、`BattlePracticeAffixRuntime` 是拟议形状。附案把 B 写进轨道，而生产 B 由 `UnitBaseAttributes` 唯一持有；附案熟练度单位 1/4，生产功法 scale=2。架构方案需裁决所有权、单位和版本策略。
- 冲突与待定：附件 243、519、733、797、807 等仍有旧版等级/P/U 或换法清熟练度公式；v18.7 主条款 216–228、269–272 优先。试算 JS 的 `thresholdAt` 未乘 H，`growthAt` 未乘外部 `T_growth`，`recoveryAt` 的 v18 分支用 12%/20% 和 `1+floor(WIL/3)`（1390–1420）。H、外部成长乘区、未定词条数值、斗气激发开/续费与 TU 口径仍须确认。网页 v18 模式暂用中性 V 和恢复乘数（1305–1308）；敌方试算仍采用等级基线（5123–5128），和六维容器口径需统一。旧 v17 战斗数值为对照候选。附件 `dexterity` 对应生产 `agility`。

## 4. 调用链路与运行边界

- **内容与属性** · `PracticeContentRegistry.Rebuild` 在技能和身份 catalog 可用后校验单轨、品阶、成长表与身份阶段覆盖，由 `ContentSnapshotBuilder` 发布，经 `GameContentCatalog` 注入 `CharacterManagementModule`。`GetPermanentPracticeAttributes` 排除装备/套装/被动修正、临时效果和预留，再按身份 trait 与自然年龄规则构建永久投影；`Describe` 另外按 G 或生理年龄查 M。永久六维、R/M、可用池分别读取。
- **现行学习与所有权** · `PartyItemUseService` → `ICharacterSkillLearningGateway` → `CharacterManagementModule` → `PracticeGrowthService` / `ProgressionService`。当前扫描 `UnitProgress.SkillsTyped`，每轨期望只有一个，通过确认执行替换并移除旧进度、折算等级。首学播种一次 100 MP / 80 斗气。创建与招募锚定世界步游标；必要随机开局技能走固定起始资源支持。B 在 `UnitBaseAttributes`，I/预回复/潜修在 `CharacterPracticeState`，当前值在 `PartyMemberState`。现有 mastery 接受整数原始点、应用通用角色倍率、再由技能 scale 转换，B1 参悟分数需要贯穿同链。
- **世界步与据点** · `GameRuntimeFacade._AdvanceWorldTimeBySteps` → world step、遭遇增殖 → `AdvancePracticeAndNaturalProgression(old,new)` → 每步各成员、两轨按步初输入结训练与回复，发各 4 training mastery → 自然年龄/G → 潜修到期支付 → 同步 party。15 步/日，5400 步/年。死亡/未学推进游标；死亡取消潜修。潜修锁定开始时日投入、日回复及功法，3 步后追加一日和 120 原始熟练，双轨共享 start+15 冷却。旅店 50 金、先走 5 步再补最终有效池。队伍页由 `CharacterManagementModule.PartyPresentation` 捕获 `PracticeTrackSnapshot`，`PartyManagementWindow.Details.BuildPracticeDetailsText` 消费。
- **事务、存档与生命周期** · 据点操作由 `GameRuntimeSettlementCommandHandler` 一次校验/提交，`RuntimeTransaction` 同批 stage party/world/coord，失败恢复运行时与 `GameSession` checkpoint。原子替换主存档是提交点，index 为可重建缓存。Godot Dictionary 投影、plain snapshot、strict decode、`DuplicateState`、事务回滚均需覆盖新增状态。进程 `ApplicationLifetimeCoordinator` 持有内容宿主，关闭时 Runtime 先结束，Session 解绑定后归还快照借用。
- **战斗进出与有效池** · 友方 `BattleUnitFactory` 初始化/刷新标准属性、解锁、技能与装备投影。敌方 `EncounterRosterBuilder.BuildUnitsFromTemplate` 以敌方定义生成独立单位。战斗中的 contingency 预留由 `ApplyContingencyReservationOverlay` 刷入属性快照，`MP_MAX = MP_MAX_UNRESERVED − RESERVED_MP_MAX`（裁剪到 0）。开战/刷新/退款读取有效 MP 上限。战斗结束 `BattleRuntimeModule.EndBattle` 经 character gateway 写回 HP/MP/斗气，再由外层战果事务持久化。生产功法没有 v18.7 战斗词条 sidecar 或斗气激发开关。
- **战斗查询、执行与时序** · `BattleSkillAvailabilityService` 生产技能入口与来源资格；`BattleRuntimeSkillTurnResolver` 统一成本/阻断/支付/延期退款。装备的 `BattleEquipmentSpellRules` 和 `BattleEquipmentSpellCast` 展示费用查询与施放冻结快照的现有形态；`BattleTimelineDriver` → `BattleRuntimeModule.EquipmentTemporal` 的 activation started/accepted/ended、`IBattleLifecycleHook` 与装备资源状态为 TU/冷却参考。新增战斗态需接 canonical 命令预览、执行、HUD（`BattleHudSkillPreviewProjector`）、文本（`GameRuntimeSnapshotBuilder` / `GameTextSnapshotRenderer`）、AI 评分（`BattleAiScoreService.BattleResources`）以及 detached/mutation 快照；AI 评分独立于合法性。涉及伤害、豁免、格挡、预留、位移和根命令去重时沿对应 typed owner；各词条按自身结算点消费。
- **可见成本与耦合** · 批量推进仍逐步、逐成员重建永久投影并计算当前轨道，复杂度至少随 步数×成员数 增长；有训练时会查询有效快照。积分使用 BigInteger 势函数和指数探界/二分，避免按新增容量逐点循环。名录切入会触及学书、训练、被动来源、战斗技能列表与存档。当前 `AttributeService` 的有效池、战斗预留覆盖、支付与写回共用 MP 语义；直接读取未预留池会绕过限制。上述为源码结构，无计时、覆盖率或模拟数据。

### 回归入口

| 路径 | 覆盖目标 |
|---|---|
| `tests/progression/core/run_practice_growth_rules_regression.cs` | 衰减积分、定点分批、重价、低速/大容量 |
| `tests/progression/core/run_practice_state_regression.cs` | strict payload、复制、plain save |
| `tests/progression/core/run_practice_content_regression.cs` | 正式导入、非法目录 |
| `tests/progression/core/run_practice_runtime_regression.cs` | 逐步/批量、读档、年度、换法、潜修与预留 |
| `tests/progression/core/run_character_management_practice_regression.cs` | 正式学习、轨道、替换确认 |
| `tests/progression/core/run_natural_age_progression_regression.cs` | 年度游标和读档后续进 |
| `tests/world_map/runtime/run_settlement_practice_regression.cs` | 据点入口、冷却、保存失败回滚、旅店时序 |
| `tests/runtime/persistence/run_game_session_random_start_skill_regression.cs` | 随机开局技能与资源 |
| `tests/progression/run_effective_mp_reservation_regression.cs` | 可用 MP / 预留 |
| `tests/battle_runtime/rules/run_equipment_spell_modifiers_regression.cs` | 技能价格与执行对照 |
| `tests/battle_runtime/runtime/run_contingency_trigger_contract_regression.cs` | 预留和战斗反应时序 |
| `tests/battle_runtime/state_schema/run_battle_unit_state_schema_contract_regression.cs` | 战斗单位快照结构 |
| `tests/battle_runtime/ai/run_battle_ai_unit_snapshot_regression.cs` | AI 快照边界 |

## 5. 源码与内容

修炼专用文件整文件收录。跨系统大文件按完整相关成员摘录。代码块首行标注工作区路径及摘录行号。

### 5.1 修炼状态、定义与算法

```csharp
// scripts/player/progression/CharacterPracticeState.cs
#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public sealed class CharacterPracticeState
{
    private static readonly BigInteger MaximumRecoveryWork = BigInteger.Pow(10, 15);

    public PracticeTrackState Mp { get; set; } = new();
    public PracticeTrackState Aura { get; set; } = new();
    public int NextFocusStep { get; set; }
    public PracticeFocusState? Focus { get; set; }

    public CharacterPracticeState DuplicateState() => new()
    {
        Mp = Mp.DuplicateState(),
        Aura = Aura.DuplicateState(),
        NextFocusStep = NextFocusStep,
        Focus = Focus?.DuplicateState(),
    };

    public GDictionary ToDictionary()
    {
        Validate();
        var payload = new GDictionary
        {
            ["mp"] = Mp.ToDictionary(),
            ["aura"] = Aura.ToDictionary(),
            ["next_focus_step"] = NextFocusStep,
        };
        if (Focus == null)
            payload["focus"] = default(Variant);
        else
            payload["focus"] = Focus.ToDictionary();
        return payload;
    }

    public Dictionary<string, object> BuildPlainSnapshot()
    {
        Validate();
        return new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["mp"] = Mp.BuildPlainSnapshot(),
            ["aura"] = Aura.BuildPlainSnapshot(),
            ["next_focus_step"] = NextFocusStep,
            ["focus"] = Focus?.BuildPlainSnapshot()!,
        };
    }

    public static CharacterPracticeState? FromDictionary(
        GDictionary payload,
        out string reason
    )
    {
        reason = string.Empty;
        if (payload == null)
            return Fail<CharacterPracticeState>("practice_state payload is required", out reason);
        if (!HasExactFields(payload, ["mp", "aura", "next_focus_step", "focus"], out reason))
            return null;

        if (!TryGetDictionary(payload, "mp", out GDictionary mpPayload, out reason)
            || !TryGetDictionary(payload, "aura", out GDictionary auraPayload, out reason))
            return null;
        if (!TryGetInt(payload, "next_focus_step", out int nextFocusStep, out reason))
            return null;

        PracticeTrackState? mp = PracticeTrackState.FromDictionary(mpPayload, out reason);
        if (mp == null)
            return null;
        PracticeTrackState? aura = PracticeTrackState.FromDictionary(auraPayload, out reason);
        if (aura == null)
            return null;

        Variant focusValue = GetValue(payload, "focus");
        PracticeFocusState? focus = null;
        if (focusValue.VariantType != Variant.Type.Nil)
        {
            if (focusValue.VariantType != Variant.Type.Dictionary)
                return Fail<CharacterPracticeState>("practice_state.focus must be a dictionary or nil", out reason);
            focus = PracticeFocusState.FromDictionary(focusValue.AsGodotDictionary(), out reason);
            if (focus == null)
                return null;
        }

        var result = new CharacterPracticeState
        {
            Mp = mp,
            Aura = aura,
            NextFocusStep = nextFocusStep,
            Focus = focus,
        };
        if (!TryValidate(result, out reason))
            return null;
        return result;
    }

    private void Validate()
    {
        if (!TryValidate(this, out string reason))
            throw new InvalidOperationException(reason);
    }

    private static bool TryValidate(CharacterPracticeState state, out string reason)
    {
        reason = string.Empty;
        if (state.Mp == null || state.Aura == null)
        {
            reason = "practice_state tracks are required";
            return false;
        }
        if (state.NextFocusStep < 0)
        {
            reason = "practice_state.next_focus_step must be non-negative";
            return false;
        }
        return state.Mp.TryValidate("practice_state.mp", out reason)
            && state.Aura.TryValidate("practice_state.aura", out reason)
            && (state.Focus == null || state.Focus.TryValidate(out reason));
    }

    internal static bool HasExactFields(
        GDictionary payload,
        IReadOnlyCollection<string> allowedFields,
        out string reason
    )
    {
        reason = string.Empty;
        var allowed = new HashSet<string>(allowedFields, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Variant rawKey in payload.Keys)
        {
            if (rawKey.VariantType != Variant.Type.String)
            {
                reason = "dictionary field names must be strings";
                return false;
            }
            string key = rawKey.AsString();
            if (!seen.Add(key))
            {
                reason = $"duplicate field '{key}'";
                return false;
            }
            if (!allowed.Contains(key))
            {
                reason = $"unknown field '{key}'";
                return false;
            }
        }
        foreach (string field in allowed)
        {
            if (!seen.Contains(field))
            {
                reason = $"missing required field '{field}'";
                return false;
            }
        }
        return true;
    }

    internal static bool TryGetDictionary(
        GDictionary payload,
        string key,
        out GDictionary value,
        out string reason
    )
    {
        Variant raw = GetValue(payload, key);
        if (raw.VariantType != Variant.Type.Dictionary)
        {
            value = new GDictionary();
            reason = $"{key} must be a dictionary";
            return false;
        }
        value = raw.AsGodotDictionary();
        reason = string.Empty;
        return true;
    }

    internal static bool TryGetInt(GDictionary payload, string key, out int value, out string reason)
    {
        Variant raw = GetValue(payload, key);
        if (raw.VariantType != Variant.Type.Int)
        {
            value = 0;
            reason = $"{key} must be an int";
            return false;
        }
        long rawValue = raw.AsInt64();
        if (rawValue < int.MinValue || rawValue > int.MaxValue)
        {
            value = 0;
            reason = $"{key} is outside Int32 range";
            return false;
        }
        value = (int)rawValue;
        reason = string.Empty;
        return true;
    }

    internal static bool TryGetBool(GDictionary payload, string key, out bool value, out string reason)
    {
        Variant raw = GetValue(payload, key);
        if (raw.VariantType != Variant.Type.Bool)
        {
            value = false;
            reason = $"{key} must be a bool";
            return false;
        }
        value = raw.AsBool();
        reason = string.Empty;
        return true;
    }

    internal static bool TryGetString(GDictionary payload, string key, out string value, out string reason)
    {
        Variant raw = GetValue(payload, key);
        if (raw.VariantType != Variant.Type.String)
        {
            value = string.Empty;
            reason = $"{key} must be a string";
            return false;
        }
        value = raw.AsString();
        reason = string.Empty;
        return true;
    }

    internal static bool TryGetBigInteger(
        GDictionary payload,
        string key,
        out BigInteger value,
        out string reason
    )
    {
        if (!TryGetString(payload, key, out string text, out reason))
        {
            value = BigInteger.Zero;
            return false;
        }
        return TryParseBigInteger(text, key, out value, out reason);
    }

    internal static bool TryParseBigInteger(
        string text,
        string field,
        out BigInteger value,
        out string reason
    )
    {
        value = BigInteger.Zero;
        if (text.Length is < 1 or > 64 || (text.Length > 1 && text[0] == '0'))
        {
            reason = $"{field} must be a canonical non-negative decimal string of at most 64 digits";
            return false;
        }
        for (int index = 0; index < text.Length; index++)
        {
            if (text[index] is < '0' or > '9')
            {
                reason = $"{field} must be a canonical non-negative decimal string of at most 64 digits";
                return false;
            }
        }
        if (!BigInteger.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value))
        {
            reason = $"{field} is not a valid BigInteger";
            return false;
        }
        reason = string.Empty;
        return true;
    }

    internal static Variant GetValue(GDictionary payload, string key) => payload[key];

    internal static T? Fail<T>(string failure, out string reason) where T : class
    {
        reason = failure;
        return null;
    }

    internal static string BigIntegerString(BigInteger value) =>
        value.ToString(CultureInfo.InvariantCulture);

    internal static BigInteger RecoveryLimit => MaximumRecoveryWork;
}

public sealed class PracticeTrackState
{
    public int LastSettledWorldStep { get; set; }
    public bool SeedGranted { get; set; }
    public int PricingThreshold { get; set; }
    public BigInteger InvestedWork { get; set; }
    public int WorkStepRemainder { get; set; }
    public BigInteger RecoveryWork { get; set; }
    public int RecoveryStepRemainder { get; set; }

    public PracticeTrackState DuplicateState() => new()
    {
        LastSettledWorldStep = LastSettledWorldStep,
        SeedGranted = SeedGranted,
        PricingThreshold = PricingThreshold,
        InvestedWork = InvestedWork,
        WorkStepRemainder = WorkStepRemainder,
        RecoveryWork = RecoveryWork,
        RecoveryStepRemainder = RecoveryStepRemainder,
    };

    public GDictionary ToDictionary()
    {
        Validate();
        return new GDictionary
        {
            ["last_settled_world_step"] = LastSettledWorldStep,
            ["seed_granted"] = SeedGranted,
            ["pricing_threshold"] = PricingThreshold,
            ["invested_work"] = CharacterPracticeState.BigIntegerString(InvestedWork),
            ["work_step_remainder"] = WorkStepRemainder,
            ["recovery_work"] = CharacterPracticeState.BigIntegerString(RecoveryWork),
            ["recovery_step_remainder"] = RecoveryStepRemainder,
        };
    }

    public Dictionary<string, object> BuildPlainSnapshot()
    {
        Validate();
        return new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["last_settled_world_step"] = LastSettledWorldStep,
            ["seed_granted"] = SeedGranted,
            ["pricing_threshold"] = PricingThreshold,
            ["invested_work"] = CharacterPracticeState.BigIntegerString(InvestedWork),
            ["work_step_remainder"] = WorkStepRemainder,
            ["recovery_work"] = CharacterPracticeState.BigIntegerString(RecoveryWork),
            ["recovery_step_remainder"] = RecoveryStepRemainder,
        };
    }

    public static PracticeTrackState? FromDictionary(GDictionary payload, out string reason)
    {
        reason = string.Empty;
        if (payload == null)
            return CharacterPracticeState.Fail<PracticeTrackState>("practice track payload is required", out reason);
        string[] fields =
        [
            "last_settled_world_step", "seed_granted", "pricing_threshold", "invested_work",
            "work_step_remainder", "recovery_work", "recovery_step_remainder",
        ];
        if (!CharacterPracticeState.HasExactFields(payload, fields, out reason))
            return null;
        if (!CharacterPracticeState.TryGetInt(payload, "last_settled_world_step", out int lastSettled, out reason)
            || !CharacterPracticeState.TryGetBool(payload, "seed_granted", out bool seedGranted, out reason)
            || !CharacterPracticeState.TryGetInt(payload, "pricing_threshold", out int threshold, out reason)
            || !CharacterPracticeState.TryGetBigInteger(payload, "invested_work", out BigInteger invested, out reason)
            || !CharacterPracticeState.TryGetInt(payload, "work_step_remainder", out int workRemainder, out reason)
            || !CharacterPracticeState.TryGetBigInteger(payload, "recovery_work", out BigInteger recovery, out reason)
            || !CharacterPracticeState.TryGetInt(payload, "recovery_step_remainder", out int recoveryRemainder, out reason))
            return null;
        var result = new PracticeTrackState
        {
            LastSettledWorldStep = lastSettled,
            SeedGranted = seedGranted,
            PricingThreshold = threshold,
            InvestedWork = invested,
            WorkStepRemainder = workRemainder,
            RecoveryWork = recovery,
            RecoveryStepRemainder = recoveryRemainder,
        };
        return result.TryValidate("practice_track", out reason) ? result : null;
    }

    internal bool TryValidate(string path, out string reason)
    {
        reason = string.Empty;
        if (LastSettledWorldStep < 0 || PricingThreshold < 0 || InvestedWork < BigInteger.Zero
            || WorkStepRemainder is < 0 or > 14 || RecoveryWork < BigInteger.Zero
            || RecoveryWork >= CharacterPracticeState.RecoveryLimit
            || RecoveryStepRemainder is < 0 or > 14)
        {
            reason = $"{path} has a value outside its allowed range";
            return false;
        }
        if (PricingThreshold == 0 && InvestedWork != BigInteger.Zero)
        {
            reason = $"{path}.pricing_threshold may be zero only when invested_work is zero";
            return false;
        }
        if (CharacterPracticeState.BigIntegerString(InvestedWork).Length > 64
            || CharacterPracticeState.BigIntegerString(RecoveryWork).Length > 64)
        {
            reason = $"{path} BigInteger value exceeds 64 digits";
            return false;
        }
        return true;
    }

    private void Validate()
    {
        if (!TryValidate("practice_track", out string reason))
            throw new InvalidOperationException(reason);
    }
}

public enum PracticeFocusStatus
{
    Running,
    Completed,
    Cancelled,
}

public sealed class PracticeFocusState
{
    public string FocusId { get; set; } = string.Empty;
    public StringName SkillId { get; set; } = string.Empty;
    public PracticeGrowthResource Resource { get; set; }
    public int StartStep { get; set; }
    public int CompletesStep { get; set; }
    public PracticeFocusStatus Status { get; set; }
    public bool PayoutApplied { get; set; }
    public int Threshold { get; set; }
    public BigInteger DailyWork { get; set; }
    public BigInteger DailyRecovery { get; set; }

    public PracticeFocusState DuplicateState() => new()
    {
        FocusId = FocusId,
        SkillId = SkillId,
        Resource = Resource,
        StartStep = StartStep,
        CompletesStep = CompletesStep,
        Status = Status,
        PayoutApplied = PayoutApplied,
        Threshold = Threshold,
        DailyWork = DailyWork,
        DailyRecovery = DailyRecovery,
    };

    public GDictionary ToDictionary()
    {
        Validate();
        return new GDictionary
        {
            ["focus_id"] = FocusId,
            ["skill_id"] = SkillId.ToString(),
            ["resource"] = Resource.ToString().ToLowerInvariant(),
            ["start_step"] = StartStep,
            ["completes_step"] = CompletesStep,
            ["status"] = Status.ToString().ToLowerInvariant(),
            ["payout_applied"] = PayoutApplied,
            ["threshold"] = Threshold,
            ["daily_work"] = CharacterPracticeState.BigIntegerString(DailyWork),
            ["daily_recovery"] = CharacterPracticeState.BigIntegerString(DailyRecovery),
        };
    }

    public Dictionary<string, object> BuildPlainSnapshot()
    {
        Validate();
        return new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["focus_id"] = FocusId,
            ["skill_id"] = SkillId.ToString(),
            ["resource"] = Resource.ToString().ToLowerInvariant(),
            ["start_step"] = StartStep,
            ["completes_step"] = CompletesStep,
            ["status"] = Status.ToString().ToLowerInvariant(),
            ["payout_applied"] = PayoutApplied,
            ["threshold"] = Threshold,
            ["daily_work"] = CharacterPracticeState.BigIntegerString(DailyWork),
            ["daily_recovery"] = CharacterPracticeState.BigIntegerString(DailyRecovery),
        };
    }

    public static PracticeFocusState? FromDictionary(GDictionary payload, out string reason)
    {
        reason = string.Empty;
        if (payload == null)
            return CharacterPracticeState.Fail<PracticeFocusState>("practice focus payload is required", out reason);
        string[] fields =
        [
            "focus_id", "skill_id", "resource", "start_step", "completes_step", "status",
            "payout_applied", "threshold", "daily_work", "daily_recovery",
        ];
        if (!CharacterPracticeState.HasExactFields(payload, fields, out reason))
            return null;
        if (!CharacterPracticeState.TryGetString(payload, "focus_id", out string focusId, out reason)
            || !CharacterPracticeState.TryGetString(payload, "skill_id", out string skillId, out reason)
            || !CharacterPracticeState.TryGetString(payload, "resource", out string resourceText, out reason)
            || !CharacterPracticeState.TryGetInt(payload, "start_step", out int startStep, out reason)
            || !CharacterPracticeState.TryGetInt(payload, "completes_step", out int completesStep, out reason)
            || !CharacterPracticeState.TryGetString(payload, "status", out string statusText, out reason)
            || !CharacterPracticeState.TryGetBool(payload, "payout_applied", out bool payoutApplied, out reason)
            || !CharacterPracticeState.TryGetInt(payload, "threshold", out int threshold, out reason)
            || !CharacterPracticeState.TryGetBigInteger(payload, "daily_work", out BigInteger dailyWork, out reason)
            || !CharacterPracticeState.TryGetBigInteger(payload, "daily_recovery", out BigInteger dailyRecovery, out reason))
            return null;
        if (!TryParseResource(resourceText, out PracticeGrowthResource resource)
            || !TryParseStatus(statusText, out PracticeFocusStatus status))
            return CharacterPracticeState.Fail<PracticeFocusState>("practice focus resource or status is invalid", out reason);

        var result = new PracticeFocusState
        {
            FocusId = focusId,
            SkillId = new StringName(skillId),
            Resource = resource,
            StartStep = startStep,
            CompletesStep = completesStep,
            Status = status,
            PayoutApplied = payoutApplied,
            Threshold = threshold,
            DailyWork = dailyWork,
            DailyRecovery = dailyRecovery,
        };
        return result.TryValidate(out reason) ? result : null;
    }

    internal bool TryValidate(out string reason)
    {
        reason = string.Empty;
        if (string.IsNullOrEmpty(FocusId) || SkillId == "" || StartStep < 0
            || StartStep > int.MaxValue - 3 || CompletesStep != StartStep + 3
            || !Enum.IsDefined(Resource) || !Enum.IsDefined(Status) || Threshold <= 0
            || DailyWork < BigInteger.Zero || DailyRecovery < BigInteger.Zero
            || !MatchesStatusPayout(Status, PayoutApplied))
        {
            reason = "practice_state.focus has an invalid value";
            return false;
        }
        if (CharacterPracticeState.BigIntegerString(DailyWork).Length > 64
            || CharacterPracticeState.BigIntegerString(DailyRecovery).Length > 64)
        {
            reason = "practice_state.focus BigInteger value exceeds 64 digits";
            return false;
        }
        return true;
    }

    private void Validate()
    {
        if (!TryValidate(out string reason))
            throw new InvalidOperationException(reason);
    }

    private static bool MatchesStatusPayout(PracticeFocusStatus status, bool payoutApplied) =>
        status == PracticeFocusStatus.Completed ? payoutApplied : !payoutApplied;

    private static bool TryParseResource(string value, out PracticeGrowthResource resource)
    {
        resource = value switch
        {
            "mp" => PracticeGrowthResource.Mp,
            "aura" => PracticeGrowthResource.Aura,
            _ => (PracticeGrowthResource)(-1),
        };
        return Enum.IsDefined(resource);
    }

    private static bool TryParseStatus(string value, out PracticeFocusStatus status)
    {
        status = value switch
        {
            "running" => PracticeFocusStatus.Running,
            "completed" => PracticeFocusStatus.Completed,
            "cancelled" => PracticeFocusStatus.Cancelled,
            _ => (PracticeFocusStatus)(-1),
        };
        return Enum.IsDefined(status);
    }
}
```

```csharp
// scripts/player/progression/UnitBaseAttributes.cs
using System.Collections.Generic;
using System;
#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif
#if !CONTENT_JSON_OFFLINE
using GDictionary = Godot.Collections.Dictionary;
#endif

internal enum UnitBaseAttributeKind
{
    Unknown = 0,
    Strength,
    Agility,
    Constitution,
    Perception,
    Intelligence,
    Willpower,
    ActionThreshold,
    HiddenLuckAtBirth,
    FaithLuckBonus,
}

public class UnitBaseAttributes
{
    private static readonly StringName StrengthId = "strength";
    private static readonly StringName AgilityId = "agility";
    private static readonly StringName ConstitutionId = "constitution";
    private static readonly StringName PerceptionId = "perception";
    private static readonly StringName IntelligenceId = "intelligence";
    private static readonly StringName WillpowerId = "willpower";
    private static readonly StringName ActionThresholdId = "action_threshold";
    private static readonly StringName HiddenLuckAtBirthId = "hidden_luck_at_birth";
    private static readonly StringName FaithLuckBonusId = "faith_luck_bonus";

    internal const int EffectiveLuckMin = -6;
    internal const int EffectiveLuckMax = 7;
    internal const int DropLuckMax = 5;
    internal const int CombatLuckScoreMax = 4;
    private static readonly StringName[] BaseAttributeIds =
    {
        StrengthId,
        AgilityId,
        ConstitutionId,
        PerceptionId,
        IntelligenceId,
        WillpowerId,
    };

#if !CONTENT_JSON_OFFLINE
    public int strength;
    public int agility;
    public int constitution;
    public int perception;
    public int intelligence;
    public int willpower;
    public UnitCustomStatMap custom_stats { get; private set; } = new();

#endif

    public static IReadOnlyList<StringName> GetBaseAttributeIdsTyped() => BaseAttributeIds;

    public static bool IsBaseAttributeId(StringName attributeId) =>
        ToAttributeKind(attributeId) is
            UnitBaseAttributeKind.Strength
            or UnitBaseAttributeKind.Agility
            or UnitBaseAttributeKind.Constitution
            or UnitBaseAttributeKind.Perception
            or UnitBaseAttributeKind.Intelligence
            or UnitBaseAttributeKind.Willpower;

    internal static StringName ToStringName(UnitBaseAttributeKind kind)
    {
        return kind switch
        {
            UnitBaseAttributeKind.Strength => StrengthId,
            UnitBaseAttributeKind.Agility => AgilityId,
            UnitBaseAttributeKind.Constitution => ConstitutionId,
            UnitBaseAttributeKind.Perception => PerceptionId,
            UnitBaseAttributeKind.Intelligence => IntelligenceId,
            UnitBaseAttributeKind.Willpower => WillpowerId,
            UnitBaseAttributeKind.ActionThreshold => ActionThresholdId,
            UnitBaseAttributeKind.HiddenLuckAtBirth => HiddenLuckAtBirthId,
            UnitBaseAttributeKind.FaithLuckBonus => FaithLuckBonusId,
            _ => new StringName(""),
        };
    }

    internal static UnitBaseAttributeKind ToAttributeKind(StringName attributeId)
    {
        if (attributeId == StrengthId)
            return UnitBaseAttributeKind.Strength;
        if (attributeId == AgilityId)
            return UnitBaseAttributeKind.Agility;
        if (attributeId == ConstitutionId)
            return UnitBaseAttributeKind.Constitution;
        if (attributeId == PerceptionId)
            return UnitBaseAttributeKind.Perception;
        if (attributeId == IntelligenceId)
            return UnitBaseAttributeKind.Intelligence;
        if (attributeId == WillpowerId)
            return UnitBaseAttributeKind.Willpower;
        if (attributeId == ActionThresholdId)
            return UnitBaseAttributeKind.ActionThreshold;
        if (attributeId == HiddenLuckAtBirthId)
            return UnitBaseAttributeKind.HiddenLuckAtBirth;
        if (attributeId == FaithLuckBonusId)
            return UnitBaseAttributeKind.FaithLuckBonus;
        return UnitBaseAttributeKind.Unknown;
    }

#if !CONTENT_JSON_OFFLINE
    public int GetAttributeValue(StringName attribute_id)
    {
        switch (ToAttributeKind(attribute_id))
        {
            case UnitBaseAttributeKind.Strength:
                return strength;
            case UnitBaseAttributeKind.Agility:
                return agility;
            case UnitBaseAttributeKind.Constitution:
                return constitution;
            case UnitBaseAttributeKind.Perception:
                return perception;
            case UnitBaseAttributeKind.Intelligence:
                return intelligence;
            case UnitBaseAttributeKind.Willpower:
                return willpower;
        }
        return custom_stats.Get(attribute_id);
    }

    public void SetAttributeValue(StringName attribute_id, int value)
    {
        switch (ToAttributeKind(attribute_id))
        {
            case UnitBaseAttributeKind.Strength:
                strength = value;
                return;
            case UnitBaseAttributeKind.Agility:
                agility = value;
                return;
            case UnitBaseAttributeKind.Constitution:
                constitution = value;
                return;
            case UnitBaseAttributeKind.Perception:
                perception = value;
                return;
            case UnitBaseAttributeKind.Intelligence:
                intelligence = value;
                return;
            case UnitBaseAttributeKind.Willpower:
                willpower = value;
                return;
        }
        custom_stats.Set(attribute_id, value);
    }

    public int GetHiddenLuckAtBirth() =>
        GetAttributeValue(ToStringName(UnitBaseAttributeKind.HiddenLuckAtBirth));

    public int GetFaithLuckBonus() =>
        GetAttributeValue(ToStringName(UnitBaseAttributeKind.FaithLuckBonus));

    public int GetEffectiveLuck() =>
        Mathf.Clamp(
            GetHiddenLuckAtBirth() + GetFaithLuckBonus(),
            EffectiveLuckMin,
            EffectiveLuckMax
        );

    public int GetCombatLuckScore() =>
        Mathf.Min(
            CombatLuckScoreMax,
            Mathf.Max(0, GetHiddenLuckAtBirth())
                + Mathf.FloorToInt(Mathf.Max(0, GetFaithLuckBonus()) / 2.0f)
        );

    public int GetDropLuck() => Mathf.Clamp(GetEffectiveLuck(), EffectiveLuckMin, DropLuckMax);

    public UnitBaseAttributes DuplicateState()
    {
        return new UnitBaseAttributes
        {
            strength = strength,
            agility = agility,
            constitution = constitution,
            perception = perception,
            intelligence = intelligence,
            willpower = willpower,
            custom_stats = custom_stats?.DuplicateState() ?? new UnitCustomStatMap(),
        };
    }

    public GDictionary ToDictionary()
    {
        return new GDictionary
        {
            ["strength"] = strength,
            ["agility"] = agility,
            ["constitution"] = constitution,
            ["perception"] = perception,
            ["intelligence"] = intelligence,
            ["willpower"] = willpower,
            ["custom_stats"] = custom_stats.ToDictionary(),
        };
    }

    public static UnitBaseAttributes FromDictionary(GDictionary data) =>
        FromDictionary(data, out _);

    /// <paramref name="failureReason"/> 说明是哪个字段让解码失败（成功时为空）。
    public static UnitBaseAttributes FromDictionary(GDictionary data, out string failureReason)
    {
        failureReason = "";
        if (
            !HasExactFields(
                data,
                new[]
                {
                    "strength",
                    "agility",
                    "constitution",
                    "perception",
                    "intelligence",
                    "willpower",
                    "custom_stats",
                }
            )
        )
        {
            failureReason = "base_attributes: field set does not match the current schema";
            return null;
        }

        var customStatsValue = data["custom_stats"];
        if (customStatsValue.VariantType != Variant.Type.Dictionary)
        {
            failureReason =
                "custom_stats: expected Dictionary, got " + customStatsValue.VariantType;
            return null;
        }

        foreach (StringName attributeId in GetBaseAttributeIdsTyped())
        {
            if (data[attributeId.ToString()].VariantType != Variant.Type.Int)
            {
                failureReason =
                    $"{attributeId}: expected Int, got {data[attributeId.ToString()].VariantType}";
                return null;
            }
        }

        UnitCustomStatMap parsedCustomStats;
        try
        {
            parsedCustomStats = UnitCustomStatMap.FromDictionary(
                customStatsValue.AsGodotDictionary()
            );
        }
        catch (ArgumentException exception)
        {
            failureReason = $"custom_stats: {exception.Message}";
            return null;
        }

        return new UnitBaseAttributes
        {
            strength = data["strength"].AsInt32(),
            agility = data["agility"].AsInt32(),
            constitution = data["constitution"].AsInt32(),
            perception = data["perception"].AsInt32(),
            intelligence = data["intelligence"].AsInt32(),
            willpower = data["willpower"].AsInt32(),
            custom_stats = parsedCustomStats,
        };
    }

    private static bool HasExactFields(
        GDictionary data,
        IReadOnlyCollection<string> expectedFields
    )
    {
        if (data.Count != expectedFields.Count)
        {
            return false;
        }
        foreach (string fieldName in expectedFields)
        {
            if (!data.ContainsKey(fieldName))
            {
                return false;
            }
        }
        return true;
    }

#endif
}
```

```csharp
// scripts/player/progression/UnitSkillProgress.cs
using System.Collections.Generic;
using Godot;

internal enum UnitSkillGrantSourceType
{
    Unknown,
    Player,
    Profession,
    Race,
    Subrace,
    Ascension,
    Bloodline,
}

public class UnitSkillProgress
{
    private static readonly StringName GrantedSourcePlayer = "player";
    private static readonly StringName GrantedSourceProfession = "profession";
    private static readonly StringName GrantedSourceRace = "race";
    private static readonly StringName GrantedSourceSubrace = "subrace";
    private static readonly StringName GrantedSourceAscension = "ascension";
    private static readonly StringName GrantedSourceBloodline = "bloodline";

    private static readonly string[] TO_DICT_FIELDS =
    {
        "skill_id",
        "is_learned",
        "skill_level",
        "current_mastery",
        "total_mastery_earned",
        "is_core",
        "assigned_profession_id",
        "merged_from_skill_ids",
        "mastery_from_training",
        "mastery_from_battle",
        "profession_granted_by",
        "granted_source_type",
        "granted_source_id",
    };

    public StringName skill_id = "";

    public bool is_learned;

    public int skill_level;

    public int current_mastery;

    public int total_mastery_earned;

    public bool is_core;

    public StringName assigned_profession_id = "";

    public StringNameList merged_from_skill_ids = new();

    public int mastery_from_training;

    public int mastery_from_battle;

    public StringName profession_granted_by = "";

    public StringName granted_source_type = GrantedSourcePlayer;
    internal UnitSkillGrantSourceType GrantedSourceTypeKind
    {
        get => ToGrantSourceType(granted_source_type);
        set => granted_source_type = ToStringName(value);
    }

    public StringName granted_source_id = "";





    public bool IsMaxLevel(int maxLevel) => skill_level >= maxLevel;

    public void ClearProfessionAssignment() => assigned_profession_id = "";

    public UnitSkillProgress DuplicateState()
    {
        return new UnitSkillProgress
        {
            skill_id = skill_id,
            is_learned = is_learned,
            skill_level = skill_level,
            current_mastery = current_mastery,
            total_mastery_earned = total_mastery_earned,
            is_core = is_core,
            assigned_profession_id = assigned_profession_id,
            merged_from_skill_ids = merged_from_skill_ids?.Duplicate() ?? new StringNameList(),
            mastery_from_training = mastery_from_training,
            mastery_from_battle = mastery_from_battle,
            profession_granted_by = profession_granted_by,
            granted_source_type = granted_source_type,
            granted_source_id = granted_source_id,
        };
    }

    public Godot.Collections.Dictionary ToDictionary()
    {
        return new Godot.Collections.Dictionary
        {
            { "skill_id", (string)skill_id },
            { "is_learned", is_learned },
            { "skill_level", skill_level },
            { "current_mastery", current_mastery },
            { "total_mastery_earned", total_mastery_earned },
            { "is_core", is_core },
            { "assigned_profession_id", (string)assigned_profession_id },
            {
                "merged_from_skill_ids",
                ProgressionDataUtils.string_name_array_to_string_array(merged_from_skill_ids)
            },
            { "mastery_from_training", mastery_from_training },
            { "mastery_from_battle", mastery_from_battle },
            { "profession_granted_by", (string)profession_granted_by },
            { "granted_source_type", (string)granted_source_type },
            { "granted_source_id", (string)granted_source_id },
        };
    }

    public static UnitSkillProgress FromDictionary(Godot.Collections.Dictionary data)
    {
        if (!_has_exact_fields(data, TO_DICT_FIELDS))
            return null;

        if (data["merged_from_skill_ids"].VariantType != Variant.Type.Array)
            return null;

        var skillId = _parse_string_name_field(data["skill_id"], false, out bool ok1);

        if (!ok1)
            return null;

        foreach (
            string bf in new[]
            {
                "is_learned",
                "is_core",
            }
        )
            if (data[bf].VariantType != Variant.Type.Bool)
                return null;

        foreach (
            string inf in new[]
            {
                "skill_level",
                "current_mastery",
                "total_mastery_earned",
                "mastery_from_training",
                "mastery_from_battle",
            }
        )
        {
            var iv = data[inf];

            if (iv.VariantType != Variant.Type.Int || iv.AsInt32() < 0)
                return null;
        }

        var assignedProf = _parse_string_name_field(
            data["assigned_profession_id"],
            true,
            out bool ok2
        );

        if (!ok2)
            return null;

        var profGrantedBy = _parse_string_name_field(
            data["profession_granted_by"],
            true,
            out bool ok3
        );

        if (!ok3)
            return null;

        var grantSourceType = _parse_string_name_field(
            data["granted_source_type"],
            false,
            out bool ok4
        );

        UnitSkillGrantSourceType grantSourceKind = ToGrantSourceType(grantSourceType);
        if (!ok4 || grantSourceKind == UnitSkillGrantSourceType.Unknown)
            return null;

        var grantSourceId = _parse_string_name_field(
            data["granted_source_id"],
            grantSourceKind == UnitSkillGrantSourceType.Player,
            out bool ok5
        );
        if (!ok5)
            return null;

        var mergedIds = _parse_unique_string_name_array(
            data["merged_from_skill_ids"].AsGodotArray()
        );

        if (mergedIds == null)
            return null;

        bool isLearned = _read_bool(data, "is_learned");

        if (!isLearned)
        {
            if (data["skill_level"].AsInt32() != 0)
                return null;

            if (data["current_mastery"].AsInt32() != 0)
                return null;

            if (data["total_mastery_earned"].AsInt32() != 0)
                return null;

            if (data["mastery_from_training"].AsInt32() != 0)
                return null;

            if (data["mastery_from_battle"].AsInt32() != 0)
                return null;

            if (_read_bool(data, "is_core"))
                return null;

            if (assignedProf != "")
                return null;

            if (mergedIds.Count > 0)
                return null;

            if (profGrantedBy != "")
                return null;

        }

        int curMastery = data["current_mastery"].AsInt32();

        int totalMastery = data["total_mastery_earned"].AsInt32();

        int mTraining = data["mastery_from_training"].AsInt32();

        int mBattle = data["mastery_from_battle"].AsInt32();

        if (curMastery > totalMastery)
            return null;

        if (mTraining + mBattle > totalMastery)
            return null;

        return new UnitSkillProgress
        {
            skill_id = skillId,
            is_learned = isLearned,
            skill_level = data["skill_level"].AsInt32(),

            current_mastery = curMastery,
            total_mastery_earned = totalMastery,
            is_core = _read_bool(data, "is_core"),

            assigned_profession_id = assignedProf,
            merged_from_skill_ids = mergedIds,

            mastery_from_training = mTraining,
            mastery_from_battle = mBattle,
            profession_granted_by = profGrantedBy,

            granted_source_type = grantSourceType,
            granted_source_id = grantSourceId,




        };
    }

    internal static UnitSkillGrantSourceType ToGrantSourceType(StringName sourceType)
    {
        if (sourceType == GrantedSourcePlayer)
            return UnitSkillGrantSourceType.Player;
        if (sourceType == GrantedSourceProfession)
            return UnitSkillGrantSourceType.Profession;
        if (sourceType == GrantedSourceRace)
            return UnitSkillGrantSourceType.Race;
        if (sourceType == GrantedSourceSubrace)
            return UnitSkillGrantSourceType.Subrace;
        if (sourceType == GrantedSourceAscension)
            return UnitSkillGrantSourceType.Ascension;
        if (sourceType == GrantedSourceBloodline)
            return UnitSkillGrantSourceType.Bloodline;
        return UnitSkillGrantSourceType.Unknown;
    }

    internal static StringName ToStringName(UnitSkillGrantSourceType sourceType) =>
        sourceType switch
        {
            UnitSkillGrantSourceType.Player => GrantedSourcePlayer,
            UnitSkillGrantSourceType.Profession => GrantedSourceProfession,
            UnitSkillGrantSourceType.Race => GrantedSourceRace,
            UnitSkillGrantSourceType.Subrace => GrantedSourceSubrace,
            UnitSkillGrantSourceType.Ascension => GrantedSourceAscension,
            UnitSkillGrantSourceType.Bloodline => GrantedSourceBloodline,
            _ => "",
        };

    private static StringName _parse_string_name_field(object rawValue, bool allowEmpty, out bool ok)
    {
        ok = false;
        if (rawValue is Variant value)
        {
            if (
                value.VariantType != Variant.Type.String
                && value.VariantType != Variant.Type.StringName
            )
                return new StringName("");
        }
        else if (rawValue is not string && rawValue is not StringName)
        {
            return new StringName("");
        }
        var p = ProgressionDataUtils.to_string_name(rawValue);
        if (p == "" && !allowEmpty)
            return new StringName("");
        ok = true;
        return p;
    }

    private static StringNameList _parse_unique_string_name_array(
        Godot.Collections.Array values
    )
    {
        var r = new StringNameList();
        var s = new HashSet<StringName>();
        foreach (var raw in values)
        {
            var p = _parse_string_name_field(raw, false, out bool o);
            if (!o || !s.Add(p))
                return null;
            r.Add(p);
        }
        return r;
    }

    private static bool _has_exact_fields(
        Godot.Collections.Dictionary data,
        IReadOnlyCollection<string> expected
    )
    {
        if (data.Count != expected.Count)
            return false;
        var expectedFields = new System.Collections.Generic.HashSet<string>();
        var seenFields = new System.Collections.Generic.HashSet<string>();
        foreach (string fn in expected)
            expectedFields.Add(fn);
        foreach (var key in data.Keys)
        {
            if (
                key.VariantType != Variant.Type.String
                && key.VariantType != Variant.Type.StringName
            )
                return false;
            string fieldName = key.AsString();
            if (!expectedFields.Contains(fieldName))
                return false;
            if (seenFields.Contains(fieldName))
                return false;
            seenFields.Add(fieldName);
        }
        return seenFields.Count == expectedFields.Count;
    }

    private static bool _read_bool(Godot.Collections.Dictionary data, string key)
    {
        if (data == null || !data.ContainsKey(key))
            return false;
        Variant value = data[key];
        return value.VariantType == Variant.Type.Bool && value.AsBool();
    }
}
```

```csharp
// scripts/player/progression/definitions/PracticeCatalogDefinition.cs
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;

internal enum PracticeStageBasis { Age, Growth }

internal sealed class PracticeMethodDefinition
{
    internal PracticeMethodDefinition(StringName skillId, UnitBaseAttributeKind mainAttribute,
        int[] capacityPercent, int[] speedPercent, int recoveryPercent)
    {
        SkillId = skillId; MainAttribute = mainAttribute;
        CapacityPercent = Array.AsReadOnly((int[])capacityPercent.Clone());
        SpeedPercent = Array.AsReadOnly((int[])speedPercent.Clone());
        RecoveryPercent = recoveryPercent;
    }
    internal StringName SkillId { get; }
    internal UnitBaseAttributeKind MainAttribute { get; }
    internal IReadOnlyList<int> CapacityPercent { get; }
    internal IReadOnlyList<int> SpeedPercent { get; }
    internal int RecoveryPercent { get; }
}

internal sealed class PracticeStageDefinition
{
    internal PracticeStageDefinition(StringName stageId, int mpPercent, int auraPercent)
    { StageId = stageId; MpPercent = mpPercent; AuraPercent = auraPercent; }
    internal StringName StageId { get; }
    internal int MpPercent { get; }
    internal int AuraPercent { get; }
}

internal sealed class PracticeIdentityDefinition
{
    internal PracticeIdentityDefinition(StringName subraceId, StringName raceId, PracticeStageBasis stageBasis,
        StringName profileId, int mpPercent, int auraPercent, Dictionary<StringName, PracticeStageDefinition> stages)
    {
        SubraceId = subraceId; RaceId = raceId; StageBasis = stageBasis; ProfileId = profileId;
        MpPercent = mpPercent; AuraPercent = auraPercent;
        Stages = new ReadOnlyDictionary<StringName, PracticeStageDefinition>(new Dictionary<StringName, PracticeStageDefinition>(stages));
    }
    internal StringName SubraceId { get; }
    internal StringName RaceId { get; }
    internal PracticeStageBasis StageBasis { get; }
    internal StringName ProfileId { get; }
    internal int MpPercent { get; }
    internal int AuraPercent { get; }
    internal IReadOnlyDictionary<StringName, PracticeStageDefinition> Stages { get; }
}

internal sealed class PracticeCatalogDefinition
{
    internal PracticeCatalogDefinition(Dictionary<StringName, PracticeMethodDefinition> methods,
        Dictionary<StringName, PracticeIdentityDefinition> identities)
    {
        Methods = new ReadOnlyDictionary<StringName, PracticeMethodDefinition>(new Dictionary<StringName, PracticeMethodDefinition>(methods));
        Identities = new ReadOnlyDictionary<StringName, PracticeIdentityDefinition>(new Dictionary<StringName, PracticeIdentityDefinition>(identities));
    }
    internal IReadOnlyDictionary<StringName, PracticeMethodDefinition> Methods { get; }
    internal IReadOnlyDictionary<StringName, PracticeIdentityDefinition> Identities { get; }
}
```

```csharp
// scripts/systems/progression/PracticeSkillLearnStatus.cs
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public sealed class PracticeSkillLearnStatus
{
    public readonly bool IsPracticeSkill;
    public readonly StringName TrackType;
    public readonly bool CanLearn;
    public readonly bool NeedsReplacement;
    public readonly StringName ExistingSkillId;
    public readonly int PredictedLevel;
    public readonly string ErrorCode;

    private PracticeSkillLearnStatus(
        bool isPracticeSkill,
        StringName trackType,
        bool canLearn,
        bool needsReplacement,
        StringName existingSkillId,
        int predictedLevel,
        string errorCode
    )
    {
        IsPracticeSkill = isPracticeSkill;
        TrackType = trackType;
        CanLearn = canLearn;
        NeedsReplacement = needsReplacement;
        ExistingSkillId = existingSkillId;
        PredictedLevel = predictedLevel;
        ErrorCode = errorCode ?? "";
    }

    public static PracticeSkillLearnStatus NonPractice() =>
        new(false, "", false, false, "", 0, "");

    public static PracticeSkillLearnStatus Practice(
        StringName trackType,
        bool canLearn,
        bool needsReplacement,
        StringName existingSkillId,
        string errorCode = ""
    ) =>
        new(true, trackType, canLearn, needsReplacement, existingSkillId, 0, errorCode);

    public PracticeSkillLearnStatus WithPredictedLevel(int predictedLevel) =>
        new(
            IsPracticeSkill,
            TrackType,
            CanLearn,
            NeedsReplacement,
            ExistingSkillId,
            predictedLevel,
            ErrorCode
        );

    public GDictionary ToCanLearnDictionary()
    {
        var result = new GDictionary
        {
            ["can_learn"] = CanLearn,
            ["needs_replacement"] = NeedsReplacement,
            ["existing_skill_id"] = ExistingSkillId,
        };
        if (!string.IsNullOrEmpty(ErrorCode))
            result["error_code"] = ErrorCode;
        return result;
    }

    public GDictionary ToLearnedStatusDictionary()
    {
        if (!IsPracticeSkill)
        {
            return new GDictionary
            {
                ["is_practice_skill"] = false,
                ["track_type"] = "",
                ["is_learned_direct"] = false,
                ["needs_replacement"] = false,
                ["existing_skill_id"] = "",
                ["predicted_level"] = 0,
            };
        }

        var result = ToCanLearnDictionary();
        result["is_practice_skill"] = true;
        result["track_type"] = TrackType;
        if (NeedsReplacement)
            result["predicted_level"] = PredictedLevel;
        return result;
    }
}
```

```csharp
// scripts/systems/progression/PracticeGrowthRules.cs
using System;
using System.Numerics;

public enum PracticeGrowthResource
{
    Mp,
    Aura,
}

public readonly record struct PracticeGrowthAdvanceResult(int Capacity, BigInteger InvestedWork);

/// <summary>
/// Pure v16 cultivation arithmetic. Every BigInteger work value is measured in 1e-15 units.
/// A canonical fixed-point potential makes point prices telescope exactly, independently of batching.
/// </summary>
public static class PracticeGrowthRules
{
    public static readonly BigInteger FineUnitsPerWork = BigInteger.Pow(10, 15);
    private static readonly decimal CliffWork = 0.8m - Log(0.3m) / 3.5m;

    public static int Threshold(PracticeGrowthResource resource, int tier, int skillLevel,
        int characterLevel, int racePercent, int stagePercent, int capPercent,
        decimal potentialMultiplier = 1m)
    {
        ValidateInputs(resource, tier, skillLevel, characterLevel, racePercent, stagePercent, capPercent);
        if (potentialMultiplier <= 0) throw new ArgumentOutOfRangeException(nameof(potentialMultiplier));
        int n = characterLevel - 1;
        int baseline = resource == PracticeGrowthResource.Mp
            ? 100 + 80 * n + 50 * n * n : 80 + 60 * n + 35 * n * n;
        var (multiplier, denominator) = DecimalFraction(potentialMultiplier);
        BigInteger numerator = (BigInteger)baseline * racePercent * stagePercent
            * (4 + tier + skillLevel) * capPercent * multiplier;
        denominator *= 4_000_000;
        // Positive midpoint rounding matches the authored S formula (unlike work's ties-to-even).
        BigInteger rounded = BigInteger.DivRem(numerator, denominator, out var remainder);
        if (remainder * 2 >= denominator) rounded++;
        if (rounded < 1) rounded = 1;
        if (rounded > int.MaxValue) throw new OverflowException("Practice threshold exceeds Int32 capacity.");
        return (int)rounded;
    }

    public static BigInteger QuantizeDailyWork(PracticeGrowthResource resource, int tier, int skillLevel,
        int characterLevel, int racePercent, int stagePercent, int speedPercent,
        decimal attributeEfficiency = 1m, decimal growthMultiplier = 1m)
    {
        ValidateInputs(resource, tier, skillLevel, characterLevel, racePercent, stagePercent, speedPercent);
        if (attributeEfficiency <= 0) throw new ArgumentOutOfRangeException(nameof(attributeEfficiency));
        if (growthMultiplier <= 0) throw new ArgumentOutOfRangeException(nameof(growthMultiplier));
        int q = tier + skillLevel;
        decimal baseline = resource == PracticeGrowthResource.Mp ? 0.25m + 0.15m * q : 0.20m + 0.12m * q;
        decimal tierEfficiency = tier switch { 0 => 1m, 1 => 1.1m, 2 => 1.25m, _ => 1.45m };
        decimal potential = Sqrt((decimal)racePercent * stagePercent / 10_000m);
        decimal daily = checked(baseline * tierEfficiency * (1m + 0.25m * (characterLevel - 1))
            * potential * (speedPercent / 100m) * attributeEfficiency * growthMultiplier);
        return QuantizeWork(daily);
    }

    public static BigInteger QuantizeWork(decimal work)
    {
        if (work < 0) throw new ArgumentOutOfRangeException(nameof(work));
        var (numerator, denominator) = DecimalFraction(work);
        return RoundEven(numerator * FineUnitsPerWork, denominator);
    }

    public static decimal AttributeEfficiency(int mainAttribute, int willpower, bool mainIsWillpower)
    {
        if (mainAttribute < 1 || willpower < 1) throw new ArgumentOutOfRangeException(nameof(mainAttribute));
        decimal modifier = decimal.Floor(((decimal)mainAttribute - 10) / 2);
        if (!mainIsWillpower) modifier += decimal.Floor(((decimal)willpower - 10) / 2);
        return Math.Clamp(100m + 2m * modifier, 80m, 140m) / 100m;
    }

    public static double Efficiency(double capacity, int threshold)
    {
        if (!double.IsFinite(capacity) || capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        ValidateThreshold(threshold);
        double x = capacity / threshold;
        return x <= 0.8 ? 1 : x < 1 ? 1 - 3.5 * (x - 0.8) : 0.01 / (x * x);
    }

    public static BigInteger Price(int capacity, int threshold)
    {
        ValidateCapacity(capacity, threshold);
        return PotentialFine((long)capacity + 1, threshold) - PotentialFine(capacity, threshold);
    }

    public static BigInteger WorkBetween(int from, int to, int threshold)
    {
        ValidateCapacity(from, threshold);
        if (to < from) throw new ArgumentOutOfRangeException(nameof(to));
        return PotentialFine(to, threshold) - PotentialFine(from, threshold);
    }

    public static BigInteger Reprice(BigInteger invested, int oldThreshold, int newThreshold, int capacity)
    {
        BigInteger oldPrice = Price(capacity, oldThreshold);
        if (invested < 0 || invested >= oldPrice) throw new ArgumentOutOfRangeException(nameof(invested));
        BigInteger newPrice = Price(capacity, newThreshold);
        BigInteger result = RoundEven(invested * newPrice, oldPrice);
        // At fixed precision the nearest proper fraction can be one fine unit below completion.
        // Repricing is never permitted to turn incomplete progress into a granted integer point.
        return BigInteger.Min(result, newPrice - 1);
    }

    public static PracticeGrowthAdvanceResult AddWork(int capacity, BigInteger invested,
        int threshold, BigInteger work)
    {
        BigInteger price = Price(capacity, threshold);
        if (invested < 0 || invested >= price) throw new ArgumentOutOfRangeException(nameof(invested));
        if (work < 0) throw new ArgumentOutOfRangeException(nameof(work));
        BigInteger available = invested + work;
        if (available < price) return new(capacity, available);
        if (capacity == int.MaxValue) throw new OverflowException("Earned practice capacity exceeds Int32.");

        BigInteger start = PotentialFine(capacity, threshold);
        int low = capacity, high;
        long span = 1;
        while (true)
        {
            high = (int)Math.Min(int.MaxValue, (long)capacity + span);
            if (PotentialFine(high, threshold) - start > available) break;
            low = high;
            if (high == int.MaxValue) break;
            span *= 2;
        }
        while (low < high)
        {
            int middle = (int)((long)low + ((long)high - low + 1) / 2);
            if (PotentialFine(middle, threshold) - start <= available) low = middle;
            else high = middle - 1;
        }
        BigInteger remaining = available - (PotentialFine(low, threshold) - start);
        if (remaining >= Price(low, threshold))
            throw new OverflowException("Earned practice capacity exceeds Int32.");
        return new(low, remaining);
    }

    /// <summary>Diagnostic continuous reference only; never used to accumulate production progress.</summary>
    public static double ContinuousCapacity(int capacity, BigInteger invested, int threshold)
    {
        BigInteger price = Price(capacity, threshold);
        if (invested < 0 || invested >= price) throw new ArgumentOutOfRangeException(nameof(invested));
        double w = (double)(PotentialFine(capacity, threshold) + invested)
            / (double)FineUnitsPerWork / threshold;
        double cliff = (double)CliffWork;
        if (w <= 0.8) return w * threshold;
        if (w < cliff) return threshold * (0.8 + (1 - Math.Exp(-3.5 * (w - 0.8))) / 3.5);
        return threshold * Math.Cbrt(1 + 0.03 * (w - cliff));
    }

    private static BigInteger PotentialFine(long capacity, int threshold)
    {
        if (capacity * 5 <= (long)threshold * 4) return (BigInteger)capacity * FineUnitsPerWork;
        if (capacity < threshold)
        {
            decimal efficiency = (38m * threshold - 35m * capacity) / (10m * threshold);
            return QuantizeWork(threshold * (0.8m - Log(efficiency) / 3.5m));
        }
        BigInteger b = capacity, s = threshold;
        // Factored difference of cubes, evaluated as an exact rational before quantization.
        BigInteger tailNumerator = (b - s) * (b * b + b * s + s * s) * 100 * FineUnitsPerWork;
        return QuantizeWork(threshold * CliffWork) + RoundEven(tailNumerator, 3 * s * s);
    }

    private static BigInteger RoundEven(BigInteger numerator, BigInteger denominator)
    {
        BigInteger quotient = BigInteger.DivRem(numerator, denominator, out var remainder);
        int comparison = (remainder * 2).CompareTo(denominator);
        return comparison > 0 || (comparison == 0 && !quotient.IsEven) ? quotient + 1 : quotient;
    }

    private static (BigInteger Numerator, BigInteger Denominator) DecimalFraction(decimal value)
    {
        int[] bits = decimal.GetBits(value);
        BigInteger numerator = (BigInteger)(uint)bits[0] + ((BigInteger)(uint)bits[1] << 32)
            + ((BigInteger)(uint)bits[2] << 64);
        if (value < 0) numerator = -numerator;
        return (numerator, BigInteger.Pow(10, (bits[3] >> 16) & 0xff));
    }

    private static decimal Log(decimal value)
    {
        // Our only logarithm inputs are in [.3,1]. The atanh series converges geometrically.
        decimal z = (value - 1) / (value + 1), zSquared = z * z;
        decimal power = z, sum = z;
        for (int denominator = 3; denominator < 1000; denominator += 2)
        {
            power *= zSquared;
            decimal next = sum + power / denominator;
            if (next == sum) return 2 * sum;
            sum = next;
        }
        throw new ArithmeticException("Practice logarithm failed to converge.");
    }

    private static decimal Sqrt(decimal value)
    {
        decimal estimate = (decimal)Math.Sqrt((double)value);
        for (int i = 0; i < 32; i++)
        {
            decimal next = (estimate + value / estimate) / 2;
            if (Math.Abs(next - estimate) <= 0.00000000000000000001m) return next;
            estimate = next;
        }
        throw new ArithmeticException("Practice square root failed to converge.");
    }

    private static void ValidateCapacity(int capacity, int threshold)
    {
        if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        ValidateThreshold(threshold);
    }

    private static void ValidateThreshold(int threshold)
    {
        if (threshold <= 0) throw new ArgumentOutOfRangeException(nameof(threshold));
    }

    private static void ValidateInputs(PracticeGrowthResource resource, int tier, int skillLevel,
        int characterLevel, int racePercent, int stagePercent, int methodPercent)
    {
        if (resource != PracticeGrowthResource.Mp && resource != PracticeGrowthResource.Aura)
            throw new ArgumentOutOfRangeException(nameof(resource));
        if (tier < 0 || tier > 3) throw new ArgumentOutOfRangeException(nameof(tier));
        if (skillLevel < 0 || skillLevel > 5) throw new ArgumentOutOfRangeException(nameof(skillLevel));
        if (characterLevel < 1 || characterLevel > 20) throw new ArgumentOutOfRangeException(nameof(characterLevel));
        if (racePercent <= 0 || stagePercent <= 0 || methodPercent <= 0)
            throw new ArgumentOutOfRangeException(nameof(racePercent));
    }
}
```

```csharp
// scripts/systems/progression/PracticeGrowthService.cs
using System.Collections.Generic;
using Godot;

internal enum PracticeTrackKind
{
    Unknown = 0,
    Meditation,
    Cultivation,
}

public sealed partial class PracticeGrowthService
{
    private static readonly StringName TrackMeditation = "meditation";
    private static readonly StringName TrackCultivation = "cultivation";
    private static readonly HashSet<StringName> PracticeTracks = new()
    {
        TrackMeditation,
        TrackCultivation,
    };

    private const int TierBasic = 0;
    private const int TierIntermediate = 1;
    private const int TierAdvanced = 2;
    private const int TierUltimate = 3;

    private static readonly StringName MpMaxAttr = "mp_max";
    private static readonly StringName AuraMaxAttr = "aura_max";

    private readonly Dictionary<StringName, SkillDefinition> _skillDefinitions = new();

    internal static StringName ToStringName(PracticeTrackKind kind)
    {
        return kind switch
        {
            PracticeTrackKind.Meditation => TrackMeditation,
            PracticeTrackKind.Cultivation => TrackCultivation,
            _ => "",
        };
    }

    internal static PracticeTrackKind ToTrackKind(StringName trackType)
    {
        if (trackType == TrackMeditation)
            return PracticeTrackKind.Meditation;
        if (trackType == TrackCultivation)
            return PracticeTrackKind.Cultivation;
        return PracticeTrackKind.Unknown;
    }

    public void Setup(
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        IReadOnlyDictionary<StringName, ProfessionDefinition> _professionDefs
    )
    {
        _skillDefinitions.Clear();
        if (skillDefinitions == null)
            return;
        foreach (KeyValuePair<StringName, SkillDefinition> pair in skillDefinitions)
        {
            if (pair.Key != "" && pair.Value != null)
                _skillDefinitions[pair.Key] = pair.Value;
        }
    }

    public StringName GetTrackTypeForSkill(StringName skillId)
    {
        SkillDefinition skillDefinition = GetSkillDefinition(skillId);
        return skillDefinition != null ? GetExclusivePracticeTrack(skillDefinition) : "";
    }

    public int GetPracticeTier(StringName skillId)
    {
        SkillDefinition skillDefinition = GetSkillDefinition(skillId);
        if (skillDefinition == null)
            return -1;
        return ResolveTierValue(skillDefinition.PracticeTier);
    }

    public static int ResolveTierValue(StringName tierName)
    {
        return ResolveTierValue(SkillDefinition.ToPracticeTier(tierName));
    }

    public static StringName ResolveTierName(int tierValue)
    {
        return tierValue switch
        {
            TierBasic => SkillDefinition.ToPracticeTierName(SkillPracticeTierKind.Basic),
            TierIntermediate => SkillDefinition.ToPracticeTierName(SkillPracticeTierKind.Intermediate),
            TierAdvanced => SkillDefinition.ToPracticeTierName(SkillPracticeTierKind.Advanced),
            TierUltimate => SkillDefinition.ToPracticeTierName(SkillPracticeTierKind.Ultimate),
            _ => "",
        };
    }

    public StringName GetActivePracticeSkill(UnitProgress unitProgress, StringName trackType)
    {
        List<StringName> activeSkillIds = GetActivePracticeSkillIds(unitProgress, trackType);
        return activeSkillIds.Count == 1 ? activeSkillIds[0] : "";
    }

    public PracticeSkillLearnStatus CanLearnPracticeSkillTyped(
        StringName skillId,
        UnitProgress unitProgress
    )
    {
        StringName trackType = GetTrackTypeForSkill(skillId);
        if (trackType == "")
            return PracticeSkillLearnStatus.NonPractice();
        if (!HasValidPracticeTier(skillId))
            return PracticeSkillLearnStatus.Practice(trackType, false, false, "");

        List<StringName> existingSkillIds = GetActivePracticeSkillIds(unitProgress, trackType);
        if (existingSkillIds.Count > 1)
        {
            return PracticeSkillLearnStatus.Practice(
                trackType,
                false,
                false,
                "",
                "ambiguous_existing_practice_track"
            );
        }

        StringName existingSkillId = existingSkillIds.Count == 1 ? existingSkillIds[0] : "";
        if (existingSkillId == "")
            return GetPracticeTier(skillId) == 0
                ? PracticeSkillLearnStatus.Practice(trackType, true, false, "")
                : PracticeSkillLearnStatus.Practice(trackType, false, false, "", "basic_practice_required");
        if (existingSkillId == skillId)
            return PracticeSkillLearnStatus.Practice(trackType, false, false, existingSkillId);
        int requiredLevels = GetPracticeTier(skillId) - GetPracticeTier(existingSkillId);
        if (requiredLevels > (unitProgress.GetSkillProgress(existingSkillId)?.skill_level ?? 0))
            return PracticeSkillLearnStatus.Practice(trackType, false, false, existingSkillId, "insufficient_practice_depth");
        return PracticeSkillLearnStatus.Practice(trackType, false, true, existingSkillId);
    }

    public int CalculateReplacementLevel(
        StringName oldSkillId,
        StringName newSkillId,
        UnitProgress unitProgress
    )
    {
        int oldTier = GetPracticeTier(oldSkillId);
        int newTier = GetPracticeTier(newSkillId);
        if (oldTier < 0 || newTier < 0)
            return -1;

        UnitSkillProgress oldSkillProgress = unitProgress?.GetSkillProgress(oldSkillId);
        int oldLevel = oldSkillProgress?.skill_level ?? 0;
        SkillDefinition newSkillDefinition = GetSkillDefinition(newSkillId);
        if (newSkillDefinition == null)
            return 0;

        int rawNewLevel = oldLevel + (oldTier - newTier);
        int maxLevel =
            newSkillDefinition.MaxLevel >= 0
                ? Mathf.Max(newSkillDefinition.MaxLevel, 0)
                : 999;
        if (newSkillDefinition.DynamicMaxLevelStatId != "")
        {
            int absoluteMax = SkillEffectiveMaxLevelRules.GetEffectiveAbsoluteMaxLevel(
                newSkillDefinition,
                unitProgress
            );
            if (absoluteMax > 0)
                maxLevel = Mathf.Min(maxLevel, absoluteMax);
        }
        return Mathf.Clamp(rawNewLevel, 0, maxLevel);
    }

    public bool ApplyReplacement(StringName newSkillId, UnitProgress unitProgress)
    {
        return ApplyReplacement(newSkillId, unitProgress, false);
    }

    public bool ApplyReplacement(
        StringName newSkillId,
        UnitProgress unitProgress,
        bool formalLearningVerified
    )
    {
        if (!formalLearningVerified)
            return false;

        StringName trackType = GetTrackTypeForSkill(newSkillId);
        if (trackType == "")
            return false;

        PracticeSkillLearnStatus learnResult = CanLearnPracticeSkillTyped(
            newSkillId,
            unitProgress
        );
        if (!learnResult.NeedsReplacement)
            return false;

        StringName oldSkillId = learnResult.ExistingSkillId;
        if (oldSkillId == "")
            return false;

        int predictedLevel = CalculateReplacementLevel(oldSkillId, newSkillId, unitProgress);
        if (predictedLevel < 0)
            return false;

        ClearReplacedSkillReferences(unitProgress, oldSkillId);
        unitProgress.RemoveSkillProgress(oldSkillId);

        UnitSkillProgress newSkillProgress = new()
        {
            skill_id = newSkillId,
            is_learned = true,
            skill_level = predictedLevel,
        };
        unitProgress.SetSkillProgress(newSkillProgress);
        return true;
    }

    public PracticeSkillLearnStatus GetSkillLearnedStatusTyped(
        StringName skillId,
        UnitProgress unitProgress
    )
    {
        StringName trackType = GetTrackTypeForSkill(skillId);
        if (trackType == "")
            return PracticeSkillLearnStatus.NonPractice();

        PracticeSkillLearnStatus result = CanLearnPracticeSkillTyped(skillId, unitProgress);
        return result.NeedsReplacement
            ? result.WithPredictedLevel(
                CalculateReplacementLevel(result.ExistingSkillId, skillId, unitProgress)
            )
            : result;
    }

    public bool InjectFirstUnlockStartingValues(PartyMemberState memberState, StringName trackType)
    {
        if (memberState?.progression == null || GetActivePracticeSkill(memberState.progression, trackType) == "")
            return false;
        bool mp = ToTrackKind(trackType) == PracticeTrackKind.Meditation;
        var state = mp ? memberState.progression.PracticeState.Mp : memberState.progression.PracticeState.Aura;
        if (state.SeedGranted)
            return false;
        var attrs = memberState.progression.unit_base_attributes;
        StringName attribute = mp ? MpMaxAttr : AuraMaxAttr;
        int previous = attrs.GetAttributeValue(attribute);
        int seed = mp ? 100 : 80;
        attrs.SetAttributeValue(attribute, System.Math.Max(previous, seed));
        state.SeedGranted = true;
        return previous == 0;
    }

    public static string GetTrackDisplayName(StringName trackType)
    {
        return ToTrackKind(trackType) == PracticeTrackKind.Meditation ? "冥想" : "修炼";
    }

    public static string GetTierDisplayName(int tierValue)
    {
        return tierValue switch
        {
            TierBasic => "基础",
            TierIntermediate => "进阶",
            TierAdvanced => "高阶",
            TierUltimate => "终极",
            _ => "",
        };
    }

    private SkillDefinition GetSkillDefinition(StringName skillId)
    {
        return _skillDefinitions.TryGetValue(skillId, out SkillDefinition skillDefinition)
            ? skillDefinition
            : null;
    }

    private static StringName GetExclusivePracticeTrack(SkillDefinition skillDefinition)
    {
        if (skillDefinition == null)
            return "";

        StringName matchedTrack = "";
        int matchedCount = 0;
        foreach (StringName trackType in PracticeTracks)
        {
            if (skillDefinition.HasTag(trackType))
            {
                matchedTrack = trackType;
                matchedCount += 1;
            }
        }
        if (matchedCount != 1 || skillDefinition.Tags.Count != 1)
            return "";
        return matchedTrack;
    }

    private bool HasValidPracticeTier(StringName skillId)
    {
        SkillDefinition skillDefinition = GetSkillDefinition(skillId);
        return skillDefinition != null && ResolveTierValue(skillDefinition.PracticeTier) >= 0;
    }

    private static int ResolveTierValue(SkillPracticeTierKind tierKind)
    {
        return tierKind switch
        {
            SkillPracticeTierKind.Basic => TierBasic,
            SkillPracticeTierKind.Intermediate => TierIntermediate,
            SkillPracticeTierKind.Advanced => TierAdvanced,
            SkillPracticeTierKind.Ultimate => TierUltimate,
            _ => -1,
        };
    }

    private List<StringName> GetActivePracticeSkillIds(
        UnitProgress unitProgress,
        StringName trackType
    )
    {
        List<StringName> activeSkillIds = new();
        if (unitProgress == null || !PracticeTracks.Contains(trackType))
            return activeSkillIds;

        foreach (StringName skillId in unitProgress.GetSortedSkillIdsTyped())
        {
            UnitSkillProgress skillProgress = unitProgress.GetSkillProgress(skillId);
            if (skillProgress == null || !skillProgress.is_learned)
                continue;
            if (GetTrackTypeForSkill(skillId) == trackType)
                activeSkillIds.Add(skillId);
        }
        return activeSkillIds;
    }

    private static void ClearReplacedSkillReferences(
        UnitProgress unitProgress,
        StringName oldSkillId
    )
    {
        if (unitProgress == null || oldSkillId == "")
            return;

        foreach (StringName professionId in unitProgress.GetSortedProfessionIdsTyped())
        {
            UnitProfessionProgress professionProgress = unitProgress.GetProfessionProgress(
                professionId
            );
            if (professionProgress == null)
                continue;
            if (professionProgress.core_skill_ids.Contains(oldSkillId))
            {
                professionProgress.RemoveCoreSkill(oldSkillId);
                unitProgress.SetProfessionProgress(professionProgress);
            }
        }
    }

}
```

```csharp
// scripts/systems/progression/PracticeGrowthService.Settlement.cs
using System;
using System.IO;
using System.Numerics;
using Godot;

public sealed class PracticeTrackSnapshot
{
    public PracticeGrowthResource Resource { get; init; }
    public StringName SkillId { get; init; }
    public string DisplayName { get; init; }
    public int Level { get; init; }
    public int Capacity { get; init; }
    public int Threshold { get; init; }
    public decimal DailyWork { get; init; }
    public decimal DailyRecovery { get; init; }
    public int Current { get; init; }
    public int EffectiveMaximum { get; init; }
    public decimal Mastery { get; init; }
    public decimal MasteryRequired { get; init; }
    public int NextFocusStep { get; init; }
    internal BigInteger WorkFine { get; init; }
    internal BigInteger RecoveryFine { get; init; }
}

public sealed partial class PracticeGrowthService
{
    private PracticeCatalogDefinition _practice;
    private ProgressionIdentityCatalogData _identity;

    internal void Configure(PracticeCatalogDefinition practice, ProgressionIdentityCatalogData identity)
    { _practice = practice; _identity = identity; }

    internal static PracticeTrackState Track(UnitProgress progress, PracticeGrowthResource resource) =>
        resource == PracticeGrowthResource.Mp ? progress.PracticeState.Mp : progress.PracticeState.Aura;

    internal static StringName ResourceAttribute(PracticeGrowthResource resource) =>
        resource == PracticeGrowthResource.Mp ? MpMaxAttr : AuraMaxAttr;

    internal PracticeTrackSnapshot Describe(PartyMemberState member, PracticeGrowthResource resource,
        AttributeSnapshot permanent, AttributeSnapshot effective)
    {
        var progress = member.progression;
        var trackName = resource == PracticeGrowthResource.Mp ? TrackMeditation : TrackCultivation;
        var active = GetActivePracticeSkillIds(progress, trackName);
        if (active.Count > 1)
            throw new InvalidDataException("More than one learned method in a practice track.");
        if (active.Count == 0)
            return null;
        StringName skillId = active[0];
        if (_practice == null || !_practice.Methods.TryGetValue(skillId, out var method)
            || !_practice.Identities.TryGetValue(member.subrace_id, out var identity)
            || identity.RaceId != member.race_id)
            throw new InvalidDataException($"Missing practice content for {skillId}/{member.subrace_id}.");
        StringName stageId;
        if (identity.StageBasis == PracticeStageBasis.Growth)
        {
            var profile = RacialGrowthRules.ResolveGrowthProfile(_identity, member.race_id, member.subrace_id);
            stageId = RacialGrowthRules.ResolveStage(profile, member.racial_growth_points)?.StageId ?? "";
        }
        else
            stageId = RacialGrowthRules.ResolveNaturalAgeStage(
                RacialGrowthRules.ResolveAgeProfile(_identity, member.race_id, member.subrace_id), member.biological_age_years);
        if (!identity.Stages.TryGetValue(stageId, out var stage))
            throw new InvalidDataException($"Missing practice stage {member.subrace_id}/{stageId}.");
        var skill = GetSkillDefinition(skillId);
        var learned = progress.GetSkillProgress(skillId);
        int tier = GetPracticeTier(skillId), level = learned.skill_level;
        int racial = resource == PracticeGrowthResource.Mp ? identity.MpPercent : identity.AuraPercent;
        int maturity = resource == PracticeGrowthResource.Mp ? stage.MpPercent : stage.AuraPercent;
        int will = permanent.GetValue("willpower");
        int main = permanent.GetValue(UnitBaseAttributes.ToStringName(method.MainAttribute));
        decimal efficiency = PracticeGrowthRules.AttributeEfficiency(main, will,
            method.MainAttribute == UnitBaseAttributeKind.Willpower);
        int characterLevel = Math.Clamp(progress.character_level, 1, 20);
        int threshold = PracticeGrowthRules.Threshold(resource, tier, level, characterLevel,
            racial, maturity, method.CapacityPercent[level]);
        BigInteger work = PracticeGrowthRules.QuantizeDailyWork(resource, tier, level, characterLevel,
            racial, maturity, method.SpeedPercent[level], efficiency);
        StringName attr = ResourceAttribute(resource);
        int recoveryPercent = resource == PracticeGrowthResource.Mp ? 12 + 2 * tier + level : 20 + 3 * tier + level;
        decimal recovery = ((decimal)permanent.GetValue(attr) * recoveryPercent / 100m + Math.Max(will / 5, 0))
            * method.RecoveryPercent / 100m;
        return new PracticeTrackSnapshot
        {
            Resource = resource, SkillId = skillId, DisplayName = skill.DisplayName, Level = level,
            Capacity = progress.unit_base_attributes.GetAttributeValue(attr), Threshold = threshold,
            WorkFine = work, RecoveryFine = PracticeGrowthRules.QuantizeWork(recovery),
            DailyWork = (decimal)work / (decimal)PracticeGrowthRules.FineUnitsPerWork, DailyRecovery = recovery,
            Current = resource == PracticeGrowthResource.Mp ? member.current_mp : member.current_aura,
            EffectiveMaximum = effective.GetValue(attr), Mastery = skill.MasteryPoints(learned.current_mastery),
            MasteryRequired = level >= 5 ? 0m : skill.MasteryPoints(skill.GetMasteryRequiredForLevel(level)),
            NextFocusStep = progress.PracticeState.NextFocusStep,
        };
    }

    internal static BigInteger StepShare(BigInteger daily, int remainder, out int nextRemainder)
    {
        BigInteger share = BigInteger.DivRem(daily + remainder, WorldTimeSystem.StepsPerDay, out var rest);
        nextRemainder = (int)rest;
        return share;
    }

    internal static void ApplyWork(PartyMemberState member, PracticeGrowthResource resource, int threshold, BigInteger work)
    {
        var progress = member.progression;
        var state = Track(progress, resource);
        int capacity = progress.unit_base_attributes.GetAttributeValue(ResourceAttribute(resource));
        if (state.PricingThreshold != 0 && state.InvestedWork >= PracticeGrowthRules.Price(capacity, state.PricingThreshold))
            throw new InvalidDataException("Practice unfinished work exceeds its saved point price.");
        if (state.PricingThreshold != 0 && state.PricingThreshold != threshold)
            state.InvestedWork = PracticeGrowthRules.Reprice(state.InvestedWork, state.PricingThreshold, threshold, capacity);
        var result = PracticeGrowthRules.AddWork(capacity, state.InvestedWork, threshold, work);
        progress.unit_base_attributes.SetAttributeValue(ResourceAttribute(resource), result.Capacity);
        state.InvestedWork = result.InvestedWork;
        state.PricingThreshold = threshold;
    }

    internal static void ApplyRecovery(PartyMemberState member, PracticeGrowthResource resource, BigInteger recovery, int maximum)
    {
        var state = Track(member.progression, resource);
        BigInteger whole = BigInteger.DivRem(state.RecoveryWork + recovery, PracticeGrowthRules.FineUnitsPerWork, out var rest);
        int current = resource == PracticeGrowthResource.Mp ? member.current_mp : member.current_aura;
        int missing = Math.Max(0, maximum - current);
        int amount = (int)BigInteger.Min(whole, missing);
        int next = Math.Min(maximum, checked(current + amount));
        if (resource == PracticeGrowthResource.Mp) member.SetCurrentMp(next);
        else member.SetCurrentAura(next);
        state.RecoveryWork = next >= maximum ? BigInteger.Zero : rest;
        if (next >= maximum) state.RecoveryStepRemainder = 0;
    }

    internal static void DiscardUnpaidRecovery(PracticeTrackState state)
    {
        state.RecoveryWork = BigInteger.Zero;
        state.RecoveryStepRemainder = 0;
    }
}
```

```csharp
// scripts/systems/progression/CharacterManagementModule.Practice.cs
using System;
using System.Collections.Generic;
using System.Numerics;
using Godot;

public partial class CharacterManagementModule
{
    private PracticeCatalogDefinition _practice_definitions;
    internal void ConfigurePractice(PracticeCatalogDefinition definitions) => _practice_definitions = definitions;

    internal AttributeSnapshot GetPermanentPracticeAttributes(StringName memberId)
    {
        var member = GetMemberState(memberId);
        var context = build_attribute_source_context(memberId, new EquipmentState());
        context.equipment_state = Array.Empty<AttributeModifierDefinition>();
        context.passive_state = Array.Empty<AttributeModifierDefinition>();
        context.temporary_effects = Array.Empty<AttributeModifierDefinition>();
        context.reserved_mp_max = 0;
        context.SetEffectiveAgeStage(RacialGrowthRules.ResolveAgeRule(
            RacialGrowthRules.ResolveAgeProfile(_progression_identity_catalog, member.race_id, member.subrace_id),
            member.biological_age_years), "", "");
        context.trait_attribute_modifiers = CharacterTraitService.ResolveIdentityAttributeModifiers(
            context, _trait_def_index.Values, member.trait_instances);
        var service = new AttributeService();
        service.SetupContext(context);
        return service.GetSnapshot();
    }

    internal PracticeTrackSnapshot GetPracticeSnapshot(StringName memberId, PracticeGrowthResource resource)
    {
        var member = GetMemberState(memberId);
        if (member?.progression == null || _practice_definitions == null) return null;
        return _build_practice_growth_service().Describe(member, resource,
            GetPermanentPracticeAttributes(memberId), GetMemberAttributeSnapshot(memberId));
    }

    private PracticeSkillLearnStatus ValidatePracticeLearning(PartyMemberState member, StringName skillId,
        PracticeSkillLearnStatus status)
    {
        if (!status.IsPracticeSkill || (!status.CanLearn && !status.NeedsReplacement)) return status;
        var service = _build_practice_growth_service();
        int tier = service.GetPracticeTier(skillId);
        string error = "";
        if (Math.Max(1, member.progression.character_level) < new[] { 1, 5, 10, 15 }[tier])
            error = "practice_character_level_required";
        else if (tier > 0 && _practice_definitions != null
            && _practice_definitions.Methods.TryGetValue(skillId, out var method))
        {
            var permanent = GetPermanentPracticeAttributes(member.member_id);
            int requirement = new[] { 0, 12, 14, 16 }[tier];
            if (permanent.GetValue(UnitBaseAttributes.ToStringName(method.MainAttribute)) < requirement
                && permanent.GetValue("willpower") < requirement)
                error = "practice_permanent_attribute_required";
        }
        return error.Length == 0 ? status : PracticeSkillLearnStatus.Practice(
            status.TrackType, false, false, status.ExistingSkillId, error);
    }

    internal void AdvancePracticeAndNaturalProgression(int oldStep, int newStep)
    {
        if (_party_state == null || newStep <= oldStep) return;
        var service = _build_practice_growth_service();
        for (int step = checked(oldStep + 1); ; step++)
        {
            foreach (string key in _party_state.member_states.GetSortedIdStrings())
            {
                var member = GetMemberState(new StringName(key));
                if (member?.progression == null) continue;
                var progress = member.progression;
                AttributeSnapshot permanent = null, effective = null;
                if (!member.is_dead && _practice_definitions != null)
                {
                    permanent = GetPermanentPracticeAttributes(member.member_id);
                    effective = GetMemberAttributeSnapshot(member.member_id);
                }
                foreach (var resource in new[] { PracticeGrowthResource.Mp, PracticeGrowthResource.Aura })
                {
                    var state = PracticeGrowthService.Track(progress, resource);
                    if (step <= state.LastSettledWorldStep) continue;
                    if (member.is_dead)
                        PracticeGrowthService.DiscardUnpaidRecovery(state);
                    else if (_practice_definitions != null)
                    {
                        var snapshot = service.Describe(member, resource, permanent, effective);
                        if (snapshot != null)
                        {
                            BigInteger work = PracticeGrowthService.StepShare(snapshot.WorkFine, state.WorkStepRemainder, out int workRemainder);
                            state.WorkStepRemainder = workRemainder;
                            PracticeGrowthService.ApplyWork(member, resource, snapshot.Threshold, work);
                            BigInteger recovery = PracticeGrowthService.StepShare(snapshot.RecoveryFine, state.RecoveryStepRemainder, out int recoveryRemainder);
                            state.RecoveryStepRemainder = recoveryRemainder;
                            int maximum = GetMemberAttributeSnapshot(member.member_id).GetValue(PracticeGrowthService.ResourceAttribute(resource));
                            PracticeGrowthService.ApplyRecovery(member, resource, recovery, maximum);
                            if (snapshot.Level < 5)
                                GrantSkillMasteryFromSource(member.member_id, snapshot.SkillId, 4, "training");
                        }
                    }
                    state.LastSettledWorldStep = step;
                }
                if (!member.is_dead && step % WorldTimeSystem.StepsPerDay == 0)
                    _starting_boon_resource_support_service.ApplyDailyRecovery(member, _starting_boon_definition_index, 1,
                        GetMemberAttributeSnapshot(member.member_id).GetValue(AttributeService.AURA_MAX));
            }
            AdvanceNaturalProgressionToWorldStep(step);
            foreach (string key in _party_state.member_states.GetSortedIdStrings())
                CompletePracticeFocus(GetMemberState(new StringName(key)), step);
            if (step == newStep) break;
        }
    }

    internal bool TryStartPracticeFocus(IReadOnlyDictionary<StringName, PracticeGrowthResource> selections,
        int worldStep, out string reason)
    {
        reason = "";
        if (worldStep < 0 || worldStep > int.MaxValue - WorldTimeSystem.StepsPerDay)
        { reason = "当前世界时间无法开始潜修。"; return false; }
        if (selections == null || selections.Count == 0) { reason = "请选择潜修成员和功法。"; return false; }
        var starts = new List<(PartyMemberState Member, PracticeFocusState Focus)>();
        foreach (var selection in selections)
        {
            var member = GetMemberState(selection.Key);
            if (member?.progression == null || member.is_dead
                || !Enum.IsDefined(selection.Value)) { reason = "潜修成员或功法无效。"; return false; }
            var state = member.progression.PracticeState;
            if (worldStep < state.NextFocusStep || state.Focus?.Status == PracticeFocusStatus.Running)
            { reason = "成员尚未结束潜修间隔。"; return false; }
            var snapshot = GetPracticeSnapshot(selection.Key, selection.Value);
            if (snapshot == null) { reason = "成员尚未学习对应功法。"; return false; }
            starts.Add((member, new PracticeFocusState
            {
                FocusId = $"{selection.Key}:{worldStep}", SkillId = snapshot.SkillId, Resource = selection.Value,
                StartStep = worldStep, CompletesStep = checked(worldStep + 3), Status = PracticeFocusStatus.Running,
                Threshold = snapshot.Threshold, DailyWork = snapshot.WorkFine, DailyRecovery = snapshot.RecoveryFine,
            }));
        }
        foreach (var start in starts)
        {
            start.Member.progression.PracticeState.Focus = start.Focus;
            start.Member.progression.PracticeState.NextFocusStep = checked(worldStep + WorldTimeSystem.StepsPerDay);
        }
        return true;
    }

    private void CompletePracticeFocus(PartyMemberState member, int worldStep)
    {
        var focus = member?.progression?.PracticeState.Focus;
        if (focus == null || focus.Status != PracticeFocusStatus.Running || focus.PayoutApplied) return;
        if (member.is_dead) { focus.Status = PracticeFocusStatus.Cancelled; return; }
        if (worldStep < focus.CompletesStep) return;
        PracticeGrowthService.ApplyWork(member, focus.Resource, focus.Threshold, focus.DailyWork);
        int maximum = GetMemberAttributeSnapshot(member.member_id).GetValue(PracticeGrowthService.ResourceAttribute(focus.Resource));
        PracticeGrowthService.ApplyRecovery(member, focus.Resource, focus.DailyRecovery, maximum);
        var learned = member.progression.GetSkillProgress(focus.SkillId);
        if (learned?.is_learned == true && learned.skill_level < 5)
            GrantSkillMasteryFromSource(member.member_id, focus.SkillId, 120, "training");
        focus.PayoutApplied = true;
        focus.Status = PracticeFocusStatus.Completed;
    }
}
```

```csharp
// scripts/systems/content/practice/PracticeContentRegistry.cs
#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class PracticeCatalogDto
{
    [JsonPropertyName("methods"), JsonRequired] public List<PracticeMethodDto>? Methods { get; init; }
    [JsonPropertyName("identities"), JsonRequired] public List<PracticeIdentityDto>? Identities { get; init; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class PracticeMethodDto
{
    [JsonPropertyName("skill_id"), JsonRequired] public string? SkillId { get; init; }
    [JsonPropertyName("main_attribute"), JsonRequired] public string? MainAttribute { get; init; }
    [JsonPropertyName("capacity_percent"), JsonRequired] public int[]? Capacity { get; init; }
    [JsonPropertyName("speed_percent"), JsonRequired] public int[]? Speed { get; init; }
    [JsonPropertyName("recovery_percent"), JsonRequired] public int Recovery { get; init; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class PracticeIdentityDto
{
    [JsonPropertyName("subrace_id"), JsonRequired] public string? SubraceId { get; init; }
    [JsonPropertyName("race_id"), JsonRequired] public string? RaceId { get; init; }
    [JsonPropertyName("stage_basis"), JsonRequired] public string? StageBasis { get; init; }
    [JsonPropertyName("profile_id"), JsonRequired] public string? ProfileId { get; init; }
    [JsonPropertyName("mp_percent"), JsonRequired] public int Mp { get; init; }
    [JsonPropertyName("aura_percent"), JsonRequired] public int Aura { get; init; }
    [JsonPropertyName("stages"), JsonRequired] public List<PracticeStageDto>? Stages { get; init; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class PracticeStageDto
{
    [JsonPropertyName("stage_id"), JsonRequired] public string? StageId { get; init; }
    [JsonPropertyName("mp_percent"), JsonRequired] public int Mp { get; init; }
    [JsonPropertyName("aura_percent"), JsonRequired] public int Aura { get; init; }
}

internal sealed class PracticeContentRegistry
{
    private readonly IContentJsonSourceReader _reader;
    private readonly List<string> _errors = new();
    private PracticeCatalogDefinition? _definition;
    internal PracticeContentRegistry() : this(new GodotContentJsonSourceReader()) { }
    internal PracticeContentRegistry(IContentJsonSourceReader reader) => _reader = reader ?? throw new ArgumentNullException(nameof(reader));
    internal PracticeCatalogDefinition? GetDefinition() => _definition;
    internal IReadOnlyList<string> GetValidationErrors() => _errors.AsReadOnly();
    internal void Rebuild(IReadOnlyDictionary<StringName, SkillDefinition> skills, ProgressionIdentityCatalogData identityCatalog)
    {
        _errors.Clear(); _definition = null;
        var methods = new Dictionary<StringName, PracticeMethodDefinition>();
        var identities = new Dictionary<StringName, PracticeIdentityDefinition>();
        try
        {
            var files = _reader.ReadUtf8Documents("res://data/configs/json/practice");
            if (files.Count == 0) { _errors.Add("Practice catalog has no JSON documents."); return; }
            foreach (var file in files)
            {
                using var document = JsonDocument.Parse(file.Utf8Json);
                if (HasDuplicateKeys(document.RootElement))
                { _errors.Add($"{file.FilePath}: duplicate JSON property."); continue; }
                var dto = JsonSerializer.Deserialize<PracticeCatalogDto>(file.Utf8Json);
                if (dto?.Methods == null || dto.Identities == null) { _errors.Add($"{file.FilePath}: null catalog arrays."); continue; }
                foreach (var m in dto.Methods)
                {
                    if (m == null || string.IsNullOrWhiteSpace(m.SkillId) || m.Capacity?.Length != 6 || m.Speed?.Length != 6 || m.Recovery <= 0
                        || Array.Exists(m.Capacity, x => x <= 0) || Array.Exists(m.Speed, x => x <= 0))
                    { _errors.Add($"{file.FilePath}: invalid method."); continue; }
                    UnitBaseAttributeKind attr = m.MainAttribute switch
                    {
                        "strength" => UnitBaseAttributeKind.Strength, "agility" => UnitBaseAttributeKind.Agility,
                        "constitution" => UnitBaseAttributeKind.Constitution, "perception" => UnitBaseAttributeKind.Perception,
                        "intelligence" => UnitBaseAttributeKind.Intelligence, "willpower" => UnitBaseAttributeKind.Willpower,
                        _ => UnitBaseAttributeKind.Unknown,
                    };
                    StringName id = m.SkillId;
                    if (attr == UnitBaseAttributeKind.Unknown || skills == null || !skills.TryGetValue(id, out var skill)
                        || skill == null || skill.MaxLevel != 5 || skill.NonCoreMaxLevel != 5
                        || skill.SkillType != "passive" || skill.LearnSource != "book"
                        || skill.MasterySources.Count != 1 || skill.MasterySources[0] != "training"
                        || (skill.PracticeTier != "basic" && skill.PracticeTier != "intermediate" && skill.PracticeTier != "advanced" && skill.PracticeTier != "ultimate")
                        || !HasExpectedMasteryCurve(skill)
                        || new PracticeGrowthServiceTrackLookup(skill).Track == "")
                    { _errors.Add($"{file.FilePath}: method {m.SkillId} references an invalid practice skill or attribute."); continue; }
                    if (!methods.TryAdd(id, new PracticeMethodDefinition(id, attr, m.Capacity, m.Speed, m.Recovery)))
                        _errors.Add($"{file.FilePath}: duplicate method {m.SkillId}.");
                }
                foreach (var i in dto.Identities)
                    AddIdentity(i, identityCatalog, identities, file.FilePath);
            }
            if (methods.Count == 0) _errors.Add("Practice catalog has no methods.");
            if (skills != null)
                foreach (var pair in skills)
                    if (pair.Value != null && (pair.Value.HasTag("meditation") || pair.Value.HasTag("cultivation")) && !methods.ContainsKey(pair.Key))
                        _errors.Add($"Practice skill {pair.Key} has no method definition.");
            if (identityCatalog == null) _errors.Add("Practice identity catalog is missing.");
            if (identityCatalog != null)
                foreach (var id in identityCatalog.SubraceDefs.Keys)
                    if (!identities.ContainsKey(id)) _errors.Add($"Missing practice identity {id}.");
            if (_errors.Count == 0) _definition = new PracticeCatalogDefinition(methods, identities);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        { _errors.Add($"Practice catalog import failed: {ex.Message}"); }
    }

    private static bool HasDuplicateKeys(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
                if (!keys.Add(property.Name) || HasDuplicateKeys(property.Value)) return true;
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var value in element.EnumerateArray())
                if (HasDuplicateKeys(value)) return true;
        return false;
    }

    private static bool HasExpectedMasteryCurve(SkillDefinition skill)
    {
        if (skill.MasteryUnitScale != 2 || skill.MasteryCurve.Count != 5) return false;
        int[] expected = skill.PracticeTier.ToString() switch
        {
            "basic" => new[] { 200, 500, 1100, 2000, 3200 },
            "intermediate" => new[] { 250, 625, 1375, 2500, 4000 },
            "advanced" => new[] { 300, 750, 1650, 3000, 4800 },
            "ultimate" => new[] { 400, 1000, 2200, 4000, 6400 },
            _ => Array.Empty<int>(),
        };
        if (expected.Length != skill.MasteryCurve.Count) return false;
        for (int index = 0; index < expected.Length; index++)
            if (skill.MasteryCurve[index] != expected[index]) return false;
        return true;
    }

    private void AddIdentity(PracticeIdentityDto? i, ProgressionIdentityCatalogData catalog,
        Dictionary<StringName, PracticeIdentityDefinition> target, string file)
    {
        if (i == null || string.IsNullOrWhiteSpace(i.SubraceId) || string.IsNullOrWhiteSpace(i.RaceId)
            || string.IsNullOrWhiteSpace(i.ProfileId) || i.Mp <= 0 || i.Aura <= 0 || i.Stages == null || i.Stages.Count == 0 || catalog == null)
        { _errors.Add($"{file}: invalid identity."); return; }
        StringName sub = i.SubraceId, race = i.RaceId, profile = i.ProfileId;
        if (!catalog.SubraceDefs.TryGetValue(sub, out var subDef) || subDef.ParentRaceId != race
            || !catalog.RaceDefs.TryGetValue(race, out var raceDef))
        { _errors.Add($"{file}: invalid subrace {sub}."); return; }
        var expected = new HashSet<StringName>();
        PracticeStageBasis basis;
        if (i.StageBasis == "growth")
        {
            basis = PracticeStageBasis.Growth;
            var resolvedProfile = subDef.RacialGrowthProfileIdOverride != "" ? subDef.RacialGrowthProfileIdOverride : raceDef.RacialGrowthProfileId;
            if (resolvedProfile != profile || !catalog.RacialGrowthProfileDefs.TryGetValue(profile, out var p) || p.RaceId != race)
            { _errors.Add($"{file}: invalid growth profile for {sub}."); return; }
            foreach (var s in p.Stages) expected.Add(s.StageId);
        }
        else if (i.StageBasis == "age")
        {
            basis = PracticeStageBasis.Age;
            var resolvedProfile = subDef.AgeProfileIdOverride != "" ? subDef.AgeProfileIdOverride : raceDef.AgeProfileId;
            if (resolvedProfile != profile || !catalog.AgeProfileDefs.TryGetValue(profile, out var p) || p.RaceId != race)
            { _errors.Add($"{file}: invalid age profile for {sub}."); return; }
            expected.UnionWith(new StringName[] { "child", "teen", "young_adult", "adult", "middle_age", "old", "venerable" });
        }
        else { _errors.Add($"{file}: invalid stage basis for {sub}."); return; }
        var stages = new Dictionary<StringName, PracticeStageDefinition>();
        foreach (var s in i.Stages)
        {
            if (s == null || string.IsNullOrWhiteSpace(s.StageId) || s.Mp <= 0 || s.Aura <= 0 || !stages.TryAdd(s.StageId, new PracticeStageDefinition(s.StageId, s.Mp, s.Aura)))
            { _errors.Add($"{file}: invalid stage for {sub}."); continue; }
        }
        if (!expected.SetEquals(stages.Keys)) _errors.Add($"{file}: stages do not match profile for {sub}.");
        if (!target.TryAdd(sub, new PracticeIdentityDefinition(sub, race, basis, profile, i.Mp, i.Aura, stages)))
            _errors.Add($"{file}: duplicate identity {sub}.");
    }
}

internal readonly struct PracticeGrowthServiceTrackLookup
{
    internal PracticeGrowthServiceTrackLookup(SkillDefinition skill)
    {
        Track = skill.Tags.Count == 1 && skill.HasTag("meditation") ? new StringName("meditation")
            : skill.Tags.Count == 1 && skill.HasTag("cultivation") ? new StringName("cultivation") : new StringName("");
    }
    internal StringName Track { get; }
}
```

```csharp
// scripts/player/progression/SkillDefinition.cs:51–309
public sealed class SkillDefinition
{
    private static readonly IReadOnlyList<AttributeModifierDefinition> EmptyAttributeModifiers =
        System.Array.Empty<AttributeModifierDefinition>();
    private static readonly IReadOnlyDictionary<StringName, int> EmptyStringNameIntMap =
        new ReadOnlyDictionary<StringName, int>(new Dictionary<StringName, int>());
    private static readonly IReadOnlyDictionary<int, SkillDescriptionVariables> EmptyLevelDescriptionConfigs =
        SkillTypedLevelValueMaps.Freeze<SkillDescriptionVariables>(null);

    public SkillDefinition(
        StringName skillId,
        string displayName,
        StringName iconId,
        string description,
        StringName skillType,
        int maxLevel,
        int nonCoreMaxLevel,
        StringName dynamicMaxLevelStatId,
        int dynamicMaxLevelBase,
        int dynamicMaxLevelPerStat,
        IReadOnlyList<int> masteryCurve,
        IReadOnlyList<StringName> tags,
        StringName learnSource,
        IReadOnlyList<StringName> learnRequirements,
        StringName unlockMode,
        IReadOnlyList<StringName> knowledgeRequirements,
        IReadOnlyDictionary<StringName, int> skillLevelRequirements,
        IReadOnlyDictionary<StringName, int> attributeRequirements,
        IReadOnlyList<StringName> achievementRequirements,
        IReadOnlyList<StringName> upgradeSourceSkillIds,
        bool retainSourceSkillsOnUnlock,
        StringName coreSkillTransitionMode,
        IReadOnlyList<StringName> masterySources,
        StringName growthTier,
        IReadOnlyDictionary<StringName, int> attributeGrowthProgress,
        StringName practiceTier,
        IReadOnlyList<AttributeModifierDefinition> attributeModifiers,
        string levelDescriptionTemplate,
        IReadOnlyDictionary<int, SkillDescriptionVariables> levelDescriptionConfigs,
        CombatSkillDefinition combatProfile,
        ContingencyAutomationDefinition contingencyAutomationProfile = null,
        SkillRuntimeBehaviorKind runtimeBehaviorKind = SkillRuntimeBehaviorKind.None,
        int masteryUnitScale = 1
    )
    {
        SkillId = skillId;
        DisplayName = displayName ?? "";
        IconId = iconId;
        Description = description ?? "";
        SkillType = skillType;
        MaxLevel = maxLevel;
        NonCoreMaxLevel = nonCoreMaxLevel;
        DynamicMaxLevelStatId = dynamicMaxLevelStatId;
        DynamicMaxLevelBase = dynamicMaxLevelBase;
        DynamicMaxLevelPerStat = dynamicMaxLevelPerStat;
        MasteryCurve = SkillDefinitionCollectionFreeze.List(masteryCurve);
        MasteryUnitScale = masteryUnitScale;
        Tags = SkillDefinitionCollectionFreeze.List(tags);
        LearnSource = learnSource;
        LearnRequirements = SkillDefinitionCollectionFreeze.List(learnRequirements);
        UnlockMode = unlockMode;
        KnowledgeRequirements = SkillDefinitionCollectionFreeze.List(
            knowledgeRequirements
        );
        SkillLevelRequirements = SkillDefinitionCollectionFreeze.Dictionary(
            skillLevelRequirements
        );
        AttributeRequirements = SkillDefinitionCollectionFreeze.Dictionary(
            attributeRequirements
        );
        AchievementRequirements = SkillDefinitionCollectionFreeze.List(
            achievementRequirements
        );
        UpgradeSourceSkillIds = SkillDefinitionCollectionFreeze.List(
            upgradeSourceSkillIds
        );
        RetainSourceSkillsOnUnlock = retainSourceSkillsOnUnlock;
        CoreSkillTransitionMode = coreSkillTransitionMode;
        MasterySources = SkillDefinitionCollectionFreeze.List(masterySources);
        GrowthTier = growthTier;
        AttributeGrowthProgress = SkillDefinitionCollectionFreeze.Dictionary(
            attributeGrowthProgress
        );
        PracticeTier = practiceTier;
        AttributeModifiers = SkillDefinitionCollectionFreeze.List(attributeModifiers);
        LevelDescriptionTemplate = levelDescriptionTemplate ?? "";
        LevelDescriptionConfigs = SkillTypedLevelValueMaps.Freeze(levelDescriptionConfigs);
        CombatProfile = combatProfile;
        ContingencyAutomationProfile = contingencyAutomationProfile;
        RuntimeBehaviorKind = runtimeBehaviorKind;
    }

    public StringName SkillId { get; }
    public string DisplayName { get; }
    public StringName IconId { get; }
    public string Description { get; }
    public StringName SkillType { get; }
    public int MaxLevel { get; }
    public int NonCoreMaxLevel { get; }
    public StringName DynamicMaxLevelStatId { get; }
    public int DynamicMaxLevelBase { get; }
    public int DynamicMaxLevelPerStat { get; }
    public IReadOnlyList<int> MasteryCurve { get; }
    public int MasteryUnitScale { get; }
    public decimal MasteryPoints(int units) => (decimal)units / MasteryUnitScale;
    public IReadOnlyList<StringName> Tags { get; }
    public StringName LearnSource { get; }
    public IReadOnlyList<StringName> LearnRequirements { get; }
    public StringName UnlockMode { get; }
    public IReadOnlyList<StringName> KnowledgeRequirements { get; }
    public IReadOnlyDictionary<StringName, int> SkillLevelRequirements { get; }
    public IReadOnlyDictionary<StringName, int> AttributeRequirements { get; }
    public IReadOnlyList<StringName> AchievementRequirements { get; }
    public IReadOnlyList<StringName> UpgradeSourceSkillIds { get; }
    public bool RetainSourceSkillsOnUnlock { get; }
    public StringName CoreSkillTransitionMode { get; }
    public IReadOnlyList<StringName> MasterySources { get; }
    public StringName GrowthTier { get; }
    public IReadOnlyDictionary<StringName, int> AttributeGrowthProgress { get; }
    public StringName PracticeTier { get; }
    public IReadOnlyList<AttributeModifierDefinition> AttributeModifiers { get; }
    public string LevelDescriptionTemplate { get; }
    public IReadOnlyDictionary<int, SkillDescriptionVariables> LevelDescriptionConfigs { get; }
    public CombatSkillDefinition CombatProfile { get; }
    public ContingencyAutomationDefinition ContingencyAutomationProfile { get; }
    public SkillRuntimeBehaviorKind RuntimeBehaviorKind { get; }
    internal SkillTypeKind SkillTypeKind => SkillContentRules.ToSkillType(SkillType);
    internal SkillLearnSourceKind LearnSourceKind => SkillContentRules.ToLearnSource(LearnSource);
    internal SkillUnlockMode UnlockModeKind => SkillContentRules.ToUnlockMode(UnlockMode);
    internal CoreSkillTransitionMode CoreSkillTransitionModeKind =>
        SkillContentRules.ToCoreSkillTransitionMode(CoreSkillTransitionMode);
    internal SkillPracticeTierKind PracticeTierKind =>
        SkillContentRules.ToPracticeTier(PracticeTier);

    public bool CanUseInCombat() => CombatProfile != null;

    internal SkillDefinition WithCombatProfile(CombatSkillDefinition combatProfile) =>
        new(
            SkillId,
            DisplayName,
            IconId,
            Description,
            SkillType,
            MaxLevel,
            NonCoreMaxLevel,
            DynamicMaxLevelStatId,
            DynamicMaxLevelBase,
            DynamicMaxLevelPerStat,
            MasteryCurve,
            Tags,
            LearnSource,
            LearnRequirements,
            UnlockMode,
            KnowledgeRequirements,
            SkillLevelRequirements,
            AttributeRequirements,
            AchievementRequirements,
            UpgradeSourceSkillIds,
            RetainSourceSkillsOnUnlock,
            CoreSkillTransitionMode,
            MasterySources,
            GrowthTier,
            AttributeGrowthProgress,
            PracticeTier,
            AttributeModifiers,
            LevelDescriptionTemplate,
            LevelDescriptionConfigs,
            combatProfile,
            ContingencyAutomationProfile,
            RuntimeBehaviorKind,
            MasteryUnitScale
        );

    internal static SkillPracticeTierKind ToPracticeTier(StringName value) =>
        SkillContentRules.ToPracticeTier(value);

    internal static StringName ToPracticeTierName(SkillPracticeTierKind value) =>
        SkillContentRules.ToStringName(value);

    internal static SkillLearnSourceKind ToLearnSource(StringName value) =>
        SkillContentRules.ToLearnSource(value);

    public int GetMasteryRequiredForLevel(int level)
    {
        if (level < 0)
            return 0;
        if (level < MasteryCurve.Count)
            return MasteryCurve[level];
        if (MasteryCurve.Count <= 0)
            return 0;
        if (MasteryCurve.Count == 1)
            return MasteryCurve[0];
        int lastIndex = MasteryCurve.Count - 1;
        int delta = Math.Max(MasteryCurve[lastIndex] - MasteryCurve[lastIndex - 1], 1);
        return MasteryCurve[lastIndex] + delta * (level - lastIndex);
    }

    public bool HasTag(StringName tag)
    {
        foreach (StringName value in Tags)
        {
            if (value == tag)
                return true;
        }
        return false;
    }

#if !CONTENT_JSON_OFFLINE
    internal static SkillDefinition FromDiagnosticFixture(SkillDef source)
    {
        if (source == null)
            return null;
        string sourceLabel = $"<SkillDiagnosticFixture:{source.skill_id}>";
        var context = new JsonContentEntryContext(
            SkillContentJsonAuthoringDomain.DomainId,
            source.skill_id.ToString(),
            sourceLabel,
            "/entries/0"
        );
        ContentImportStageResult<SkillImportModel> adapted =
            SkillDiagnosticFixtureProjection.TryProject(context, source);
        if (adapted.HasValue)
            return SkillDefinitionProjector.Project(adapted.Value);

        var details = new List<string>(adapted.Diagnostics.Count);
        foreach (ContentJsonDiagnostic diagnostic in adapted.Diagnostics)
        {
            details.Add(
                $"{diagnostic.RuleId} {diagnostic.SourceLabel}{diagnostic.JsonPointer}: {diagnostic.Message}"
            );
        }
        throw new InvalidDataException(
            $"Skill diagnostic fixture '{sourceLabel}' cannot enter the canonical import model: "
                + string.Join(" | ", details)
        );
    }
#endif

#if !CONTENT_JSON_OFFLINE
    internal static IReadOnlyDictionary<StringName, SkillDefinition> ProjectIndex(
        IReadOnlyDictionary<StringName, SkillDef> source
    )
    {
        if (source == null || source.Count == 0)
            return new ReadOnlyDictionary<StringName, SkillDefinition>(
                new Dictionary<StringName, SkillDefinition>()
            );
        var result = new Dictionary<StringName, SkillDefinition>(source.Count);
        foreach ((StringName skillId, SkillDef skillDef) in source)
        {
            SkillDefinition definition = FromDiagnosticFixture(skillDef);
            if (definition != null && skillId != "")
                result[skillId] = definition;
        }
        return new ReadOnlyDictionary<StringName, SkillDefinition>(result);
    }
#endif

}
```

```csharp
// scripts/player/progression/SkillDef.cs:32–40
internal enum SkillPracticeTierKind
{
    None = 0,
    Unknown,
    Basic,
    Intermediate,
    Advanced,
    Ultimate,
}
```

```csharp
// scripts/systems/content/skills/SkillImportModelValidator.cs:239–273
    private static void AppendPracticeSkillValidationErrors(
        ICollection<string> errors,
        StringName skillId,
        SkillDefinition skill
    )
    {
        int trackCount = PracticeTrackTags.Count(skill.HasTag);
        if (trackCount == 0)
        {
            if (skill.PracticeTierKind != SkillPracticeTierKind.None)
            {
                errors.Add(
                    $"Skill {skillId} practice_tier requires meditation or cultivation tag."
                );
            }
            return;
        }
        if (trackCount != 1)
            errors.Add($"Skill {skillId} must use exactly one practice track tag.");
        if (skill.Tags.Count != 1)
        {
            errors.Add(
                $"Skill {skillId} practice tags must be exclusive; tags must contain only meditation or cultivation."
            );
        }
        if (
            skill.PracticeTierKind
            is SkillPracticeTierKind.None or SkillPracticeTierKind.Unknown
        )
        {
            errors.Add(
                $"Skill {skillId} practice_tier must be one of basic, intermediate, advanced, ultimate."
            );
        }
    }
```

### 5.2 属性、身份、学习与持久化

```csharp
// scripts/systems/attributes/AttributeSourceContext.cs
using System.Collections.Generic;
using Godot;

public sealed class AttributeSourceContext
{
    public UnitProgress unit_progress;
    public IReadOnlyDictionary<StringName, SkillDefinition> skill_definitions = new Dictionary<StringName, SkillDefinition>();
    public IReadOnlyDictionary<StringName, ProfessionDefinition> profession_defs = new Dictionary<StringName, ProfessionDefinition>();
    internal ProgressionContentCatalog TrustedProgressionCatalog;
    public RaceDefinition race_def;
    public SubraceDefinition subrace_def;
    public OriginDefinition origin_def;
    public RacialGrowthStageDefinition racial_growth_stage;
    public StringName racial_growth_profile_id = "";
    public AgeStageRuleDefinition age_stage_rule;
    public StringName age_stage_source_type = "";
    public StringName age_stage_source_id = "";
    public BloodlineDefinition bloodline_def;
    public BloodlineStageDefinition bloodline_stage_def;
    public AscensionDefinition ascension_def;
    public AscensionStageDefinition ascension_stage_def;
    public StringName versatility_pick = "";
    public int reserved_mp_max;
    public IReadOnlyList<AttributeModifierDefinition> trait_attribute_modifiers =
        System.Array.Empty<AttributeModifierDefinition>();
    public IReadOnlyList<AttributeModifierDefinition> equipment_state =
        System.Array.Empty<AttributeModifierDefinition>();
    public IReadOnlyList<AttributeModifierDefinition> passive_state =
        System.Array.Empty<AttributeModifierDefinition>();
    public IReadOnlyList<AttributeModifierDefinition> temporary_effects =
        System.Array.Empty<AttributeModifierDefinition>();
    public List<StageAdvancementDefinition> stage_advancement_modifiers = new();

    public void SetEffectiveAgeStage(
        AgeStageRuleDefinition rule,
        StringName sourceType,
        StringName sourceId
    )
    {
        if (rule == null)
        {
            age_stage_rule = null;
            age_stage_source_type = "";
            age_stage_source_id = "";
            return;
        }
        age_stage_rule = rule;
        age_stage_source_type = sourceType;
        age_stage_source_id = sourceId;
    }
}
```

```csharp
// scripts/player/progression/AttributeSnapshot.cs
using System.Collections.Generic;
#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif

internal enum AttributeSnapshotIdKind
{
    Unknown = 0,
    StrengthModifier,
    AgilityModifier,
    ConstitutionModifier,
    PerceptionModifier,
    IntelligenceModifier,
    WillpowerModifier,
    BaseAttackBonus,
    SpellProficiencyBonus,
}

public class AttributeSnapshot
{
#if !CONTENT_JSON_OFFLINE
    internal readonly record struct BaseAttackProgressionPair(
        int Rank,
        ProfessionBaseAttackProgression Progression
    );

#endif

    private static readonly StringName StrengthModifier = "strength_modifier";
    private static readonly StringName AgilityModifier = "agility_modifier";
    private static readonly StringName ConstitutionModifier = "constitution_modifier";
    private static readonly StringName PerceptionModifier = "perception_modifier";
    private static readonly StringName IntelligenceModifier = "intelligence_modifier";
    private static readonly StringName WillpowerModifier = "willpower_modifier";
    private static readonly StringName BaseAttackBonus = "base_attack_bonus";
    private static readonly StringName SpellProficiencyBonus = "spell_proficiency_bonus";
    private const int BabRateFull = 4;
    private const int BabRateThreeQuarter = 3;
    private const int BabRateHalf = 2;
    private const int BabDenominator = 8;

#if !CONTENT_JSON_OFFLINE
    private System.Collections.Generic.Dictionary<StringName, int> _values = new();
#endif

    internal static StringName ToStringName(AttributeSnapshotIdKind kind)
    {
        return kind switch
        {
            AttributeSnapshotIdKind.StrengthModifier => StrengthModifier,
            AttributeSnapshotIdKind.AgilityModifier => AgilityModifier,
            AttributeSnapshotIdKind.ConstitutionModifier => ConstitutionModifier,
            AttributeSnapshotIdKind.PerceptionModifier => PerceptionModifier,
            AttributeSnapshotIdKind.IntelligenceModifier => IntelligenceModifier,
            AttributeSnapshotIdKind.WillpowerModifier => WillpowerModifier,
            AttributeSnapshotIdKind.BaseAttackBonus => BaseAttackBonus,
            AttributeSnapshotIdKind.SpellProficiencyBonus => SpellProficiencyBonus,
            _ => new StringName(""),
        };
    }

    internal static AttributeSnapshotIdKind ToIdKind(StringName id)
    {
        if (id == StrengthModifier)
            return AttributeSnapshotIdKind.StrengthModifier;
        if (id == AgilityModifier)
            return AttributeSnapshotIdKind.AgilityModifier;
        if (id == ConstitutionModifier)
            return AttributeSnapshotIdKind.ConstitutionModifier;
        if (id == PerceptionModifier)
            return AttributeSnapshotIdKind.PerceptionModifier;
        if (id == IntelligenceModifier)
            return AttributeSnapshotIdKind.IntelligenceModifier;
        if (id == WillpowerModifier)
            return AttributeSnapshotIdKind.WillpowerModifier;
        if (id == BaseAttackBonus)
            return AttributeSnapshotIdKind.BaseAttackBonus;
        if (id == SpellProficiencyBonus)
            return AttributeSnapshotIdKind.SpellProficiencyBonus;
        return AttributeSnapshotIdKind.Unknown;
    }

    internal static bool IsAbilityModifierKind(AttributeSnapshotIdKind kind)
    {
        return kind >= AttributeSnapshotIdKind.StrengthModifier
            && kind <= AttributeSnapshotIdKind.WillpowerModifier;
    }

#if !CONTENT_JSON_OFFLINE
    public void SetValue(StringName attribute_id, int value)
    {
        _values[attribute_id] = value;
        StringName modifierId = GetBaseAttributeModifierId(attribute_id);
        if (modifierId != new StringName(""))
        {
            _values[modifierId] = CalculateScoreModifier(value);
        }
    }

    public int GetValue(StringName attribute_id) =>
        _values.TryGetValue(attribute_id, out int v) ? v : 0;

    public bool HasValue(StringName attribute_id) => _values.ContainsKey(attribute_id);

    internal Dictionary<StringName, int> GetAllValuesTyped()
    {
        return new Dictionary<StringName, int>(_values);
    }

    internal AttributeSnapshot DuplicateForPreviewExact()
    {
        // Performance contract: preview copies preserve the already-derived snapshot
        // exactly in one dictionary allocation. Rebuilding through SetValue creates an
        // intermediate dictionary and recomputes base-attribute modifiers on every AI hit.
        return new AttributeSnapshot
        {
            _values = new Dictionary<StringName, int>(_values),
        };
    }

    internal void ReplaceValuesForMutationSnapshotExact(
        IReadOnlyDictionary<StringName, int> values
    )
    {
        _values = values == null
            ? new Dictionary<StringName, int>()
            : new Dictionary<StringName, int>(values);
    }

    public Godot.Collections.Dictionary ToDictionary() =>
        ProgressionDataUtils.string_name_int_map_to_string_dict(_values);

    public static StringName GetBaseAttributeModifierId(StringName attribute_id)
    {
        if (attribute_id == UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Strength))
            return StrengthModifier;
        if (attribute_id == UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Agility))
            return AgilityModifier;
        if (attribute_id == UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Constitution))
            return ConstitutionModifier;
        if (attribute_id == UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Perception))
            return PerceptionModifier;
        if (attribute_id == UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Intelligence))
            return IntelligenceModifier;
        if (attribute_id == UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Willpower))
            return WillpowerModifier;
        return "";
    }

    public static int CalculateScoreModifier(int score) => Mathf.FloorToInt((score - 10) / 2.0f);

    internal static int CalculateBaseAttackBonus(
        IEnumerable<BaseAttackProgressionPair> activeProfessionPairs
    )
    {
        int numerator = 0;
        foreach (BaseAttackProgressionPair pair in activeProfessionPairs)
        {
            int rank = pair.Rank;
            if (rank <= 0)
                continue;
            numerator += rank * GetBabRateForProgression(pair.Progression);
        }
        return numerator / BabDenominator;
    }

    public static int CalculateSpellProficiencyBonus(int character_level)
    {
        int effectiveLevel = Mathf.Max(character_level, 1);
        return Mathf.Clamp(2 + (effectiveLevel - 1) / 4, 2, 6);
    }

    internal static int GetBabRateForProgression(ProfessionBaseAttackProgression progression)
    {
        return progression switch
        {
            ProfessionBaseAttackProgression.Full => BabRateFull,
            ProfessionBaseAttackProgression.ThreeQuarter => BabRateThreeQuarter,
            ProfessionBaseAttackProgression.Half => BabRateHalf,
            _ => 0,
        };
    }
#endif
}
```

```csharp
// scripts/systems/progression/NaturalAgeProgressionService.cs
using System;

/// <summary>Advances natural age independently of racial maturity or earned growth rewards.</summary>
internal static class NaturalAgeProgressionService
{
    internal static bool AdvanceToWorldStep(
        PartyMemberState member,
        ProgressionIdentityCatalogData catalog,
        int worldStep
    )
    {
        if (member == null || worldStep <= member.age_year_boundary_world_step)
            return false;
        int years = (worldStep - member.age_year_boundary_world_step) / WorldTimeSystem.StepsPerYear;
        if (years == 0)
            return false;
        var profile = RacialGrowthRules.ResolveAgeProfile(catalog, member.race_id, member.subrace_id);
        if (profile == null)
            return false;

        int nextAge = checked(member.age_years + years);
        int nextBiologicalAge = checked(member.biological_age_years + years);
        int nextBoundary = checked(member.age_year_boundary_world_step + years * WorldTimeSystem.StepsPerYear);
        var naturalStage = RacialGrowthRules.ResolveNaturalAgeStage(profile, nextBiologicalAge);
        member.SetAgeProjection(nextAge, nextBiologicalAge, member.astral_memory_years, member.birth_at_world_step);
        member.SetAgeYearBoundary(nextBoundary);
        member.SetAgeStageProjection(profile.ProfileId, naturalStage, naturalStage, "", "");
        return true;
    }
}
```

```csharp
// scripts/systems/progression/RacialGrowthService.cs
using System;

/// <summary>Writes earned maturity and annual racial growth; projections never grant progress.</summary>
internal static class RacialGrowthService
{
    internal static bool CanGrant(PartyMemberState member, ProgressionIdentityCatalogData catalog,
        Godot.StringName profileId, int amount)
    {
        var profile = member == null ? null : RacialGrowthRules.ResolveGrowthProfile(
            catalog, member.race_id, member.subrace_id);
        return amount > 0 && profile != null && profile.ProfileId == profileId
            && member.racial_growth_profile_id == profileId
            && member.racial_growth_points >= 0 && member.racial_growth_points <= profile.Cap;
    }

    internal static int Grant(PartyMemberState member, ProgressionIdentityCatalogData catalog,
        Godot.StringName profileId, int amount)
    {
        if (!CanGrant(member, catalog, profileId, amount))
            return 0;
        var profile = RacialGrowthRules.ResolveGrowthProfile(catalog, member.race_id, member.subrace_id);
        int delta = Math.Min(amount, profile.Cap - member.racial_growth_points);
        member.SetRacialGrowth(profileId, member.racial_growth_points + delta,
            member.racial_growth_year_boundary_world_step);
        return delta;
    }

    internal static bool AdvanceToWorldStep(PartyMemberState member,
        ProgressionIdentityCatalogData catalog, int worldStep)
    {
        if (member == null || !CanGrant(member, catalog, member.racial_growth_profile_id, 1)
            || worldStep <= member.racial_growth_year_boundary_world_step)
            return false;
        int years = (worldStep - member.racial_growth_year_boundary_world_step) / WorldTimeSystem.StepsPerYear;
        if (years == 0)
            return false;
        Grant(member, catalog, member.racial_growth_profile_id, years);
        member.SetRacialGrowth(member.racial_growth_profile_id, member.racial_growth_points,
            member.racial_growth_year_boundary_world_step + years * WorldTimeSystem.StepsPerYear);
        return true;
    }
}
```

```csharp
// scripts/systems/progression/RacialGrowthRules.cs
using System;
using System.IO;
using Godot;

/// <summary>Identity profile selection and read-only maturity projection. Age never grants points here.</summary>
public static class RacialGrowthRules
{
    public static AgeProfileDefinition ResolveAgeProfile(
        ProgressionIdentityCatalogData catalog, StringName raceId, StringName subraceId)
    {
        if (catalog == null || !catalog.RaceDefs.TryGetValue(raceId, out var race))
            return null;
        StringName profileId = race.AgeProfileId;
        if (catalog.SubraceDefs.TryGetValue(subraceId, out var subrace)
            && subrace.ParentRaceId == raceId && subrace.AgeProfileIdOverride != "")
            profileId = subrace.AgeProfileIdOverride;
        return catalog.AgeProfileDefs.TryGetValue(profileId, out var profile)
            && profile.RaceId == raceId ? profile : null;
    }

    public static RacialGrowthProfileDefinition ResolveGrowthProfile(
        ProgressionIdentityCatalogData catalog, StringName raceId, StringName subraceId)
    {
        if (catalog == null || !catalog.RaceDefs.TryGetValue(raceId, out var race))
            return null;
        StringName profileId = race.RacialGrowthProfileId;
        if (catalog.SubraceDefs.TryGetValue(subraceId, out var subrace)
            && subrace.ParentRaceId == raceId && subrace.RacialGrowthProfileIdOverride != "")
            profileId = subrace.RacialGrowthProfileIdOverride;
        return profileId != "" && catalog.RacialGrowthProfileDefs.TryGetValue(profileId, out var profile)
            && profile.RaceId == raceId ? profile : null;
    }

    public static RacialGrowthStageDefinition ResolveStage(RacialGrowthProfileDefinition profile, int points)
    {
        if (profile == null)
            return null;
        if (points < 0 || points > profile.Cap)
            throw new ArgumentOutOfRangeException(nameof(points), points, "Growth points must be within the profile cap.");
        RacialGrowthStageDefinition result = null;
        foreach (var stage in profile.Stages)
        {
            if (stage.MinimumPoints > points)
                break;
            result = stage;
        }
        return result ?? throw new InvalidDataException($"Growth profile '{profile.ProfileId}' has no stage for {points} points.");
    }

    public static StringName ResolveNaturalAgeStage(AgeProfileDefinition profile, int age)
    {
        if (profile == null)
            return "";
        if (age >= profile.VenerableAge) return "venerable";
        if (age >= profile.OldAge) return "old";
        if (age >= profile.MiddleAge) return "middle_age";
        if (age >= profile.AdultAge) return "adult";
        if (age >= profile.YoungAdultAge) return "young_adult";
        if (age >= profile.TeenAge) return "teen";
        return "child";
    }

    public static AgeStageRuleDefinition ResolveAgeRule(AgeProfileDefinition profile, int biologicalAge)
    {
        StringName stageId = ResolveNaturalAgeStage(profile, biologicalAge);
        if (profile != null)
            foreach (var stage in profile.StageRules)
                if (stage.StageId == stageId)
                    return stage;
        return null;
    }

    public static void ApplyAttributeSources(
        AttributeSourceContext context, PartyMemberState member, ProgressionIdentityCatalogData catalog)
    {
        if (context == null || member == null)
            return;
        context.racial_growth_stage = null;
        context.racial_growth_profile_id = "";
        var age = ResolveAgeProfile(catalog, member.race_id, member.subrace_id);
        var growth = ResolveGrowthProfile(catalog, member.race_id, member.subrace_id);
        if (growth == null)
        {
            var effectiveAgeRule = ResolveEffectiveAgeRule(age, member);
            context.SetEffectiveAgeStage(
                effectiveAgeRule,
                member.effective_age_stage_source_type,
                member.effective_age_stage_source_id
            );
            return;
        }

        var ageRule = ResolveAgeRule(age, member.biological_age_years);
        context.SetEffectiveAgeStage(ageRule, "age", ageRule?.StageId ?? new StringName(""));
        if (member.racial_growth_profile_id != growth.ProfileId)
            throw new InvalidDataException($"Member '{member.member_id}' has an inconsistent racial growth profile.");
        context.racial_growth_stage = ResolveStage(growth, member.racial_growth_points);
        context.racial_growth_profile_id = growth.ProfileId;
    }

    private static AgeStageRuleDefinition ResolveEffectiveAgeRule(
        AgeProfileDefinition profile,
        PartyMemberState member
    )
    {
        if (profile == null || member == null)
            return null;
        StringName stageId = member.effective_age_stage_id != ""
            ? member.effective_age_stage_id
            : member.natural_age_stage_id;
        foreach (var stage in profile.StageRules)
            if (stage != null && stage.StageId == stageId)
                return stage;
        return null;
    }
}
```

```csharp
// scripts/player/progression/definitions/RacialGrowthProfileDefinition.cs
using System.Collections.Generic;
using Godot;

public sealed class RacialGrowthProfileDefinition
{
    public RacialGrowthProfileDefinition(
        StringName profileId,
        StringName raceId,
        int cap,
        IReadOnlyList<RacialGrowthStageDefinition> stages,
        int initialPoints = 18
    )
    {
        ProfileId = profileId;
        RaceId = raceId;
        Cap = cap;
        InitialPoints = initialPoints;
        Stages = IdentityDefinitionProjection.FreezeList(
            stages,
            "RacialGrowthProfileDefinition.Stages"
        );
    }

    public StringName ProfileId { get; }
    public StringName RaceId { get; }
    public int Cap { get; }
    public int InitialPoints { get; }
    public IReadOnlyList<RacialGrowthStageDefinition> Stages { get; }
}
```

```csharp
// scripts/player/progression/definitions/RacialGrowthStageDefinition.cs
using System.Collections.Generic;
using Godot;

public sealed class RacialGrowthStageDefinition
{
    public RacialGrowthStageDefinition(
        StringName stageId,
        string displayName,
        int minimumPoints,
        IReadOnlyList<AttributeModifierDefinition> attributeModifiers,
        int? racialHitDieCount = null
    )
    {
        StageId = stageId;
        DisplayName = IdentityDefinitionProjection.CopyString(
            displayName,
            "RacialGrowthStageDefinition.DisplayName"
        );
        MinimumPoints = minimumPoints;
        RacialHitDieCount = racialHitDieCount;
        AttributeModifiers = IdentityDefinitionProjection.FreezeList(
            attributeModifiers,
            "RacialGrowthStageDefinition.AttributeModifiers"
        );
    }

    public StringName StageId { get; }
    public string DisplayName { get; }
    public int MinimumPoints { get; }
    public int? RacialHitDieCount { get; }
    public IReadOnlyList<AttributeModifierDefinition> AttributeModifiers { get; }
}
```

```csharp
// scripts/player/progression/definitions/AgeProfileDefinition.cs
using System.Collections.Generic;
using Godot;

public sealed class AgeProfileDefinition
{
    public AgeProfileDefinition(
        StringName profileId,
        StringName raceId,
        int childAge,
        int teenAge,
        int youngAdultAge,
        int adultAge,
        int middleAge,
        int oldAge,
        int venerableAge,
        int maxNaturalAge,
        IReadOnlyList<AgeStageRuleDefinition> stageRules,
        IReadOnlyList<StringName> creationStageIds,
        IReadOnlyDictionary<StringName, int> defaultAgeByStage
    )
    {
        ProfileId = profileId;
        RaceId = raceId;
        ChildAge = childAge;
        TeenAge = teenAge;
        YoungAdultAge = youngAdultAge;
        AdultAge = adultAge;
        MiddleAge = middleAge;
        OldAge = oldAge;
        VenerableAge = venerableAge;
        MaxNaturalAge = maxNaturalAge;
        StageRules = IdentityDefinitionProjection.FreezeList(
            stageRules,
            "AgeProfileDefinition.StageRules"
        );
        CreationStageIds = IdentityDefinitionProjection.FreezeList(
            creationStageIds,
            "AgeProfileDefinition.CreationStageIds"
        );
        DefaultAgeByStage = IdentityDefinitionProjection.FreezeStringNameIntMap(
            defaultAgeByStage,
            "AgeProfileDefinition.DefaultAgeByStage"
        );
    }

    public StringName ProfileId { get; }
    public StringName RaceId { get; }
    public int ChildAge { get; }
    public int TeenAge { get; }
    public int YoungAdultAge { get; }
    public int AdultAge { get; }
    public int MiddleAge { get; }
    public int OldAge { get; }
    public int VenerableAge { get; }
    public int MaxNaturalAge { get; }
    public IReadOnlyList<AgeStageRuleDefinition> StageRules { get; }
    public IReadOnlyList<StringName> CreationStageIds { get; }
    public IReadOnlyDictionary<StringName, int> DefaultAgeByStage { get; }

}
```

```csharp
// scripts/systems/progression/RandomStartingSkillResourceSupportService.cs
using System;
using System.Collections.Generic;
using Godot;

internal sealed class RandomStartingSkillResourceSupportService
{
    internal static readonly StringName BasicMeditationSkillId = "basic_meditation";
    internal const int StandardMpSeed = 100;

    private static readonly StringName MeditationTag = "meditation";
    private static readonly StringName MpMaxAttributeId = "mp_max";
    private readonly IReadOnlyDictionary<StringName, SkillDefinition> _skillDefinitions;

    internal RandomStartingSkillResourceSupportService(
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions
    )
    {
        _skillDefinitions = skillDefinitions
            ?? throw new ArgumentNullException(nameof(skillDefinitions));
    }

    internal int ApplyManaSupport(
        PartyMemberState memberState,
        SkillDefinition randomStartingSkillDefinition,
        AttributeSourceContext attributeContext = null
    )
    {
        if (memberState?.progression == null || randomStartingSkillDefinition?.CombatProfile == null)
            return 0;

        UnitProgress progression = memberState.progression;
        UnitSkillProgress randomSkillProgress = progression.GetSkillProgress(
            randomStartingSkillDefinition.SkillId
        );
        if (randomSkillProgress == null || !randomSkillProgress.is_learned)
            return 0;

        int skillLevel = Mathf.Max(randomSkillProgress.skill_level, 0);
        int mpCost = BattleTargetSlotCostRules.Resolve(
            randomStartingSkillDefinition.CombatProfile,
            skillLevel,
            1
        ).MpCost;
        if (mpCost <= 0)
            return 0;
        if (mpCost > StandardMpSeed)
        {
            throw new InvalidOperationException(
                $"Random starting MP skill cost must not exceed {StandardMpSeed}, got {mpCost} for {randomStartingSkillDefinition.SkillId}."
            );
        }

        PracticeTrackState mpPractice = progression.PracticeState.Mp;
        if (mpPractice.SeedGranted)
            return memberState.GetCurrentMp();

        ResolveBasicMeditationDefinition();
        UnitBaseAttributes baseAttributes =
            progression.unit_base_attributes
            ?? throw new InvalidOperationException(
                "Random starting mana support requires unit base attributes."
            );

        UnitSkillProgress meditationProgress = progression.GetSkillProgress(
            BasicMeditationSkillId
        );
        if (meditationProgress == null)
        {
            meditationProgress = new UnitSkillProgress
            {
                skill_id = BasicMeditationSkillId,
                is_learned = true,
                skill_level = 0,
                is_core = false,
                granted_source_type = UnitSkillProgress.ToStringName(
                    UnitSkillGrantSourceType.Player
                ),
                granted_source_id = randomStartingSkillDefinition.SkillId,
            };
            progression.SetSkillProgress(meditationProgress);
        }
        else
        {
            meditationProgress.is_learned = true;
        }

        progression.UnlockCombatResource(
            CombatResourceIds.ToStringName(CombatResourceIdKind.Mp)
        );

        int existingBaseCapacity = Mathf.Max(
            baseAttributes.GetAttributeValue(MpMaxAttributeId),
            0
        );
        int currentMp = memberState.GetCurrentMp();
        if (existingBaseCapacity < StandardMpSeed)
            baseAttributes.SetAttributeValue(MpMaxAttributeId, StandardMpSeed);
        if (existingBaseCapacity <= 0)
        {
            int effectiveCapacity = StandardMpSeed;
            if (attributeContext != null)
            {
                var attributes = new AttributeService();
                attributes.SetupContext(attributeContext);
                effectiveCapacity = Mathf.Max(attributes.GetTotalValue(MpMaxAttributeId), 0);
            }
            memberState.SetCurrentMp(effectiveCapacity);
            currentMp = effectiveCapacity;
        }

        mpPractice.SeedGranted = true;
        return currentMp;
    }

    private SkillDefinition ResolveBasicMeditationDefinition()
    {
        if (
            !_skillDefinitions.TryGetValue(
                BasicMeditationSkillId,
                out SkillDefinition meditationDefinition
            )
            || meditationDefinition == null
            || meditationDefinition.SkillTypeKind != SkillTypeKind.Passive
            || meditationDefinition.PracticeTierKind != SkillPracticeTierKind.Basic
            || meditationDefinition.Tags.Count != 1
            || !meditationDefinition.HasTag(MeditationTag)
        )
        {
            throw new InvalidOperationException(
                $"Random starting MP skills require a valid basic meditation skill: {BasicMeditationSkillId}."
            );
        }

        return meditationDefinition;
    }
}
```

```csharp
// scripts/systems/persistence/SaveSchemaVersions.cs
internal static class SaveSchemaVersions
{
    // 33: 修炼定点投入、逐步游标、潜修快照与显式熟练单位；旧档严格拒绝。
    // 32: 每个人物严格保存独立自然年龄年度游标；旧档不回填、不迁移。
    // 31: 角色 progression v3 严格保存仪式 HP 上限余痕；旧档不回填、不迁移。
    // 30: 队伍状态新增严格 pending_battle_loot 战后待领取批次；旧存档有意拒绝，不提供迁移。
    // 29: 人物状态新增严格 starting_boon 开局奇遇回执；旧存档有意拒绝，不提供迁移。
    // 28: 半兽人由旧标准身份替换为八个兽裔分支；旧身份不回填、不迁移。
    // 27: 龙裔必须携带已成熟的种族成长身份；旧无成长身份不回填、不迁移。
    // 26: 提夫林必须携带已成熟的种族成长身份；旧无成长身份不回填、不迁移。
    // 25: 矮人必须携带分支成长度配置与状态；旧无成长身份不回填、不迁移。
    // 24: 半精灵必须携带各自成长度配置与状态；旧无成长身份不回填、不迁移。
    // 23: 独立种族成长度及自然年结算锚点；旧存档有意拒绝，不提供隐式回填。
    // 22: 人物状态新增 origin_id；旧存档有意拒绝，不提供兼容读取或迁移。
    // 21: 晋升历史明确记录唯一成长技能；移除活跃触发、重复锁定和待选缓存。
    //     旧存档有意拒绝，不提供兼容读取或迁移。
    internal const int SaveVersion = 33;
    internal const int SaveIndexVersion = 5;
}
```

```csharp
// scripts/player/progression/UnitProgress.cs
using System.Collections;
using System.Collections.Generic;
using Godot;

public partial class UnitProgress
{
    private static readonly string[] TO_DICT_FIELDS =
    {
        "version",
        "unit_id",
        "display_name",
        "character_level",
        "persistent_hp_max_penalty",
        "practice_state",
        "unit_base_attributes",
        "reputation_state",
        "skills",
        "professions",
        "known_knowledge_ids",
        "active_core_skill_ids",
        "attribute_growth_progress",
        "achievement_progress",
        "blocked_relearn_skill_ids",
        "merged_skill_source_map",
        "unlocked_combat_resource_ids",
    };
    private readonly Dictionary<StringName, UnitSkillProgress> _skills = new();
    private readonly List<StringName> _knownKnowledgeIds = new();
    private readonly List<StringName> _activeCoreSkillIds = new();
    private readonly Dictionary<StringName, int> _attributeGrowthProgress = new();
    private readonly Dictionary<StringName, AchievementProgressState> _achievementProgress =
        new();
    private readonly Dictionary<StringName, UnitProfessionProgress> _professions = new();
    private readonly List<StringName> _blockedRelearnSkillIds = new();
    private readonly Dictionary<StringName, List<StringName>> _mergedSkillSourceMap = new();
    private readonly List<StringName> _unlockedCombatResourceIds =
        new(CombatResourceIds.DefaultUnlocked);

    public int version = 3;
    public int PersistentHpMaxPenalty { get; set; }
    public StringName unit_id = "";
    public string display_name = "";
    public int character_level;
    public UnitBaseAttributes unit_base_attributes = new UnitBaseAttributes();
    public UnitReputationState reputation_state = new UnitReputationState();
    public CharacterPracticeState PracticeState { get; set; } = new();
    public Godot.Collections.Dictionary skills
    {
        get => BuildSkillDictionary();
        set => SetSkillProgressStates(value);
    }
    public Godot.Collections.Dictionary professions
    {
        get => BuildProfessionDictionary();
        set => SetProfessionProgressStates(value);
    }
    public StringNameList known_knowledge_ids
    {
        get => new(_knownKnowledgeIds);
        set => SetKnownKnowledgeIds(value);
    }
    public StringNameList active_core_skill_ids
    {
        get => new(_activeCoreSkillIds);
        set => SetActiveCoreSkillIds(value);
    }
    public Godot.Collections.Dictionary attribute_growth_progress
    {
        get => ProgressionDataUtils.string_name_int_map_to_string_dict(_attributeGrowthProgress);
        set => SetAttributeGrowthProgress(value);
    }
    public Godot.Collections.Dictionary achievement_progress
    {
        get => BuildAchievementProgressDictionary();
        set => SetAchievementProgressStates(value);
    }
    public StringNameList blocked_relearn_skill_ids
    {
        get => new(_blockedRelearnSkillIds);
        set => SetBlockedRelearnSkillIds(value);
    }
    public Godot.Collections.Dictionary merged_skill_source_map
    {
        get => BuildMergedSkillSourceMapDictionary();
        set => SetMergedSkillSourceMap(value);
    }
    public StringNameList unlocked_combat_resource_ids
    {
        get => new(_unlockedCombatResourceIds);
        set => SetUnlockedCombatResourceIds(value);
    }
    internal IReadOnlyList<StringName> KnownKnowledgeIdsTyped => _knownKnowledgeIds;
    internal IReadOnlyList<StringName> ActiveCoreSkillIdsTyped => _activeCoreSkillIds;
    internal IReadOnlyDictionary<StringName, UnitSkillProgress> SkillsTyped => _skills;
    internal IReadOnlyDictionary<StringName, int> AttributeGrowthProgressTyped =>
        _attributeGrowthProgress;
    internal IReadOnlyDictionary<StringName, AchievementProgressState> AchievementProgressTyped =>
        _achievementProgress;
    internal IReadOnlyDictionary<StringName, UnitProfessionProgress> ProfessionsTyped =>
        _professions;
    internal IReadOnlyList<StringName> BlockedRelearnSkillIdsTyped => _blockedRelearnSkillIds;
    internal IReadOnlyDictionary<StringName, List<StringName>> MergedSkillSourceMapTyped =>
        _mergedSkillSourceMap;
    internal IReadOnlyList<StringName> UnlockedCombatResourceIdsTyped => _unlockedCombatResourceIds;

    public void SetSkillProgress(UnitSkillProgress sp)
    {
        if (sp == null || sp.skill_id == "")
            return;
        _skills[sp.skill_id] = sp;
        if (sp.merged_from_skill_ids.Count > 0)
            RememberMergeSources(sp.skill_id, sp.merged_from_skill_ids);
        SyncActiveCoreSkillIds();
    }

    public UnitSkillProgress GetSkillProgress(StringName sid) =>
        _skills.TryGetValue(sid, out UnitSkillProgress progress) ? progress : null;

    public void RemoveSkillProgress(StringName sid)
    {
        _skills.Remove(sid);
        SyncActiveCoreSkillIds();
    }

    public void SetProfessionProgress(UnitProfessionProgress pp)
    {
        if (pp != null && pp.profession_id != "")
            _professions[pp.profession_id] = pp;
    }

    public UnitProfessionProgress GetProfessionProgress(StringName pid) =>
        _professions.TryGetValue(pid, out UnitProfessionProgress progress) ? progress : null;

    public void RemoveProfessionProgress(StringName pid)
    {
        if (pid != "" && (!_professions.TryGetValue(pid, out var value) || value.promotion_history.Count == 0))
            _professions.Remove(pid);
    }

    public void SetAchievementProgressState(AchievementProgressState aps)
    {
        if (aps != null && aps.achievement_id != "")
            _achievementProgress[aps.achievement_id] = aps.DuplicateState();
    }

    public AchievementProgressState GetAchievementProgressState(StringName aid) =>
        _achievementProgress.TryGetValue(aid, out AchievementProgressState progressState)
            ? progressState
            : null;

    public bool HasKnowledge(StringName kid) => kid != "" && HasStringName(_knownKnowledgeIds, kid);

    public bool LearnKnowledge(StringName kid)
    {
        if (kid == "" || HasKnowledge(kid))
            return false;
        AddUniqueStringName(_knownKnowledgeIds, kid);
        return true;
    }

    public void SyncActiveCoreSkillIds()
    {
        var next = new List<StringName>();
        foreach (StringName sid in GetSortedSkillIdsTyped())
        {
            var sp = GetSkillProgress(sid);
            if (sp != null && sp.is_learned && sp.is_core)
                next.Add(sid);
        }
        SetActiveCoreSkillIds(next);
    }

    public bool IsSkillRelearnBlocked(StringName sid) =>
        HasStringName(_blockedRelearnSkillIds, sid);

    public void BlockSkillRelearn(StringName sid)
    {
        AddUniqueStringName(_blockedRelearnSkillIds, sid);
    }

    public void RememberMergeSources(
        StringName sid,
        IEnumerable<StringName> sourceIds
    )
    {
        var deduped = new List<StringName>();
        var seen = new HashSet<StringName>();
        foreach (var s in sourceIds)
        {
            if (s == sid || s == "" || !seen.Add(s))
                continue;
            deduped.Add(s);
        }
        if (sid != "")
            _mergedSkillSourceMap[sid] = new List<StringName>(deduped);
        var sp = GetSkillProgress(sid);
        if (sp != null)
            sp.merged_from_skill_ids = new StringNameList(deduped);
    }

    internal List<StringName> GetMergedSourceSkillIdsTyped(StringName sid)
    {
        if (_mergedSkillSourceMap.TryGetValue(sid, out List<StringName> sourceIds))
            return new List<StringName>(sourceIds);
        var sp = GetSkillProgress(sid);
        if (sp != null && sp.merged_from_skill_ids.Count > 0)
            return new List<StringName>(sp.merged_from_skill_ids);
        return new List<StringName>();
    }

    // 当前没有生产调用；本实现依赖 merge source 图保持无环。
    // 若未来接入生产路径，须先在递归下降前标记访问节点，并在写入/读档边界拒绝环，
    // 否则 A -> B -> A 会持续递归直至栈溢出。
    internal List<StringName> GetMergedSourceSkillIdsRecursiveTyped(StringName sid)
    {
        var r = new List<StringName>();
        var visited = new HashSet<StringName>();
        foreach (var s in GetMergedSourceSkillIdsTyped(sid))
            _append_recursive_merge_source(s, r, visited);
        return r;
    }

    private void _append_recursive_merge_source(
        StringName sid,
        List<StringName> results,
        HashSet<StringName> visited
    )
    {
        if (visited.Contains(sid))
            return;
        foreach (var ns in GetMergedSourceSkillIdsTyped(sid))
            _append_recursive_merge_source(ns, results, visited);
        if (visited.Contains(sid))
            return;
        visited.Add(sid);
        results.Add(sid);
    }

    public void SyncDefaultCombatResourceUnlocks()
    {
        foreach (var rid in CombatResourceIds.DefaultUnlocked)
            UnlockCombatResource(rid);
    }

    public bool HasCombatResourceUnlocked(StringName rid) =>
        HasStringName(_unlockedCombatResourceIds, rid);

    public bool UnlockCombatResource(StringName rid)
    {
        if (
            rid == ""
            || CombatResourceIds.ToResourceKind(rid) == CombatResourceIdKind.Unknown
            || HasStringName(_unlockedCombatResourceIds, rid)
        )
            return false;
        AddUniqueStringName(_unlockedCombatResourceIds, rid);
        return true;
    }

    public void SetKnownKnowledgeIds(IEnumerable values) => SetUniqueStringNames(_knownKnowledgeIds, values);

    public void SetActiveCoreSkillIds(IEnumerable values) =>
        SetUniqueStringNames(_activeCoreSkillIds, values);

    private void SetSkillProgressStates(Godot.Collections.Dictionary values)
    {
        _skills.Clear();
        if (values == null)
            return;
        foreach (Variant rawKey in values.Keys)
        {
            StringName skillId = ProgressionDataUtils.to_string_name(rawKey);
            if (skillId == "")
                continue;
            object rawValue = values[rawKey];
            if (!TryAsDictionary(rawValue, out Godot.Collections.Dictionary skillPayload))
                continue;
            UnitSkillProgress skillProgress = UnitSkillProgress.FromDictionary(skillPayload);
            if (skillProgress == null || skillProgress.skill_id == "" || skillProgress.skill_id != skillId)
                continue;
            _skills[skillId] = skillProgress.DuplicateState();
        }
    }

    public void SetSkillProgressStates(
        IEnumerable<KeyValuePair<StringName, UnitSkillProgress>> values
    )
    {
        _skills.Clear();
        if (values == null)
            return;
        foreach (KeyValuePair<StringName, UnitSkillProgress> pair in values)
        {
            if (
                pair.Key == ""
                || pair.Value == null
                || pair.Value.skill_id == ""
                || pair.Value.skill_id != pair.Key
            )
                continue;
            _skills[pair.Key] = pair.Value.DuplicateState();
        }
    }

    private void SetAttributeGrowthProgress(Godot.Collections.Dictionary values)
    {
        _attributeGrowthProgress.Clear();
        if (values == null)
            return;
        foreach (KeyValuePair<StringName, int> pair in ProgressionDataUtils.to_string_name_int_dictionary(values))
            _attributeGrowthProgress[pair.Key] = pair.Value;
    }

    public void SetAttributeGrowthProgress(IEnumerable<KeyValuePair<StringName, int>> values)
    {
        _attributeGrowthProgress.Clear();
        if (values == null)
            return;
        foreach (KeyValuePair<StringName, int> pair in values)
        {
            if (pair.Key == "" || pair.Value < 0)
                continue;
            _attributeGrowthProgress[pair.Key] = pair.Value;
        }
    }

    public bool TryGetAttributeGrowthProgressAmount(StringName attributeId, out int amount)
    {
        if (attributeId != "" && _attributeGrowthProgress.TryGetValue(attributeId, out amount))
            return true;
        amount = 0;
        return false;
    }

    public void SetAttributeGrowthProgressAmount(StringName attributeId, int amount)
    {
        if (attributeId == "" || amount < 0)
            return;
        _attributeGrowthProgress[attributeId] = amount;
    }

    public void SetBlockedRelearnSkillIds(IEnumerable values) =>
        SetUniqueStringNames(_blockedRelearnSkillIds, values);

    private void SetAchievementProgressStates(Godot.Collections.Dictionary values)
    {
        _achievementProgress.Clear();
        if (values == null)
            return;
        foreach (Variant rawKey in values.Keys)
        {
            StringName achievementId = ProgressionDataUtils.to_string_name(rawKey);
            if (achievementId == "")
                continue;
            object rawValue = values[rawKey];
            if (!TryAsDictionary(rawValue, out Godot.Collections.Dictionary progressPayload))
                continue;
            AchievementProgressState progressState =
                AchievementProgressState.FromDictionary(progressPayload);
            if (progressState == null || progressState.achievement_id != achievementId)
                continue;
            _achievementProgress[achievementId] = progressState.DuplicateState();
        }
    }

    public void SetAchievementProgressStates(
        IEnumerable<KeyValuePair<StringName, AchievementProgressState>> values
    )
    {
        _achievementProgress.Clear();
        if (values == null)
            return;
        foreach (KeyValuePair<StringName, AchievementProgressState> pair in values)
        {
            if (pair.Key == "" || pair.Value == null || pair.Value.achievement_id != pair.Key)
                continue;
            _achievementProgress[pair.Key] = pair.Value.DuplicateState();
        }
    }

    private void SetProfessionProgressStates(Godot.Collections.Dictionary values)
    {
        _professions.Clear();
        if (values == null)
            return;
        foreach (Variant rawKey in values.Keys)
        {
            StringName professionId = ProgressionDataUtils.to_string_name(rawKey);
            if (professionId == "")
                continue;
            object rawValue = values[rawKey];
            if (!TryAsDictionary(rawValue, out Godot.Collections.Dictionary professionPayload))
                continue;
            UnitProfessionProgress professionProgress =
                UnitProfessionProgress.FromDictionary(professionPayload);
            if (
                professionProgress == null
                || professionProgress.profession_id == ""
                || professionProgress.profession_id != professionId
            )
                continue;
            _professions[professionId] = professionProgress.DuplicateState();
        }
    }

    public void SetProfessionProgressStates(
        IEnumerable<KeyValuePair<StringName, UnitProfessionProgress>> values
    )
    {
        _professions.Clear();
        if (values == null)
            return;
        foreach (KeyValuePair<StringName, UnitProfessionProgress> pair in values)
        {
            if (
                pair.Key == ""
                || pair.Value == null
                || pair.Value.profession_id == ""
                || pair.Value.profession_id != pair.Key
            )
                continue;
            _professions[pair.Key] = pair.Value.DuplicateState();
        }
    }

    private void SetMergedSkillSourceMap(Godot.Collections.Dictionary values)
    {
        _mergedSkillSourceMap.Clear();
        if (values == null)
            return;
        foreach (var rawKey in values.Keys)
        {
            StringName skillId = ProgressionDataUtils.to_string_name(rawKey);
            if (skillId == "")
                continue;
            _mergedSkillSourceMap[skillId] = ToUniqueStringNameList(
                ProgressionDataUtils.to_string_name_array(values[rawKey])
            );
        }
    }

    public void SetMergedSkillSourceMap(
        IEnumerable<KeyValuePair<StringName, List<StringName>>> values
    )
    {
        _mergedSkillSourceMap.Clear();
        if (values == null)
            return;
        foreach (KeyValuePair<StringName, List<StringName>> pair in values)
        {
            if (pair.Key == "")
                continue;
            _mergedSkillSourceMap[pair.Key] = ToUniqueStringNameList(pair.Value);
        }
    }

    public void SetUnlockedCombatResourceIds(IEnumerable values) =>
        SetUniqueStringNames(_unlockedCombatResourceIds, values);

    public UnitProgress DuplicateState()
    {
        var copy = new UnitProgress
        {
            version = version,
            unit_id = unit_id,
            display_name = display_name,
            character_level = character_level,
            PersistentHpMaxPenalty = PersistentHpMaxPenalty,
            PracticeState = PracticeState.DuplicateState(),
            unit_base_attributes = unit_base_attributes?.DuplicateState() ?? new UnitBaseAttributes(),
            reputation_state = reputation_state?.DuplicateState() ?? new UnitReputationState(),
        };
        copy.SetKnownKnowledgeIds(_knownKnowledgeIds);
        copy.SetSkillProgressStates(_skills);
        copy.SetActiveCoreSkillIds(_activeCoreSkillIds);
        copy.SetAttributeGrowthProgress(_attributeGrowthProgress);
        copy.SetAchievementProgressStates(_achievementProgress);
        copy.SetProfessionProgressStates(_professions);
        copy.SetBlockedRelearnSkillIds(_blockedRelearnSkillIds);
        copy.SetMergedSkillSourceMap(_mergedSkillSourceMap);
        copy.SetUnlockedCombatResourceIds(_unlockedCombatResourceIds);
        copy.SyncActiveCoreSkillIds();
        copy.SyncDefaultCombatResourceUnlocks();
        return copy;
    }

    public Godot.Collections.Dictionary ToDictionary()
    {
        SyncActiveCoreSkillIds();
        SyncDefaultCombatResourceUnlocks();
        var sd = new Godot.Collections.Dictionary();
        foreach (StringName skillId in GetSortedSkillIdsTyped())
        {
            var sp = GetSkillProgress(skillId);
            if (sp != null)
                sd[skillId] = sp.ToDictionary();
        }
        var pd = new Godot.Collections.Dictionary();
        foreach (StringName professionId in GetSortedProfessionIdsTyped())
        {
            var pp = GetProfessionProgress(professionId);
            if (pp != null)
                pd[professionId] = pp.ToDictionary();
        }
        var ad = new Godot.Collections.Dictionary();
        foreach (var k in ProgressionDataUtils.sorted_string_keys(BuildAchievementProgressDictionary()))
        {
            var ap = GetAchievementProgressState(new StringName(k));
            if (ap != null)
                ad[k] = ap.ToDictionary();
        }
        return new Godot.Collections.Dictionary
        {
            { "version", version },
            { "unit_id", (string)unit_id },
            { "display_name", display_name },
            { "character_level", character_level },
            { "persistent_hp_max_penalty", PersistentHpMaxPenalty },
            { "practice_state", PracticeState.ToDictionary() },
            {
                "unit_base_attributes",
                unit_base_attributes?.ToDictionary() ?? new Godot.Collections.Dictionary()
            },
            {
                "reputation_state",
                reputation_state?.ToDictionary() ?? new Godot.Collections.Dictionary()
            },
            { "skills", sd },
            { "professions", pd },
            {
                "known_knowledge_ids",
                ProgressionDataUtils.string_name_array_to_string_array(_knownKnowledgeIds)
            },
            {
                "active_core_skill_ids",
                ProgressionDataUtils.string_name_array_to_string_array(_activeCoreSkillIds)
            },
            {
                "attribute_growth_progress",
                ProgressionDataUtils.string_name_int_map_to_string_dict(_attributeGrowthProgress)
            },
            { "achievement_progress", ad },
            {
                "blocked_relearn_skill_ids",
                ProgressionDataUtils.string_name_array_to_string_array(_blockedRelearnSkillIds)
            },
            {
                "merged_skill_source_map",
                ProgressionDataUtils.string_name_array_map_to_string_dict(_mergedSkillSourceMap)
            },
            {
                "unlocked_combat_resource_ids",
                ProgressionDataUtils.string_name_array_to_string_array(_unlockedCombatResourceIds)
            },
        };
    }

    public static UnitProgress FromDictionary(Godot.Collections.Dictionary data) =>
        FromDictionary(data, out _);

    public static UnitProgress FromDictionary(Godot.Collections.Dictionary data, out string failureReason)
    {
        failureReason = "invalid progression fields or values";
        if (!_hef(data, TO_DICT_FIELDS))
            return null;
        if (!TryGetDictionary(data, "practice_state", out var practiceData))
            return null;
        CharacterPracticeState practiceState = CharacterPracticeState.FromDictionary(practiceData, out string practiceFailure);
        if (practiceState == null)
        {
            failureReason = "practice_state: " + practiceFailure;
            return null;
        }
        if (
            !TryGetDictionary(
                data,
                "unit_base_attributes",
                out Godot.Collections.Dictionary unitBaseAttributesData
            )
        )
            return null;
        if (
            !TryGetDictionary(
                data,
                "reputation_state",
                out Godot.Collections.Dictionary reputationStateData
            )
        )
            return null;
        if (!TryGetDictionary(data, "skills", out Godot.Collections.Dictionary skillsData))
            return null;
        if (
            !TryGetDictionary(data, "professions", out Godot.Collections.Dictionary professionsData)
        )
            return null;
        if (
            !TryGetArray(
                data,
                "known_knowledge_ids",
                out Godot.Collections.Array knownKnowledgeIdValues
            )
        )
            return null;
        if (
            !TryGetArray(
                data,
                "active_core_skill_ids",
                out Godot.Collections.Array activeCoreSkillIdValues
            )
        )
            return null;
        if (
            !TryGetDictionary(
                data,
                "attribute_growth_progress",
                out Godot.Collections.Dictionary attributeGrowthProgressData
            )
        )
            return null;
        if (
            !TryGetDictionary(
                data,
                "achievement_progress",
                out Godot.Collections.Dictionary achievementProgressData
            )
        )
            return null;
        if (
            !TryGetArray(
                data,
                "blocked_relearn_skill_ids",
                out Godot.Collections.Array blockedRelearnSkillIdValues
            )
        )
            return null;
        if (
            !TryGetDictionary(
                data,
                "merged_skill_source_map",
                out Godot.Collections.Dictionary mergedSkillSourceMapData
            )
        )
            return null;
        if (
            !TryGetArray(
                data,
                "unlocked_combat_resource_ids",
                out Godot.Collections.Array unlockedCombatResourceIdValues
            )
        )
            return null;
        if (!TryGetStrictInt(data, "version", out int versionValue) || versionValue != 3)
        {
            failureReason = "version: expected 3";
            return null;
        }

        var parsedUnitId = _parse_required_string_name(data, "unit_id", out bool unitIdOk);
        if (!unitIdOk)
            return null;
        if (!TryGetStrictString(data, "display_name", out string parsedDisplayName))
            return null;
        if (parsedDisplayName.StripEdges().Length == 0)
            return null;
        if (!TryGetStrictInt(data, "character_level", out int characterLevelValue)
            || characterLevelValue < 0)
            return null;

        var parsedKnownKnowledgeIds = _parse_unique_string_name_array(
            knownKnowledgeIdValues
        );
        if (parsedKnownKnowledgeIds == null)
            return null;
        var parsedActiveCoreSkillIds = _parse_unique_string_name_array(
            activeCoreSkillIdValues
        );
        if (parsedActiveCoreSkillIds == null)
            return null;
        var parsedAttributeGrowthProgress = _parse_nonnegative_int_map(
            attributeGrowthProgressData
        );
        if (parsedAttributeGrowthProgress == null)
            return null;
        var parsedBlockedRelearnSkillIds = _parse_unique_string_name_array(
            blockedRelearnSkillIdValues
        );
        if (parsedBlockedRelearnSkillIds == null)
            return null;
        var parsedMergedSkillSourceMap = _parse_string_name_array_map(
            mergedSkillSourceMapData
        );
        if (parsedMergedSkillSourceMap == null)
            return null;
        var parsedUnlockedResources = _parse_unique_string_name_array(
            unlockedCombatResourceIdValues
        );
        if (parsedUnlockedResources == null)
            return null;
        foreach (var resourceId in parsedUnlockedResources)
            if (CombatResourceIds.ToResourceKind(resourceId) == CombatResourceIdKind.Unknown)
                return null;
        foreach (var defaultResourceId in CombatResourceIds.DefaultUnlocked)
            if (!parsedUnlockedResources.Contains(defaultResourceId))
                return null;

        var unitBaseAttributes = UnitBaseAttributes.FromDictionary(unitBaseAttributesData);
        var reputationState = UnitReputationState.FromDictionary(reputationStateData);
        if (unitBaseAttributes == null || reputationState == null)
            return null;
        if ((practiceState.Mp.PricingThreshold > 0
                && practiceState.Mp.InvestedWork >= PracticeGrowthRules.Price(unitBaseAttributes.GetAttributeValue("mp_max"), practiceState.Mp.PricingThreshold))
            || (practiceState.Aura.PricingThreshold > 0
                && practiceState.Aura.InvestedWork >= PracticeGrowthRules.Price(unitBaseAttributes.GetAttributeValue("aura_max"), practiceState.Aura.PricingThreshold)))
        {
            failureReason = "practice_state: unfinished work must be below the saved point price";
            return null;
        }

        if (!TryGetStrictInt(data, "persistent_hp_max_penalty", out int hpMaxPenalty) || hpMaxPenalty < 0)
            return null;

        var progress = new UnitProgress
        {
            version = versionValue,
            unit_id = parsedUnitId,
            display_name = parsedDisplayName,
            character_level = characterLevelValue,
            PersistentHpMaxPenalty = hpMaxPenalty,
            PracticeState = practiceState,
            unit_base_attributes = unitBaseAttributes,
            reputation_state = reputationState,
        };
        progress.SetKnownKnowledgeIds(parsedKnownKnowledgeIds);
        progress.SetBlockedRelearnSkillIds(parsedBlockedRelearnSkillIds);
        progress.SetAttributeGrowthProgress(parsedAttributeGrowthProgress);
        progress.SetMergedSkillSourceMap(parsedMergedSkillSourceMap);
        progress.SetUnlockedCombatResourceIds(parsedUnlockedResources);
        progress.SyncDefaultCombatResourceUnlocks();

        foreach (var key in skillsData.Keys)
        {
            var skillId = ProgressionDataUtils.to_string_name(key);
            if (skillId == "" || progress._skills.ContainsKey(skillId))
                return null;
            var skillProgressPayload = skillsData[key];
            if (!TryAsDictionary(skillProgressPayload, out Godot.Collections.Dictionary skillData))
                return null;
            var skillProgress = UnitSkillProgress.FromDictionary(skillData);
            if (
                skillProgress == null
                || skillProgress.skill_id == ""
                || skillProgress.skill_id != skillId
            )
                return null;
            progress.SetSkillProgress(skillProgress);
            if (skillProgress.merged_from_skill_ids.Count > 0)
                progress.RememberMergeSources(
                    skillProgress.skill_id,
                    skillProgress.merged_from_skill_ids
                );
        }


        foreach (var key in professionsData.Keys)
        {
            var professionId = ProgressionDataUtils.to_string_name(key);
            if (professionId == "" || progress._professions.ContainsKey(professionId))
                return null;
            var professionProgressPayload = professionsData[key];
            if (
                !TryAsDictionary(
                    professionProgressPayload,
                    out Godot.Collections.Dictionary professionData
                )
            )
                return null;
            var professionProgress = UnitProfessionProgress.FromDictionary(professionData);
            if (
                professionProgress == null
                || professionProgress.profession_id == ""
                || professionProgress.profession_id != professionId
            )
                return null;
            progress.SetProfessionProgress(professionProgress);
        }

        foreach (var key in achievementProgressData.Keys)
        {
            var achievementId = ProgressionDataUtils.to_string_name(key);
            if (achievementId == "" || progress._achievementProgress.ContainsKey(achievementId))
                return null;
            var achievementProgressPayload = achievementProgressData[key];
            if (
                !TryAsDictionary(
                    achievementProgressPayload,
                    out Godot.Collections.Dictionary achievementData
                )
            )
                return null;
            var progressState = AchievementProgressState.FromDictionary(achievementData);
            if (
                progressState == null
                || progressState.achievement_id == ""
                || progressState.achievement_id != achievementId
            )
                return null;
            progress.SetAchievementProgressState(progressState);
        }

        if (!progress.HasValidPromotionHistory())
        {
            failureReason = "promotion_history: ranks and unique growth triggers must match character_level";
            return null;
        }
        progress.SetActiveCoreSkillIds(parsedActiveCoreSkillIds);
        progress.SyncActiveCoreSkillIds();
        failureReason = "";
        return progress;
    }

    private static bool _hef(Godot.Collections.Dictionary d, IReadOnlyCollection<string> e)
    {
        if (d == null || d.Count != e.Count)
            return false;
        foreach (string fn in e)
            if (!d.ContainsKey(fn))
                return false;
        return true;
    }

    private static StringName _parse_required_string_name(
        Godot.Collections.Dictionary values,
        string key,
        out bool ok
    )
    {
        ok = false;
        if (values == null || !values.ContainsKey(key))
            return new StringName("");
        if (!TryGetStringLike(values, key, out string rawText))
            return new StringName("");
        var parsed = new StringName(rawText);
        if (parsed == "")
            return new StringName("");
        ok = true;
        return parsed;
    }

    private static StringName _parse_optional_string_name(
        Godot.Collections.Dictionary values,
        string key,
        out bool ok
    )
    {
        ok = false;
        if (values == null || !values.ContainsKey(key))
            return new StringName("");
        if (!TryGetStringLike(values, key, out string rawText))
            return new StringName("");
        ok = true;
        return new StringName(rawText);
    }

    private static StringNameList _parse_unique_string_name_array(
        Godot.Collections.Array values
    )
    {
        var parsed = new StringNameList();
        var seen = new HashSet<StringName>();
        foreach (var raw in values)
        {
            if (!TryAsStringLike(raw, out string rawText))
                return null;
            var value = new StringName(rawText);
            if (value == "" || !seen.Add(value))
                return null;
            parsed.Add(value);
        }
        return parsed;
    }

    private static void SetUniqueStringNames(List<StringName> target, IEnumerable values)
    {
        target.Clear();
        if (values == null)
            return;
        foreach (object value in values)
            AddUniqueStringName(target, ProgressionDataUtils.to_string_name(value));
    }

    private static void AddUniqueStringName(List<StringName> target, StringName value)
    {
        if (value == "" || target.Contains(value))
            return;
        target.Add(value);
    }

    private static bool HasStringName(IReadOnlyList<StringName> values, StringName target)
    {
        if (target == "")
            return false;
        foreach (StringName value in values)
            if (value == target)
                return true;
        return false;
    }

    internal List<StringName> GetSortedSkillIdsTyped()
    {
        var sortedKeys = new List<StringName>(_skills.Keys);
        sortedKeys.Sort(
            static (left, right) =>
                System.StringComparer.Ordinal.Compare(left.ToString(), right.ToString())
        );
        return sortedKeys;
    }

    internal List<StringName> GetSortedProfessionIdsTyped()
    {
        var sortedKeys = new List<StringName>(_professions.Keys);
        sortedKeys.Sort(
            static (left, right) =>
                System.StringComparer.Ordinal.Compare(left.ToString(), right.ToString())
        );
        return sortedKeys;
    }

    private static Dictionary<StringName, int> _parse_nonnegative_int_map(
        Godot.Collections.Dictionary values
    )
    {
        var parsed = new Dictionary<StringName, int>();
        var seen = new HashSet<StringName>();
        foreach (var rawKey in values.Keys)
        {
            if (!TryAsStringLike(rawKey, out string rawKeyText))
                return null;
            var key = new StringName(rawKeyText);
            if (key == "" || !seen.Add(key))
                return null;
            var rawValue = values[rawKey];
            if (!TryAsStrictInt(rawValue, out int parsedValue) || parsedValue < 0)
                return null;
            parsed[key] = parsedValue;
        }
        return parsed;
    }

    private static Dictionary<StringName, List<StringName>> _parse_string_name_array_map(
        Godot.Collections.Dictionary values
    )
    {
        var parsed = new Dictionary<StringName, List<StringName>>();
        var seen = new HashSet<StringName>();
        foreach (var rawKey in values.Keys)
        {
            if (!TryAsStringLike(rawKey, out string rawKeyText))
                return null;
            var key = new StringName(rawKeyText);
            if (key == "" || !seen.Add(key))
                return null;
            var rawValues = values[rawKey];
            if (!TryAsArray(rawValues, out Godot.Collections.Array sourceValues))
                return null;
            var parsedArray = _parse_unique_string_name_array(sourceValues);
            if (parsedArray == null)
                return null;
            parsed[key] = ToUniqueStringNameList(parsedArray);
        }
        return parsed;
    }

    private Godot.Collections.Dictionary BuildMergedSkillSourceMapDictionary()
    {
        return ProgressionDataUtils.string_name_array_map_to_string_dict(_mergedSkillSourceMap);
    }

    private Godot.Collections.Dictionary BuildSkillDictionary()
    {
        var result = new Godot.Collections.Dictionary();
        foreach (StringName skillId in GetSortedSkillIdsTyped())
        {
            if (_skills.TryGetValue(skillId, out UnitSkillProgress value))
                result[skillId] = value?.ToDictionary() ?? new Godot.Collections.Dictionary();
        }
        return result;
    }

    private Godot.Collections.Dictionary BuildProfessionDictionary()
    {
        var result = new Godot.Collections.Dictionary();
        foreach (StringName professionId in GetSortedProfessionIdsTyped())
        {
            if (_professions.TryGetValue(professionId, out UnitProfessionProgress value))
                result[professionId] = value?.ToDictionary() ?? new Godot.Collections.Dictionary();
        }
        return result;
    }

    private static List<StringName> ToUniqueStringNameList(IEnumerable values)
    {
        var result = new List<StringName>();
        if (values == null)
            return result;
        foreach (object rawValue in values)
            AddUniqueStringName(result, ProgressionDataUtils.to_string_name(rawValue));
        return result;
    }

    private Godot.Collections.Dictionary BuildAchievementProgressDictionary()
    {
        var result = new Godot.Collections.Dictionary();
        var sortedKeys = new List<string>();
        foreach (StringName key in _achievementProgress.Keys)
            sortedKeys.Add(key.ToString());
        sortedKeys.Sort(System.StringComparer.Ordinal);
        foreach (string key in sortedKeys)
        {
            var achievementId = new StringName(key);
            if (_achievementProgress.TryGetValue(achievementId, out AchievementProgressState value))
                result[achievementId] = value?.ToDictionary() ?? new Godot.Collections.Dictionary();
        }
        return result;
    }

    private static bool TryGetStringLike(
        Godot.Collections.Dictionary values,
        string key,
        out string value
    )
    {
        if (TryGetExactValue(values, key, out object rawValue)
            && TryAsStringLike(rawValue, out value))
        {
            return true;
        }
        value = "";
        return false;
    }

    private static bool TryGetStrictString(
        Godot.Collections.Dictionary values,
        string key,
        out string value
    )
    {
        if (TryGetExactValue(values, key, out object rawValue)
            && TryAsStrictString(rawValue, out value))
        {
            return true;
        }
        value = "";
        return false;
    }

    private static bool TryGetStrictInt(
        Godot.Collections.Dictionary values,
        string key,
        out int value
    )
    {
        if (TryGetExactValue(values, key, out object rawValue)
            && TryAsStrictInt(rawValue, out value))
        {
            return true;
        }
        value = 0;
        return false;
    }

    private static bool TryGetDictionary(
        Godot.Collections.Dictionary values,
        string key,
        out Godot.Collections.Dictionary value
    )
    {
        if (TryGetExactValue(values, key, out object rawValue)
            && TryAsDictionary(rawValue, out value))
        {
            return true;
        }
        value = new Godot.Collections.Dictionary();
        return false;
    }

    private static bool TryGetArray(
        Godot.Collections.Dictionary values,
        string key,
        out Godot.Collections.Array value
    )
    {
        if (TryGetExactValue(values, key, out object rawValue) && TryAsArray(rawValue, out value))
        {
            return true;
        }
        value = new Godot.Collections.Array();
        return false;
    }

    private static bool TryAsStringLike(object rawValue, out string value)
    {
        if (rawValue is Variant variant)
        {
            if (variant.VariantType == Variant.Type.String)
            {
                value = variant.AsString();
                return true;
            }
            if (variant.VariantType == Variant.Type.StringName)
            {
                value = variant.AsStringName().ToString();
                return true;
            }
            value = "";
            return false;
        }
        if (rawValue is string stringValue)
        {
            value = stringValue;
            return true;
        }
        if (rawValue is StringName stringNameValue)
        {
            value = stringNameValue.ToString();
            return true;
        }
        value = "";
        return false;
    }

    private static bool TryAsStrictString(object rawValue, out string value)
    {
        if (rawValue is Variant variant && variant.VariantType == Variant.Type.String)
        {
            value = variant.AsString();
            return true;
        }
        if (rawValue is string stringValue)
        {
            value = stringValue;
            return true;
        }
        value = "";
        return false;
    }

    private static bool TryAsStrictInt(object rawValue, out int value)
    {
        if (rawValue is Variant variant && variant.VariantType == Variant.Type.Int
            && variant.AsInt64() >= int.MinValue && variant.AsInt64() <= int.MaxValue)
        {
            value = variant.AsInt32();
            return true;
        }
        if (rawValue is int intValue)
        {
            value = intValue;
            return true;
        }
        value = 0;
        return false;
    }

    private static bool TryAsDictionary(
        object rawValue,
        out Godot.Collections.Dictionary value
    )
    {
        if (rawValue is Variant variant && variant.VariantType == Variant.Type.Dictionary)
        {
            value = variant.AsGodotDictionary();
            return true;
        }
        if (rawValue is Godot.Collections.Dictionary dictionary)
        {
            value = dictionary;
            return true;
        }
        value = new Godot.Collections.Dictionary();
        return false;
    }

    private static bool TryAsArray(object rawValue, out Godot.Collections.Array value)
    {
        if (rawValue is Variant variant && variant.VariantType == Variant.Type.Array)
        {
            value = variant.AsGodotArray();
            return true;
        }
        if (rawValue is Godot.Collections.Array array)
        {
            value = array;
            return true;
        }
        value = new Godot.Collections.Array();
        return false;
    }

    private static bool TryGetExactValue(
        Godot.Collections.Dictionary values,
        string key,
        out object value
    )
    {
        if (values != null && values.ContainsKey(key))
        {
            value = values[key];
            return true;
        }
        value = null;
        return false;
    }
}
```

```csharp
// scripts/systems/attributes/AttributeService.cs:243–319
    private AttributeSnapshot BuildSnapshot()
    {
        var snapshot = new AttributeSnapshot();
        var modifierEntries = CollectAllModifierEntries();
        var resolvedBaseValues = ResolveBaseAttributeValues(modifierEntries);

        foreach (StringName attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
            snapshot.SetValue(attributeId, GetDictInt(resolvedBaseValues, attributeId, 0));
        ApplyBaseAttributeModifierOverlays(snapshot, modifierEntries);

        foreach (StringName attributeId in GetKnownNonBaseAttributeIds())
        {
            int derivedValue = GetPersistentBaseValue(attributeId);
            if (attributeId == HP_MAX)
            {
                derivedValue = CalculateCharacterHpMax(
                    GetPersistentBaseValue(HP_MAX),
                    modifierEntries
                );
            }
            else if (attributeId == CHARACTER_HP_MAX_PERCENT_BONUS)
            {
                snapshot.SetValue(attributeId, ResolveCharacterHpMaxPercentBonus(modifierEntries));
                continue;
            }
            else if (attributeId == ARMOR_CLASS)
            {
                derivedValue = CalculateBaseArmorClass(resolvedBaseValues, modifierEntries);
            }
            else if (attributeId == ACTION_THRESHOLD)
            {
                derivedValue = CalculateBaseActionThreshold(resolvedBaseValues);
            }
            else if (attributeId == ARMOR_MAX_DEX_BONUS)
            {
                snapshot.SetValue(attributeId, ResolveArmorMaxDexBonus(modifierEntries));
                continue;
            }
            else if (_derived_rules.TryGetValue(attributeId, out DerivedAttributeRule rule))
            {
                if (rule != null)
                    derivedValue += rule.evaluate(resolvedBaseValues);
            }

            int resolvedValue = ApplyModifierPipeline(attributeId, derivedValue, modifierEntries);
            if (attributeId == HP_MAX)
                resolvedValue = Mathf.Max(1, resolvedValue - Mathf.Max(_unit_progress?.PersistentHpMaxPenalty ?? 0, 0));
            if (attributeId == MP_MAX)
            {
                int unreservedMpMax = Mathf.Max(resolvedValue, 0);
                int reservedMpMax = Mathf.Max(_reserved_mp_max, 0);
                snapshot.SetValue(MP_MAX_UNRESERVED, unreservedMpMax);
                snapshot.SetValue(RESERVED_MP_MAX, reservedMpMax);
                resolvedValue = Mathf.Max(unreservedMpMax - reservedMpMax, 0);
            }

            snapshot.SetValue(attributeId, resolvedValue);
        }

        foreach (StringName attributeId in GetAdditionalAttributeIds(modifierEntries))
        {
            if (snapshot.HasValue(attributeId))
                continue;
            snapshot.SetValue(
                attributeId,
                ApplyModifierPipeline(
                    attributeId,
                    GetPersistentBaseValue(attributeId),
                    modifierEntries
                )
            );
        }

        snapshot.SetValue(BASE_ATTACK_BONUS, CalculateBaseAttackBonus());
        snapshot.SetValue(SPELL_PROFICIENCY_BONUS, CalculateSpellProficiencyBonus());
        return snapshot;
    }
```

```csharp
// scripts/player/progression/PartyMemberState.cs:128–135
    internal int GetTotalReservedMpMax()
    {
        int total = 0;
        foreach (ContingencyMatrixSetupState setup in _contingencyMatrixSetups)
            if (setup != null && setup.Charged)
                total += Mathf.Max(setup.ReservedMpMax, 0);
        return total;
    }
```

```csharp
// scripts/player/progression/PartyMemberState.cs:245–248
    public void SetCurrentMp(int mp)
    {
        current_mp = Mathf.Max(mp, 0);
    }
```

```csharp
// scripts/player/progression/PartyMemberState.cs:250–253
    public void SetCurrentAura(int aura)
    {
        current_aura = Mathf.Max(aura, 0);
    }
```

```csharp
// scripts/player/progression/PartyMemberState.cs:262–267
    public void ClampVitals(int hpMax, int mpMax, int auraMax)
    {
        current_hp = ClampResource(current_hp, hpMax);
        current_mp = ClampResource(current_mp, mpMax);
        current_aura = ClampResource(current_aura, auraMax);
    }
```

```csharp
// scripts/player/progression/PartyState.SaveSnapshot.cs:138–212
    private static Dictionary<string, object> BuildUnitProgressPlain(UnitProgress progress)
    {
        progress.SyncActiveCoreSkillIds();
        progress.SyncDefaultCombatResourceUnlocks();

        var skills = EmptyMap();
        foreach (StringName skillId in progress.GetSortedSkillIdsTyped())
        {
            UnitSkillProgress skill = progress.GetSkillProgress(skillId);
            if (skill != null)
                skills[skillId.ToString()] = BuildUnitSkillProgressPlain(skill);
        }

        var professions = EmptyMap();
        foreach (StringName professionId in progress.GetSortedProfessionIdsTyped())
        {
            UnitProfessionProgress profession = progress.GetProfessionProgress(professionId);
            if (profession != null)
                professions[professionId.ToString()] = BuildUnitProfessionProgressPlain(profession);
        }

        var achievements = EmptyMap();
        foreach (StringName achievementId in SortedKeys(progress.AchievementProgressTyped))
        {
            AchievementProgressState achievement = progress.GetAchievementProgressState(
                achievementId
            );
            if (achievement != null)
                achievements[achievementId.ToString()] = BuildAchievementProgressPlain(
                    achievement
                );
        }

        return Map(
            ("version", progress.version),
            ("unit_id", progress.unit_id.ToString()),
            ("display_name", progress.display_name),
            ("character_level", progress.character_level),
            ("persistent_hp_max_penalty", progress.PersistentHpMaxPenalty),
            ("practice_state", progress.PracticeState.BuildPlainSnapshot()),
            (
                "unit_base_attributes",
                progress.unit_base_attributes != null
                    ? BuildUnitBaseAttributesPlain(progress.unit_base_attributes)
                    : EmptyMap()
            ),
            (
                "reputation_state",
                progress.reputation_state != null
                    ? BuildUnitReputationStatePlain(progress.reputation_state)
                    : EmptyMap()
            ),
            ("skills", skills),
            ("professions", professions),
            ("known_knowledge_ids", BuildStringList(progress.KnownKnowledgeIdsTyped)),
            ("active_core_skill_ids", BuildStringList(progress.ActiveCoreSkillIdsTyped)),
            (
                "attribute_growth_progress",
                BuildStringNameIntMap(progress.AttributeGrowthProgressTyped, sortKeys: false)
            ),
            ("achievement_progress", achievements),
            (
                "blocked_relearn_skill_ids",
                BuildStringList(progress.BlockedRelearnSkillIdsTyped)
            ),
            (
                "merged_skill_source_map",
                BuildStringNameListMap(progress.MergedSkillSourceMapTyped)
            ),
            (
                "unlocked_combat_resource_ids",
                BuildStringList(progress.UnlockedCombatResourceIdsTyped)
            )
        );
    }
```

```csharp
// scripts/player/progression/PartyState.SaveSnapshot.cs:214–232
    private static Dictionary<string, object> BuildUnitBaseAttributesPlain(
        UnitBaseAttributes attributes
    )
    {
        return Map(
            ("strength", attributes.strength),
            ("agility", attributes.agility),
            ("constitution", attributes.constitution),
            ("perception", attributes.perception),
            ("intelligence", attributes.intelligence),
            ("willpower", attributes.willpower),
            (
                "custom_stats",
                attributes.custom_stats != null
                    ? BuildStringNameIntMap(attributes.custom_stats.ValuesTyped, sortKeys: true)
                    : EmptyMap()
            )
        );
    }
```

```csharp
// scripts/player/progression/PartyState.SaveSnapshot.cs:249–268
    private static Dictionary<string, object> BuildUnitSkillProgressPlain(
        UnitSkillProgress skill
    )
    {
        return Map(
            ("skill_id", skill.skill_id.ToString()),
            ("is_learned", skill.is_learned),
            ("skill_level", skill.skill_level),
            ("current_mastery", skill.current_mastery),
            ("total_mastery_earned", skill.total_mastery_earned),
            ("is_core", skill.is_core),
            ("assigned_profession_id", skill.assigned_profession_id.ToString()),
            ("merged_from_skill_ids", BuildStringList(skill.merged_from_skill_ids)),
            ("mastery_from_training", skill.mastery_from_training),
            ("mastery_from_battle", skill.mastery_from_battle),
            ("profession_granted_by", skill.profession_granted_by.ToString()),
            ("granted_source_type", skill.granted_source_type.ToString()),
            ("granted_source_id", skill.granted_source_id.ToString())
        );
    }
```

```csharp
// scripts/systems/progression/CharacterProgressionCapabilities.cs:19–31
public interface ICharacterSkillLearningGateway
{
    PracticeSkillLearnStatus GetPracticeSkillLearnStatus(
        StringName memberId,
        StringName skillId
    );

    bool LearnSkill(
        StringName memberId,
        StringName skillId,
        bool confirmPracticeReplacement
    );
}
```

```csharp
// scripts/systems/progression/CharacterCreationService.cs:272–298
    internal static bool InitializeCreationGrowth(
        PartyMemberState member,
        ProgressionIdentityCatalogData catalog,
        int creationWorldStep
    )
    {
        if (member == null || catalog == null || creationWorldStep < 0)
            return false;
        member.SetAgeYearBoundary(creationWorldStep);
        if (member.progression != null)
        {
            member.progression.PracticeState.Mp.LastSettledWorldStep = creationWorldStep;
            member.progression.PracticeState.Aura.LastSettledWorldStep = creationWorldStep;
        }
        RacialGrowthProfileDefinition profile = RacialGrowthRules.ResolveGrowthProfile(
            catalog,
            member.race_id,
            member.subrace_id
        );
        return profile == null
            ? member.SetRacialGrowth("", 0, 0)
            : member.SetRacialGrowth(
                profile.ProfileId,
                profile.InitialPoints,
                creationWorldStep
            );
    }
```

```csharp
// scripts/systems/progression/CharacterManagementModule.cs:578–579
    internal AttributeSourceContext build_attribute_source_context(StringName member_id) =>
        build_attribute_source_context(member_id, null);
```

```csharp
// scripts/systems/progression/CharacterManagementModule.cs:581–637
    internal AttributeSourceContext build_attribute_source_context(
        StringName member_id,
        EquipmentState equipment_state_override
    )
    {
        var member_state = GetMemberState(member_id);
        var context = new AttributeSourceContext();
        if (member_state == null)
            return context;

        context.unit_progress = member_state.progression;
        context.skill_definitions = _progression_content_catalog.Skills;
        context.profession_defs = _progression_content_catalog.Professions;
        context.TrustedProgressionCatalog = _progression_content_catalog;
        context.race_def = GetRaceDefForMember(member_id);
        context.subrace_def = GetSubraceDefForMember(member_id);
        context.age_stage_rule = GetAgeStageRuleForMember(member_id);
        context.origin_def = GetOriginDefForMember(member_id);
        context.age_stage_source_type = member_state.effective_age_stage_source_type;
        context.age_stage_source_id = member_state.effective_age_stage_source_id;
        context.bloodline_def = GetBloodlineDefForMember(member_id);
        context.bloodline_stage_def = GetBloodlineStageDefForMember(member_id);
        context.ascension_def = GetAscensionDefForMember(member_id);
        context.ascension_stage_def = GetAscensionStageDefForMember(member_id);
        context.versatility_pick = member_state.versatility_pick;
        context.reserved_mp_max = member_state.GetTotalReservedMpMax();
        RacialGrowthRules.ApplyAttributeSources(context, member_state, _progression_identity_catalog);
        var equipment_state = equipment_state_override ?? member_state.equipment_state;
        IReadOnlyList<AttributeModifierDefinition> equipmentModifiers =
            _party_equipment_service.BuildAttributeModifiersTyped(equipment_state);
        var combinedEquipmentModifiers = new List<AttributeModifierDefinition>(
            equipmentModifiers
        );
        if (_character_trait_service != null)
        {
            EffectiveTraitSet effectiveTraits = _character_trait_service.BuildEffectiveTraits(
                member_id,
                equipment_state,
                out GearSetEvaluationSnapshot gearSetEvaluation
            );
            combinedEquipmentModifiers.AddRange(gearSetEvaluation.AttributeModifiers);
            IReadOnlyList<AttributeModifierDefinition> traitModifiers =
                _character_trait_service.ResolveTraitAttributeModifiers(effectiveTraits, equipment_state);
            context.trait_attribute_modifiers = traitModifiers;
        }
        else
        {
            combinedEquipmentModifiers.AddRange(
                EvaluateGearSets(member_id, equipment_state).AttributeModifiers
            );
        }
        context.equipment_state = combinedEquipmentModifiers.AsReadOnly();
        context.stage_advancement_modifiers = _collect_active_stage_advancement_modifiers(
            member_state
        );
        return context;
    }
```

```csharp
// scripts/systems/progression/CharacterManagementModule.cs:1452–1514
    private bool _learn_skill_internal(
        StringName member_id,
        StringName skill_id,
        CharacterProgressionDelta delta = null,
        LearnSkillOptionsData options = null
    )
    {
        var member_state = GetMemberState(member_id);
        if (member_state == null || member_state.progression is not UnitProgress progression)
            return false;

        options ??= new LearnSkillOptionsData();
        var practice_service = _build_practice_growth_service();
        var practice_status = ValidatePracticeLearning(member_state, skill_id,
            practice_service.GetSkillLearnedStatusTyped(skill_id, progression));
        var progression_service = BuildProgressionService(progression);
        if (practice_status.IsPracticeSkill)
        {
            if (practice_status.NeedsReplacement)
            {
                if (!options.ConfirmPracticeReplacement)
                    return false;
                if (!progression_service.CanLearnSkill(skill_id))
                    return false;
                if (!practice_service.ApplyReplacement(skill_id, progression, true))
                    return false;
                progression_service.RefreshRuntimeState();
                var replacement_achievement_ids = RecordAchievementEvent(
                    member_id,
                    "skill_learned",
                    1,
                    skill_id
                );
                delta?.AppendUnlockedAchievementIds(replacement_achievement_ids);
                PromotionAvailabilityRevision++;
                return true;
            }
            if (!practice_status.CanLearn)
                return false;
        }

        if (!progression_service.LearnSkill(skill_id))
            return false;
        if (practice_status.IsPracticeSkill)
        {
            bool firstPool = practice_service.InjectFirstUnlockStartingValues(member_state, practice_status.TrackType);
            if (firstPool)
            {
                var resource = practice_status.TrackType == (StringName)"meditation"
                    ? PracticeGrowthResource.Mp : PracticeGrowthResource.Aura;
                StringName attribute = PracticeGrowthService.ResourceAttribute(resource);
                int seed = System.Math.Min(GetPermanentPracticeAttributes(member_id).GetValue(attribute),
                    GetMemberAttributeSnapshot(member_id).GetValue(attribute));
                if (resource == PracticeGrowthResource.Mp) member_state.SetCurrentMp(seed);
                else member_state.SetCurrentAura(seed);
            }
            _clamp_member_vitals_to_current_attribute_snapshot(member_state);
        }
        var achievement_ids = RecordAchievementEvent(member_id, "skill_learned", 1, skill_id);
        delta?.AppendUnlockedAchievementIds(achievement_ids);
        PromotionAvailabilityRevision++;
        return true;
    }
```

```csharp
// scripts/systems/progression/CharacterManagementModule.cs:2437–2443
    private PracticeGrowthService _build_practice_growth_service()
    {
        var service = new PracticeGrowthService();
        service.Setup(_skill_definition_index, _profession_def_index);
        service.Configure(_practice_definitions, _progression_identity_catalog);
        return service;
    }
```

```csharp
// scripts/systems/progression/ProgressionService.cs:98–115
    public bool LearnSkill(StringName skillId)
    {
        if (!CanLearnSkill(skillId))
            return false;

        SkillDefinition skillDefinition = GetSkillDefinition(skillId);
        if (skillDefinition.UnlockModeKind == SkillUnlockMode.CompositeUpgrade)
            return LearnCompositeUpgrade(skillDefinition);

        UnitSkillProgress skillProgress = _unit_progress.GetSkillProgress(skillId);
        if (skillProgress == null)
            skillProgress = new UnitSkillProgress { skill_id = skillId };

        skillProgress.is_learned = true;
        _unit_progress.SetSkillProgress(skillProgress);
        RefreshRuntimeState();
        return true;
    }
```

```csharp
// scripts/systems/progression/ProgressionService.cs:142–170
    private bool CanLearnSkill(StringName skillId, bool bypassInitialRequirements)
    {
        SkillDefinition skillDefinition = GetSkillDefinition(skillId);
        if (_unit_progress == null || skillDefinition == null)
            return false;
        if (HasInvalidPracticeConfiguration(skillDefinition))
            return false;
        if (IsSkillRelearnBlocked(skillId))
            return false;
        if (IsManualSkillLearnSourceBlocked(skillDefinition.LearnSourceKind))
            return false;

        UnitSkillProgress skillProgress = _unit_progress.GetSkillProgress(skillId);
        if (skillProgress != null && skillProgress.is_learned)
            return false;
        if (!CanLearnSkillRequirements(skillDefinition.LearnRequirements))
            return false;
        if (!CanSatisfyKnowledgeRequirements(skillDefinition.KnowledgeRequirements))
            return false;
        if (!CanSatisfySkillLevelRequirements(skillDefinition.SkillLevelRequirements))
            return false;
        if (!bypassInitialRequirements && !CanSatisfyAttributeRequirements(skillDefinition.AttributeRequirements))
            return false;
        if (!bypassInitialRequirements && !CanSatisfyAchievementRequirements(skillDefinition.AchievementRequirements))
            return false;
        if (skillDefinition.UnlockModeKind == SkillUnlockMode.CompositeUpgrade)
            return CanLearnCompositeUpgrade(skillDefinition);
        return true;
    }
```

```csharp
// scripts/systems/progression/ProgressionService.cs:212–276
    public bool GrantSkillMastery(StringName skillId, int amount, StringName sourceType)
    {
        if (_unit_progress == null || amount <= 0)
            return false;

        SkillDefinition skillDefinition = GetSkillDefinition(skillId);
        UnitSkillProgress skillProgress = _unit_progress.GetSkillProgress(skillId);
        if (skillDefinition == null || skillProgress == null || !skillProgress.is_learned)
            return false;
        if (
            skillDefinition.MasterySources.Count > 0
            && !HasStringName(skillDefinition.MasterySources, sourceType)
        )
            return false;

        int effectiveMaxLevel = GetEffectiveSkillMaxLevel(skillDefinition, skillProgress);
        if (effectiveMaxLevel <= 0)
        {
            skillProgress.skill_level = 0;
            skillProgress.current_mastery = 0;
            _unit_progress.SetSkillProgress(skillProgress);
            RefreshRuntimeState();
            return false;
        }

        // Authored half-point costs keep integer state; source rewards remain whole points.
        if (skillDefinition.PracticeTier != "" && skillProgress.skill_level >= effectiveMaxLevel)
            return false;
        amount = checked(amount * skillDefinition.MasteryUnitScale);
        skillProgress.total_mastery_earned = checked(skillProgress.total_mastery_earned + amount);
        if (sourceType == "training")
            skillProgress.mastery_from_training += amount;
        else if (sourceType == "battle")
            skillProgress.mastery_from_battle += amount;

        if (skillProgress.skill_level >= effectiveMaxLevel)
        {
            skillProgress.skill_level = effectiveMaxLevel;
            skillProgress.current_mastery = 0;
            _unit_progress.SetSkillProgress(skillProgress);
            RefreshRuntimeState();
            return true;
        }

        skillProgress.current_mastery += amount;
        while (skillProgress.skill_level < effectiveMaxLevel)
        {
            int masteryRequired = skillDefinition.GetMasteryRequiredForLevel(skillProgress.skill_level);
            if (masteryRequired <= 0 || skillProgress.current_mastery < masteryRequired)
                break;

            skillProgress.current_mastery -= masteryRequired;
            skillProgress.skill_level += 1;
        }

        if (skillProgress.skill_level >= effectiveMaxLevel)
        {
            skillProgress.skill_level = effectiveMaxLevel;
            skillProgress.current_mastery = 0;
        }

        _unit_progress.SetSkillProgress(skillProgress);
        RefreshRuntimeState();
        return true;
    }
```

```csharp
// scripts/systems/progression/ProgressionService.cs:1220–1239
    private void SyncCombatResourceUnlocksFromLearnedSkills()
    {
        if (_unit_progress == null)
            return;

        foreach (StringName skillId in _unit_progress.GetSortedSkillIdsTyped())
        {
            UnitSkillProgress skillProgress = _unit_progress.GetSkillProgress(skillId);
            if (skillProgress == null || !skillProgress.is_learned)
                continue;

            SkillDefinition skillDefinition = GetSkillDefinition(skillId);
            StringName practiceTrack = GetExclusivePracticeTrack(skillDefinition);
            if (practiceTrack == PracticeTrackMeditation)
                _unit_progress.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
            else if (practiceTrack == PracticeTrackCultivation)
                _unit_progress.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Aura));

        }
    }
```

```csharp
// scripts/systems/inventory/PartyItemUseService.cs:106–158
    internal PartyItemUseResult UseItemTyped(
        StringName itemId,
        StringName memberId,
        PartyItemUseOptions options = null
    )
    {
        var normalizedItemId = ProgressionDataUtils.to_string_name(itemId);
        var normalizedMemberId = ProgressionDataUtils.to_string_name(memberId);
        var result = PartyItemUseResult.Create(normalizedItemId, normalizedMemberId);

        if (normalizedItemId == "" || normalizedMemberId == "")
            return result;
        if (_party_state == null || _warehouse_service == null || _skillLearningGateway == null)
            return result.WithReason("service_unavailable");

        if (!TryGetItemDef(normalizedItemId, out var itemDef))
            return result.WithReason("missing_item_def");
        if (!itemDef.IsSkillBook())
            return result.WithReason("item_not_usable");

        var memberState = _party_state.GetMemberState(normalizedMemberId);
        if (memberState == null || memberState.progression == null)
            return result.WithReason("missing_member");
        if (_warehouse_service.CountItem(normalizedItemId) <= 0)
            return result.WithReason("missing_inventory");

        var skillId = itemDef.GrantedSkillId;
        result.WithSkill(skillId);
        if (!TryGetSkillDefinition(skillId, out _))
            return result.WithReason("missing_skill_def");

        options ??= new PartyItemUseOptions();
        var practiceStatus = GetPracticeSkillLearnStatus(normalizedMemberId, skillId);
        bool needsReplacement = practiceStatus.NeedsReplacement;
        bool confirmed = options.ConfirmPracticeReplacement;
        if (needsReplacement && !confirmed)
            return result.WithConfirmationRequired(practiceStatus);

        if (
            !_skillLearningGateway.LearnSkill(
                normalizedMemberId,
                skillId,
                options.ConfirmPracticeReplacement
            )
        )
            return result.WithReason("learn_failed");

        var removeResult = _warehouse_service.RemoveItemTyped(normalizedItemId, 1);
        if (removeResult.RemovedQuantity <= 0)
            return result.WithReason("consume_failed");

        return result.WithSuccess(removeResult.RemovedQuantity);
    }
```

```csharp
// scripts/systems/inventory/PartyItemUseService.cs:178–187
    private PracticeSkillLearnStatus GetPracticeSkillLearnStatus(
        StringName memberId,
        StringName skillId
    )
    {
        if (_skillLearningGateway == null)
            return PracticeSkillLearnStatus.NonPractice();
        return _skillLearningGateway.GetPracticeSkillLearnStatus(memberId, skillId)
            ?? PracticeSkillLearnStatus.NonPractice();
    }
```

```csharp
// scripts/systems/progression/CharacterManagementModule.cs:1552–1557
    public CharacterProgressionDelta GrantSkillMasteryFromSource(
        StringName member_id,
        StringName skill_id,
        int amount,
        StringName source_type
    ) => GrantSkillMasteryFromSource(member_id, skill_id, amount, source_type, "", "", true);
```

```csharp
// scripts/systems/progression/CharacterManagementModule.cs:1559–1574
    public CharacterProgressionDelta GrantSkillMasteryFromSource(
        StringName member_id,
        StringName skill_id,
        int amount,
        StringName source_type,
        string source_label
    ) =>
        GrantSkillMasteryFromSource(
            member_id,
            skill_id,
            amount,
            source_type,
            source_label,
            "",
            true
        );
```

```csharp
// scripts/systems/progression/CharacterManagementModule.cs:1576–1592
    public CharacterProgressionDelta GrantSkillMasteryFromSource(
        StringName member_id,
        StringName skill_id,
        int amount,
        StringName source_type,
        string source_label,
        string reason_text
    ) =>
        GrantSkillMasteryFromSource(
            member_id,
            skill_id,
            amount,
            source_type,
            source_label,
            reason_text,
            true
        );
```

```csharp
// scripts/systems/progression/CharacterManagementModule.cs:1594–1613
    public CharacterProgressionDelta GrantSkillMasteryFromSource(
        StringName member_id,
        StringName skill_id,
        int amount,
        StringName source_type,
        string source_label,
        string reason_text,
        bool emit_achievement_event
    ) =>
        _grant_skill_mastery_internal(
            member_id,
            skill_id,
            amount,
            source_type,
            string.IsNullOrEmpty(source_label)
                ? _build_default_source_label(source_type)
                : source_label,
            reason_text,
            emit_achievement_event
        );
```

### 5.3 世界、据点、UI

```csharp
// scripts/systems/world/WorldTimeSystem.cs
using System;

public sealed class WorldTimeSystem
{
    internal const int StepsPerDay = 15;
    private const int DaysPerMonth = 30;
    internal const int StepsPerYear = StepsPerDay * DaysPerMonth * 12;

    public static int StepToDay(int world_step)
    {
        return world_step < 0 ? -1 : world_step / StepsPerDay;
    }

    public static int StepToMonth(int world_step)
    {
        return world_step < 0 ? -1 : world_step / (StepsPerDay * DaysPerMonth);
    }

    public static int StepToDayStep(int world_step)
    {
        return world_step < 0 ? -1 : world_step % StepsPerDay;
    }

    public static bool IsNightStep(int world_step)
    {
        int dayStep = StepToDayStep(world_step);
        return dayStep == 12 || dayStep == 13 || dayStep == 14 || dayStep == 0 || dayStep == 1;
    }

    public static bool IsDawnStep(int worldStep) => StepToDayStep(worldStep) == 2;

    internal static WorldTimeAdvanceResult AdvanceWorldStep(int oldStep, int deltaSteps)
    {
        if (oldStep < 0)
        {
            return WorldTimeAdvanceResult.Invalid("invalid_world_step");
        }

        int oldDay = StepToDay(oldStep);
        int nextStep = oldStep + Math.Max(deltaSteps, 0);
        int newDay = StepToDay(nextStep);
        return new WorldTimeAdvanceResult(
            oldStep,
            nextStep,
            oldDay,
            newDay,
            nextStep != oldStep,
            newDay != oldDay,
            newDay - oldDay
        );
    }
}

internal sealed class WorldTimeAdvanceResult
{
    public readonly int old_step;
    public readonly int new_step;
    public readonly int old_day;
    public readonly int new_day;
    public readonly bool changed;
    public readonly bool day_changed;
    public readonly int days_elapsed;
    public readonly string error_code;

    public bool IsValid => string.IsNullOrEmpty(error_code);

    public WorldTimeAdvanceResult(
        int oldStep,
        int newStep,
        int oldDay,
        int newDay,
        bool changed,
        bool dayChanged,
        int daysElapsed,
        string errorCode = ""
    )
    {
        old_step = oldStep;
        new_step = newStep;
        old_day = oldDay;
        new_day = newDay;
        this.changed = changed;
        day_changed = dayChanged;
        days_elapsed = daysElapsed;
        error_code = errorCode ?? "";
    }

    public static WorldTimeAdvanceResult Invalid(string errorCode)
    {
        return new WorldTimeAdvanceResult(
            -1,
            -1,
            -1,
            -1,
            false,
            false,
            0,
            errorCode
        );
    }

}
```

```csharp
// scripts/systems/game_runtime/GameRuntimeFacade.Practice.cs
using System.Collections.Generic;
using Godot;

public sealed partial class GameRuntimeFacade
{
    PracticeTrackSnapshot IGameRuntimeSettlementStatePort.GetPracticeSnapshot(
        StringName memberId, PracticeGrowthResource resource) =>
        _character_management?.GetPracticeSnapshot(memberId, resource);

    bool IGameRuntimeSettlementStatePort.TryStartPracticeFocus(
        IReadOnlyDictionary<StringName, PracticeGrowthResource> selections, out string reason)
    {
        reason = "当前无法开始潜修。";
        return _character_management != null && !IsBattleActive()
            && _character_management.TryStartPracticeFocus(selections,
                _world_map_data_context.GetWorldStep(), out reason);
    }

    internal RuntimeCommandResult CommandPracticeFocusTyped(StringName settlementId,
        StringName memberId, PracticeGrowthResource resource)
    {
        if (resource != PracticeGrowthResource.Mp && resource != PracticeGrowthResource.Aura)
            return BuildCommandErrorResult("请选择冥想或斗气潜修。");
        StringName actionId = resource == PracticeGrowthResource.Mp
            ? GameRuntimeSettlementCommandHandler.PracticeMpActionId
            : GameRuntimeSettlementCommandHandler.PracticeAuraActionId;
        return CommandExecuteSettlementActionTyped(new SettlementActionRequest(
            settlementId, actionId, actionId, memberId, 0, SettlementSubmissionSource.Settlement));
    }
}
```

```csharp
// scripts/systems/game_runtime/RuntimeTransaction.cs
using System;
using Godot;

internal sealed class RuntimeStateSource
{
    private readonly Func<PartyState> _partyStateProvider;
    private readonly Func<WorldRuntimeData> _worldDataProvider;
    private readonly Func<Vector2I> _playerCoordProvider;
    private readonly Action<PartyState> _adoptPartyState;

    internal RuntimeStateSource(
        Func<PartyState> partyStateProvider,
        Func<WorldRuntimeData> worldDataProvider,
        Func<Vector2I> playerCoordProvider,
        Action<PartyState> adoptPartyState
    )
    {
        _partyStateProvider = partyStateProvider;
        _worldDataProvider = worldDataProvider;
        _playerCoordProvider = playerCoordProvider;
        _adoptPartyState = adoptPartyState ?? throw new ArgumentNullException(nameof(adoptPartyState));
    }

    internal PartyState GetPartyStateForCommit() => _partyStateProvider?.Invoke();

    internal WorldRuntimeData GetWorldDataForCommit() =>
        _worldDataProvider?.Invoke() ?? WorldRuntimeData.Empty();

    internal Vector2I GetPlayerCoordForCommit() =>
        _playerCoordProvider?.Invoke() ?? Vector2I.Zero;

    internal void AdoptPartyState(PartyState partyState) => _adoptPartyState(partyState);
}

internal sealed class RuntimeCommitResult
{
    internal bool Ok =>
        PartyError == (int)Error.Ok
        && WorldError == (int)Error.Ok
        && PlayerError == (int)Error.Ok
        && CommitError == (int)Error.Ok;

    internal int PartyError { get; init; } = (int)Error.Ok;
    internal int WorldError { get; init; } = (int)Error.Ok;
    internal int PlayerError { get; init; } = (int)Error.Ok;
    internal int CommitError { get; init; } = (int)Error.Ok;
    internal string Message { get; init; } = "";

    internal int FirstError()
    {
        if (PartyError != (int)Error.Ok)
            return PartyError;
        if (WorldError != (int)Error.Ok)
            return WorldError;
        if (PlayerError != (int)Error.Ok)
            return PlayerError;
        return CommitError;
    }
}

internal sealed class RuntimeTransactionRollbackState
{
    private readonly PartyState _partyState;
    private readonly WorldRuntimeData _worldData;
    private readonly Vector2I _playerCoord;
    private readonly GameSession.RuntimeStagingCheckpoint _sessionSnapshot;
    private readonly bool _capturedPartyState;
    private readonly bool _capturedWorldData;

    internal bool CapturedPartyState => _capturedPartyState;
    internal bool CapturedWorldData => _capturedWorldData;

    private RuntimeTransactionRollbackState(
        PartyState partyState,
        WorldRuntimeData worldData,
        Vector2I playerCoord,
        GameSession session,
        bool capturedPartyState,
        bool capturedWorldData
    )
    {
        _partyState = partyState?.DuplicateState();
        _worldData = worldData ?? WorldRuntimeData.Empty();
        _playerCoord = playerCoord;
        _sessionSnapshot = session?.CaptureRuntimeStagingCheckpoint();
        _capturedPartyState = capturedPartyState;
        _capturedWorldData = capturedWorldData;
    }

    // scopes == null captures everything. Passing the transaction skips the
    // whole-world dictionary round-trip for party-only mutations, which is a
    // multi-hundred-ms cost on large maps (see world-move perf history).
    internal static RuntimeTransactionRollbackState Capture(
        GameRuntimeFacade runtime,
        RuntimeTransaction scopes
    )
    {
        if (runtime == null)
            return new RuntimeTransactionRollbackState(
                null,
                WorldRuntimeData.Empty(),
                Vector2I.Zero,
                null,
                capturedPartyState: false,
                capturedWorldData: false
            );
        bool captureParty = scopes == null || scopes.PersistPartyState;
        bool captureWorld = scopes == null || scopes.PersistWorldData;
        WorldRuntimeData worldSnapshot = WorldRuntimeData.Empty();
        if (captureWorld)
        {
            runtime.MaterializeActiveWorldStateToRoot();
            worldSnapshot = runtime.CaptureRootWorldSnapshot();
        }
        return new RuntimeTransactionRollbackState(
            captureParty ? runtime.GetPartyState() : null,
            worldSnapshot,
            runtime.GetPlayerCoord(),
            runtime.ActiveGameSession,
            captureParty,
            captureWorld
        );
    }

    internal void Restore(GameRuntimeFacade runtime, RuntimeTransaction transaction)
    {
        if (runtime == null || transaction == null)
            return;

        bool restoreParty = transaction.PersistPartyState;
        bool restoreWorld = transaction.PersistWorldData;
        if (restoreParty && !_capturedPartyState)
        {
            GameLog.Error(
                "runtime transaction rollback requested party restore but party state was not captured; party scope skipped.",
                "runtime_transaction.rollback_scope_missing",
                "game_runtime"
            );
            restoreParty = false;
        }
        if (restoreWorld && !_capturedWorldData)
        {
            GameLog.Error(
                "runtime transaction rollback requested world restore but world data was not captured; world scope skipped.",
                "runtime_transaction.rollback_scope_missing",
                "game_runtime"
            );
            restoreWorld = false;
        }

        GameSession session = runtime.ActiveGameSession;
        if (session != null)
        {
            if (_sessionSnapshot != null)
                session.RestoreRuntimeStagingCheckpoint(
                    _sessionSnapshot,
                    restoreParty ? _partyState?.DuplicateState() ?? new PartyState() : null
                );
        }

        if (session != null)
            runtime.SetPartyState(session.GetPartyState());
        else if (restoreParty && _partyState != null)
            runtime.SetPartyState(_partyState.DuplicateState());

        bool worldOrCoordRestored = false;
        if (restoreWorld)
        {
            // BindRootWorldData duplicates the captured world, so later mutations
            // and repeated restores cannot modify the rollback snapshot itself.
            runtime.BindRootWorldData(_worldData);
            worldOrCoordRestored = true;
        }

        if (transaction.PersistPlayerCoord)
        {
            runtime.SetPlayerCoord(_playerCoord);
            worldOrCoordRestored = true;
        }

        if (worldOrCoordRestored)
            runtime.RestoreWorldContextAfterRollback();
    }
}

internal sealed class RuntimeTransaction
{
    internal bool PersistPartyState { get; private set; }
    internal bool PersistWorldData { get; private set; }
    internal bool PersistPlayerCoord { get; private set; }

    internal bool HasChanges =>
        PersistPartyState || PersistWorldData || PersistPlayerCoord;

    internal RuntimeTransaction MarkPartyChanged()
    {
        PersistPartyState = true;
        return this;
    }

    internal RuntimeTransaction MarkWorldChanged()
    {
        PersistWorldData = true;
        return this;
    }

    internal RuntimeTransaction MarkPlayerCoordChanged()
    {
        PersistPlayerCoord = true;
        return this;
    }

    internal RuntimeCommitResult Commit(
        GameSession session,
        RuntimeStateSource source,
        StringName reason
    )
    {
        if (!HasChanges)
            return new RuntimeCommitResult();
        if (session == null || source == null)
        {
            int unavailable = (int)Error.Unavailable;
            return new RuntimeCommitResult
            {
                PartyError = unavailable,
                WorldError = unavailable,
                PlayerError = unavailable,
                CommitError = unavailable,
                Message = "runtime transaction requires an active session and state source.",
            };
        }

        // SaveSerializer writes a total snapshot. Even a party-only mutation must stage
        // every canonical owner first, otherwise a delayed world/fog update in the runtime
        // would be overwritten by the session's older total-save payload.
        int partyError;
        using (RuntimeSaveTiming.Measure(RuntimeSaveTiming.Stage.PartyStage))
        {
            partyError = session.SetPartyState(source.GetPartyStateForCommit());
            if (partyError == (int)Error.Ok)
                source.AdoptPartyState(session.GetPartyState());
        }
        if (partyError != (int)Error.Ok)
        {
            return new RuntimeCommitResult
            {
                PartyError = partyError,
                Message = "runtime transaction party staging failed.",
            };
        }
        int worldError;
        using (RuntimeSaveTiming.Measure(RuntimeSaveTiming.Stage.WorldStage))
            worldError = session.SetWorldData(source.GetWorldDataForCommit());
        int playerError;
        using (RuntimeSaveTiming.Measure(RuntimeSaveTiming.Stage.PlayerCoordStage))
            playerError = session.SetPlayerCoord(source.GetPlayerCoordForCommit());

        bool staged =
            partyError == (int)Error.Ok
            && worldError == (int)Error.Ok
            && playerError == (int)Error.Ok;
        int commitError = staged
            ? session.CommitRuntimeState(IsEmpty(reason) ? "runtime_transaction" : reason)
            : (int)Error.Ok;

        return new RuntimeCommitResult
        {
            PartyError = partyError,
            WorldError = worldError,
            PlayerError = playerError,
            CommitError = commitError,
            Message = staged && commitError != (int)Error.Ok
                ? "runtime transaction commit failed."
                : "",
        };
    }

    internal void Rollback(
        GameRuntimeFacade runtime,
        RuntimeTransactionRollbackState rollbackState
    )
    {
        rollbackState?.Restore(runtime, this);
    }

    private static bool IsEmpty(StringName value) =>
        value == null || string.IsNullOrEmpty(value.ToString());
}
```

```csharp
// scripts/systems/game_runtime/GameRuntimeFacade.cs:2487–2515
    private void _AdvanceWorldTimeBySteps(int delta_steps)
    {
        WorldTimeAdvanceResult advanceResult = WorldTimeSystem.AdvanceWorldStep(
            _world_map_data_context.GetWorldStep(),
            delta_steps
        );
        if (advanceResult.IsValid)
        {
            _world_map_data_context.SetWorldStep(advanceResult.new_step);
        }
        bool encounterGrowthChanged = _wild_encounter_growth_system.ApplyStepAdvance(
            _world_map_data_context.GetActiveEncounterAnchors(),
            advanceResult.old_step,
            advanceResult.new_step,
            _battle_encounter_definitions,
            _wild_encounter_roster_definitions,
            _world_map_data_context.GetStartingAreaRules()
        );
        if (encounterGrowthChanged)
            // Growth only changed anchor growth_stage (positions unchanged), so skip
            // the O(all markers) coord-lookup rebuild.
            _world_map_data_context.SyncActiveWorldPayloadFromTypedState(rebuildLookups: false);
        if (advanceResult.changed && _character_management != null)
        {
            _character_management.AdvancePracticeAndNaturalProgression(
                advanceResult.old_step, advanceResult.new_step);
            _party_state = _character_management.GetPartyState();
        }
    }
```

```csharp
// scripts/systems/game_runtime/GameRuntimeSettlementCommandHandler.cs:1714–1721
    internal static bool TryGetPracticeResource(string actionId, out PracticeGrowthResource resource)
    {
        resource = PracticeGrowthResource.Mp;
        if (actionId == PracticeMpActionId) return true;
        if (actionId != PracticeAuraActionId) return false;
        resource = PracticeGrowthResource.Aura;
        return true;
    }
```

```csharp
// scripts/systems/game_runtime/GameRuntimeSettlementCommandHandler.cs:1723–1733
    private static GDictionary BuildPracticeFocusServiceData(string actionId, PracticeGrowthResource resource) =>
        new()
        {
            ["action_id"] = actionId,
            ["facility_id"] = "practice",
            ["facility_name"] = "安全据点潜修",
            ["npc_name"] = resource == PracticeGrowthResource.Mp ? "冥想潜修" : "斗气潜修",
            ["service_type"] = "training",
            ["interaction_script_id"] = PracticeFocusInteractionId,
            ["summary_text"] = "选择一名成员的一条修炼轨道，潜修 3 步；两轨共享 15 步间隔。额外投入与回复按开始时的状态结算，不收取金币。",
        };
```

```csharp
// scripts/systems/game_runtime/GameRuntimeSettlementCommandHandler.cs:1735–1751
    internal SettlementServiceEntryData BuildPracticeFocusServiceEntry(GDictionary settlement,
        PracticeGrowthResource resource)
    {
        string actionId = resource == PracticeGrowthResource.Mp ? PracticeMpActionId : PracticeAuraActionId;
        var availability = new List<KeyValuePair<StringName, SettlementMemberAvailabilityData>>();
        foreach (SettlementMemberOptionData option in _windowDataBuilder.BuildMemberOptionData())
        {
            string memberReason = GetPracticeFocusDisabledReason(settlement, option.MemberId, resource);
            availability.Add(new(option.MemberId, new(memberReason.Length == 0, memberReason)));
        }
        string reason = GetPracticeFocusDisabledReason(settlement, "", resource);
        return new SettlementServiceEntryData(actionId, "practice", "安全据点潜修", "",
            resource == PracticeGrowthResource.Mp ? "冥想潜修" : "斗气潜修", "training",
            PracticeFocusInteractionId, "3 世界步 · 无金币费用", reason.Length == 0 ? "可潜修" : reason,
            "选择成员后开始潜修。潜修追加一天训练投入、一天回复及 120 原始熟练度；不赠送容量或回满，两轨共享 15 步间隔。",
            reason.Length == 0, reason, SettlementPanelKind.None, availability);
    }
```

```csharp
// scripts/systems/game_runtime/GameRuntimeSettlementCommandHandler.cs:1753–1786
    private string GetPracticeFocusDisabledReason(GDictionary settlement, StringName memberId,
        PracticeGrowthResource resource)
    {
        if (IsBattleActive()) return "战斗中不能潜修。";
        if (GetActiveModalKind() != RuntimeModalKind.Settlement)
            return "请先打开当前据点服务。";
        if (GetActiveSettlementId() != ReadString(settlement, "settlement_id"))
            return "只能在当前打开的据点潜修。";
        if (!IsSettlementVisibleToPlayer(settlement)) return "当前据点不在视野中。";
        PartyState party = GetPartyState();
        if (party == null) return "当前不存在队伍数据。";
        if (party.GetNextPendingCharacterReward() != null || party.HasPendingBattleLoot)
            return "请先关闭据点窗口，完成待领取的奖励或战利品。";
        Vector2I origin = ReadVector2I(settlement, "origin");
        Vector2I size = ReadVector2I(settlement, "footprint_size", Vector2I.One);
        SettlementEntryRuntimeSnapshot entry = Port.CaptureSettlementEntrySnapshot();
        Vector2I coord = entry.IsActive ? entry.TargetCoord : Port.GetPlayerCoord();
        if (coord.X < origin.X || coord.Y < origin.Y
            || (long)coord.X >= (long)origin.X + Math.Max(size.X, 1)
            || (long)coord.Y >= (long)origin.Y + Math.Max(size.Y, 1))
            return "请先到达这个安全据点，再开始潜修。";
        if (GetWorldStep() > int.MaxValue - WorldTimeSystem.StepsPerDay)
            return "世界时间已无法记录本次潜修及其间隔。";
        if (SettlementActionRequest.IsEmpty(memberId)) return "";
        PartyMemberState member = party.GetMemberState(memberId);
        if (member == null || member.IsDead()) return "请选择一名存活的队伍成员。";
        if (!party.active_member_ids.Contains(memberId) && !party.reserve_member_ids.Contains(memberId))
            return "该成员不在当前队伍中。";
        PracticeTrackSnapshot snapshot = Port.GetPracticeSnapshot(memberId, resource);
        if (snapshot == null) return resource == PracticeGrowthResource.Mp ? "尚未学习冥想功法。" : "尚未学习斗气功法。";
        if (GetWorldStep() < snapshot.NextFocusStep)
            return $"两轨共享潜修间隔，尚需 {snapshot.NextFocusStep - GetWorldStep()} 世界步。";
        return "";
    }
```

```csharp
// scripts/systems/game_runtime/GameRuntimeSettlementCommandHandler.cs:1788–1809
    private SettlementServiceResult ExecutePracticeFocusTyped(GDictionary settlement,
        string actionId, GDictionary payload)
    {
        if (!TryGetPracticeResource(actionId, out PracticeGrowthResource resource))
            return BuildSettlementServiceResultTyped(false, "请选择一条有效的修炼轨道。");
        StringName memberId = ReadString(payload, "member_id");
        if (SettlementActionRequest.IsEmpty(memberId))
            return BuildSettlementServiceResultTyped(false, "请选择一名潜修成员。");
        string reason = GetPracticeFocusDisabledReason(settlement, memberId, resource);
        if (reason.Length != 0) return BuildSettlementServiceResultTyped(false, reason);
        if (!Port.TryStartPracticeFocus(new Dictionary<StringName, PracticeGrowthResource>
            { [memberId] = resource }, out reason))
            return BuildSettlementServiceResultTyped(false, reason);
        AdvanceWorldTimeBySteps(3);
        return new SettlementServiceResult
        {
            Success = true,
            Message = $"{GetMemberDisplayName(memberId)}完成了 3 世界步的{(resource == PracticeGrowthResource.Mp ? "冥想" : "斗气")}潜修。额外训练、回复及熟练度已结算；未收取金币。",
            PersistPartyState = true,
            PersistWorldData = true,
        };
    }
```

```csharp
// scripts/systems/game_runtime/GameRuntimeSettlementCommandHandler.cs:1852–1912
    private SettlementServiceResult ExecuteRestFullTyped(
        GDictionary settlement,
        string action_id,
        GDictionary payload
    )
    {
        PartyState partyState = GetPartyState();
        if (partyState == null)
        {
            return BuildSettlementServiceResultTyped(false, "当前不存在队伍数据。");
        }
        if (GetWorldStep() > int.MaxValue - 5)
            return BuildSettlementServiceResultTyped(false, "世界时间已无法推进本次旅店整备。");
        if (!partyState.SpendGold(REST_FULL_COST))
        {
            return BuildSettlementServiceResultTyped(false, "金币不足，无法在旅店整备。");
        }
        AdvanceWorldTimeBySteps(5);
        foreach (StringName restingId in partyState.active_member_ids)
        {
            PartyMemberState resting = partyState.GetMemberState(restingId);
            if (resting != null && !resting.IsDead() && resting.progression != null)
                resting.progression.PersistentHpMaxPenalty = 0;
        }
        GDictionary memberEffects = RestorePartyResources(1.0f, true);
        var summaryLines = new List<string>();
        foreach (object memberIdValue in memberEffects.Keys)
        {
            string memberId = memberIdValue.ToString();
            GDictionary effect = ReadDictionary(memberEffects, memberId);
            summaryLines.Add($"{GetMemberDisplayName(new StringName(memberId))} HP+{ReadInt(effect, "hp_restored")} MP+{ReadInt(effect, "mp_restored")} 斗气+{ReadInt(effect, "aura_restored")}");
        }
        return BuildSettlementServiceResultTyped(
            true,
            $"{ReadString(settlement, "display_name", "据点")} 的旅店让全队完成整备，经过 5 世界步，花费 {REST_FULL_COST} 金。{(summaryLines.Count != 0 ? string.Join("；", summaryLines) : "状态恢复如初。")}",
            ExtractPendingCharacterRewards(
                action_id,
                payload,
                ReadString(payload, "facility_name"),
                ReadString(payload, "npc_name"),
                ReadString(payload, "service_type", "整备")
            ),
            true,
            true,
            false,
            -REST_FULL_COST,
            new GDictionary(),
            _extract_quest_progress_events(
                payload,
                action_id,
                ReadString(settlement, "settlement_id")
            ),
            new GDictionary
            {
                ["hp_restored"] = _build_member_effect_value_map(memberEffects, "hp_restored"),
                ["mp_restored"] = _build_member_effect_value_map(memberEffects, "mp_restored"),
                ["aura_restored"] = _build_member_effect_value_map(memberEffects, "aura_restored"),
                ["world_step_advanced"] = 5,
            }
        );
    }
```

```csharp
// scripts/systems/game_runtime/GameRuntimeSettlementCommandHandler.cs:2239–2255
    private RuntimeTransaction BuildSettlementActionRollbackScope(
        string interactionScriptId
    )
    {
        RuntimeTransaction scope = new RuntimeTransaction().MarkPartyChanged();
        if (
            interactionScriptId == "service_rest_full"
            || interactionScriptId == PracticeFocusInteractionId
            || interactionScriptId == "service_village_rumor"
            || interactionScriptId == "service_intel_network"
            || _forge_service?.IsSupportedInteraction(interactionScriptId) == true
        )
        {
            scope.MarkWorldChanged();
        }
        return scope;
    }
```

```csharp
// scripts/ui/PartyManagementWindow.Details.cs:9–32
    private string BuildPracticeDetailsText(StringName memberId)
    {
        PartyManagementMemberView view = GetMemberView(memberId);
        var lines = new List<string> { "修炼：" };
        void Append(string label, PracticeTrackSnapshot practice)
        {
            if (practice == null)
            {
                lines.Add($"{label}：尚未学习功法。");
                return;
            }
            lines.Add($"{label}：{practice.DisplayName} · {practice.Level} 级");
            lines.Add($"  已练成容量 {practice.Capacity}；增长骤降容量 {practice.Threshold}");
            lines.Add($"  当前资源 {practice.Current} / {practice.EffectiveMaximum}；日回复能力 {practice.DailyRecovery:0.###############}");
            lines.Add($"  每日训练投入 {practice.DailyWork:0.###############}；起始增长效率 {PracticeGrowthRules.Efficiency(practice.Capacity, practice.Threshold):0.####%}");
            lines.Add(practice.MasteryRequired > 0
                ? $"  熟练度 {practice.Mastery:0.##} / {practice.MasteryRequired:0.##}"
                : "  功法已满级，仍可继续扩充容量。");
            lines.Add($"  共享潜修下次可用世界步：{practice.NextFocusStep}；安全据点可选择一轨潜修 3 步。");
        }
        Append("冥想", view?.MpPractice);
        Append("斗气", view?.AuraPractice);
        return string.Join("\n", lines);
    }
```

### 5.4 战斗局部态、支付、时序与写回

```csharp
// scripts/systems/battle/core/CombatResourceKind.cs
#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif

public enum CombatResourceKind
{
    None = 0,
    Ap,
    Aura,
    Mp,
    Stamina,
}

internal static class CombatResourceKindUtils
{
    internal static CombatResourceKind FromStringName(
        StringName value,
        CombatResourceKind fallback = CombatResourceKind.None
    )
    {
        if (value == "ap")
            return CombatResourceKind.Ap;
        if (value == "aura")
            return CombatResourceKind.Aura;
        if (value == "mp")
            return CombatResourceKind.Mp;
        if (value == "stamina")
            return CombatResourceKind.Stamina;
        return fallback;
    }

    internal static StringName ToStringName(CombatResourceKind value)
    {
        return value switch
        {
            CombatResourceKind.Ap => new StringName("ap"),
            CombatResourceKind.Aura => new StringName("aura"),
            CombatResourceKind.Mp => new StringName("mp"),
            CombatResourceKind.Stamina => new StringName("stamina"),
            _ => new StringName(""),
        };
    }

    internal static string ToLabel(CombatResourceKind value)
    {
        return value switch
        {
            CombatResourceKind.Ap => "AP",
            CombatResourceKind.Aura => "斗气",
            CombatResourceKind.Mp => "法力",
            CombatResourceKind.Stamina => "体力",
            _ => "",
        };
    }

    internal static string ToAbbr(CombatResourceKind value)
    {
        return value switch
        {
            CombatResourceKind.Ap => "AP",
            CombatResourceKind.Aura => "AU",
            CombatResourceKind.Mp => "MP",
            CombatResourceKind.Stamina => "ST",
            _ => "",
        };
    }

    internal static string ToEffectiveCostField(CombatResourceKind value)
    {
        return value switch
        {
            CombatResourceKind.Ap => "ap_cost",
            CombatResourceKind.Aura => "aura_cost",
            CombatResourceKind.Mp => "mp_cost",
            CombatResourceKind.Stamina => "stamina_cost",
            _ => "",
        };
    }

    internal static string ToCurrentUnitField(CombatResourceKind value)
    {
        return value switch
        {
            CombatResourceKind.Ap => "current_ap",
            CombatResourceKind.Aura => "current_aura",
            CombatResourceKind.Mp => "current_mp",
            CombatResourceKind.Stamina => "current_stamina",
            _ => "",
        };
    }
}
```

```csharp
// scripts/systems/battle/core/BattleUnitCombatResourceUnlockState.cs
using System.Collections.Generic;
using Godot;

internal readonly record struct BattleUnitCombatResourceUnlockSnapshot(
    bool OwnerPresent,
    StringNameList ResourceIds
)
{
    internal static BattleUnitCombatResourceUnlockSnapshot Present(
        StringNameList resourceIds
    ) =>
        new(true, resourceIds);

    internal static BattleUnitCombatResourceUnlockSnapshot MissingOwner =>
        new(false, null);
}

internal readonly struct BattleCombatResourceUnlockReadView
{
    private static readonly StringNameList Empty = new();
    private readonly StringNameList _values;

    internal BattleCombatResourceUnlockReadView(StringNameList values)
    {
        _values = values;
    }

    private StringNameList Values => _values ?? Empty;

    internal bool IsPresent => _values != null;

    internal int Count => Values.Count;

    internal StringName this[int index] => Values[index];

    internal bool Contains(StringName resourceId) =>
        Values.Contains(resourceId);

    public List<StringName>.Enumerator GetEnumerator() =>
        Values.GetEnumerator();
}

internal readonly record struct BattleUnitCombatResourceUnlockReadView(
    bool OwnerPresent,
    BattleCombatResourceUnlockReadView ResourceIds
)
{
    internal static BattleUnitCombatResourceUnlockReadView MissingOwner =>
        new(false, new BattleCombatResourceUnlockReadView(null));
}

internal sealed class BattleUnitCombatResourceUnlockState
{
    private StringNameList _resourceIds =
        new(CombatResourceIds.DefaultUnlocked);

    internal BattleUnitCombatResourceUnlockReadView GetReadView() =>
        new(
            true,
            new BattleCombatResourceUnlockReadView(_resourceIds)
        );

    internal bool Contains(StringName resourceId) =>
        _resourceIds?.Contains(resourceId) == true;

    internal bool Unlock(StringName resourceId)
    {
        if (!IsValid(resourceId))
            return false;

        _resourceIds ??= new StringNameList();
        if (_resourceIds.Contains(resourceId))
            return false;

        _resourceIds.Add(resourceId);
        return true;
    }

    internal void ReplaceNormalized(IEnumerable<StringName> resourceIds)
    {
        var normalized = new StringNameList();
        if (resourceIds != null)
        {
            foreach (StringName resourceId in resourceIds)
                AddNormalized(normalized, resourceId);
        }

        AppendDefaults(normalized);
        _resourceIds = normalized;
    }

    internal void SyncDefaults()
    {
        _resourceIds ??= new StringNameList();
        AppendDefaults(_resourceIds);
    }

    internal BattleUnitCombatResourceUnlockSnapshot CaptureRaw() =>
        BattleUnitCombatResourceUnlockSnapshot.Present(
            _resourceIds?.Duplicate()
        );

    internal void RestoreRaw(
        BattleUnitCombatResourceUnlockSnapshot snapshot
    )
    {
        _resourceIds = snapshot.ResourceIds?.Duplicate();
    }

    internal BattleUnitCombatResourceUnlockState DuplicateState() =>
        FromRaw(CaptureRaw());

    internal static BattleUnitCombatResourceUnlockState FromRaw(
        BattleUnitCombatResourceUnlockSnapshot snapshot
    )
    {
        var result = new BattleUnitCombatResourceUnlockState();
        result.RestoreRaw(snapshot);
        return result;
    }

    private static void AppendDefaults(StringNameList destination)
    {
        foreach (StringName resourceId in CombatResourceIds.DefaultUnlocked)
            AddNormalized(destination, resourceId);
    }

    private static bool AddNormalized(
        StringNameList destination,
        StringName resourceId
    )
    {
        if (!IsValid(resourceId) || destination.Contains(resourceId))
            return false;

        destination.Add(resourceId);
        return true;
    }

    private static bool IsValid(StringName resourceId) =>
        !IsEmpty(resourceId)
        && CombatResourceIds.ToResourceKind(resourceId)
            != CombatResourceIdKind.Unknown;

    private static bool IsEmpty(StringName value) =>
        value == null || string.IsNullOrEmpty(value.ToString());
}
```

```csharp
// scripts/player/progression/CombatSkillResourceCosts.cs
public readonly record struct CombatSkillResourceCosts(
    int ApCost,
    int MpCost,
    int StaminaCost,
    int AuraCost,
    int CooldownTu
)
{
    public static readonly CombatSkillResourceCosts Zero = new(0, 0, 0, 0, 0);
}
```

```csharp
// scripts/systems/battle/core/SkillCostTransaction.cs
using Godot;
using System.Collections.Generic;
using System.Linq;

internal sealed class SkillCostTransaction
{
    internal List<BattleHuntRootPlan> HuntPlans { get; set; } = new();
    internal Dictionary<StringName, int> HuntAcceptedCharacterLevels { get; set; } = new();
    internal StringName SkillId { get; set; } = "";
    internal int SkillLevel { get; set; } = 1;
    internal int ApCost { get; set; }
    internal BattleEquipmentSpellCast EquipmentSpellCast { get; set; }
    internal BattleTemporarySkillCastOrigin TemporarySkillOrigin { get; set; }
    internal BattleEquipmentRangedCommandState EquipmentRangedCommandState { get; set; }
    internal long EquipmentMeleeCommandId { get; set; }
    internal BattleAmbushCommandPlan AmbushPlan { get; set; }
    internal BattleMovementAttackCommandPlan MovementAttackPlan { get; set; }
    internal int MpCost { get; set; }
    internal int StaminaCost { get; set; }
    internal int AuraCost { get; set; }
    internal int CooldownTurns { get; set; }
    internal int PrecastDamage { get; set; }

    internal bool HasResourceCost => MpCost > 0 || StaminaCost > 0 || AuraCost > 0;

    internal SkillCostTransaction Clone()
    {
        return new SkillCostTransaction
        {
            HuntPlans = HuntPlans.Select(p => p.Clone()).ToList(),
            HuntAcceptedCharacterLevels = new(HuntAcceptedCharacterLevels),
            EquipmentSpellCast = EquipmentSpellCast?.Clone(),
            TemporarySkillOrigin = TemporarySkillOrigin,
            EquipmentRangedCommandState = EquipmentRangedCommandState?.Clone(),
            EquipmentMeleeCommandId = EquipmentMeleeCommandId,
            AmbushPlan = AmbushPlan?.Clone(),
            MovementAttackPlan = MovementAttackPlan?.Clone(),
            SkillId = SkillId,
            SkillLevel = SkillLevel,
            ApCost = ApCost,
            MpCost = MpCost,
            StaminaCost = StaminaCost,
            AuraCost = AuraCost,
            CooldownTurns = CooldownTurns,
            PrecastDamage = PrecastDamage,
        };
    }

    internal static SkillCostTransaction CooldownOnly(
        StringName skillId,
        int skillLevel,
        int cooldownTurns
    )
    {
        return new SkillCostTransaction
        {
            SkillId = skillId,
            SkillLevel = skillLevel,
            CooldownTurns = Mathf.Max(0, cooldownTurns),
        };
    }
}
```

```csharp
// scripts/systems/battle/core/BattleEquipmentResourceState.cs
using System;
using System.Collections.Generic;
using Godot;

/// <summary>Battle-only state for one wearer, equipment set and resource pool.</summary>
internal sealed class BattleEquipmentResourceState
{
    internal int Amount { get; set; }
    internal bool Initialized { get; set; }
    internal int NextGainTu { get; set; }
    internal int FormEndsAtTu { get; set; }
    internal int CoolingEndsAtTu { get; set; }
    internal Dictionary<StringName, int> ActionCooldowns { get; } = new();

    internal bool IsFormActive(int nowTu) => FormEndsAtTu > nowTu;
    internal bool IsCooling(int nowTu) => CoolingEndsAtTu > nowTu;
    internal int NextActionTu(StringName actionId) => ActionCooldowns.TryGetValue(actionId, out int value) ? value : 0;

    internal void Initialize(int initialAmount, int capacity, bool eligible)
    {
        if (Initialized) return;
        Initialized = true;
        Amount = eligible ? Math.Clamp(initialAmount, 0, capacity) : 0;
    }

    internal int Gain(int amount, int capacity)
    {
        int gained = Math.Min(Math.Max(amount, 0), Math.Max(capacity - Amount, 0));
        Amount += gained;
        return gained;
    }

    internal bool TryGainFromDamage(int nowTu, int cooldownTu, int capacity, int gainAmount)
    {
        if (IsCooling(nowTu) || nowTu < NextGainTu || Gain(gainAmount, capacity) == 0) return false;
        NextGainTu = checked(nowTu + cooldownTu);
        return true;
    }

    internal bool CanSpend(int amount) => amount >= 0 && Amount >= amount;
    internal void Spend(int amount)
    {
        if (!CanSpend(amount)) throw new InvalidOperationException("Insufficient battle resource.");
        Amount -= amount;
    }

    internal void SetActionCooldown(StringName skillId, int nowTu, int durationTu) =>
        ActionCooldowns[skillId] = checked(nowTu + durationTu);

    internal bool TryStartForm(int nowTu, int durationTu)
    {
        if (IsFormActive(nowTu) || durationTu <= 0) return false;
        FormEndsAtTu = checked(nowTu + durationTu);
        return true;
    }

    internal bool EndForm(int nowTu, int coolingDurationTu)
    {
        if (FormEndsAtTu == 0) return false;
        FormEndsAtTu = 0;
        CoolingEndsAtTu = checked(nowTu + coolingDurationTu);
        return true;
    }

    internal void ClearAmount() => Amount = 0;

    // Resolve natural expiry at its own deadline even when the timeline jumps past it.
    internal void Advance(int nowTu, bool qualified, bool alive, bool formQualified, EquipmentBattleResourceProfileDefinition profile)
    {
        if (!qualified || !alive) ClearAmount();
        if (FormEndsAtTu == 0) return;
        if (FormEndsAtTu <= nowTu)
            EndForm(FormEndsAtTu, profile.CoolingDurationTu);
        else if (!qualified || !alive || !formQualified)
            EndForm(nowTu, profile.CoolingDurationTu);
    }

    internal BattleEquipmentResourceState Clone()
    {
        var copy = new BattleEquipmentResourceState
        {
            Amount = Amount,
            Initialized = Initialized,
            NextGainTu = NextGainTu,
            FormEndsAtTu = FormEndsAtTu,
            CoolingEndsAtTu = CoolingEndsAtTu,
        };
        foreach (var pair in ActionCooldowns) copy.ActionCooldowns.Add(pair.Key, pair.Value);
        return copy;
    }
}
```

```csharp
// scripts/systems/battle/runtime/setup/BattleUnitFactory.cs:763–837
    private BattleUnitState _build_runtime_ally_unit(
        StringName mid,
        PartyMemberState ms,
        int idx,
        Godot.Collections.Dictionary ctx
    )
    {
        AllyUnitDefaults defaults = new(ctx);
        var us = new BattleUnitState();
        us.unit_id = (string)mid != "" ? mid : $"ally_{idx + 1}";
        us.source_member_id = mid;
        us.CharacterLevel = ms?.progression?.character_level ?? 0;
        us.display_name =
            ms != null && !string.IsNullOrEmpty(ms.display_name)
                ? ms.display_name
                : $"队员{idx + 1}";
        us.faction_id = "player";
        us.ControlModeKind = ms != null ? ms.ControlModeKind : BattleUnitControlMode.Manual;
        _apply_member_identity_projection(us, ms);
        us.SetEquipmentView(_get_member_equipment_state(ms));
        var snap = _build_member_attribute_snapshot(ms, ctx, us.GetEquipmentView());
        us.attribute_snapshot = snap;
        ApplyRitualCharacterFacts(us, ms?.progression);
        _apply_member_effective_trait_projection(us, mid, us.GetEquipmentView());
        _apply_player_equipment_ability_projection(us);
        _apply_member_weapon_projection(us, mid, us.GetEquipmentView());
        int hpMax = Mathf.Max(snap.GetValue(AttributeService.HP_MAX), 1),
            mpMax = Mathf.Max(snap.GetValue(AttributeService.MP_MAX), 0);
        int stamMax = Mathf.Max(snap.GetValue(AttributeService.STAMINA_MAX), 0),
            auraMax = Mathf.Max(snap.GetValue(AttributeService.AURA_MAX), 0);
        int ap = Mathf.Max(snap.GetValue(AttributeService.ACTION_POINTS), 1);
        us.SetCombatResources(
            Mathf.Clamp(ms != null ? ms.current_hp : hpMax, 0, hpMax),
            Mathf.Clamp(ms != null ? ms.current_mp : mpMax, 0, mpMax),
            stamMax,
            Mathf.Clamp(
                ms != null ? ms.current_aura : auraMax,
                0,
                auraMax
            ),
            ap,
            us.GetMovePointCapacity()
        );
        us.SetActionThresholdTyped(
            _resolve_action_threshold_from_snapshot(snap, defaults.ActionThreshold)
        );
        UnitProgress prog = ms?.progression;
        us.SetKnownActiveSkillIds(_collect_known_active_skill_ids(prog));
        us.SetKnownSkillLevelsTyped(_collect_known_skill_level_map(prog));
        us.SetKnownSkillLockHitBonusesTyped(_collect_known_skill_lock_hit_bonus_map(prog));
        _sync_unlocked_resources_from_progression(us, prog);
        _sync_passive_battle_statuses(us, prog, ms);
        _sync_trait_passive_projection(us);
        _filter_skills_by_equipment_requirements(us);
        using Godot.Collections.Array allyMovementTags = ReadArray(ctx, "ally_movement_tags");
        us.ReplaceMovementTagsTyped(
            _extract_movement_tags(allyMovementTags)
        );
        using Godot.Collections.Array defaultActiveSkillIds = ReadArray(
            ctx,
            "default_active_skill_ids"
        );
        if (
            us.GetKnownActiveSkillsViewTyped().Count == 0
            && defaultActiveSkillIds.Count > 0
        )
            foreach (var sv in defaultActiveSkillIds)
            {
                var ns = ProgressionDataUtils.to_string_name(sv);
                us.AddKnownActiveSkill(ns);
                us.SetKnownSkillLevelTyped(ns, 1);
            }
        _ensure_basic_attack_skill(us);
        return us;
    }
```

```csharp
// scripts/systems/battle/runtime/setup/BattleUnitFactory.cs:1069–1100
    private AttributeSnapshot ApplyContingencyReservationOverlay(
        PartyMemberState memberState,
        AttributeSnapshot snapshot
    )
    {
        if (memberState == null || snapshot == null)
            return snapshot;
        BattleContingencySystem contingencySystem = _runtime?.GetContingencySystemTyped();
        if (contingencySystem == null)
            return snapshot;
        int persistentReserved = memberState.GetTotalReservedMpMax();
        int effectiveReserved = contingencySystem.GetEffectiveReservedMpMaxForMember(
            memberState.member_id,
            persistentReserved
        );
        if (effectiveReserved == persistentReserved)
            return snapshot;

        AttributeSnapshot copy = new();
        foreach (KeyValuePair<StringName, int> entry in snapshot.GetAllValuesTyped())
            copy.SetValue(entry.Key, entry.Value);
        int unreservedMpMax = snapshot.HasValue(AttributeService.MP_MAX_UNRESERVED)
            ? snapshot.GetValue(AttributeService.MP_MAX_UNRESERVED)
            : snapshot.GetValue(AttributeService.MP_MAX) + Mathf.Max(persistentReserved, 0);
        copy.SetValue(AttributeService.MP_MAX_UNRESERVED, Mathf.Max(unreservedMpMax, 0));
        copy.SetValue(AttributeService.RESERVED_MP_MAX, Mathf.Max(effectiveReserved, 0));
        copy.SetValue(
            AttributeService.MP_MAX,
            Mathf.Max(Mathf.Max(unreservedMpMax, 0) - Mathf.Max(effectiveReserved, 0), 0)
        );
        return copy;
    }
```

```csharp
// scripts/systems/battle/runtime/setup/BattleUnitFactory.cs:1316–1332
    private void _sync_unlocked_resources_from_progression(BattleUnitState us, UnitProgress prog)
    {
        if (us == null)
            return;
        if (prog == null)
        {
            us.SetUnlockedCombatResourceIds(
                BattleUnitState.CreateDefaultUnlockedCombatResourceProjection()
            );
            return;
        }
        prog.SyncDefaultCombatResourceUnlocks();
        var rids = new StringNameList();
        foreach (var rv in prog.UnlockedCombatResourceIdsTyped)
            rids.Add(rv);
        us.SetUnlockedCombatResourceIds(rids);
    }
```

```csharp
// scripts/systems/world/EncounterRosterBuilder.cs:726–897
    private List<BattleUnitState> BuildUnitsFromTemplate(
        EncounterAnchorData encounterAnchor,
        EnemyTemplateDefinition template,
        EncounterBuildContextData buildContext,
        int startIndex,
        int unitCount,
        string displayNameOverride,
        StringName encounterActorId,
        bool useNumericSuffix
    )
    {
        var enemyUnits = new List<BattleUnitState>();
        int resolvedUnitCount = Mathf.Max(unitCount, 1);
        string baseDisplayName = displayNameOverride ?? "";
        if (string.IsNullOrEmpty(baseDisplayName))
        {
            baseDisplayName = template != null ? template.DisplayName : "";
        }
        if (string.IsNullOrEmpty(baseDisplayName))
        {
            baseDisplayName = encounterAnchor != null ? encounterAnchor.display_name : "敌人";
        }
        EnemyAiBrainDefinition brain =
            template != null
            && buildContext.EnemyAiBrains.TryGetValue(
                template.BrainId,
                out EnemyAiBrainDefinition resolvedBrain
            )
                ? resolvedBrain
                : null;
        for (int localIndex = 0; localIndex < resolvedUnitCount; localIndex++)
        {
            int globalIndex = startIndex + localIndex;
            var unitState = new BattleUnitState
            {
                unit_id = BuildEnemyUnitId(encounterAnchor, globalIndex),
                CharacterLevel = template?.CreatureLevel ?? 0,
                ChallengeRating = template?.ChallengeRating,
                MindReadFacts = template?.MindReadFacts,
                enemy_template_id = template != null ? template.TemplateId : new StringName(""),
                encounter_actor_id = encounterActorId,
                display_name = ResolveEnemyUnitDisplayName(
                    baseDisplayName,
                    localIndex,
                    resolvedUnitCount,
                    useNumericSuffix
                ),
                battle_sprite_asset_id = template?.BattleSpriteAssetId ?? "",
                faction_id =
                    encounterAnchor != null && encounterAnchor.faction_id != ""
                        ? encounterAnchor.faction_id
                        : new StringName("hostile"),
                control_mode = "ai",
                ai_brain_id = template != null ? template.BrainId : new StringName(""),
                ai_state_id =
                    template != null
                        ? template.GetInitialStateId(brain)
                        : new StringName("engage"),
                ai_blackboard = new BattleAiBlackboard(),
            };
            unitState.SetBodySizeProjection(Mathf.Max(template != null ? template.BodySize : 1, 1));
            unitState.SetBaseCognitionKindTyped(
                template?.CognitionKind
                ?? BattleCognitionKind.Sapient
            );
            unitState.SetEquipmentView(
                EnemyBattleEquipmentProjectionService.BuildEquipmentState(
                    template,
                    unitState.unit_id,
                    buildContext.ItemDefs
                )
            );
            unitState.ReplaceCreatureTypeTagsTyped(
                BattleEquipmentAbilityProjectionService.ProjectCreatureTypeTags(
                    template
                )
            );
            BattleEquipmentAbilityProjectionResult
                equipmentAbilityProjection =
                    BattleEquipmentAbilityProjectionService
                        .ProjectEnemyBattleOnly(
                            unitState,
                            template,
                            buildContext
                                .EquipmentAbilityBindings,
                            buildContext.TraitDefs,
                            buildContext.ItemDefs
                        );
            unitState.ReplaceEquipmentAbilityProjectionTyped(
                equipmentAbilityProjection.Sources,
                equipmentAbilityProjection
                    .TemporalProgressModifiers,
                equipmentAbilityProjection
                    .CognitionCeilingModifiers
            );
            ApplyEnemyWeaponProjection(
                unitState,
                template,
                buildContext.ItemDefs,
                buildContext.EquipmentAbilityBindings
            );
            unitState.attribute_snapshot = BuildEnemySnapshotFromTemplate(
                template,
                buildContext.ItemDefs,
                unitState.GetEquipmentView()
            );
            var snapshot = unitState.attribute_snapshot as AttributeSnapshot;
            // 行动阈值单一真源：与角色一样由 agility 派生，模板不再配置 action_threshold。
            unitState.SetActionThresholdTyped(
                snapshot != null
                    && snapshot.HasValue(AttributeService.ACTION_THRESHOLD)
                    && snapshot.GetValue(AttributeService.ACTION_THRESHOLD) > 0
                    ? snapshot.GetValue(AttributeService.ACTION_THRESHOLD)
                    : BattleUnitState.DefaultActionThreshold
            );
            unitState.SetCombatResources(
                snapshot != null ? snapshot.GetValue(AttributeService.ToStringName(AttributeIdKind.HpMax)) : 0,
                snapshot != null ? snapshot.GetValue(AttributeService.ToStringName(AttributeIdKind.MpMax)) : 0,
                snapshot != null ? snapshot.GetValue(AttributeService.ToStringName(AttributeIdKind.StaminaMax)) : 0,
                unitState.GetCurrentAura(),
                snapshot != null ? snapshot.GetValue(AttributeService.ToStringName(AttributeIdKind.ActionPoints)) : 0,
                BattleUnitState.DefaultMovePointsPerTurn
            );
            unitState.ReplaceSaveTagsTyped(
                template?.SaveAdvantageTags,
                template?.SaveDisadvantageTags,
                template?.SaveImmunityTags
            );
            if (template != null)
            {
                unitState.ReplaceDamageResistancesTyped(
                    template.DamageResistances
                );
            }
            unitState.SetKnownActiveSkillIds(
                template?.SkillIds ?? Array.Empty<StringName>()
            );
            if (unitState.GetKnownActiveSkillsViewTyped().Count == 0)
            {
                unitState.SetKnownActiveSkillIds(
                    BattleEnemyDefaultSkillRules.PickDefaultSkillIds(
                        _basicAttackSkillId,
                        buildContext.SkillDefinitions
                    )
                );
            }
            EnsureBasicAttackSkill(unitState, buildContext.SkillDefinitions);
            EnemySkillLevelGenerationService.ApplyGeneratedLevels(
                unitState,
                template,
                buildContext.SkillDefinitions,
                buildContext.GenerationSeed,
                globalIndex,
                _basicAttackSkillId
            );
            SyncEnemyUnlockedResources(unitState, buildContext.SkillDefinitions);
            if (template?.Regeneration is EnemyRegenerationDefinition regeneration)
                BattlePeriodicHealingRules.Apply(unitState, "innate_regeneration", unitState.unit_id,
                    BattleHealingOriginKind.RegenerationTick, regeneration.Amount, 0, -1, regeneration.TickIntervalTu);
            if (template?.NonSilverPhysicalResistance is DamageMitigationTierKind.Half or DamageMitigationTierKind.Immune)
                unitState.SetStatusEffect(new BattleStatusEffectState
                {
                    status_id = "non_silver_physical_resistance", source_unit_id = unitState.unit_id,
                    stacks = 1, duration = -1, damage_category = "physical",
                    mitigation_tier = template.NonSilverPhysicalResistance == DamageMitigationTierKind.Half ? "half" : "immune",
                    MitigationBypassWeaponMaterial = WeaponMaterialKind.Silver,
                    undispellable = true,
                });
            enemyUnits.Add(unitState);
        }
        return enemyUnits;
    }
```

```csharp
// scripts/systems/battle/runtime/queries/BattleSkillAvailabilityService.cs:196–222
    internal BattleSkillAvailabilityView BuildView(BattleSkillAvailabilityQuery query)
    {
        var entries = new List<BattleAvailableSkillEntry>();
        BattleUnitState user = query?.User;
        if (user == null)
        {
            return new BattleSkillAvailabilityView(entries);
        }

        if (query == null || query.IncludeKnownSkills)
        {
            AddKnownSkillEntries(user, entries);
        }
        if (query?.IncludeEquipmentSkills == true)
        {
            AddEquipmentSkillEntries(user, entries, query.WorldStep, query.BattleState);
        }
        if (query?.IncludeTemporarySkills != false && query?.Consumer != BattleSkillAvailabilityConsumer.ScopedAutoCast)
            AddTemporarySkillEntries(user, entries, query?.BattleState?.timeline?.current_tu ?? 0);
        if (query?.Consumer is BattleSkillAvailabilityConsumer.AiPlanning or BattleSkillAvailabilityConsumer.AiScoring)
            entries.RemoveAll(entry => _equipmentAbilityBindings.TryGetValue(entry.EquipmentBindingId, out var binding)
                && System.Linq.Enumerable.Any(binding.GetProfiles<EquipmentSpatialProfileDefinition>(), profile =>
                    profile.Kind == EquipmentSpatialProfileKind.ReactionBlink
                    && profile.ActivationSkillId == entry.SkillDefinition.SkillId));

        return new BattleSkillAvailabilityView(entries);
    }
```

```csharp
// scripts/systems/battle/runtime/queries/BattleSkillAvailabilityService.cs:265–310
    internal BattleSkillAccessResult ValidateSkillCommandEntryAccess(
        BattleState battleState,
        BattleCommand command,
        BattleSkillAvailabilityConsumer consumer,
        int worldStep
    )
    {
        if (command == null)
        {
            return BattleSkillAccessResult.Deny("missing_command", "技能命令无效。");
        }
        if (
            battleState == null
            || !battleState.TryGetUnitTyped(command.unit_id, out BattleUnitState unit)
        )
        {
            return BattleSkillAccessResult.Deny("missing_unit", "当前单位无效。");
        }
        var result = ValidateSkillEntryAccess(
            new BattleSkillAvailabilityQuery
            {
                User = unit,
                Consumer = consumer,
                IncludeKnownSkills = true,
                IncludeEquipmentSkills = true,
                WorldStep = worldStep,
                BattleState = battleState,
            },
            command.skill_entry_id,
            command.skill_id
        );
        if (result.Allowed && result.Entry?.BattleResourceAction is { } resource)
        {
            if (command.GetBattleResourceStamp() is { } commandStamp && commandStamp != resource.Stamp)
                return BattleSkillAccessResult.Deny(
                    "equipment_resource_stale",
                    GetSkillEntryDisabledMessage("equipment_resource_stale", result.Entry)
                );
            if (consumer == BattleSkillAvailabilityConsumer.ScopedAutoCast)
                return BattleSkillAccessResult.Deny(
                    "equipment_resource_auto_cast",
                    GetSkillEntryDisabledMessage("equipment_resource_auto_cast", result.Entry)
                );
        }
        return result;
    }
```

```csharp
// scripts/systems/battle/runtime/queries/BattleSkillAvailabilityService.cs:374–412
    private void AddKnownSkillEntries(
        BattleUnitState user,
        List<BattleAvailableSkillEntry> entries
    )
    {
        BattleKnownActiveSkillReadView knownActiveSkills =
            user.GetKnownActiveSkillsViewTyped();
        if (knownActiveSkills.Count == 0)
        {
            return;
        }

        var seenSkillIds = new HashSet<StringName>();
        foreach (StringName rawSkillId in knownActiveSkills)
        {
            StringName skillId = NormalizeStringName(rawSkillId);
            if (IsEmpty(skillId) || !seenSkillIds.Add(skillId))
            {
                continue;
            }
            TryGetSkillDefinition(skillId, out SkillDefinition skillDefinition);
            entries.Add(
                new BattleAvailableSkillEntry
                {
                    EntryRef = new BattleSkillEntryRef(
                        BattleSkillEntryIds.KnownSkill(skillId),
                        skillId,
                        BattleSkillEntrySourceKind.KnownSkill,
                        ""
                    ),
                    SkillDefinition = skillDefinition,
                    SkillLevel = ResolveKnownSkillLevel(user, skillId),
                    IsSelectable = true,
                    DisabledReason = "",
                    SuppressedSourceKeys = System.Array.Empty<StringName>(),
                }
            );
        }
    }
```

```csharp
// scripts/systems/battle/runtime/timeline/BattleRuntimeSkillTurnResolver.cs:321–433
    private BattleSkillCastBlockReasonKind GetSkillCastBlockReason(
        BattleUnitReadView active_unit,
        SkillDefinition skillDefinition,
        int skillLevel
    )
    {
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (!active_unit.IsValid || skillDefinition == null || combatProfile == null)
        {
            return BattleSkillCastBlockReasonKind.InvalidSkillOrTarget;
        }
        CombatSkillResourceCosts costs = GetEffectiveSkillResourceCosts(
            active_unit,
            skillDefinition,
            skillLevelOverride: skillLevel
        );
        int cooldown = active_unit.GetCooldown(skillDefinition.SkillId);
        if (cooldown > 0)
        {
            return BattleSkillCastBlockReasonKind.Cooldown;
        }
        BattleSkillCastBlockReasonKind lockedResourceBlockReason =
            GetLockedCombatResourceBlockReasonKind(active_unit, costs);
        if (BattleSkillCastBlockReasonKinds.IsBlocked(lockedResourceBlockReason))
        {
            return lockedResourceBlockReason;
        }
        if (active_unit.CurrentAp < costs.ApCost)
        {
            return BattleSkillCastBlockReasonKind.InsufficientAp;
        }
        if (active_unit.CurrentMp < costs.MpCost)
        {
            return BattleSkillCastBlockReasonKind.InsufficientMp;
        }
        if (active_unit.CurrentStamina < costs.StaminaCost)
        {
            return BattleSkillCastBlockReasonKind.InsufficientStamina;
        }
        if (active_unit.HasStatusEffect(STATUS_PETRIFIED))
        {
            return BattleSkillCastBlockReasonKind.Petrified;
        }
        if (active_unit.HasStatusEffect(STATUS_PARALYZED))
        {
            return BattleSkillCastBlockReasonKind.Paralyzed;
        }
        if (
            HasSourceRetreatEffect(skillDefinition, skillLevel)
            && IsMovementBlockedForSkill(active_unit)
        )
        {
            return BattleSkillCastBlockReasonKind.MovementRestricted;
        }
        if (
            BattleGroundJumpRules.IsAutonomousGroundJumpSkill(
                skillDefinition,
                skillLevel
            )
            && (
                IsMovementBlockedForSkill(active_unit)
                || !BattleGroundJumpRules.IsStanding(active_unit)
            )
        )
        {
            return BattleSkillCastBlockReasonKind.MovementRestricted;
        }
        if (active_unit.CurrentAura < costs.AuraCost)
        {
            return BattleSkillCastBlockReasonKind.InsufficientAura;
        }
        BattleSkillCastBlockReasonKind racialChargeBlockReason =
            GetRacialSkillChargeBlockReason(active_unit, skillDefinition);
        if (BattleSkillCastBlockReasonKinds.IsBlocked(racialChargeBlockReason))
        {
            return racialChargeBlockReason;
        }
        BattleSkillCastBlockReasonKind weaponRequirementBlockReason =
            BattleSkillWeaponRequirementRules.GetBlockReason(
                active_unit,
                skillDefinition,
                _runtime?.GetItemDefIndexTyped()
            );
        if (
            BattleSkillCastBlockReasonKinds.IsBlocked(
                weaponRequirementBlockReason
            )
        )
        {
            return weaponRequirementBlockReason;
        }
        if (IsMainSkillLockedByStatus(active_unit, skillDefinition))
        {
            return BattleSkillCastBlockReasonKind.MainSkillLockedByStatus;
        }
        string misfortuneBlockReason = GetMisfortuneSkillCastBlockReason(active_unit, skillDefinition);
        if (!string.IsNullOrEmpty(misfortuneBlockReason))
        {
            return _runtime == null
                ? BattleSkillCastBlockReasonKind.MisfortuneSidecarMissing
                : BattleSkillCastBlockReasonKind.MisfortuneBlocked;
        }
        bool skillGrantsGuarding = SkillGrantsGuarding(skillDefinition, skillLevel);
        if (active_unit.HasStatusEffect(STATUS_BLACK_STAR_BRAND_NORMAL) && skillGrantsGuarding)
        {
            return BattleSkillCastBlockReasonKind.BlackStarGuardLock;
        }
        if (skillGrantsGuarding && HasGuardLockStatus(active_unit))
        {
            return BattleSkillCastBlockReasonKind.GuardLockedByStatus;
        }
        return BattleSkillCastBlockReasonKind.None;
    }
```

```csharp
// scripts/systems/battle/runtime/timeline/BattleRuntimeSkillTurnResolver.cs:683–741
    internal bool ConsumeSkillCosts(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant = null,
        BattleEventBatch batch = null,
        int targetSlotCount = 1
    )
    {
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (active_unit == null || skillDefinition == null || combatProfile == null)
        {
            return false;
        }
        CombatSkillResourceCosts costs = GetEffectiveSkillResourceCosts(
            active_unit,
            skillDefinition,
            targetSlotCount
        );
        BattleSkillCastBlockReasonKind resourceBlockReason =
            GetResourceCostBlockReason((BattleUnitReadView)active_unit, costs);
        if (BattleSkillCastBlockReasonKinds.IsBlocked(resourceBlockReason))
        {
            AppendLog(
                batch,
                FormatSkillCastBlockReason(active_unit, skillDefinition, resourceBlockReason)
            );
            return false;
        }
        if (_runtime?.ValidateHuntCost(active_unit, skillDefinition, batch) == false) return false;
        if (
            _is_black_contract_push_skill(skillDefinition.SkillId)
            && !ConsumeBlackContractPushCast(active_unit, castVariant, batch)
        )
        {
            return false;
        }
        if (!ConsumeMisfortuneSkillGate(active_unit, skillDefinition, batch))
        {
            return false;
        }
        if (!ConsumeRacialSkillCharge(active_unit, skillDefinition, batch))
        {
            return false;
        }
        if (!BattleEquipmentSpellRules.Commit(active_unit, costs.MpCost, combatProfile.GetEffectiveCastingTimeTu(ResolveSkillRuleLevel(active_unit, skillDefinition)), _runtime?.GetState()?.GetEnvironmentSnapshot()?.WorldStep ?? -1, _runtime?.GetState()))
            return false;
        if (_runtime?.CommitBattleResourceCost(active_unit, skillDefinition, batch) == false) return false;
        _runtime?.CommitHuntCost(active_unit);
        active_unit.SetCurrentAp(active_unit.GetCurrentAp() - costs.ApCost);
        active_unit.SetCurrentMp(active_unit.GetCurrentMp() - costs.MpCost);
        active_unit.SetCurrentStamina(active_unit.GetCurrentStamina() - costs.StaminaCost);
        active_unit.SetCurrentAura(active_unit.GetCurrentAura() - costs.AuraCost);
        int cooldown = Math.Max(costs.CooldownTu, 0);
        if (cooldown > 0)
        {
            active_unit.SetCooldownTyped(skillDefinition.SkillId, cooldown);
        }
        return true;
    }
```

```csharp
// scripts/systems/battle/runtime/timeline/BattleRuntimeSkillTurnResolver.cs:743–766
    internal SkillCostTransaction BuildSkillCostTransaction(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition,
        int additionalStaminaCost = 0
    )
    {
        if (active_unit == null || skillDefinition?.CombatProfile == null)
        {
            return new SkillCostTransaction();
        }
        CombatSkillResourceCosts costs = GetEffectiveSkillResourceCosts(active_unit, skillDefinition);
        return new SkillCostTransaction
        {
            SkillId = skillDefinition.SkillId,
            SkillLevel = _runtime?.GetUnitSkillLevel(active_unit, skillDefinition.SkillId) ?? 1,
            ApCost = Math.Max(costs.ApCost, 0),
            MpCost = Math.Max(costs.MpCost, 0),
            StaminaCost = checked(
                Math.Max(costs.StaminaCost, 0) + Math.Max(additionalStaminaCost, 0)
            ),
            AuraCost = Math.Max(costs.AuraCost, 0),
            CooldownTurns = Math.Max(costs.CooldownTu, 0),
        };
    }
```

```csharp
// scripts/systems/battle/runtime/timeline/BattleRuntimeSkillTurnResolver.cs:768–843
    internal bool ConsumePendingCastResourceCosts(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant,
        BattleEventBatch batch,
        out SkillCostTransaction transaction,
        int additionalStaminaCost = 0
    )
    {
        transaction = BuildSkillCostTransaction(
            active_unit,
            skillDefinition,
            additionalStaminaCost
        );
        if (_runtime?.TemporarySkillCostAvailable(active_unit, skillDefinition) == false) return false;
        transaction.TemporarySkillOrigin = _runtime?.CaptureTemporarySkillOrigin(active_unit, skillDefinition);
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (active_unit == null || skillDefinition == null || combatProfile == null)
        {
            return false;
        }
        CombatSkillResourceCosts costs = GetEffectiveSkillResourceCosts(active_unit, skillDefinition);
        BattleSkillCastBlockReasonKind lockedResourceBlockReason =
            GetLockedCombatResourceBlockReasonKind(active_unit, costs);
        if (BattleSkillCastBlockReasonKinds.IsBlocked(lockedResourceBlockReason))
        {
            AppendLog(
                batch,
                FormatSkillCastBlockReason(active_unit, skillDefinition, lockedResourceBlockReason)
            );
            return false;
        }
        int totalStaminaCost = checked(
            Math.Max(costs.StaminaCost, 0) + Math.Max(additionalStaminaCost, 0)
        );
        if (active_unit.GetCurrentStamina() < totalStaminaCost)
        {
            AppendLog(
                batch,
                $"体力不足：该蓄力挡位需要 {totalStaminaCost} 体力。"
            );
            return false;
        }
        if (_runtime?.ValidateHuntCost(active_unit, skillDefinition, batch) == false) return false;
        if (
            _is_black_contract_push_skill(skillDefinition.SkillId)
            && !ConsumeBlackContractPushCast(active_unit, castVariant, batch)
        )
        {
            return false;
        }
        if (!ConsumeMisfortuneSkillGate(active_unit, skillDefinition, batch))
        {
            return false;
        }
        if (!ConsumeRacialSkillCharge(active_unit, skillDefinition, batch))
        {
            return false;
        }
        if (!BattleEquipmentSpellRules.Commit(active_unit, costs.MpCost, combatProfile.GetEffectiveCastingTimeTu(ResolveSkillRuleLevel(active_unit, skillDefinition)), _runtime?.GetState()?.GetEnvironmentSnapshot()?.WorldStep ?? -1, _runtime?.GetState()))
            return false;
        active_unit.SetCurrentMp(active_unit.GetCurrentMp() - costs.MpCost);
        _runtime?.CommitHuntCost(active_unit);
        var huntRoot = _runtime?.GetAttackActionCoordinator().CurrentRootDamageState;
        if (huntRoot != null)
        {
            foreach (var plan in huntRoot.HuntPlans.Values) transaction.HuntPlans.Add(plan.Clone());
            foreach (var pair in huntRoot.AcceptedCharacterLevels) transaction.HuntAcceptedCharacterLevels.Add(pair.Key, pair.Value);
        }
        active_unit.SetCurrentStamina(active_unit.GetCurrentStamina() - totalStaminaCost);
        active_unit.SetCurrentAura(active_unit.GetCurrentAura() - costs.AuraCost);
        _runtime?.CaptureCommittedTemporarySkillObservations(active_unit, skillDefinition);
        transaction.EquipmentSpellCast = active_unit.EquipmentSpellCast?.Clone();
        _runtime?.CommitTemporarySkillCost(active_unit, skillDefinition);
        return true;
    }
```

```csharp
// scripts/systems/battle/runtime/timeline/BattleRuntimeSkillTurnResolver.cs:888–925
    internal void RefundSkillCostTransaction(
        BattleUnitState active_unit,
        SkillCostTransaction transaction,
        PendingCastRefundPolicy refundPolicy,
        BattleEventBatch batch = null
    )
    {
        if (active_unit == null || transaction == null || refundPolicy == PendingCastRefundPolicy.None)
        {
            return;
        }
        int mpRefund = transaction.MpCost / 2;
        int staminaRefund = transaction.StaminaCost / 2;
        int auraRefund = transaction.AuraCost / 2;
        bool changed = false;
        if (mpRefund > 0)
        {
            active_unit.SetCurrentMp(Math.Min(active_unit.GetCurrentMp() + mpRefund, GetUnitMpMax(active_unit)));
            changed = true;
        }
        if (staminaRefund > 0)
        {
            active_unit.SetCurrentStamina(Math.Min(
                active_unit.GetCurrentStamina() + staminaRefund,
                GetUnitStaminaMax(active_unit)
            ));
            changed = true;
        }
        if (auraRefund > 0)
        {
            active_unit.SetCurrentAura(Math.Min(active_unit.GetCurrentAura() + auraRefund, GetUnitAuraMax(active_unit)));
            changed = true;
        }
        if (changed)
        {
            _runtime?.AppendChangedUnitId(batch, active_unit.unit_id);
        }
    }
```

```csharp
// scripts/systems/battle/runtime/timeline/BattleRuntimeSkillTurnResolver.cs:950–956
    private static int GetUnitMpMax(BattleUnitState unit_state)
    {
        int value =
            unit_state?.attribute_snapshot?.GetValue(AttributeService.ToStringName(AttributeIdKind.MpMax))
            ?? 0;
        return Math.Max(value, unit_state?.GetCurrentMp() ?? 0);
    }
```

```csharp
// scripts/systems/battle/runtime/timeline/BattleRuntimeSkillTurnResolver.cs:1161–1201
    internal CombatSkillResourceCosts GetEffectiveSkillResourceCosts(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition,
        int targetSlotCount = 1,
        BattleState battleStateOverride = null
    )
    {
        CombatSkillResourceCosts costs = GetEffectiveSkillResourceCosts(
            skillDefinition,
            ResolveSkillRuleLevel(active_unit, skillDefinition),
            targetSlotCount
        );
        BattleUnitState spellSource = active_unit;
        costs = costs with { ApCost = EquipmentAbilityUsageRuntime.FirstUseApCost(battleStateOverride ?? _runtime?.GetState(), spellSource, skillDefinition, costs.ApCost, _runtime?.GetSkillDefinitionIndexTyped(), _runtime?.GetEquipmentAbilityBindingIndexTyped(), _runtime?.GetItemDefIndexTyped(), _runtime?.GetBattleWorldStep() ?? 0) };
        costs = costs with { ApCost = BattleEquipmentStealthRules.ApCost(spellSource, skillDefinition.SkillId, costs.ApCost) };
        costs = costs with { ApCost = BattleEquipmentRetargetRules.ApCost(battleStateOverride ?? _runtime?.GetState(), spellSource, skillDefinition.SkillId, costs.ApCost) };
        var spell = spellSource?.EquipmentSpellCast;
        if (spell == null || spell.SkillId != skillDefinition?.SkillId)
            spell = BattleEquipmentSpellRules.Capture(_runtime?.GetEquipmentAbilityRuntimeService(), spellSource, skillDefinition);
        costs = costs with { MpCost = spell.MpCost(costs.MpCost) };
        CombatDirectionalPiercingDefinition piercing =
            skillDefinition?.CombatProfile?.DirectionalPiercing;
        if (active_unit == null || piercing == null)
            return BattleProfessionSkillRules.ApplyStartupDiscount(active_unit, skillDefinition, costs);
        int effectiveRange = BattleRangeService.GetEffectiveSkillRange(
            active_unit,
            skillDefinition
        );
        int strengthModifier = active_unit.attribute_snapshot?.GetValue(
            new StringName("strength_modifier")
        ) ?? 0;
        costs = costs with
        {
            StaminaCost = BattleDirectionalPiercingRules.CalculateStaminaCost(
                piercing,
                effectiveRange,
                strengthModifier
            ),
        };
        return BattleProfessionSkillRules.ApplyStartupDiscount(active_unit, skillDefinition, costs);
    }
```

```csharp
// scripts/systems/battle/runtime/timeline/BattleRuntimeSkillTurnResolver.cs:1203–1241
    internal CombatSkillResourceCosts GetEffectiveSkillResourceCosts(
        BattleUnitReadView active_unit,
        SkillDefinition skillDefinition,
        int targetSlotCount = 1,
        BattleState battleStateOverride = null,
        int? skillLevelOverride = null
    )
    {
        CombatSkillResourceCosts costs = GetEffectiveSkillResourceCosts(
            skillDefinition,
            skillLevelOverride ?? ResolveSkillRuleLevel(active_unit, skillDefinition),
            targetSlotCount
        );
        BattleUnitState spellSource = active_unit.DuplicateForPreview();
        costs = costs with { ApCost = EquipmentAbilityUsageRuntime.FirstUseApCost(battleStateOverride ?? _runtime?.GetState(), spellSource, skillDefinition, costs.ApCost, _runtime?.GetSkillDefinitionIndexTyped(), _runtime?.GetEquipmentAbilityBindingIndexTyped(), _runtime?.GetItemDefIndexTyped(), _runtime?.GetBattleWorldStep() ?? 0) };
        costs = costs with { ApCost = BattleEquipmentStealthRules.ApCost(spellSource, skillDefinition.SkillId, costs.ApCost) };
        costs = costs with { ApCost = BattleEquipmentRetargetRules.ApCost(battleStateOverride ?? _runtime?.GetState(), spellSource, skillDefinition.SkillId, costs.ApCost) };
        var spell = spellSource?.EquipmentSpellCast;
        if (spell == null || spell.SkillId != skillDefinition?.SkillId)
            spell = BattleEquipmentSpellRules.Capture(_runtime?.GetEquipmentAbilityRuntimeService(), spellSource, skillDefinition);
        costs = costs with { MpCost = spell.MpCost(costs.MpCost) };
        CombatDirectionalPiercingDefinition piercing =
            skillDefinition?.CombatProfile?.DirectionalPiercing;
        if (!active_unit.IsValid || piercing == null)
            return BattleProfessionSkillRules.ApplyStartupDiscount(spellSource, skillDefinition, costs);
        int effectiveRange = BattleRangeService.GetEffectiveSkillRange(
            active_unit,
            skillDefinition
        );
        costs = costs with
        {
            StaminaCost = BattleDirectionalPiercingRules.CalculateStaminaCost(
                piercing,
                effectiveRange,
                active_unit.GetAttributeValue(new StringName("strength_modifier"))
            ),
        };
        return BattleProfessionSkillRules.ApplyStartupDiscount(spellSource, skillDefinition, costs);
    }
```

```csharp
// scripts/systems/battle/runtime/timeline/BattleRuntimeSkillTurnResolver.cs:1243–1259
    private static CombatSkillResourceCosts GetEffectiveSkillResourceCosts(
        SkillDefinition skillDefinition,
        int skillLevel,
        int targetSlotCount = 1
    )
    {
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (skillDefinition == null || combatProfile == null)
        {
            return CombatSkillResourceCosts.Zero;
        }
        return BattleTargetSlotCostRules.Resolve(
            combatProfile,
            skillLevel,
            targetSlotCount
        );
    }
```

```csharp
// scripts/systems/battle/runtime/timeline/BattleRuntimeSkillTurnResolver.cs:1813–1988
    internal BattleStatusTickResult ApplyUnitStatusPeriodicTicksResult(
        BattleUnitState unit_state,
        int elapsed_tu,
        BattleEventBatch batch
    )
    {
        BattleTimelineState timeline = _runtime?.GetState()?.timeline;
        if (timeline == null || unit_state == null || elapsed_tu <= 0)
        {
            return BattleStatusTickResult.Empty();
        }
        bool changed = false;
        StringName defeatSourceUnitId = Empty;
        int currentTu = timeline.current_tu;
        int previousTu = Math.Max(currentTu - elapsed_tu, 0);
        changed |= TerminateHardControlMaintainedStatuses(unit_state, batch);
        foreach (BattleStatusEffectState statusEntry in unit_state.GetStatusEffectsTyped())
        {
            if (!unit_state.IsAlive())
            {
                break;
            }
            if (statusEntry.PeriodicHealing.HasValue)
            {
                int previousTick = statusEntry.next_tick_at_tu;
                int healed = BattlePeriodicHealingRules.Tick(unit_state, statusEntry, previousTu, currentTu);
                changed |= healed > 0 || previousTick != statusEntry.next_tick_at_tu;
                if (healed > 0)
                    AppendLog(batch, $"{DisplayName(unit_state)} 恢复 {healed} 点生命。");
                continue;
            }
            if (statusEntry.HasSourceContributionsTyped())
            {
                BattleStatusTickResult contributionTickResult =
                    ApplySourceContributionPeriodicTicksResult(
                        unit_state,
                        statusEntry,
                        previousTu,
                        currentTu,
                        batch
                    );
                changed |= contributionTickResult.Changed;
                if (contributionTickResult.DefeatSourceUnitId != Empty)
                    defeatSourceUnitId = contributionTickResult.DefeatSourceUnitId;
                continue;
            }
            bool hasUpkeep =
                statusEntry.upkeep_resource != ""
                && statusEntry.upkeep_interval_tu > 0
                && statusEntry.upkeep_base_cost > 0;
            bool typedDamage = DamageTagContentRules.ToDamageTagKind(statusEntry.damage_tag) != DamageTagKind.Unknown;
            // Untagged upkeep keeps its established semantics. Typed damage only rolls
            // when its due tick survives the configured escape check.
            int tickDamage = typedDamage ? 0 : BattleStatusSemanticTable.RollTimelineTickDamage(
                statusEntry,
                RollStatusTimelineDamageDie
            );
            if (!hasUpkeep && (typedDamage
                ? BattleStatusSemanticTable.GetTimelineTickDamage(statusEntry) <= 0 : tickDamage <= 0))
            {
                continue;
            }
            if (statusEntry.next_tick_at_tu <= previousTu)
            {
                statusEntry.next_tick_at_tu = previousTu + statusEntry.tick_interval_tu;
                changed = true;
            }
            int tickLimitTu = currentTu;
            if (statusEntry.HasDuration())
            {
                tickLimitTu = Math.Min(
                    tickLimitTu,
                    previousTu + statusEntry.duration
                );
            }
            while (
                unit_state.IsAlive()
                && statusEntry.next_tick_at_tu > 0
                && statusEntry.next_tick_at_tu <= tickLimitTu
            )
            {
                if (statusEntry.self_save_before_timeline_tick && statusEntry.self_save_dc > 0)
                {
                    BattleSaveResult escapeSave = _resolve_status_self_save_result(
                        unit_state,
                        statusEntry,
                        statusEntry.self_save_ability,
                        statusEntry.self_save_tag
                    );
                    if (escapeSave.Success)
                    {
                        unit_state.EraseStatusEffect(statusEntry.status_id);
                        AppendLog(
                            batch,
                            $"{DisplayName(unit_state)} 挣脱了{BattleStatusSemanticTable.GetDisplayLabel(statusEntry)}。"
                        );
                        changed = true;
                        break;
                    }
                }
                if (hasUpkeep)
                {
                    int upkeepCost = ResolveMaintainedStatusUpkeepCost(statusEntry);
                    CombatResourceKind resourceKind = CombatResourceKindUtils.FromStringName(
                        statusEntry.upkeep_resource
                    );
                    int currentResource = GetUnitResource(unit_state, resourceKind);
                    if (
                        resourceKind == CombatResourceKind.None
                        || currentResource < upkeepCost
                    )
                    {
                        TerminateMaintainedStatus(
                            unit_state,
                            statusEntry,
                            batch,
                            "维持资源不足"
                        );
                        changed = true;
                        break;
                    }
                    SetUnitResource(unit_state, resourceKind, currentResource - upkeepCost);
                    statusEntry.upkeep_elapsed_tu = SaturatingAdd(
                        statusEntry.upkeep_elapsed_tu,
                        statusEntry.upkeep_interval_tu
                    );
                    changed = true;
                }
                int previousHp = unit_state.GetCurrentHp();
                int previousShield = unit_state.GetShieldStateTyped().CurrentHp;
                int previousTemporaryHp = unit_state.GetTemporaryHitPointStateRawTyped().Remaining;
                if (typedDamage)
                {
                    tickDamage = BattleStatusSemanticTable.RollTimelineTickDamage(statusEntry, RollStatusTimelineDamageDie);
                    tickDamage = BattleStatusSourceContributionState.ApplySpellDamageBonus(
                        tickDamage, statusEntry.timeline_spell_damage_percent_bonus);
                    BattleUnitState tickSource = null;
                    _runtime?.GetState()?.TryGetUnitTyped(statusEntry.source_unit_id, out tickSource);
                    if (tickDamage > 0)
                        _runtime?.GetDamageResolver()?.ApplyFrozenStatusSpellDamageToTargetTyped(
                            unit_state, tickDamage, statusEntry.damage_tag, statusEntry.timeline_ignore_half_resistance,
                            tickSource, _runtime?.GetState(), statusEntry.timeline_equipment_generated
                                ? BattleDamageOriginKind.EquipmentDirectReaction : BattleDamageOriginKind.TimelineUpkeep);
                }
                else if (tickDamage > 0)
                    unit_state.ApplyHpDamage(tickDamage);
                statusEntry.next_tick_at_tu += statusEntry.tick_interval_tu;
                changed |= unit_state.GetCurrentHp() != previousHp
                    || unit_state.GetShieldStateTyped().CurrentHp != previousShield
                    || unit_state.GetTemporaryHitPointStateRawTyped().Remaining != previousTemporaryHp;
                if (tickDamage > 0 && unit_state.GetCurrentHp() < previousHp)
                {
                    changed = true;
                    AppendLog(
                        batch,
                        $"{DisplayName(unit_state)} 受到 {BattleStatusSemanticTable.GetDisplayLabel(statusEntry)} 持续影响，损失 {previousHp - unit_state.GetCurrentHp()} 点生命。"
                    );
                    if (
                        !unit_state.IsAlive()
                        && statusEntry.source_unit_id != Empty
                    )
                    {
                        defeatSourceUnitId = statusEntry.source_unit_id;
                    }
                }
            }
            if (
                unit_state.IsAlive()
                && unit_state.HasStatusEffect(statusEntry.status_id)
            )
            {
                unit_state.SetStatusEffect(statusEntry);
            }
        }
        return new BattleStatusTickResult(changed, defeatSourceUnitId);
    }
```

```csharp
// scripts/systems/battle/runtime/timeline/BattleRuntimeSkillTurnResolver.cs:2127–2142
    private bool TerminateHardControlMaintainedStatuses(
        BattleUnitState unitState,
        BattleEventBatch batch
    )
    {
        if (unitState == null || !BattleStatusSemanticTable.IsHardControlled(unitState))
            return false;
        bool changed = false;
        foreach (BattleStatusEffectState status in unitState.GetStatusEffectsTyped())
        {
            if (!status.break_on_hard_control)
                continue;
            changed |= TerminateMaintainedStatus(unitState, status, batch, "受到硬控");
        }
        return changed;
    }
```

```csharp
// scripts/systems/battle/runtime/timeline/BattleRuntimeSkillTurnResolver.cs:2144–2197
    private bool TerminateMaintainedStatus(
        BattleUnitState unitState,
        BattleStatusEffectState maintainedStatus,
        BattleEventBatch batch,
        string reason
    )
    {
        if (
            unitState == null
            || maintainedStatus == null
            || !unitState.HasStatusEffect(maintainedStatus.status_id)
        )
        {
            return false;
        }
        unitState.EraseStatusEffect(maintainedStatus.status_id);
        if (maintainedStatus.termination_status_id != "")
        {
            BattleStatusEffectState penaltyStatus = new()
            {
                status_id = maintainedStatus.termination_status_id,
                source_unit_id = unitState.unit_id,
                source_skill_id = maintainedStatus.source_skill_id,
                power = 1,
                stacks = 1,
                duration = Math.Max(maintainedStatus.termination_status_duration_tu, 1),
                display_label = "节奏崩解",
                attack_roll_penalty = Math.Max(
                    maintainedStatus.termination_attack_roll_penalty,
                    0
                ),
                counts_as_debuff_override = true,
                counts_as_debuff = true,
                stack_behavior = "refresh",
                stack_limit = 1,
            };
            unitState.SetStatusEffect(penaltyStatus);
        }
        if (
            maintainedStatus.source_skill_id != ""
            && maintainedStatus.termination_cooldown_tu > 0
        )
        {
            unitState.SetCooldownTyped(
                maintainedStatus.source_skill_id,
                maintainedStatus.termination_cooldown_tu
            );
        }
        AppendLog(
            batch,
            $"{DisplayName(unitState)} 因{reason}终止了{BattleStatusSemanticTable.GetDisplayLabel(maintainedStatus)}。"
        );
        return true;
    }
```

```csharp
// scripts/systems/battle/runtime/timeline/BattleRuntimeSkillTurnResolver.cs:2199–2222
    private static int ResolveMaintainedStatusUpkeepCost(
        BattleStatusEffectState status
    )
    {
        int interval = Math.Max(
            status.upkeep_interval_tu,
            BattleTimeRules.TuGranularity
        );
        int nextElapsedTu = SaturatingAdd(status.upkeep_elapsed_tu, interval);
        int escalationInterval = Math.Max(
            status.upkeep_escalation_interval_tu,
            interval
        );
        int tier = Math.Max(nextElapsedTu - 1, 0) / escalationInterval;
        int cost = Math.Max(status.upkeep_base_cost, 0);
        int multiplier = Math.Max(status.upkeep_cost_multiplier, 1);
        for (int index = 0; index < tier; index++)
        {
            if (cost > int.MaxValue / multiplier)
                return int.MaxValue;
            cost *= multiplier;
        }
        return cost;
    }
```

```csharp
// scripts/systems/battle/runtime/composition/BattleRuntimeModule.EquipmentTemporal.cs:83–88
    internal void OnEquipmentActivationStarted(BattleUnitState unit)
    {
        _equipmentLifecycleHooks.OnActivationStartedBeforeReconcile(this, _state, unit);
        ReconcileEquipmentTemporalState();
        _equipmentLifecycleHooks.OnActivationStartedAfterReconcile(this, _state, unit);
    }
```

```csharp
// scripts/systems/battle/runtime/composition/BattleRuntimeModule.EquipmentTemporal.cs:90–94
    internal void OnEquipmentActivationAccepted(BattleUnitState unit)
    {
        _equipmentLifecycleHooks.OnActivationAccepted(this, _state, unit);
        ReconcileEquipmentTemporalState();
    }
```

```csharp
// scripts/systems/battle/runtime/composition/BattleRuntimeModule.EquipmentTemporal.cs:96–99
    internal void OnEquipmentActivationEnded(BattleUnitState unit)
    {
        _equipmentLifecycleHooks.OnActivationEnded(this, _state, unit);
    }
```

```csharp
// scripts/systems/progression/CharacterBattleWritebackService.cs:55–95
    internal BattleResourceCommitResult CommitResources(
        StringName memberId,
        int currentHp,
        int currentMp,
        int currentAura
    )
    {
        StringName normalizedMemberId = ProgressionDataUtils.to_string_name(memberId);
        if (normalizedMemberId == "")
            return BattleResourceCommitResult.Failure("invalid_member_id", normalizedMemberId);

        PartyMemberState memberState = _partyState?.GetMemberState(normalizedMemberId);
        if (memberState == null)
            return BattleResourceCommitResult.Failure("member_not_found", normalizedMemberId);

        AttributeSnapshot snapshot = _attributeSnapshotProvider?.Invoke(normalizedMemberId);
        if (snapshot == null)
            return BattleResourceCommitResult.Failure(
                "attribute_snapshot_missing",
                normalizedMemberId
            );

        memberState.SetVitals(
            Mathf.Clamp(
                currentHp,
                0,
                Mathf.Max(snapshot.GetValue(AttributeService.ToStringName(AttributeIdKind.HpMax)), 1)
            ),
            Mathf.Clamp(
                currentMp,
                0,
                Mathf.Max(snapshot.GetValue(AttributeService.ToStringName(AttributeIdKind.MpMax)), 0)
            ),
            Mathf.Clamp(
                currentAura,
                0,
                Mathf.Max(snapshot.GetValue(AttributeService.ToStringName(AttributeIdKind.AuraMax)), 0)
            )
        );
        return BattleResourceCommitResult.Success(normalizedMemberId);
    }
```

```csharp
// scripts/systems/battle/presentation/BattleHudUnitProjector.cs:948–997
    private static BattleHudResourceInfoSnapshot BuildResourceInfo(BattleUnitState unitState)
    {
        BattleUnitCombatResourceValues combatResources =
            unitState?.GetCombatResourcesReadViewTyped().Values ?? default;
        int hpCurrent = combatResources.Hp;
        int mpCurrent = combatResources.Mp;
        int staminaCurrent = combatResources.Stamina;
        int auraCurrent = combatResources.Aura;
        int apCurrent = combatResources.Ap;
        int moveCurrent = combatResources.MovePoints;
        int hpMax = BattleHudFormatting.GetSnapshotValue(unitState, "hp_max", Mathf.Max(hpCurrent, 1));
        int mpMax = BattleHudFormatting.GetSnapshotValue(unitState, "mp_max", Mathf.Max(mpCurrent, 0));
        int staminaMax = BattleHudFormatting.GetSnapshotValue(
            unitState,
            "stamina_max",
            Mathf.Max(staminaCurrent, 0)
        );
        int auraMax = BattleHudFormatting.GetSnapshotValue(
            unitState,
            "aura_max",
            Mathf.Max(auraCurrent, 0)
        );
        int apMax = BattleHudFormatting.GetSnapshotValue(
            unitState,
            "action_points",
            Mathf.Max(apCurrent, 1)
        );
        int moveMax = unitState?.GetMovePointCapacity() ?? BattleUnitState.DefaultMovePointsPerTurn;
        return new BattleHudResourceInfoSnapshot(
            ResourceLine(hpCurrent, Mathf.Max(hpMax, 1), "HP", true),
            ResourceLine(
                mpCurrent,
                Mathf.Max(mpMax, 1),
                "MP",
                IsResourceUnlocked(unitState, CombatResourceIds.ToStringName(CombatResourceIdKind.Mp))
            ),
            ResourceLine(staminaCurrent, Mathf.Max(staminaMax, 1), "体力", true),
            ResourceLine(
                auraCurrent,
                Mathf.Max(auraMax, 1),
                "斗气",
                IsResourceUnlocked(
                    unitState,
                    CombatResourceIds.ToStringName(CombatResourceIdKind.Aura)
                )
            ),
            ResourceLine(apCurrent, Mathf.Max(apMax, 1), "AP", true),
            ResourceLine(moveCurrent, moveMax, "移动", true)
        );
    }
```

```csharp
// scripts/systems/battle/runtime/composition/IBattleLifecycleHook.cs:5–107
internal interface IBattleLifecycleHook
{
    int Order { get; }

    void OnBattleInitialized(BattleRuntimeModule runtime, BattleState state) { }

    void OnReconcile(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleEventBatch batch
    ) { }

    void OnGrantedSkillUsed(
        BattleRuntimeModule runtime,
        BattleEquipmentAbilityGrantedSkillUsedContext context
    ) { }

    void OnExpireTimedDefenseEffects(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleEventBatch batch
    ) { }

    void OnProcessTimedEffects(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleEventBatch batch
    ) { }

    bool HasActiveTimedAuras(BattleRuntimeModule runtime, BattleState state) => false;

    void OnActivationStartedBeforeReconcile(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState unit
    ) { }

    void OnActivationStartedAfterReconcile(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState unit
    ) { }

    void OnActivationAccepted(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState unit
    ) { }

    void OnActivationEnded(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState unit
    ) { }

    void OnSkillCommitted(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState actor,
        SkillDefinition skill,
        BattleEventBatch batch
    ) { }

    void OnPositionCommitted(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState unit
    ) { }

    void OnUnitDefeatedByRuntimeEffect(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState defeatedUnit,
        BattleUnitState killerUnit
    ) { }

    void OnBeforeDefeatedUnitCleanup(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState defeatedUnit
    ) { }

    void OnUnitDefeated(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState unit,
        BattleEventBatch batch
    ) { }

    void OnRootCompleted(
        BattleRuntimeModule runtime,
        BattleRootDamageCommandState root,
        BattleEventBatch batch
    ) { }

    void OnRootSettled(
        BattleRuntimeModule runtime,
        BattleRootDamageCommandState root,
        BattleEventBatch batch
    ) { }

    void OnBattleEnding(BattleRuntimeModule runtime, BattleState state) { }
}
```

```csharp
// scripts/systems/battle/runtime/equipment/BattleEquipmentSpellRules.cs:9–55
    internal static BattleEquipmentSpellCast Capture(
        BattleEquipmentAbilityRuntimeService owner, BattleUnitState unit, SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects = null, int now = -1,
        StringName optionalModifier = default)
    {
        if (now < 0) now = owner?.GetBattleState()?.timeline?.current_tu ?? 0;
        var result = new BattleEquipmentSpellCast { SkillId = skill?.SkillId ?? new StringName(""), IsSpell = IsNormalSpell(skill), OptionalModifierId = optionalModifier ?? new StringName("") };
        result.FrozenWillpowerModifier = BattleHealingRules.CaptureWillpowerModifier(unit);
        if (skill?.CombatProfile == null || unit == null || owner == null) return result;
        result.HostilePrimaryEffects = BattleEquipmentSpellEffectRules.HostilePrimaryEffects(skill,
            effects ?? skill.CombatProfile.EffectDefinitions);
        foreach (var effect in effects ?? skill.CombatProfile.EffectDefinitions)
        {
            if (effect == null) continue;
            if (effect.DamageTag != "") result.Tags.Add(effect.DamageTag);
            if (effect.EffectType == "damage")
            {
                result.IsDirectSpell = true;
                if (effect.DamageTag != "") result.DirectTags.Add(effect.DamageTag);
                foreach (var segment in effect.ExtraDamageSegments)
                    if (segment.DamageTag != "") result.Tags.Add(segment.DamageTag);
            }
        }
        // A pure status spell may carry its element only on the formal skill definition.
        if (skill.CombatProfile.CastVariants.Count == 0)
            foreach (var tag in skill.Tags)
                if (DamageTagContentRules.ToDamageTagKind(tag) != DamageTagKind.Unknown) result.Tags.Add(tag);
        var sources = new List<BattleEquipmentSpellSource>();
        foreach (var binding in owner.CollectActiveBindings(unit))
            foreach (var modifier in binding.Binding.GetProfiles<EquipmentSpellModifierDefinition>())
            {
                var source = new BattleEquipmentSpellSource(modifier, binding.Binding.BindingId, binding.Source.SourceEquipmentInstanceId, binding.Source.EffectiveInstanceKey, binding.Source.GearSetId);
                sources.Add(source);
                if (unit.GetPerBattleChargeTyped(source.StateKey("followup"), 0) > now)
                    result.ReadySources.Add(source.StateKey("followup"));
                if (result.IsDirectSpell && (modifier.DamageTag == "" || result.DirectTags.Contains(modifier.DamageTag))
                    && unit.GetPerBattleChargeTyped(source.StateKey("casting"), 0) > now)
                    result.CastingReductionTu = Math.Max(result.CastingReductionTu, modifier.NextCastReductionTu);
            }
        result.Sources = sources.AsReadOnly();
        if (result.IsDirectSpell && unit.EquipmentSpatialState.SpellEmpowermentExpiresAtTu > now)
        {
            result.TeleportDamagePercent = unit.EquipmentSpatialState.SpellEmpowermentPercent;
            result.TeleportEmpowermentSource = unit.EquipmentSpatialState.SpellEmpowermentSourceKey;
        }
        return result;
    }
```

```csharp
// scripts/systems/battle/runtime/equipment/BattleEquipmentSpellRules.cs:71–113
    internal static bool Commit(BattleUnitState unit, int paidMp, int baseCastingTu, int worldStep,
        BattleState state = null)
    {
        var cast = unit?.EquipmentSpellCast;
        if (cast == null || cast.Committed) return true;
        if (cast.IsEquipmentTriggered) { cast.Committed = true; cast.PaidMp = paidMp; return true; }
        if (!cast.IsSpell) return true;
        if (!OptionalAvailable(cast, unit, worldStep, state)) return false;
        if (cast.OptionalModifierId != "")
        {
            bool consumed = false;
            foreach (var source in cast.Sources)
                if (source.Modifier.ModifierId == cast.OptionalModifierId && source.Modifier.OptionalDamageDiceCount > 0)
                {
                    consumed = EquipmentAbilityUsageRuntime.TryCommitPeriodUse(unit, source.InstanceId, source.Modifier.OptionalUsageKey, EquipmentAbilityUsagePeriodKind.PerWorldDay, source.Modifier.OptionalUsesPerDay, worldStep);
                    break;
                }
            if (!consumed) return false;
        }
        if (!BattlePreparedSpellRules.Commit(state, unit, cast)) return false;
        cast.Committed = true;
        if (cast.TeleportDamagePercent > 0
            && cast.TeleportEmpowermentSource == unit.EquipmentSpatialState.SpellEmpowermentSourceKey)
        {
            unit.EquipmentSpatialState.SpellEmpowermentExpiresAtTu = 0;
            unit.EquipmentSpatialState.SpellEmpowermentPercent = 0;
            unit.EquipmentSpatialState.SpellEmpowermentSourceKey = "";
        }
        cast.PaidMp = paidMp;
        foreach (var source in cast.Sources)
        {
            var m = source.Modifier;
            if (cast.IsDirectSpell && (m.DamageTag == "" || cast.DirectTags.Contains(m.DamageTag)))
            {
                if (cast.ReadySources.Contains(source.StateKey("followup")))
                    unit.SetPerBattleChargeTyped(source.StateKey("followup"), 0);
                if (baseCastingTu > 0 && cast.CastingReductionTu > 0)
                    unit.SetPerBattleChargeTyped(source.StateKey("casting"), 0);

            }
        }
        return true;
    }
```

```csharp
// scripts/systems/battle/core/BattleUnitCombatResourceState.cs:3–25
internal readonly record struct BattleUnitCombatResourceValues(
    int Hp,
    int Mp,
    int Stamina,
    int Aura,
    int Ap,
    int MovePoints,
    int StaminaRecoveryProgress,
    bool IsAlive
)
{
    internal static BattleUnitCombatResourceValues Default =>
        new(
            0,
            0,
            0,
            0,
            0,
            BattleUnitState.DefaultMovePointsPerTurn,
            0,
            true
        );
}
```

```csharp
// scripts/systems/battle/core/BattleUnitCombatResourceState.cs:27–39
internal readonly record struct BattleUnitCombatResourceReadView(
    bool OwnerPresent,
    BattleUnitCombatResourceValues Values
)
{
    internal static BattleUnitCombatResourceReadView MissingOwner =>
        new(false, BattleUnitCombatResourceValues.Default);

    internal static BattleUnitCombatResourceReadView Present(
        BattleUnitCombatResourceValues values
    ) =>
        new(true, values);
}
```

```csharp
// scripts/systems/battle/core/BattleUnitCombatResourceState.cs:41–53
internal readonly record struct BattleUnitCombatResourceSnapshot(
    bool OwnerPresent,
    BattleUnitCombatResourceValues Values
)
{
    internal static BattleUnitCombatResourceSnapshot MissingOwner =>
        new(false, BattleUnitCombatResourceValues.Default);

    internal static BattleUnitCombatResourceSnapshot Present(
        BattleUnitCombatResourceValues values
    ) =>
        new(true, values);
}
```

### 5.5 当前生产内容

实际目录含 16 门方法、45 个亚种。本段收录全部方法与一条完整身份记录。技能内容在 `data/configs/json/skills/practice_methods.json`、`misc_01.json`，种族阶段在同目录层级 `age_profiles/`、`racial_growth_profiles/`。

data/configs/json/practice/content.json（归并排版）


```json
{
"methods":[
  {"skill_id":"basic_meditation","main_attribute":"willpower","capacity_percent":[100,100,100,100,100,100],"speed_percent":[100,100,100,100,100,100],"recovery_percent":100},
  {"skill_id":"meditation_single_flame","main_attribute":"intelligence","capacity_percent":[90,91,92,93,94,95],"speed_percent":[110,112,114,116,118,120],"recovery_percent":120},
  {"skill_id":"meditation_deep_reservoir","main_attribute":"constitution","capacity_percent":[115,120,125,130,135,140],"speed_percent":[80,82,84,86,88,90],"recovery_percent":85},
  {"skill_id":"meditation_clear_stream","main_attribute":"perception","capacity_percent":[80,82,84,86,88,90],"speed_percent":[110,112,114,116,118,120],"recovery_percent":140},
  {"skill_id":"meditation_ordered_mind","main_attribute":"intelligence","capacity_percent":[105,108,111,114,117,120],"speed_percent":[95,98,101,104,107,110],"recovery_percent":100},
  {"skill_id":"meditation_returning_tide","main_attribute":"willpower","capacity_percent":[85,88,91,94,97,100],"speed_percent":[75,77,79,81,83,85],"recovery_percent":135},
  {"skill_id":"meditation_unified_mind","main_attribute":"willpower","capacity_percent":[110,114,118,122,126,130],"speed_percent":[90,92,94,96,98,100],"recovery_percent":115},
  {"skill_id":"meditation_boundless_vault","main_attribute":"intelligence","capacity_percent":[130,136,142,148,154,160],"speed_percent":[65,67,69,71,73,75],"recovery_percent":90},
  {"skill_id":"basic_cultivation","main_attribute":"strength","capacity_percent":[100,100,100,100,100,100],"speed_percent":[100,100,100,100,100,100],"recovery_percent":100},
  {"skill_id":"cultivation_quick_breath","main_attribute":"agility","capacity_percent":[85,87,89,91,93,95],"speed_percent":[105,108,111,114,117,120],"recovery_percent":120},
  {"skill_id":"cultivation_tempered_breath","main_attribute":"strength","capacity_percent":[100,103,106,109,112,115],"speed_percent":[110,112,114,116,118,120],"recovery_percent":85},
  {"skill_id":"cultivation_flowing_breath","main_attribute":"agility","capacity_percent":[85,88,91,94,97,100],"speed_percent":[85,87,89,91,93,95],"recovery_percent":125},
  {"skill_id":"cultivation_inner_furnace","main_attribute":"constitution","capacity_percent":[110,114,118,122,126,130],"speed_percent":[90,92,94,96,98,100],"recovery_percent":100},
  {"skill_id":"cultivation_returning_breath","main_attribute":"willpower","capacity_percent":[90,92,94,96,98,100],"speed_percent":[75,78,81,84,87,90],"recovery_percent":135},
  {"skill_id":"cultivation_unbroken_cycle","main_attribute":"willpower","capacity_percent":[110,114,118,122,126,130],"speed_percent":[95,96,97,98,99,100],"recovery_percent":115},
  {"skill_id":"cultivation_mountain_sea","main_attribute":"constitution","capacity_percent":[130,136,142,148,154,160],"speed_percent":[69,70,71,74,77,80],"recovery_percent":90}
],
"identities":[
  {"subrace_id":"black_dragonborn","race_id":"dragonborn","stage_basis":"growth","profile_id":"dragonborn_growth","mp_percent":140,"aura_percent":220,"stages":[{"stage_id":"child","mp_percent":65,"aura_percent":55},{"stage_id":"adult","mp_percent":160,"aura_percent":180}]}
]
}
```

### 5.6 附件设计数据

16 法 B1 蓝图、8 维 48 词条及共鸣表取自附件 combatV17Data.v18_3_affix_system。原字段保留在词条与共鸣数据中，数值待校准。

```json
{
"method_blueprints":[
  {"id":"basic_meditation","name":"基础冥想法","track":"mp","tier":0,"primary_attr":"willpower","secondary_attr":null,"unlock_levels":[0],"slots":["af_spring_march"],"archetype":"正宗筑基 · 意志凝神与旅途活水周转"},
  {"id":"meditation_single_flame","name":"烛心冥想法","track":"mp","tier":0,"primary_attr":"intelligence","secondary_attr":"perception","unlock_levels":[0],"slots":["af_candle_mark"],"archetype":"快修火法 · 智力推演与烛印引燃"},
  {"id":"meditation_deep_reservoir","name":"深池冥想法","track":"mp","tier":1,"primary_attr":"constitution","secondary_attr":"willpower","unlock_levels":[0,3],"slots":["af_layered_aegis","af_abyss_poise"],"archetype":"灵障重装 · 体魄承压、多层薄壁与沉渊镇魄"},
  {"id":"meditation_clear_stream","name":"清流冥想法","track":"mp","tier":1,"primary_attr":"perception","secondary_attr":"willpower","unlock_levels":[0,3],"slots":["af_stream_purify","af_prism_ricochet"],"archetype":"活水医辅 · 感知洞微、跨拍润生与折射投射"},
  {"id":"meditation_ordered_mind","name":"定序观想法","track":"mp","tier":2,"primary_attr":"intelligence","secondary_attr":"perception","unlock_levels":[0,2,5],"slots":["af_silent_chant","af_delusion_reflect","af_mirror_reroll"],"archetype":"心镜控场 · 静默蓄咏、妄念反噬与低骰校准"},
  {"id":"meditation_returning_tide","name":"回潮观想法","track":"mp","tier":2,"primary_attr":"perception","secondary_attr":"willpower","unlock_levels":[0,2,5],"slots":["af_overflow_ward","af_adaptive_film","af_tide_cleanse"],"archetype":"潮汐永动 · 溢流成障、同源覆膜与受控自解"},
  {"id":"meditation_unified_mind","name":"归一冥想法","track":"mp","tier":3,"primary_attr":"willpower","secondary_attr":"intelligence","unlock_levels":[0,1,3,5],"slots":["af_grand_overflow","af_dual_fountain","af_graze_impact","af_decree_lock"],"archetype":"万法宗师 · 余韵扩池、双修共鸣、擦边保底与言出法随"},
  {"id":"meditation_boundless_vault","name":"寰宇观想法","track":"mp","tier":3,"primary_attr":"intelligence","secondary_attr":null,"unlock_levels":[0,1,3,5],"slots":["af_horizon_breach","af_star_refract","af_gravity_collapse","af_void_cataclysm"],"archetype":"星穹禁咒 · 瀚海破壁、星标折跃、引力聚敌与寂灭归墟"},
  {"id":"basic_cultivation","name":"基础吐纳法","track":"aura","tier":0,"primary_attr":"strength","secondary_attr":"constitution","unlock_levels":[0],"slots":["af_stamina_sustain"],"archetype":"周身正宗 · 力体筑基与富余体力托底续脉"},
  {"id":"cultivation_quick_breath","name":"疾息吐纳法","track":"aura","tier":0,"primary_attr":"dexterity","secondary_attr":"perception","unlock_levels":[0],"slots":["af_pierce_tempo"],"archetype":"疾刺抢攻 · 敏锐换气与先手压缩硬直 TU"},
  {"id":"cultivation_tempered_breath","name":"锻息诀","track":"aura","tier":1,"primary_attr":"strength","secondary_attr":null,"unlock_levels":[0,3],"slots":["af_sunder_momentum","af_root_stance"],"archetype":"重兵破甲 · 纯力锻骨、破绽崩盾与盘桩反震"},
  {"id":"cultivation_flowing_breath","name":"行气诀","track":"aura","tier":1,"primary_attr":"dexterity","secondary_attr":null,"unlock_levels":[0,3],"slots":["af_momentum_deflect","af_flow_sidestep"],"archetype":"游身化劲 · 纯敏行气、走位卸力与免借机滑步"},
  {"id":"cultivation_inner_furnace","name":"内炉诀","track":"aura","tier":2,"primary_attr":"strength","secondary_attr":"constitution","unlock_levels":[0,2,5],"slots":["af_battle_temper","af_furnace_thaw","af_furnace_overdrive"],"archetype":"熔炉狂澜 · 力体烘炉、百战淬脉、融霜与升温超载"},
  {"id":"cultivation_returning_breath","name":"回元诀","track":"aura","tier":2,"primary_attr":"willpower","secondary_attr":"constitution","unlock_levels":[0,2,5],"slots":["af_swift_open","af_breath_blood","af_turtle_pulse"],"archetype":"绵息永动 · 志体守元、顺发引气、气血互哺与龟息不断脉"},
  {"id":"cultivation_unbroken_cycle","name":"周天归元诀","track":"aura","tier":3,"primary_attr":"dexterity","secondary_attr":"willpower","unlock_levels":[0,1,3,5],"slots":["af_element_attune","af_break_reset","af_spellblade_weave","af_grand_cycle"],"archetype":"六炁武圣 · 敏志合一、器脉附灵、破阵续行与生生大周天"},
  {"id":"cultivation_mountain_sea","name":"山海藏气诀","track":"aura","tier":3,"primary_attr":"constitution","secondary_attr":"strength","unlock_levels":[0,1,3,5],"slots":["af_facing_lock","af_stagger_pool","af_shatter_counter","af_immovable_peak"],"archetype":"泰坦壁垒 · 体力镇岳、锁向威慑、尖峰缓伤与不动碎盾反震"}
],
"dimensions":[
  {"id":"timeline","code":"① 时序与行动经济","short":"时序行动","desc":"改写 TU 时序轴前移、首开动作点减免、冷却回拨与静默免蓄力，创造出手节奏差"},
  {"id":"resource","code":"② 资源拓扑与流转","short":"资源拓扑","desc":"设计魔力盈定水位自护、调息气血互哺、残池空明透支、溢出转盾与魔武跨池循环"},
  {"id":"spatial","code":"③ 空间网格与身法","short":"空间身法","desc":"联动战棋格距、星标折跃越障、坍缩聚敌、突进地面留痕、免借机滑步与朝向封锁"},
  {"id":"barrier","code":"④ 护盾结构与反制","short":"护盾反制","desc":"突破同槽固定减伤同质化，引入多层薄壁抗单发、碎盾反震、尖峰缓伤与同源适应膜"},
  {"id":"delivery","code":"⑤ 投射变异与检定","short":"检定变异","desc":"围绕 D20 检定设计擦边未中保底、极低骰校准、余烬挂印引爆、折射追击与器脉附灵"},
  {"id":"control","code":"⑥ 受控解围与状态","short":"受控解围","desc":"告别雷同豁免加点，改为硬控龟息不断脉、受控自动耗蓝冲脉自解、精神豁免反噬与跳字涤毒"},
  {"id":"world","code":"⑦ 世界步与阈值曲线","short":"修行养成","desc":"赋予功法大地图特色：推迟软上限减速、断崖超限破壁、以战养功、同修共鸣与满级余韵"},
  {"id":"keystone","code":"⑧ 法则质变与双刃","short":"法则双刃","desc":"高辨识度核心契约：升温超载、限移叠岳、弃回求极、魔武大周天、言出法随与绝境燃魂"}
],
"affix_pool":[
  {"id":"af_swift_open","name":"顺发引气","dim":"timeline","track":"aura","tier":"基础机制","timing":"激发与维持","trigger":"每场战斗首次开启「斗气激发」时","mechanism":"免除首次激发的常规行动点消耗，并在开启瞬间将自身下一次行动节点沿 TU 时序轴微幅前移；同场战斗若主动关闭后再重开，恢复常规动作与调息冷却约束。","synergy":"消除短遭遇战中开启斗气吞掉首轮核心武技的机会成本，极度契合快攻刺客与先锋战士。","guardrail":"每战仅首开享免动作红利，防止反复开关刷时序；挂载于 BattleRuntimeSkillTurnResolver 激发入口。"},
  {"id":"af_silent_chant","name":"静默蓄咏","dim":"timeline","track":"mp","tier":"进阶机制","timing":"出手与检定","trigger":"被动监测：自身当前行动轮未消耗移动步数、原地施放既有法术技能时","mechanism":"【纯被动触发】角色既有法术自动省去前摇蓄力铺垫，或压缩本次施法结算后的恢复硬直 TU，使重型奥术更快衔接下一轮反应。","synergy":"与前排「重岳锁向」护卫队友或自身多层灵障配合，构建高威胁炮台法师。","guardrail":"发生位移即自动失去本轮静默加成，冥想法本身不派生任何主动施法按钮。"},
  {"id":"af_break_reset","name":"破阵续行","dim":"timeline","track":"aura","tier":"高阶机制","timing":"出手与检定","trigger":"主动根武技直接击碎敌方定量护盾，或直接击败敌方单位时","mechanism":"立即回拨本武技及同流派突进技的冷却时钟，并返还一截行动恢复节奏（同行动轮内限触发一次）。","synergy":"联动重武破盾词条与高爆发穿刺构筑，在清理护盾精英怪时打出行云流水的收割节奏。","guardrail":"按 rootCommandId 严格限流每轮一次，杜绝召唤物或衍生物无限刷新行动点。"},
  {"id":"af_pierce_tempo","name":"疾刺抢拍","dim":"timeline","track":"aura","tier":"基础机制","timing":"出手与检定","trigger":"使用穿刺或轻武器武技命中时序条位置落后于自身的目标时","mechanism":"削减自身本次攻击的行动后恢复 TU，并在目标身上留下短暂迟滞破绽，压制慢速重甲敌人的出手轮次。","guardrail":"仅对主动根武技生效，不作用于借机反击与持续流血跳字。","synergy":"搭配高敏捷早熟种族（如猫裔/狐裔、轻足半身人）在开局建立巨大先手压制。"},
  {"id":"af_tide_interject","name":"时隙回澜","dim":"timeline","track":"mp","tier":"高阶机制","timing":"受击与解控","trigger":"成功通过战斗豁免检定，或利用灵幕/护盾完全抵消一次敌方远程施法时","mechanism":"汲取逸散法术波动，使自身在 TU 时序条上向前跃迁一截身位，抢在敌方下一轮连招前插入反制。","synergy":"与高感知/高意志控场法师及反噬类词条形成“敌动我先反手”的后发先至流。","guardrail":"内置最小触发间隔窗口，避免面对多段散射时连续跳条锁死回合。"},
  {"id":"af_spellblade_weave","name":"刹那万象","dim":"timeline","track":"dual","tier":"化境法则","timing":"出手与检定","trigger":"被动监测：相邻两次自身行动交替使用角色既有「法术」与「武技」时","mechanism":"触发魔武交织心流，大幅压缩第二式异轨技能的恢复时序与前摇开销，并为第二式注入上一式的属性余韵。","synergy":"圣武士、魔剑士及半精灵/瑟达琳卓尔双修构筑的灵魂引擎，彻底盘活双行动窗交替连招。","guardrail":"必须真实实付前一式资源并完成结算，空挥或零费技能不触发交织。"},
  {"id":"af_mind_reserve","name":"灵台盈定","dim":"resource","track":"mp","tier":"进阶机制","timing":"常驻与水位","trigger":"主修本冥想法期间全程常驻被动监测魔力充盈度，以及承受重创/破盾瞬间自动响应","mechanism":"【纯被动·无主动技能与开关】当自身当前魔力高于充盈水位线时，灵台自然澄澈并持续赋能进阶心神护持；遭受致命重创或护盾破碎瞬间，若魔力充沛则自动析出一缕魔力化作护身急障并推拒近身威胁（内置被动冷却）。","synergy":"既严守冥想法零主动技能、零开关的操作纯粹性，又使空蓝或浅蓝的纯武者无法长期白嫖法系高阶护持。","guardrail":"自动析出急障设有被动冷却窗且不扣穿保底底线，全程不增加任何手动按钮或预留开关。"},
  {"id":"af_breath_blood","name":"气血互哺","dim":"resource","track":"aura","tier":"高阶机制","timing":"激发与维持","trigger":"斗气激活期间执行战斗调息（resting）或触发自然体力恢复节点时","mechanism":"调息恢复体力的同时按比例同步回补当前斗气；若当前体力已盈满，溢出的调息进度自动折算抵扣下一期斗气激发维持消耗。","synergy":"打通体力池与斗气池壁垒，令持久战重装武者通过合理穿插调息实现绵长续航。","guardrail":"复用既有 resting tick 入口，不额外伪造回复时钟，不突破真实池上限。"},
  {"id":"af_overflow_ward","name":"溢流成障","dim":"resource","track":"mp","tier":"高阶机制","timing":"出手与检定","trigger":"施法返蓝、法力汲取或支援回流超出当前魔力上限时","mechanism":"原本被满池截断浪费的溢出魔力不再作废，而是自动在体表凝结为短效临时灵障，满蓝起手施法同样享有完整回流收益。","synergy":"完美解决回流派功法在满蓝开局前几回合“返蓝无处可装”的痛点，兼顾先手容错。","guardrail":"溢流灵障设有基于人物阶位的单层厚度封顶，离战自动消散，禁止战外刷盾。"},
  {"id":"af_void_desperation","name":"空明背水","dim":"resource","track":"mp","tier":"高阶机制","timing":"常驻与水位","trigger":"当前可用魔力跌破低水位警戒线时","mechanism":"灵台转入“空明澄澈态”，常规输出与保命法术允许以透支心神余韵的方式降耗施放，避免法师在拉锯战残局沦为彻底哑火的白板。","synergy":"极度适合蓝池尚浅的幼年长生种学徒或高强度 Boss 消耗战，提供平滑兜底。","guardrail":"空明透支施法后叠加短暂心神疲敝（微降后续自然回转），不可用于连续倾泻终极大招。"},
  {"id":"af_stamina_sustain","name":"炼精续脉","dim":"resource","track":"aura","tier":"基础机制","timing":"激发与维持","trigger":"斗气维持跳字扣费瞬间当前斗气不足，但自身体力尚有富余时","mechanism":"允许自动燃烧一笔富余体力代付本期斗气维持，保住关键回合不意外断气；同时平顺调配常规武技的体力损耗。","synergy":"对斗气池尚浅但体魄充沛的前期武者（或未成熟半巨人/矮人）极为友好，保障激发稳定性。","guardrail":"体力低于安全底线时自动停止代付并正常收功，绝不扣血致死。"},
  {"id":"af_dual_fountain","name":"吐纳生灵","dim":"resource","track":"dual","tier":"进阶机制","timing":"激发与维持","trigger":"同场战斗同时装备冥想法与斗气法，且发生真实跨轨技能消耗时","mechanism":"消耗斗气施放武技时向灵台回流一缕清明魔力；消耗魔力施放法术时亦能温养丹田、缓释下一次武技的体力与斗气负担。","synergy":"为魔武双修构筑提供专属内循环，补偿双修分摊潜修时间带来的单池容量劣势。","guardrail":"回流严格受单根实付净额约束，禁止零消耗或纯开关技能触发左右脚互踩永动。"},
  {"id":"af_root_stance","name":"盘桩定岳","dim":"spatial","track":"aura","tier":"进阶机制","timing":"受击与解控","trigger":"斗气激活期间遭受击退、吹飞、拉拽等强制位移效果时","mechanism":"大幅削减乃至定住强制位移格数；若成功抵消位移或背靠障碍物卸力，将剩余冲力化作震地气波反震给近身敌群。","synergy":"前排盾卫守桥、卡门、护住后排吟唱法师的核心战术支点，反制巨型怪物冲撞。","guardrail":"仅针对敌意强制位移（knockback / pull），不影响自身主动闪现、跳跃或友方换位。"},
  {"id":"af_star_refract","name":"星标折跃","dim":"spatial","track":"mp","tier":"高阶机制","timing":"出手与检定","trigger":"施放角色既有有限距离单位或地面选点法术时自动生效","mechanism":"法术轨迹可借助场上已有的自身灵幕、奥术信标或友方护盾节点进行一次折光延伸，绕过半身掩体阻挡并拓展有效打击纵深。","synergy":"在狭窄地下城走廊与多掩体遗迹战中赋予奥术师独特的几何打击角度。","guardrail":"不改变范围法术的爆炸半径与传送位移距离，不可穿全封闭实心墙盲打无视野区。"},
  {"id":"af_flow_sidestep","name":"随势滑步","dim":"spatial","track":"aura","tier":"进阶机制","timing":"受击与解控","trigger":"成功豁免倒地（prone）/迫位附效，或近身闪避一次重击后","mechanism":"借敌方招式落空之势，立即向相邻无阻挡格免费滑步调整站位，且本次借势滑步完全免疫敌方借机攻击。","synergy":"游侠、武僧型轻装刀客与盗贼在敌阵中穿梭拉扯、切入敌方背身位的灵动核心。","guardrail":"定身/束缚状态下不可滑步，每轮最多响应一次以免扰乱敌方多段结算坐标。"},
  {"id":"af_gravity_collapse","name":"星穹坍缩","dim":"spatial","track":"mp","tier":"化境法则","timing":"出手与检定","trigger":"施放力场、重力或高耗纯奥术范围法术完成伤害结算后","mechanism":"在选点中心引发瞬时引力坍缩，将作用圈边缘未免疫位移的敌人向中心格牵引聚拢，打断其散开阵型。","synergy":"为队友后续范围烈焰、重武顺劈或控制结界创造完美聚怪连携。","guardrail":"对巨型稳固 Boss 仅产生微幅减速而不强拉坐标，遵守地形阻挡与体积碰撞。"},
  {"id":"af_ember_trail","name":"焚径留痕","dim":"spatial","track":"aura","tier":"高阶机制","timing":"出手与检定","trigger":"斗气激活下施放冲锋、突刺越位或腾跃类位移武技时","mechanism":"沿途踏过的地面网格短暂残留炽热余烬或凛冽气痕，敌方追兵踏入或停留其上时承受灼烧/迟缓地形压迫。","synergy":"将单次突进转化为战术分割线，掩护后撤或封锁狭窄通道。","guardrail":"同源地面痕迹按网格覆盖刷新不无限叠层，随固定 TU 自动熄灭。"},
  {"id":"af_facing_lock","name":"重岳锁向","dim":"spatial","track":"aura","tier":"高阶机制","timing":"激发与维持","trigger":"斗气激活期间与敌方近战单位正面相邻对峙时","mechanism":"散发沉重气场压迫目标朝向（接入 facing_lock 机制），使其难以自由转身背逃或绕过前排直扑我方脆皮后卫；强行脱离将暴露巨大破绽。","synergy":"与盗贼背刺、法师静默蓄咏绝配，确立重装坦克真正的“拉仇恨/卡身位”控制力。","guardrail":"自身若陷入失能或离开相邻格则锁向立即解除，同时锁定目标数受自身体魄限制。"},
  {"id":"af_layered_aegis","name":"渊渟叠障","dim":"barrier","track":"mp","tier":"进阶机制","timing":"出手与检定","trigger":"角色施放既有护盾法术，或施放高消耗无盾法术时自动触发","mechanism":"将单层定量护盾重塑为多层薄壁结构（接入 layered_barrier），每层薄壁可独立截断一次单段重击的破盾溢出伤害；高耗无盾法术亦能顺带凝出一层护身微壁。","synergy":"专克大后期高攻泰坦/首领的毁灭性单发重击，同时解决现库定量护盾技能数量稀少的覆盖痛点。","guardrail":"面对多段高频细碎连击时按层正常剥落，保留清晰的克制与被克制关系。"},
  {"id":"af_shatter_counter","name":"藏气反震骨","dim":"barrier","track":"aura","tier":"化境法则","timing":"受击与解控","trigger":"斗气激活且持有任意定量护盾/气盾期间受击，以及护盾被击碎瞬间","mechanism":"持盾期间赋予独立于常规 guard_block 槽的护骨减伤层（与战士格挡技能叠加不撞车）；当护盾被敌方击破瞬间，压缩的藏气轰然炸开，震退周身近战攻击者并削弱其下一击。","synergy":"与「山海凝盾」或牧师/法师支援护盾联动，把挨打破盾转化为强力反打节奏点。","guardrail":"自然到期消散的护盾不触发反震，仅敌方伤害击破最后一点护盾值时触发一次。"},
  {"id":"af_stagger_pool","name":"海纳缓伤","dim":"barrier","track":"aura","tier":"高阶机制","timing":"受击与解控","trigger":"承受单次超过自身气血安全阈值的尖峰直接伤害时","mechanism":"气海自动吞纳一部分致命尖峰伤害转入“缓伤池”，改为在后续数个 TU 跳字内温和分期结算；期间若获得治疗、护盾或完成调息，可冲抵部分未结算缓伤。","synergy":"彻底改变重装前排容易被高阶法术/暴击秒杀的痛点，与清流持续润泽治疗形成黄金搭档。","guardrail":"战斗结束时残余缓伤最多扣至保底不致死生命线，不可与无敌状态无限套娃。"},
  {"id":"af_adaptive_film","name":"潮退同源膜","dim":"barrier","track":"mp","tier":"高阶机制","timing":"受击与解控","trigger":"遭受冰、酸、毒、雷、火等元素或自然侵蚀直接伤害结算后","mechanism":"灵台随受击属性自动退潮覆上一层对应元素的适应性抗性膜，显著减免短时间窗内后续同类元素的连环轰炸；若受异种元素攻击则覆膜随潮转向。","synergy":"针对龙息连喷、元素法阵集火与多法师遭遇战提供极高适应力，覆盖全元素标签。","guardrail":"首段触发受击本身按原抗性正常结算，同源膜仅保护后续追击，鼓励战中博弈。"},
  {"id":"af_curvature_veil","name":"星海偏折幕","dim":"barrier","track":"mp","tier":"高阶机制","timing":"常驻与水位","trigger":"当前魔力处于充盈水位期间（纯被动常驻），遭受远距离投射或力场冲击时","mechanism":"周身张开微曲率灵幕，对跨越远距离格数袭来的箭矢、投射法术与力场束产生偏折干扰，拉高敌方远射擦偏率并削减力场直伤。","synergy":"保护后排脆皮大法师免遭敌方弓手齐射秒杀，但被刺客贴身切入时偏折幕失效，反制关系鲜明。","guardrail":"近身相邻格攻击完全绕过偏折幕，促使法师仍需关注走位与前排保护。"},
  {"id":"af_momentum_deflect","name":"卸劲化柔","dim":"barrier","track":"aura","tier":"进阶机制","timing":"激发与维持","trigger":"斗气激活期间每次通过主动移动或身法技改变所在网格后","mechanism":"按实际移动轨迹积蓄“游身卸劲层”，在下次受到挥砍、穿刺或钝击直接伤害时自动消耗层数化消冲击，避免与重甲固定格挡同质化。","synergy":"专为不穿重盾的敏系剑客、游侠设计——动起来就是最好的防御，停步站桩则层数消退。","guardrail":"与「不动如山」站桩类词条天然互斥，鲜明区分“游走敏坦”与“不动重坦”两条路线。"},
  {"id":"af_graze_impact","name":"擦伤成实","dim":"delivery","track":"dual","tier":"高阶机制","timing":"出手与检定","trigger":"角色既有法术或武技执行真实攻击检定（attack roll），结果仅差微弱点数未达目标 AC 时","mechanism":"将原本完全落空（Miss）的擦边检定转化为“余波擦伤”，仍可造成保底气劲/灵波伤害并维持连段不断档（不触发暴击与重度控制附效）。","synergy":"大幅改善面对高 AC 传奇首领时的连续未命中挫败感，无论法术投射还是重武挥砍皆可受益。","guardrail":"天然大失败（骰出极低值）不触发擦伤保底，保留 D20 检定的基本戏剧张力。"},
  {"id":"af_mirror_reroll","name":"心镜校准","dim":"delivery","track":"mp","tier":"高阶机制","timing":"出手与检定","trigger":"当前魔力充盈期间，角色法术攻击检定或自身关键心智豁免掷出天然极低骰点时自动响应","mechanism":"灵台心镜自动映照纠偏，允许对该次极低骰点执行一次重投校准，随后心镜进入短暂冷却。","synergy":"高耗能单发大法术构筑的定心丸，防止蓄谋已久的决胜一击因极端低骰彻底泡汤。","guardrail":"每次触发设有明确 TU 冷却窗，不可与其它重骰效果对同一颗骰子重复重投。"},
  {"id":"af_candle_mark","name":"烛火余烬印","dim":"delivery","track":"mp","tier":"基础机制","timing":"出手与检定","trigger":"角色施放既有火系法术或单点法术命中敌方目标时自动挂印","mechanism":"在目标身上烙下短暂“烛心火印”；持续期内目标若再次受到火属性伤害、暴击或破盾打击，火印轰然引燃，对目标及紧邻敌方造成余烬溅射。","synergy":"既可自家火法连珠引爆，也可与修炼「内炉诀」的火系前排队友打出跨角色火印连携！","guardrail":"同一目标同时只存一枚火印，引爆后需重新挂印，防止多段火雨瞬间指数级叠爆。"},
  {"id":"af_element_attune","name":"周天器脉附灵","dim":"delivery","track":"aura","tier":"化境法则","timing":"激发与维持","trigger":"斗气激活期间施放主动武技（含佩戴附魔武器或纯物理耗能武技）时","mechanism":"周天真气自动贯通手中兵器的元素铭文；若使用纯物理耗能武技，亦自动引动周天六炁附着元素气劲，并优先选取目标抗性较薄弱的一相流转显化。","synergy":"彻底解决原版元素武技专长“全库仅极少数原生技能可触发”的死结，让百兵武者皆可化身元素剑圣。","guardrail":"按每根命令对每目标限附灵结算一次，不与召唤物或持续流血二次嵌套。"},
  {"id":"af_prism_ricochet","name":"贯体分流","dim":"delivery","track":"mp","tier":"进阶机制","timing":"出手与检定","trigger":"单体投射法术（ProjectileSpell）直接击败目标，或命中处于满血状态的敌方先头单位时","mechanism":"未耗尽的投射灵光自动折射分流，向目标身后扇区或邻近另一名敌方单位追击一道次级弹道，且发射轨迹忽略友军遮挡。","synergy":"赋予单点射线/飞弹法术优秀的清杂与开团消耗能力，与清流、定序投射流高度契合。","guardrail":"每根投射命令最多分流折射一次，次级弹道不再继续分裂。"},
  {"id":"af_sunder_momentum","name":"破绽贯劲","dim":"delivery","track":"aura","tier":"进阶机制","timing":"出手与检定","trigger":"对同一名敌方目标连续命中主动挥砍、钝击或穿刺武技时","mechanism":"逐层震松目标的架势与护盾结构，对定量护盾造成额外崩解压力，并在叠满破绽后令下一记重武技穿透敌方固定格挡减免。","synergy":"重装双手武者攻坚高防铁罐头精英与持盾首领的核心破甲手段。","guardrail":"切换攻击目标或长时间未追击时破绽层数自然消退，鼓励专注攻坚。"},
  {"id":"af_turtle_pulse","name":"龟息不断脉","dim":"control","track":"aura","tier":"高阶机制","timing":"受击与解控","trigger":"斗气已激活状态下不幸被睡眠、麻痹、冰封、眩晕等硬控命中时","mechanism":"激发态不再强制溃散断气，而是自动转入“龟息潜藏”：受控期间冻结维持时钟（不扣维持费、外放增伤暂隐，但护体抗控词条继续守御），解除控制瞬间零动作无缝恢复全盛激发！","synergy":"彻底根治原版“抗控功法一旦没防住硬控就断气、醒来还要重交开启费和行动点”的体验悖论。","guardrail":"主动倒地濒死（HP 归零）或离场时仍正常终止激发状态。"},
  {"id":"af_tide_cleanse","name":"逆潮自解","dim":"control","track":"mp","tier":"高阶机制","timing":"受击与解控","trigger":"自身陷入石化前兆、时间迟滞、冰封、定身或麻痹束缚，于受控结算或轮到时序节点时自动触发","mechanism":"【纯被动·受控自动冲脉】无需任何主动技能按键——只要当前魔力高于安全底线，灵台便自动卷起逆潮冲刷经脉（自动扣除一笔魔力并进入被动冷却），将该深层硬控直接降级为短暂失衡或削减残留时序；魔力不足则静默跳过。","synergy":"彻底规避被硬控后无法按键施法的死锁，全自动耗蓝化消致命控制，泛用度远高于窄标签豁免加点。","guardrail":"内置被动触发冷却窗，防止短时间内被密集控制抽干全部魔力。"},
  {"id":"af_delusion_reflect","name":"妄念反噬镜","dim":"control","track":"mp","tier":"进阶机制","timing":"受击与解控","trigger":"敌方对自身施加魅惑、幻术、恐吓、龙威或精神支配，且自身成功通过豁免检定时","mechanism":"定序心镜将敌方精神侵略原路折射回去，令施术者自身承受短暂心神反噬（动摇失准或暴露破绽），实现以心破心。","synergy":"专克敌方精神控场术士、夺心妖魔与恶龙威压，把防御豁免成功变成进攻号角。","guardrail":"对无心智构装体或免疫精神效果的首领改为反馈一层奥术冲击波，保证词条不落空。"},
  {"id":"af_furnace_thaw","name":"炉火融霜","dim":"control","track":"aura","tier":"进阶机制","timing":"激发与维持","trigger":"斗气激发每次到达维持跳字节点，或主动施放气血/火焰武技时","mechanism":"体内烘炉热浪周流全身，自动融解剥落身上附着的寒冷减速、霜冻、蛛网缠绕或浅层腐蚀毒素，同时稳固面对吐息烈焰时的体魄抵抗。","synergy":"前排冲阵武者面对冰法减速风筝阵与毒沼地形时的开路利器。","guardrail":"每次跳字按序净化一层轻中度异常，不直接秒解剧情级特殊诅咒。"},
  {"id":"af_stream_purify","name":"清流润生","dim":"control","track":"mp","tier":"进阶机制","timing":"出手与检定","trigger":"角色施放既有直接治疗、护盾或友方支援法术（含法杖/圣徽自带法术）时自动附带","mechanism":"法术灵光化作清流润泽友军，除即时恢复外额外留存跨拍缓回气机，并顺带冲刷目标身上的一项流血、灼烧或虚弱轻症。","synergy":"全面兼容装备主动治疗与辅助增益法术，使牧师、圣武士与辅助法师彻底告别“无直疗技能可触发”的窘境。","guardrail":"同一目标在短时序窗内重复受润泽时刷新持续期而不无限叠加回复跳字。"},
  {"id":"af_abyss_poise","name":"沉渊镇魄","dim":"control","track":"mp","tier":"进阶机制","timing":"常驻与水位","trigger":"当前魔力高于充盈水位线（纯被动常驻），且处于法术吟唱、结界维持或体魄受击检定时","mechanism":"【纯被动常驻】心神沉入深渊，大幅降低因受击造成的吟唱退条与专注中断风险，并在体魄抗毒、抗震荡检定中自动获得沉稳加持。","synergy":"近战法师与前排圣职者在混战中心稳持结界与护盾的被动定海神针。","guardrail":"若魔力跌破充盈水位线，沉渊加持自动暂歇，回蓝后自动恢复，无需手动开关。"},
  {"id":"af_gentle_slope","name":"缓坡深蓄","dim":"world","track":"mp","tier":"进阶机制","timing":"世界步与潜修","trigger":"大地图世界步日常修炼与潜修推进永久基础容量 B，且接近种族软阈值 S 时","mechanism":"柔化软阈值前的减速斜率、推迟过早衰减拐点，使漫长数年苦修的中后段依然保持醇厚顺畅的扩池吸收率。","synergy":"长线养成党与中后期突破种族潜力的首选养成词条，让“慢热深蓄派”拥有截然不同的成长曲线形态。","guardrail":"不篡改种族本身的最终天花板标尺，仅优化逼近软上限途中的转化顺滑度。"},
  {"id":"af_horizon_breach","name":"瀚海破壁","dim":"world","track":"dual","tier":"化境法则","timing":"世界步与潜修","trigger":"角色已练成永久容量 B 触及乃至超越当前种族阶段软上限 S（步入断崖超限区）后","mechanism":"在原本近乎凝固的断崖衰减区开辟一条“破壁细流”，允许凭借高阶潜修、天材地宝或生死历练继续向更高境界寸进凿壁。","synergy":"既能让早熟触顶的凡俗天骄挑战凡人极限，也能助大后期完全体长生种冲击神话瀚海。","guardrail":"破壁细流仍需真实投入漫长岁月与高阶潜修，绝不瞬间抹平早熟种与晚成高等种的血脉鸿沟。"},
  {"id":"af_battle_temper","name":"百战淬脉","dim":"world","track":"aura","tier":"进阶机制","timing":"世界步与潜修","trigger":"在野外/地下城完成真实凶险战斗（战中实际消耗显著比例斗气或承受实战创伤）后","mechanism":"战后调息结算时将沸腾战意直接淬炼为一笔额外永久容量训练投入（仍遵循软阈值曲线），并驱散安全区久坐带来的“久静气滞”衰减。","synergy":"鼓励以战养战！让积极下本冒险的武者成长显著快于在城镇旅店挂机空转的角色。","guardrail":"虐杀毫无威胁的低阶杂兵或切磋空挥不触发淬脉，杜绝刷低级怪漏洞。"},
  {"id":"af_fellow_resonance","name":"同修共鸣","dim":"world","track":"mp","tier":"高阶机制","timing":"世界步与潜修","trigger":"队伍在营地或据点设施执行 3 世界步潜修，且队内存在修习同源/互补功法的同伴或导师时","mechanism":"潜修触发同道论道共鸣：不仅主潜修者精进加速，随行同源伙伴亦能沾染一缕余韵熟练度，且野外简陋营地可获得近似低阶静室的安定度。","synergy":"强化小队 RPG 养成羁绊——师徒同行或法团共修时全队功法成型更为顺畅。","guardrail":"每次 15 世界步潜修周期仅触发一次共鸣，不叠加人海战术倍乘。"},
  {"id":"af_spring_march","name":"活水行云","dim":"world","track":"dual","tier":"基础机制","timing":"世界步与潜修","trigger":"大地图世界步探索行进与两场遭遇战之间的自然恢复阶段","mechanism":"气息如活水般随步伐自转，加快战间当前资源回充速率，并在跨日营地休整时顺带涤除轻度行军疲惫，显著降低频繁回城住店的经济与时间损耗。","synergy":"远征探索队、前期缺钱拓荒期与低回复种族的续航福音。","guardrail":"仅填充已练成真实池缺额，不虚增永久容量上限。"},
  {"id":"af_grand_overflow","name":"万流归宗","dim":"world","track":"dual","tier":"化境法则","timing":"世界步与潜修","trigger":"当前修习功法达到满级圆满后继续获取熟练度，或同轨横向转修其他流派功法时","mechanism":"满级后溢出的每一分感悟熟练度均化作“化境余韵”持续助推永久容量扩充（与人类悟性天赋完美叠乘）；且换修新功法时经脉圆融、大幅缩减调息磨合期。","synergy":"彻底解决“功法几周练满后熟练度扩展系统在余下数年归零”的断档问题，支撑百变宗师路线。","guardrail":"每日化境余韵折算设有合理封顶，保持漫长岁月养成主基调。"},
  {"id":"af_furnace_overdrive","name":"焚脉超载","dim":"keystone","track":"aura","tier":"双刃法则","timing":"激发与维持","trigger":"斗气激发持续运转跨过初始热身拍数后自动升温进入超载态（共用唯一斗气激发，无额外主动技）","mechanism":"【自动升温收益】内炉随激发持续拍数自动沸腾，获得烈焰高阶抗性，近战与火系武技自动附带狂暴破甲与灼脉冲击；【双刃代价】维持消耗亦随升温拍数逐跳递增，关闭激发后自动散气平复。","synergy":"越战越狂暴的熔炉法则！短战速决零负担，首领持久战则迎来狂澜爆发峰值。","guardrail":"仅复用既有唯一「斗气激发」状态时钟，不向技能栏额外塞入二段主动开关。"},
  {"id":"af_immovable_peak","name":"不动如山","dim":"keystone","track":"aura","tier":"双刃法则","timing":"激发与维持","trigger":"修习并激活本法则期间","mechanism":"【代价】主动冲刺与单回合常规移动格距受限；【收益】每在当前网格多驻守一拍便叠厚一层“山岳沉势”，逐级放大护盾生成量、护骨减免与周身威慑半径。","synergy":"矮人盾卫与半巨人泰坦的终极形态——化身战场上不可逾越的移动要塞。","guardrail":"使用传送或战前布阵选位不受影响，移动后沉势层数平滑回落而非瞬间清零。"},
  {"id":"af_void_cataclysm","name":"寂灭归墟","dim":"keystone","track":"mp","tier":"双刃法则","timing":"常驻与水位","trigger":"将包含本法则的冥想法设为主修期间全程常驻被动生效（无任何战斗内姿态开关或主动技）","mechanism":"【纯被动·常驻双刃契约】主修期间常驻冻结自身战斗内自然魔力回转，且不再享受小法术减费节流；作为交换，角色施放的一切高耗能大奥术常驻自动获得作用格局扩张，并自动洞穿敌方一档魔法/力场抗性。","synergy":"大后期完全体金精灵/罗丝卓尔仗着浩瀚魔力池挥霍倾泻毁天灭地禁咒的终极被动法则。","guardrail":"因全程被动常驻、不可战中开关规避代价，浅蓝池角色盲目主修极易数发见底，形成天然修为门槛。"},
  {"id":"af_grand_cycle","name":"生生大周天","dim":"keystone","track":"dual","tier":"化境法则","timing":"激发与维持","trigger":"同时修习高阶冥想与斗气，且战斗中处于双轨协同运转态时","mechanism":"贯通灵台与丹田任督二脉：施放武技时可按契约调动充沛魔力化作护体剑罡，施放法术时亦可借沸腾斗气稳固吟唱并附带贯体气劲，实现双池联防联攻。","synergy":"双修流派的终极毕业拼图，让平衡型种族（人类、半精灵、金龙裔、吉斯洋基）走出独一无二的宗师之路。","guardrail":"跨池调动遵循单向折算损耗且受每轮吞吐上限约束，防止单一超大池无损吞并全部职业职能。"},
  {"id":"af_decree_lock","name":"言出法随","dim":"keystone","track":"mp","tier":"化境法则","timing":"出手与检定","trigger":"被动计数：战斗中依次施放不同形态/属性的既有法术蓄满「定序法印」后自动触发","mechanism":"下一发单点控制或核心奥术投射激发“言出法随”：无视掩体偏折与闪避微差锁定目标，或迫使目标在对抗豁免中承受严峻心神压制。","synergy":"鼓励法师丰富法术书配招（冰火心奥轮转）而非从头到尾复读单一法术。","guardrail":"法印蓄满需真实轮换多类法术，触发后清空重蓄，节奏清晰可控。"},
  {"id":"af_dying_spark","name":"残烛燃魂","dim":"keystone","track":"dual","tier":"双刃法则","timing":"受击与解控","trigger":"战斗中自身生命值跌入濒危红线，或护身重盾遭强敌一击轰碎的绝境瞬间（每战限一次）","mechanism":"【绝境爆发】短暂冲破当前年龄/成长度桎梏（尚处幼年弱势期的长生高等种可借此在生死关头短暂绽放一丝成年血脉威能；凡俗种则燃尽潜能回涌一截急救资源与先手时序）；【代价】战后进入数个世界步的虚弱温养期。","synergy":"完美呼应“幼年高等种平时弱小蛰伏、绝境偶露峥嵘”的王道叙事体验！","guardrail":"战后虚弱期需营地/旅店休整平复，防止故意卖血每战白嫖血脉觉醒。"}
],
"harmony_resonance":{"name":"心气相通 · 双修里程碑被动共鸣","execution_mode":"100% 纯被动境界共鸣（零主动技能、零姿态开关、不占用功法词条槽）","gates":[{"id":"depth_gate","name":"双池修为底蕴门槛","rule":"冥想永久容量 B_MP 与斗气永久容量 B_斗气 须同时跨过对应重数的修为门槛档（仅凭初始种子或单池虚高无法点亮）。"},{"id":"balance_band","name":"心气动态和谐带","rule":"比较双轨相对各自标尺的有效修为比：两轨并进处于和谐容差带内时激活完整重数；若某一轨长期荒废导致悬殊失衡，自动柔性降阶为「偏盛态」（不扣减单轨原有收益，仅挂起高阶共鸣）。"},{"id":"method_pair_gate","name":"双法领悟阶位呼应","rule":"主修冥想法与斗气法均需达到对应品阶/领悟门槛，杜绝副槽塞入未入门白板功法凑数白嫖；换法调息期间暂挂，调息圆满自动复原。"}],"tiers":[{"tier":1,"title":"第一重 · 心气初交（潜修余泽）","phase":"前中期入门双修里程碑","pain_point":"解决 15 世界步共享潜修槽“选冥想就耽误斗气”的机会成本撕裂","world_passive":"营地或据点执行 3 世界步潜修主修任一轨时，另一轨自动借心气交感汲取一缕「伴生余泽」（被动获得部分比例的潜修训练投入与熟练感悟，仍严格经软阈值曲线结算）；世界步战间恢复时，充盈度更高的一池自动温和滋养干涸较重的一池。","combat_passive":"双池均未见底时，角色面对精神与体魄复合冲击时心神初定，消除双修起步期的脆弱感。"},{"tier":2,"title":"第二重 · 神气相扶（灵肉互固）","phase":"中期成型双修里程碑","pain_point":"解决魔武角色贴脸施法易被退条打断、前排激发维持易受异常干扰的生存痛点","world_passive":"跨日营地休整时心气自发周流，加快旅途疲劳与轻度经脉燥郁的消散。","combat_passive":"【气托神凝】处于「斗气激发」期间，丹田气机自动托举灵台，显著压低近战受击导致的法术吟唱退条与专注中断风险；【神守气脉】当前魔力处于充盈水位期间，斗气每次维持跳字自动顺带平复一层轻度流血或失衡动摇。"},{"tier":3,"title":"第三重 · 阴阳流转（招法相生）","phase":"中后期精深双修里程碑","pain_point":"解决法术与武技各自为战、缺乏交替出手化学反应的节奏痛点","world_passive":"同轨或异轨换法后的经脉调息磨合负担显著减轻，支持根据战局灵活微调魔武配比。","combat_passive":"【以武催法】既有武技命中敌方时，自动在灵台凝成一层短暂「武意灵韵」，令下一记既有法术恢复时序更顺滑并附带破防震荡；【以法养武】既有法术完成结算后，奥术余波自动缠绕兵刃化作一层「法相锋芒」，令下一记既有武技裹挟同源元素气芒并缓释体力紧迫感（两相交替消耗、互不自举叠层）。"},{"tier":4,"title":"第四重 · 心气合一（混元法相）","phase":"大后期宗师双修里程碑","pain_point":"赋予均衡/混血种族对抗极端偏科长生巨擘（12–15× 单池）的顶层质变资本","world_passive":"双轨圆满后溢出的「化境余韵」可双向互济——先触及软上限的一轨可将部分满级感悟导流滋养尚在成长期的另一轨。","combat_passive":"根据当前装备的「冥想法母题 × 斗气法母题」，无需任何手动开关，全自动在四大终极【混元法相】中映射显化唯一本命相性（详见下方 8×8 混元配对矩阵）。"}],"primal_aspects":{"judgement_blade":{"name":"混元·裁决剑罡相","tag":"攻伐破阵相","pairing_rule":"攻伐/控场/万法冥想 × 抢拍/破甲/周天斗气","mechanism":"【纯被动常驻】法术印记与武技破绽彻底贯通：法术挂上的心印/烛印可被后续武技直接斩爆并连带震碎目标护盾架势；武技撕开的破甲裂口亦自动牵引后续单点/投射法术贯体追击，形成极高威胁的单点与小范围歼灭链。"},"adamant_bastion":{"name":"混元·不动金刚相","tag":"灵肉壁垒相","pairing_rule":"叠障/星穹冥想 × 壁垒/盘桩斗气","mechanism":"【纯被动常驻】灵障与气盾同源共生：法术多层薄壁与武技山海气盾叠合互护，任一护盾存续期间共享独立护骨减免；且气海「海纳缓伤池」在魔力充盈时随每次施法自动消融一截积压缓伤，铸就不灭魔武重坦。"},"eternal_spring":{"name":"混元·生生济世相","tag":"永动支援相","pairing_rule":"活水/潮汐冥想 × 绵息/游身斗气","mechanism":"【纯被动常驻】周转与净化三位一体：移动卸劲或战斗调息（resting）在回补体力斗气的同时自动润泽灵台魔力；角色施放的支援/治疗/护盾法术清流余波自动扩散抚平近身友军的体力疲敝与轻度迟缓。"},"starfire_cataclysm":{"name":"混元·焚星狂澜相","tag":"超载坍缩相","pairing_rule":"烛火/星穹冥想 × 熔炉升温斗气","mechanism":"【纯被动常驻】以灵泉驾驭狂澜：当斗气随持续拍数自动升温进入「焚脉超载」时，充沛魔力自动充当灵台冷却剂，平抑超载维持消耗斜率；同时超载状态下的重击与高耗奥术自动交融迸发星火引力冲击。"}}}
}
```

附件 identityData 的 v18 系数。行形状为 [种族, 亚种, 阶段基准, profile, 种族百分数双轨, 亚种百分数双轨, [[阶段, 最低年龄/G, MP%, 斗气%],…]]。

```json
[
  ["dragonborn","black_dragonborn","growth","dragonborn_growth",[105,135],[52,150],[["child",0,55,55],["adult",15,115,120]]],
  ["dragonborn","blue_dragonborn","growth","dragonborn_growth",[105,135],[135,68],[["child",0,55,55],["adult",15,115,120]]],
  ["dragonborn","brass_dragonborn","growth","dragonborn_growth",[105,135],[112,76],[["child",0,55,55],["adult",15,115,120]]],
  ["dragonborn","bronze_dragonborn","growth","dragonborn_growth",[105,135],[68,138],[["child",0,55,55],["adult",15,115,120]]],
  ["dragonborn","copper_dragonborn","growth","dragonborn_growth",[105,135],[120,72],[["child",0,55,55],["adult",15,115,120]]],
  ["dragonborn","gold_dragonborn","growth","dragonborn_growth",[105,135],[98,98],[["child",0,55,55],["adult",15,115,120]]],
  ["dragonborn","green_dragonborn","growth","dragonborn_growth",[105,135],[128,65],[["child",0,55,55],["adult",15,115,120]]],
  ["dragonborn","red_dragonborn","growth","dragonborn_growth",[105,135],[55,165],[["child",0,55,55],["adult",15,115,120]]],
  ["dragonborn","silver_dragonborn","growth","dragonborn_growth",[105,135],[145,62],[["child",0,55,55],["adult",15,115,120]]],
  ["dragonborn","white_dragonborn","growth","dragonborn_growth",[105,135],[28,188],[["child",0,55,55],["adult",15,115,120]]],
  ["drow","lolth_sworn_drow","growth","drow_growth",[230,65],[250,50],[["child",0,28,45],["teen",20,70,80],["young_adult",80,145,125],["adult",100,230,170]]],
  ["drow","seldarine_drow","growth","drow_growth",[230,65],[180,135],[["child",0,28,45],["teen",20,70,80],["young_adult",80,145,125],["adult",100,230,170]]],
  ["dwarf","duergar","growth","duergar_growth",[42,250],[138,180],[["child",0,40,30],["young_adult",35,105,110],["adult",50,170,200]]],
  ["dwarf","gold_dwarf","growth","gold_dwarf_growth",[42,250],[68,230],[["child",0,45,28],["young_adult",35,100,115],["adult",50,150,215]]],
  ["dwarf","shield_dwarf","growth","shield_dwarf_growth",[42,250],[26,275],[["child",0,45,28],["young_adult",35,95,120],["adult",50,140,225]]],
  ["elf","gold_elf","growth","gold_elf_growth",[250,42],[300,36],[["child",0,22,35],["teen",50,60,65],["young_adult",150,130,100],["adult",300,245,135],["full_potential",600,400,165]]],
  ["elf","high_elf","growth","high_elf_growth",[250,42],[245,42],[["child",0,28,40],["teen",20,70,70],["young_adult",80,140,105],["adult",100,230,135]]],
  ["elf","wood_elf","growth","wood_elf_growth",[250,42],[155,125],[["child",0,35,52],["teen",20,75,90],["young_adult",80,135,135],["adult",100,200,180]]],
  ["githyanki","standard_githyanki","age","githyanki_age_profile",[95,95],[95,95],[["child",0,40,35],["teen",12,75,75],["young_adult",16,100,100],["adult",18,118,118],["middle_age",40,148,132],["old",65,182,92],["venerable",85,210,65]]],
  ["half_elf","drow_half_elf","growth","drow_half_elf_growth",[125,95],[130,78],[["child",0,60,60],["young_adult",18,110,110],["adult",20,145,135]]],
  ["half_elf","high_half_elf","growth","high_half_elf_growth",[125,95],[125,72],[["child",0,60,60],["young_adult",18,110,110],["adult",20,145,135]]],
  ["half_elf","wood_half_elf","growth","wood_half_elf_growth",[125,95],[82,125],[["child",0,60,60],["young_adult",18,110,110],["adult",20,140,145]]],
  ["half_orc","rabbit_half_orc","age","half_orc_age_profile",[55,165],[78,125],[["child",0,35,40],["teen",12,65,80],["young_adult",16,95,105],["adult",18,115,125],["middle_age",35,145,150],["old",55,180,90],["venerable",70,210,60]]],
  ["half_orc","cat_half_orc","age","half_orc_age_profile",[55,165],[82,132],[["child",0,35,40],["teen",12,65,80],["young_adult",16,95,105],["adult",18,115,125],["middle_age",35,145,150],["old",55,180,90],["venerable",70,210,60]]],
  ["half_orc","wolf_half_orc","age","half_orc_age_profile",[55,165],[62,155],[["child",0,35,40],["teen",12,65,80],["young_adult",16,95,105],["adult",18,115,125],["middle_age",35,145,150],["old",55,180,90],["venerable",70,210,60]]],
  ["half_orc","fox_half_orc","age","half_orc_age_profile",[55,165],[135,78],[["child",0,35,40],["teen",12,65,80],["young_adult",16,95,105],["adult",18,115,125],["middle_age",35,145,150],["old",55,180,90],["venerable",70,210,60]]],
  ["half_orc","tiger_half_orc","age","half_orc_age_profile",[55,165],[40,180],[["child",0,35,40],["teen",12,65,80],["young_adult",16,95,105],["adult",18,115,125],["middle_age",35,145,150],["old",55,180,90],["venerable",70,210,60]]],
  ["half_orc","bear_half_orc","age","half_orc_age_profile",[55,165],[32,190],[["child",0,35,40],["teen",12,65,80],["young_adult",16,95,105],["adult",18,115,125],["middle_age",35,145,150],["old",55,180,90],["venerable",70,210,60]]],
  ["half_orc","bull_half_orc","age","half_orc_age_profile",[55,165],[25,200],[["child",0,35,40],["teen",12,65,80],["young_adult",16,95,105],["adult",18,115,125],["middle_age",35,145,150],["old",55,180,90],["venerable",70,210,60]]],
  ["half_orc","boar_half_orc","age","half_orc_age_profile",[55,165],[50,170],[["child",0,35,40],["teen",12,65,80],["young_adult",16,95,105],["adult",18,115,125],["middle_age",35,145,150],["old",55,180,90],["venerable",70,210,60]]],
  ["halfling","lightfoot_halfling","age","halfling_age_profile",[95,50],[108,38],[["child",0,40,35],["teen",13,75,70],["young_adult",18,100,100],["adult",20,125,120],["middle_age",50,155,130],["old",100,190,90],["venerable",130,225,60]]],
  ["halfling","strongheart_halfling","age","halfling_age_profile",[95,50],[78,95],[["child",0,40,35],["teen",13,75,70],["young_adult",18,100,100],["adult",20,125,120],["middle_age",50,155,130],["old",100,190,90],["venerable",130,225,60]]],
  ["human","common_human","age","human_age_profile",[100,100],[100,100],[["child",0,40,35],["teen",13,75,75],["young_adult",16,100,100],["adult",20,125,125],["middle_age",40,155,140],["old",60,190,95],["venerable",75,225,65]]],
  ["tiefling","asmodeus_tiefling","growth","tiefling_growth",[135,75],[132,68],[["child",0,55,55],["adult",18,115,115]]],
  ["tiefling","mephistopheles_tiefling","growth","tiefling_growth",[135,75],[152,45],[["child",0,55,55],["adult",18,115,115]]],
  ["tiefling","zariel_tiefling","growth","tiefling_growth",[135,75],[58,152],[["child",0,55,55],["adult",18,115,115]]],
  ["half_giant","standard_half_giant","growth","half_giant_growth",[25,380],[25,380],[["child",0,40,18],["early_growth",100,65,55],["adolescent_growth",160,95,115],["mature_growth",220,130,195],["late_growth",260,165,290],["complete_growth",300,200,400]]],
  ["orc","rabbit_orc","age","orc_age_profile",[38,195],[65,135],[["child",0,35,45],["teen",10,65,85],["young_adult",13,95,110],["adult",15,110,130],["middle_age",30,140,160],["old",45,175,90],["venerable",55,205,55]]],
  ["orc","cat_orc","age","orc_age_profile",[38,195],[72,145],[["child",0,35,45],["teen",10,65,85],["young_adult",13,95,110],["adult",15,110,130],["middle_age",30,140,160],["old",45,175,90],["venerable",55,205,55]]],
  ["orc","wolf_orc","age","orc_age_profile",[38,195],[50,175],[["child",0,35,45],["teen",10,65,85],["young_adult",13,95,110],["adult",15,110,130],["middle_age",30,140,160],["old",45,175,90],["venerable",55,205,55]]],
  ["orc","fox_orc","age","orc_age_profile",[38,195],[130,75],[["child",0,35,45],["teen",10,65,85],["young_adult",13,95,110],["adult",15,110,130],["middle_age",30,140,160],["old",45,175,90],["venerable",55,205,55]]],
  ["orc","tiger_orc","age","orc_age_profile",[38,195],[30,200],[["child",0,35,45],["teen",10,65,85],["young_adult",13,95,110],["adult",15,110,130],["middle_age",30,140,160],["old",45,175,90],["venerable",55,205,55]]],
  ["orc","bear_orc","age","orc_age_profile",[38,195],[24,208],[["child",0,35,45],["teen",10,65,85],["young_adult",13,95,110],["adult",15,110,130],["middle_age",30,140,160],["old",45,175,90],["venerable",55,205,55]]],
  ["orc","bull_orc","age","orc_age_profile",[38,195],[18,215],[["child",0,35,45],["teen",10,65,85],["young_adult",13,95,110],["adult",15,110,130],["middle_age",30,140,160],["old",45,175,90],["venerable",55,205,55]]],
  ["orc","boar_orc","age","orc_age_profile",[38,195],[38,190],[["child",0,35,45],["teen",10,65,85],["young_adult",13,95,110],["adult",15,110,130],["middle_age",30,140,160],["old",45,175,90],["venerable",55,205,55]]]
]
```

附件第 14 节拟议 C# 结构。

```csharp
// 冥想与斗气_六维三次方容器与B1自由拓印槽方案_v18_7.html:1215–1252（提案）
public sealed record LearnedMethodRecord(
  string MethodId,
  int Level,                    // 0..5 独立保存，切书绝不清零或覆盖
  int MasteryQuarterPoints,     // 1/4 熟练点整数核算
  string?[] CustomSlotAffixIds  // [0]=null(读锁死本命), [1..3]=覆写词条ID(null回退原配)
);

public sealed record PracticeTrackState(
  string? ActiveMethodId,
  int BaseCapacityB,
  BigInteger PendingInputFemto, // 1e-15 定点未完成投入 I（仅六维/阶段变S时重标定）
  int PricedThresholdSp,
  BigInteger StepRemainderFemto,
  int AttunementRemainingSteps  // 换法经脉调息步数：>0 时暂挂第2~4自由槽与高阶共鸣
);

public sealed class CharacterPracticeBook {
  public Dictionary<string, LearnedMethodRecord> LearnedMethods { get; init; } = new();
  public HashSet<string> ComprehendedAffixIds { get; init; } = new(); // 5级圆满拓印 + 奇遇心印
}
```

```csharp
// 冥想与斗气_六维三次方容器与B1自由拓印槽方案_v18_7.html:1215–1252（提案）
public sealed record BattlePracticeAffixRuntime(
  string? ActiveMeditationId, string? ActiveAuraId,
  bool MeditationAttuning, bool AuraAttuning,
  IReadOnlyList<string> EffectiveAffixIds, // 调息中仅含槽0本命，就绪后合并槽0..3且全局去重
  bool ManaAboveWaterline, bool AuraActive,
  bool AuraSuppressedByControl, int FurnaceHeatTicks,
  int HarmonyResonanceTier, string? ManifestedPrimalAspect,
  int StaggeredDamagePool, int StationaryStacks,
  Dictionary<string, int> AffixCooldownUntilTu,
  HashSet<(long RootCmdId, int TargetId, string AffixId)> TriggerLedger
);
```
