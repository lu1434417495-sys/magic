using System;
using Godot;

public sealed class EquipmentGrantedResourceRecoveryDefinition
{
    public StringName GrantedActionId { get; init; } = "";
    public int MpAmount { get; init; }
    public int HpMaxPercent { get; init; }
    public int MpMaxPercent { get; init; }

    public int ResolveHpAmount(int maximum, int current) => current <= 0 ? 0
        : ResolveAmount(0, HpMaxPercent, maximum, current);
    public int ResolveMpAmount(int maximum, int current, bool unlocked) => !unlocked ? 0
        : ResolveAmount(MpAmount, MpMaxPercent, maximum, current);

    private static int ResolveAmount(int flat, int percent, int maximum, int current) =>
        (int)Math.Min((long)flat + (long)Math.Max(0, maximum) * percent / 100,
            Math.Max(0L, (long)maximum - current));
}
