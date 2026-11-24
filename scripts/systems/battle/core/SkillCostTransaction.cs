using Godot;
using System.Collections.Generic;
using System.Linq;

internal sealed class SkillCostTransaction
{
    internal List<BattleHuntRootPlan> HuntPlans { get; set; } = new();
    internal Dictionary<StringName, int> HuntAcceptedCharacterLevels { get; set; } = new();
    internal StringName SkillId { get; set; } = "";
    internal int SkillLevel { get; set; } = 1;
    internal int ApCost { get; set; }
    internal BattleEquipmentSpellCast EquipmentSpellCast { get; set; }
    internal BattleTemporarySkillCastOrigin TemporarySkillOrigin { get; set; }
    internal BattleEquipmentRangedCommandState EquipmentRangedCommandState { get; set; }
    internal long EquipmentMeleeCommandId { get; set; }
    internal BattleAmbushCommandPlan AmbushPlan { get; set; }
    internal BattleMovementAttackCommandPlan MovementAttackPlan { get; set; }
    internal int MpCost { get; set; }
    internal int StaminaCost { get; set; }
    internal int AuraCost { get; set; }
    internal int CooldownTurns { get; set; }
    internal int PrecastDamage { get; set; }

    internal bool HasResourceCost => MpCost > 0 || StaminaCost > 0 || AuraCost > 0;

    internal SkillCostTransaction Clone()
    {
        return new SkillCostTransaction
        {
            HuntPlans = HuntPlans.Select(p => p.Clone()).ToList(),
            HuntAcceptedCharacterLevels = new(HuntAcceptedCharacterLevels),
            EquipmentSpellCast = EquipmentSpellCast?.Clone(),
            TemporarySkillOrigin = TemporarySkillOrigin,
            EquipmentRangedCommandState = EquipmentRangedCommandState?.Clone(),
            EquipmentMeleeCommandId = EquipmentMeleeCommandId,
            AmbushPlan = AmbushPlan?.Clone(),
            MovementAttackPlan = MovementAttackPlan?.Clone(),
            SkillId = SkillId,
            SkillLevel = SkillLevel,
            ApCost = ApCost,
            MpCost = MpCost,
            StaminaCost = StaminaCost,
            AuraCost = AuraCost,
            CooldownTurns = CooldownTurns,
            PrecastDamage = PrecastDamage,
        };
    }

    internal static SkillCostTransaction CooldownOnly(
        StringName skillId,
        int skillLevel,
        int cooldownTurns
    )
    {
        return new SkillCostTransaction
        {
            SkillId = skillId,
            SkillLevel = skillLevel,
            CooldownTurns = Mathf.Max(0, cooldownTurns),
        };
    }
}
