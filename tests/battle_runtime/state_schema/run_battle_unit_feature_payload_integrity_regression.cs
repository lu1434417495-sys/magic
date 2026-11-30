using System;
using System.Collections.Generic;
using Godot;

public partial class run_battle_unit_feature_payload_integrity_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            var unit = BattleUnitTestBuilder.Create("unit").WithVitals(20, 20).Build();
            TestProfessionFeatureOwnership(unit);
            TestPredeterminedRollGrantIdentity(unit);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected combat feature payload failure: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Battle unit feature payload integrity regression"));
        }
    }

    private void TestProfessionFeatureOwnership(BattleUnitState unit)
    {
        unit.ProfessionFeatureState.ReplaceProjection(new ActiveProfessionFeature[]
        {
            Feature("endurance", new ProfessionAttributeBonusEffect(4, 6)),
            Feature("armor", new ProfessionPhysicalReductionEffect(3, 90)),
            Feature("discipline", new ProfessionStaminaDiscountEffect(20, "melee")),
            Feature("resolve", new ProfessionSaveBonusEffect(new StringName[] { "frightened" }, 2)),
            Feature("recovery", new ProfessionLowHealthRecoveryEffect(30, 4, 3)),
        }, new Dictionary<StringName, StringName> { ["core_skill"] = "warrior" });
        unit.ProfessionDefenseNextEligibleTu = 600;
        unit.ProfessionDeathSequence = (long)int.MaxValue + 8;
        unit.UsedProfessionRecoveryFeatureIds.Add("warrior:recovery");

        var control = Decode(unit.BuildSnapshotPlain());
        _test.Eq(control?.ProfessionFeatures.Count, 5, "Restore retains all typed profession feature effects.");
        _test.Eq(control?.ProfessionDeathSequence, unit.ProfessionDeathSequence, "Restore preserves the 64-bit death identity.");
        _test.True(control?.UsedProfessionRecoveryFeatureIds.Contains("warrior:recovery") == true,
            "Restore retains the spent recovery feature.");

        const string block = "profession_features";
        var duplicate = Copy(unit);
        var duplicateFeatures = List(Map(duplicate[block])["features"]);
        duplicateFeatures.Add(duplicateFeatures[0]);
        Reject(duplicate, "duplicate profession feature identity");
    }

    private void TestPredeterminedRollGrantIdentity(BattleUnitState unit)
    {
        var attack = new BattlePredeterminedRollPreparation(
            (long)int.MaxValue + 1, PredeterminedCheckKind.Attack, 20, "caster", unit.unit_id, "attack_grant", 90, 0);
        var save = new BattlePredeterminedRollPreparation(
            (long)int.MaxValue + 2, PredeterminedCheckKind.SavingThrow, 1, "caster", unit.unit_id, "save_grant", 120, 3);
        unit.PredeterminedRolls.Set(attack);
        unit.PredeterminedRolls.Set(save);

        var restored = Decode(unit.BuildSnapshotPlain());
        _test.Eq(restored?.PredeterminedRolls.Get(PredeterminedCheckKind.Attack), attack,
            "Restore preserves the attack grant independently of the save grant.");
        _test.Eq(restored?.PredeterminedRolls.Get(PredeterminedCheckKind.SavingThrow), save,
            "Restore preserves save roll ownership and deferred recovery.");

        const string block = "predetermined_rolls";
        var conflictingId = Copy(unit);
        Map(List(conflictingId[block])[1])["grant_id"] = attack.GrantId;
        Reject(conflictingId, "reuse of one grant identity for two check kinds");

        var conflictingKind = Copy(unit);
        Map(List(conflictingKind[block])[1])["check_kind"] = (int)PredeterminedCheckKind.Attack;
        Reject(conflictingKind, "two grants for one check kind");

        var truncated = Copy(unit);
        Map(List(truncated[block])[1]).Remove("mp_recovery");
        Reject(truncated, "incomplete save grant cannot lose its deferred recovery");
    }

    private static ActiveProfessionFeature Feature(StringName id, ProfessionFeatureEffect effect) =>
        new("warrior", id, id.ToString(), "", 20, effect);

    private static Dictionary<string, object> Copy(BattleUnitState unit) =>
        RuntimePlainPayload.CloneDictionary(unit.BuildSnapshotPlain());

    private static Dictionary<string, object> Map(object value) => (Dictionary<string, object>)value;

    private static List<object> List(object value) => (List<object>)value;

    private static BattleUnitState Decode(IReadOnlyDictionary<string, object> payload)
    {
        using var lease = RuntimePlainPayload.ProjectDictionaryLease(
            payload, "combat-feature-integrity", LifetimeDomain.Request, "combat-feature-integrity"
        );
        return BattleUnitState.FromDictionary(lease.Value);
    }

    private void Reject(IReadOnlyDictionary<string, object> payload, string description) =>
        _test.True(Decode(payload) == null, $"Reject {description}.");
}
