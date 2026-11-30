using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed class BattleEquipmentDefenseUnitProjection
{
    internal StringName UnitId { get; init; } = "";
    internal int HpBefore { get; init; }
    internal int HpAfter { get; set; }
    internal int DirectHpDamage { get; set; }
    internal int EquipmentHarmfulStatusProbabilityBasisPoints { get; set; }
    internal int RedirectedHpDamage { get; set; }
    internal int DefenseReduction { get; set; }
    internal int RecoveryHealing { get; set; }
    internal int CancelledHits { get; set; }
    internal int ResolvedAttackOccurrences { get; set; }
    internal bool SuppressedByDefense { get; set; }
    internal int LethalProbabilityBasisPoints { get; set; }
}

internal sealed class BattleEquipmentDefenseCommandProjection
{
    internal int CompletionInvisibilityProbabilityBasisPoints { get; init; }
    internal int CompletionInvisibilityDurationTu { get; init; }
    internal IReadOnlyList<BattleAmbushStatusPreview> AmbushStatusPreviews { get; init; } = Array.Empty<BattleAmbushStatusPreview>();
    internal int PeakBranchCount { get; init; } = 1;
    internal int PacketResolutionCount { get; init; }
    internal BattleDefenseResourceTransfer ResourceTransfer { get; init; }
    internal bool HasHpDamageEvent { get; init; }
    internal IReadOnlyDictionary<StringName, BattleEquipmentDefenseUnitProjection> Units { get; init; }
        = new Dictionary<StringName, BattleEquipmentDefenseUnitProjection>();
    internal int DirectTargetHpDamage => Units.Values.Sum(row => row.DirectHpDamage);
    internal int TotalHpDamage => Units.Values.Sum(row => row.DirectHpDamage + row.RedirectedHpDamage);
}

internal readonly record struct BattleDefenseResourceTransfer(
    StringName Kind, int Drained, int Restored, bool HasMixedKinds = false
)
{
    internal BattleDefenseResourceTransfer Include(DamageEventResult damage)
    {
        StringName kind = damage.ResourceTransferKind;
        if (HasMixedKinds || kind == null || kind == "")
            return this;
        if (Kind != null && Kind != kind)
            return new(null, 0, 0, HasMixedKinds: true);

        return new(
            kind,
            (int)Math.Min((long)Drained + Math.Max(damage.ResourceDrained, 0), int.MaxValue),
            (int)Math.Min((long)Restored + Math.Max(damage.ResourceRestored, 0), int.MaxValue)
        );
    }

    // The command preview can display only one kind. An unexecuted bound contributes zero.
    internal StringName GetSharedKind(BattleDefenseResourceTransfer other) =>
        HasMixedKinds || other.HasMixedKinds || (Kind != null && other.Kind != null && Kind != other.Kind)
            ? null
            : Kind ?? other.Kind;
}

// A conditional-on-hit scenario. Dice bounds and save-success/failure scenarios are
// explicit inputs; all targets share the same detached state and frozen guard plan.
internal static partial class BattleEquipmentDefenseCommandPreviewRules
{
    internal static bool HasRelevantDefense(BattleState state) => state?.EnumerateUnitsReadOnly().Any(unit =>
        unit?.IsAlive() == true && (unit.EquipmentDefenseState.Preparations.Count > 0
            || BattleProfessionDefenseRules.HasRelevantFeature(unit)
            || unit.EquipmentDefenseState.FormExpiresAtTu.Count > 0
            || unit.EquipmentDefenseState.Sources.Any(s => s.Profile is EquipmentLowHpRecoveryDefenseDefinition))) == true;

    internal static bool HasRelevantDefense(BattleState state, IEnumerable<StringName> targets)
    {
        var ids = new HashSet<StringName>(targets ?? Array.Empty<StringName>());
        return state?.EnumerateUnitsReadOnly().Any(unit => unit?.IsAlive() == true &&
            (ids.Contains(unit.unit_id) && (unit.EquipmentDefenseState.Preparations.Count > 0
                || BattleProfessionDefenseRules.HasRelevantFeature(unit)
                || unit.EquipmentDefenseState.FormExpiresAtTu.Count > 0
                || unit.EquipmentDefenseState.Sources.Any(s => s.Profile is EquipmentLowHpRecoveryDefenseDefinition))
            || unit.EquipmentDefenseState.Preparations.Values.Any(p => ids.Contains(p.TargetUnitId)))) == true;
    }

    private static BattleRootDamageCommandState BuildPreviewDamageRoot(BattleState state, BattleUnitState actor,
        SkillDefinition skill, BattleAmbushCommandPlan ambushPlan)
    {
        bool ordinary = ambushPlan?.OrdinaryMeleeCommand
            ?? (skill != null && skill.LearnSourceKind != SkillLearnSourceKind.Internal
                && actor.GetKnownActiveSkillIdsTyped().Contains(skill.SkillId));
        var root = new BattleRootDamageCommandState(state, actor.unit_id, ambushPlan?.Clone())
            { OrdinaryMeleeCommand = ordinary };
        root.RegisterMovementAttackPlan(actor.unit_id, BattleEquipmentMovementAttackRules.CapturePlan(state, actor,
            ordinary && !BattleSkillSpellClassificationRules.IsNormalSpell(skill)));
        return root;
    }

    internal static BattleEquipmentDefenseCommandProjection ResolveScenario(BattleState state, BattleUnitState source,
        SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects, IReadOnlyList<StringName> targetIds,
        BattleDamageResolver damageResolver, BattleGridService grid, BattleDamagePreviewRollMode rollMode,
        int saveRoll = 10, int repeatStages = 1, bool hasAttackCheck = true,
        IReadOnlyDictionary<StringName, IReadOnlyList<CombatEffectDefinition>> plannedEffects = null,
        BattleAmbushCommandPlan ambushPlan = null)
    {
        var detached = BattleDetachedPreviewState.Create(state, source);
        var actor = detached.GetUnit(source.unit_id);
        var candidates = targetIds.Select(detached.GetUnit).Where(t => t?.IsAlive() == true).ToArray();
        var rows = detached.State.EnumerateUnitsReadOnly().ToDictionary(t => t.unit_id,
            t => new BattleEquipmentDefenseUnitProjection { UnitId = t.unit_id, HpBefore = t.GetCurrentHp(), HpAfter = t.GetCurrentHp() });
        var delivery = BattleAttackDeliveryRules.Resolve(skill, effects, actor);
        if (delivery == BattleAttackDeliveryKind.Unknown) delivery = BattleAttackDeliveryKind.NonWeapon;
        var action = new BattleAttackActionContext(new BattleAttackActionId(1), 1, BattleEffectOrigin.PlayerCommand(), delivery,
            BuildPreviewDamageRoot(detached.State, actor, skill, ambushPlan));
        BattleEquipmentHuntRules.PreparePreviewRoot(detached.State, actor, action.RootDamageState);
        var repeat = effects.FirstOrDefault(e => e.EffectKind is BattleEffectKind.FixedRepeatAttack or BattleEffectKind.RepeatAttackUntilFail);
        bool randomChain = skill?.CombatProfile?.TargetSelectionModeKind == BattleTargetSelectionMode.RandomChain;
        var targetPlan = BattleSkillTargetPlanRules.BuildUnitEffectTargetPlan(actor, skill, effects, candidates);
        bool independentAttacks = skill?.CombatProfile?.DirectionalPiercing != null
            || skill?.CombatProfile?.LineThroughAttack != null || skill?.CombatProfile?.SequentialLineHit != null;
        var qualified = candidates.Where(t => (independentAttacks ? effects : BattleSkillTargetPlanRules.CollectPlannedEffectsForTarget(effects, targetPlan, t.unit_id))
            .Any(e => e.EffectKind == BattleEffectKind.Damage)).ToArray();
        using var sharedEvent = repeat == null && !randomChain && !independentAttacks
            ? BattleEquipmentDefenseEventRules.Begin(action, detached.State, actor, qualified, grid) : null;
        int successfulHits = 0;
        bool stopped = false;
        BattleDefenseResourceTransfer resourceTransfer = default;
        bool hasHpDamageEvent = false;
        foreach (var target in candidates)
        {
            if (stopped || !actor.IsAlive()) break;
            var targetEffects = plannedEffects != null && plannedEffects.TryGetValue(target.unit_id, out var planned)
                ? planned : independentAttacks ? BuildSpecialEffects(actor, skill, effects, target == candidates.Last(), successfulHits)
                : BattleSkillTargetPlanRules.CollectPlannedEffectsForTarget(effects, targetPlan, target.unit_id);
            if (!targetEffects.Any(e => e.EffectKind == BattleEffectKind.Damage)) continue;
            int stages = repeat == null ? 1 : Math.Clamp(repeatStages, 1, BattleRepeatAttackEffectRules.StageGuard);
            for (int stage = 0; stage < stages && target.IsAlive() && actor.IsAlive(); stage++)
            {
                var stageEffects = repeat == null ? targetEffects : BattleRepeatAttackEffectRules.BuildStageEffects(
                    BattleRepeatAttackEffectRules.CollectBaseEffects(targetEffects),
                    BattleRepeatAttackEffectRules.RuntimeParameters.FromEffect(repeat).GetStageDamagePercent(stage));
                BattleEquipmentHuntRules.BeginWeaponStage(actor, target, action, BattleAttackDeliveryRules.IncludesWeaponDamage(stageEffects));
                using var stageEvent = repeat != null || randomChain || independentAttacks
                    ? BattleEquipmentDefenseEventRules.Begin(action, detached.State, actor, new[] { target }, grid) : null;
                if (hasAttackCheck && BattleEquipmentDefenseEventRules.TryCancelHit(detached.State, grid, actor, target,
                    action, BattleDamageOriginKind.MainDirectEffect))
                {
                    rows[target.unit_id].CancelledHits++;
                    rows[target.unit_id].SuppressedByDefense = true;
                    if (skill?.CombatProfile?.SequentialLineHit != null
                        || repeat?.EffectKind == BattleEffectKind.RepeatAttackUntilFail) { stopped = true; break; }
                    continue;
                }
                var context = DamageResolutionContext.Create(false, true, true,
                        skillId: skill?.SkillId ?? new StringName(""), damageRollMode: BattleDamageResolver.ToStringName(rollMode),
                        saveRollOverrides: new[] { saveRoll, saveRoll, saveRoll, saveRoll }, dispatchEvents: false)
                    .WithBattleState(detached.State).WithAttackAction(action)
                    .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect).WithDetachedPreviewMode();
                if (hasAttackCheck) context = context.WithAttackCheck();
                rows[target.unit_id].ResolvedAttackOccurrences++;
                var result = damageResolver.ResolveEffects(actor, target,
                    stageEffects.Where(e => e.EffectKind == BattleEffectKind.Damage).ToArray(), context);
                successfulHits++;
                BattleEquipmentDefenseRules.RefreshAuraImmunities(detached.State, grid);
                foreach (var damage in result.DamageEvents ?? Array.Empty<DamageEventResult>())
                {
                    resourceTransfer = resourceTransfer.Include(damage);
                    hasHpDamageEvent |= damage.ResourceTransferKind != "mp";
                    rows[target.unit_id].DefenseReduction += Math.Max(damage.DefenseReduction, 0);
                    rows[target.unit_id].DirectHpDamage += Math.Max(damage.HpDamage, 0);
                    if (damage.RedirectedToUnitId != null && damage.RedirectedToUnitId != ""
                        && rows.TryGetValue(damage.RedirectedToUnitId, out var protector))
                        protector.RedirectedHpDamage += Math.Max(damage.RedirectedHpDamage, 0);
                }
            }
        }
        BattleProfessionDefenseRules.CompleteRoot(detached.State, action.RootDamageState);
        foreach (var unit in detached.State.EnumerateUnitsReadOnly())
        {
            var row = rows[unit.unit_id];
            row.HpAfter = unit.GetCurrentHp();
            row.LethalProbabilityBasisPoints = row.HpBefore > 0 && row.HpAfter <= 0 ? 10000 : 0;
            row.RecoveryHealing = Math.Max(row.HpAfter - row.HpBefore + row.DirectHpDamage + row.RedirectedHpDamage, 0);
        }
        return new BattleEquipmentDefenseCommandProjection
        {
            Units = rows,
            ResourceTransfer = resourceTransfer,
            HasHpDamageEvent = hasHpDamageEvent,
        };
    }

    private static IReadOnlyList<CombatEffectDefinition> BuildSpecialEffects(BattleUnitState actor,
        SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects, bool lastTarget, int successfulHits)
    {
        int level = Math.Max(actor.GetKnownSkillLevelTyped(skill.SkillId), 1);
        if (skill.CombatProfile.DirectionalPiercing is { } piercing)
            return BattleDirectionalPiercingRules.BuildDirectionalPiercingEffects(effects,
                piercing.GetBaseDamagePercent(level) / 100.0
                    * BattleDirectionalPiercingRules.GetDamagePercentAfterSuccessfulHits(piercing, successfulHits) / 100.0);
        if (skill.CombatProfile.LineThroughAttack is { } line)
            return BattleSkillTargetPlanRules.BuildLineThroughAttackEffects(effects,
                lastTarget ? line.GetPrimaryWeaponDiceMultiplier(level, successfulHits)
                    : line.IntermediateWeaponDiceMultiplier);
        return effects;
    }
}
