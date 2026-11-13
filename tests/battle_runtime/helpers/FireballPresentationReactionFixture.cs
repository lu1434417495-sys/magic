using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// A controlled reaction at the real finalized-damage seam. Both runtime and scene
// tests use the production automatic-ground entry; no presentation facts are fabricated.
internal sealed class FireballPresentationReactionFixture : IBattleEquipmentCombatReactionSink
{
    private readonly BattleRuntimeModule _runtime;
    private readonly BattleUnitState _outerCaster;
    private readonly BattleUnitState _reactor;
    private readonly Vector2I _targetCoord;
    private readonly int _castLevel;
    private readonly int _triggerOnDamageNumber;
    private int _outerDamageCount;
    internal bool Fired { get; private set; }
    internal bool Applied { get; private set; }
    internal BattleGroundImpactPresentation NestedImpact { get; private set; }

    internal FireballPresentationReactionFixture(BattleRuntimeModule runtime,
        BattleUnitState outerCaster, BattleUnitState reactor, Vector2I targetCoord, int castLevel = 3,
        int triggerOnDamageNumber = 1)
    {
        _runtime = runtime;
        _outerCaster = outerCaster;
        _reactor = reactor;
        _targetCoord = targetCoord;
        _castLevel = castLevel;
        _triggerOnDamageNumber = Math.Max(1, triggerOnDamageNumber);
    }

    public bool ResolveAttackCheck(BattleEquipmentAbilityAttackCheckContext context) => false;
    public BattleEquipmentAbilityAfterHitResult ResolveAfterHit(BattleEquipmentAbilityAfterHitContext context) => new();
    public BattleEquipmentAbilityAfterHitResult ResolveHitReceived(BattleEquipmentAbilityAfterHitContext context) => new();
    public IReadOnlyList<StringName> RefreshEquipmentProjectionAfterDurabilityDestruction(
        BattleUnitState targetUnit, BattleEventBatch batch = null) => Array.Empty<StringName>();

    public bool ResolveDamageApplied(BattleEquipmentAbilityDamageAppliedContext context)
    {
        if (Fired || context?.IsPreview != false || context.SourceUnit != _outerCaster) return false;
        if (++_outerDamageCount < _triggerOnDamageNumber) return false;
        Fired = true;
        Applied = ExecuteAutoCastInReactionRoot(_runtime, CreateRequest(_reactor, _targetCoord, _castLevel), context.Batch);
        // The enclosing presentation scope consumes this child action on exit. Retain
        // its immutable outcome here only to verify damage provenance in the tests.
        NestedImpact = context.Batch.Presentations<BattleGroundImpactPresentation>().LastOrDefault(fact => fact.SourceBefore.UnitId == _reactor.unit_id);
        return Applied;
    }

    internal static bool ExecuteAutoCastInReactionRoot(BattleRuntimeModule runtime, AutoCastRequest request, BattleEventBatch batch)
    {
        bool applied = false;
        BattleReactionRootTestHelper.ExecuteInReactionRoot(runtime, batch, BattleEffectOrigin.AutoCast(request),
            () => applied = runtime._skill_orchestrator.ExecuteAutoCast(request, batch));
        return applied;
    }

    internal static AutoCastRequest CreateRequest(BattleUnitState caster, Vector2I targetCoord, int level) => new()
    {
        CasterUnitId = caster.unit_id, OwnerMemberId = "fireball_test_owner", OwnerUnitId = caster.unit_id,
        SetupId = "fireball_test_auto", InstanceId = "fireball_test_auto_instance", SourceSkillId = "fireball_test_contingency",
        SourceSkillLevel = 1, SourceSkillGrantSourceType = UnitSkillGrantSourceType.Player,
        StoredSkillId = "mage_fireball", CastLevel = level,
        TargetResolution = ContingencyTargetResolutionResult.GroundTarget(targetCoord, new[] { targetCoord }),
        ReleaseContext = new ContingencyReleaseContext
        {
            InstanceId = "fireball_test_auto_instance", SetupId = "fireball_test_auto", OwnerMemberId = "fireball_test_owner",
            OwnerUnitId = caster.unit_id, CasterUnitId = caster.unit_id, TriggerType = "affected_by_spell",
        },
    };
}
