using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_human_origin_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private ContentSnapshot _snapshot;

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        _snapshot = GameSessionTestFactory.GetProcessSnapshot();
        TestProductionOriginsAndBirthValues();
        TestManagerOriginAttributeAndTraitProjection();
        TestOriginChoiceAndRaceValidation();
        TestOriginRoundTripAndDuplicate();
        TestPartySaveSnapshotRoundTrip();

        RequestTestExit(_test.Finish("Human origin regression"));
    }

    private void TestProductionOriginsAndBirthValues()
    {
        ProgressionIdentityCatalogData catalog = _snapshot.IdentityCatalog;
        string[] originIds =
        {
            "human_freeman",
            "human_frostash",
            "human_starfall",
            "human_borderwall",
            "human_grayforge",
            "human_dockside",
        };
        foreach (string originId in originIds)
            _test.True(
                catalog.OriginDefs.ContainsKey(originId),
                $"生产快照应包含人类出身 {originId}。"
            );

        PartyMemberState freeman = Create(catalog, "human_freeman", "constitution");
        PartyMemberState frostash = Create(catalog, "human_frostash", "");
        PartyMemberState starfall = Create(catalog, "human_starfall", "");
        PartyMemberState borderwall = Create(catalog, "human_borderwall", "");
        PartyMemberState grayforge = Create(catalog, "human_grayforge", "");
        PartyMemberState dockside = Create(catalog, "human_dockside", "");

        _test.Eq(BirthHp(freeman), 16, "自由民选体质时初始生命应为 16。 ");
        _test.Eq(BirthHp(frostash), 14, "霜烬遗民体质加成后的初始生命应为 14。 ");
        _test.Eq(BirthHp(starfall), 12, "星陨市民初始生命应为 12。 ");
        _test.Eq(BirthHp(borderwall), 12, "边墙猎民初始生命应为 12。 ");
        _test.Eq(BirthHp(grayforge), 12, "灰炉炉裔初始生命应为 12。 ");
        _test.Eq(BirthHp(dockside), 12, "港巷子初始生命应为 12。 ");

        _test.Eq(
            StaminaMax(grayforge, catalog, "human_grayforge")
                - StaminaMaxAtMatchingFinalAttributes(grayforge, catalog),
            10,
            "灰炉炉裔体力上限应比同基础属性无出身修正高 10。"
        );
        _test.Eq(
            StaminaMax(dockside, catalog, "human_dockside")
                - StaminaMaxAtMatchingFinalAttributes(dockside, catalog),
            5,
            "港巷子体力上限应比同基础属性无出身修正高 5。"
        );
        _test.Eq(
            StaminaMax(grayforge, catalog, "human_grayforge")
                - StaminaMaxWithAllNineAttributes(grayforge, catalog, ""),
            11,
            "灰炉炉裔相对全 9 无出身基线应包含属性自然派生后的总增量 11。"
        );
        _test.Eq(
            StaminaMax(dockside, catalog, "human_dockside")
                - StaminaMaxWithAllNineAttributes(dockside, catalog, ""),
            6,
            "港巷子相对全 9 无出身基线应包含属性自然派生后的总增量 6。"
        );
    }

    private void TestOriginChoiceAndRaceValidation()
    {
        ProgressionIdentityCatalogData catalog = _snapshot.IdentityCatalog;

        _test.True(
            Create(catalog, "human_freeman", "strength") != null,
            "自由民应接受六项基础属性中的任意选择。"
        );
        _test.True(
            Create(catalog, "human_freeman", "agility") != null,
            "自由民应接受敏捷选择。"
        );
        _test.True(
            Create(catalog, "human_freeman", "constitution") != null,
            "自由民应接受体质选择。"
        );
        _test.True(
            Create(catalog, "human_freeman", "perception") != null,
            "自由民应接受感知选择。"
        );
        _test.True(
            Create(catalog, "human_freeman", "intelligence") != null,
            "自由民应接受智力选择。"
        );
        _test.True(
            Create(catalog, "human_freeman", "willpower") != null,
            "自由民应接受意志选择。"
        );
        _test.True(
            Create(catalog, "human_frostash", "constitution") == null,
            "固定属性出身不应接受额外自由属性选择。"
        );
        _test.True(
            Create(catalog, "human_freeman", "missing_attribute") == null,
            "自由民不应接受非六维属性选择。"
        );
        _test.True(catalog.RaceDefs.TryGetValue("elf", out RaceDefinition elf), "测试 catalog 应包含 elf。 ");
        _test.True(
            elf != null
                && catalog.SubraceDefs.TryGetValue(elf.DefaultSubraceId, out SubraceDefinition elfSubrace)
                && elfSubrace.ParentRaceId == elf.RaceId,
            "非人类拒绝 fixture 的默认 race/subrace 配对应先合法。"
        );
        _test.True(Create(catalog, "human_freeman", "", "elf") == null, "人类出身不应接受非人类 race。 ");
        _test.True(
            Create(catalog, "", "") == null,
            "缺少 origin_id 的创建 payload 应被拒绝。"
        );
    }

    private void TestManagerOriginAttributeAndTraitProjection()
    {
        ProgressionIdentityCatalogData catalog = _snapshot.IdentityCatalog;
        var members = new Dictionary<StringName, PartyMemberState>
        {
            ["freeman"] = Create(catalog, "human_freeman", "constitution"),
            ["frostash"] = Create(catalog, "human_frostash", ""),
            ["starfall"] = Create(catalog, "human_starfall", ""),
            ["borderwall"] = Create(catalog, "human_borderwall", ""),
            ["grayforge"] = Create(catalog, "human_grayforge", ""),
            ["dockside"] = Create(catalog, "human_dockside", ""),
        };
        var party = new PartyState();
        foreach (var pair in members)
            party.SetMemberState(pair.Value);

        using var manager = new CharacterManagementModule();
        manager.setup(
            party,
            _snapshot.Skills,
            _snapshot.Professions,
            _snapshot.Achievements,
            _snapshot.Items,
            _snapshot.Quests,
            _snapshot.Traits,
            null,
            catalog
        );

        var expectedAttributes = new Dictionary<StringName, StringName>
        {
            ["freeman"] = "constitution",
            ["frostash"] = "constitution",
            ["starfall"] = "intelligence",
            ["borderwall"] = "perception",
            ["grayforge"] = "strength",
            ["dockside"] = "agility",
        };
        foreach (var pair in members)
        {
            AttributeSnapshot snapshot = manager.GetMemberAttributeSnapshot(pair.Value.member_id);
            int totalDelta = 0;
            foreach (StringName attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
            {
                int expected = attributeId == expectedAttributes[pair.Key] ? 10 : 9;
                int actual = snapshot.GetValue(attributeId);
                _test.Eq(actual, expected, $"{pair.Key} 的 {attributeId} 应保持基础 9 或唯一 +1。 ");
                totalDelta += actual - 9;
            }
            _test.Eq(totalDelta, 1, $"{pair.Key} 的六维总增量必须恰好为 1。 ");
        }

        AssertOriginTrait(manager, members["frostash"], "freeze", "half", "frostash");
        AssertOriginTrait(manager, members["starfall"], "illusion", "", "starfall");
        AssertOriginTrait(manager, members["borderwall"], "frightened", "", "borderwall");
        AssertOriginTrait(manager, members["grayforge"], "constitution", "", "grayforge");
        AssertOriginTrait(manager, members["dockside"], "agility", "", "dockside");
    }

    private void AssertOriginTrait(
        CharacterManagementModule manager,
        PartyMemberState member,
        StringName primaryKey,
        StringName expectedResistance,
        string label
    )
    {
        BattleEffectiveTraitProjection projection =
            manager.BuildEffectiveTraitProjectionForEquipmentView(member.member_id, member.equipment_state);
        var unit = new BattleUnitState();
        projection.ApplyTo(unit);
        BattleTraitPassiveProjectionService.ProjectEffectiveTraitPassives(unit, _snapshot.Traits);

        if (label == "frostash")
        {
            _test.True(
                unit.TryGetDamageResistanceTyped(primaryKey, out StringName resistance)
                    && resistance == expectedResistance,
                "霜烬遗民应经 manager trait projection 获得 freeze half。"
            );
        }
        else if (label == "starfall")
        {
            _test.True(unit.HasSaveAdvantageTag(primaryKey), "星陨市民应获得 illusion 豁免优势。 ");
            _test.Eq(unit.GetSaveBonusByAbilityTyped("perception"), 1, "星陨市民感知豁免应为 +1。 ");
        }
        else if (label == "borderwall")
        {
            _test.True(unit.HasSaveAdvantageTag(primaryKey), "边墙猎民应获得 frightened 豁免优势。 ");
            _test.Eq(unit.GetSaveBonusByTagTyped("poison"), 1, "边墙猎民毒素豁免应为 +1。 ");
        }
        else if (label == "grayforge")
            _test.Eq(unit.GetSaveBonusByAbilityTyped(primaryKey), 1, "灰炉炉裔体质豁免应为 +1。 ");
        else if (label == "dockside")
            _test.Eq(unit.GetSaveBonusByAbilityTyped(primaryKey), 2, "港巷子敏捷豁免应为 +2。 ");
    }

    private void TestOriginRoundTripAndDuplicate()
    {
        ProgressionIdentityCatalogData catalog = _snapshot.IdentityCatalog;
        PartyMemberState member = Create(catalog, "human_freeman", "constitution");
        _test.True(member != null, "round-trip fixture 应创建成功。 ");
        if (member == null)
            return;

        PartyMemberState duplicate = member.DuplicateState();
        _test.Eq(duplicate.origin_id, member.origin_id, "DuplicateState 应保留 origin_id。 ");
        _test.Eq(
            duplicate.versatility_pick,
            member.versatility_pick,
            "DuplicateState 应保留自由民属性选择。"
        );

        PartyMemberState parsed = PartyMemberState.FromDictionary(member.ToDictionary());
        _test.True(parsed != null, "成员 payload round-trip 应成功。 ");
        _test.Eq(parsed?.origin_id ?? "", member.origin_id, "round-trip 应保留 origin_id。 ");
        _test.Eq(
            parsed?.versatility_pick ?? "",
            member.versatility_pick,
            "round-trip 应保留 versatility_pick。"
        );
    }

    private void TestPartySaveSnapshotRoundTrip()
    {
        PartyMemberState member = Create(_snapshot.IdentityCatalog, "human_freeman", "constitution");
        _test.True(member != null, "party save fixture 应创建成功。 ");
        if (member == null)
            return;

        var party = new PartyState
        {
            leader_member_id = member.member_id,
            main_character_member_id = member.member_id,
            active_member_ids = new StringNameList { member.member_id },
        };
        party.SetMemberState(member);

        using GodotProjectionLease<GDictionary> saveLease =
            party.ToDictionaryLease("run_human_origin_regression.party_save_round_trip");
        PartyState restored = PartyState.FromDictionary(saveLease.Value);
        PartyMemberState restoredMember = restored?.GetMemberState(member.member_id);
        _test.True(restored != null, "PartyState save snapshot round-trip 应成功。 ");
        _test.Eq(
            restoredMember?.origin_id ?? "",
            member.origin_id,
            "PartyState save snapshot round-trip 应保留 origin_id。"
        );
        _test.Eq(
            restoredMember?.versatility_pick ?? "",
            member.versatility_pick,
            "PartyState save snapshot round-trip 应保留 versatility_pick。"
        );
    }

    private static PartyMemberState Create(
        ProgressionIdentityCatalogData catalog,
        string originId,
        string versatilityPick,
        string raceId = "human"
    )
    {
        string subraceId = "common_human";
        if (catalog.RaceDefs.TryGetValue(raceId, out RaceDefinition raceDefinition))
            subraceId = raceDefinition.DefaultSubraceId.ToString();
        GDictionary payload = new()
        {
            ["display_name"] = "Human Origin Test",
            ["race_id"] = raceId,
            ["subrace_id"] = subraceId,
            ["origin_id"] = originId,
            ["versatility_pick"] = versatilityPick,
            ["age_years"] = 24,
            ["birth_at_world_step"] = 0,
            ["age_profile_id"] = "human_age_profile",
            ["natural_age_stage_id"] = "adult",
            ["effective_age_stage_id"] = "adult",
            ["body_size_category"] = "medium",
            ["strength"] = 9,
            ["agility"] = 9,
            ["constitution"] = 9,
            ["perception"] = 9,
            ["intelligence"] = 9,
            ["willpower"] = 9,
        };
        return CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
            $"human_origin_{originId}_{versatilityPick}_{raceId}",
            payload,
            catalog
        );
    }

    private static int BirthHp(PartyMemberState member) => member?.GetCurrentHp() ?? -1;

    private static int StaminaMax(
        PartyMemberState member,
        ProgressionIdentityCatalogData catalog,
        string originId
    )
    {
        if (member == null)
            return -1;
        AttributeSourceContext context = new()
        {
            unit_progress = member.progression,
            versatility_pick = member.versatility_pick,
        };
        catalog.RaceDefs.TryGetValue(member.race_id, out context.race_def);
        catalog.SubraceDefs.TryGetValue(member.subrace_id, out context.subrace_def);
        if (originId != "")
            catalog.OriginDefs.TryGetValue(originId, out context.origin_def);
        AttributeService service = new();
        service.SetupContext(context);
        return service.GetTotalValue("stamina_max");
    }

    private static int StaminaMaxAtMatchingFinalAttributes(
        PartyMemberState member,
        ProgressionIdentityCatalogData catalog
    )
    {
        var service = new AttributeService();
        service.SetupContext(new AttributeSourceContext
        {
            unit_progress = member.progression,
            origin_def = catalog.OriginDefs[member.origin_id],
            versatility_pick = member.versatility_pick,
        });
        var baseline = member.DuplicateState();
        foreach (var attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
            baseline.progression.unit_base_attributes.SetAttributeValue(attributeId,
                service.GetTotalValue(attributeId));
        baseline.SetOriginId("");
        baseline.SetVersatilityPick("");
        return StaminaMax(baseline, catalog, "");
    }

    private static int StaminaMaxWithAllNineAttributes(
        PartyMemberState member,
        ProgressionIdentityCatalogData catalog,
        string originId
    )
    {
        PartyMemberState normalized = member.DuplicateState();
        foreach (StringName attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
            normalized.progression.unit_base_attributes.SetAttributeValue(attributeId, 9);
        return StaminaMax(normalized, catalog, originId);
    }
}
