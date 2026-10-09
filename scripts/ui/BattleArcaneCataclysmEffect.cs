using System;
using Godot;

internal enum BattleArcaneCataclysmEffectKind { Caster, Cell, FocalCore, Barrier }

// Seekable draw-only arcane volume. Filaments, clouds, fissures and fragments
// are decorative layers around the single committed contact owned by the player.
internal partial class BattleArcaneCataclysmEffect : Node2D
{
    private BattleArcaneCataclysmEffectKind _kind;
    private float _width, _time, _gather, _collapse, _impact, _fade, _collapseDelay;
    private bool _released, _contact;
    private int _seed;
    private Vector2 _castDirection, _tangent, _inwardDirection, _fieldOffset;
    private float _centerStrength;
    private bool _isCenter;
    private Color _tint;
    private ShaderMaterial _arcaneMaterial;

    internal void Configure(BattleArcaneCataclysmEffectKind kind, float width, Color tint,
        int seed, Vector2 castDirection, float collapseDelay = 0,
        ShaderMaterial arcaneMaterial = null, Vector2? inwardDirection = null,
        Vector2? fieldOffset = null, float centerStrength = 0, bool isCenter = false)
    {
        _kind = kind;
        _width = width;
        _tint = tint;
        _seed = seed;
        _collapseDelay = Math.Clamp(collapseDelay, 0, .35f);
        _castDirection = castDirection.LengthSquared() > .0001f
            ? castDirection.Normalized() : Vector2.Right;
        _tangent = new Vector2(-_castDirection.Y, _castDirection.X);
        _inwardDirection = inwardDirection is { } inward && inward.LengthSquared() > .0001f
            ? inward.Normalized() : Vector2.Zero;
        _fieldOffset = fieldOffset ?? Vector2.Zero;
        _centerStrength = Math.Clamp(centerStrength, 0, 1);
        _isCenter = isCenter;
        _arcaneMaterial = arcaneMaterial;
        if (_arcaneMaterial != null)
        {
            _arcaneMaterial.SetShaderParameter("seed", (seed & 0xffff) / 65535f);
            _arcaneMaterial.SetShaderParameter("tile_scale", Math.Max(1, width));
            _arcaneMaterial.SetShaderParameter("tint", new Vector3(tint.R, tint.G, tint.B));
            _arcaneMaterial.SetShaderParameter("light_bias", _castDirection);
            _arcaneMaterial.SetShaderParameter("field_offset", _fieldOffset);
            _arcaneMaterial.SetShaderParameter("center_strength", _centerStrength);
            _arcaneMaterial.SetShaderParameter("focal_core", kind == BattleArcaneCataclysmEffectKind.FocalCore);
        }
    }

    internal void Seek(float time, float gather, bool released, float collapse,
        bool contact, float impact, float fade)
    {
        _time = time;
        _gather = gather;
        _released = released;
        _collapse = collapse;
        _contact = contact;
        _impact = impact;
        _fade = fade;
        if (_arcaneMaterial != null)
        {
            _arcaneMaterial.SetShaderParameter("elapsed", time);
            _arcaneMaterial.SetShaderParameter("formation", gather);
            _arcaneMaterial.SetShaderParameter("collapse_phase", LocalCollapse());
            _arcaneMaterial.SetShaderParameter("impact_phase", contact ? impact : 0);
            _arcaneMaterial.SetShaderParameter("contact_applied", contact);
            _arcaneMaterial.SetShaderParameter("dissipation", fade);
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0) return;
        if (_kind == BattleArcaneCataclysmEffectKind.Caster) DrawCaster();
        else if (_kind == BattleArcaneCataclysmEffectKind.Cell) DrawCell();
        else if (_kind == BattleArcaneCataclysmEffectKind.FocalCore) DrawFocalCore();
        else DrawBarrier();
    }

    private void DrawCaster()
    {
        float alpha = _gather * (1 - _fade);
        if (alpha <= .002f) return;
        float compression = .24f + (1 - _gather) * .68f;
        float radius = _width * (.075f + _gather * .095f);
        Vector2 center = _castDirection * _width * .018f;

        for (int filament = 0; filament < 9; filament++)
        {
            float spin = _time * (filament % 2 == 0 ? 2.45f : -1.85f)
                + filament * MathF.Tau / 9 + Hash(filament + 10) * .58f;
            var points = new Vector2[12];
            for (int point = 0; point < points.Length; point++)
            {
                float t = point / (points.Length - 1f);
                float angle = spin + t * (2.0f + Hash(filament + 20) * 1.2f);
                float r = radius * Mathf.Lerp(1, compression * .24f, t)
                    * (.82f + Hash(filament + point * 13) * .22f);
                points[point] = center + new Vector2(MathF.Cos(angle), MathF.Sin(angle) * .62f) * r;
            }
            DrawFilament(points, alpha * (.36f + Hash(filament + 40) * .42f),
                filament % 3 == 0);
        }

        float corePulse = .76f + MathF.Sin(_time * 13.0f) * .12f;
        Vector2 axis = _castDirection * _width * .030f;
        Vector2 side = _tangent * _width * .022f;
        DrawColoredPolygon(new[] { center - axis, center - side, center + axis, center + side },
            new Color(.28f, .06f, .50f, alpha * .78f));
        DrawLine(center - axis, center + axis,
            new Color(1, .91f, .58f, alpha * corePulse), Math.Max(.8f, _width * .006f), true);
        DrawLine(center - side, center + side,
            new Color(.96f, .82f, 1, alpha * .82f), Math.Max(.65f, _width * .0042f), true);
    }

    private void DrawCell()
    {
        float alpha = 1 - _fade;
        float collapse = LocalCollapse();
        DrawVolumeField(alpha, collapse);
        DrawEnergyFilaments(alpha, collapse);
        // The committed cells clip one continuous field. Contact spectacle is
        // owned by the one focal core so the board never becomes a grid of
        // equally bright miniature explosions.
        if (_contact && Hash(397) > .82f)
            DrawResidualSliver(alpha * .34f);
    }

    private void DrawFocalCore()
    {
        if (!_released) return;
        float collapse = LocalCollapse();
        float alpha = (1 - _fade) * Smooth(Math.Clamp(collapse * 1.7f, 0, 1));
        if (alpha <= .002f) return;

        // One hidden carrier gives the singular aperture its lit, turbulent
        // surface. A shader owns the folding silhouette and inward streams;
        // wide opaque procedural polylines do not become the spell's body.
        DrawColoredPolygon(new[]
        {
            new Vector2(-_width * .67f, -_width * .48f),
            new Vector2(_width * .67f, -_width * .48f),
            new Vector2(_width * .67f, _width * .32f),
            new Vector2(-_width * .67f, _width * .32f),
        }, new Color(1, 1, 1, alpha));
    }

    private float LocalCollapse()
    {
        if (!_released) return 0;
        return Smooth(Math.Clamp((_collapse - _collapseDelay)
            / Math.Max(.08f, 1 - _collapseDelay), 0, 1));
    }

    private void DrawVolumeField(float alpha, float collapse)
    {
        float body = Math.Clamp(_gather * .28f + collapse, 0, 1);
        if (body <= .002f) return;
        // A diamond is only the hidden raster carrier. Shared world-space
        // turbulence, light and density form the visible continuous field.
        float x = _width * .56f;
        float y = _width * .28f;
        DrawColoredPolygon(new[]
        {
            new Vector2(-x, 0), new Vector2(0, -y),
            new Vector2(x, 0), new Vector2(0, y),
        }, new Color(.011f, .007f, .019f,
            alpha * body * (.105f + _centerStrength * .045f)));
        // Height remains a shallow fold here; the single focal node supplies
        // the vertical silhouette for the entire spell.
    }

    private void DrawEnergyFilaments(float alpha, float collapse)
    {
        float life = Math.Clamp(_gather * .38f + collapse, 0, 1);
        int count = Hash(301) > .64f ? 1 : 0;
        for (int i = 0; i < count; i++)
        {
            Vector2 flow = FlowAxis(i + 306);
            Vector2 normal = new(-flow.Y, flow.X);
            float lane = (Hash(i + 310) - .5f) * _width * .36f;
            float length = _width * (_isCenter ? .39f : .28f + Hash(i + 314) * .13f);
            var points = new Vector2[13];
            for (int point = 0; point < points.Length; point++)
            {
                float t = point / (points.Length - 1f);
                float bend = MathF.Sin(t * MathF.PI * (1.2f + Hash(i + 318))
                    + _time * (1.1f + Hash(i + 322) * .6f)
                    + Hash(i + 326) * MathF.Tau);
                Vector2 start = -flow * length * .56f + normal * lane;
                points[point] = start + flow * length * t
                    + normal * bend * _width * (.012f + (1 - t) * .025f)
                    + Vector2.Up * _width * collapse * MathF.Sin(t * MathF.PI) * .035f;
            }
            DrawFilament(points, alpha * life * (.30f + Hash(i + 334) * .40f),
                Hash(i + 338) > .82f);
        }
    }

    private void DrawResidualSliver(float alpha)
    {
        float settle = 1 - Smooth(_impact);
        Vector2 axis = FlowAxis(947);
        Vector2 tangent = new(-axis.Y, axis.X);
        Vector2 center = tangent * (Hash(953) - .5f) * _width * .18f;
        DrawLine(center - axis * _width * .075f, center + axis * _width * .12f,
            new Color(.72f, .43f, 1.0f, alpha * settle),
            Math.Max(.65f, _width * .0022f), true);
    }

    private void DrawFractures(float alpha)
    {
        float flash = MathF.Exp(-_impact * 7.2f);
        float settle = 1 - Smooth(_impact);
        int rayCount = _isCenter ? 8 : 1 + (int)(Hash(401) * 2);
        for (int ray = 0; ray < rayCount; ray++)
        {
            Vector2 axis = _isCenter
                ? new Vector2(MathF.Cos(ray * MathF.Tau / rayCount + Hash(ray + 405) * .62f),
                    MathF.Sin(ray * MathF.Tau / rayCount + Hash(ray + 405) * .62f) * .46f).Normalized()
                : FlowAxis(ray + 409);
            float length = _width * (_isCenter ? .16f + Hash(ray + 413) * .25f
                : .10f + Hash(ray + 417) * .16f) * (1 - _impact * .18f);
            Vector2 start = axis * _width * (Hash(ray + 421) - .5f) * .10f
                + new Vector2(-axis.Y, axis.X) * (Hash(ray + 425) - .5f) * _width * .18f;
            Vector2 middle = start + axis * length * .52f
                + new Vector2(-axis.Y, axis.X) * _width * (Hash(ray + 429) - .5f) * .035f;
            Vector2 end = start + axis * length;
            DrawPolyline(new[] { start, middle, end },
                new Color(1, .83f, .38f, alpha * (.34f * settle + .62f * flash)),
                Math.Max(.7f, _width * (.0018f + flash * .0023f)), true);
            if ((_isCenter && ray % 3 == 0) || (!_isCenter && Hash(ray + 433) > .82f))
                DrawLine(middle, middle + axis.Rotated(.65f) * length * .25f,
                    new Color(.96f, .75f, 1, alpha * (.20f + flash * .34f)),
                    Math.Max(.6f, _width * .0015f), true);
        }
    }

    private void DrawFragments(float alpha)
    {
        float scatter = Smooth(_impact);
        int count = _isCenter ? 10 : 2 + (int)(Hash(501) * 4);
        for (int i = 0; i < count; i++)
        {
            float angle = i * MathF.Tau / count + Hash(i + 505) * .72f;
            Vector2 axis = new(MathF.Cos(angle), MathF.Sin(angle) * .48f);
            float travel = _width * scatter * (.025f + Hash(i + 510) * .105f);
            float lift = _width * MathF.Sin(scatter * MathF.PI) * (.035f + Hash(i + 520) * .075f);
            Vector2 center = Vector2.Up * _width * .082f + axis * travel + Vector2.Up * lift;
            float size = _width * (.004f + Hash(i + 530) * .009f) * (1 - scatter * .23f);
            Vector2 side = new Vector2(-axis.Y, axis.X).Normalized() * size;
            DrawColoredPolygon(new[]
            {
                center - axis * size - side * .55f,
                center + axis * size * 2.4f,
                center + side,
                center - axis * size * .35f + side * .35f,
            }, new Color(i % 4 == 0 ? .76f : .16f, i % 4 == 0 ? .47f : .04f,
                i % 4 == 0 ? .86f : .31f, alpha * (.52f - scatter * .18f)));
        }
    }

    private void DrawCloudPillar(float alpha, float body, float collapse)
    {
        float strength = (_isCenter ? 1 : .34f + _centerStrength * .24f)
            * Math.Clamp(collapse * 1.6f, 0, 1);
        if (strength <= .002f) return;
        float height = _width * (_isCenter ? 1.72f : .72f);
        float halfWidth = _width * (_isCenter ? .29f : .12f);
        int bands = _isCenter ? 5 : 2;
        for (int band = bands - 1; band >= 0; band--)
        {
            float sway = MathF.Sin(_time * (.52f + band * .08f)
                + Hash(band + 700) * MathF.Tau);
            Vector2 baseCenter = _tangent * sway * _width * .018f;
            var plume = new Vector2[12];
            for (int point = 0; point < 6; point++)
            {
                float t = point / 5f;
                float taper = 1 - t * (.60f + Hash(band + 710) * .18f);
                float lateral = MathF.Sin(t * MathF.PI * (1.4f + band * .16f)
                    + _time * .36f + Hash(band + 714) * 5) * halfWidth * .28f;
                Vector2 center = baseCenter + Vector2.Up * height * t + _tangent * lateral;
                float width = halfWidth * taper
                    * (.76f + Hash(band * 17 + point + 718) * .30f);
                plume[point] = center - _tangent * width;
                plume[plume.Length - 1 - point] = center + _tangent * width;
            }
            float depth = 1 - band / Math.Max(1f, bands);
            DrawColoredPolygon(plume, new Color(.075f + depth * .055f,
                .006f, .18f + depth * .15f,
                alpha * body * strength * (.20f + depth * .16f)));
        }
        if (_isCenter)
        {
            var spine = new Vector2[10];
            for (int i = 0; i < spine.Length; i++)
            {
                float t = i / (spine.Length - 1f);
                spine[i] = Vector2.Up * height * t
                    + _tangent * MathF.Sin(t * MathF.PI * 2.4f + _time * .74f)
                        * _width * .022f;
            }
            DrawFilament(spine,
                alpha * strength * (.48f + MathF.Exp(-_impact * 8) * .42f), true);
        }
    }

    private Vector2 FlowAxis(int salt)
    {
        if (_inwardDirection.LengthSquared() > .0001f)
        {
            float bend = (Hash(salt) - .5f) * .62f;
            return (_inwardDirection
                + new Vector2(-_inwardDirection.Y, _inwardDirection.X) * bend).Normalized();
        }
        float angle = Hash(salt) * MathF.Tau;
        return new Vector2(MathF.Cos(angle), MathF.Sin(angle) * .48f).Normalized();
    }

    private void DrawBarrier()
    {
        if (!_contact) return;
        float alpha = (1 - _fade) * (1 - _impact * .55f);
        float rebound = Smooth(_impact);
        for (int i = 0; i < 9; i++)
        {
            float lane = (Hash(i + 600) - .5f) * _width * .42f;
            Vector2 start = _tangent * lane;
            Vector2 direction = (-_castDirection + _tangent * (Hash(i + 610) - .5f) * 1.1f).Normalized();
            var filament = new Vector2[8];
            for (int point = 0; point < filament.Length; point++)
            {
                float t = point / (filament.Length - 1f);
                filament[point] = start + direction * _width * rebound * t * (.16f + Hash(i + 620) * .20f)
                    + _tangent * MathF.Sin(t * MathF.PI * 2 + i) * _width * .018f;
            }
            DrawFilament(filament, alpha * (.42f + Hash(i + 630) * .38f), i < 3);
        }
        DrawFragments(alpha * .82f);
    }

    private void DrawFilament(Vector2[] points, float alpha, bool goldCore)
    {
        if (points.Length < 2 || alpha <= .002f) return;
        DrawPolyline(points, new Color(.20f, .02f, .42f, alpha * .52f),
            Math.Max(5.0f, _width * .041f), true);
        DrawPolyline(points, new Color(_tint.Lightened(.18f), alpha * .82f),
            Math.Max(2.0f, _width * .018f), true);
        if (goldCore)
            DrawPolyline(points, new Color(1, .88f, .48f, alpha * .86f),
                Math.Max(.95f, _width * .0075f), true);
    }

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }

    private float Hash(int n)
    {
        uint value = (uint)(_seed * 47 + n * 8209);
        value ^= value >> 16;
        value *= 0x7feb352d;
        value ^= value >> 15;
        return (value & 0xffff) / 65535f;
    }
}
