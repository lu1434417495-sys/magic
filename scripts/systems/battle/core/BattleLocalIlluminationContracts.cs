using Godot;

internal enum BattleLocalIlluminationKind
{
    None,
    Moonlight,
    EquipmentLight,
}

internal readonly record struct BattleEquipmentIlluminationResult(
    bool IsBright, bool SuppressesMagicalDarkness,
    int BrightExpiresAtTu = int.MaxValue, int SuppressionExpiresAtTu = int.MaxValue);

internal readonly record struct BattleLocalIlluminationResult(
    BattleLocalIlluminationKind Kind,
    Vector2I SourceCoord,
    StringName FieldInstanceId,
    StringName EffectId,
    int Radius,
    int RemainingTu
)
{
    internal bool IsMoonlit => Kind == BattleLocalIlluminationKind.Moonlight;
    internal bool IsIlluminated => Kind != BattleLocalIlluminationKind.None;

    internal static BattleLocalIlluminationResult None =>
        new(BattleLocalIlluminationKind.None, new Vector2I(-1, -1), "", "", 0, 0);
}
