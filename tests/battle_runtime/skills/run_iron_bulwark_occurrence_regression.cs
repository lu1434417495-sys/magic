using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_iron_bulwark_occurrence_regression : LifecycleTestSceneTree
{
    private static readonly StringName DoubleStrike = "warrior_double_strike";
    private static readonly StringName ComboStrike = "warrior_combo_strike";
    private static readonly StringName ChainLightning = "mage_chain_lightning";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestFixedRepeatUsesDistinctDefenseOccurrences();
            TestChainUsesDistinctDefenseOccurrences();
            TestUntilFailStopsWhenCoverCancelsFirstStage();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Iron Bulwark producer occurrence regression"));
    }

    private void TestFixedRepeatUsesDistinctDefenseOccurrences()
    {
        using var fixture = new IronBulwarkBattleFixture();
        BattleUnitState wearer = fixture.Equip(2);
        wearer.SetFacing(BattleFacing.East);
        BattleUnitState attacker = IronBulwarkBattleFixture.Unit("repeat_attacker", "enemy", new Vector2I(4, 3));
        fixture.Start(wearer, attacker);
        PrepareMeleeAttacker(attacker, DoubleStrike);
        CastEquipment(fixture, "equipment_iron_bulwark_raise_guard", wearer);
        var probe = InstallProbe(fixture);
        Activate(fixture, attacker);

        using BattleEventBatch batch = IssueKnownSkill(fixture, attacker, wearer, DoubleStrike);
        List<ObservedOccurrence> hits = probe.AttackOccurrences
            .Where(value => value.SkillId == DoubleStrike).ToList();
        _test.Eq(hits.Count, 2, "The production fixed-repeat command must resolve two real attack stages.");
        if (hits.Count != 2)
            return;
        AssertSameActionDistinctOccurrences(hits[0], hits[1], "Fixed repeat");
        _test.True(hits[0].DefenseReduction > 0,
            "The first fixed-repeat stage receives the prepared guard reduction.");
        _test.Eq(hits[1].DefenseReduction, 0,
            "The second fixed-repeat stage has a separate defense occurrence after the preparation was consumed.");
        _test.Eq(wearer.EquipmentDefenseState.Preparations.Count, 0,
            "One formal fixed-repeat command consumes the preparation exactly once.");
    }

    private void TestChainUsesDistinctDefenseOccurrences()
    {
        using var fixture = new IronBulwarkBattleFixture();
        BattleUnitState wearer = fixture.Equip(0, 1, 2, 3, 4, 5, 6, 7);
        wearer.SetFacing(BattleFacing.East);
        BattleUnitState ally = IronBulwarkBattleFixture.Unit("chain_ally", "player", new Vector2I(3, 4));
        BattleUnitState caster = IronBulwarkBattleFixture.Unit("chain_caster", "enemy", new Vector2I(6, 3));
        fixture.Start(new[] { wearer, ally }, new[] { caster });
        PrepareMage(caster);
        CastEquipment(fixture, "equipment_iron_bulwark_hold_ground", wearer);
        var probe = InstallProbe(fixture);
        Activate(fixture, caster);

        using BattleEventBatch batch = IssueKnownSkill(fixture, caster, wearer, ChainLightning);
        List<ObservedOccurrence> damageCalls = probe.DamageOccurrences
            .Where(value => value.SkillId == ChainLightning).ToList();
        _test.Eq(damageCalls.Count, 2,
            "The production chain command must resolve its primary target and adjacent ally hop.");
        if (damageCalls.Count != 2)
            return;
        AssertSameActionDistinctOccurrences(damageCalls[0], damageCalls[1], "Chain damage");
        _test.Eq(damageCalls[0].TargetUnitId, wearer.unit_id,
            "The first chain occurrence belongs to the selected primary target.");
        _test.Eq(damageCalls[1].TargetUnitId, ally.unit_id,
            "The second chain occurrence belongs to the actual adjacent hop.");
        _test.True(damageCalls[0].DefenseReduction > 0,
            "The primary chain occurrence consumes the prepared field reduction.");
        _test.Eq(damageCalls[1].DefenseReduction, 0,
            "The later hop keeps the ActionId but cannot reuse the consumed preparation.");
        _test.Eq(wearer.EquipmentDefenseState.Preparations.Count, 0,
            "One formal chain command consumes the preparation exactly once.");
    }

    private void TestUntilFailStopsWhenCoverCancelsFirstStage()
    {
        using var fixture = new IronBulwarkBattleFixture();
        BattleUnitState wearer = fixture.Equip(4);
        BattleUnitState ally = IronBulwarkBattleFixture.Unit("combo_cover_ally", "player", new Vector2I(4, 3));
        BattleUnitState attacker = IronBulwarkBattleFixture.Unit("combo_cover_attacker", "enemy", new Vector2I(5, 3));
        fixture.Start(new[] { wearer, ally }, new[] { attacker });
        PrepareMeleeAttacker(attacker, ComboStrike);
        CastEquipment(fixture, "equipment_iron_bulwark_cover", ally);
        var probe = InstallProbe(fixture);
        Activate(fixture, attacker);
        int hpBefore = ally.GetCurrentHp();

        using BattleEventBatch batch = IssueKnownSkill(fixture, attacker, ally, ComboStrike);
        List<ObservedOccurrence> stages = probe.AttackOccurrences
            .Where(value => value.SkillId == ComboStrike).ToList();
        _test.Eq(stages.Count, 1,
            "Current repeat-until-fail semantics stop naturally when cover converts the first confirmed hit to a miss.");
        if (stages.Count != 1)
            return;
        _test.False(stages[0].AttackSuccess,
            "The single observed combo stage is the cover-cancelled miss.");
        _test.Eq(ally.GetCurrentHp(), hpBefore,
            "The covered first combo stage deals no damage before the sequence stops.");
        _test.Eq(wearer.EquipmentDefenseState.Preparations.Count, 0,
            "Cover is consumed by that first real combo occurrence.");
    }

    private void AssertSameActionDistinctOccurrences(
        ObservedOccurrence first,
        ObservedOccurrence second,
        string producer
    )
    {
        _test.True(first.DefenseEventId.RootBoundaryId > 0 && first.DefenseEventId.AttackActionId > 0
            && first.DefenseEventId.Occurrence > 0, $"{producer} must publish a real defense occurrence id.");
        _test.Eq(second.DefenseEventId.RootBoundaryId, first.DefenseEventId.RootBoundaryId,
            $"{producer} occurrences share one root boundary.");
        _test.Eq(second.DefenseEventId.AttackActionId, first.DefenseEventId.AttackActionId,
            $"{producer} occurrences share one logical ActionId.");
        _test.False(second.DefenseEventId.Occurrence == first.DefenseEventId.Occurrence,
            $"{producer} stages or hops allocate distinct occurrence ids under that ActionId.");
    }

    private OccurrenceProbe InstallProbe(IronBulwarkBattleFixture fixture)
    {
        var probe = new OccurrenceProbe();
        BattleTestFixture.ConfigureDamageResolverForTests(fixture.Runtime, probe);
        fixture.Runtime.ConfigureHitResolverForTests(new FixedHitResolver(10));
        return probe;
    }

    private void CastEquipment(IronBulwarkBattleFixture fixture, StringName skillId, BattleUnitState target)
    {
        using BattleEventBatch batch = fixture.Runtime.IssueCommand(fixture.Command(skillId, target));
        _test.True(batch != null, $"Equipment preparation {skillId} must execute through IssueCommand.");
    }

    private BattleEventBatch IssueKnownSkill(
        IronBulwarkBattleFixture fixture,
        BattleUnitState source,
        BattleUnitState target,
        StringName skillId
    )
    {
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = source.unit_id,
            skill_id = skillId,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(skillId),
            target_unit_id = target.unit_id,
            target_coord = target.GetAnchorCoord(),
        };
        command.AddTargetUnitId(target.unit_id);
        BattlePreview preview = null;
        try
        {
            preview = fixture.Runtime.PreviewCommand(command);
            _test.True(preview?.allowed == true,
                $"Production skill {skillId} must be legal with the prepared weapon, resources, and active unit. "
                + $"logs={string.Join(" | ", preview?.LogLinesTyped ?? Array.Empty<string>())}");
            if (preview?.allowed != true)
                return null;
            BattleEventBatch batch = fixture.Runtime.IssueCommand(command);
            _test.True(batch != null, $"Production skill {skillId} must execute through IssueCommand.");
            return batch;
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
            BattleTestFixture.DisposeBattleCommand(command);
        }
    }

    private static void Activate(IronBulwarkBattleFixture fixture, BattleUnitState unit)
    {
        fixture.State.PhaseKind = BattlePhaseKind.UnitActing;
        fixture.State.active_unit_id = unit.unit_id;
    }

    private static void PrepareMeleeAttacker(BattleUnitState unit, StringName skillId)
    {
        unit.AddKnownActiveSkill(skillId);
        unit.SetKnownSkillLevelTyped(skillId, 0, preserveZero: true);
        unit.attribute_snapshot.SetValue(AttributeService.STAMINA_MAX, 100);
        unit.attribute_snapshot.SetValue(AttributeService.ATTACK_BONUS, 20);
        unit.attribute_snapshot.SetValue(AttributeService.BASE_ATTACK_BONUS, 20);
        unit.SetCombatResources(unit.GetCurrentHp(), 0, 100, 0, 2, 4);
        unit.ApplyWeaponProjectionTyped(new WeaponProjection
        {
            weapon_profile_kind = "equipped",
            weapon_item_id = "iron_bulwark_occurrence_blade",
            weapon_profile_type_id = "iron_bulwark_occurrence_blade",
            weapon_range_type = "melee",
            weapon_family = "sword",
            weapon_current_grip = "one_handed",
            weapon_attack_range = 1,
            weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6 },
            weapon_two_handed_dice = new WeaponDice(),
            weapon_physical_damage_tag = "physical_slash",
        });
    }

    private static void PrepareMage(BattleUnitState unit)
    {
        unit.AddKnownActiveSkill(ChainLightning);
        unit.SetKnownSkillLevelTyped(ChainLightning, 0, preserveZero: true);
        unit.attribute_snapshot.SetValue(AttributeService.MP_MAX, 240);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.SpellProficiencyBonus), 2);
        unit.attribute_snapshot.SetValue("intelligence", 16);
        unit.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        unit.SetCombatResources(unit.GetCurrentHp(), 240, 100, 0, 2, 4);
    }

    private readonly record struct ObservedOccurrence(
        StringName SkillId,
        StringName TargetUnitId,
        DefenseEventId DefenseEventId,
        int DefenseReduction,
        bool AttackSuccess
    );

    private sealed partial class OccurrenceProbe : FixedFailedSaveDamageResolver
    {
        internal List<ObservedOccurrence> AttackOccurrences { get; } = new();
        internal List<ObservedOccurrence> DamageOccurrences { get; } = new();

        internal override AttackEffectResolutionResult ResolveAttackEffects(
            BattleUnitState sourceUnit,
            BattleUnitState targetUnit,
            IEnumerable<CombatEffectDefinition> effectDefinitions,
            AttackCheckInput attackCheck,
            AttackContext attackContext
        )
        {
            DefenseEventId defenseEventId = attackContext?.Action?.DefenseEvent?.Id ?? default;
            AttackEffectResolutionResult result = base.ResolveAttackEffects(
                sourceUnit, targetUnit, effectDefinitions, attackCheck, attackContext);
            AttackOccurrences.Add(Observe(attackContext?.SkillId ?? new StringName(""), targetUnit,
                defenseEventId, result));
            return result;
        }

        internal override AttackEffectResolutionResult ResolveEffects(
            BattleUnitState sourceUnit,
            BattleUnitState targetUnit,
            IEnumerable<CombatEffectDefinition> effectDefinitions,
            DamageResolutionContext damageContext
        )
        {
            DefenseEventId defenseEventId = damageContext?.AttackAction?.DefenseEvent?.Id ?? default;
            AttackEffectResolutionResult result = base.ResolveEffects(
                sourceUnit, targetUnit, effectDefinitions, damageContext);
            if (damageContext?.IsPreview != true)
            {
                DamageOccurrences.Add(Observe(damageContext?.SkillId ?? new StringName(""), targetUnit,
                    defenseEventId, result));
            }
            return result;
        }

        private static ObservedOccurrence Observe(
            StringName skillId,
            BattleUnitState target,
            DefenseEventId defenseEventId,
            AttackEffectResolutionResult result
        ) => new(
            skillId,
            target?.unit_id ?? new StringName(""),
            defenseEventId,
            result.DamageEvents?.Sum(value => value.DefenseReduction) ?? 0,
            result.AttackSuccess
        );
    }
}
