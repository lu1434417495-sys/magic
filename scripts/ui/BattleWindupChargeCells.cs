using System;
using Godot;

internal enum BattleWindupChargeHeat
{
    Low,
    Medium,
    High,
}

// Display-only transition state carried across token rebuilds of the same pending cast.
internal readonly record struct BattleWindupCellsMemory(
    ulong CastSequence,
    int FilledCellCount,
    int FillFrom,
    ulong FillStartMsec,
    BattleWindupChargeHeat Heat,
    float HeatFrom,
    ulong HeatStartMsec);

/// <summary>Whole five-TU cells, projected from committed preparation work.</summary>
public partial class BattleWindupChargeCells : Control
{
    private const int ProgressPerCell = 500;
    private const float CellWidth = 48;
    private const float CellHeight = 5;
    private const float FillSeconds = 0.16f;
    private const float FillStaggerSeconds = 0.05f;
    private const float FlashSeconds = 0.32f;
    private const float HeatSeconds = 0.42f;
    private static readonly Color LowFill = new(0.98f, 0.69f, 0.25f);
    private static readonly Color MediumFill = new(0.97f, 0.42f, 0.12f);
    private static readonly Color HighFill = new(0.78f, 0.17f, 0.09f);
    private static readonly Color HotEdge = new(1f, 0.90f, 0.66f);
    private static readonly Color Backing = new(0.07f, 0.06f, 0.05f, 0.8f);
    private static readonly Color Outline = new(0.04f, 0.03f, 0.02f, 0.7f);
    private ulong _castSequence, _fillStart, _heatStart;
    private int _fillFrom;
    private float _heatFrom;
    private bool _paused, _instantFill;

    internal int CellCount { get; private set; }
    internal int FilledCellCount { get; private set; }
    internal BattleWindupChargeHeat Heat { get; private set; }
    internal bool IsPulsing => Heat == BattleWindupChargeHeat.High && !_paused;
    internal float Pulse { get; private set; }
    /// <summary>Eased 0..1 heat for the body pose; reaches the logical stage within a short blend.</summary>
    internal float HeatLevel => Blend(_heatFrom, Target(Heat), _heatStart, Time.GetTicksMsec());

    internal BattleWindupCellsMemory Memory =>
        new(_castSequence, FilledCellCount, _fillFrom, _fillStart, Heat, _heatFrom, _heatStart);

    internal void Configure(BattleWindupVisualSnapshot snapshot, BattleWindupCellsMemory memory = default,
        bool instantFill = false)
    {
        long total = Math.Max(snapshot.TotalProgress, 0);
        long completed = Math.Clamp(total - snapshot.RemainingProgress, 0, total);
        CellCount = (int)((total + ProgressPerCell - 1) / ProgressPerCell);
        FilledCellCount = completed == total ? CellCount : (int)(completed / ProgressPerCell);
        // Absolute completed work, not selected tier, fill percentage or wall time.
        Heat = completed >= 3000 ? BattleWindupChargeHeat.High
            : completed >= 1500 ? BattleWindupChargeHeat.Medium : BattleWindupChargeHeat.Low;
        _paused = snapshot.IsPaused;
        _castSequence = snapshot.CastSequence;
        ulong now = Time.GetTicksMsec();
        bool sameCast = memory.CastSequence != 0 && memory.CastSequence == snapshot.CastSequence;
        if (sameCast && FilledCellCount > memory.FilledCellCount)
        {
            _fillFrom = memory.FilledCellCount; _fillStart = now; _instantFill = instantFill;
        }
        else if (sameCast)
        {
            _fillFrom = Math.Min(memory.FillFrom, FilledCellCount); _fillStart = memory.FillStartMsec;
            _instantFill = false;
        }
        else
        {
            _fillFrom = FilledCellCount; _fillStart = 0; _instantFill = false;
        }
        if (sameCast && Heat != memory.Heat)
        {
            _heatFrom = Blend(memory.HeatFrom, Target(memory.Heat), memory.HeatStartMsec, now); _heatStart = now;
        }
        else if (sameCast)
        {
            _heatFrom = memory.HeatFrom; _heatStart = memory.HeatStartMsec;
        }
        else
        {
            _heatFrom = Target(Heat); _heatStart = 0;
        }
        Pulse = 0;
        Size = new(CellCount > 0 ? CellWidth : 0, CellCount * CellHeight);
        MouseFilter = MouseFilterEnum.Ignore;
        QueueRedraw();
    }

    internal void Advance()
    {
        ulong now = Time.GetTicksMsec();
        bool transition = Seconds(_fillStart, now) < FlashSeconds + FillStaggerSeconds * CellCount
            || Seconds(_heatStart, now) < HeatSeconds * 2;
        if (!IsPulsing && !transition) return;
        if (IsPulsing) Pulse = 0.5f + 0.5f * Mathf.Sin((float)(now % 1200) / 1200f * Mathf.Tau);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (CellCount == 0) return;
        ulong now = Time.GetTicksMsec();
        float w = Size.X, h = Size.Y;
        float heat = HeatLevel;
        float heatShift = Mathf.Clamp(heat * 2 - 1, 0, 1);
        // Soft layered glow from orange-red upward; the pulse only breathes the deep-red stage.
        float glow = Mathf.Clamp(heat * 2, 0, 1) * 0.05f + heatShift * (0.08f + Pulse * 0.12f);
        if (FilledCellCount > 0 && glow > 0)
        {
            Color glowColor = FillAt(heat);
            for (int layer = 3; layer >= 1; layer--)
                DrawRect(new Rect2(Vector2.Zero, Size).Grow(layer * 1.5f), glowColor with { A = glow * (4 - layer) / 6f });
        }
        // Outline with clipped corners, so the column reads as a slim gauge rather than a boxed widget.
        DrawRect(new Rect2(0, -1, w, 1), Outline);
        DrawRect(new Rect2(0, h, w, 1), Outline);
        DrawRect(new Rect2(-1, 0, 1, h), Outline);
        DrawRect(new Rect2(w, 0, 1, h), Outline);
        DrawRect(new Rect2(Vector2.Zero, Size), Backing);
        Color rim = _paused ? new Color(0.62f, 0.64f, 0.65f, 0.55f)
            : new Color(0.78f, 0.60f, 0.36f, 0.55f).Lerp(FillAt(heat).Lightened(0.3f) with { A = 0.75f }, heat);
        DrawRect(new Rect2(0, 0, w, 1), rim);
        DrawRect(new Rect2(0, h - 1, w, 1), rim);
        DrawRect(new Rect2(0, 1, 1, h - 2), rim);
        DrawRect(new Rect2(w - 1, 1, 1, h - 2), rim);
        for (int cell = 0; cell < CellCount; cell++)
        {
            // Cell 0 is the bottom; adjacent cells share their boundary row with no gap.
            float top = Mathf.Max(h - (cell + 1) * CellHeight, 1);
            float bottom = Mathf.Min(h - cell * CellHeight, h - 1);
            bool filled = cell < FilledCellCount;
            if (!filled)
            {
                if (cell < CellCount - 1) DrawRect(new Rect2(1, top, w - 2, 1), new Color(0.78f, 0.60f, 0.36f, 0.12f));
                continue;
            }
            float start = _instantFill ? 0 : (cell - _fillFrom) * FillStaggerSeconds;
            float age = cell >= _fillFrom ? Seconds(_fillStart, now) - start : float.MaxValue;
            float slide = _instantFill ? 1 : Mathf.Clamp(age / FillSeconds, 0, 1);
            if (slide <= 0) continue;
            float surface = bottom - (bottom - top) * Smooth(slide);
            Color color = CellColor(cell, now);
            if (IsPulsing) color = color.Lerp(new Color(1f, 0.36f, 0.18f), Pulse * 0.18f);
            float flash = 1 - Mathf.Clamp(age / FlashSeconds, 0, 1);
            color = color.Lerp(HotEdge, flash * flash * 0.75f);
            DrawRect(new Rect2(1, surface, w - 2, bottom - surface), color);
            // Rounded-tube shading: lit left edge, shaded right edge.
            DrawRect(new Rect2(1, surface, 2, bottom - surface), HotEdge with { A = 0.22f });
            DrawRect(new Rect2(w - 3, surface, 2, bottom - surface), new Color(0, 0, 0, 0.16f));
            bool isSurface = cell == FilledCellCount - 1 || slide < 1;
            if (isSurface)
            {
                float edge = 0.45f + heatShift * (0.2f + Pulse * 0.3f);
                DrawRect(new Rect2(1, surface, w - 2, 1), HotEdge with { A = Mathf.Min(1, edge + flash * 0.4f) });
            }
            else if (cell < CellCount - 1)
            {
                DrawRect(new Rect2(1, top, w - 2, 1), color.Darkened(0.2f));
            }
        }
    }

    private Color CellColor(int cell, ulong now)
    {
        float target = Target(Heat);
        if (_heatStart == 0 || Mathf.IsEqualApprox(_heatFrom, target)) return FillAt(target);
        // The new heat colour climbs from the bottom cell to the surface.
        const float spread = 0.8f;
        float progress = Seconds(_heatStart, now) / HeatSeconds;
        float order = FilledCellCount > 1 ? (float)cell / (FilledCellCount - 1) : 0;
        float local = Smooth(Mathf.Clamp(progress * (1 + spread) - spread * order, 0, 1));
        return FillAt(Mathf.Lerp(_heatFrom, target, local));
    }

    private static Color FillAt(float heat) => heat <= 0.5f
        ? LowFill.Lerp(MediumFill, heat * 2)
        : MediumFill.Lerp(HighFill, (heat - 0.5f) * 2);

    private static float Target(BattleWindupChargeHeat heat) => (int)heat * 0.5f;

    private static float Blend(float from, float target, ulong startMsec, ulong now) => startMsec == 0
        ? target
        : Mathf.Lerp(from, target, Smooth(Mathf.Clamp(Seconds(startMsec, now) / HeatSeconds, 0, 1)));

    private static float Seconds(ulong startMsec, ulong now) =>
        startMsec == 0 || now < startMsec ? float.MaxValue : (now - startMsec) / 1000f;

    private static float Smooth(float t) => t * t * (3 - 2 * t);
}
