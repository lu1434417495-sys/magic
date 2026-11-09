using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using Godot;

public partial class run_practice_content_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            var snapshot = GameSessionTestFactory.GetProcessSnapshot();
            var registry = new PracticeContentRegistry();
            registry.Rebuild(snapshot.Skills, snapshot.IdentityCatalog);
            _test.Eq(registry.GetValidationErrors().Count, 0, $"Production practice content must validate: {string.Join(" | ", registry.GetValidationErrors())}");
            var catalog = registry.GetDefinition();
            _test.True(catalog != null, "A valid catalog is published.");
            if (catalog == null) return;
            _test.Eq(catalog.Methods.Count, 16, "All sixteen practice methods are present.");
            _test.Eq(catalog.Identities.Count, 45, "All 45 subraces are present.");
            int stageCount = 0;
            foreach (var identity in catalog.Identities.Values) stageCount += identity.Stages.Count;
            _test.Eq(stageCount, 211, "All 211 identity stages are present.");
            AssertMatureTradeoff(catalog, "meditation_single_flame", "basic_meditation");
            AssertMatureTradeoff(catalog, "meditation_clear_stream", "meditation_deep_reservoir");
            AssertMatureTradeoff(catalog, "meditation_unified_mind", "meditation_boundless_vault");
            AssertMatureTradeoff(catalog, "cultivation_quick_breath", "basic_cultivation");
            var method = catalog.Methods[new StringName("basic_meditation")];
            bool rejected = false;
            try { ((IList<int>)method.CapacityPercent)[0] = 999; }
            catch (NotSupportedException) { rejected = true; }
            _test.True(rejected, "Method arrays are immutable to consumers.");
            _test.Eq(method.CapacityPercent[0], 100, "The attempted mutation does not alter content.");
            rejected = false;
            try { ((IDictionary<StringName, PracticeMethodDefinition>)catalog.Methods).Clear(); }
            catch (NotSupportedException) { rejected = true; }
            _test.True(rejected, "The catalog map is immutable to consumers.");
            var original = new GodotContentJsonSourceReader().ReadUtf8Documents("res://data/configs/json/practice")[0].Utf8Json;
            AssertInvalid(snapshot, original, node => node["methods"][0]["recovery_percent"] = -1, "Negative percentage");
            AssertInvalid(snapshot, original, node => node["identities"][0]["stages"].AsArray().RemoveAt(0), "Missing stage");
            AssertInvalid(snapshot, original, node => node["methods"][0]["skill_id"] = "missing_skill", "Missing skill");
            AssertInvalid(snapshot, original, node => node["methods"][0]["unexpected"] = true, "Unknown field");
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Practice content regression")); }
    }
    private void AssertMatureTradeoff(PracticeCatalogDefinition catalog, string fastId, string deepId)
    {
        var fast = catalog.Methods[new StringName(fastId)];
        var deep = catalog.Methods[new StringName(deepId)];
        _test.True(fast.CapacityPercent[5] < deep.CapacityPercent[5],
            $"{fastId} keeps a smaller mature pool than {deepId}.");
        _test.True(fast.CapacityPercent[5] * fast.RecoveryPercent > deep.CapacityPercent[5] * deep.RecoveryPercent,
            $"{fastId} must recover more at its own mature pool, so its long-term resource tradeoff survives.");
    }
    private void AssertInvalid(ContentSnapshot snapshot, string json, Action<JsonNode> mutate, string label)
    {
        var node = JsonNode.Parse(json);
        mutate(node);
        var registry = new PracticeContentRegistry(new Source(node.ToJsonString()));
        registry.Rebuild(snapshot.Skills, snapshot.IdentityCatalog);
        _test.True(registry.GetValidationErrors().Count > 0, $"{label} is rejected.");
        _test.True(registry.GetDefinition() == null, $"{label} cannot publish a partial catalog.");
    }
    private sealed class Source : IContentJsonSourceReader
    {
        private readonly string _json;
        internal Source(string json) => _json = json;
        public IReadOnlyList<ContentJsonSourceText> ReadUtf8Documents(string directoryPath) =>
            new[] { new ContentJsonSourceText("fixture.json", _json) };
    }
}
