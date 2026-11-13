using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Reuses the published ten-piece setup; only roll outcomes and resources are controlled.
internal sealed class HighlandEagleBurstTestFixture : IDisposable
{
    private readonly HighlandEagleAiTestFixture _inner;
    private readonly List<BattleCommand> _commands = new();
    internal BattleRuntimeModule Runtime => _inner.Runtime;
    internal BattleState State => _inner.State;
    internal BattleUnitState Source => _inner.Source;
    internal IReadOnlyDictionary<StringName, SkillDefinition> Skills => _inner.Skills;
    internal HighlandEagleBurstDamageResolver Resolver { get; } = new();

    internal HighlandEagleBurstTestFixture(bool critical = false)
    {
        _inner = new HighlandEagleAiTestFixture(10, "weapon_unique_bow_phoenix_330");
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime, Resolver);
        Runtime.ConfigureHitResolverForTests(critical ? new FixedCriticalHitResolver() : new FixedHitResolver(10));
        Source.attribute_snapshot.SetValue("constitution_modifier", 6);
    }

    internal BattleState Setup(params BattleUnitState[] targets)
    {
        _inner.Setup(false, targets);
        SetHighGround(true);
        Runtime.OnEquipmentActivationStarted(Source);
        Runtime.OnEquipmentActivationAccepted(Source);
        return State;
    }

    internal void SetHighGround(bool high)
    {
        // Two layers above the flat fixture's base height, with a usable LOS slope.
        Runtime.GetGridService().SetHeightOffset(State, new(1, 3), high ? 2 : 0);
        Runtime.GetGridService().SetHeightOffset(State, new(2, 3), high ? 1 : 0);
        Runtime.GetGridService().SetHeightOffset(State, new(3, 3), 0);
    }

    internal void Learn(StringName id, int level = 1) => _inner.Learn(id, level);
    internal void NextAction(StringName skillId = default)
    {
        Runtime.OnEquipmentActivationEnded(Source);
        _inner.ResetActivation(skillId);
        Runtime.OnEquipmentActivationStarted(Source);
        Runtime.OnEquipmentActivationAccepted(Source);
        Resolver.Events.Clear();
    }

    internal IReadOnlyList<CombatEffectDefinition> Effects(StringName id, StringName variant = default) =>
        variant != default && variant != ""
            ? Skills[id].CombatProfile.CastVariants.Single(v => v.VariantId == variant).EffectDefinitions
            : Skills[id].CombatProfile.EffectDefinitions;

    internal BattleEquipmentRangedAugmentOptionSnapshot Option(StringName id, BattleUnitState target, StringName variant = default) =>
        Runtime.CollectEquipmentRangedAugmentOptions(Source, Skills[id], Effects(id, variant), target).Single(x => x.IsBurst);

    internal BattleCommand Command(StringName id, BattleUnitState target, bool burst = true, int windupTier = 0,
        StringName variant = default)
    {
        var command = _inner.Command(id, target);
        command.windup_tier = windupTier;
        command.skill_variant_id = variant;
        if (burst)
        {
            command.equipment_ranged_augment_mode = BattleEquipmentRangedAugmentMode.Burst;
            command.equipment_ranged_augment_modifier_id = Option(id, target, variant).ModifierId;
        }
        _commands.Add(command);
        return command;
    }

    internal void Advance(int tu) { using var batch = _inner.Advance(tu); }
    internal int Used => State.GetEquipmentPeriodUses(
        BattleEquipmentUsageOwnerKey.GearSetBattle(Source.unit_id, "highland_eagle_set"), "eagle_dive");
    internal int Reservations => Source.EquipmentRangedRuntimeState.Sources.Sum(p => p.Value?.BurstReservations.Count ?? 0);
    internal DamageEventResult Main(BattleUnitState target) => Resolver.Events
        .Where(e => e.TargetId == target.unit_id).Select(e => e.Damage).First(e => e.AddWeaponDice);
    internal static BattleUnitState Enemy(string id = "target", Vector2I? coord = null) =>
        HighlandEagleAiTestFixture.Enemy(id, 10000, coord);
    public void Dispose()
    {
        foreach (var command in _commands) BattleTestFixture.DisposeBattleCommand(command);
        _inner.Dispose();
    }
}

internal partial class HighlandEagleBurstDamageResolver : SilvermoonControlledDamageResolver
{
    internal List<(StringName TargetId, DamageEventResult Damage)> Events { get; } = new();
    internal override AttackEffectResolutionResult ResolveAttackEffects(BattleUnitState source, BattleUnitState target,
        IEnumerable<CombatEffectDefinition> effects, AttackCheckInput check, AttackContext context)
    {
        var result = base.ResolveAttackEffects(source, target, effects, check, context);
        if (context?.Action?.Origin?.OriginKind == "player_command")
            foreach (var damage in result.DamageEvents ?? Array.Empty<DamageEventResult>())
                Events.Add((target.unit_id, damage));
        return result;
    }
}
