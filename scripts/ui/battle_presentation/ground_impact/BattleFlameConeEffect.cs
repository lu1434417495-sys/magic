using System;
using Godot;

internal enum BattleFlameConeEffectKind { Palms, Throat, Cell, Barrier, Cling }

// Draw-only fire. Ground sources stay inside committed cells; flames rise above them.
internal partial class BattleFlameConeEffect : Node2D
{
    private const int AtlasColumns = 4, AtlasRows = 5;
    private Texture2D _atlas;
    private BattleFlameConeEffectKind _kind;
    private float _width, _time, _gather, _thrust, _flow, _fade, _distance;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _direction;
    private Vector2 _leftPalm, _rightPalm, _span;
    private Color _tint;

    internal void Configure(BattleFlameConeEffectKind kind, Texture2D atlas, float width, Color tint,
        int seed, Vector2 direction, float distance)
    {
        _kind = kind;
        _atlas = atlas;
        _width = width;
        _tint = tint;
        _seed = seed;
        _direction = direction.LengthSquared() > .0001f ? direction.Normalized() : Vector2.Right;
        _distance = Math.Clamp(distance, 0, 1);
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
    }

    internal void Seek(float time, float gather, float thrust, bool released,
        float flow, bool contact, float fade)
    {
        _time = time;
        _gather = gather;
        _thrust = thrust;
        _released = released;
        _flow = flow;
        _contact = contact;
        _fade = fade;
        QueueRedraw();
    }

    internal void SetHandOffsets(Vector2 left, Vector2 right)
    {
        _leftPalm = left;
        _rightPalm = right;
    }

    internal void SetSpan(Vector2 span) => _span = span;

    public override void _Draw()
    {
        if (_width <= 0) return;
        switch (_kind)
        {
            case BattleFlameConeEffectKind.Palms: DrawPalms(); break;
            case BattleFlameConeEffectKind.Throat: DrawThroat(); break;
            case BattleFlameConeEffectKind.Cell: DrawCell(); break;
            case BattleFlameConeEffectKind.Barrier: DrawBarrier(); break;
            case BattleFlameConeEffectKind.Cling: DrawCling(); break;
        }
    }

    private void DrawPalms()
    {
        float alpha = _gather * (1 - _fade);
        if (alpha <= .001f) return;
        float radius = _width * (.010f + .004f * _gather);
        for (int hand = 0; hand < 2; hand++)
        {
            Vector2 palm = hand == 0 ? _leftPalm : _rightPalm;
            DrawCircle(palm, radius * 1.8f, new Color(1, .24f, .035f, alpha * .18f));
            DrawCircle(palm, radius, new Color(1, .64f, .13f, alpha * .72f));
            DrawCircle(palm, radius * .48f, new Color(1, 1, .77f, alpha * .9f));
            for (int i = 0; i < 2; i++)
            {
                float phase = _time * 7 + i * 2.1f + hand;
                Vector2 ember = palm + new Vector2(MathF.Sin(phase), -1) * _width * .018f;
                DrawCircle(ember, Math.Max(1, _width * .003f),
                    new Color(1, .49f, .08f, alpha * .55f));
            }
        }
    }

    private void DrawThroat()
    {
        if (!_released || _span.LengthSquared() < 1) return;
        float reach = Math.Clamp(_flow * 2.4f, 0, 1);
        float alpha = Math.Clamp(_flow * 4, 0, 1) * (1 - _fade);
        if (reach <= .001f || alpha <= .001f) return;
        Vector2 end = _span * reach;
        Vector2 axis = end.Normalized();
        Vector2 normal = new(-axis.Y, axis.X);
        float length = end.Length();
        float angle = axis.Angle();
        for (int stream = 0; stream < 3; stream++)
        {
            float phase = _time * (10.8f + stream * .67f) + stream * 2.13f + _seed * .013f;
            float lane = (stream - 1) * _width * .027f + MathF.Sin(phase) * _width * .012f;
            float thickness = _width * (.15f + .035f * Hash(_seed + stream * 47));
            Vector2 centre = end * (.47f + .035f * stream) + normal * lane;
            int frame = FlameFrame(phase, stream);
            DrawFlameFrame(frame, centre,
                new Vector2(length * (1.03f + stream * .035f), thickness),
                angle + (stream - 1) * .025f,
                new Color(1.08f, .91f + stream * .025f, .72f), alpha * (.63f + stream * .08f));
        }
    }

    private void DrawCell()
    {
        if (!_released) return;
        float arrival = Math.Clamp((_flow - _distance * .52f) / .45f, 0, 1);
        if (arrival <= .001f) return;
        float alpha = arrival * (1 - _fade);
        float front = MathF.Exp(-MathF.Max(0, _flow - _distance * .52f) * 3.1f);
        Vector2 source = InsideCell(new Vector2((Hash(_seed + 11) - .5f) * _width * .10f,
            _width * .055f), _width * .025f);
        DrawCircle(source, _width * .13f, new Color(1, .17f, .01f, alpha * .13f));
        DrawCircle(source, _width * .065f, new Color(1, .66f, .10f, alpha * (.18f + front * .16f)));

        for (int lobe = 0; lobe < 3; lobe++)
        {
            float phase = _time * (8.8f + lobe * .71f) + _seed * .017f + lobe * 2.41f;
            float side = (lobe - 1) * _width * .16f
                + MathF.Sin(phase) * _width * (.025f + lobe * .006f);
            float lift = _width * (.17f + .055f * lobe + .025f * MathF.Sin(phase * .67f));
            Vector2 centre = source + new Vector2(side, -lift)
                + _direction * (_width * (.035f + .035f * lobe));
            Vector2 size = lobe == 0
                ? new Vector2(_width * .66f, _width * .39f)
                : new Vector2(_width * (.42f + .07f * lobe), _width * (.61f + .08f * lobe));
            float angle = lobe == 0 ? _direction.Angle() : (lobe - 1) * .11f + MathF.Sin(phase) * .06f;
            DrawFlameFrame(FlameFrame(phase, lobe), centre, size, angle,
                new Color(1.08f, .94f, .79f), alpha * (.66f + .10f * lobe));
        }

        for (int i = 0; i < 9; i++)
        {
            float life = (_time * (1.15f + .04f * i) + Hash(_seed + i * 17)) % 1;
            Vector2 emberSource = InsideCell(new Vector2((Hash(_seed + i * 41) - .5f) * _width * .70f,
                _width * .045f));
            Vector2 ember = emberSource + new Vector2(MathF.Sin(_time * 8 + i) * _width * .035f,
                -life * _width * .52f);
            float emberRadius = Math.Max(.8f, _width * .008f * (1 - life));
            DrawCircle(ember, emberRadius,
                new Color(1, .58f + .25f * (1 - life), .08f, alpha * (1 - life) * .8f));
        }

        if (_contact)
            DrawArc(Vector2.Zero, _width * (.16f + .06f * _fade), 0, MathF.Tau, 22,
                new Color(1, .57f, .12f, alpha * front * .32f), Math.Max(1, _width * .007f), true);
    }

    private int FlameFrame(float phase, int salt)
    {
        int step = Math.Abs((int)MathF.Floor(phase * 1.35f) + salt * 3);
        return 8 + step % 7;
    }

    private Rect2 FlameFrameRect(int frame)
    {
        Vector2 cell = _atlas.GetSize() / new Vector2(AtlasColumns, AtlasRows);
        return new Rect2(new Vector2(frame % AtlasColumns, frame / AtlasColumns) * cell + Vector2.One,
            cell - Vector2.One * 2);
    }

    private void DrawFlameFrame(int frame, Vector2 centre, Vector2 size, float rotation,
        Color tint, float opacity)
    {
        if (_atlas == null || opacity <= .001f) return;
        DrawSetTransformMatrix(new Transform2D(rotation, centre));
        DrawTextureRectRegion(_atlas, new Rect2(-size * .5f, size), FlameFrameRect(frame),
            tint with { A = tint.A * opacity });
        DrawSetTransformMatrix(Transform2D.Identity);
    }

    private Vector2 InsideCell(Vector2 point, float radius = 0)
    {
        // The base diamond touches adjacent allowed cells; only details are inset.
        float limit = Math.Max(.1f, .97f - 6f * radius / _width);
        float metric = MathF.Abs(point.X) / (_width * .5f)
            + MathF.Abs(point.Y) / (_width * .25f);
        return metric > limit ? point * (limit / metric) : point;
    }

    private void DrawBarrier()
    {
        if (!_released) return;
        float alpha = Math.Clamp(_flow * 2.5f, 0, 1) * (1 - _fade);
        if (alpha <= .001f) return;
        DrawArc(Vector2.Zero, _width * .23f, -.9f, 3.5f, 22,
            new Color(1, .57f, .11f, alpha * .72f), Math.Max(1.5f, _width * .017f), true);
        for (int i = 0; i < 5; i++)
        {
            float angle = -1.15f + i * .68f;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle));
            DrawLine(axis * _width * .13f, axis * _width * (.24f + .055f * Hash(_seed + i)),
                new Color(1, .81f, .36f, alpha * .67f), Math.Max(1, _width * .009f), true);
        }
    }

    private void DrawCling()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * Math.Clamp((_time - _distance) * 9, 0, 1);
        if (alpha <= .001f) return;
        for (int i = -1; i <= 1; i++)
        {
            float sway = MathF.Sin(_time * 12 + i * 2.1f + _seed) * _width * .025f;
            Vector2 basePoint = new(i * _width * .115f, 0);
            Vector2 tip = basePoint + new Vector2(sway, -_width * (.18f + .065f * Hash(_seed + i)));
            DrawLine(basePoint, tip, new Color(1, .37f, .055f, alpha * .63f),
                Math.Max(1.5f, _width * .036f), true);
            DrawLine(basePoint, tip * .68f + basePoint * .32f,
                new Color(1, .84f, .3f, alpha * .68f), Math.Max(1, _width * .013f), true);
        }
    }

    private static float Hash(int seed)
    {
        uint x = unchecked((uint)seed) * 747796405u + 2891336453u;
        x = ((x >> 16) ^ x) * 2246822519u;
        return (x & 0xffffu) / 65535f;
    }
}
