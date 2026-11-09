using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Godot;

public partial class run_pirate_captain_content_regression : LifecycleTestSceneTree
{
    private static readonly StringName SetId = "pirate_captain_set";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            using var progression = new ProgressionContentRegistry(loadDefaultContent: false);
            progression.Rebuild();
            using var items = new ItemContentRegistry();
            items.Rebuild();
            using var sets = new GearSetContentRegistry();
            sets.Rebuild();
            ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
            IReadOnlyDictionary<StringName, ItemDefinition> itemDefs = snapshot.Items;
            IReadOnlyDictionary<StringName, TraitDefinition> traits = snapshot.Traits;
            IReadOnlyDictionary<StringName, SkillDefinition> skills = snapshot.Skills;
            IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings =
                snapshot.EquipmentAbilityBindings;

            AssertNoErrors("progression", progression.ValidateTyped());
            AssertNoErrors("items", items.ValidateTyped());
            AssertNoErrors("item-trait", ItemTraitContentValidator.Validate(itemDefs, traits, SetId));
            AssertNoErrors("gear-set", sets.ValidateTyped(itemDefs, traits, bindings));
            _test.True(progression.GetEquipmentAbilityLastBuildResultTyped().Success,
                "海盗船长装备能力包应成功发布。");

            AssertItems(itemDefs);
            AssertThresholds(snapshot.GearSets, traits);
            AssertPerformanceCheck(snapshot);
            AssertTargetedMovementAuthoringContracts(snapshot);
            foreach (string id in new[] { "equipment_pirate_hook", "equipment_pirate_boarding_command", "equipment_pirate_black_flag", "equipment_pirate_flask" })
            {
                _test.True(skills.TryGetValue(id, out SkillDefinition skill), $"正式技能快照缺少 {id}。");
                _test.True(skill?.NonCoreMaxLevel == 1, $"{id} 应固定一级。");
            }
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Pirate Captain production content regression"));
    }

    private void AssertItems(IReadOnlyDictionary<StringName, ItemDefinition> allItems)
    {
        var expected = new (string Id, string Slot, int Price, int MaxDex)[]
        {
            ("armor_pirate_captain_head", "head", 16000, 4),
            ("armor_pirate_captain_body", "body", 28000, 4),
            ("armor_pirate_captain_hands", "hands", 12000, -1),
            ("armor_pirate_captain_feet", "feet", 12000, -1),
            ("acc_pirate_captain_cloak", "cloak", 11000, -1),
            ("acc_pirate_captain_necklace", "necklace", 9000, -1),
            ("acc_pirate_captain_ring_1", "ring_1", 7000, -1),
            ("acc_pirate_captain_ring_2", "ring_2", 7000, -1),
            ("acc_pirate_captain_trinket", "special_trinket", 8000, -1),
            ("acc_pirate_captain_badge", "badge", 6000, -1),
        };
        var members = new List<ItemDefinition>();
        foreach ((string id, string slot, int price, int maxDex) in expected)
        {
            _test.True(allItems.TryGetValue(id, out ItemDefinition item), $"正式物品快照缺少 {id}。");
            if (item == null)
                continue;
            members.Add(item);
            _test.Eq(item.BasePrice, price, $"{id} 基础价格不符。");
            _test.Eq(item.SellPrice, price / 2, $"{id} 卖价应为基础价格一半。");
            _test.Eq(item.MaxDexBonus, maxDex, $"{id} 最大敏捷加值不符。");
            _test.True(item.EquipmentSlotIds.Select(value => value.ToString()).SequenceEqual(new[] { slot }),
                $"{id} 应只占据 {slot}。");
            _test.True(!item.IsStackable && item.MaxStack == 1, $"{id} 应不可堆叠。");
            _test.True(item.Tags.Contains(SetId) && item.Tags.Contains("world_unique_equipment"),
                $"{id} 应携带套装与世界唯一标签。");
            _test.Eq(item.TraitRollGroups.Count, 0, $"{id} 不得有随机词条。");
        }
        _test.Eq(members.Count, 10, "正式物品快照应加载全套十件。");
        _test.Eq(members.Sum(item => item.BasePrice), 116000, "十件基础总价应为116000。");
        _test.Eq(SumAttribute(members, "armor_ac_bonus"), 9, "静态护甲 AC 应合计+9。");
        _test.Eq(SumAttribute(members, "hp_max"), 80, "静态最大生命应合计+80。");
        _test.Eq(SumAttribute(members, "mp_max"), 10, "静态最大 MP 应合计+10。");
        _test.Eq(SumAttribute(members, "move_point_capacity_bonus"), 2, "常驻移动容量应合计+2。");
    }

    private void AssertThresholds(
        IReadOnlyDictionary<StringName, GearSetDefinition> sets,
        IReadOnlyDictionary<StringName, TraitDefinition> traits
    )
    {
        _test.True(sets.TryGetValue(SetId, out GearSetDefinition set), "正式套装快照应包含海盗船长。");
        if (set == null)
            return;
        var expectedMembers = new StringName[]
        {
            "armor_pirate_captain_head", "armor_pirate_captain_body", "armor_pirate_captain_hands", "armor_pirate_captain_feet",
            "acc_pirate_captain_cloak", "acc_pirate_captain_necklace", "acc_pirate_captain_ring_1", "acc_pirate_captain_ring_2",
            "acc_pirate_captain_trinket", "acc_pirate_captain_badge",
        };
        _test.Eq(set.MemberItemIds.Count, 10, "套装应包含十个成员。");
        _test.True(set.MemberItemIds.ToHashSet().SetEquals(expectedMembers), "成员身份应与十件物品一致。");
        _test.True(set.Thresholds.Select(value => value.RequiredPieceCount)
            .SequenceEqual(new[] { 2, 5, 8, 10 }), "套装阈值应为 2/5/8/10。");
        _test.Eq(set.MinimumMainCharacterHighestProfessionRank, 12, "获取门槛应为主角最高单职业 rank 12。");
        foreach (int count in new[] { 2, 5, 8, 10 })
        {
            StringName id = $"pirate_captain_set_{count}";
            _test.True(traits.ContainsKey(id), $"正式特性应包含 {id}。");
            _test.True(set.Thresholds.Single(value => value.RequiredPieceCount == count).GrantedTraitIds.Contains(id),
                $"{count} 件阈值应授予 {id}。");
        }
    }

    private void AssertPerformanceCheck(ContentSnapshot snapshot)
    {
        var equipment = new EquipmentState();
        var traits = new List<BattleEffectiveTraitInstanceState>();
        foreach ((string slot, string itemId, string traitId) in new[]
        {
            ("cloak", "acc_pirate_captain_cloak", "equipment.pirate_captain.cloak"),
            ("special_trinket", "acc_pirate_captain_trinket", "equipment.pirate_captain.trinket"),
        })
        {
            string instanceId = "pirate-performance:" + itemId;
            equipment.SetEquippedEntry(slot, itemId, new StringName[] { slot }, EquipmentInstanceState.CreateInstance(itemId, instanceId));
            traits.Add(new BattleEffectiveTraitInstanceState { trait_id = traitId,
                effective_instance_key = $"{instanceId}:{traitId}", source_type = "equipment_fixed", source_id = instanceId });
        }
        var modifiers = EquipmentExplorationModifierResolver.Resolve(new BattleEffectiveTraitProjection(traits),
            equipment, snapshot.EquipmentAbilityBindings, snapshot.Traits, snapshot.Items);
        var result = AbilityCheckService.Resolve(AbilityCheckKind.Performance, 12, new AttributeSnapshot(),
            modifiers.AbilityCheckBonuses, Array.Empty<StringName>(), new FixedRoller());
        _test.True(result.IsValid && result.EquipmentBonus == 4 && result.AttributeModifierId == AttributeService.WILLPOWER_MODIFIER,
            "斗篷和酒壶正式投影应为意志表演检定合计提供+4。");
    }
    private sealed class FixedRoller : IAbilityCheckD20Roller { public int RollD20() => 10; }

    private void AssertTargetedMovementAuthoringContracts(ContentSnapshot snapshot)
    {
        string json = FileAccess.GetFileAsString("res://data/configs/json/equipment_abilities/pirate_captain_set.json");
        JsonObject omitted = JsonNode.Parse(json).AsObject();
        FindPayload(omitted, "apply_status", requireSaveBonus: true).Remove("save_bonus_by_tag");
        var omittedBatch = ImportEquipment(omitted);
        _test.False(omittedBatch.HasErrors, "省略 save_bonus_by_tag 应使用空映射并成功导入。");
        _test.False(ValidationErrors(omittedBatch, snapshot).Any(e => e.Contains("EQA_STATUS_SAVE_BONUS_BY_TAG_INVALID")),
            "省略恐惧豁免映射仍符合正式内容规则。");
        JsonObject explicitNull = JsonNode.Parse(json).AsObject();
        FindPayload(explicitNull, "apply_status", true)["save_bonus_by_tag"] = null;
        var nullBatch = ImportEquipment(explicitNull);
        _test.True(nullBatch.Diagnostics.Any(d => d.RuleId == ContentJsonTemplateMerger.NullNotAllowedRule
            && d.JsonPointer.EndsWith("/save_bonus_by_tag", StringComparison.Ordinal)), "显式 null 必须产生 null_not_allowed。");
        foreach ((string tag, int bonus) in new[] { ("unknown_pirate_save_tag", 2), ("frightened", -1), ("frightened", 3) })
        {
            JsonObject probe = JsonNode.Parse(json).AsObject();
            FindPayload(probe, "apply_status", true)["save_bonus_by_tag"] = new JsonObject { [tag] = bonus };
            var batch = ImportEquipment(probe);
            _test.True(batch.HasErrors || ValidationErrors(batch, snapshot).Any(e => e.Contains("EQA_STATUS_SAVE_BONUS_BY_TAG_INVALID")),
                $"未知豁免标签或越界值应拒绝：{tag}={bonus}。");
        }
        foreach ((string field, JsonNode value) in new (string, JsonNode)[]
        {
            ("required_source_trait_id", JsonValue.Create("unknown_pirate_trait")),
            ("enhancement_status_id", JsonValue.Create("unknown_pirate_status")),
            ("max_distance", JsonValue.Create(0)), ("duration_tu", JsonValue.Create(181)),
        })
        {
            JsonObject probe = JsonNode.Parse(json).AsObject();
            FindPayload(probe, "prepare_targeted_movement")[field] = value;
            var batch = ImportEquipment(probe);
            _test.True(batch.HasErrors || ValidationErrors(batch, snapshot).Any(e => e.Contains("EQA_TARGETED_MOVEMENT_INVALID")),
                $"登船准备的非法 {field} 应被正式校验拒绝。");
        }
        JsonObject nonSet = JsonNode.Parse(json).AsObject();
        FindBindingWithAction(nonSet, "prepare_targeted_movement")["allowed_source_kinds"] = new JsonArray("equipment_fixed");
        _test.True(ValidationErrors(ImportEquipment(nonSet), snapshot).Any(e => e.Contains("EQA_TARGETED_MOVEMENT_SOURCE_INVALID")),
            "登船准备不得由非套装阈值来源发放。");
        var actions = snapshot.EquipmentAbilityBindings.Values.SelectMany(binding => binding.Reactions)
            .SelectMany(reaction => reaction.Actions).Select(action => action.PayloadDefinition)
            .OfType<PrepareTargetedMovementActionPayloadDefinition>().ToArray();
        _test.True(actions.Any(value => value.RequireRecipient) && actions.Any(value => !value.RequireRecipient),
            "内容投影应保留号令必须有受益者、升旗可零受益者的不同语义。");
    }
    private static ContentImportBatch<EquipmentAbilityContentPackImportModel> ImportEquipment(JsonObject document) =>
        EquipmentAbilityContentJsonAuthoringDomain.CreateImportDescriptor("memory://pirate", new MemoryReader(document.ToJsonString())).Import();
    private static IReadOnlyList<string> ValidationErrors(ContentImportBatch<EquipmentAbilityContentPackImportModel> batch, ContentSnapshot snapshot)
    {
        using var registry = new EquipmentAbilityContentRegistry();
        return registry.Rebuild(batch.Entries.Select(entry => entry.Import).ToArray(), new EquipmentAbilityContentValidationContext
        {
            KnownTraitIds = snapshot.Traits.Keys.ToHashSet(), KnownSkillDefinitions = snapshot.Skills,
            KnownStatusIds = EquipmentAbilityStatusDeclarationCatalog.CollectExternalStatusDeclarations(snapshot.Traits.Values, snapshot.Skills.Values),
        }).Errors;
    }
    private static JsonObject FindPayload(JsonNode node, string kind, bool requireSaveBonus = false)
    {
        if (node is JsonObject obj)
        {
            if (obj["kind"]?.ToString() == kind && obj["payload"] is JsonObject payload
                && (!requireSaveBonus || payload.ContainsKey("save_bonus_by_tag"))) return payload;
            foreach (var pair in obj) if (pair.Value != null) { var found = FindPayloadOrNull(pair.Value, kind, requireSaveBonus); if (found != null) return found; }
        }
        if (node is JsonArray array) foreach (var child in array) if (child != null) { var found = FindPayloadOrNull(child, kind, requireSaveBonus); if (found != null) return found; }
        throw new InvalidOperationException($"Missing {kind} payload");
    }
    private static JsonObject FindPayloadOrNull(JsonNode node, string kind, bool required)
    {
        try { return FindPayload(node, kind, required); } catch (InvalidOperationException) { return null; }
    }
    private static JsonObject FindBindingWithAction(JsonNode node, string kind)
    {
        if (node is JsonObject obj)
        {
            if (obj.ContainsKey("allowed_source_kinds") && FindPayloadOrNull(obj, kind, false) != null) return obj;
            foreach (var pair in obj) if (pair.Value != null) { try { return FindBindingWithAction(pair.Value, kind); } catch (InvalidOperationException) { } }
        }
        if (node is JsonArray array) foreach (var child in array) if (child != null) { try { return FindBindingWithAction(child, kind); } catch (InvalidOperationException) { } }
        throw new InvalidOperationException($"Missing {kind} binding");
    }
    private sealed class MemoryReader : IContentJsonSourceReader
    {
        private readonly string _json;
        internal MemoryReader(string json) => _json = json;
        public IReadOnlyList<ContentJsonSourceText> ReadUtf8Documents(string directoryPath) => new[] { new ContentJsonSourceText("pirate-probe.json", _json) };
    }

    private void AssertNoErrors(string label, IReadOnlyList<string> errors) =>
        _test.Eq(errors.Count, 0, $"{label} 正式导入/跨表校验应通过：{string.Join(" | ", errors)}");

    private static int SumAttribute(IEnumerable<ItemDefinition> items, StringName attributeId) =>
        items.SelectMany(item => item.AttributeModifiers)
            .Where(modifier => modifier.AttributeId == attributeId)
            .Sum(modifier => modifier.Value);
}
