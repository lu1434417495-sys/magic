using System;
using Godot;

// A borrowed standing pose. Capture only after projecting a committed snapshot/facing,
// restore before applying the next authored frame or the terminal snapshot.
internal sealed class BattlePresentationBodyPose
{
    private readonly BattleUnitTokenDecoration _decoration;
    private readonly Vector2 _groundBias;
    private Vector2 _leftFoot, _rightFoot;
    private Texture2D _texture;
    private bool _flipH, _flipV;

    internal Sprite2D Body { get; }
    internal Vector2 Position { get; private set; }
    internal Vector2 Scale { get; private set; } = Vector2.One;
    internal float Rotation { get; private set; }
    internal float Skew { get; private set; }
    internal Vector2 FootLocal { get; private set; }
    internal Color Color { get; }

    internal BattlePresentationBodyPose(Node2D token, Vector2 groundBias)
    {
        Body = token.TokenBody();
        _decoration = token.TokenDecoration();
        _groundBias = groundBias;
        Color = Body?.SelfModulate ?? Colors.White;
        Capture();
    }

    internal void Capture()
    {
        if (!GodotObject.IsInstanceValid(Body)) return;
        _texture = Body.Texture;
        Position = Body.Position; Scale = Body.Scale;
        Rotation = Body.Rotation; Skew = Body.Skew;
        _flipH = Body.FlipH; _flipV = Body.FlipV;
        FootLocal = Body.Transform.AffineInverse() * _groundBias;
        if (!GodotObject.IsInstanceValid(_decoration)) return;
        _leftFoot = _decoration.LeftFootContact; _rightFoot = _decoration.RightFootContact;
    }

    internal void Restore(bool restoreColor = true)
    {
        if (!GodotObject.IsInstanceValid(Body)) return;
        Body.Texture = _texture;
        Body.Position = Position; Body.Scale = Scale;
        Body.Rotation = Rotation; Body.Skew = Skew;
        Body.FlipH = _flipH; Body.FlipV = _flipV;
        if (restoreColor) Body.SelfModulate = Color;
        if (!GodotObject.IsInstanceValid(_decoration)
            || _decoration.LeftFootContact == _leftFoot && _decoration.RightFootContact == _rightFoot) return;
        _decoration.LeftFootContact = _leftFoot; _decoration.RightFootContact = _rightFoot;
        _decoration.QueueRedraw();
    }

    internal void LeanAroundFeet(Vector2 direction, float lean, float squash, float tileWidth, Vector2 bodyCenter)
    {
        if (!GodotObject.IsInstanceValid(Body)) return;
        float height = Math.Max(tileWidth * 0.24f, (_groundBias - bodyCenter).Length());
        Body.Rotation = Rotation + direction.X * lean * tileWidth / height;
        Body.Scale = Scale * new Vector2(1 + squash * 0.15f, 1 - squash);
        Body.Position = Position;
        Body.Position += _groundBias - Body.Transform * FootLocal;
    }
}

// The player owns the hit/death facts and its timing curve; these operations only
// project feedback and never change health, facing, snapshots or the contact clock.
internal static class BattlePresentationHitFeedback
{
    internal static void Flash(BattlePresentationBodyPose pose, Color highlight, float amount)
    {
        if (pose != null && GodotObject.IsInstanceValid(pose.Body))
            pose.Body.SelfModulate = pose.Color.Lerp(highlight, Mathf.Clamp(amount, 0, 1));
    }

    internal static void Fade(Node2D token, Color baseline, float progress, bool hideWhenComplete = false)
    {
        if (!GodotObject.IsInstanceValid(token)) return;
        float fade = Mathf.Clamp(progress, 0, 1);
        token.Modulate = baseline with { A = baseline.A * (1 - fade) };
        if (hideWhenComplete && fade >= 1) token.Visible = false;
    }
}
