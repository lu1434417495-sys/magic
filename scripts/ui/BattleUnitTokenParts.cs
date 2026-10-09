using Godot;

// Named children of a battle unit token. The board builds them here by name; the board,
// action players and windup indicators look them up only through these accessors.
internal static class BattleUnitTokenParts
{
    internal const string BodyName = "UnitSprite";
    internal const string DecorationName = "UnitDecoration";
    internal const string DirectionMarkerName = "DirectionMarker";
    internal const string GlyphName = "UnitGlyphLabel";
    internal const string HealthBarName = "HealthBarRoot";
    internal const string HealthFillName = "HealthBarFill";
    internal const string HealthTextName = "HealthBarTextLabel";

    internal static Sprite2D TokenBody(this Node token) => token?.GetNodeOrNull<Sprite2D>(BodyName);

    internal static BattleUnitTokenDecoration TokenDecoration(this Node token) =>
        token?.GetNodeOrNull<BattleUnitTokenDecoration>(DecorationName);

    internal static BattleDirectionMarker TokenDirectionMarker(this Node token) =>
        token?.GetNodeOrNull<BattleDirectionMarker>($"{DecorationName}/{DirectionMarkerName}");

    internal static Label TokenGlyph(this Node token) => token?.GetNodeOrNull<Label>(GlyphName);
    internal static Control TokenHealthBar(this Node token) => token?.GetNodeOrNull<Control>(HealthBarName);

    internal static ColorRect TokenHealthFill(this Node token) =>
        token?.GetNodeOrNull<ColorRect>($"{HealthBarName}/{HealthFillName}");

    internal static Label TokenHealthText(this Node token) =>
        token?.GetNodeOrNull<Label>($"{HealthBarName}/{HealthTextName}");
}
