using System;
using System.Collections.Generic;
using System.Linq;

// Only committed damage events cross this boundary. No weapon/skill lookup or
// damage calculation is allowed when the caption is eventually played.
internal readonly record struct BattleDamageComponent(
    DamageTagKind Kind,
    int HpDamage,
    int ShieldAbsorbed,
    int TemporaryHpAbsorbed = 0
);

internal sealed class BattleDamagePresentation
{
    internal static BattleDamagePresentation Empty { get; } = new(Array.Empty<BattleDamageComponent>());
    internal IReadOnlyList<BattleDamageComponent> Components { get; }

    internal BattleDamagePresentation(IEnumerable<BattleDamageComponent> components)
    {
        Components = Array.AsReadOnly(components.ToArray());
    }

    internal static BattleDamagePresentation From(AttackEffectResolutionResult result)
    {
        if (result.DamageEvents == null || result.DamageEvents.Length == 0) return Empty;
        var components = new List<BattleDamageComponent>();
        foreach (DamageEventResult damage in result.DamageEvents)
        {
            DamageTagKind kind = damage.DamageTag == null ? DamageTagKind.Unknown
                : DamageTagContentRules.ToDamageTagKind(damage.DamageTag);
            int index = components.FindIndex(component => component.Kind == kind);
            if (index < 0)
                components.Add(new(
                    kind,
                    damage.HpDamage,
                    damage.ShieldAbsorbed,
                    damage.TemporaryHpAbsorbed
                ));
            else
            {
                BattleDamageComponent previous = components[index];
                components[index] = previous with
                {
                    HpDamage = previous.HpDamage + damage.HpDamage,
                    ShieldAbsorbed = previous.ShieldAbsorbed + damage.ShieldAbsorbed,
                    TemporaryHpAbsorbed =
                        previous.TemporaryHpAbsorbed + damage.TemporaryHpAbsorbed,
                };
            }
        }
        return new(components);
    }
}
