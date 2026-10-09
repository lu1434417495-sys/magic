using Godot;

/// <summary>Draw-only ground marker and medallion for a detached board unit.</summary>
public partial class BattleUnitTokenDecoration : Node2D
{
    private static readonly Vector2[] Shield =
    {
        new(-34, -30), new(0, -40), new(34, -30),
        new(32, 16), new(0, 34), new(-32, 16), new(-34, -30),
    };

    public Color FactionColor { get; init; }
    public Vector2 GroundAnchor { get; init; }
    public bool IsActive { get; init; }
    public bool ShowMedallion { get; init; }
    public bool ShowFootContacts { get; init; }
    public Vector2 LeftFootContact { get; set; }
    public Vector2 RightFootContact { get; set; }

    internal BattleDirectionMarker ConfigureDirectionMarker(Vector2 east, Vector2 south,
        BattleFacing facing, bool locked)
    {
        var marker = new BattleDirectionMarker
        {
            Name = BattleUnitTokenParts.DirectionMarkerName,
            ZIndex = 3,
        };
        AddChild(marker);
        marker.Configure(GroundAnchor, facing, east, south,
            IsActive ? new Color(1, .83f, .43f) : FactionColor.Lightened(.25f),
            selected: IsActive, hovered: false, locked, drawPlate: true, outward: .42f);
        return marker;
    }

    public override void _Draw()
    {
        if (ShowFootContacts)
        {
            DrawFootContact(LeftFootContact);
            DrawFootContact(RightFootContact);
        }
        else
        {
            DrawSetTransform(GroundAnchor + new Vector2(0, 3), 0, new Vector2(1, 0.3f));
            DrawCircle(Vector2.Zero, 62, new Color(0.04f, 0.035f, 0.03f, 0.12f), antialiased: true);
            DrawCircle(Vector2.Zero, 53, new Color(0.04f, 0.035f, 0.03f, 0.28f), antialiased: true);
        }
        DrawSetTransform(Vector2.Zero);
        if (!ShowMedallion)
            return;

        DrawLine(new Vector2(0, 24), GroundAnchor, new Color(0.13f, 0.14f, 0.16f), 8, true);
        DrawColoredPolygon(Shield, new Color(0.08f, 0.10f, 0.13f));
        DrawPolyline(Shield, FactionColor, 3, true);
        DrawSetTransform(new Vector2(0, -3), 0, new Vector2(0.84f, 0.83f));
        DrawPolyline(Shield, new Color(FactionColor, 0.32f), 1.5f, true);
        DrawSetTransform(Vector2.Zero);
        if (IsActive)
        {
            DrawColoredPolygon(new[]
            {
                new Vector2(-7, -49), new Vector2(7, -49), new Vector2(0, -42),
            }, new Color(1, 0.87f, 0.52f));
        }
    }

    private void DrawFootContact(Vector2 contact)
    {
        DrawSetTransform(contact, 0, new Vector2(1, 0.32f));
        DrawCircle(Vector2.Zero, 15, new Color(0.04f, 0.035f, 0.03f, 0.10f), antialiased: true);
        DrawCircle(Vector2.Zero, 10, new Color(0.04f, 0.035f, 0.03f, 0.24f), antialiased: true);
    }
}
