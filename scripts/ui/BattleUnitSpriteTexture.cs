using Godot;

/// <summary>Authored sole contacts in the atlas frame's logical pixel coordinates.</summary>
[GlobalClass]
public partial class BattleUnitSpriteTexture : AtlasTexture
{
    [Export] public Vector2 LeftFootContact { get; set; }
    [Export] public Vector2 RightFootContact { get; set; }
    /// <summary>Spell focus (for example a staff crystal); zero when the pose has none.</summary>
    [Export] public Vector2 CastPoint { get; set; }
    /// <summary>Projectile release socket in the authored frame; independent of spell focus.</summary>
    [Export] public Vector2 ProjectilePoint { get; set; }
    /// <summary>Authored blade segment for weapon-bound light and slash release.</summary>
    [Export] public Vector2 BladeBasePoint { get; set; }
    [Export] public Vector2 BladeTipPoint { get; set; }

    public Vector2 GroundAnchor => (LeftFootContact + RightFootContact) * 0.5f;
    public bool HasCastPoint => CastPoint != Vector2.Zero;
}
