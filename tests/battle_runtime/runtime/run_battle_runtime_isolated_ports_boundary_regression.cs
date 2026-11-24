using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Godot;

public partial class run_battle_runtime_isolated_ports_boundary_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        try
        {
            TestIsolatedAndExecutionServicesHoldNoDirectHubReferences();
            TestModuleBorrowerSetContainsOnlyPureBridgesAndTearsDownCleanly();
            TestPhysicalRuntimeDirectoriesAlignWithLayerRulesAndEmptyBaseline();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }

        RequestTestExit(_test.Finish("Battle runtime isolated ports boundary regression"));
    }

    private void TestIsolatedAndExecutionServicesHoldNoDirectHubReferences()
    {
        Type hubType = typeof(BattleRuntimeModule);
        Type weakHubType = typeof(WeakReference<BattleRuntimeModule>);
        Type borrowerBase = typeof(BattleRuntimeModuleBorrower);

        Type[] isolatedAndExecutionTypes =
        {
            // execution (battle_skill_execution)
            typeof(BattleSkillExecutionOrchestrator),
            typeof(BattleChainDamageService),
            typeof(BattleRandomChainSkillService),
            typeof(BattleNineEchoFinalHammerResolver),
            // preview
            typeof(BattleCommandPreviewService),
            typeof(BattleSkillPreviewService),
            // timeline
            typeof(BattleTimelineDriver),
            typeof(BattleCastingTimeService),
            typeof(BattleRuntimeSkillTurnResolver),
            typeof(BattleDelayedAreaEffectSystem),
            typeof(BattleObjectiveEvaluationService),
            // ground
            typeof(BattleGroundEffectService),
            typeof(BattleGroundEffectCoordService),
            typeof(BattleGroundRelocationService),
            typeof(BattleGroundSkillValidationService),
            // movement
            typeof(BattleMovementService),
            typeof(BattleMovementCommandService),
            typeof(BattleChargeResolver),
            typeof(BattleConcealmentService),
            // ai
            typeof(BattleAiDecisionBindingService),
            // reactions
            typeof(BattleContingencySystem),
            typeof(BattleCounterattackSystem),
            typeof(BattleCounterattackQueryService),
            typeof(BattleImmediateWeaponAttackService),
            typeof(BattleWeaponAttackOutcomeCommitter),
            typeof(BattleAttackActionCoordinator),
            typeof(BattleEffectExecutionContextService),
            // barriers
            typeof(BattleBarrierService),
            typeof(BattleLayeredBarrierService),
            typeof(BattleBarrierOutcomeResolver),
            // equipment
            typeof(BattleEquipmentAbilityRuntimeService),
            typeof(BattleEquipmentRangedRuntimeService),
            typeof(BattleEquipmentTemporalRuntimeService),
            typeof(BattleEquipmentMovingAreaRuntimeService),
            typeof(BattleEquipmentMovingAreaActionResolver),
            typeof(BattleEquipmentCommandSupportRuntime),
            typeof(BattleChangeEquipmentResolver),
            // setup
            typeof(BattleSpawnPlacementService),
            typeof(BattleUnitFactory),
            // settlement
            typeof(BattleMetricsCollector),
            typeof(BattleMetricsReportService),
            typeof(BattleRatingSystem),
            typeof(BattleRuntimeLootResolver),
            // skills
            typeof(BattleSkillTargetValidationService),
            typeof(BattleSkillOutcomeCommitter),
            typeof(BattleSpecialSkillGateService),
            typeof(BattleSpecialSkillResolver),
            typeof(BattleRepeatAttackResolver),
            typeof(BattleMeteorSwarmResolver),
            typeof(BattleShieldService),
        };

        BindingFlags allDeclared =
            BindingFlags.Instance
            | BindingFlags.Static
            | BindingFlags.Public
            | BindingFlags.NonPublic
            | BindingFlags.DeclaredOnly;

        foreach (Type serviceType in isolatedAndExecutionTypes)
        {
            _test.False(
                borrowerBase.IsAssignableFrom(serviceType),
                $"{serviceType.Name} must not inherit from BattleRuntimeModuleBorrower."
            );

            foreach (FieldInfo field in serviceType.GetFields(allDeclared))
            {
                _test.False(
                    field.FieldType == hubType || field.FieldType == weakHubType,
                    $"{serviceType.Name}.{field.Name} must not hold a direct BattleRuntimeModule reference."
                );
            }

            foreach (ConstructorInfo ctor in serviceType.GetConstructors(allDeclared))
            {
                foreach (ParameterInfo parameter in ctor.GetParameters())
                {
                    _test.False(
                        parameter.ParameterType == hubType,
                        $"{serviceType.Name} constructor parameter '{parameter.Name}' must use a narrow runtime port instead of BattleRuntimeModule."
                    );
                }
            }

            foreach (MethodInfo method in serviceType.GetMethods(allDeclared))
            {
                foreach (ParameterInfo parameter in method.GetParameters())
                {
                    _test.False(
                        parameter.ParameterType == hubType,
                        $"{serviceType.Name}.{method.Name} parameter '{parameter.Name}' must use a narrow runtime port instead of BattleRuntimeModule."
                    );
                }
                _test.False(
                    method.ReturnType == hubType,
                    $"{serviceType.Name}.{method.Name} must not return BattleRuntimeModule."
                );
            }
        }
    }

    private void TestModuleBorrowerSetContainsOnlyPureBridgesAndTearsDownCleanly()
    {
        var runtime = new BattleRuntimeModule();
        try
        {
            runtime.setup();
            BattleRuntimeModuleBorrowerTopologySnapshot boundSnapshot =
                runtime._moduleBorrowers.CaptureTopology(runtime);
            _test.True(
                boundSnapshot.RegisteredCount >= 25,
                $"Expected full pure-bridge borrower set, got {boundSnapshot.RegisteredCount}."
            );
            _test.Eq(
                boundSnapshot.BoundCount,
                boundSnapshot.RegisteredCount,
                "Every bridge borrower must be bound after setup."
            );
            _test.Eq(
                boundSnapshot.ActiveDependencyCount,
                boundSnapshot.RegisteredCount,
                "Every bridge borrower must report exactly one active hub dependency while bound."
            );

            string[] borrowerNames = boundSnapshot.Signature.Split(
                '>',
                StringSplitOptions.RemoveEmptyEntries
            );
            foreach (string borrowerName in borrowerNames)
            {
                bool isPureBridge =
                    borrowerName.EndsWith("BridgeService", StringComparison.Ordinal)
                    || borrowerName == nameof(BattleRuntimeCounterattackWeaponAttackDefinitionProvider);
                _test.True(
                    isPureBridge,
                    $"BattleRuntimeModuleBorrowerSet must contain only pure composition bridges, found '{borrowerName}'."
                );
            }
        }
        finally
        {
            runtime.Dispose();
        }

        BattleRuntimeModuleBorrowerTopologySnapshot disposedSnapshot =
            runtime._moduleBorrowers.CaptureTopology(runtime);
        _test.Eq(disposedSnapshot.BoundCount, 0, "Dispose must unbind all bridge borrowers.");
        _test.Eq(
            disposedSnapshot.ActiveDependencyCount,
            0,
            "Dispose must clear all active hub dependencies across all bridge borrowers."
        );
    }

    private void TestPhysicalRuntimeDirectoriesAlignWithLayerRulesAndEmptyBaseline()
    {
        string repoRoot = ProjectSettings.GlobalizePath("res://");
        string runtimeRoot = Path.Combine(repoRoot, "scripts", "systems", "battle", "runtime");
        string[] looseCsFiles = Directory
            .GetFiles(runtimeRoot, "*.cs", SearchOption.TopDirectoryOnly)
            .Select(Path.GetFileName)
            .ToArray();
        _test.Eq(
            looseCsFiles.Length,
            0,
            $"No loose .cs files should remain at battle/runtime/ root; found: {string.Join(", ", looseCsFiles)}"
        );

        string[] expectedSubdirs =
        {
            "composition",
            "bridges",
            "contracts",
            "presentation_capture",
            "queries",
            "execution",
            "preview",
            "timeline",
            "ground",
            "movement",
            "ai",
            "reactions",
            "barriers",
            "equipment",
            "setup",
            "settlement",
            "skills",
        };
        foreach (string subdir in expectedSubdirs)
        {
            string fullPath = Path.Combine(runtimeRoot, subdir);
            _test.True(
                Directory.Exists(fullPath)
                    && Directory.GetFiles(fullPath, "*.cs", SearchOption.AllDirectories).Length > 0,
                $"Expected non-empty battle/runtime/{subdir}/ subdirectory."
            );
        }

        string rulesPath = Path.Combine(repoRoot, "tools", "architecture", "layer_rules.json");
        using JsonDocument rulesDoc = JsonDocument.Parse(File.ReadAllText(rulesPath));
        JsonElement pathMappings = rulesDoc.RootElement.GetProperty("pathMappings");
        bool hasRuntimeApplicationFallback = false;
        bool hasRuntimeIsolatedWildcard = false;
        foreach (JsonElement mapping in pathMappings.EnumerateArray())
        {
            string glob = mapping.GetProperty("glob").GetString() ?? "";
            string layer = mapping.GetProperty("layer").GetString() ?? "";
            if (glob.StartsWith("scripts/systems/battle/runtime/", StringComparison.Ordinal))
            {
                if (layer == "application")
                    hasRuntimeApplicationFallback = true;
                if (glob == "scripts/systems/battle/runtime/**/*.cs" && layer == "battle_runtime_isolated")
                    hasRuntimeIsolatedWildcard = true;
            }
        }
        _test.False(
            hasRuntimeApplicationFallback,
            "layer_rules.json must no longer map battle/runtime/ files into application."
        );
        _test.True(
            hasRuntimeIsolatedWildcard,
            "layer_rules.json must default scripts/systems/battle/runtime/**/*.cs to battle_runtime_isolated."
        );

        bool executionBlockedFromComposition = false;
        foreach (JsonElement rule in rulesDoc.RootElement.GetProperty("denyRules").EnumerateArray())
        {
            if (rule.GetProperty("id").GetString() != "battle-isolated-to-hub")
                continue;
            HashSet<string> fromLayers = rule
                .GetProperty("fromLayers")
                .EnumerateArray()
                .Select(item => item.GetString() ?? "")
                .ToHashSet(StringComparer.Ordinal);
            HashSet<string> toLayers = rule
                .GetProperty("toLayers")
                .EnumerateArray()
                .Select(item => item.GetString() ?? "")
                .ToHashSet(StringComparer.Ordinal);
            executionBlockedFromComposition =
                fromLayers.Contains("battle_runtime_isolated")
                && fromLayers.Contains("battle_skill_execution")
                && toLayers.Contains("composition");
        }
        _test.True(
            executionBlockedFromComposition,
            "battle-isolated-to-hub must forbid both battle_runtime_isolated and battle_skill_execution from referencing composition."
        );

        string baselinePath = Path.Combine(repoRoot, "tools", "architecture", "layer_baseline.json");
        using JsonDocument baselineDoc = JsonDocument.Parse(File.ReadAllText(baselinePath));
        int baselineCount = baselineDoc.RootElement.GetProperty("entries").GetArrayLength();
        _test.Eq(baselineCount, 0, "layer_baseline.json must remain empty.");
    }
}
