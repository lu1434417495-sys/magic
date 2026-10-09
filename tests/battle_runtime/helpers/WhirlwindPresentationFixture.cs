using Godot;

internal static class WhirlwindPresentationFixture
{
    internal static readonly StringName SkillId = "warrior_whirlwind_slash";
    internal static BattleUnitState Actor(Vector2I coord, string appearance = "battle.unit.player.warrior")
    {
        var actor = ComboStrikePresentationFixture.Actor(coord, 1000, 9, SkillId);
        actor.display_name = "旋风斩演示"; actor.battle_sprite_asset_id = appearance;
        actor.attribute_snapshot.SetValue("aura_max", 1000); actor.SetCurrentAura(1000);
        actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Aura));
        actor.SetCurrentAp(4); return actor;
    }
    internal static BattleCommand Command(BattleUnitState actor, Vector2I destination) => new()
    {
        CommandKind = BattleCommandKind.Skill,
        unit_id = actor.unit_id,
        skill_id = SkillId,
        skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId),
        skill_variant_id = "whirlwind_charge",
        target_coord = destination,
        target_coords = new Godot.Collections.Array<Vector2I> { destination },
    };
}
