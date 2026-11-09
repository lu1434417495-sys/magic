using System.Collections.Generic;
using Godot;

// 伤害范围是共享预览事实，不依赖构建它的规则服务。
public readonly record struct BattleDamageDiceRange(
    int DiceCount,
    int DiceSides,
    int DiceBonus,
    int MinDamage,
    int MaxDamage
)
{
    public static BattleDamageDiceRange Empty => new(0, 0, 0, 0, 0);
}

public readonly record struct BattleDamageEffectRange(
    int EffectIndex,
    int Power,
    bool AddWeaponDice,
    int MinDamage,
    int MaxDamage,
    BattleDamageDiceRange SkillDiceRange,
    BattleDamageDiceRange WeaponDiceRange
);

public readonly record struct BattleSkillDamagePreview(
    bool HasDamage,
    int MinDamage,
    int MaxDamage,
    IReadOnlyList<BattleDamageEffectRange> DamageRanges,
    StringName ResourceTransferKind = default,
    int MinResourceDrained = 0,
    int MaxResourceDrained = 0,
    int MinResourceRestored = 0,
    int MaxResourceRestored = 0
)
{
    public bool HasResourceTransfer =>
        !string.IsNullOrEmpty(ResourceTransferKind?.ToString());

    public string SummaryText
    {
        get
        {
            string damageText = HasDamage
                ? FormatRange("伤害", MinDamage, MaxDamage)
                : "";
            if (!HasResourceTransfer)
                return damageText;
            string transferText = ResourceTransferKind == new StringName("mp")
                ? $"{FormatRange("魔力流失", MinResourceDrained, MaxResourceDrained)} · "
                    + FormatRange("魔力恢复", MinResourceRestored, MaxResourceRestored)
                : FormatRange("生命恢复", MinResourceRestored, MaxResourceRestored);
            return string.IsNullOrEmpty(damageText)
                ? transferText
                : $"{damageText} · {transferText}";
        }
    }

    private static string FormatRange(string label, int minimum, int maximum) =>
        minimum == maximum ? $"{label} {minimum}" : $"{label} {minimum}-{maximum}";
}
