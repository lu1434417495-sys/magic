using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattleEquipmentCommandSupportRuntime
{
    internal static void ResolvePursuitOnRootCompleted(
        IBattleEquipmentAbilityRuntimePort runtime,
        BattleRootDamageCommandState root,
        BattleEventBatch batch
    )
    {
        BattleState state = runtime?.GetState();
        if (state == null || root == null || batch == null)
            return;
        BattleEquipmentCommandSupportRules.Reconcile(state);

        IReadOnlyList<BattleAttackResolutionFact> facts =
            root.GetAttackResolutions().ToArray();
        foreach (
            StringName actorId in facts
                .Where(IsOrdinaryActiveWeaponFact)
                .Select(fact => fact.AttackerUnitId)
                .Distinct()
        )
        {
            if (
                !state.TryGetUnitTyped(actorId, out BattleUnitState actor)
                || actor?.IsAlive() != true
                || BattleStatusSemanticTable.IsHardControlled(actor)
                || BattleStatusSemanticTable.HasSkipTurnControl(actor)
                || actor.HasStatusEffect(
                    BattleStatusSemanticTable.STATUS_TIME_STASIS
                )
            )
            {
                continue;
            }
            KeyValuePair<string, BattleEquipmentCommandSupportPreparation> prepared =
                actor.EquipmentTemporalState.CommandSupportPreparations
                    .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .FirstOrDefault(pair =>
                        pair.Value?.Kind == EquipmentCommandSupportKind.Pursuit
                    );
            if (prepared.Value == null)
                continue;

            foreach (
                BattleAttackResolutionFact fact in facts.Where(fact =>
                    fact.AttackerUnitId == actorId
                    && IsOrdinaryActiveWeaponFact(fact)
                    && fact.AttackSucceeded
                )
            )
            {
                if (
                    !state.TryGetUnitTyped(
                        fact.DefenderUnitId,
                        out BattleUnitState target
                    )
                    || target?.IsAlive() != true
                    || !BattleTargetTeamRules.IsUnitValidForFilter(
                        actor,
                        target,
                        BattleTypedNames.TargetFilterEnemy
                    )
                )
                {
                    continue;
                }

                BattleImmediateWeaponAttackService immediateAttack =
                    runtime.GetImmediateWeaponAttackService();
                BattleImmediateWeaponAttackPlan plan =
                    immediateAttack.PrepareCoordinatedWeaponAttack(
                        state,
                        actor,
                        target,
                        new BattleImmediateWeaponAttackEquipmentAttribution(
                            prepared.Value.TraitId,
                            prepared.Value.BindingId,
                            prepared.Value.ActionId,
                            prepared.Value.SourceEquipmentInstanceId
                        )
                    );
                if (
                    plan?.DefinitionAvailable != true
                    || !immediateAttack.Query(plan).IsAllowed
                    || !BattleSkillLineOfSightRules.HasClearTargetLine(
                        state,
                        runtime.GetGridService(),
                        actor,
                        target
                    )
                )
                {
                    continue;
                }

                actor.EquipmentTemporalState.CommandSupportPreparations.Remove(
                    prepared.Key
                );
                batch.AddChangedUnitId(actor.unit_id);
                batch.AddLogLine($"{actor.display_name} 奉诏追击 {target.display_name}。");
                using (
                    runtime.EffectExecutionContext.Push(
                        BattleEffectOrigin.EquipmentAbility()
                    )
                )
                {
                    immediateAttack.Execute(plan, batch);
                }
                return;
            }
        }
    }

    private static bool IsOrdinaryActiveWeaponFact(
        BattleAttackResolutionFact fact
    ) => fact.Origin?.OriginKind == new StringName("player_command")
        && fact.IncludesWeaponDamage
        && fact.DeliveryKind is BattleAttackDeliveryKind.MeleeWeapon
            or BattleAttackDeliveryKind.RangedWeapon;
}

internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    private bool ResolvePrepareCommandSupportAction(
        ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityActionDefinition action,
        PrepareCommandSupportActionPayloadDefinition payload,
        BattleEquipmentAbilityGrantedSkillUsedContext context
    )
    {
        BattleState state = context?.BattleState ?? _runtime?.GetState();
        BattleUnitState source = context?.SourceUnit;
        BattleUnitState target = context?.TargetUnit;
        if (
            state == null
            || source?.IsAlive() != true
            || target?.IsAlive() != true
            || activeBinding.Source == null
            || binding == null
            || action == null
            || payload == null
            || (payload.PreparationKind == EquipmentCommandSupportKind.Precision && (target != source || payload.AttackRollBonus <= 0))
            || payload.PreparationKind == EquipmentCommandSupportKind.Unknown
            || payload.DurationTu <= 0
            || payload.ReplacementGroupId == ""
            || !BattleTargetTeamRules.IsUnitValidForFilter(
                source,
                target,
                BattleTypedNames.TargetFilterAlly
            )
        )
        {
            return false;
        }

        int currentTu = Math.Max(state.timeline?.current_tu ?? 0, 0);
        int expiresAtTu = checked(currentTu + payload.DurationTu);
        int previousExpiresAtTu = 0;
        int previousAttackRollBonus = 0;
        if (
            target.EquipmentTemporalState.CommandSupportPreparations.TryGetValue(
                payload.ReplacementGroupId.ToString(),
                out BattleEquipmentCommandSupportPreparation previous
            )
            && previous != null
            && previous.Kind == payload.PreparationKind
            && previous.TargetUnitId == target.unit_id
            && previous.ExpiresAtTu > currentTu
            && BattleEquipmentCommandSupportRules.IsPreparationSourceActive(
                state,
                previous
            )
        )
        {
            previousExpiresAtTu = previous.ExpiresAtTu;
            previousAttackRollBonus = previous.AttackRollBonus;
        }

        if (context.IsPreview)
        {
            context.PreviewActionSink?.Invoke(
                new BattleEquipmentAbilityActionPreviewResult
                {
                    BindingId = binding.BindingId,
                    ActionId = action.ActionId,
                    ActionKind = EquipmentAbilityKindWire.ToWireId(action.Kind),
                    TriggerProbabilityBasisPoints = 10000,
                    Guaranteed = true,
                    Applied = previousExpiresAtTu == 0
                        || expiresAtTu > previousExpiresAtTu
                        || payload.AttackRollBonus > previousAttackRollBonus,
                    Supported = true,
                    CommandSupportPreparations = new[]
                    {
                        new BattleEquipmentCommandSupportPreview(
                            target.unit_id,
                            payload.PreparationKind,
                            previousExpiresAtTu,
                            expiresAtTu
                        ),
                    },
                }
            );
            return true;
        }

        var preparation = new BattleEquipmentCommandSupportPreparation(
            payload.PreparationKind,
            target.unit_id,
            source.unit_id,
            activeBinding.Source.EffectiveInstanceKey,
            activeBinding.Source.SourceEquipmentInstanceId,
            binding.TraitId,
            binding.BindingId,
            action.ActionId,
            payload.ReplacementGroupId,
            expiresAtTu,
            payload.AttackRollBonus
        );
        target.EquipmentTemporalState.CommandSupportPreparations[
            payload.ReplacementGroupId.ToString()
        ] = preparation;
        context.Batch?.AddChangedUnitId(target.unit_id);
        context.Batch?.AddLogLine(
            $"{target.display_name} 获得命令准备，持续至 {expiresAtTu} TU。"
        );
        return true;
    }
}
