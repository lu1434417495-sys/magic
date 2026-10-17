using System;
using System.Collections.Generic;
using Godot;

public partial class run_equipment_save_modifier_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        try
        {
            TestExecutionCommitsBeforeGrantingAdvantage();
            TestExistingAdvantageAndImmunityDoNotConsume();
            TestPreviewUsesCanonicalAdvantageWithoutConsuming();
            TestAdvantageCancelsDisadvantageAndConsumes();
            TestFailedUsageCommitDoesNotGrantAdvantage();
            RequestTestExit(_test.Finish("Equipment save modifier regression"));
        }
        catch (Exception ex)
        {
            ConsoleProcessOutput.WriteFailure($"Equipment save modifier regression crashed: {ex}");
            RequestTestExit(_test.Finish("Equipment save modifier regression", 1));
        }
    }

    private void TestExecutionCommitsBeforeGrantingAdvantage()
    {
        var port = new FakeSaveModifierPort();
        BattleUnitState source = MakeUnit("enemy_source", "enemy");
        BattleUnitState target = MakeUnit("warned_target", "player");
        CombatEffectDefinition effect = MakeLightningSaveEffect();

        BattleSaveResult result = BattleSaveResolver.ResolveSaveResult(
            source,
            target,
            effect,
            BattleSaveContext.WithSaveRollOverrides(new[] { 2, 18 }, "lightning_spell")
                .WithEquipmentSaveModifierPorts(null, port, port, isPreview: false)
        );

        _test.Eq(result.AdvantageState.ToString(), "advantage", "Committed warning should grant advantage.");
        _test.Eq(result.NaturalRoll, 18, "Granted advantage should use the higher save roll.");
        _test.Eq(port.CommitCount, 1, "Execution should commit exactly one usage before rolling.");
        _test.True(
            HasValue(port.LastContext?.DamageTags, "lightning"),
            "Save modifier query should receive the effect damage tag."
        );
        _test.Eq(
            result.Sources.Count,
            1,
            "Applied equipment advantage should remain visible in canonical save sources."
        );
    }

    private void TestExistingAdvantageAndImmunityDoNotConsume()
    {
        var advantagePort = new FakeSaveModifierPort();
        BattleUnitState source = MakeUnit("enemy_source_advantage", "enemy");
        BattleUnitState advantageTarget = MakeUnit("already_advantaged_target", "player");
        advantageTarget.AddSaveAdvantageTagTyped("lightning_spell");

        BattleSaveResolver.ResolveSaveResult(
            source,
            advantageTarget,
            MakeLightningSaveEffect(),
            BattleSaveContext.WithSaveRollOverrides(new[] { 2, 18 })
                .WithEquipmentSaveModifierPorts(null, advantagePort, advantagePort, isPreview: false)
        );
        _test.Eq(advantagePort.QueryCount, 0, "An existing advantage should skip the warning query.");
        _test.Eq(advantagePort.CommitCount, 0, "An existing advantage must not consume usage.");

        var immunePort = new FakeSaveModifierPort();
        BattleUnitState immuneTarget = MakeUnit("immune_target", "player");
        immuneTarget.AddSaveImmunityTagTyped("lightning_spell");
        BattleSaveResult immune = BattleSaveResolver.ResolveSaveResult(
            source,
            immuneTarget,
            MakeLightningSaveEffect(),
            BattleSaveContext.WithSaveRollOverride(1)
                .WithEquipmentSaveModifierPorts(null, immunePort, immunePort, isPreview: false)
        );
        _test.True(immune.Immune, "Immunity should still short-circuit the save roll.");
        _test.Eq(immunePort.QueryCount, 0, "Immunity should skip the warning query.");
        _test.Eq(immunePort.CommitCount, 0, "Immunity must not consume usage.");
    }

    private void TestPreviewUsesCanonicalAdvantageWithoutConsuming()
    {
        var port = new FakeSaveModifierPort();
        BattleUnitState source = MakeUnit("preview_enemy", "enemy");
        BattleUnitState target = MakeUnit("preview_target", "player");
        CombatEffectDefinition effect = MakeLightningSaveEffect();

        BattleSaveProbabilityResult baseline =
            BattleSaveResolver.EstimateSaveSuccessProbabilityResult(source, target, effect);
        BattleSaveProbabilityResult preview =
            BattleSaveResolver.EstimateSaveSuccessProbabilityResult(
                source,
                target,
                effect,
                BattleSaveContext.ForSkill("lightning_spell")
                    .WithEquipmentSaveModifierPorts(null, port, null, isPreview: true)
            );

        _test.Eq(preview.AdvantageState.ToString(), "advantage", "Preview should expose warning advantage.");
        _test.True(
            preview.SuccessProbabilityBasisPoints > baseline.SuccessProbabilityBasisPoints,
            "Preview probability should use the same advantageous save branch as execution."
        );
        _test.Eq(port.CommitCount, 0, "Probability preview must remain read-only.");
    }

    private void TestAdvantageCancelsDisadvantageAndConsumes()
    {
        var port = new FakeSaveModifierPort();
        BattleUnitState source = MakeUnit("disadvantage_enemy", "enemy");
        BattleUnitState target = MakeUnit("disadvantaged_target", "player");
        target.AddSaveDisadvantageTagTyped("lightning_spell");

        BattleSaveResult result = BattleSaveResolver.ResolveSaveResult(
            source,
            target,
            MakeLightningSaveEffect(),
            BattleSaveContext.WithSaveRollOverrides(new[] { 2, 18 })
                .WithEquipmentSaveModifierPorts(null, port, port, isPreview: false)
        );

        _test.Eq(result.AdvantageState.ToString(), "normal", "Granted advantage should cancel disadvantage.");
        _test.Eq(port.CommitCount, 1, "Cancelling disadvantage is a marginal benefit and should consume usage.");
    }

    private void TestFailedUsageCommitDoesNotGrantAdvantage()
    {
        var port = new FakeSaveModifierPort { CommitSucceeds = false };
        BattleSaveResult result = BattleSaveResolver.ResolveSaveResult(
            MakeUnit("failed_commit_enemy", "enemy"),
            MakeUnit("failed_commit_target", "player"),
            MakeLightningSaveEffect(),
            BattleSaveContext.WithSaveRollOverrides(new[] { 2, 18 })
                .WithEquipmentSaveModifierPorts(null, port, port, isPreview: false)
        );

        _test.Eq(result.AdvantageState.ToString(), "normal", "A failed usage commit must not grant advantage.");
        _test.Eq(result.NaturalRoll, 2, "Without a committed warning the save should use one normal roll.");
        _test.Eq(port.CommitCount, 1, "Execution should attempt the atomic usage commit once.");
    }

    private static CombatEffectDefinition MakeLightningSaveEffect() =>
        TestSkillDefinitionProjection.BuildEffect(
            "damage",
            damageTag: "lightning",
            power: 10,
            saveDc: 15,
            saveAbility: "agility",
            saveTag: "lightning_spell",
            savePartialOnSuccess: true
        );

    private static BattleUnitState MakeUnit(StringName unitId, StringName factionId)
    {
        var unit = new BattleUnitState
        {
            unit_id = unitId,
            display_name = unitId.ToString(),
            faction_id = factionId,
            control_mode = "manual",
        }.WithCombatResourcesForTest(hp: 30, mp: 0, stamina: 20, ap: 2, isAlive: true);
        unit.attribute_snapshot.SetValue("agility", 10);
        return unit;
    }

    private static bool HasValue(IReadOnlyList<StringName> values, StringName expected)
    {
        foreach (StringName value in values ?? Array.Empty<StringName>())
            if (value == expected)
                return true;
        return false;
    }

    private sealed class FakeSaveModifierPort
        : IBattleEquipmentSaveModifierQuery,
          IBattleEquipmentSaveModifierSink
    {
        private readonly BattleEquipmentSaveModifierCandidate _candidate = new()
        {
            SourceKey = "warning_instance::warning_binding::lightning_warning",
            BindingId = "warning_binding",
            EquipmentInstanceId = "warning_instance",
            Definition = new EquipmentSaveModifierDefinition
            {
                ModifierId = "lightning_warning",
                RequiredDamageTags = new[] { new StringName("lightning") },
                SourceTeamFilter = "enemy",
                GrantAdvantage = true,
                UsagePeriod = EquipmentAbilityUsagePeriodKind.PerWorldDay,
                MaxUses = 1,
            },
        };

        internal int QueryCount { get; private set; }
        internal int CommitCount { get; private set; }
        internal BattleEquipmentSaveModifierContext LastContext { get; private set; }
        internal bool CommitSucceeds { get; init; } = true;

        public IReadOnlyList<BattleEquipmentSaveModifierCandidate> CollectSaveModifiers(
            BattleEquipmentSaveModifierContext context
        )
        {
            QueryCount += 1;
            LastContext = context;
            return new[] { _candidate };
        }

        public bool TryCommitSaveModifier(
            BattleEquipmentSaveModifierContext context,
            BattleEquipmentSaveModifierCandidate candidate
        )
        {
            CommitCount += 1;
            LastContext = context;
            return CommitSucceeds && ReferenceEquals(candidate, _candidate);
        }
    }
}
