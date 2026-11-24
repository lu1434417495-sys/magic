using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal readonly record struct BattleEquipmentAttackAttemptRetaliationPreview(
    StringName WearerUnitId,
    StringName AttackerUnitId,
    StringName BindingId,
    StringName ReactionId,
    int TriggerChanceBasisPoints,
    int SaveSuccessChanceBasisPoints,
    int DamageOnSaveFailure,
    int DamageOnSaveSuccess,
    int ExpectedDamageOnQualifiedAttempt
);

internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    internal IReadOnlyList<BattleEquipmentAttackAttemptRetaliationPreview>
        PreviewAttackAttemptRetaliations(BattleRootDamageCommandState root)
    {
        BattleState state = _runtime?.GetState();
        if (state == null || root == null)
            return Array.Empty<BattleEquipmentAttackAttemptRetaliationPreview>();

        var previews = new List<BattleEquipmentAttackAttemptRetaliationPreview>();
        foreach (AttackAttemptPair pair in CollectAttackAttemptPairs(state, root))
        {
            AttackAttemptCandidate candidate = SelectAttackAttemptCandidate(state, pair);
            if (candidate == null)
                continue;
            EquipmentAttackAttemptRetaliationDefinition definition = candidate.Definition;
            CombatEffectDefinition effect = BuildAttackAttemptRetaliationEffect(definition);
            BattleSaveContext saveContext = _damageResolver.AttachEquipmentSaveModifierPorts(
                BattleSaveContext.Empty,
                state,
                isPreview: true,
                origin: BattleDamageOriginKind.EquipmentDirectReaction
            );
            BattleSaveProbabilityResult save = BattleSaveResolver.EstimateSaveSuccessProbabilityResult(
                pair.Wearer,
                pair.Attacker,
                effect,
                saveContext
            );
            int full = BattleEquipmentAttackAttemptRetaliationRules.AverageDamage(
                definition.DamageDiceCount,
                definition.DamageDiceSides
            );
            int half = definition.HalfDamageOnSaveSuccess ? full / 2 : full;
            int saveSuccess = save.HasSave ? save.SuccessProbabilityBasisPoints : 0;
            int expectedAfterSave = (
                full * (10_000 - saveSuccess) + half * saveSuccess
            ) / 10_000;
            previews.Add(new BattleEquipmentAttackAttemptRetaliationPreview(
                pair.Wearer.unit_id,
                pair.Attacker.unit_id,
                candidate.Binding.BindingId,
                definition.ReactionId,
                definition.ChanceBasisPoints,
                saveSuccess,
                full,
                half,
                expectedAfterSave * definition.ChanceBasisPoints / 10_000
            ));
        }
        return previews.AsReadOnly();
    }

    internal void ResolveAttackAttemptRetaliations(
        BattleRootDamageCommandState root,
        BattleEventBatch batch
    )
    {
        BattleState state = _runtime?.GetState();
        if (state == null || root == null || batch == null)
            return;

        foreach (AttackAttemptPair pair in CollectAttackAttemptPairs(state, root))
        {
            AttackAttemptCandidate candidate = SelectAttackAttemptCandidate(state, pair);
            if (candidate == null)
                continue;

            EquipmentAttackAttemptRetaliationDefinition definition = candidate.Definition;
            int now = Math.Max(state.timeline?.current_tu ?? 0, 0);
            string cooldownKey = BattleEquipmentAttackAttemptRetaliationRules.CooldownKey(
                candidate.Active.Source,
                candidate.Binding,
                definition,
                pair.Attacker.unit_id
            );
            state.EquipmentRetaliationState.NextEligibleTuBySourceReactionAttacker[cooldownKey] =
                checked(now + definition.TargetCooldownTu);

            if (!RollGatePasses(BuildAttackAttemptRollGate(definition),
                    candidate.Binding.BindingId, definition.ReactionId, "", 0, null))
            {
                continue;
            }

            batch.AddLogLine($"{pair.Wearer.display_name} 的装备反噬回应了 {pair.Attacker.display_name} 的攻击。" );
            CombatEffectDefinition effect = BuildAttackAttemptRetaliationEffect(definition);
            BattleEffectOrigin origin = BattleEffectOrigin.EquipmentDirectReaction();
            AttackEffectResolutionResult result;
            using (_runtime.EffectExecutionContext.Push(origin))
            {
                result = _damageResolver.ResolveEffects(
                    pair.Wearer,
                    pair.Attacker,
                    new[] { effect },
                    DamageResolutionContext.Empty()
                        .WithBattleState(state)
                        .WithDamageOriginKind(BattleDamageOriginKind.EquipmentDirectReaction)
                        .WithDamageApplicationHookContext(batch, origin)
                );
            }
            batch.AddChangedUnitId(pair.Attacker.unit_id);
            _runtime.AppendDamageResultLogLines(
                batch,
                "装备反噬",
                pair.Attacker.display_name,
                result
            );
            if (!pair.Attacker.IsAlive())
            {
                _runtime.HandleUnitDefeatedByRuntimeEffect(
                    pair.Attacker,
                    pair.Wearer,
                    batch,
                    $"{pair.Attacker.display_name} 被装备反噬击倒。",
                    new BattleDefeatHandlingOptions(recordEnemyDefeatedAchievement: true)
                );
            }
        }
    }

    private IEnumerable<AttackAttemptPair> CollectAttackAttemptPairs(
        BattleState state,
        BattleRootDamageCommandState root
    )
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (BattleAttackResolutionFact fact in root.GetAttackResolutions())
        {
            if (!BattleEquipmentAttackAttemptRetaliationRules.IsOrdinaryWeaponAttackAttempt(fact))
                continue;
            string pairKey = $"{fact.DefenderUnitId}\u001f{fact.AttackerUnitId}";
            if (!seen.Add(pairKey)
                || !state.TryGetUnitTyped(fact.DefenderUnitId, out BattleUnitState wearer)
                || !state.TryGetUnitTyped(fact.AttackerUnitId, out BattleUnitState attacker))
            {
                continue;
            }
            yield return new AttackAttemptPair(wearer, attacker);
        }
    }

    private AttackAttemptCandidate SelectAttackAttemptCandidate(
        BattleState state,
        AttackAttemptPair pair
    ) => CollectActiveBindings(pair.Wearer)
        .SelectMany(active => (active.Binding?.GetProfiles<EquipmentAttackAttemptRetaliationDefinition>()
                ?? Array.Empty<EquipmentAttackAttemptRetaliationDefinition>())
            .Select(definition => new AttackAttemptCandidate(active, active.Binding, definition)))
        .Where(candidate => BattleEquipmentAttackAttemptRetaliationRules.IsAvailable(
            state,
            _runtime?.GetGridService(),
            pair.Wearer,
            pair.Attacker,
            candidate.Definition,
            candidate.Active.Source,
            candidate.Binding
        ))
        .OrderByDescending(candidate => candidate.Definition.Priority)
        .ThenBy(candidate => candidate.Binding.BindingId.ToString(), StringComparer.Ordinal)
        .ThenBy(candidate => candidate.Definition.ReactionId.ToString(), StringComparer.Ordinal)
        .ThenBy(candidate => candidate.Active.Source.EffectiveInstanceKey.ToString(), StringComparer.Ordinal)
        .FirstOrDefault();

    private static EquipmentRollGateDefinition BuildAttackAttemptRollGate(
        EquipmentAttackAttemptRetaliationDefinition definition
    ) => new()
    {
        RngStream = "equipment_attack_attempt_retaliation",
        Roll = new DiceExpressionDefinition
        {
            Terms = Array.AsReadOnly(new[]
            {
                new DiceExpressionTermDefinition { DiceCount = 1, DiceSides = 10_000 },
            }),
        },
        Compare = "lte",
        Threshold = definition.ChanceBasisPoints,
    };

    private static CombatEffectDefinition BuildAttackAttemptRetaliationEffect(
        EquipmentAttackAttemptRetaliationDefinition definition
    ) => BattleRuntimeEffectDefinitions.Create(
        effectType: "damage",
        damageTag: definition.DamageTag,
        diceCount: definition.DamageDiceCount,
        diceSides: definition.DamageDiceSides,
        saveDc: definition.SaveDc,
        saveDcMode: definition.SaveDcMode,
        saveDcSourceAbility: definition.SaveDcSourceAbility,
        saveDcBonus: definition.SaveDcBonus,
        saveAbility: definition.SaveAbility,
        savePartialOnSuccess: definition.HalfDamageOnSaveSuccess,
        saveTag: definition.SaveTag,
        payload: EmptyCombatEffectPayloadDefinition.Instance
    );

    private sealed record AttackAttemptPair(
        BattleUnitState Wearer,
        BattleUnitState Attacker
    );

    private sealed record AttackAttemptCandidate(
        ActiveEquipmentAbilityBinding Active,
        EquipmentAbilityBindingDefinition Binding,
        EquipmentAttackAttemptRetaliationDefinition Definition
    );
}
