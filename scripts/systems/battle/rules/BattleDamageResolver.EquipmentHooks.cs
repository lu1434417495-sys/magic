using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal interface IBattleDamageEquipmentHook
{
    int Order { get; }

    bool OnBeforeAttackCheck(
        BattleDamageResolver resolver,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        AttackCheckInput attackCheck,
        AttackContext attackContext
    ) => true;

    DamageResolutionContext OnPrepareDamageContext(
        BattleDamageResolver resolver,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        DamageResolutionContext contextFlags
    ) => contextFlags;

    void OnPreparePreviewRoot(
        BattleDamageResolver resolver,
        BattleDamagePreviewWorkingSet workingSet,
        BattleUnitState sourcePreview,
        BattleUnitState targetPreview,
        CombatEffectDefinition effectDefinition,
        BattleAttackActionContext previewAction
    ) { }

    IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> OnFilterAndReserveBonusDice(
        BattleDamageResolver resolver,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        DamageResolutionContext damageContext,
        int sourceEffectOrdinal,
        IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> diceResults
    ) => diceResults;

    void OnCollectMitigationSources(
        BattleDamageResolver resolver,
        BattleUnitState targetUnit,
        BattleUnitState sourceUnit,
        StringName damageTag,
        BattleState battleState,
        DamageResolutionContext damageContext,
        CombatEffectDefinition effectDefinition,
        List<MitigationSourceResult> halfSources,
        List<MitigationSourceResult> immuneSources,
        IReadOnlyList<StringName> mitigationBypassDamageTags,
        IReadOnlyList<StringName> mitigationBypassTiers
    ) { }

    void OnPrimaryDamageApplied(
        BattleDamageResolver resolver,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        DamageResolutionContext contextFlags,
        DamageEventResult damageEvent,
        int hpDamage
    ) { }

    void OnPostDefensePacketPrimaryHpDamage(
        BattleDamageResolver resolver,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        DamageResolutionContext contextFlags,
        int currentEffectOrdinal,
        int hpDamage
    ) { }

    void OnChildEquipmentFollowupHpDamage(
        BattleDamageResolver resolver,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        DamageResolutionContext contextFlags,
        int currentEffectOrdinal,
        DamageEventResult childEvent,
        int childHpDamage
    ) { }
}

internal sealed class BattleDamageEquipmentHookPipeline
{
    private readonly List<IBattleDamageEquipmentHook> _hooks = new();

    public IReadOnlyList<IBattleDamageEquipmentHook> Hooks => _hooks;

    public BattleDamageEquipmentHookPipeline(IEnumerable<IBattleDamageEquipmentHook> hooks)
    {
        if (hooks != null)
        {
            foreach (IBattleDamageEquipmentHook hook in hooks)
            {
                if (hook != null)
                {
                    _hooks.Add(hook);
                }
            }
        }
        _hooks.Sort((left, right) => left.Order.CompareTo(right.Order));
    }

    public void Register(IBattleDamageEquipmentHook hook)
    {
        ArgumentNullException.ThrowIfNull(hook);
        _hooks.Add(hook);
        _hooks.Sort((left, right) => left.Order.CompareTo(right.Order));
    }

    public bool OnBeforeAttackCheck(
        BattleDamageResolver resolver,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        AttackCheckInput attackCheck,
        AttackContext attackContext
    )
    {
        for (int index = 0; index < _hooks.Count; index++)
        {
            if (
                !_hooks[index].OnBeforeAttackCheck(
                    resolver,
                    sourceUnit,
                    targetUnit,
                    effectDefinitions,
                    attackCheck,
                    attackContext
                )
            )
            {
                return false;
            }
        }
        return true;
    }

    public DamageResolutionContext OnPrepareDamageContext(
        BattleDamageResolver resolver,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        DamageResolutionContext contextFlags
    )
    {
        DamageResolutionContext current = contextFlags;
        for (int index = 0; index < _hooks.Count; index++)
        {
            current = _hooks[index].OnPrepareDamageContext(
                resolver,
                sourceUnit,
                targetUnit,
                current
            );
        }
        return current;
    }

    public void OnPreparePreviewRoot(
        BattleDamageResolver resolver,
        BattleDamagePreviewWorkingSet workingSet,
        BattleUnitState sourcePreview,
        BattleUnitState targetPreview,
        CombatEffectDefinition effectDefinition,
        BattleAttackActionContext previewAction
    )
    {
        for (int index = 0; index < _hooks.Count; index++)
        {
            _hooks[index].OnPreparePreviewRoot(
                resolver,
                workingSet,
                sourcePreview,
                targetPreview,
                effectDefinition,
                previewAction
            );
        }
    }

    public IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> OnFilterAndReserveBonusDice(
        BattleDamageResolver resolver,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        DamageResolutionContext damageContext,
        int sourceEffectOrdinal,
        IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> diceResults
    )
    {
        IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> current = diceResults;
        for (int index = 0; index < _hooks.Count; index++)
        {
            current = _hooks[index].OnFilterAndReserveBonusDice(
                resolver,
                sourceUnit,
                targetUnit,
                damageContext,
                sourceEffectOrdinal,
                current
            );
        }
        return current;
    }

    public void OnCollectMitigationSources(
        BattleDamageResolver resolver,
        BattleUnitState targetUnit,
        BattleUnitState sourceUnit,
        StringName damageTag,
        BattleState battleState,
        DamageResolutionContext damageContext,
        CombatEffectDefinition effectDefinition,
        List<MitigationSourceResult> halfSources,
        List<MitigationSourceResult> immuneSources,
        IReadOnlyList<StringName> mitigationBypassDamageTags,
        IReadOnlyList<StringName> mitigationBypassTiers
    )
    {
        for (int index = 0; index < _hooks.Count; index++)
        {
            _hooks[index].OnCollectMitigationSources(
                resolver,
                targetUnit,
                sourceUnit,
                damageTag,
                battleState,
                damageContext,
                effectDefinition,
                halfSources,
                immuneSources,
                mitigationBypassDamageTags,
                mitigationBypassTiers
            );
        }
    }

    public void OnPrimaryDamageApplied(
        BattleDamageResolver resolver,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        DamageResolutionContext contextFlags,
        DamageEventResult damageEvent,
        int hpDamage
    )
    {
        for (int index = 0; index < _hooks.Count; index++)
        {
            _hooks[index].OnPrimaryDamageApplied(
                resolver,
                sourceUnit,
                targetUnit,
                effectDefinition,
                contextFlags,
                damageEvent,
                hpDamage
            );
        }
    }

    public void OnPostDefensePacketPrimaryHpDamage(
        BattleDamageResolver resolver,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        DamageResolutionContext contextFlags,
        int currentEffectOrdinal,
        int hpDamage
    )
    {
        for (int index = 0; index < _hooks.Count; index++)
        {
            _hooks[index].OnPostDefensePacketPrimaryHpDamage(
                resolver,
                sourceUnit,
                targetUnit,
                contextFlags,
                currentEffectOrdinal,
                hpDamage
            );
        }
    }

    public void OnChildEquipmentFollowupHpDamage(
        BattleDamageResolver resolver,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        DamageResolutionContext contextFlags,
        int currentEffectOrdinal,
        DamageEventResult childEvent,
        int childHpDamage
    )
    {
        for (int index = 0; index < _hooks.Count; index++)
        {
            _hooks[index].OnChildEquipmentFollowupHpDamage(
                resolver,
                sourceUnit,
                targetUnit,
                contextFlags,
                currentEffectOrdinal,
                childEvent,
                childHpDamage
            );
        }
    }
}

public partial class BattleDamageResolver
{
    private readonly BattleDamageEquipmentHookPipeline _equipmentDamageHooks =
        CreateDefaultEquipmentDamageHooks();

    internal IReadOnlyList<IBattleDamageEquipmentHook> EquipmentDamageHooks =>
        _equipmentDamageHooks.Hooks;

    internal void RegisterEquipmentDamageHook(IBattleDamageEquipmentHook hook) =>
        _equipmentDamageHooks.Register(hook);

    private static BattleDamageEquipmentHookPipeline CreateDefaultEquipmentDamageHooks() =>
        new(
            new IBattleDamageEquipmentHook[]
            {
                new BattleHuntDamageHook(),
                new BattleSpatialEquipmentDamageHook(),
                new BattleAmbushAndMovementAttackDamageHook(),
                new BattleEquipmentSpellAndInsightDamageHook(),
            }
        );

    private sealed class BattleHuntDamageHook : IBattleDamageEquipmentHook
    {
        public int Order => 100;

        public bool OnBeforeAttackCheck(
            BattleDamageResolver resolver,
            BattleUnitState sourceUnit,
            BattleUnitState targetUnit,
            IReadOnlyList<CombatEffectDefinition> effectDefinitions,
            AttackCheckInput attackCheck,
            AttackContext attackContext
        )
        {
            BattleEquipmentHuntRules.BeginWeaponStage(
                sourceUnit,
                targetUnit,
                attackContext.Action,
                BattleAttackDeliveryRules.IncludesWeaponDamage(effectDefinitions)
            );
            return true;
        }

        public void OnPreparePreviewRoot(
            BattleDamageResolver resolver,
            BattleDamagePreviewWorkingSet workingSet,
            BattleUnitState sourcePreview,
            BattleUnitState targetPreview,
            CombatEffectDefinition effectDefinition,
            BattleAttackActionContext previewAction
        )
        {
            BattleEquipmentHuntRules.PreparePreviewRoot(
                workingSet.BattleState,
                sourcePreview,
                previewAction.RootDamageState
            );
            if (previewAction.RootDamageState.HuntPlans.Values.All(p => p.FirstWeaponActionId == 0))
            {
                BattleEquipmentHuntRules.BeginWeaponStage(
                    sourcePreview,
                    targetPreview,
                    previewAction,
                    BattleAttackDeliveryRules.IncludesWeaponDamage(new[] { effectDefinition })
                );
            }
        }

        public DamageResolutionContext OnPrepareDamageContext(
            BattleDamageResolver resolver,
            BattleUnitState sourceUnit,
            BattleUnitState targetUnit,
            DamageResolutionContext contextFlags
        )
        {
            DamageResolutionContext canonical = resolver.ResolveCanonicalDamageSourceFacts(
                contextFlags ?? DamageResolutionContext.Empty()
            );
            return canonical.WithDamageSourceFacts(
                canonical.SourceFacts with
                {
                    HuntPlan = BattleEquipmentHuntRules.CaptureSegment(
                        canonical.BattleState,
                        sourceUnit,
                        targetUnit,
                        canonical.AttackAction,
                        canonical.DamageOriginKind
                    ),
                    WeaponMaterial = sourceUnit.GetWeaponProjectionReadViewTyped().Values.Material,
                }
            );
        }

        public IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> OnFilterAndReserveBonusDice(
            BattleDamageResolver resolver,
            BattleUnitState sourceUnit,
            BattleUnitState targetUnit,
            DamageResolutionContext damageContext,
            int sourceEffectOrdinal,
            IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> diceResults
        )
        {
            BattleEquipmentHuntRules.ReserveHuntDamage(
                sourceUnit,
                targetUnit,
                damageContext.AttackAction,
                diceResults
            );
            return diceResults;
        }
    }

    private sealed class BattleSpatialEquipmentDamageHook : IBattleDamageEquipmentHook
    {
        public int Order => 200;

        public bool OnBeforeAttackCheck(
            BattleDamageResolver resolver,
            BattleUnitState sourceUnit,
            BattleUnitState targetUnit,
            IReadOnlyList<CombatEffectDefinition> effectDefinitions,
            AttackCheckInput attackCheck,
            AttackContext attackContext
        ) =>
            resolver.TryResolveIncomingAttackSpatialReaction(
                sourceUnit,
                targetUnit,
                effectDefinitions,
                attackCheck,
                attackContext
            );

        public void OnCollectMitigationSources(
            BattleDamageResolver resolver,
            BattleUnitState targetUnit,
            BattleUnitState sourceUnit,
            StringName damageTag,
            BattleState battleState,
            DamageResolutionContext damageContext,
            CombatEffectDefinition effectDefinition,
            List<MitigationSourceResult> halfSources,
            List<MitigationSourceResult> immuneSources,
            IReadOnlyList<StringName> mitigationBypassDamageTags,
            IReadOnlyList<StringName> mitigationBypassTiers
        )
        {
            resolver.AppendSpatialEquipmentMitigationSource(
                targetUnit,
                sourceUnit,
                damageTag,
                battleState,
                damageContext,
                effectDefinition,
                halfSources,
                immuneSources,
                mitigationBypassDamageTags,
                mitigationBypassTiers
            );
        }
    }

    private sealed class BattleAmbushAndMovementAttackDamageHook : IBattleDamageEquipmentHook
    {
        public int Order => 50;

        public IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> OnFilterAndReserveBonusDice(
            BattleDamageResolver resolver,
            BattleUnitState sourceUnit,
            BattleUnitState targetUnit,
            DamageResolutionContext damageContext,
            int sourceEffectOrdinal,
            IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> diceResults
        )
        {
            var reservedResults = new List<BattleEquipmentAbilityBonusDamageDiceResult>();
            foreach (BattleEquipmentAbilityBonusDamageDiceResult dice in diceResults)
            {
                if (
                    dice.AmbushCandidate != null
                    && damageContext.AttackAction?.RootDamageState
                        .GetAmbushPlan(sourceUnit.unit_id)
                        ?.TryReserve(
                            sourceUnit,
                            targetUnit.unit_id,
                            damageContext.AttackAction.ActionId.Value,
                            sourceEffectOrdinal,
                            dice.AmbushCandidate
                        ) != true
                )
                {
                    continue;
                }
                if (dice.MovementAttackCandidate is { } movementCandidate)
                {
                    BattleRootDamageCommandState root =
                        damageContext.AttackAction?.RootDamageState;
                    if (root == null)
                    {
                        continue;
                    }
                    BattleMovementAttackCommandPlan movementPlan =
                        root.GetMovementAttackPlan(sourceUnit.unit_id);
                    if (movementPlan == null)
                    {
                        movementPlan = new BattleMovementAttackCommandPlan(
                            new[] { movementCandidate }
                        );
                        root.RegisterMovementAttackPlan(
                            sourceUnit.unit_id,
                            movementPlan
                        );
                    }
                    if (
                        !movementPlan.TryReserve(
                            sourceUnit,
                            targetUnit.unit_id,
                            damageContext.AttackAction.ActionId.Value,
                            sourceEffectOrdinal,
                            movementCandidate
                        )
                    )
                    {
                        continue;
                    }
                }
                reservedResults.Add(dice);
            }
            return ReserveCommandTargetBonusBundles(
                reservedResults,
                targetUnit,
                damageContext.DamageCommandState
            );
        }

        public void OnPostDefensePacketPrimaryHpDamage(
            BattleDamageResolver resolver,
            BattleUnitState sourceUnit,
            BattleUnitState targetUnit,
            DamageResolutionContext contextFlags,
            int currentEffectOrdinal,
            int hpDamage
        )
        {
            contextFlags.AttackAction?.RootDamageState
                .GetAmbushPlan(sourceUnit.unit_id)
                ?.ObserveHpDamage(
                    targetUnit.unit_id,
                    contextFlags.AttackAction.ActionId.Value,
                    currentEffectOrdinal,
                    hpDamage
                );
        }

        public void OnChildEquipmentFollowupHpDamage(
            BattleDamageResolver resolver,
            BattleUnitState sourceUnit,
            BattleUnitState targetUnit,
            DamageResolutionContext contextFlags,
            int currentEffectOrdinal,
            DamageEventResult childEvent,
            int childHpDamage
        )
        {
            if (!string.IsNullOrEmpty(childEvent.EquipmentSourceKey))
            {
                contextFlags.AttackAction?.RootDamageState
                    .GetAmbushPlan(sourceUnit.unit_id)
                    ?.ObserveHpDamage(
                        targetUnit.unit_id,
                        contextFlags.AttackAction.ActionId.Value,
                        currentEffectOrdinal,
                        childHpDamage,
                        childEvent.EquipmentSourceKey,
                        childEvent.DamageTag
                    );
            }
            contextFlags.AttackAction?.RootDamageState
                .GetMovementAttackPlan(sourceUnit.unit_id)
                ?.ObserveHpDamage(
                    targetUnit.unit_id,
                    contextFlags.AttackAction.ActionId.Value,
                    currentEffectOrdinal,
                    childHpDamage,
                    childEvent.EquipmentSourceKey,
                    childEvent.DamageSourceGroup
                );
        }
    }

    private sealed class BattleEquipmentSpellAndInsightDamageHook : IBattleDamageEquipmentHook
    {
        public int Order => 300;

        public void OnPrimaryDamageApplied(
            BattleDamageResolver resolver,
            BattleUnitState sourceUnit,
            BattleUnitState targetUnit,
            CombatEffectDefinition effectDefinition,
            DamageResolutionContext contextFlags,
            DamageEventResult damageEvent,
            int hpDamage
        )
        {
            resolver.RecordEquipmentSpellHpLoss(
                sourceUnit,
                targetUnit,
                contextFlags,
                damageEvent,
                hpDamage
            );
            if (hpDamage > 0 && (!contextFlags.IsPreview || contextFlags.IsDetachedPreview))
            {
                BattleEquipmentInsightRules.RecordEffect(
                    sourceUnit,
                    targetUnit,
                    effectDefinition,
                    contextFlags
                );
            }
        }
    }
}
