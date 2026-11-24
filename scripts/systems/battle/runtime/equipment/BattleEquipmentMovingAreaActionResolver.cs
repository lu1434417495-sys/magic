using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleEquipmentMovingAreaActionResolver
{
    private IBattleEquipmentAbilityRuntimePort _runtime;

    internal BattleEquipmentMovingAreaActionResolver(IBattleEquipmentAbilityRuntimePort runtime)
    {
        _runtime = runtime;
    }

    internal AttackEffectResolutionResult ResolveContact(
        BattleEquipmentMovingAreaActivationState activation,
        BattleUnitState source,
        BattleUnitState target,
        BattleState state,
        BattleEventBatch batch
    )
    {
        CombatEffectDefinition effect = BuildEffect(activation);
        if (
            _runtime?.GetDamageResolver() == null
            || source == null
            || target == null
            || state == null
            || effect == null
        )
        {
            return default;
        }

        return _runtime.GetDamageResolver().ResolveEffects(
            source,
            target,
            new[] { effect },
            DamageResolutionContext.Empty()
                .WithBattleState(state)
                .WithDamageOriginKind(BattleDamageOriginKind.EquipmentDirectReaction)
                .WithDamageApplicationHookContext(
                    batch,
                    BattleEffectOrigin.EquipmentDirectReaction()
                )
        );
    }

    internal BattleDamagePreviewResult PreviewContact(
        BattleEquipmentMovingAreaActivationState activation,
        BattleDamagePreviewWorkingSet workingSet
    )
    {
        CombatEffectDefinition effect = BuildEffect(activation);
        if (_runtime?.GetDamageResolver() == null || workingSet == null || effect == null)
            return null;
        return _runtime.GetDamageResolver().PreviewDamageEffectOnWorkingSetTyped(
            workingSet,
            effect,
            DamageResolutionContext.Empty()
                .WithBattleState(workingSet.BattleState)
                .WithDamageOriginKind(BattleDamageOriginKind.EquipmentDirectReaction)
                .WithDetachedPreviewMode()
        );
    }

    internal static int ResolveFrozenSaveDc(
        BattleUnitState source,
        EquipmentMovingAreaDefinition definition
    )
    {
        if (source == null || definition?.RequiresSave != true)
            return 0;
        CombatEffectDefinition effect = BattleRuntimeEffectDefinitions.ScalingSave(
            0,
            definition.SaveDcMode,
            definition.SaveDcSourceAbility,
            definition.SaveDcBonus,
            definition.SaveAbility,
            definition.SaveTag
        );
        return BattleSaveResolver.ResolveSaveDc(
            source,
            effect,
            BattleSaveContext.ForSkill(definition.ActivationSkillId)
        );
    }

    private static CombatEffectDefinition BuildEffect(
        BattleEquipmentMovingAreaActivationState activation
    )
    {
        if (
            activation == null
            || activation.DamageDiceCount <= 0
            || activation.DamageDiceSides <= 0
            || activation.DamageTag == ""
        )
        {
            return null;
        }

        IReadOnlyList<StringName> bypassTiers = activation.IgnoreHalfResistance
            ? new[] { new StringName("half") }
            : Array.Empty<StringName>();
        IReadOnlyList<StringName> bypassDamageTags = activation.IgnoreHalfResistance
            ? new[] { activation.DamageTag }
            : Array.Empty<StringName>();
        return BattleRuntimeEffectDefinitions.Create(
            effectType: "damage",
            damageTag: activation.DamageTag,
            diceCount: activation.DamageDiceCount,
            diceSides: activation.DamageDiceSides,
            saveDc: activation.SaveDc,
            saveDcMode: activation.SaveDc > 0 ? new StringName("static") : default,
            saveAbility: activation.SaveAbility,
            savePartialOnSuccess: activation.HalfDamageOnSaveSuccess,
            saveTag: activation.SaveTag,
            saveFailureStatusId: activation.SaveFailureStatusId,
            appliedStatusDurationTu: activation.SaveFailureStatusDurationTu,
            mitigationBypassDamageTags: bypassDamageTags,
            mitigationBypassTiers: bypassTiers,
            payload: EmptyCombatEffectPayloadDefinition.Instance
        );
    }

    internal void Dispose() => _runtime = null;
}
