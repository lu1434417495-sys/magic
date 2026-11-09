internal readonly record struct BattleDamageSourceFacts(
    DamageNatureKind DamageNature,
    bool IsNormalActiveSpell,
    bool IsSingleUnitTarget,
    bool IsNormalActiveRoot,
    bool ExcludeFromSpellAbsorption
)
{
    internal BattleHuntSegmentPlan HuntPlan { get; init; }
    internal WeaponMaterialKind WeaponMaterial { get; init; }
    internal static BattleDamageSourceFacts Unknown =>
        new(DamageNatureKind.Unknown, false, false, false, false);

    internal bool QualifiesForSpellAbsorption =>
        IsNormalActiveSpell
        && IsSingleUnitTarget
        && IsNormalActiveRoot
        && !ExcludeFromSpellAbsorption;

    internal BattleDamageSourceFacts WithDamageNature(DamageNatureKind nature) =>
        this with { DamageNature = nature };

    internal BattleDamageSourceFacts ExcludingSpellAbsorption() =>
        this with { ExcludeFromSpellAbsorption = true };
}
