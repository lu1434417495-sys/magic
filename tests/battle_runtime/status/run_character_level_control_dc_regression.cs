using System;
using System.Linq;
using Godot;

public partial class run_character_level_control_dc_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            using var fixture = new BountyHunterRuntimeFixture();
            var source = fixture.Source;
            var target = fixture.Prey;
            var skill = fixture.Skills["equipment_bounty_hunter_rope"];
            var effect = skill.CombatProfile.EffectDefinitions.Single();
            target.attribute_snapshot.SetValue("agility", 30);
            target.attribute_snapshot.SetValue("agility_modifier", 10);
            foreach ((int level, int dc) in new[] { (1,17), (10,17), (11,19), (16,19), (17,21), (20,21) })
            {
                source.CharacterLevel = level;
                target.EraseStatusEffect("rooted");
                var failed = Resolve(fixture, effect, dc - 11);
                _test.True(failed.SaveResults.Length == 1 && failed.SaveResults[0].Dc == dc,
                    $"level {level} should resolve DC {dc} through the status producer");
                _test.True(target.HasStatusEffect("rooted"), $"level {level} failed save must root");
                target.EraseStatusEffect("rooted");
                var success = Resolve(fixture, effect, dc - 10);
                _test.True(success.SaveResults.Length == 1 && success.SaveResults[0].Dc == dc,
                    $"level {level} successful save should retain the resolved DC");
                _test.False(target.HasStatusEffect("rooted"), $"level {level} successful save must prevent root");
            }
            target.AddSaveImmunityTagTyped("agility");
            target.EraseStatusEffect("rooted");
            Resolve(fixture, effect, 1);
            _test.False(target.HasStatusEffect("rooted"), "save immunity prevents the control contribution");

            var other = fixture.OtherPrey;
            other.attribute_snapshot.SetValue("agility", 30);
            other.attribute_snapshot.SetValue("agility_modifier", 10);
            source.CharacterLevel = 20;
            var root = new BattleRootDamageCommandState();
            root.AcceptedCharacterLevels[source.unit_id] = 10;
            var action = new BattleAttackActionContext(new BattleAttackActionId(1), 1,
                BattleEffectOrigin.PlayerCommand(), BattleAttackDeliveryKind.MeleeWeapon, root);
            var context = DamageResolutionContext.ForSkill(skill.SkillId).WithBattleState(fixture.State)
                .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
                .WithAttackAction(action).WithSaveRollOverrides(new[] { 8 });
            var frozen = fixture.Runtime.GetDamageResolver().ResolveEffects(source, other, new[] { effect }, context);
            _test.True(frozen.SaveResults.Length == 1 && frozen.SaveResults[0].Dc == 17,
                "status execution should use the accepted level after the source level changes");
            _test.False(other.HasStatusEffect("rooted"), "roll 18 succeeds against frozen DC 17");
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Character-level control DC regression"));
    }
    private static AttackEffectResolutionResult Resolve(BountyHunterRuntimeFixture fixture,
        CombatEffectDefinition effect, int roll) => fixture.Runtime.GetDamageResolver().ResolveEffects(
            fixture.Source, fixture.Prey, new[] { effect },
            DamageResolutionContext.ForSkill("equipment_bounty_hunter_rope").WithBattleState(fixture.State)
                .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect).WithSaveRollOverrides(new[] { roll }));
}
