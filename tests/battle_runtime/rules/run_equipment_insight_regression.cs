using System;
using System.Linq;
using Godot;

public partial class run_equipment_insight_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try { QualificationAndFrozenSave(); ActualDamageAndControl(); CompletionAndRefund(); }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Equipment insight regression"));
    }

    private static EquipmentSpellModifierDefinition Insight() => new()
    {
        ModifierId = "insight", QualifiedDamageTagsAny = new StringName[] { "psychic" },
        QualifiedEffectCategoriesAny = new StringName[] { "mental_attack" },
        InsightDurationTu = 120, InsightSavePenalty = 2,
        InsightEquipmentSkillIds = new StringName[] { "equipment_probe" },
        AttackBonus = 2, DynamicSaveDcBonus = 1, MpCostReductionPercent = 25,
    };
    private static CombatEffectDefinition Psychic() => BattleRuntimeEffectDefinitions.Create("damage",
        damageTag: "psychic", diceCount: 2, diceSides: 6, saveAbility: "willpower", saveDc: 15, effectTargetTeamFilter: "enemy");
    private static CombatEffectDefinition Mental() => BattleRuntimeEffectDefinitions.Create("status",
        statusId: "frightened", durationTu: 60, saveAbility: "willpower", saveDc: 15,
        effectCategories: new StringName[] { "mental_attack" }, effectTargetTeamFilter: "enemy");
    private static BattleUnitState Unit(string id, string faction, int x = 1) =>
        BattleTestFixture.BuildUnit(id, faction, new Vector2I(x, 1), currentHp: 500);
    private static BattleEquipmentSpellCast Cast(params CombatEffectDefinition[] effects) => new()
    {
        SkillId = "probe", IsSpell = true, IsDirectSpell = effects.Any(e => e.EffectKind == BattleEffectKind.Damage),
        HostilePrimaryEffects = effects, Committed = true,
        Sources = new[] { new BattleEquipmentSpellSource(Insight(), "binding", "instance", "source") },
    };
    private static BattleSaveContext SaveContext(BattleState state, int roll = 10) =>
        BattleSaveContext.WithSaveRollOverride(roll, "probe").WithEquipmentSaveModifierPorts(
            state, null, null, false, BattleDamageOriginKind.MainDirectEffect);
    private void QualificationAndFrozenSave()
    {
        var psychic = Psychic(); var mental = Mental();
        var fire = BattleRuntimeEffectDefinitions.Create("damage", damageTag: "fire", diceCount: 1, diceSides: 6);
        var cast = Cast(mental);
        _test.Eq(cast.MpCost(101), 76, "Pure mental control qualifies and discounted MP rounds upward.");
        cast.HostilePrimaryEffects = new[] { psychic, fire };
        _test.Eq(cast.MpCost(101), 101, "One unrelated hostile primary effect excludes whole-spell specialization.");
        _test.Eq(cast.SaveBonus(psychic), 1, "Per-effect specialized DC still applies to the psychic effect.");
        _test.Eq(cast.SaveBonus(fire), 0, "Specialized DC never leaks to the fire effect.");
        cast.HostilePrimaryEffects = new[] { mental, psychic };
        _test.Eq(cast.DamageBonus("psychic"), 0, "Specialization does not create a percentage damage bonus.");
        var owner = Unit("owner", "player"); var first = Unit("first", "enemy", 2); var second = Unit("second", "enemy", 3);
        var state = new BattleState(); state.SetUnit(owner); state.SetUnit(first); state.SetUnit(second);
        owner.EquipmentInsightState.Marks[first.unit_id] = 120;
        owner.EquipmentInsightState.Marks[second.unit_id] = 120;
        owner.EquipmentSpellCast = cast;
        BattleEquipmentInsightRules.Freeze(owner, cast, new[] { second, first }, first.unit_id, first.GetAnchorCoord(), 0);
        _test.Eq(cast.InsightTargetId, first.unit_id, "Primary target is frozen independently of enumeration order.");
        int previewPenalty = BattleEquipmentInsightRules.SavePenalty(owner, first, mental, SaveContext(state), false, false);
        _test.Eq(previewPenalty, -2, "The preview quotes the same penalty.");
        _test.True(owner.EquipmentInsightState.Marks.ContainsKey(first.unit_id) && !cast.InsightConsumed, "Preview never consumes a mark.");
        var save = BattleSaveResolver.ResolveSaveResult(owner, first, mental, SaveContext(state));
        _test.Eq(save.Bonus, -2, "Canonical Will saving throw consumes exactly one mark and applies -2.");
        _test.True(cast.InsightConsumed && !owner.EquipmentInsightState.Marks.ContainsKey(first.unit_id), "Real save consumes only the frozen target.");
        _test.Eq(BattleSaveResolver.ResolveSaveResult(owner, first, psychic, SaveContext(state)).Bonus, 0, "A later save in the same command has no second penalty.");
        _test.True(owner.EquipmentInsightState.Marks.ContainsKey(second.unit_id), "Other AOE targets retain their marks.");

        var immuneCast = Cast(mental, psychic); owner.EquipmentSpellCast = immuneCast;
        owner.EquipmentInsightState.Marks[first.unit_id] = 120;
        first.ReplaceSaveTagsTyped(Array.Empty<StringName>(), Array.Empty<StringName>(), new StringName[] { "frightened" });
        BattleEquipmentInsightRules.Freeze(owner, immuneCast, new[] { first }, first.unit_id, first.GetAnchorCoord(), 0);
        _test.True(BattleSaveResolver.ResolveSaveResult(owner, first, mental, SaveContext(state)).Immune, "Control immunity bypasses a real save.");
        _test.True(!immuneCast.InsightConsumed && owner.EquipmentInsightState.Marks.ContainsKey(first.unit_id), "Immune frozen save retains the mark.");
        _test.Eq(BattleSaveResolver.ResolveSaveResult(owner, first, psychic, SaveContext(state)).Bonus, 0, "No retargeting to a later effect after immunity.");
        _test.True(owner.DuplicateForPreview().EquipmentInsightState.Marks != owner.EquipmentInsightState.Marks, "Detached units own their mark dictionaries.");

        first.ReplaceSaveTagsTyped(Array.Empty<StringName>(), Array.Empty<StringName>(), Array.Empty<StringName>());
        var resumed = Cast(mental, psychic); owner.EquipmentSpellCast = resumed;
        BattleEquipmentInsightRules.Freeze(owner, resumed, new[] { first }, first.unit_id, first.GetAnchorCoord(), 0);
        var replacedMental = Mental();
        BattleEquipmentInsightRules.RebindEffects(resumed, null, new[] { replacedMental, Psychic() });
        _test.Eq(BattleSaveResolver.ResolveSaveResult(owner, first, replacedMental, SaveContext(state)).Bonus, -2,
            "Reprojected pending effects retain the frozen save ordinal and target.");
    }

    private void ActualDamageAndControl()
    {
        var source = Unit("source", "player"); var target = Unit("target", "enemy", 2);
        var state = new BattleState(); state.SetUnit(source); state.SetUnit(target);
        using var resolver = new FixedHitMaxDamageResolver();
        var effect = Psychic(); source.EquipmentSpellCast = Cast(effect);
        BattleEquipmentInsightRules.Freeze(source, source.EquipmentSpellCast, new[] { target }, target.unit_id, target.GetAnchorCoord(), 0);
        var context = DamageResolutionContext.ForSkill("probe").WithBattleState(state)
            .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect).WithSaveRollOverrides(new[] { 1 });
        target.ReplaceShieldStateTyped(100, 100, 100, "shield", target.unit_id, "shield");
        resolver.ResolveEffects(source, target, new[] { effect }, context);
        _test.Eq(source.EquipmentSpellCast.InsightAffectedTargets.Count, 0, "Shield-only loss cannot create insight.");
        target.ReplaceShieldStateTyped(0, 0, 0, "", "", "");
        resolver.ResolveEffects(source, target, new[] { effect }, context);
        _test.True(source.EquipmentSpellCast.InsightAffectedTargets.Contains(target.unit_id), "Actual positive HP damage records one target.");
        var mental = Mental(); source.EquipmentSpellCast = Cast(mental);
        BattleEquipmentInsightRules.Freeze(source, source.EquipmentSpellCast, new[] { target }, target.unit_id, target.GetAnchorCoord(), 0);
        resolver.ResolveEffects(source, target, new[] { mental }, context);
        _test.True(source.EquipmentSpellCast.InsightAffectedTargets.Contains(target.unit_id), "New effective mental control records insight without damage.");
        source.EquipmentSpellCast.InsightAffectedTargets.Clear();
        resolver.ResolveEffects(source, target, new[] { mental }, context);
        _test.Eq(source.EquipmentSpellCast.InsightAffectedTargets.Count, 0, "Identical ineffective refresh cannot create insight.");
        source.EquipmentSpellCast.InsightConsumed = true;
        target.EraseStatusEffect("frightened");
        resolver.ResolveEffects(source, target, new[] { mental }, context);
        _test.Eq(source.EquipmentSpellCast.InsightAffectedTargets.Count, 0, "A consuming command cannot mark any target again.");
    }

    private void CompletionAndRefund()
    {
        var owner = Unit("refund_owner", "player"); var target = Unit("refund_target", "enemy", 2);
        owner.attribute_snapshot.SetValue("mp_max", 1000); owner.SetCurrentMp(0);
        using var fixture = BattleTestFixture.CreateFlatBattle("insight_refund", new Vector2I(5, 5), new[] { owner }, new[] { target });
        var refund = new EquipmentSpellModifierDefinition { ModifierId = "refund", RefundTrigger = EquipmentSpellRefundTrigger.InsightConsumed,
            RefundPaidMpPercent = 20, RefundCapKind = EquipmentSpellRefundCapKind.PaidCostPercentOnly,
            RefundCooldownTu = 60, RefundMaxUsesPerBattle = 3 };
        BattleTestFixture.PublishEquipmentAbilityBinding(fixture.Runtime, new EquipmentAbilityBindingDefinition
        { BindingId = "binding", Profiles = EquipmentAbilityBindingProfileSet.Of(new[] { Insight(), refund })});
        owner.ReplaceEquipmentAbilityProjectionTyped(new[] { new BattleEquipmentAbilitySourceState
        { EffectiveInstanceKey = "source", SourceEquipmentInstanceId = "instance", SourceKind = EquipmentAbilitySourceKind.EnemyBattleOnlyEquipment,
            EquipmentDefId = "probe", AbilityIds = new() { "binding" } } }, null);
        var service = fixture.Runtime.GetEquipmentAbilityRuntimeService();
        for (int attempt = 0; attempt < 4; attempt++)
        {
            var cast = Cast(Mental()); cast.ResolutionCompleted = true; cast.InsightConsumed = true; cast.PaidMp = 200;
            cast.Sources = new[] { new BattleEquipmentSpellSource(Insight(), "binding", "instance", "source"),
                new BattleEquipmentSpellSource(refund, "binding", "instance", "source") };
            owner.EquipmentSpellCast = cast;
            BattleEquipmentSpellRules.Complete(service, owner, attempt * 60);
            BattleEquipmentSpellRules.Complete(service, owner, attempt * 60);
        }
        _test.Eq(owner.GetCurrentMp(), 120, "Three refunds use actual paid cost, exceed the old fixed 12 cap, and completion is idempotent.");
        owner.EquipmentInsightState.Marks[target.unit_id] = 120;
        owner.ClearEquipmentAbilityProjectionTyped();
        BattleEquipmentSpellRules.PruneReadiness(service, owner);
        _test.Eq(owner.EquipmentInsightState.Marks.Count, 0, "Losing the six-piece source clears marks.");
        var ledger = new BattleEquipmentSpellSource(refund, "binding", "instance", "source");
        _test.Eq(owner.GetPerBattleChargeTyped(ledger.StateKey("refund_uses")), 3, "Unequip preserves the battle refund budget.");
    }
}
