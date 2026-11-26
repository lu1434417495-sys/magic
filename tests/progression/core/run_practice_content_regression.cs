using System;
using System.Collections.Generic;
using System.Linq;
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
            _test.Eq(catalog.Affixes.Count, 48, "All 48 practice affixes are present.");
            _test.Eq(catalog.Harmony.Tiers.Count, 4, "The four-tier harmony gate is present.");
            _test.True(snapshot.Skills.TryGetValue(new StringName("aura_activation"), out SkillDefinition auraActivation),
                "The innate aura activation skill is present in the production skill snapshot.");
            if (auraActivation != null)
            {
                _test.Eq(auraActivation.LearnSource, (StringName)"internal", "Aura activation uses the internal grant source.");
                _test.True(auraActivation.CanUseInCombat(), "Aura activation is selectable once granted.");
                _test.True(auraActivation.HasTag("martial") && auraActivation.HasTag("aura_stance")
                    && !auraActivation.HasTag("meditation") && !auraActivation.HasTag("cultivation"),
                    "The active stance stays outside the exclusive passive practice tracks.");
                _test.Eq(auraActivation.RuntimeBehaviorKind, SkillRuntimeBehaviorKind.PracticeAuraActivation,
                    "The production skill projects a typed activation behavior.");
                _test.True(auraActivation.CombatProfile != null
                    && auraActivation.CombatProfile.TargetTeamFilter == (StringName)"self"
                    && auraActivation.CombatProfile.TargetSelectionMode == (StringName)"self"
                    && auraActivation.CombatProfile.EffectDefinitions.Count == 0,
                    "Aura activation is a self-targeted stance with dedicated runtime behavior.");
            }
            int stageCount = 0;
            foreach (var identity in catalog.Identities.Values) stageCount += identity.Stages.Count;
            _test.Eq(stageCount, 211, "All 211 identity stages are present.");
            var method = catalog.Methods[new StringName("basic_meditation")];
            bool rejected = false;
            try { ((IList<int>)method.UnlockLevels)[0] = 999; }
            catch (NotSupportedException) { rejected = true; }
            _test.True(rejected, "Method arrays are immutable to consumers.");
            _test.Eq(method.UnlockLevels[0], 0, "The attempted mutation does not alter content.");
            rejected = false;
            try { ((IDictionary<StringName, PracticeMethodDefinition>)catalog.Methods).Clear(); }
            catch (NotSupportedException) { rejected = true; }
            _test.True(rejected, "The catalog map is immutable to consumers.");
            var source = new GodotContentJsonSourceReader().ReadUtf8Documents("res://data/configs/json/practice");
            AssertInvalid(snapshot, source, "content.json", node => node["methods"][0]["recovery_percent"] = -1,
                "Negative percentage", "invalid method");
            AssertInvalid(snapshot, source, "content.json", node => node["identities"][0]["stages"].AsArray().RemoveAt(0),
                "Missing stage", "stages do not match profile");
            AssertInvalid(snapshot, source, "content.json", node => node["methods"][0]["skill_id"] = "missing_skill",
                "Missing skill", "method 'missing_skill' references an invalid practice skill");
            AssertInvalid(snapshot, source, "affixes.json", node => node["affixes"][0]["unexpected"] = true,
                "Unknown field", "unexpected");
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Practice content regression")); }
    }
    private void AssertInvalid(ContentSnapshot snapshot, IReadOnlyList<ContentJsonSourceText> documents,
        string fileName, Action<JsonNode> mutate, string label, string diagnostic)
    {
        var altered = new List<ContentJsonSourceText>(documents);
        int index = altered.FindIndex(document => document.FilePath.EndsWith(fileName, StringComparison.Ordinal));
        _test.True(index >= 0, $"{fileName} fixture is available.");
        if (index < 0) return;
        var node = JsonNode.Parse(altered[index].Utf8Json);
        mutate(node);
        altered[index] = new ContentJsonSourceText(altered[index].FilePath, node.ToJsonString());
        var registry = new PracticeContentRegistry(new Source(altered));
        registry.Rebuild(snapshot.Skills, snapshot.IdentityCatalog);
        var errors = registry.GetValidationErrors();
        _test.True(errors.Any(error => error.Contains(diagnostic, StringComparison.Ordinal)),
            $"{label} must report its import failure: {string.Join(" | ", errors)}");
        _test.True(registry.GetDefinition() == null, $"{label} cannot publish a partial catalog.");
    }
    private sealed class Source : IContentJsonSourceReader
    {
        private readonly IReadOnlyList<ContentJsonSourceText> _documents;
        internal Source(IReadOnlyList<ContentJsonSourceText> documents) => _documents = documents;
        public IReadOnlyList<ContentJsonSourceText> ReadUtf8Documents(string directoryPath) =>
            _documents;
    }
}
