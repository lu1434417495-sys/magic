using System.Collections.Generic;
using Godot;

public partial class run_starting_boon_state_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        TestReceiptRoundTripsAndRejectsCorruption();
        TestAuraSupportRequiresLearnedRewardAndCapsRecovery();

        RequestTestExit(_test.Finish("Starting boon state regression"));
    }

    private void TestReceiptRoundTripsAndRejectsCorruption()
    {
        PartyMemberState member = BuildMember();
        member.StartingBoon = new StartingBoonReceipt(
            "draw-0001",
            StartingBoonRules.LegendaryTierId,
            "legendary_aura",
            2
        );

        PartyState party = new()
        {
            leader_member_id = "hero",
            main_character_member_id = "hero",
            active_member_ids = new Godot.Collections.Array<StringName> { "hero" },
        };
        party.SetMemberState(member);
        using GodotProjectionLease<Godot.Collections.Dictionary> lease =
            party.ToDictionaryLease("starting_boon_state_regression");
        PartyState restoredParty = PartyState.FromDictionary(lease.Value, out string failure);
        PartyMemberState restored = restoredParty?.GetMemberState("hero");
        _test.True(restored != null, $"formal save snapshot should round-trip receipt: {failure}");
        _test.Eq(restored?.StartingBoon?.DrawId ?? "", "draw-0001", "draw id should persist.");
        _test.Eq(
            restored?.StartingBoon?.BoonId.ToString() ?? "",
            "legendary_aura",
            "boon id should persist."
        );

        PartyMemberState duplicate = member.DuplicateState();
        _test.Eq(
            duplicate.StartingBoon.BirthLuckAtDraw,
            2,
            "duplicate should retain the immutable receipt."
        );
        _test.True(
            !ReferenceEquals(
                member.StartingBoon.ToDictionary(),
                duplicate.StartingBoon.ToDictionary()
            ),
            "save projections should not share mutable dictionaries."
        );

        Godot.Collections.Dictionary corrupt = member.ToDictionary();
        Godot.Collections.Dictionary corruptReceipt =
            corrupt["starting_boon"].AsGodotDictionary();
        corruptReceipt["tier_id"] = (string)StartingBoonRules.OrdinaryTierId;
        PartyMemberState rejected = PartyMemberState.FromDictionary(corrupt, out string corruptFailure);
        _test.True(rejected == null, "tier and birth luck mismatch should be rejected.");
        _test.True(
            corruptFailure.Contains("starting_boon"),
            "receipt corruption should identify starting_boon."
        );

        Godot.Collections.Dictionary emptyReceipt = member.ToDictionary();
        emptyReceipt["starting_boon"] = new Godot.Collections.Dictionary();
        PartyMemberState withoutReceipt = PartyMemberState.FromDictionary(emptyReceipt, out failure);
        _test.True(withoutReceipt != null, $"empty starting_boon should be legal: {failure}");
        _test.True(withoutReceipt?.StartingBoon == null, "empty starting_boon should decode as no receipt.");
    }

    private void TestAuraSupportRequiresLearnedRewardAndCapsRecovery()
    {
        StartingBoonDefinition definition = new(
            "legendary_aura",
            StartingBoonRules.LegendaryTierId,
            "human",
            "Legendary Aura",
            "Aura support",
            "",
            StartingBoonRewardKind.Skill,
            "aura_reward_skill",
            initialAura: 30,
            dailyAuraRecovery: 8
        );
        IReadOnlyDictionary<StringName, StartingBoonDefinition> definitions =
            new Dictionary<StringName, StartingBoonDefinition>
            {
                [definition.Id] = definition,
            };
        PartyMemberState member = BuildMember();
        member.StartingBoon = new StartingBoonReceipt(
            "draw-0002",
            StartingBoonRules.LegendaryTierId,
            definition.Id,
            2
        );
        var service = new StartingBoonResourceSupportService();

        int supportedAura = service.ApplyInitialSupport(member, definition);
        _test.Eq(supportedAura, 30, "initial support should establish the configured aura pool.");
        _test.Eq(member.current_aura, 30, "initial support should fill the established aura pool.");
        _test.True(
            member.progression.HasCombatResourceUnlocked(
                CombatResourceIds.ToStringName(CombatResourceIdKind.Aura)
            ),
            "initial support should unlock aura."
        );

        member.SetCurrentAura(5);
        _test.Eq(
            service.ApplyDailyRecovery(member, definitions, 2, 30),
            0,
            "daily recovery should require the receipt reward skill to remain learned."
        );
        member.progression.SetSkillProgress(
            new UnitSkillProgress
            {
                skill_id = definition.RewardId,
                is_learned = true,
                skill_level = 0,
            }
        );
        _test.Eq(
            service.ApplyDailyRecovery(member, definitions, 2, 30),
            16,
            "daily recovery should scale by elapsed days."
        );
        _test.Eq(member.current_aura, 21, "daily recovery should add to current aura.");
        _test.Eq(
            service.ApplyDailyRecovery(member, definitions, 9, 30),
            9,
            "daily recovery should report only the amount restored before the cap."
        );
        _test.Eq(member.current_aura, 30, "daily recovery should cap at effective aura max.");
    }

    private static PartyMemberState BuildMember()
    {
        return new PartyMemberState
        {
            member_id = "hero",
            display_name = "Hero",
            progression = new UnitProgress
            {
                unit_id = "hero",
                display_name = "Hero",
                unit_base_attributes = new UnitBaseAttributes(),
            },
            equipment_state = new EquipmentState(),
        };
    }
}
