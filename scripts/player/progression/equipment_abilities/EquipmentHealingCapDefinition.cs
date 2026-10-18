public enum EquipmentHealingCapKind
{
    FixedAmount,
    MaximumHpPercent,
}

internal static class EquipmentHealingCapContentRules
{
    internal static bool TryParse(string value, out EquipmentHealingCapKind kind)
    {
        kind = EquipmentHealingCapKind.FixedAmount;
        if (value == "fixed_amount") return true;
        if (value != "maximum_hp_percent") return false;
        kind = EquipmentHealingCapKind.MaximumHpPercent;
        return true;
    }
}
