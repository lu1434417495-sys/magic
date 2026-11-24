using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Godot;

public partial class run_weapon_material_mitigation_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            AuthoredWeaponMaterialProjectsAndRejectsUnknown();
            ExplicitResistanceAndIndependentResistanceRemainDistinct();
            HuntOverlayRequiresOwnSpecializedPreyAndPrimarySegment();
            CloneCodecAndMutationCarryMaterial();
            ProductionGlovesGrantSilverOnlyToUnarmed();
            OmittedOverlayMaterialRetainsTheCurrentSchemaDefault();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Weapon material mitigation regression")); }
    }

    private void AuthoredWeaponMaterialProjectsAndRejectsUnknown()
    {
        var imports = ItemContentJsonAuthoringDomain.CreateImportDescriptor(
            ItemContentJsonAuthoringDomain.ProductionDirectory, new GodotContentJsonSourceReader()).Import();
        ItemImportModel sample = imports.Entries.First(entry => entry.Import.WeaponProfile != null).Import;
        var json = JsonNode.Parse(ItemImportCanonicalJson.WriteEntry(new ContentCanonicalJsonWriter(), sample)).AsObject();
        json["weapon_profile"]["material"] = "silver";
        var context = new JsonContentEntryContext("items", sample.ItemId, "material_fixture", "");
        var parsed = ItemJsonImportParser.Parse(context, json.ToJsonString());
        _test.True(parsed.HasValue, "Strict production item DTO accepts the declared material field.");
        var normalized = ItemJsonImportParser.Normalize(context, parsed.Value);
        _test.True(normalized.HasValue, "Silver material survives plain normalization.");
        _test.Eq(new ItemImportModelValidator().ValidateDomainLocal(context, normalized.Value).Count, 0, "Silver material passes domain validation.");
        ItemDefinition item = ItemDefinitionProjector.Project(normalized.Value);
        _test.Eq(item.WeaponProfile.Material, WeaponMaterialKind.Silver, "Immutable item definition freezes silver provenance.");
        _test.Eq(WeaponProfileDefinition.CopyOf(item.WeaponProfile).Material, WeaponMaterialKind.Silver, "Definition copying preserves material.");
        _test.Eq(WeaponProfileDefinition.Merge(item.WeaponProfile, null).Material, WeaponMaterialKind.Silver, "Resolved weapon-profile merge preserves original material.");
        var projected = EnemyTemplateProjectionRules.ProjectAttackEquipmentWeapon(new EnemyTemplateProjectionInput(
            1, 1, 6, Array.Empty<StringName>(), item.ItemId, "", 1, new Dictionary<StringName, int>()),
            new Dictionary<StringName, ItemDefinition> { [item.ItemId] = item });
        _test.Eq(projected.WeaponMaterial, WeaponMaterialKind.Silver, "Formal enemy equipped-weapon projection preserves authored silver.");
        json["weapon_profile"]["material"] = "silver_damage";
        parsed = ItemJsonImportParser.Parse(context, json.ToJsonString());
        normalized = ItemJsonImportParser.Normalize(context, parsed.Value);
        _test.True(new ItemImportModelValidator().ValidateDomainLocal(context, normalized.Value).Any(d => d.RuleId == ItemImportModelValidator.WeaponMaterialRule),
            "Unknown material fails domain validation instead of becoming another damage type.");
    }

    private void ExplicitResistanceAndIndependentResistanceRemainDistinct()
    {
        using var fixture = Fixture(WeaponMaterialKind.Ordinary);
        var source = fixture.Allies[0]; var target = fixture.Enemies[0];
        AddConditionalResistance(target);
        _test.Eq(Damage(fixture), 5, "Ordinary weapon receives explicitly non-silver physical resistance.");
        Equip(source, WeaponMaterialKind.Silver);
        _test.Eq(Damage(fixture), 10, "A genuinely silver weapon bypasses only the conditional material source.");
        target.SetDamageResistanceTyped("physical_slash", "half");
        _test.Eq(Damage(fixture), 5, "Independent ordinary physical resistance remains against silver.");
        target.SetDamageResistanceTyped("physical_slash", "immune");
        _test.Eq(Damage(fixture), 0, "Silver never bypasses an unrelated physical immunity.");
        target.ReplaceDamageResistancesTyped(new Dictionary<StringName, StringName> { ["radiant"] = "half" });
        _test.Eq(Damage(fixture, useWeaponTag: false, damageTag: "radiant"), 5, "Radiant supplemental damage keeps its own defense.");
        _test.Eq(Damage(fixture, useWeaponTag: false, damageTag: "physical_slash"), 5, "An unrelated nonweapon physical packet cannot borrow weapon material.");
    }

    private void HuntOverlayRequiresOwnSpecializedPreyAndPrimarySegment()
    {
        using var fixture = Fixture(WeaponMaterialKind.Ordinary);
        var source = fixture.Allies[0]; var target = fixture.Enemies[0];
        AddConditionalResistance(target);
        var profile = new EquipmentHuntProfileDefinition
            { ProfileId = "test.material", LogicalGroupId = "test.hunt", SpecializedCreatureTag = "shapechanger", SilverPhysicalVsSpecialized = true };
        var binding = new EquipmentAbilityBindingDefinition { BindingId = "material_binding", Profiles = EquipmentAbilityBindingProfileSet.Of(new[] { profile })};
        source.EquipmentTemporalState.HuntBindings = new[] { binding };
        source.ReplaceEquipmentAbilityProjectionTyped(new[] { new BattleEquipmentAbilitySourceState
            { EffectiveInstanceKey = "material_source", SourceEquipmentInstanceId = "material_instance", AbilityIds = new() { binding.BindingId } } }, null);
        fixture.State.SetEquipmentTargetMark(new BattleEquipmentTargetMarkState
            { SourceUnitId = source.unit_id, TargetUnitId = target.unit_id, LogicalGroupId = profile.LogicalGroupId,
                BindingId = "test", StateKey = "prey", ExpiresAtTu = 120, Stacks = 1 }, true, out _);
        _test.Eq(Damage(fixture), 5, "An ordinary own prey does not receive the shapechanger silver overlay.");
        target.ReplaceCreatureTypeTagsTyped(new StringName[] { "shapechanger" });
        _test.Eq(Damage(fixture), 10, "Own shapechanger prey receives the frozen five-piece material capability.");
        _test.Eq(Damage(fixture, useWeaponTag: false, damageTag: "physical_slash"), 10,
            "A qualified fixed physical weapon segment uses frozen hunt material even with its own explicit physical damage tag.");
        var action = new BattleAttackActionContext(new BattleAttackActionId(1), 1,
            BattleEffectOrigin.PlayerCommand(), BattleAttackDeliveryKind.MeleeWeapon);
        var plan = BattleEquipmentHuntRules.CaptureSegment(fixture.State, source, target, action, BattleDamageOriginKind.MainDirectEffect);
        var inherited = DamageResolutionContext.ForSkill("material").WithAttackAction(action)
            .WithDamageOriginKind(BattleDamageOriginKind.EquipmentBonus)
            .WithDamageSourceFacts(BattleDamageSourceFacts.Unknown with { HuntPlan = plan, WeaponMaterial = WeaponMaterialKind.Silver });
        using var authored = new CombatEffectDef { effect_type = "damage", power = 10, use_weapon_physical_damage_tag = true };
        _test.Eq(BattleWeaponMaterialRules.ResolvePhysicalWeaponMaterial("physical_slash",
            CombatEffectDefinition.FromDiagnosticFixture(authored, "inherited_material"), inherited), WeaponMaterialKind.Unspecified,
            "A physical equipment bonus cannot borrow a main segment's frozen hunt plan or original weapon silver.");
        _test.Eq(Damage(fixture, reward: true), 5, "Derived milestone reward cannot receive the hunt material overlay.");
        fixture.State.RemoveEquipmentTargetMark(source.unit_id, "", "test", "prey");
        _test.Eq(Damage(fixture), 5, "An unmarked shapechanger receives no hunt overlay.");
        Equip(source, WeaponMaterialKind.Silver);
        _test.Eq(Damage(fixture, reward: true), 10, "A weapon's own silver remains its provenance even on an extra weapon attack.");
    }

    private void CloneCodecAndMutationCarryMaterial()
    {
        using var fixture = Fixture(WeaponMaterialKind.Silver);
        var source = fixture.Allies[0];
        using var payload = source.ToDictionaryLease(LifetimeDomain.Request, "weapon_material");
        BattleUnitState restored = BattleUnitState.FromDictionary(payload.Value);
        _test.True(restored != null, "Strict canonical unit transfer accepts material.");
        if (restored != null)
        {
            _test.Eq(restored.GetWeaponProjectionReadViewTyped().Values.Material, WeaponMaterialKind.Silver, "Canonical unit codec retains material.");
            BattleTestFixture.DisposeBattleUnit(restored);
        }
        var preview = source.DuplicateForPreview();
        _test.Eq(preview.GetWeaponProjectionReadViewTyped().Values.Material, WeaponMaterialKind.Silver, "Detached clone retains original silver.");
        var before = BattleUnitFieldsSnapshot.Capture(source).ToStableMap();
        Equip(source, WeaponMaterialKind.Ordinary);
        var diffs = new List<StableDiff>();
        BattleAiMutationGuard.CollectDiffs(before, BattleUnitFieldsSnapshot.Capture(source).ToStableMap(), "unit", diffs);
        _test.True(diffs.Any(diff => diff.Path.Contains("weapon_material", StringComparison.Ordinal)), "Mutation guard sees weapon-material changes.");
        using var malformed = payload.Value.Duplicate(true);
        malformed["weapon_material"] = "silver_damage";
        _test.True(BattleUnitState.FromDictionary(malformed) == null, "Strict unit schema rejects unknown material.");
        BattleTestFixture.DisposeBattleUnit(preview);
    }

    private void ProductionGlovesGrantSilverOnlyToUnarmed()
    {
        ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
        var binding = snapshot.EquipmentAbilityBindings.Values.Single(value => value.GetProfiles<EquipmentWeaponProfileOverlayDefinition>().Any(overlay =>
            overlay.MaterialOverride == WeaponMaterialKind.Silver && overlay.RequiredWeaponTypeIds.Contains(new StringName("unarmed"))));
        using var fixture = Fixture(WeaponMaterialKind.Ordinary);
        BattleUnitState actor = fixture.Allies[0];
        actor.ReplaceEquipmentAbilityProjectionTyped(new[] { new BattleEquipmentAbilitySourceState
            { EffectiveInstanceKey = "gloves", SourceEquipmentInstanceId = "gloves", AbilityIds = new() { binding.BindingId } } }, null);
        var unarmed = new WeaponProjection { weapon_profile_kind = "unarmed", weapon_profile_type_id = "unarmed",
            weapon_family = "unarmed", weapon_range_type = "melee", weapon_attack_range = 1,
            weapon_one_handed_dice = new() { dice_count = 1, dice_sides = 4 }, weapon_physical_damage_tag = "physical_blunt" };
        var projected = EquipmentWeaponProfileOverlayService.ApplyOverlays(actor, unarmed,
            snapshot.EquipmentAbilityBindings, snapshot.Items);
        _test.Eq(projected.weapon_material, WeaponMaterialKind.Silver, "Production glove overlay makes the unarmed weapon genuinely silver.");
        var sword = new WeaponProjection { weapon_profile_kind = "equipped", weapon_profile_type_id = "sword",
            weapon_family = "sword", weapon_range_type = "melee", weapon_attack_range = 1,
            weapon_material = WeaponMaterialKind.Ordinary, weapon_one_handed_dice = new() { dice_count = 1, dice_sides = 6 } };
        _test.Eq(EquipmentWeaponProfileOverlayService.ApplyOverlays(actor, sword,
            snapshot.EquipmentAbilityBindings, snapshot.Items).weapon_material, WeaponMaterialKind.Ordinary,
            "The glove's unarmed-only overlay does not silver an equipped sword.");
        actor.ApplyWeaponProjectionTyped(projected);
        AddConditionalResistance(fixture.Enemies[0]);
        _test.Eq(Damage(fixture), 10, "The glove's silver unarmed packet reaches the same conditional resistance consumer.");
    }

    private void OmittedOverlayMaterialRetainsTheCurrentSchemaDefault()
    {
        // Exercise the exact source-generated DTO reader, which can supply null for an
        // omitted init-only string. The plain mapper owns the current optional default.
        var source = new EquipmentWeaponProfileOverlayJsonDto
        {
            OverlayId = "optional_material", ConditionGroup = new EquipmentAbilityConditionGroupJsonDto(),
            OneHandedDiceOverlay = new EquipmentWeaponDiceOverlayJsonDto(), TwoHandedDiceOverlay = new EquipmentWeaponDiceOverlayJsonDto(),
        };
        JsonObject json = JsonNode.Parse(JsonSerializer.Serialize(source,
            EquipmentAbilityJsonSerializerContext.Default.EquipmentWeaponProfileOverlayJsonDto)).AsObject();
        json.Remove("material_override");
        var dto = JsonSerializer.Deserialize(json.ToJsonString(),
            EquipmentAbilityJsonSerializerContext.Default.EquipmentWeaponProfileOverlayJsonDto);
        var import = EquipmentAbilityImportGraphMapper.FromDto(dto,
            new JsonContentEntryContext("equipment_abilities", "optional_material", "material_fixture", ""),
            "", new List<ContentJsonDiagnostic>());
        _test.Eq(import.material_override, "", "Omitted material_override normalizes to the declared current-schema no-override default.");
        _test.True(WeaponMaterialContentRules.TryParse(import.material_override, out var material)
            && material == WeaponMaterialKind.Unspecified, "Optional no-override material passes the same closed-domain parser.");
    }

    private int Damage(BattleTestFixture fixture, bool reward = false, bool useWeaponTag = true, string damageTag = "")
    {
        var source = fixture.Allies[0]; var target = fixture.Enemies[0];
        target.SetCurrentHp(100);
        using var authored = new CombatEffectDef { effect_type = "damage", power = 10,
            use_weapon_physical_damage_tag = useWeaponTag, damage_tag = damageTag };
        var effect = CombatEffectDefinition.FromDiagnosticFixture(authored, "material");
        var action = new BattleAttackActionContext(new BattleAttackActionId(1), 1,
            BattleEffectOrigin.PlayerCommand(), BattleAttackDeliveryKind.MeleeWeapon);
        using var role = reward ? action.EnterSegmentRole(BattleAttackSegmentRole.SkillMilestoneReward) : null;
        var context = DamageResolutionContext.ForSkill("test.material").WithBattleState(fixture.State)
            .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect).WithAttackAction(action);
        int preview = fixture.Runtime.GetDamageResolver().PreviewDamageEffectTyped(source, target, effect, context).Damage;
        int result = fixture.Runtime.GetDamageResolver().ResolveEffects(source, target, new[] { effect }, context).Damage;
        _test.Eq(preview, result, "Canonical preview and execution share material-conditioned resistance.");
        return result;
    }
    private static void AddConditionalResistance(BattleUnitState target) => target.SetStatusEffect(new()
        { status_id = "non_silver_resistance", stacks = 1, duration = -1, damage_category = "physical",
            mitigation_tier = "half", MitigationBypassWeaponMaterial = WeaponMaterialKind.Silver });
    private static BattleTestFixture Fixture(WeaponMaterialKind material)
    {
        var source = BattleTestFixture.BuildUnit("hunter", "player", new(1, 1), currentHp: 100);
        Equip(source, material);
        return BattleTestFixture.CreateFlatBattle("weapon_material", new(6, 4), new[] { source },
            new[] { BattleTestFixture.BuildUnit("prey", "enemy", new(2, 1), currentHp: 100) });
    }
    private static void Equip(BattleUnitState source, WeaponMaterialKind material) => source.ApplyWeaponProjectionTyped(new()
        { weapon_profile_kind = "equipped", weapon_profile_type_id = "test_sword", weapon_item_id = "test_sword",
            weapon_range_type = "melee", weapon_attack_range = 1, weapon_one_handed_dice = new() { dice_count = 1, dice_sides = 1 },
            weapon_physical_damage_tag = "physical_slash", weapon_material = material });
}
