using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_iron_bulwark_linear_preview_regression : LifecycleTestSceneTree
{
    private static readonly StringName PhantomThrough = "warrior_phantom_through";
    private static readonly StringName ForceLance = "mage_force_lance";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestLineThroughConsumesGuardOnFirstIndependentAttack();
            TestSequentialLineCoverStopsTheRemainingPath();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Iron Bulwark linear preview regression"));
    }

    private void TestLineThroughConsumesGuardOnFirstIndependentAttack()
    {
        using var fixture = new IronBulwarkBattleFixture();
        BattleUnitState wearer = fixture.Equip(2);
        wearer.SetFacing(BattleFacing.West);
        BattleUnitState primary = IronBulwarkBattleFixture.Unit("line_primary", "player", new Vector2I(5, 3));
        BattleUnitState actor = IronBulwarkBattleFixture.Unit("line_actor", "enemy", new Vector2I(1, 3));
        PreparePhantomThrough(actor);
        fixture.Start(new[] { wearer, primary }, new[] { actor });
        CastEquipment(fixture, "equipment_iron_bulwark_raise_guard", wearer);
        _test.Eq(wearer.EquipmentDefenseState.Preparations.Count, 1,
            "The production raise-guard binding must create one real preparation before preview.");
        Activate(fixture, actor);
        BattleCommand command = KnownSkillCommand(actor, primary, PhantomThrough);
        try
        {
            BattlePreview preview = fixture.Runtime.PreviewCommand(command);
            try
            {
                _test.True(preview?.allowed == true,
                    $"Production Phantom Through preview must be legal: {string.Join(" | ", preview?.LogLinesTyped ?? Array.Empty<string>())}");
                _test.Eq(preview.TargetUnitIdsTyped.Count, 2,
                    "The native line-through preview must include the wearer and final target in path order.");
                _test.Eq(preview.TargetUnitIdsTyped[0], wearer.unit_id,
                    "The guarded wearer is the intermediate independent attack.");
                _test.Eq(preview.TargetUnitIdsTyped[1], primary.unit_id,
                    "The selected final target remains the second independent attack.");
                _test.Eq(preview.DamagePreviewTyped?.MaxDamage ?? -1, 27,
                    "Native maximum preview must apply 50% guard to 1W first, then leave the 4W final hit unguarded.");
                _test.True(preview.LogLinesTyped.Any(line => line.Contains("防守减少")),
                    "Native preview must disclose the prepared defense reduction.");

                BattleAiScoreInput score = Score(fixture, actor, primary, PhantomThrough, command, preview);
                int wearerDamage = SumDamage(score, wearer.unit_id);
                int primaryDamage = SumDamage(score, primary.unit_id);
                _test.True(wearerDamage > 0 && primaryDamage > wearerDamage,
                    "AI preview must value the guarded intermediate hit below the later unguarded final hit.");
                _test.Eq(wearer.EquipmentDefenseState.Preparations.Count, 1,
                    "Native and AI previews must not consume the real guard preparation.");
            }
            finally
            {
                BattleTestFixture.DisposeBattlePreview(preview);
            }

            using BattleEventBatch batch = fixture.Runtime.IssueCommand(command);
            _test.True(batch != null, "Production Phantom Through must execute through IssueCommand.");
            _test.Eq(wearer.GetCurrentHp(), 297,
                "The first 1D6 maximum hit is reduced by the production 50% guard.");
            _test.Eq(primary.GetCurrentHp(), 276,
                "The final 4W maximum hit is not allowed to reuse the consumed guard preparation.");
            _test.Eq(wearer.EquipmentDefenseState.Preparations.Count, 0,
                "The first successful line-through occurrence consumes the preparation exactly once.");
        }
        finally
        {
            BattleTestFixture.DisposeBattleCommand(command);
        }
    }

    private void TestSequentialLineCoverStopsTheRemainingPath()
    {
        using var fixture = new IronBulwarkBattleFixture();
        BattleUnitState wearer = fixture.Equip(4);
        wearer.SetAnchorCoord(new Vector2I(3, 4));
        BattleUnitState first = IronBulwarkBattleFixture.Unit("lance_first", "player", new Vector2I(3, 3));
        BattleUnitState second = IronBulwarkBattleFixture.Unit("lance_second", "player", new Vector2I(6, 3));
        BattleUnitState actor = IronBulwarkBattleFixture.Unit("lance_actor", "enemy", new Vector2I(1, 3));
        PrepareForceLance(actor);
        fixture.Start(new[] { wearer, first, second }, new[] { actor });
        CastEquipment(fixture, "equipment_iron_bulwark_cover", first);
        _test.True(wearer.EquipmentDefenseState.Preparations.Values.Any(value => value.TargetUnitId == first.unit_id),
            "The production cover binding must target the first sequential-line victim.");
        Activate(fixture, actor);
        BattleCommand command = KnownSkillCommand(actor, first, ForceLance);
        try
        {
            BattlePreview preview = fixture.Runtime.PreviewCommand(command);
            try
            {
                _test.True(preview?.allowed == true,
                    $"Production Force Lance preview must be legal: {string.Join(" | ", preview?.LogLinesTyped ?? Array.Empty<string>())}");
                _test.Eq(preview.TargetUnitIdsTyped.Count, 2,
                    "The canonical native preview must discover both sequential targets before defense resolution.");
                _test.Eq(preview.DamagePreviewTyped?.MinDamage ?? -1, 0,
                    "Cover cancels the first confirmed hit, so the sequential minimum is zero.");
                _test.Eq(preview.DamagePreviewTyped?.MaxDamage ?? -1, 0,
                    "Sequential stop-on-miss prevents every later hit after the covered first stage.");
                _test.True(preview.LogLinesTyped.Any(line => line.Contains("掩护")),
                    "Native preview must disclose that cover cancels the next hit.");

                BattleAiScoreInput score = Score(fixture, actor, first, ForceLance, command, preview);
                _test.Eq(SumDamage(score, first.unit_id), 0,
                    "AI preview must assign no damage to the covered first stage.");
                _test.Eq(SumDamage(score, second.unit_id), 0,
                    "AI preview must assign no damage to the unreachable later sequential stage.");
                _test.Eq(wearer.EquipmentDefenseState.Preparations.Count, 1,
                    "Native and AI previews must not consume the real cover preparation.");
            }
            finally
            {
                BattleTestFixture.DisposeBattlePreview(preview);
            }

            int firstHp = first.GetCurrentHp();
            int secondHp = second.GetCurrentHp();
            using BattleEventBatch batch = fixture.Runtime.IssueCommand(command);
            _test.True(batch != null, "Production Force Lance must execute through IssueCommand.");
            _test.Eq(first.GetCurrentHp(), firstHp,
                "The covered first sequential stage deals no damage.");
            _test.Eq(second.GetCurrentHp(), secondHp,
                "The later sequential target is never attacked after cover creates the first miss.");
            _test.True(batch.LogLinesTyped.Any(line => line.Contains("立即消散")),
                "Formal execution must report the existing stop-on-miss semantics.");
            _test.Eq(wearer.EquipmentDefenseState.Preparations.Count, 0,
                "Formal execution consumes cover on the first confirmed hit before stopping the sequence.");
        }
        finally
        {
            BattleTestFixture.DisposeBattleCommand(command);
        }
    }

    private BattleAiScoreInput Score(
        IronBulwarkBattleFixture fixture,
        BattleUnitState actor,
        BattleUnitState selectedTarget,
        StringName skillId,
        BattleCommand command,
        BattlePreview preview
    )
    {
        SkillDefinition skill = fixture.Snapshot.Skills[skillId];
        var context = new BattleAiContext
        {
            state = fixture.State,
            unit_state = actor,
            grid_service = fixture.Runtime.GetGridService(),
        };
        context.SetSkillDefinitions(new Dictionary<StringName, SkillDefinition> { [skillId] = skill });
        using var scorer = new BattleAiScoreService();
        scorer.Setup(fixture.Runtime.GetDamageResolver());
        BattleAiScoreInput result = scorer.BuildSkillScoreInput(
            context, skill, command, preview, skill.CombatProfile.EffectDefinitions);
        _test.True(result != null, $"AI must build a score input for {skillId} targeting {selectedTarget.unit_id}.");
        return result;
    }

    private static int SumDamage(BattleAiScoreInput score, StringName targetId) =>
        score?.damage_estimates_by_target_id != null
        && score.damage_estimates_by_target_id.TryGetValue(
            targetId,
            out List<BattleAiScoreService.DamageEstimateBreakdown> estimates
        )
            ? estimates.Sum(value => Math.Max(value?.HpDamage ?? 0, 0))
            : 0;

    private void CastEquipment(IronBulwarkBattleFixture fixture, StringName skillId, BattleUnitState target)
    {
        using BattleEventBatch batch = fixture.Runtime.IssueCommand(fixture.Command(skillId, target));
        _test.True(batch != null, $"Production equipment preparation {skillId} must execute.");
    }

    private static BattleCommand KnownSkillCommand(
        BattleUnitState actor,
        BattleUnitState target,
        StringName skillId
    )
    {
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = actor.unit_id,
            skill_id = skillId,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(skillId),
            target_unit_id = target.unit_id,
            target_coord = target.GetAnchorCoord(),
        };
        command.AddTargetUnitId(target.unit_id);
        return command;
    }

    private static void Activate(IronBulwarkBattleFixture fixture, BattleUnitState actor)
    {
        fixture.State.PhaseKind = BattlePhaseKind.UnitActing;
        fixture.State.active_unit_id = actor.unit_id;
    }

    private static void PreparePhantomThrough(BattleUnitState actor)
    {
        actor.AddKnownActiveSkill(PhantomThrough);
        actor.SetKnownSkillLevelTyped(PhantomThrough, 9);
        actor.attribute_snapshot.SetValue(AttributeService.AURA_MAX, 5000);
        actor.attribute_snapshot.SetValue(AttributeService.ATTACK_BONUS, 100);
        actor.attribute_snapshot.SetValue(AttributeService.BASE_ATTACK_BONUS, 100);
        actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Aura));
        actor.SetCombatResources(actor.GetCurrentHp(), 0, 100, 5000, 2, 12);
        actor.ApplyWeaponProjectionTyped(new WeaponProjection
        {
            weapon_profile_kind = "equipped",
            weapon_item_id = "linear_preview_sword",
            weapon_profile_type_id = "linear_preview_sword",
            weapon_range_type = "melee",
            weapon_family = "sword",
            weapon_current_grip = "one_handed",
            weapon_attack_range = 1,
            weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6 },
            weapon_two_handed_dice = new WeaponDice(),
            weapon_physical_damage_tag = "physical_slash",
        });
    }

    private static void PrepareForceLance(BattleUnitState actor)
    {
        actor.AddKnownActiveSkill(ForceLance);
        actor.SetKnownSkillLevelTyped(ForceLance, 7);
        actor.attribute_snapshot.SetValue(AttributeService.MP_MAX, 1000);
        actor.attribute_snapshot.SetValue(AttributeService.ATTACK_BONUS, 100);
        actor.attribute_snapshot.SetValue(AttributeService.BASE_ATTACK_BONUS, 100);
        actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        actor.SetCombatResources(actor.GetCurrentHp(), 1000, 100, 0, 2, 4);
    }
}
