using Godot;

internal enum BattleLocalIlluminationKind
{
    None,
    Moonlight,
}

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

    internal static BattleLocalIlluminationResult None =>
        new(BattleLocalIlluminationKind.None, new Vector2I(-1, -1), "", "", 0, 0);
}
