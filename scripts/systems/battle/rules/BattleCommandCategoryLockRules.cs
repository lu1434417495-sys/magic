using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattleCommandCategoryLockRules
{
    internal static BattleCommandCategory GetLockedCategory(BattleUnitState unit) => unit == null
        || !unit.IsAlive()
        ? BattleCommandCategory.None : unit.GetStatusEffectsTyped().Where(s => s.stacks > 0 && s.duration > 0)
            .Aggregate(BattleCommandCategory.None, (value, s) => value | s.CommandLockCategory);

    internal static bool ClearForDeath(BattleUnitState unit)
    {
        if (unit == null)
            return false;
        bool changed = false;
        foreach (
            BattleStatusEffectState status in unit.GetStatusEffectsTyped()
                .Where(entry => entry.CommandLockCategory != BattleCommandCategory.None)
                .ToArray()
        )
            changed |= unit.RemoveStatusEffect(status.status_id);
        return changed;
    }

    internal static bool MovementLocked(BattleUnitState unit) => (GetLockedCategory(unit) & BattleCommandCategory.Move) != 0;

    internal static BattleCommandCategory Classify(SkillDefinition skill, CombatCastVariantDefinition variant = null)
    {
        if (skill?.CombatProfile == null) return BattleCommandCategory.None;
        var result = BattleCommandCategory.None;
        // Equipment spells are explicitly classified by their delivery; they are not learned spells.
        if (BattleSkillSpellClassificationRules.IsNormalSpell(skill)
            || skill.CombatProfile.DeliveryCategories.Any(x => x is not null && (x == "spell" || x == "projectile_spell")))
            result |= BattleCommandCategory.Spell;
        var effects = variant?.EffectDefinitions ?? skill.CombatProfile.EffectDefinitions;
        if (effects.Any(e => e.RequiresWeapon || e.AddWeaponDice || e.UseWeaponPhysicalDamageTag
            || e.EffectKind is BattleEffectKind.FixedRepeatAttack or BattleEffectKind.RepeatAttackUntilFail))
            result |= BattleCommandCategory.Attack;
        if (effects.Any(e => e.EffectKind is BattleEffectKind.Charge or BattleEffectKind.SourceRetreat
            or BattleEffectKind.VaultBehindTarget or BattleEffectKind.PositionSwap
            || e.EffectKind == BattleEffectKind.ForcedMove && (e.EffectTargetTeamFilter == "self"
                || e.ForcedMoveModeKind is BattleForcedMoveMode.Blink or BattleForcedMoveMode.Jump)))
            result |= BattleCommandCategory.Move;
        return result;
    }

    internal static string GetBlockReason(BattleUnitState unit, SkillDefinition skill, CombatCastVariantDefinition variant = null)
    {
        var blocked = GetLockedCategory(unit) & Classify(skill, variant);
        if ((blocked & BattleCommandCategory.Attack) != 0) return "攻击类别已被封锁。";
        if ((blocked & BattleCommandCategory.Spell) != 0) return "施法类别已被封锁。";
        if ((blocked & BattleCommandCategory.Move) != 0) return "移动类别已被封锁。";
        return "";
    }

    // Called only after canonical save/status-immunity resolution permits the rider.
    internal static bool Apply(BattleUnitState target, BattleUnitState source, CombatEffectDefinition effect, int duration)
    {
        if (target?.IsAlive() != true || effect?.CommandLockCategory == BattleCommandCategory.None || duration <= 0)
            return false;
        foreach (var prior in target.GetStatusEffectsTyped().Where(s => s.CommandLockCategory != BattleCommandCategory.None).ToArray())
        {
            duration = Math.Max(duration, prior.duration);
            target.RemoveStatusEffect(prior.status_id);
        }
        var status = new BattleStatusEffectState
        {
            status_id = effect.SaveFailureStatusId, source_unit_id = source?.unit_id ?? new StringName(""),
            duration = duration, stacks = 1, power = 1, stack_behavior = "refresh", stack_limit = 1,
            counts_as_debuff_override = true, counts_as_debuff = true,
            dispellable_magic = true, dispellable_harmful_magic = true,
            CommandLockCategory = effect.CommandLockCategory,
            display_label = effect.CommandLockCategory switch
            { BattleCommandCategory.Attack => "攻击封锁", BattleCommandCategory.Spell => "施法封锁", _ => "移动封锁" },
        };
        target.SetStatusEffect(status);
        return true;
    }
}
