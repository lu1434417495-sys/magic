using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_human_mastery_gain_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            var content = GameSessionTestFactory.GetProcessSnapshot();
            var skill = content.Skills.Values.First(value => value.MaxLevel > 0
                && (value.MasterySources.Count == 0
                    || (value.MasterySources.Contains(new StringName("battle"))
                        && value.MasterySources.Contains(new StringName("training")))));
            var party = new PartyState();
            var human = Member("human_test", "human", "common_human", skill.SkillId);
            var otherRace = content.Races.Values.First(value => value.RaceId != "human");
            var other = Member("other_test", otherRace.RaceId, otherRace.DefaultSubraceId, skill.SkillId);
            party.SetMemberState(human);
            party.SetMemberState(other);
            using var manager = new CharacterManagementModule();
            manager.setup(party, content.Skills, content.Professions, content.Achievements,
                content.Items, content.Quests, content.Traits, null, content.IdentityCatalog);

            foreach (StringName source in new StringName[] { "battle", "battle_rating", "training", "npc_teach", "quest" })
            {
                int before = human.progression.GetSkillProgress(skill.SkillId).total_mastery_earned;
                var result = manager.GrantSkillMasteryFromSource(human.member_id, skill.SkillId, 3, source);
                _test.Eq(human.progression.GetSkillProgress(skill.SkillId).total_mastery_earned - before,
                    6, $"Human receives doubled mastery from {source}.");
                _test.Eq(result.MasteryChangesTyped[0].MasteryAmount, 6,
                    "Award receipt records the actual doubled amount.");
                var otherResult = manager.GrantSkillMasteryFromSource(other.member_id, skill.SkillId, 3, source);
                _test.Eq(otherResult.MasteryChangesTyped[0].MasteryAmount, 3,
                    "A race without the multiplier receives the base amount.");
            }
            _test.Eq(human.progression.GetSkillProgress(skill.SkillId).mastery_from_battle, 12,
                "Battle bookkeeping uses the doubled amount exactly once.");
            _test.Eq(human.progression.GetSkillProgress(skill.SkillId).mastery_from_training, 18,
                "Training and normalized non-battle rewards use the doubled amount exactly once.");
            var restored = human.DuplicateState();
            party.SetMemberState(restored);
            var next = manager.GrantSkillMasteryFromSource(human.member_id, skill.SkillId, 3, "training");
            _test.Eq(next.MasteryChangesTyped[0].MasteryAmount, 6, "Restoring state does not stack the multiplier.");
            _test.Eq(restored.progression.GetSkillProgress(skill.SkillId).total_mastery_earned, 36,
                "Existing mastery is never multiplied again.");
            _test.Eq(manager.GrantSkillMasteryFromSource(human.member_id, "missing_skill", 3, "training")
                .MasteryChangesTyped.Count, 0, "The multiplier does not bypass award legality.");
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Human mastery gain regression"));
    }

    private static PartyMemberState Member(StringName id, StringName race, StringName subrace, StringName skill)
    {
        var member = new PartyMemberState { member_id = id, progression = new UnitProgress { unit_id = id } };
        member.SetIdentity(race, subrace);
        member.progression.SetSkillProgress(new UnitSkillProgress
        {
            skill_id = skill, is_learned = true, skill_level = 1,
        });
        return member;
    }
}
