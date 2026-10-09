using Godot;

/// <summary>Detached pending-cast decoration. Its breathing never advances preparation progress.</summary>
public partial class BattleWindupIndicator : Node2D
{
    // Peak vertical breath relative to the held squeeze: readable, but well below a hit reaction.
    internal const float BreathAmplitude = 0.004f;
    private const float BreathPeriodMsec = 1700f;
    private const float DustPeriodMsec = 1900f;
    private BattleWindupVisualSnapshot _snapshot;
    private Sprite2D _body;
    private Vector2 _bodyPosition, _bodyScale, _ground;
    private Color _bodyColor;
    private float _bodyRotation, _size, _leanSign, _phase;
    private ulong _frozenMsec;
    private Label _label;
    private Control _health;
    private BattleWindupChargeCells _cells;
    private bool _restored;
    private bool _suspended;

    internal BattleWindupCellsMemory Memory => _cells?.Memory ?? default;
    internal BattleWindupHoldPose HoldPose => BattleHeavyBlowVisualProfile.HoldPose(_cells?.HeatLevel ?? 0);

    internal void Configure(Node2D token, BattleWindupVisualSnapshot snapshot, BattleFacing facing,
        float tileWidth, Vector2 ground, int labelDepth, BattleWindupCellsMemory memory)
    {
        _snapshot = snapshot; _size = tileWidth; _ground = ground;
        _leanSign = BattleHeavyBlowVisualProfile.LeanBackSign(facing);
        // Per-cast phase keeps several charging units from breathing and trembling in lockstep.
        _phase = (float)(snapshot.CastSequence % 97) * 0.61f;
        _frozenMsec = Time.GetTicksMsec();
        _body = token.TokenBody();
        CapturePose();
        _health = token.TokenHealthBar();
        string temporal = snapshot.IsPaused ? "蓄力暂停" : snapshot.IsSlowed ? "蓄力减缓" : "";
        _label = new Label
        {
            Name = "WindupLabel", Text = temporal, Visible = temporal.Length > 0,
            Size = new(200, 20),
            HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = labelDepth, ZAsRelative = false,
        };
        _label.AddThemeFontSizeOverride("font_size", 12);
        _label.AddThemeColorOverride("font_color", new Color(1, 0.83f, 0.58f));
        _label.AddThemeColorOverride("font_outline_color", new Color(0.1f, 0.07f, 0.04f));
        _label.AddThemeConstantOverride("outline_size", 4);
        _label.Resized += UpdateLabelLayout;
        AddChild(_label);
        _cells = new BattleWindupChargeCells
        {
            Name = "WindupCells",
            ZIndex = labelDepth, ZAsRelative = false,
        };
        AddChild(_cells);
        _cells.Configure(snapshot, memory);
        UpdateLabelLayout();
        Advance();
    }

    private void UpdateLabelLayout()
    {
        if (_label == null) return;
        float healthTop = _health?.Position.Y ?? -_size * 0.8f;
        if (_cells != null) _cells.Position = new(-_cells.Size.X * 0.5f, healthTop - _cells.Size.Y - 6);
        // Only temporal status needs text; normal preparation is entirely cells.
        float height = Mathf.Max(_label.Size.Y, _label.GetCombinedMinimumSize().Y);
        _label.Position = new(-100, (_cells?.Position.Y ?? healthTop) - height - 4);
    }

    internal void Complete(ulong castSequence)
    {
        if (_snapshot.CastSequence != castSequence) return;
        Suspend();
        _snapshot = _snapshot with { RemainingProgress = 0, IsPaused = false, IsSlowed = false };
        _cells.Configure(_snapshot, _cells.Memory, instantFill: true);
        _label.Visible = false;
        QueueRedraw();
    }

    private void CapturePose()
    {
        if (_body == null) return;
        _bodyPosition = _body.Position; _bodyScale = _body.Scale;
        _bodyRotation = _body.Rotation; _bodyColor = _body.SelfModulate;
        _restored = false;
    }

    internal void Rebase(BattleFacing facing)
    {
        _leanSign = BattleHeavyBlowVisualProfile.LeanBackSign(facing);
        CapturePose();
        UpdateLabelLayout();
        Advance();
    }

    internal void Suspend()
    {
        RestorePose();
        _suspended = true;
        QueueRedraw();
    }

    internal void Resume()
    {
        if (!_suspended) return;
        CapturePose();
        _suspended = false;
        Advance();
    }

    internal void RestorePose()
    {
        if (_restored) return;
        _restored = true;
        if (_body == null || !GodotObject.IsInstanceValid(_body)) return;
        _body.Position = _bodyPosition; _body.Scale = _bodyScale;
        _body.Rotation = _bodyRotation; _body.SelfModulate = _bodyColor;
    }

    internal void Advance()
    {
        if (_snapshot == null) return;
        _cells?.Advance();
        if (!_suspended && _body != null && GodotObject.IsInstanceValid(_body))
        {
            float heat = _cells?.HeatLevel ?? 0;
            BattleWindupHoldPose pose = BattleHeavyBlowVisualProfile.HoldPose(heat);
            ulong now = Time.GetTicksMsec();
            bool live = !_snapshot.IsPaused;
            // Breath changes height only; width stays on the held base so repeated refreshes never drift.
            float breath = live ? Mathf.Sin((now % (ulong)BreathPeriodMsec) / BreathPeriodMsec * Mathf.Tau + _phase) : 0;
            Vector2 scale = BattleHeavyBlowVisualProfile.SqueezeScale(pose.Squeeze)
                with { Y = pose.Squeeze + breath * BreathAmplitude };
            BattleHeavyBlowVisualProfile.PoseBody(_body, _ground, _bodyPosition, _bodyScale, _bodyRotation,
                scale, pose.Lean * _leanSign, live ? Tremor(heat, now) : Vector2.Zero);
            // Strain warms the figure slightly; no aura ring or full-body glow.
            float warm = heat * 0.12f + (_cells?.Pulse ?? 0) * 0.04f;
            _body.SelfModulate = _bodyColor * new Color(1, 1 - warm * 0.55f, 1 - warm, 1);
            _restored = false;
        }
        QueueRedraw();
    }

    // Medium heat barely shivers; deep red shakes about a pixel, never enough to leave the cell.
    private Vector2 Tremor(float heat, ulong now)
    {
        float amplitude = heat <= 0.5f ? heat * 2 * 0.0012f : Mathf.Lerp(0.0012f, 0.0035f, (heat - 0.5f) * 2);
        if (amplitude <= 0) return Vector2.Zero;
        float s = (now % 60000) / 1000f + _phase;
        return new Vector2(Mathf.Sin(s * 31f) * 0.65f + Mathf.Sin(s * 53f + 1.3f) * 0.35f,
            Mathf.Sin(s * 43f + 0.7f) * 0.3f) * _size * amplitude;
    }

    public override void _Draw()
    {
        if (_snapshot == null || _suspended) return;
        float heat = _cells?.HeatLevel ?? 0;
        // A few motes lifted from the planted feet; stasis holds them in the air.
        ulong now = _snapshot.IsPaused ? _frozenMsec : Time.GetTicksMsec();
        int count = 2 + Mathf.RoundToInt(heat * 4);
        Color dust = BattleHeavyBlowVisualProfile.Dust.Lerp(BattleHeavyBlowVisualProfile.Ember, heat * 0.3f);
        for (int i = 0; i < count; i++)
        {
            float seed = Mathf.PosMod(Mathf.Sin(i * 12.9898f + _phase) * 43758.547f, 1f);
            float t = Mathf.PosMod((now % (ulong)DustPeriodMsec) / DustPeriodMsec + (float)i / count + seed * 0.3f, 1f);
            float side = (seed * 2 - 1) * _size * 0.16f;
            Vector2 at = _ground + new Vector2(side + (t - 0.5f) * _size * 0.02f * Mathf.Sign(side),
                _size * (0.012f - seed * 0.02f) - t * _size * (0.05f + heat * 0.03f));
            float alpha = Mathf.Sin(t * Mathf.Pi) * (0.36f + heat * 0.24f);
            DrawCircle(at, _size * (0.006f + seed * 0.003f), dust with { A = alpha });
        }
    }

    public override void _ExitTree() => RestorePose();
}
