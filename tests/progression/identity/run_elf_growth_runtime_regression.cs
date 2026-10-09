using System;
using Godot;

public partial class run_elf_growth_runtime_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private ContentSnapshot _content;
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            _content = GameSessionTestFactory.GetProcessSnapshot();
            TestGrowthBoundariesAndAgeSeparation();
            TestGoldElfAttributeStagesAndResourceState();
            TestManaRequiresItsOwnUnlockAndPool();
            TestPersistentStateIsIndependentOfAge();
            TestWoodMovementThroughBattleFactory();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Elf growth runtime regression")); }
    }

    private PartyMemberState Member(string race, string subrace, int points = 18, int age = 18)
    {
        var member = new PartyMemberState { member_id = subrace, display_name = subrace };
        member.progression.unit_id = subrace;
        member.progression.display_name = subrace;
        member.SetIdentity(race, subrace);
        var catalog = _content.IdentityCatalog;
        var growth = RacialGrowthRules.ResolveGrowthProfile(catalog, race, subrace);
        var profile = RacialGrowthRules.ResolveAgeProfile(catalog, race, subrace);
        member.SetAgeProjection(age, age, 0, 123);
        StringName stage = RacialGrowthRules.ResolveNaturalAgeStage(profile, age);
        member.SetAgeStageProjection(profile.ProfileId, stage, stage, "", "");
        _test.True(member.SetRacialGrowth(growth.ProfileId, points, 123), "Valid growth state should be accepted.");
        foreach (StringName attribute in UnitBaseAttributes.GetBaseAttributeIdsTyped())
            member.progression.unit_base_attributes.SetAttributeValue(attribute, 10);
        CharacterCreationService.InitializeBirthHealth(member, catalog);
        return member;
    }

    private AttributeSnapshot Snapshot(PartyMemberState member)
    {
        var service = new AttributeService();
        service.SetupContext(CharacterCreationService.BuildCreationAttributeContext(member, _content.IdentityCatalog));
        return service.GetSnapshot();
    }

    private void TestGrowthBoundariesAndAgeSeparation()
    {
        foreach (string subrace in new[] { "wood_elf", "lolth_sworn_drow", "seldarine_drow" })
        {
            string race = subrace == "wood_elf" ? "elf" : "drow";
            foreach (int points in new[] { 18, 19, 20, 79, 80, 99, 100 })
            {
                var member = Member(race, subrace, points);
                int growthBonus = points < 80 ? 0 : points < 100 ? 1 : 2;
                var snapshot = Snapshot(member);
                if (subrace == "wood_elf")
                    AssertSixAttributes(snapshot, 10, 12, 10, 10 + growthBonus, 10, 10,
                        $"Wood elf G={points}");
                else
                    AssertSixAttributes(snapshot, 10, 12, 10, 10, 10, 10 + growthBonus,
                        $"{subrace} G={points}");
                AssertRawSixAttributes(member, $"{subrace} G={points}");
                _test.Eq(member.age_years, 18, "Maturity is independent of age.");
            }
        }
        var gold = Member("elf", "gold_elf", 600);
        var mature = Snapshot(gold);
        AssertSixAttributes(mature, 10, 12, 10, 14, 18, 16,
            "Gold elf at full maturity before aging");
        gold.SetAgeProjection(1000, 1000, 0, 123);
        var old = Snapshot(gold);
        AssertSixAttributes(old, 8, 11, 8, 14, 18, 16,
            "Gold elf at full maturity and old age");
        _test.Eq(gold.racial_growth_points, 600, "Attribute refresh never reconstructs growth from age.");
        gold.SetAgeProjection(1300, 1300, 0, 123);
        AssertSixAttributes(Snapshot(gold), 7, 10, 7, 14, 18, 16,
            "Gold elf at full maturity and venerable age");
        AssertRawSixAttributes(gold, "Gold elf after old-age projections");
        var profile = RacialGrowthRules.ResolveGrowthProfile(_content.IdentityCatalog, "elf", "gold_elf");
        bool rejected = false;
        try { RacialGrowthRules.ResolveStage(profile, 601); }
        catch (ArgumentOutOfRangeException) { rejected = true; }
        _test.True(rejected, "Points above the cap must not be silently clamped during reading.");
    }

    private void TestGoldElfAttributeStagesAndResourceState()
    {
        foreach (var expected in new[]
        {
            (Points: 0, Strength: 8, Agility: 10, Constitution: 8, Perception: 8, Intelligence: 8, Willpower: 8),
            (Points: 18, Strength: 8, Agility: 10, Constitution: 8, Perception: 8, Intelligence: 8, Willpower: 8),
            (Points: 49, Strength: 8, Agility: 10, Constitution: 8, Perception: 8, Intelligence: 8, Willpower: 8),
            (Points: 50, Strength: 8, Agility: 10, Constitution: 8, Perception: 8, Intelligence: 10, Willpower: 9),
            (Points: 149, Strength: 8, Agility: 10, Constitution: 8, Perception: 8, Intelligence: 10, Willpower: 9),
            (Points: 150, Strength: 9, Agility: 11, Constitution: 9, Perception: 10, Intelligence: 12, Willpower: 11),
            (Points: 299, Strength: 9, Agility: 11, Constitution: 9, Perception: 10, Intelligence: 12, Willpower: 11),
            (Points: 300, Strength: 10, Agility: 12, Constitution: 10, Perception: 12, Intelligence: 15, Willpower: 13),
            (Points: 599, Strength: 10, Agility: 12, Constitution: 10, Perception: 12, Intelligence: 15, Willpower: 13),
            (Points: 600, Strength: 10, Agility: 12, Constitution: 10, Perception: 14, Intelligence: 18, Willpower: 16),
        })
        {
            var member = Member("elf", "gold_elf", expected.Points);
            AssertSixAttributes(
                Snapshot(member),
                expected.Strength,
                expected.Agility,
                expected.Constitution,
                expected.Perception,
                expected.Intelligence,
                expected.Willpower,
                $"Gold elf G={expected.Points}"
            );
            AssertRawSixAttributes(member, $"Gold elf G={expected.Points}");
        }

        var transitioning = Member("elf", "gold_elf", 299);
        transitioning.progression.UnlockCombatResource("mp");
        transitioning.progression.unit_base_attributes.SetAttributeValue("mp_max", 20);
        transitioning.SetCurrentHp(3);
        transitioning.SetCurrentMp(4);
        int birthHpMax = transitioning.progression.unit_base_attributes.GetAttributeValue("hp_max");
        var party = new PartyState
        {
            leader_member_id = transitioning.member_id,
            main_character_member_id = transitioning.member_id,
            active_member_ids = new StringNameList { transitioning.member_id },
        };
        party.SetMemberState(transitioning);
        using var manager = new CharacterManagementModule();
        manager.setup(party, _content.Skills, _content.Professions, _content.Achievements,
            _content.Items, _content.Quests, _content.Traits, null, _content.IdentityCatalog);
        PartyMemberState managedMember = party.GetMemberState(transitioning.member_id);
        _test.True(managedMember.SetRacialGrowth("gold_elf_growth", 300, 123),
            "Gold elf should accept the adult threshold.");
        var transitioned = manager.GetMemberAttributeSnapshot(managedMember.member_id);
        AssertSixAttributes(transitioned, 10, 12, 10, 12, 15, 13,
            "Gold elf transition from G=299 to G=300 through character management");
        _test.Eq(managedMember.progression.unit_base_attributes.GetAttributeValue("hp_max"), birthHpMax,
            "Character-management projection must not reissue birth HP from the new constitution score.");
        _test.Eq(managedMember.GetCurrentHp(), 3,
            "Character-management projection must not refill current HP.");
        _test.Eq(transitioned.GetValue("mp_max"), 24,
            "The G=300 row should project its 20% bonus onto the existing MP pool.");
        _test.Eq(managedMember.GetCurrentMp(), 4,
            "Character-management projection must not refill current MP when the cap increases.");
        AssertRawSixAttributes(managedMember, "Gold elf after crossing G=300");
    }

    private void AssertSixAttributes(
        AttributeSnapshot snapshot,
        int strength,
        int agility,
        int constitution,
        int perception,
        int intelligence,
        int willpower,
        string context
    )
    {
        _test.Eq(snapshot.GetValue("strength"), strength, $"{context}: strength mismatch.");
        _test.Eq(snapshot.GetValue("agility"), agility, $"{context}: agility mismatch.");
        _test.Eq(snapshot.GetValue("constitution"), constitution, $"{context}: constitution mismatch.");
        _test.Eq(snapshot.GetValue("perception"), perception, $"{context}: perception mismatch.");
        _test.Eq(snapshot.GetValue("intelligence"), intelligence, $"{context}: intelligence mismatch.");
        _test.Eq(snapshot.GetValue("willpower"), willpower, $"{context}: willpower mismatch.");
    }

    private void AssertRawSixAttributes(PartyMemberState member, string context)
    {
        foreach (StringName attribute in UnitBaseAttributes.GetBaseAttributeIdsTyped())
            _test.Eq(member.progression.unit_base_attributes.GetAttributeValue(attribute), 10,
                $"{context}: maturity and age projection must preserve raw {attribute}.");
    }

    private void TestManaRequiresItsOwnUnlockAndPool()
    {
        foreach (string subrace in new[] { "high_elf", "gold_elf" })
        {
            var member = Member("elf", subrace, subrace == "gold_elf" ? 600 : 100);
            member.progression.unit_base_attributes.SetAttributeValue("intelligence", 20);
            _test.Eq(Snapshot(member).GetValue("mp_max"), 0, "Intelligence and racial percentages do not create a mana pool.");
            _test.True(!member.progression.HasCombatResourceUnlocked("mp"), "Maturity does not unlock MP.");
            member.progression.UnlockCombatResource("mp");
            _test.Eq(Snapshot(member).GetValue("mp_max"), 0, "An unlocked empty pool stays empty.");
            member.progression.unit_base_attributes.SetAttributeValue("mp_max", 20);
            member.SetCurrentMp(7);
            _test.Eq(Snapshot(member).GetValue("mp_max"), subrace == "high_elf" ? 22 : 26, "Percentages modify the existing pool.");
            _test.Eq(member.current_mp, 7, "Recalculating the cap does not refill MP.");
        }
        foreach ((int points, int expected) in new[] { (18, 20), (49, 20), (50, 20), (149, 20), (150, 22), (299, 22), (300, 24), (599, 24), (600, 26) })
        {
            var gold = Member("elf", "gold_elf", points);
            gold.progression.UnlockCombatResource("mp");
            gold.progression.unit_base_attributes.SetAttributeValue("mp_max", 20);
            _test.Eq(Snapshot(gold).GetValue("mp_max"), expected, "Gold MP stage percentages replace each other.");
        }
    }

    private void TestPersistentStateIsIndependentOfAge()
    {
        var member = Member("elf", "gold_elf", 168);
        var copy = member.DuplicateState();
        copy.SetRacialGrowth(copy.racial_growth_profile_id, 600, 123);
        _test.Eq(member.racial_growth_points, 168, "A detached copy cannot mutate growth.");
        using var payload = member.ToDictionary();
        var decoded = PartyMemberState.FromDictionary(payload, out string decodeFailure);
        _test.True(decoded != null, $"Current-schema member must round-trip: {decodeFailure}");
        _test.Eq(decoded?.racial_growth_points ?? -1, 168, "Member save keeps growth independent of age 18.");
        payload.Remove("racial_growth_points");
        _test.True(PartyMemberState.FromDictionary(payload) == null, "Missing growth fields are rejected without migration.");
        var party = new PartyState { leader_member_id = member.member_id, main_character_member_id = member.member_id,
            active_member_ids = new StringNameList { member.member_id } };
        party.SetMemberState(member);
        using var lease = party.ToDictionaryLease("elf_growth_runtime_roundtrip");
        var restored = PartyState.FromDictionary(lease.Value)?.GetMemberState(member.member_id);
        _test.Eq(restored?.racial_growth_points ?? -1, 168, "Canonical party snapshot preserves G.");
        _test.Eq(restored?.racial_growth_year_boundary_world_step ?? -1, 123, "Year anchor survives save/load.");
        _test.Eq(restored?.age_years ?? -1, 18, "Save/load never replaces age with G.");
    }

    private void TestWoodMovementThroughBattleFactory()
    {
        var member = Member("elf", "wood_elf");
        var party = new PartyState { leader_member_id = member.member_id,
            active_member_ids = new StringNameList { member.member_id } };
        party.SetMemberState(member);
        using var manager = new CharacterManagementModule();
        manager.setup(party, _content.Skills, _content.Professions, _content.Achievements,
            _content.Items, _content.Quests, _content.Traits, null, _content.IdentityCatalog);
        var runtime = new BattleRuntimeModule();
        try
        {
            runtime.setup(manager, _content.Skills, item_defs: _content.Items);
            // BuildAllyUnits owns the context wrapper through its start scope.
            var units = runtime._unit_factory.BuildAllyUnits(party, new Godot.Collections.Dictionary());
            _test.Eq(units.Count, 1, "Production factory builds one ally.");
            var unit = units[0];
            _test.Eq(unit.GetMovePointCapacity(), 3, "Wood elf has three movement points.");
            _test.Eq(unit.GetCurrentMovePoints(), 3, "Initial movement fills the actual capacity.");
            runtime._unit_factory.RefreshEquipmentProjection(unit);
            _test.Eq(unit.GetCurrentMovePoints(), 3, "Projection refresh does not clamp wood elves back to two.");
            unit.SetCurrentMovePoints(1);
            runtime._unit_factory.RefreshEquipmentProjection(unit);
            _test.Eq(unit.GetCurrentMovePoints(), 1, "Refreshing a projection does not refund spent movement.");
            _test.Eq(new BattleUnitState().GetMovePointCapacity(), 2, "Other units retain the default capacity.");
            unit.SetAnchorCoord(new Vector2I(1, 1));
            var enemy = BattleTestFixture.BuildUnit("wood_hud_enemy", "enemy", new Vector2I(3, 1));
            using var fixture = BattleTestFixture.CreateFlatBattle("wood_hud", new Vector2I(5, 4),
                new[] { unit }, new[] { enemy });
            using var adapter = new BattleHudAdapter();
            var hud = adapter.BuildSnapshot(fixture.State, unit.GetAnchorCoord(), "", "", "",
                Array.Empty<Vector2I>(), 1, Array.Empty<StringName>(), "", "", null);
            _test.Eq(hud.FocusUnit.MoveMax, 3, "HUD focus uses the same movement capacity as battle execution.");
            _test.Eq(hud.FocusUnit.ResourceInfo.Move.Max, 3, "HUD resource bar uses the actual movement capacity.");
        }
        finally { runtime.dispose(); }
    }
}
