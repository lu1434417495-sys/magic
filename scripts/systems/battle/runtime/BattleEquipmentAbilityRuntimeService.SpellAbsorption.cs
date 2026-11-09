using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    private static string SpellAbsorptionSourceKey(
        ActiveEquipmentAbilityBinding active,
        EquipmentSpellAbsorptionProfileDefinition profile
    ) => BattleEquipmentDefenseActivationRules.SourceKey(
        active.Source,
        active.Binding.BindingId,
        profile.ProfileId
    );

    internal void ReconcileSpellAbsorption(BattleUnitState unit, BattleState state = null)
    {
        if (unit == null)
            return;

        int now = BattleObservationRules.Now(state);
        var sources = new List<BattleEquipmentSpellAbsorptionSource>();
        if (unit.IsAlive())
        {
            foreach (ActiveEquipmentAbilityBinding active in CollectActiveBindings(unit))
            {
                foreach (
                    EquipmentSpellAbsorptionProfileDefinition profile in
                        active.Binding?.SpellAbsorptionProfiles
                            ?? Array.Empty<EquipmentSpellAbsorptionProfileDefinition>()
                )
                {
                    if (profile == null)
                        continue;
                    sources.Add(
                        new BattleEquipmentSpellAbsorptionSource(
                            SpellAbsorptionSourceKey(active, profile),
                            active.Binding.BindingId,
                            active.Source.SourceEquipmentInstanceId,
                            profile
                        )
                    );
                }
            }
        }

        sources.Sort((left, right) => string.CompareOrdinal(left.SourceKey, right.SourceKey));
        BattleEquipmentSpellAbsorptionState absorption = unit.EquipmentSpellAbsorptionState;
        absorption.Sources = sources.AsReadOnly();
        var activeKeys = sources.Select(source => source.SourceKey).ToHashSet(StringComparer.Ordinal);
        if (
            absorption.Preparation is { } preparation
            && (
                preparation.ExpiresAtTu <= now
                || !activeKeys.Contains(preparation.SourceKey)
                || !unit.IsAlive()
            )
        )
            absorption.Preparation = null;
        if (
            absorption.Energy is { } energy
            && (
                energy.ExpiresAtTu <= now
                || !activeKeys.Contains(energy.SourceKey)
                || !unit.IsAlive()
            )
        )
            absorption.Energy = null;
    }

    internal bool ResolveSpellAbsorptionGrantedSkill(
        BattleEquipmentAbilityGrantedSkillUsedContext context
    )
    {
        BattleUnitState unit = context?.SourceUnit;
        if (unit == null || context.BindingId == "" || context.SkillId == "")
            return false;
        ReconcileSpellAbsorption(unit, context.BattleState);
        BattleEquipmentSpellAbsorptionSource passiveRelease = unit.EquipmentSpellAbsorptionState.Sources
            .FirstOrDefault(candidate => candidate.BindingId == context.BindingId
                && candidate.Profile.PassiveDamageTag != ""
                && candidate.Profile.ReleaseSkillId == context.SkillId);
        if (passiveRelease != null)
        {
            if (!HasUsableStoredSpellRelease(unit, context.BindingId, context.SkillId, context.BattleState, out _))
                return false;
            unit.EquipmentSpellAbsorptionState.Energy = null;
            context.Batch?.AddChangedUnitId(unit.unit_id);
            return true;
        }
        BattleEquipmentSpellAbsorptionSource source = unit.EquipmentSpellAbsorptionState.Sources
            .FirstOrDefault(candidate =>
                candidate.BindingId == context.BindingId
                && candidate.Profile.PrepareSkillId == context.SkillId
            );
        if (source == null)
            return false;

        int now = BattleObservationRules.Now(context.BattleState);
        unit.EquipmentSpellAbsorptionState.Preparation =
            new BattleEquipmentSpellAbsorptionPreparation(
                source.SourceKey,
                checked(now + source.Profile.PrepareDurationTu)
            );
        unit.EquipmentSpellAbsorptionState.Energy = null;
        context.Batch?.AddChangedUnitId(unit.unit_id);
        return true;
    }

    internal bool HasUsableStoredSpellRelease(
        BattleUnitState sourceUnit,
        StringName bindingId,
        StringName skillId,
        BattleState battleState,
        out StringName disabledReason
    )
    {
        disabledReason = "";
        if (sourceUnit == null || skillId == "")
        {
            disabledReason = "stored_spell_energy_unavailable";
            return false;
        }
        BattleEquipmentSpellAbsorptionEnergy energy = sourceUnit.EquipmentSpellAbsorptionState.Energy;
        int now = BattleObservationRules.Now(battleState);
        if (energy == null || energy.Value <= 0 || energy.ExpiresAtTu <= now)
        {
            disabledReason = "stored_spell_energy_unavailable";
            return false;
        }
        BattleEquipmentSpellAbsorptionSource source = sourceUnit.EquipmentSpellAbsorptionState.Sources
            .FirstOrDefault(candidate =>
                candidate.SourceKey == energy.SourceKey
                && (bindingId == "" || candidate.BindingId == bindingId)
                && candidate.Profile.ReleaseSkillId == skillId
            );
        if (source == null)
        {
            disabledReason = "stored_spell_source_unavailable";
            return false;
        }
        return true;
    }

    internal static bool IsStoredSpellReleaseAvailable(
        BattleUnitState sourceUnit,
        BattleEquipmentAbilitySourceReadView equipmentSource,
        EquipmentAbilityBindingDefinition binding,
        EquipmentSpellAbsorptionProfileDefinition profile,
        int currentTu
    )
    {
        if (
            sourceUnit?.IsAlive() != true
            || equipmentSource == null
            || binding == null
            || profile == null
        )
            return false;
        BattleEquipmentSpellAbsorptionEnergy energy =
            sourceUnit.EquipmentSpellAbsorptionState?.Energy;
        if (energy == null || energy.Value <= 0 || energy.ExpiresAtTu <= Math.Max(currentTu, 0))
            return false;
        string sourceKey = BattleEquipmentDefenseActivationRules.SourceKey(
            equipmentSource,
            binding.BindingId,
            profile.ProfileId
        );
        return energy.SourceKey == sourceKey;
    }

    internal bool TryConsumeStoredSpellRelease(
        BattleUnitState sourceUnit,
        StringName skillId,
        BattleState battleState,
        out BattleStoredSpellRelease release
    )
    {
        release = null;
        ReconcileSpellAbsorption(sourceUnit, battleState);
        if (!HasUsableStoredSpellRelease(sourceUnit, "", skillId, battleState, out _))
            return false;
        BattleEquipmentSpellAbsorptionState absorption = sourceUnit.EquipmentSpellAbsorptionState;
        BattleEquipmentSpellAbsorptionEnergy energy = absorption.Energy;
        BattleEquipmentSpellAbsorptionSource source = absorption.Sources.First(candidate =>
            candidate.SourceKey == energy.SourceKey
            && candidate.Profile.ReleaseSkillId == skillId
        );
        if (source.Profile.PassiveDamageTag != "") return false;
        release = new BattleStoredSpellRelease(
            source.SourceKey,
            source.BindingId,
            source.EquipmentInstanceId,
            energy.Value,
            source.Profile.ReleaseDamageTag,
            source.Profile.ReleaseSaveAbility,
            source.Profile.ReleaseSaveDc,
            source.Profile.ReleaseRange
        );
        absorption.Energy = null;
        return true;
    }

    internal BattlePreShieldSpellAbsorptionReservation TryReserveSpellAbsorption(
        BattlePreShieldSpellAbsorptionContext context
    )
    {
        BattleUnitState sourceUnit = context?.SourceUnit;
        BattleUnitState targetUnit = context?.TargetUnit;
        if (
            sourceUnit?.IsAlive() != true
            || targetUnit?.IsAlive() != true
            || sourceUnit == targetUnit
            || sourceUnit.faction_id == ""
            || targetUnit.faction_id == ""
            || sourceUnit.faction_id == targetUnit.faction_id
        )
            return null;

        ReconcileSpellAbsorption(targetUnit, context.BattleState);
        BattleEquipmentSpellAbsorptionState absorption = targetUnit.EquipmentSpellAbsorptionState;
        if (context.SourceFacts.IsNormalActiveRoot && !context.SourceFacts.ExcludeFromSpellAbsorption
            && context.DamageOriginKind == BattleDamageOriginKind.MainDirectEffect
            && sourceUnit.EquipmentSpellCast?.IsEquipmentTriggered != true)
        {
            var passive = absorption.Sources.FirstOrDefault(candidate => candidate.Profile.PassiveDamageTag != ""
                && EquipmentAbilityUsageRuntime.IsPeriodUseAvailable(targetUnit, candidate.EquipmentInstanceId,
                    candidate.Profile.UsageKey, AbsorptionUsagePeriod(candidate.Profile), candidate.Profile.MaxUses,
                    context.BattleState?.GetEnvironmentSnapshot().WorldStep ?? 0));
            if (passive != null)
                return new BattlePreShieldSpellAbsorptionReservation(passive.SourceKey, passive.BindingId,
                    passive.EquipmentInstanceId, int.MaxValue, 0, passive.Profile.PassiveDamageTag, true);
        }
        if (!context.SourceFacts.QualifiesForSpellAbsorption) return null;
        BattleEquipmentSpellAbsorptionPreparation preparation = absorption.Preparation;
        if (preparation == null)
            return null;
        BattleEquipmentSpellAbsorptionSource preparedSource = absorption.Sources.FirstOrDefault(
            candidate => candidate.SourceKey == preparation.SourceKey
        );
        if (preparedSource == null || preparedSource.Profile.Capacity <= 0)
            return null;
        if (CollectActiveBindings(sourceUnit).Any(active =>
            (active.Binding?.SpellAbsorptionProfiles
                ?? Array.Empty<EquipmentSpellAbsorptionProfileDefinition>())
            .Any(profile => profile?.ReleaseSkillId == context.SkillId)))
            return null;
        return new BattlePreShieldSpellAbsorptionReservation(
            preparedSource.SourceKey,
            preparedSource.BindingId,
            preparedSource.EquipmentInstanceId,
            preparedSource.Profile.Capacity,
            preparedSource.Profile.EnergyDurationTu
        );
    }

    internal bool CommitReservedSpellAbsorption(
        BattlePreShieldSpellAbsorptionContext context,
        BattlePreShieldSpellAbsorptionReservation reservation,
        int absorbedDamage
    )
    {
        BattleUnitState targetUnit = context?.TargetUnit;
        if (targetUnit == null || reservation == null || absorbedDamage <= 0)
            return false;
        ReconcileSpellAbsorption(targetUnit, context.BattleState);
        BattleEquipmentSpellAbsorptionState absorption = targetUnit.EquipmentSpellAbsorptionState;
        if (reservation.FirstPositiveSegmentOnly)
        {
            var passive = absorption.Sources.FirstOrDefault(candidate => candidate.SourceKey == reservation.SourceKey
                && candidate.Profile.PassiveDamageTag == reservation.DamageTag);
            if (passive == null || !EquipmentAbilityUsageRuntime.TryCommitPeriodUse(targetUnit,
                passive.EquipmentInstanceId, passive.Profile.UsageKey, AbsorptionUsagePeriod(passive.Profile),
                passive.Profile.MaxUses, context.BattleState?.GetEnvironmentSnapshot().WorldStep ?? 0))
                return false;
            absorption.Energy = new BattleEquipmentSpellAbsorptionEnergy(passive.SourceKey, 1, int.MaxValue);
            return true;
        }
        // Prepared absorption has already reduced this packet before HP was committed.
        // Death clears its state, but cannot cancel that settled damage reduction.
        if (!targetUnit.IsAlive())
            return true;
        if (
            absorption.Preparation?.SourceKey != reservation.SourceKey
            || !absorption.Sources.Any(source => source.SourceKey == reservation.SourceKey)
        )
            return false;
        int now = BattleObservationRules.Now(context.BattleState);
        absorption.Preparation = null;
        absorption.Energy = new BattleEquipmentSpellAbsorptionEnergy(
            reservation.SourceKey,
            Math.Min(absorbedDamage, reservation.Capacity),
            checked(now + reservation.EnergyDurationTu)
        );
        return true;
    }

    private static EquipmentAbilityUsagePeriodKind AbsorptionUsagePeriod(EquipmentSpellAbsorptionProfileDefinition profile)
    {
        EquipmentAbilityUsagePeriodKinds.TryParse(profile.UsagePeriod.ToString(), out var period);
        return period;
    }
}

internal sealed partial class BattleEquipmentAttackModifierResolver
    : IBattleEquipmentPreShieldSpellAbsorptionPort
{
    BattlePreShieldSpellAbsorptionReservation
        IBattleEquipmentPreShieldSpellAbsorptionPort.TryReserveSpellAbsorption(
            BattlePreShieldSpellAbsorptionContext context
        ) => _owner?.TryReserveSpellAbsorption(context);

    bool IBattleEquipmentPreShieldSpellAbsorptionPort.CommitReservedSpellAbsorption(
        BattlePreShieldSpellAbsorptionContext context,
        BattlePreShieldSpellAbsorptionReservation reservation,
        int absorbedDamage
    ) => _owner?.CommitReservedSpellAbsorption(context, reservation, absorbedDamage) == true;

    bool IBattleEquipmentPreShieldSpellAbsorptionPort.TryConsumeStoredSpellRelease(
        BattleUnitState sourceUnit,
        StringName skillId,
        BattleState battleState,
        out BattleStoredSpellRelease release
    )
    {
        release = null;
        return _owner?.TryConsumeStoredSpellRelease(
            sourceUnit,
            skillId,
            battleState,
            out release
        ) == true;
    }
}
