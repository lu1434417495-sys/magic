using System.Collections.Generic;
using Godot;

public partial class run_attack_roll_modifier_bundle_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        TestPositiveAddStack();
        TestPenaltyMaxAndMinStack();
        TestMixedSignStackSumsToNetValue();
        TestBundleUsesTypedBreakdownList();
        TestExactSchemaRoundTrip();

        RequestTestExit(_test.Finish("Attack roll modifier bundle regression"));
    }

    private void TestPositiveAddStack()
    {
        var service = new BattleAttackCheckPolicyService();
        var specs = new List<BattleAttackRollModifierSpec>
        {
            BuildSpec("height", 1, "height_bonus", "add"),
            BuildSpec("height", 2, "height_bonus", "add"),
        };

        List<BattleAttackRollModifierSpec> resolved = service.ResolveStackedSpecs(specs);
        _test.Eq(resolved.Count, 1, "add stack 应合并为一条 post-stack spec。");
        _test.Eq(resolved.Count > 0 ? resolved[0].modifier_delta : 0, 3, "add stack 应同号求和。");
    }

    private void TestPenaltyMaxAndMinStack()
    {
        var service = new BattleAttackCheckPolicyService();
        var maxSpecs = new List<BattleAttackRollModifierSpec>
        {
            BuildSpec("dust_a", -1, "dust_penalty", "max"),
            BuildSpec("dust_b", -2, "dust_penalty", "max"),
        };
        List<BattleAttackRollModifierSpec> maxResolved = service.ResolveStackedSpecs(maxSpecs);
        _test.Eq(
            maxResolved.Count > 0 ? maxResolved[0].modifier_delta : 0,
            -2,
            "penalty max 应取绝对值最大的惩罚。"
        );

        var minSpecs = new List<BattleAttackRollModifierSpec>
        {
            BuildSpec("dust_a", -1, "dust_penalty", "min"),
            BuildSpec("dust_b", -2, "dust_penalty", "min"),
        };
        List<BattleAttackRollModifierSpec> minResolved = service.ResolveStackedSpecs(minSpecs);
        _test.Eq(
            minResolved.Count > 0 ? minResolved[0].modifier_delta : 0,
            -1,
            "penalty min 应取最接近 0 的惩罚。"
        );
    }

    private void TestMixedSignStackSumsToNetValue()
    {
        var service = new BattleAttackCheckPolicyService();
        var netNegativeSpecs = new List<BattleAttackRollModifierSpec>
        {
            BuildSpec("bonus", 2, "mixed_net", "add"),
            BuildSpec("penalty", -3, "mixed_net", "add"),
        };
        List<BattleAttackRollModifierSpec> netResolved =
            service.ResolveStackedSpecs(netNegativeSpecs);
        _test.Eq(netResolved.Count, 1, "同一 stack_key 混合 bonus/penalty 应求和取净值,不整组丢弃。");
        _test.Eq(
            netResolved.Count > 0 ? netResolved[0].modifier_delta : 0,
            -1,
            "+2 与 -3 并存应得净值 -1。"
        );

        var canceledSpecs = new List<BattleAttackRollModifierSpec>
        {
            BuildSpec("bonus", 1, "mixed_zero", "max"),
            BuildSpec("penalty", -1, "mixed_zero", "max"),
        };
        List<BattleAttackRollModifierSpec> canceledResolved =
            service.ResolveStackedSpecs(canceledSpecs);
        _test.Eq(
            canceledResolved.Count,
            1,
            "正负同现不论堆叠模式都走净值求和;净 0 条目保留在 breakdown 中标记冲突相抵。"
        );
        _test.Eq(
            canceledResolved.Count > 0 ? canceledResolved[0].modifier_delta : -999,
            0,
            "+1 与 -1 并存应得净值 0。"
        );
    }

    private void TestBundleUsesTypedBreakdownList()
    {
        var bundle = new BattleAttackRollModifierBundle();
        bundle.AddSpec(BuildSpec("dust", -2, "dust_attack_roll_penalty", "max"));

        _test.Eq(bundle.TotalBonus, 0, "penalty spec 不应增加 TotalBonus。");
        _test.Eq(bundle.TotalPenalty, 2, "penalty spec 应累加 TotalPenalty。");
        _test.Eq(bundle.GetEffectiveModifierDelta(), -2, "effective modifier 应为 bonus - penalty。");
        _test.Eq(bundle.Breakdown.Count, 1, "bundle breakdown 应暴露 typed IReadOnlyList。");
        _test.True(!bundle.IsEmpty(), "包含 spec 的 bundle 不应为空。");

        Godot.Collections.Dictionary payload =
            BattleAttackRollModifierProjection.ProjectBundle(bundle);
        _test.Eq(payload["effective_modifier_delta"].AsInt32(), -2, "payload 投影应保留 effective modifier。");

        var preview = new AttackPreviewData();
        preview.SetAttackRollModifierBreakdown(bundle.Breakdown);
        _test.Eq(preview.AttackRollModifierBreakdownTyped.Count, 1, "hit preview 应内部保存 typed modifier breakdown。");
        Godot.Collections.Array<Godot.Collections.Dictionary> projected =
            preview.AttackRollModifierBreakdown;
        projected.Clear();
        _test.Eq(
            preview.AttackRollModifierBreakdownTyped.Count,
            1,
            "修改投影 Array 不应影响 typed breakdown 状态。"
        );
        _test.Eq(
            preview.BuildAttackRollModifierBreakdownPayload().Count,
            1,
            "projection helper 应按 typed breakdown 生成 Godot payload。"
        );

        var payloadPreview = new AttackPreviewData();
        payloadPreview.SetAttackRollModifierBreakdownPayload(bundle.BuildBreakdownPayload());
        _test.Eq(
            payloadPreview.AttackRollModifierBreakdownTyped.Count,
            1,
            "Godot payload 只应在边界解析为 typed breakdown。"
        );
    }

    private void TestExactSchemaRoundTrip()
    {
        BattleAttackRollModifierSpec payloadSpec = BuildSpec(
            "dust",
            -2,
            "dust_attack_roll_penalty",
            "max"
        );
        payloadSpec.coverage_mode = "attack_ray";
        payloadSpec.attack_delivery_filter = "ranged_attack";
        payloadSpec.applies_to = "attack_disadvantage";
        BattleAttackRollModifierSpec clone = payloadSpec.Clone();
        _test.Eq(clone.coverage_mode, new StringName("attack_ray"), "clone should retain coverage_mode.");
        _test.Eq(clone.attack_delivery_filter, new StringName("ranged_attack"), "clone should retain attack_delivery_filter.");
        _test.Eq(clone.applies_to, new StringName("attack_disadvantage"), "clone should retain applies_to.");
        Dictionary<string, object> trace = payloadSpec.ToTraceDictionary();
        _test.Eq(trace["coverage_mode"]?.ToString() ?? "", "attack_ray", "trace should retain coverage_mode.");
        _test.Eq(trace["attack_delivery_filter"]?.ToString() ?? "", "ranged_attack", "trace should retain attack_delivery_filter.");
        _test.Eq(trace["applies_to"]?.ToString() ?? "", "attack_disadvantage", "trace should retain applies_to.");
        Godot.Collections.Dictionary payload =
            BattleAttackRollModifierProjection.ProjectSpec(payloadSpec);
        payload.Remove("effective_modifier_delta");

        BattleAttackRollModifierSpec restored = BattleAttackRollModifierSpec.FromDictionary(payload);
        _test.True(restored != null, "exact schema payload 应恢复为 typed modifier spec。");
        _test.Eq(restored?.modifier_delta ?? 0, -2, "typed modifier spec roundtrip 应保留 modifier_delta。");
        _test.Eq(restored?.coverage_mode ?? default, new StringName("attack_ray"), "exact roundtrip should retain coverage_mode.");
        _test.Eq(restored?.attack_delivery_filter ?? default, new StringName("ranged_attack"), "exact roundtrip should retain attack_delivery_filter.");
        _test.Eq(restored?.applies_to ?? default, new StringName("attack_disadvantage"), "exact roundtrip should retain applies_to.");

        payload["unexpected"] = true;
        _test.True(BattleAttackRollModifierSpec.FromDictionary(payload) == null, "exact schema 应拒绝额外字段。");

        Godot.Collections.Dictionary invalidTargetFilterPayload =
            BattleAttackRollModifierProjection.ProjectSpec(
                BuildSpec("dust", -2, "dust_attack_roll_penalty", "max")
            );
        invalidTargetFilterPayload.Remove("effective_modifier_delta");
        invalidTargetFilterPayload["target_team_filter"] = "hostile";
        _test.True(
            BattleAttackRollModifierSpec.FromDictionary(invalidTargetFilterPayload) == null,
            "modifier spec 不应接受 hostile 作为 target_team_filter。"
        );
        _test.True(
            BattleAttackRollModifierSpec.FromPartialDictionary(
                new Godot.Collections.Dictionary { ["target_team_filter"] = "friendly" }
            ) == null,
            "partial modifier spec 不应接受 friendly 作为 target_team_filter。"
        );

        Godot.Collections.Dictionary invalidStackModePayload =
            BattleAttackRollModifierProjection.ProjectSpec(
                BuildSpec("dust", -2, "dust_attack_roll_penalty", "max")
            );
        invalidStackModePayload.Remove("effective_modifier_delta");
        invalidStackModePayload["stack_mode"] = "legacy_add";
        _test.True(
            BattleAttackRollModifierSpec.FromDictionary(invalidStackModePayload) == null,
            "modifier spec 不应把未知 stack_mode 静默当作默认 add。"
        );
        _test.True(
            BattleAttackRollModifierSpec.FromPartialDictionary(
                new Godot.Collections.Dictionary { ["endpoint_mode"] = "legacy_either" }
            ) == null,
            "partial modifier spec 不应把未知 endpoint_mode 静默当作 either。"
        );
        _test.True(
            BattleAttackRollModifierSpec.FromPartialDictionary(
                new Godot.Collections.Dictionary { ["footprint_mode"] = "legacy_any" }
            ) == null,
            "partial modifier spec 不应把未知 footprint_mode 静默当作 any_cell。"
        );

        BattleAttackRollModifierSpec partial = BattleAttackRollModifierSpec.FromPartialDictionary(
            new Godot.Collections.Dictionary { ["modifier_delta"] = -2 }
        );
        _test.True(partial != null, "partial modifier spec 应允许只提供局部字段。");
        _test.Eq(partial?.modifier_delta ?? 0, -2, "partial modifier spec 应解析显式字段。");
        _test.Eq(partial?.stack_mode ?? default, new StringName("add"), "partial modifier spec 应保留 stack_mode 默认值。");
        _test.Eq(partial?.target_team_filter ?? default, new StringName("any"), "partial modifier spec 应保留 target_team_filter 默认值。");
        _test.Eq(partial?.coverage_mode ?? default, new StringName("endpoint"), "partial modifier spec 应保留 endpoint coverage 默认值。");
        _test.Eq(partial?.attack_delivery_filter ?? default, new StringName("any"), "partial modifier spec 应保留 delivery filter 默认值。");

        BattleAttackRollModifierSpec sand = BattleAttackRollModifierSpec.FromPartialDictionary(
            new Godot.Collections.Dictionary
            {
                ["coverage_mode"] = "attack_ray",
                ["attack_delivery_filter"] = "ranged_attack",
                ["applies_to"] = "attack_disadvantage",
            }
        );
        _test.True(sand != null, "typed sand ray disadvantage fields should parse together.");
        Godot.Collections.Dictionary partialProjection =
            BattleAttackRollModifierProjection.ProjectPartialSpec(sand);
        _test.Eq(partialProjection["coverage_mode"].AsString(), "attack_ray", "partial projection should retain coverage_mode.");
        _test.Eq(partialProjection["attack_delivery_filter"].AsString(), "ranged_attack", "partial projection should retain attack_delivery_filter.");
        _test.Eq(partialProjection["applies_to"].AsString(), "attack_disadvantage", "partial projection should retain applies_to.");
        var sandBundle = new BattleAttackRollModifierBundle();
        sandBundle.AddSpec(sand);
        _test.True(sandBundle.HasDisadvantage, "attack_disadvantage should contribute one boolean disadvantage.");
        _test.False(sandBundle.HasNonTerrainDisadvantage, "attack_ray contribution should remain distinct from nonterrain disadvantage.");
    }

    private BattleAttackRollModifierSpec BuildSpec(
        StringName sourceId,
        int delta,
        StringName stackKey,
        StringName stackMode
    )
    {
        return new BattleAttackRollModifierSpec
        {
            source_domain = "terrain",
            source_id = sourceId,
            source_instance_id = sourceId.ToString(),
            label = sourceId.ToString(),
            modifier_delta = delta,
            stack_key = stackKey,
            stack_mode = stackMode,
            roll_kind_filter = "spell_attack",
            endpoint_mode = "either",
            target_team_filter = "any",
            footprint_mode = "any_cell",
            coverage_mode = "endpoint",
            attack_delivery_filter = "any",
            applies_to = "attack_roll",
        };
    }

}
