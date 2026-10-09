using System;
using System.Collections.Generic;
using Godot;

// Shared controlled units and random-outcome seam. Commands and damage still use production owners.
internal static class ComboStrikePresentationFixture
{
    internal static readonly StringName SkillId = "warrior_combo_strike";

    internal static BattleUnitState Actor(Vector2I coord, int stamina = 100, int level = 0,
        StringName skillId = default)
    {
        if (skillId is null || skillId == (StringName)"") skillId = SkillId;
        BattleUnitState unit = Unit("combo_actor", "player", coord, "battle.unit.player.warrior");
        unit.display_name = "连击演示";
        unit.control_mode = "manual";
        unit.SetKnownActiveSkillIds(new[] { skillId });
        unit.SetKnownSkillLevelTyped(skillId, level, preserveZero: true);
        unit.attribute_snapshot.SetValue("base_attack_bonus", 5);
        unit.attribute_snapshot.SetValue("attack_bonus", 5);
        unit.attribute_snapshot.SetValue("stamina_max", Math.Max(100, stamina));
        unit.SetCurrentStamina(stamina);
        ApplyWeapon(unit);
        return unit;
    }

    internal static BattleUnitState Unit(string id, string faction, Vector2I coord,
        StringName sprite, int hp = 100)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, 2, hp);
        unit.battle_sprite_asset_id = sprite;
        unit.attribute_snapshot.SetValue("strength", 10);
        unit.attribute_snapshot.SetValue("agility", 10);
        unit.attribute_snapshot.SetValue("armor_class", 12);
        unit.SetFacing(BattleFacing.East);
        return unit;
    }

    internal static void ApplyWeapon(BattleUnitState unit) => unit.ApplyWeaponProjectionTyped(new WeaponProjection
    {
        weapon_profile_kind = "equipped", weapon_item_id = "combo_fixture_weapon",
        weapon_profile_type_id = "long_sword", weapon_range_type = "melee", weapon_family = "sword",
        weapon_current_grip = "one_handed", weapon_attack_range = 1,
        weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6 },
        weapon_two_handed_dice = new WeaponDice(), weapon_physical_damage_tag = "physical_slash",
    });

    internal static BattleCommand Command(BattleUnitState actor, BattleUnitState target,
        StringName skillId = default)
    {
        if (skillId is null || skillId == (StringName)"") skillId = SkillId;
        return new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill, unit_id = actor.unit_id,
            skill_id = skillId, skill_entry_id = BattleSkillEntryIds.KnownSkill(skillId),
            target_unit_id = target.unit_id, target_coord = target.GetAnchorCoord(),
        };
    }

    internal static ComboStrikeSequenceHitResolver Configure(BattleRuntimeModule runtime,
        int successfulStages = 3, bool critical = false, bool firstMissThenHit = false)
    {
        BattleTestFixture.ConfigureDamageResolverForTests(runtime, new FixedHitMaxDamageResolver());
        var hits = new ComboStrikeSequenceHitResolver(successfulStages, critical, firstMissThenHit);
        BattleTestFixture.ConfigureHitResolverForTests(runtime, hits);
        return hits;
    }

    internal static SkillDefinition FixedRepeatSkill()
    {
        using var repeat = new CombatEffectDef
            { effect_type = "fixed_repeat_attack", stop_on_miss = false, fixed_attack_count = 3 };
        using var damage = new CombatEffectDef
            { effect_type = "damage", requires_weapon = true, add_weapon_dice = true,
                use_weapon_physical_damage_tag = true };
        StringName id = "combo_fixed_fixture";
        return TestSkillDefinitionProjection.BuildSkill(id, "固定连击测试",
            TestSkillDefinitionProjection.BuildCombatProfile(id,
                effects: new[]
                {
                    CombatEffectDefinition.FromDiagnosticFixture(damage, "combo_fixed.damage"),
                    CombatEffectDefinition.FromDiagnosticFixture(repeat, "combo_fixed.repeat"),
                }, rangeValue: 1, apCost: 1), tags: new StringName[] { "melee" });
    }
}

internal sealed partial class ComboStrikeSequenceHitResolver : FixedHitResolver
{
    private readonly int _successfulStages;
    private readonly bool _critical;
    private readonly bool _firstMissThenHit;
    internal int Calls { get; private set; }
    internal int ReactionCalls { get; private set; }
    internal ComboStrikeSequenceHitResolver(int successfulStages, bool critical, bool firstMissThenHit)
    {
        _successfulStages = successfulStages;
        _critical = critical;
        _firstMissThenHit = firstMissThenHit;
    }

    public override AttackResolutionMetadata ResolveAttackMetadata(BattleUnitState source,
        BattleUnitState target, AttackCheckInput check, AttackContext context)
    {
        if (source.unit_id != new StringName("combo_actor"))
        {
            ReactionCalls++;
            return base.ResolveAttackMetadata(source, target, check, context);
        }
        int index = Calls++;
        bool hit = _firstMissThenHit ? index > 0 : index < _successfulStages;
        bool critical = hit && _critical && index == 0;
        return BuildFixedAttackMetadata(check, context,
            critical ? "critical_hit" : hit ? "hit" : "miss", hit, critical, !hit);
    }
}
