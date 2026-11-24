using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Replays resolved path phases. Neither interpolation nor blade geometry can cause an attack.
internal sealed class BattlePathSweepPresentationPlayer : IBattleActionPresentationPlayer
{
    private sealed class Visual
    {
        internal Node2D Token;
        internal Sprite2D Body;
        internal BattlePresentationBodyPose Pose;
        internal Color Color;
        internal BattleActionUnitSnapshot Snapshot;
        internal double Damaged = -1, Died = -1;
    }
    private sealed record Caption(BattleDamageCaption Node, double At);
    private sealed record Flash(BattleRepeatAttackEffect Node, double At);
    private sealed record Sound(AudioStreamPlayer Node, double End, float Volume);
    private enum EventKind { Boundary, Passage, Move, Contact }
    private readonly record struct StepEvent(int Index, EventKind Kind, int PassageIndex = -1);
    private readonly IBattlePresentationStage _stage;
    private readonly BattlePathSweepPresentation _fact;
    private readonly Dictionary<StringName, Visual> _visuals = new();
    private readonly BattlePresentationResources _resources;
    private readonly BattlePresentationEventCursor<StepEvent> _events;
    private readonly List<Caption> _captions = new();
    private readonly List<Flash> _flashes = new();
    private readonly List<Sound> _sounds = new();
    private readonly BattleWhirlwindEffect[] _trail = new BattleWhirlwindEffect[32];
    private readonly BattleUnitWhirlFrames _frames;
    private readonly BattleUnitAttackFrames _prepareFrames, _returnFrames;
    private readonly int _phaseOffset;
    private readonly float _bladeHeight;
    private readonly double[] _start, _move, _contact;
    private readonly double _recover, _end;
    private double _elapsed;
    private int _step, _serial;
    private bool _recovered, _disposed;

    public bool IsPlaying { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    public bool ImpactApplied { get; private set; }
    public double DurationSeconds => _end;
    internal int AppliedStepCount { get; private set; }

    internal BattlePathSweepPresentationPlayer(IBattlePresentationStage stage, BattlePathSweepPresentation fact)
    {
        _stage = stage; _fact = fact;
        _resources = new(stage);
        if (fact?.SourceBefore == null) return;
        foreach (var unit in fact.UnitsBefore) Apply(unit, 0);
        if (!_visuals.ContainsKey(fact.SourceBefore.UnitId)) return;
        _phaseOffset = (int)BattleFacingRules.FaceVector(fact.Direction, fact.SourceBefore.Facing) * 2;
        _bladeHeight = stage.PresentationBodyCenter(_visuals[fact.SourceBefore.UnitId].Token).Y
            - stage.PresentationGroundBias.Y - stage.PresentationTileWidth * .08f;
        _frames = stage.ResolvePresentationWhirlFrames(fact.SourceBefore);
        if (_frames != null)
        {
            _prepareFrames = stage.ResolvePresentationAttackFrames(fact.SourceBefore,
                BattleFacingRules.FaceVector(fact.Direction, fact.SourceBefore.Facing));
            var finalSource = fact.UnitsAfter.First(u => u.UnitId == fact.SourceBefore.UnitId);
            _returnFrames = stage.ResolvePresentationAttackFrames(finalSource, finalSource.Facing);
        }
        _start = new double[fact.Steps.Count]; _move = new double[_start.Length]; _contact = new double[_start.Length];
        var events = new List<BattlePresentationTimedEvent<StepEvent>>();
        double cursor = BattlePathSweepVisualProfile.Anticipation;
        for (int i = 0; i < _start.Length; i++)
        {
            var step = fact.Steps[i]; _start[i] = cursor;
            _move[i] = cursor + step.BarrierPassages.Count * .13
                + (step.BarrierPassages.LastOrDefault()?.PassageStopped == true ? .42 : 0)
                + (PositionsChanged(step.Before, step.BeforeMove) ? BattlePathSweepVisualProfile.Boundary : 0);
            _contact[i] = _move[i] + (step.Moved ? BattlePathSweepVisualProfile.Step : 0);
            events.Add(new(_start[i], new(i, EventKind.Boundary)));
            for (int contact = 0; contact < step.BarrierPassages.Count; contact++)
                events.Add(new(_start[i] + contact * .13, new(i, EventKind.Passage, contact)));
            events.Add(new(_move[i], new(i, EventKind.Move)));
            events.Add(new(_contact[i], new(i, EventKind.Contact)));
            cursor = _contact[i];
        }
        _events = new(events, ApplyStepEvent);
        _recover = cursor;
        _end = fact.Steps.Any(s => s.Moved) ? cursor + BattlePathSweepVisualProfile.Recovery + BattlePathSweepVisualProfile.CaptionTail
            : Math.Max(.22, cursor + .08);
        for (int i = 0; i < _trail.Length; i++) _trail[i] = Add(new BattleWhirlwindEffect { Name = $"WhirlTrail{i}" });
        IsPlaying = true; Stage = BattleActionPresentationStage.Anticipation;
        PlaySound("prepare", 0, .14, -18);
        UpdateVisuals();
    }

    public void Advance(double delta)
    {
        if (!IsPlaying || !double.IsFinite(delta)) return;
        _elapsed = Math.Min(_end, _elapsed + Math.Max(0, delta));
        _events.AdvanceTo(_elapsed);
        if (!_recovered && _elapsed + 1e-7 >= _recover)
        {
            _recovered = true;
            ApplyGroup(_fact.Steps.LastOrDefault()?.After ?? _fact.UnitsBefore, _fact.UnitsAfter, _recover, "反应");
            foreach (var status in _fact.AppliedStatuses)
                if (_visuals.TryGetValue(status.UnitId, out var unit))
                    AddCaption("状态生效", unit, _recover, 0, BattleStatusSemanticTable.GetDisplayLabel(status.StatusId));
            PlaySound(string.IsNullOrEmpty(_fact.StopReason) ? "recover" : "blocked", _recover, .18, -19);
        }
        UpdateVisuals();
        if (_elapsed + 1e-7 >= _end) Dispose();
    }

    private void ApplyStepEvent(BattlePresentationTimedEvent<StepEvent> entry)
    {
        int index = entry.Value.Index;
        var step = _fact.Steps[index];
        switch (entry.Value.Kind)
        {
            case EventKind.Boundary:
                ApplyGroup(index == 0 ? _fact.UnitsBefore : _fact.Steps[index - 1].After, step.Before, entry.At, "接触");
                if (index == 0 && step.Moved) PlaySound("sweep", entry.At, _recover - entry.At, -16);
                break;
            case EventKind.Passage:
                var passage = step.BarrierPassages[entry.Value.PassageIndex];
                _stage.PresentBarrierContact(passage);
                if (passage.UnitAfter != null) Apply(passage.UnitAfter, entry.At);
                break;
            case EventKind.Move:
                var afterPassages = step.Before.Select(unit => step.BarrierPassages
                    .LastOrDefault(contact => contact.UnitAfter?.UnitId == unit.UnitId)?.UnitAfter ?? unit).ToArray();
                ApplyGroup(afterPassages, step.BeforeMove, entry.At, "推挤");
                break;
            case EventKind.Contact:
                Contact(step, entry.At);
                _step = index + 1;
                break;
        }
    }

    private static bool PositionsChanged(IReadOnlyList<BattleActionUnitSnapshot> before,
        IReadOnlyList<BattleActionUnitSnapshot> after) => after.Any(a => before.Any(b => b.UnitId == a.UnitId && b.Anchor != a.Anchor));

    private static void CapturePose(Visual v) => v.Pose.Capture();
    private static void Restore(Visual v) => v.Pose.Restore();
    private Visual Apply(BattleActionUnitSnapshot unit, double at)
    {
        if (unit == null) return null;
        if (!_visuals.TryGetValue(unit.UnitId, out var v))
        {
            var token = _stage.PreparePresentationToken(unit); if (token == null) return null;
            var pose = new BattlePresentationBodyPose(token, _stage.PresentationGroundBias);
            v = new Visual { Token = token, Body = pose.Body, Pose = pose, Color = token.Modulate, Snapshot = unit };
            _visuals.Add(unit.UnitId, v);
        }
        Restore(v);
        _stage.SetPresentationPose(v.Token, unit); _stage.SetPresentationHealth(v.Token, unit); CapturePose(v);
        if (v.Snapshot.IsAlive && !unit.IsAlive) v.Died = at;
        if (unit.IsAlive) { v.Died = -1; v.Token.Modulate = v.Color; }
        v.Token.Visible = unit.IsAlive || v.Died >= 0;
        v.Snapshot = unit; return v;
    }
    private void ApplyGroup(IReadOnlyList<BattleActionUnitSnapshot> before,
        IReadOnlyList<BattleActionUnitSnapshot> after, double at, string detail, HashSet<StringName> direct = null)
    {
        foreach (var unit in after)
        {
            var old = before.FirstOrDefault(u => u.UnitId == unit.UnitId);
            var visual = Apply(unit, at);
            if (old == null || visual == null || direct?.Contains(unit.UnitId) == true) continue;
            int damage = old.Hp - unit.Hp;
            if (damage != 0) { AddCaption(damage > 0 ? $"−{damage}" : $"+{-damage}", visual, at, 0, detail); if (damage > 0) visual.Damaged = at; }
        }
    }
    private void Contact(BattlePathSweepStep step, double at)
    {
        if (step.Moved) { Apply(step.SourceAtEntry, at); AppliedStepCount++; }
        ApplyGroup(step.BeforeMove, step.BeforeSweep, at, "接触");
        var direct = new HashSet<StringName>(step.Contacts.Select(c => c.TargetBefore.UnitId));
        ApplyGroup(step.BeforeSweep, step.AfterSweep, at, "反应", direct);
        bool sounded = false, shieldSound = false;
        foreach (var hit in step.Contacts)
        {
            ImpactApplied = true;
            if (!_visuals.TryGetValue(hit.TargetBefore.UnitId, out var target)) continue;
            string text = !hit.Hit ? "未命中" : hit.HpDamage > 0 ? $"−{hit.HpDamage}" : hit.ShieldAbsorbed > 0 ? $"护盾 −{hit.ShieldAbsorbed}" : hit.Immune ? "免疫" : "0";
            string details = hit.Critical ? "暴击" : "";
            if (hit.HpDamage > 0 && hit.ShieldAbsorbed > 0) details += $" 护盾 −{hit.ShieldAbsorbed}";
            AddCaption(text, target, at, step.Index, details, hit.DamagePresentation);
            if (!hit.Hit) continue;
            if (hit.HpDamage > 0) target.Damaged = at;
            if (hit.HpDamage <= 0 && hit.ShieldAbsorbed <= 0) continue;
            Vector2 center = _stage.PresentationPosition(hit.TargetBefore) + _stage.PresentationBodyCenter(target.Token);
            var flash = Add(new BattleRepeatAttackEffect { Name = $"WhirlImpact{_serial++}", Position = center, ZIndex = target.Token.ZIndex + 1 });
            flash.Configure(hit.HpDamage > 0 ? BattleRepeatAttackEffectKind.Impact : BattleRepeatAttackEffectKind.Shield,
                _stage.PresentationTileWidth, Vector2.Right, critical: hit.Critical); _flashes.Add(new(flash, at));
            if (hit.HpDamage > 0 && !sounded) { PlaySound("impact", at, .15, hit.Critical ? -10 : -15); sounded = true; }
            if (hit.ShieldAbsorbed > 0 && !shieldSound) { PlaySound("shield", at, .17, -19); shieldSound = true; }
        }
        ApplyGroup(step.AfterSweep, step.After, at, "接触");
    }
    private void AddCaption(string text, Visual target, double at, int index, string details,
        BattleDamagePresentation damage = null)
    {
        if (_elapsed - at >= BattlePathSweepVisualProfile.Caption) return;
        Vector2 point = _stage.PresentationCaptionAnchor(target.Token);
        point.X += (index % 2 == 0 ? -1 : 1) * _stage.PresentationTileWidth * .11f;
        var node = Add(BattleDamageCaption.Create($"WhirlCaption{_serial++}", text, point, details, damage));
        _captions.Add(new(node, at));
    }
    private void UpdateVisuals()
    {
        foreach (var v in _visuals.Values)
        {
            Restore(v);
            if (v.Died >= 0)
            {
                float fade = (float)Math.Clamp((_elapsed - v.Died) / .14, 0, 1);
                BattlePresentationHitFeedback.Fade(v.Token, v.Color, fade, hideWhenComplete: true);
                v.Token.Visible = fade < 1;
            }
            double age = _elapsed - v.Damaged;
            if (v.Body != null && v.Damaged >= 0 && age < .12)
            {
                float amount = (float)Math.Sin(Math.PI * Math.Clamp(age / .12, 0, 1));
                v.Body.Position += Vector2.Right * _stage.PresentationTileWidth * .018f * amount;
                BattlePresentationHitFeedback.Flash(v.Pose, new Color(1.35f, 1.4f, 1.45f), amount * .45f);
            }
        }
        var source = _visuals[_fact.SourceBefore.UnitId];
        int active = _step < _fact.Steps.Count ? _step : Math.Max(0, _fact.Steps.Count - 1);
        BattlePathSweepStep segment = _fact.Steps.Count > 0 ? _fact.Steps[active] : null;
        Vector2 coord = source.Snapshot.Anchor;
        if (segment != null && !_recovered && _elapsed >= _start[active])
        {
            if (_elapsed < _move[active])
            {
                float u = (float)Math.Clamp((_elapsed - _start[active]) / (_move[active] - _start[active]), 0, 1);
                foreach (var next in segment.BeforeMove)
                {
                    var old = segment.Before.FirstOrDefault(b => b.UnitId == next.UnitId);
                    if (old != null && old.Anchor != next.Anchor && _visuals.TryGetValue(next.UnitId, out var v))
                        v.Token.Position = _stage.PresentationPosition(old).Lerp(_stage.PresentationPosition(next), u);
                }
            }
            else if (segment.Moved)
            {
                float u = (float)Math.Clamp((_elapsed - _move[active]) / BattlePathSweepVisualProfile.Step, 0, 1);
                source.Token.Position = _stage.PresentationPosition(segment.SourceBefore).Lerp(_stage.PresentationPosition(segment.SourceAtEntry), u);
                coord = ((Vector2)segment.SourceBefore.Anchor).Lerp(segment.SourceAtEntry.Anchor, u);
                source.Token.ZIndex = _stage.PresentationDepth(coord);
            }
        }
        Stage = _elapsed < BattlePathSweepVisualProfile.Anticipation ? BattleActionPresentationStage.Anticipation : _recovered ? BattleActionPresentationStage.Recovery : BattleActionPresentationStage.Strike;
        double spinTime = Math.Max(0, Math.Min(_elapsed, _recover) - BattlePathSweepVisualProfile.Anticipation);
        double recoveryAge = Math.Clamp(_elapsed - _recover, 0, BattlePathSweepVisualProfile.Recovery);
        // The blade decelerates through recovery; body poses reconnect to the real final facing.
        double trailTime = spinTime + recoveryAge - recoveryAge * recoveryAge / (2 * BattlePathSweepVisualProfile.Recovery);
        bool spinning = _elapsed >= BattlePathSweepVisualProfile.Anticipation && _elapsed < _recover && source.Snapshot.IsAlive && _fact.Steps.Any(s => s.Moved);
        float alpha = (float)(Math.Clamp((_elapsed - .10) / .06, 0, 1) * (1 - Math.Clamp((_elapsed - _recover) / BattlePathSweepVisualProfile.Recovery, 0, 1)));
        if (spinning)
        {
            int phase = _phaseOffset + (int)(spinTime / BattlePathSweepVisualProfile.Rotation * 8);
            _stage.SetPresentationWhirlFrame(source.Token, _frames, phase, source.Pose.Scale);
        }
        else if (source.Snapshot.IsAlive && _elapsed < BattlePathSweepVisualProfile.Anticipation)
            _stage.SetPresentationAttackFrame(source.Token, _prepareFrames,
                _elapsed < .06 ? BattleUnitAttackPose.Raise : BattleUnitAttackPose.Backswing, source.Pose.Scale);
        else if (source.Snapshot.IsAlive && _recovered && recoveryAge < BattlePathSweepVisualProfile.Recovery)
            _stage.SetPresentationAttackFrame(source.Token, _returnFrames,
                recoveryAge < .06 ? BattleUnitAttackPose.Retract : recoveryAge < .12 ? BattleUnitAttackPose.Recover : BattleUnitAttackPose.ReturnGuard, source.Pose.Scale);
        bool trailVisible = source.Snapshot.IsAlive && _fact.Steps.Any(s => s.Moved);
        float bladeAngle = Mathf.Pi - _phaseOffset * Mathf.Pi / 4
            - (float)(trailTime / BattlePathSweepVisualProfile.Rotation * Math.Tau);
        DrawTrail(source, coord, segment, bladeAngle, trailVisible ? alpha : 0);
        for (int i = _captions.Count - 1; i >= 0; i--) { var c = _captions[i]; float u = (float)((_elapsed - c.At) / BattlePathSweepVisualProfile.Caption); if (u >= 1) { Free(c.Node); _captions.RemoveAt(i); } else c.Node.Seek(u); }
        for (int i = _flashes.Count - 1; i >= 0; i--) { var f = _flashes[i]; float u = (float)((_elapsed - f.At) / .14); if (u >= 1) { Free(f.Node); _flashes.RemoveAt(i); } else f.Node.Seek(u); }
        for (int i = _sounds.Count - 1; i >= 0; i--) { var s = _sounds[i]; double remain = s.End - _elapsed; if (remain <= 0) { Free(s.Node); _sounds.RemoveAt(i); } else if (remain < .04) s.Node.VolumeDb = s.Volume - (float)(1 - remain / .04) * 30; }
    }
    private void DrawTrail(Visual source, Vector2 coord, BattlePathSweepStep step, float angle, float alpha)
    {
        Vector2 footprint = new(Math.Max(1, source.Snapshot.Footprint.X), Math.Max(1, source.Snapshot.Footprint.Y));
        Vector2 center = coord + (footprint - Vector2.One) * .5f;
        Vector2 radius = footprint * .5f + new Vector2(.30f, .30f);
        for (int i = 0; i < _trail.Length; i++)
        {
            float u = i / (float)_trail.Length, a = angle - u * Mathf.Pi * .75f, b = a - .075f;
            Vector2 ca = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
            Vector2 cb = center + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * radius;
            var grid = new Vector2I(Mathf.RoundToInt(ca.X), Mathf.RoundToInt(ca.Y));
            BattlePathSweepCell cell = step?.Cells.FirstOrDefault(c => c.Coord == grid);
            float visible = cell?.Allowed == false ? 0 : alpha * Mathf.Pow(1 - u, 1.5f);
            int height = cell?.Height ?? source.Snapshot.Height;
            Vector2 lift = new(0, _bladeHeight);
            Vector2 from = _stage.PresentationGroundPosition(ca, height) + lift;
            Vector2 to = _stage.PresentationGroundPosition(cb, height) + lift;
            _trail[i].ZIndex = _stage.PresentationDepth(grid) + (from.Y > source.Token.Position.Y + lift.Y ? 1 : -1);
            _trail[i].SetSegment(from, to, _stage.PresentationTileWidth * .012f, visible);
        }
    }
    private T Add<T>(T node) where T : Node => _resources.Add(node);
    private void PlaySound(string name, double at, double duration, float volume)
    {
        if (DisplayServer.GetName() == "headless" || _elapsed - at > .08 || duration <= 0) return;
        var player = Add(new AudioStreamPlayer
        {
            Name = $"WhirlSound{_serial++}",
            VolumeDb = volume,
            Stream = EngineAssetAccess.ResolveCodeAssetBorrowed<AudioStream>($"res://assets/main/battle/effects/whirlwind/{name}.wav")
        });
        player.Play(); _sounds.Add(new(player, at + duration, volume));
    }
    private void Free(Node node) => _resources.Free(node);
    public void Dispose()
    {
        if (_disposed) return; _disposed = true; IsPlaying = false; Stage = BattleActionPresentationStage.None;
        _events?.Cancel();
        foreach (var v in _visuals.Values) { Restore(v); if (GodotObject.IsInstanceValid(v.Token)) v.Token.Modulate = v.Color; }
        if (_fact != null) foreach (var unit in _fact.UnitsAfter) { var v = Apply(unit, _elapsed); if (v != null) v.Token.Visible = unit.IsAlive; }
        _resources.Dispose();
        _captions.Clear(); _flashes.Clear(); _sounds.Clear(); _visuals.Clear();
    }
}
