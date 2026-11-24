using System;
using System.Collections.Generic;
using Godot;

/// <summary>Replays immutable repeat-stage facts. The event cursor and visual sampling are independent.</summary>
internal sealed class BattleRepeatAttackPresentationPlayer : IBattleActionPresentationPlayer
{
    private sealed class TokenVisual
    {
        internal Node2D Token;
        internal Sprite2D Body;
        internal BattlePresentationBodyPose Pose;
        internal BattleUnitAttackFrames AttackFrames;
        internal BattleActionUnitSnapshot Snapshot;
        internal Vector2 BodyCenter;
        internal Color TokenColor;
        internal double DeathAt = -1, DamageAt = -1;
        internal Vector2 DamageDirection;
    }

    private sealed record EffectTrack(BattleRepeatAttackEffect Node, double Start, double Duration);
    private sealed record CaptionTrack(BattleDamageCaption Node, double Start, double Duration);
    private sealed record AudioTrack(AudioStreamPlayer Node, double Start, double Duration, float Volume);
    private enum EventKind { Begin, Contact, Complete }
    private readonly record struct StageEvent(int Index, EventKind Kind);
    private readonly IBattlePresentationStage _stage;
    private readonly BattleRepeatAttackPresentation _fact;
    private readonly BattleSpellVisualProfile _profile;
    private readonly bool _auraMode;
    private readonly Dictionary<StringName, TokenVisual> _tokens = new();
    private readonly BattlePresentationResources _resources;
    private readonly BattlePresentationShake _shake;
    private readonly BattlePresentationEventCursor<StageEvent> _events;
    private readonly List<EffectTrack> _effects = new();
    private readonly List<CaptionTrack> _captions = new();
    private readonly List<AudioTrack> _audio = new();
    private readonly double[] _starts;
    private readonly double _anticipationSeconds, _contactSeconds, _timeScale, _impactSeconds, _recoveryAt, _endAt;
    private Label _hitCounter, _stopReason;
    private BattleRepeatAttackAuraEffect _aura;
    private double _elapsed;
    private int _nodeId;
    private Vector2 _stageDirection, _stageContact;
    private int _stageDepth;
    private bool _recoveryStarted, _emptyContactProcessed, _barrierWindupStarted, _barrierContactApplied, _cleaned, _disposed;

    public bool IsPlaying { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    public bool ImpactApplied => AppliedRepeatStageCount > 0 || _barrierContactApplied;
    internal int CurrentRepeatStageIndex { get; private set; } = -1;
    internal int AppliedRepeatStageCount { get; private set; }
    internal int RepeatHitCount { get; private set; }
    internal double DurationSeconds => _endAt;

    internal BattleRepeatAttackPresentationPlayer(IBattlePresentationStage stage, BattleRepeatAttackPresentation fact,
        BattleSpellVisualProfile profile = null, BattlePresentationPlaybackOptions options = null)
    {
        _stage = stage;
        _fact = fact;
        _profile = profile;
        _auraMode = profile != null;
        if (_auraMode)
        {
            profile.Validate();
            if (profile.Template != BattleAnimationTemplateKind.AuraRepeatAttack)
                throw new ArgumentException("Animation template does not match the facts.", nameof(profile));
        }
        _resources = _auraMode ? new(stage, profile, options, "AuraRepeatAttack") : new(stage);
        _shake = new(stage);
        _timeScale = profile?.FlightTimeScale ?? 1;
        _anticipationSeconds = profile?.ChargeSeconds ?? BattleRepeatAttackVisualProfile.AnticipationSeconds;
        _contactSeconds = BattleRepeatAttackVisualProfile.ContactSeconds * _timeScale;
        _impactSeconds = BattleRepeatAttackVisualProfile.ImpactSeconds + (profile?.ImpactHoldSeconds ?? 0);
        if (fact?.Style != BattleRepeatAttackPresentationStyle.MeleeWeapon || fact.SourceBefore == null) return;
        Register(fact.SourceBefore);
        Register(fact.TargetBefore);
        if (!_tokens.ContainsKey(fact.SourceBefore.UnitId)) return;
        _starts = new double[fact.Stages.Count];
        var events = new List<BattlePresentationTimedEvent<StageEvent>>();
        double cursor = _anticipationSeconds;
        for (int i = 0; i < _starts.Length; i++)
        {
            _starts[i] = cursor;
            events.Add(new(cursor, new(i, EventKind.Begin)));
            events.Add(new(cursor + _contactSeconds, new(i, EventKind.Contact)));
            cursor += StageSeconds(i);
            events.Add(new(cursor, new(i, EventKind.Complete)));
        }
        _events = new(events, ApplyStageEvent);
        _recoveryAt = _starts.Length > 0 ? cursor : _auraMode ? _anticipationSeconds + 0.12 * _timeScale : 0.24;
        _endAt = _recoveryAt + (profile?.RecoverySeconds ?? BattleRepeatAttackVisualProfile.RecoverySeconds);
        BattleFacing? initialAttackFacing = fact.Stages.Count > 0 ? fact.Stages[0].AttackFacing
            : fact.EndReason == BattleRepeatAttackPresentationEndReason.BarrierBlocked && fact.TargetBefore != null
                ? BattleFacingRules.FaceVector((Vector2I)((FootprintCenter(fact.TargetBefore)
                    - FootprintCenter(fact.SourceBefore)) * 2), fact.SourceBefore.Facing) : null;
        if (initialAttackFacing is BattleFacing facing)
        {
            ApplySnapshot(fact.SourceBefore, 0, facing);
            _tokens[fact.SourceBefore.UnitId].AttackFrames =
                _stage.ResolvePresentationAttackFrames(fact.SourceBefore, facing);
        }
        if (_auraMode && _tokens.TryGetValue(fact.SourceBefore.UnitId, out var auraSource))
        {
            (float bodyHeight, float bodyWidth) = AuraBodySize(auraSource);
            _aura = AddTemporary(new BattleRepeatAttackAuraEffect
            {
                Name = "AuraRepeatAttackField", Position = AuraGround(auraSource), ZIndex = auraSource.Token.ZIndex - 1,
            });
            _aura.Configure(_stage.PresentationTileWidth * profile.EffectScale,
                bodyHeight * profile.EffectScale, bodyWidth * profile.EffectScale, profile.EffectTint,
                _anticipationSeconds, _recoveryAt, _endAt, _impactSeconds);
            _aura.Seek(0);
            _resources.Play(BattleAnimationSound.Charge, -17, 1.08f);
        }
        else PlaySound("prepare", 0, -20, 1.4f, 0.115);
        IsPlaying = true;
        Stage = BattleActionPresentationStage.Anticipation;
        UpdateVisuals();
    }

    public void Advance(double delta)
    {
        if (!IsPlaying || !double.IsFinite(delta)) return;
        _elapsed = Math.Min(_endAt, _elapsed + Math.Max(0, delta));
        if (_fact.Stages.Count == 0 && !_barrierWindupStarted
            && _elapsed >= (_auraMode ? Math.Max(0.04, _anticipationSeconds - 0.08 * _timeScale) : 0.04))
            BeginBarrierWindup();
        _events.AdvanceTo(_elapsed);
        if (_fact.Stages.Count == 0 && !_emptyContactProcessed
            && _elapsed >= _anticipationSeconds) ApplyBarrierContact();
        if (!_recoveryStarted && _elapsed + 0.0000001 >= _recoveryAt) BeginRecovery();
        UpdateVisuals();
        if (_elapsed + 0.0000001 < _endAt) return;
        IsPlaying = false;
        Stage = BattleActionPresentationStage.None;
        Cleanup();
    }

    private void ApplyStageEvent(BattlePresentationTimedEvent<StageEvent> entry)
    {
        switch (entry.Value.Kind)
        {
            case EventKind.Begin: BeginStage(entry.Value.Index); break;
            case EventKind.Contact: ApplyImpact(entry.Value.Index); break;
            case EventKind.Complete: CompleteStage(entry.Value.Index, entry.At); break;
        }
    }

    private TokenVisual Register(BattleActionUnitSnapshot snapshot)
    {
        if (snapshot == null) return null;
        if (_tokens.TryGetValue(snapshot.UnitId, out var existing)) return existing;
        Node2D token = _stage.PreparePresentationToken(snapshot);
        if (token == null) return null;
        var pose = new BattlePresentationBodyPose(token, _stage.PresentationGroundBias);
        var visual = new TokenVisual { Token = token, Snapshot = snapshot, TokenColor = token.Modulate,
            Body = pose.Body, Pose = pose };
        CaptureBodyPose(visual);
        _tokens.Add(snapshot.UnitId, visual);
        return visual;
    }

    private void CaptureBodyPose(TokenVisual visual)
    {
        visual.BodyCenter = _stage.PresentationBodyCenter(visual.Token);
        visual.Pose.Capture();
    }

    private static void RestoreBodyPose(TokenVisual visual) => visual.Pose.Restore();

    private void ApplySnapshot(BattleActionUnitSnapshot snapshot, double at, BattleFacing? attackFacing = null)
    {
        if (snapshot == null) return;
        TokenVisual visual = Register(snapshot);
        if (visual == null || !GodotObject.IsInstanceValid(visual.Token)) return;
        RestoreBodyPose(visual);
        bool wasAlive = visual.Snapshot.IsAlive;
        _stage.SetPresentationPose(visual.Token, snapshot);
        if (attackFacing is BattleFacing facing) _stage.SetPresentationAttackFacing(visual.Token, snapshot, facing);
        _stage.SetPresentationHealth(visual.Token, snapshot);
        CaptureBodyPose(visual);
        if (!snapshot.IsAlive && wasAlive && visual.DeathAt < 0) visual.DeathAt = at;
        if (snapshot.IsAlive) { visual.DeathAt = -1; visual.Token.Modulate = visual.TokenColor; }
        visual.Token.Visible = snapshot.IsAlive || visual.DeathAt >= 0 && _elapsed - visual.DeathAt < BattleRepeatAttackVisualProfile.DeathSeconds;
        visual.Snapshot = snapshot;
    }

    private void BeginStage(int index)
    {
        CurrentRepeatStageIndex = index;
        var stage = _fact.Stages[index];
        ApplySnapshot(stage.SourceBefore, _starts[index], stage.AttackFacing);
        if (_tokens.TryGetValue(stage.SourceBefore.UnitId, out var source))
            source.AttackFrames = _stage.ResolvePresentationAttackFrames(stage.SourceBefore, stage.AttackFacing);
        ApplySnapshot(stage.TargetBefore, _starts[index]);
        Vector2 direction = Direction(stage.SourceBefore, stage.TargetBefore);
        Vector2 contact = Contact(stage.TargetBefore, direction);
        _stageDirection = direction;
        _stageContact = contact;
        _stageDepth = Depth(stage.TargetBefore) + 1;
        if (!stage.Hit) contact += new Vector2(-direction.Y, direction.X) * _stage.PresentationTileWidth * 0.20f;
        AddEffect(BattleRepeatAttackEffectKind.Arc, contact, _stageDepth,
            _starts[index] + 0.025 * _timeScale, BattleRepeatAttackVisualProfile.ArcSeconds * _timeScale, direction, index);
        if (_auraMode) _resources.Play(BattleAnimationSound.Flight, -12, BattleRepeatAttackVisualProfile.SwingPitch(index));
        else PlaySound("swing", _starts[index], -15, BattleRepeatAttackVisualProfile.SwingPitch(index), 0.14);
    }

    private void ApplyImpact(int index)
    {
        var stage = _fact.Stages[index];
        double at = _starts[index] + _contactSeconds;
        AppliedRepeatStageCount++;
        if (stage.Hit) RepeatHitCount++;
        ApplySnapshot(stage.SourceAtImpact, at, stage.AttackFacing);
        ApplySnapshot(stage.TargetAtImpact, at);
        // Contact belongs to the recorded pre-hit pose; synchronous reactions may already move the target.
        Vector2 direction = _stageDirection;
        Vector2 contact = _stageContact;
        int depth = _stageDepth;
        _aura?.Pulse(at, index, stage.CriticalHit);
        if (stage.Hit && stage.HpDamage > 0)
        {
            AddEffect(BattleRepeatAttackEffectKind.Impact, contact, depth, at,
                _impactSeconds, direction, index, stage.CriticalHit);
            if (_tokens.TryGetValue(stage.TargetBefore.UnitId, out var target))
            { target.DamageAt = at; target.DamageDirection = direction; }
            if (!_auraMode)
            {
                PlaySound("impact", at, -13, 1.08f, 0.15);
                if (stage.CriticalHit) PlaySound("critical", at, -19, 1.08f, 0.14);
            }
        }
        if (stage.Hit && stage.ShieldAbsorbed > 0)
        {
            AddEffect(BattleRepeatAttackEffectKind.Shield, contact, depth, at,
                _impactSeconds, direction, index);
            if (!_auraMode) PlaySound("shield", at, stage.HpDamage > 0 ? -22 : -15, 1.12f, 0.14);
        }
        if (_auraMode)
        {
            BattleAnimationSound cue = !stage.Hit || stage.Immune ? BattleAnimationSound.Fizzle
                : stage.ShieldAbsorbed > 0 ? BattleAnimationSound.Blocked : BattleAnimationSound.Impact;
            _resources.Play(cue, stage.CriticalHit ? -8 : -11, stage.CriticalHit ? 1.12f : 1.04f);
            if (stage.Hit && (stage.HpDamage > 0 || stage.ShieldAbsorbed > 0))
                _shake.Start(at, _stage.PresentationTileWidth * (stage.CriticalHit ? 0.010f : 0.005f) * _profile.ShakeScale,
                    BattlePresentationShake.ChainImpact);
        }
        string text = !stage.Hit ? "未命中" : stage.HpDamage > 0 ? $"−{stage.HpDamage}"
            : stage.ShieldAbsorbed > 0 ? $"护盾 −{stage.ShieldAbsorbed}" : stage.Immune ? "免疫" : "0";
        var details = new List<string>();
        if (stage.Hit && stage.CriticalHit) details.Add("暴击");
        if (stage.Hit && stage.HpDamage > 0 && stage.ShieldAbsorbed > 0) details.Add($"护盾 −{stage.ShieldAbsorbed}");
        if (_tokens.TryGetValue(stage.TargetBefore.UnitId, out var captionTarget))
            AddCaption(text, _stage.PresentationCaptionAnchor(captionTarget.Token), at, index, string.Join("  ", details), stage.DamagePresentation);
        if (RepeatHitCount > 0)
        {
            _hitCounter ??= AddLabel("RepeatAttackHitCount", 19, CoreColor);
            _hitCounter.Text = _auraMode ? $"斗气连斩 · {RepeatHitCount} 次命中" : $"连击 · {RepeatHitCount} 次命中";
        }
    }

    private void CompleteStage(int index, double at)
    {
        var stage = _fact.Stages[index];
        foreach (var unit in stage.ParticipantsAfterStage)
            ApplySnapshot(unit, at, unit.UnitId == stage.SourceBefore.UnitId && !unit.FacingLocked
                ? stage.AttackFacing : null);
    }

    private void ApplyBarrierContact()
    {
        _emptyContactProcessed = true;
        if (_fact.EndReason != BattleRepeatAttackPresentationEndReason.BarrierBlocked || _fact.BlockedCoord == null) return;
        _barrierContactApplied = true;
        foreach (var contact in _fact.BarrierInteractions) _stage.PresentBarrierContact(contact, BarrierContact());
        Vector2 direction = Direction(_fact.SourceBefore, _fact.TargetBefore);
        AddEffect(BattleRepeatAttackEffectKind.Blocked, BarrierContact(), _stage.PresentationDepth(_fact.BlockedCoord.Value) + 1,
            _anticipationSeconds, _auraMode ? _impactSeconds : 0.14 * _timeScale, direction);
        _aura?.Pulse(_anticipationSeconds, 0);
        if (_auraMode)
        {
            _resources.Play(BattleAnimationSound.Blocked, -12, 1.05f);
            _shake.Start(_anticipationSeconds, _stage.PresentationTileWidth * 0.004f * _profile.ShakeScale,
                BattlePresentationShake.ChainImpact);
        }
        else PlaySound("shield", _anticipationSeconds, -19, 1.12f, 0.14);
    }

    private void BeginBarrierWindup()
    {
        _barrierWindupStarted = true;
        if (_fact.EndReason != BattleRepeatAttackPresentationEndReason.BarrierBlocked || _fact.BlockedCoord == null) return;
        double start = _auraMode ? Math.Max(0.04, _anticipationSeconds - 0.08 * _timeScale) : 0.04;
        AddEffect(BattleRepeatAttackEffectKind.Arc, BarrierContact(), _stage.PresentationDepth(_fact.BlockedCoord.Value) + 1,
            start, 0.13 * _timeScale, Direction(_fact.SourceBefore, _fact.TargetBefore), 2);
        if (_auraMode) _resources.Play(BattleAnimationSound.Flight, -15, 1.2f);
        else PlaySound("swing", 0.04, -20, 1.2f, 0.12);
    }

    private Vector2 BarrierContact()
    {
        Vector2 from = FootprintCenter(_fact.SourceBefore), to = FootprintCenter(_fact.TargetBefore);
        Vector2 ray = to - from;
        float fraction = ray.LengthSquared() < 0.001f ? 0
            : Mathf.Clamp((_fact.BlockedCoord.Value - from).Dot(ray) / ray.LengthSquared(), 0, 1);
        return BodyCenter(_fact.SourceBefore).Lerp(BodyCenter(_fact.TargetBefore), fraction);
    }

    private void BeginRecovery()
    {
        _recoveryStarted = true;
        // The swing direction is visual only; recovery returns to the recorded final facing.
        if (_fact.UnitsAfter != null)
            foreach (var snapshot in _fact.UnitsAfter)
                if (snapshot.UnitId == _fact.SourceBefore.UnitId) ApplySnapshot(snapshot, _recoveryAt);
        string reason = _fact.EndReason switch
        {
            BattleRepeatAttackPresentationEndReason.InsufficientResource => _fact.CostResourceKind switch
            {
                CombatResourceKind.Stamina => "体力不足",
                CombatResourceKind.Mp => "法力不足",
                CombatResourceKind.Aura => "斗气不足",
                CombatResourceKind.Ap => "AP 不足",
                _ => "资源不足",
            },
            BattleRepeatAttackPresentationEndReason.FollowUpLocked => "追击受阻",
            BattleRepeatAttackPresentationEndReason.TargetDown => "目标击倒",
            BattleRepeatAttackPresentationEndReason.BarrierBlocked => "攻击受阻",
            _ => "",
        };
        if (reason.Length == 0) return;
        _stopReason = AddLabel("RepeatAttackStopReason", 19, SteelColor);
        _stopReason.Text = reason;
    }

    private void UpdateVisuals()
    {
        foreach (var visual in _tokens.Values)
        {
            RestoreBodyPose(visual);
            if (!GodotObject.IsInstanceValid(visual.Token)) continue;
            if (visual.DeathAt >= 0)
            {
                float fade = (float)Math.Clamp((_elapsed - visual.DeathAt) / BattleRepeatAttackVisualProfile.DeathSeconds, 0, 1);
                BattlePresentationHitFeedback.Fade(visual.Token, visual.TokenColor, fade, hideWhenComplete: true);
            }
            double age = _elapsed - visual.DamageAt;
            if (visual.DamageAt < 0 || age >= 0.14) continue;
            float recoil = (float)Math.Sin(Math.PI * Math.Clamp(age / 0.14, 0, 1));
            PoseAroundFeet(visual, visual.DamageDirection, recoil * 0.023f, recoil * 0.007f);
            BattlePresentationHitFeedback.Flash(visual.Pose, new Color(1.38f, 1.30f, 1.23f),
                (float)Math.Max(0, 1 - age / 0.07) * 0.60f);
        }
        Stage = _elapsed < _anticipationSeconds ? BattleActionPresentationStage.Anticipation
            : _recoveryStarted ? BattleActionPresentationStage.Recovery : BattleActionPresentationStage.Strike;
        var active = CurrentRepeatStageIndex >= 0 ? _fact.Stages[CurrentRepeatStageIndex] : null;
        var sourceSnapshot = active?.SourceBefore ?? _fact.SourceBefore;
        var targetSnapshot = active?.TargetBefore ?? _fact.TargetBefore;
        if (_tokens.TryGetValue(sourceSnapshot.UnitId, out var source))
        {
            BattleUnitAttackPose pose = BattleUnitAttackPose.Guard;
            if (_fact.Stages.Count == 0 && _fact.EndReason == BattleRepeatAttackPresentationEndReason.BarrierBlocked
                && _fact.BlockedCoord != null && !_recoveryStarted)
            {
                Stage = _barrierContactApplied ? BattleActionPresentationStage.Impact
                    : _auraMode && _elapsed < _anticipationSeconds * 0.72
                        ? BattleActionPresentationStage.Anticipation : BattleActionPresentationStage.Strike;
                if (_auraMode)
                    pose = _elapsed < _anticipationSeconds * 0.35 ? BattleUnitAttackPose.Raise
                        : _elapsed < _anticipationSeconds * 0.72 ? BattleUnitAttackPose.Backswing
                        : _elapsed < _anticipationSeconds ? BattleUnitAttackPose.Swing
                        : _elapsed < _anticipationSeconds + 0.035 ? BattleUnitAttackPose.Contact
                        : _elapsed < _anticipationSeconds + 0.08 ? BattleUnitAttackPose.Retract : BattleUnitAttackPose.ReturnGuard;
                else
                    pose = _elapsed < 0.04 ? BattleUnitAttackPose.Raise
                        : _elapsed < 0.08 ? BattleUnitAttackPose.Backswing
                        : _elapsed < 0.12 ? BattleUnitAttackPose.Swing
                        : _elapsed < 0.145 ? BattleUnitAttackPose.Contact
                        : _elapsed < 0.18 ? BattleUnitAttackPose.Retract : BattleUnitAttackPose.ReturnGuard;
            }
            else if (_elapsed < _anticipationSeconds)
            {
                pose = _elapsed < _anticipationSeconds * 0.5
                    ? BattleUnitAttackPose.Guard : BattleUnitAttackPose.Raise;
            }
            else if (_recoveryStarted)
            {
                pose = BattleUnitAttackPose.ReturnGuard;
            }
            else if (active != null)
            {
                double local = _elapsed - _starts[CurrentRepeatStageIndex];
                double hold = active.Hit && active.HpDamage > 0 ? BattleRepeatAttackVisualProfile.ContactHoldSeconds(CurrentRepeatStageIndex) : 0;
                double releaseAt = _contactSeconds + hold;
                if (local + 0.0000001 >= _contactSeconds && local < releaseAt)
                    Stage = BattleActionPresentationStage.Impact;
                pose = BattleRepeatAttackVisualProfile.AttackPose(local, CurrentRepeatStageIndex,
                    active.Hit && active.HpDamage > 0, CurrentRepeatStageIndex + 1 < _fact.Stages.Count,
                    _contactSeconds, StageSeconds(CurrentRepeatStageIndex));
            }
            if (!_recoveryStarted && source.AttackFrames != null && source.Snapshot.IsAlive)
                _stage.SetPresentationAttackFrame(source.Token, source.AttackFrames, pose, source.Pose.Scale);
        }
        if (_aura != null && GodotObject.IsInstanceValid(_aura))
        {
            if (_tokens.TryGetValue(_fact.SourceBefore.UnitId, out var auraSource))
                _aura.Position = AuraGround(auraSource);
            _aura.Seek(_elapsed);
        }
        _shake.Update(_elapsed);
        if (_auraMode) _resources.ReapAudio();
        UpdateTemporaryVisuals();
        if (_hitCounter != null)
            _hitCounter.Position = _auraMode ? AuraCounterPosition(sourceSnapshot, targetSnapshot)
                : CaptionAnchor(targetSnapshot, -0.40f);
        if (_stopReason != null) _stopReason.Position = CaptionAnchor(_fact.Stages.Count == 0
            ? sourceSnapshot : targetSnapshot ?? sourceSnapshot, -0.28f);
    }

    private void PoseAroundFeet(TokenVisual visual, Vector2 direction, float lean, float squash)
    {
        visual.Pose.LeanAroundFeet(direction, lean, squash, _stage.PresentationTileWidth, visual.BodyCenter);
    }

    private void UpdateTemporaryVisuals()
    {
        for (int i = _effects.Count - 1; i >= 0; i--)
        {
            var effect = _effects[i];
            if (_elapsed >= effect.Start + effect.Duration) { FreeTemporary(effect.Node); _effects.RemoveAt(i); continue; }
            effect.Node.Visible = _elapsed >= effect.Start;
            effect.Node.Seek((float)((_elapsed - effect.Start) / effect.Duration));
        }
        for (int i = _captions.Count - 1; i >= 0; i--)
        {
            var caption = _captions[i];
            float age = (float)Math.Clamp((_elapsed - caption.Start) / caption.Duration, 0, 1);
            if (age >= 1) { FreeTemporary(caption.Node); _captions.RemoveAt(i); continue; }
            caption.Node.Seek(age);
        }
        for (int i = _audio.Count - 1; i >= 0; i--)
        {
            var sound = _audio[i];
            double remaining = sound.Start + sound.Duration - _elapsed;
            if (remaining <= 0 || !sound.Node.Playing) { FreeTemporary(sound.Node); _audio.RemoveAt(i); continue; }
            if (remaining < 0.035) sound.Node.VolumeDb = sound.Volume - (float)(1 - remaining / 0.035) * 32;
        }
    }

    private void AddEffect(BattleRepeatAttackEffectKind kind, Vector2 position, int depth, double start,
        double duration, Vector2 direction, int index = 0, bool critical = false)
    {
        if (_elapsed >= start + duration) return;
        var effect = AddTemporary(new BattleRepeatAttackEffect { Name = $"RepeatAttack{kind}_{_nodeId++}",
            Position = position, ZIndex = depth });
        effect.Configure(kind, _stage.PresentationTileWidth, direction, index, critical,
            _profile?.EffectTint, _profile?.EffectScale ?? 1);
        _effects.Add(new(effect, start, duration));
    }

    private void AddCaption(string text, Vector2 point, double at, int index, string details, BattleDamagePresentation damage)
    {
        if (_elapsed >= at + BattleRepeatAttackVisualProfile.CaptionSeconds) return;
        while (_captions.Count >= 2) { FreeTemporary(_captions[0].Node); _captions.RemoveAt(0); }
        // Alternate only horizontally; every hit uses the same vertical track.
        point.X += (index % 2 == 0 ? -1 : 1) * _stage.PresentationTileWidth * 0.085f;
        var label = AddTemporary(BattleDamageCaption.Create($"RepeatAttackCaption_{_nodeId++}", text, point, details, damage));
        _captions.Add(new(label, at, BattleRepeatAttackVisualProfile.CaptionSeconds));
    }

    private Label AddLabel(string name, int size, Color color)
    {
        var label = AddTemporary(new Label { Name = name, Size = new(280, 40),
            HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore,
            ZAsRelative = false, ZIndex = 4094 });
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeColorOverride("font_outline_color", BattleRepeatAttackVisualProfile.Outline);
        label.AddThemeConstantOverride("outline_size", 4);
        return label;
    }

    private Vector2 BodyCenter(BattleActionUnitSnapshot snapshot)
    {
        if (snapshot == null) return Vector2.Zero;
        Vector2 local = _tokens.TryGetValue(snapshot.UnitId, out var visual) ? visual.BodyCenter : _stage.PresentationGroundBias;
        return _stage.PresentationPosition(snapshot) + local;
    }

    private Vector2 Direction(BattleActionUnitSnapshot source, BattleActionUnitSnapshot target)
    {
        Vector2 delta = BodyCenter(target) - BodyCenter(source);
        return delta.LengthSquared() > 0.01f ? delta.Normalized() : Vector2.Right;
    }

    private Vector2 Contact(BattleActionUnitSnapshot target, Vector2 direction) => BodyCenter(target)
        - direction * _stage.PresentationTileWidth * 0.075f;

    private Vector2 CaptionAnchor(BattleActionUnitSnapshot snapshot, float height) =>
        BodyCenter(snapshot) + new Vector2(-140, _stage.PresentationTileWidth * height);

    private Vector2 AuraCounterPosition(BattleActionUnitSnapshot source, BattleActionUnitSnapshot target)
    {
        if (target != null && _tokens.TryGetValue(target.UnitId, out var visual))
        {
            Vector2 away = Direction(source, target);
            float side = Math.Abs(away.X) > 0.05f ? Math.Sign(away.X) : 1;
            return _stage.PresentationCaptionAnchor(visual.Token)
                + new Vector2(side * _stage.PresentationTileWidth * 1.0f - 140,
                    -_stage.PresentationTileWidth * 0.16f);
        }
        return CaptionAnchor(target ?? source, -0.48f);
    }

    private Vector2 AuraGround(TokenVisual visual) => visual.Token.Position + _stage.PresentationGroundBias;

    private (float Height, float Width) AuraBodySize(TokenVisual visual)
    {
        float tile = _stage.PresentationTileWidth;
        if (!GodotObject.IsInstanceValid(visual?.Body) || visual.Body.Texture == null)
            return (tile * 0.72f, tile * 0.38f);
        Rect2 rect = visual.Body.GetRect();
        Transform2D transform = visual.Body.Transform;
        Vector2 a = transform * rect.Position;
        Vector2 b = transform * (rect.Position + new Vector2(rect.Size.X, 0));
        Vector2 c = transform * (rect.Position + rect.Size);
        Vector2 d = transform * (rect.Position + new Vector2(0, rect.Size.Y));
        float top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
        float left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X));
        float right = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X));
        float height = Mathf.Clamp(_stage.PresentationGroundBias.Y - top, tile * 0.58f, tile * 1.05f);
        float width = Mathf.Clamp(right - left, tile * 0.30f, tile * 0.64f);
        return (height, width);
    }

    private int Depth(BattleActionUnitSnapshot snapshot) => snapshot != null
        && _tokens.TryGetValue(snapshot.UnitId, out var visual) ? visual.Token.ZIndex : 0;

    private static Vector2 FootprintCenter(BattleActionUnitSnapshot snapshot) => snapshot == null ? Vector2.Zero
        : (Vector2)snapshot.Anchor + new Vector2(Math.Max(1, snapshot.Footprint.X) - 1, Math.Max(1, snapshot.Footprint.Y) - 1) * 0.5f;

    private T AddTemporary<T>(T node) where T : Node => _resources.Add(node);

    private double StageSeconds(int index) => BattleRepeatAttackVisualProfile.StageSeconds(index) * _timeScale;
    private Color CoreColor => _profile?.EffectTint.Lerp(Colors.White, 0.82f) ?? BattleRepeatAttackVisualProfile.Core;
    private Color SteelColor => _profile?.EffectTint.Lerp(Colors.White, 0.30f) ?? BattleRepeatAttackVisualProfile.Steel;

    private void PlaySound(string name, double at, float volume, float pitch, double duration)
    {
        if (DisplayServer.GetName() == "headless" || _elapsed - at > 0.075) return;
        while (_audio.Count >= 3) { FreeTemporary(_audio[0].Node); _audio.RemoveAt(0); }
        var player = AddTemporary(new AudioStreamPlayer { Name = $"RepeatAttackAudio_{_nodeId++}",
            VolumeDb = volume, PitchScale = pitch,
            Stream = EngineAssetAccess.ResolveCodeAssetBorrowed<AudioStream>($"res://assets/main/battle/effects/heavy_blow/{name}.wav") });
        player.Play();
        _audio.Add(new(player, at, duration, volume));
    }

    private void FreeTemporary(Node node) => _resources.Free(node);

    private void Cleanup()
    {
        if (_cleaned) return;
        _cleaned = true;
        _events?.Cancel();
        _shake.Dispose();
        foreach (var visual in _tokens.Values)
        {
            RestoreBodyPose(visual);
            if (GodotObject.IsInstanceValid(visual.Token)) visual.Token.Modulate = visual.TokenColor;
        }
        if (_fact?.UnitsAfter != null)
            foreach (var snapshot in _fact.UnitsAfter)
            {
                // Cancellation may happen before a later-stage participant has appeared in the playback.
                var visual = Register(snapshot);
                if (visual == null || !GodotObject.IsInstanceValid(visual.Token)) continue;
                _stage.SetPresentationPose(visual.Token, snapshot);
                _stage.SetPresentationHealth(visual.Token, snapshot);
                visual.Token.Visible = snapshot.IsAlive;
            }
        _resources.Dispose();
        _effects.Clear(); _captions.Clear(); _audio.Clear();
        _tokens.Clear();
        _hitCounter = null; _stopReason = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        IsPlaying = false;
        Stage = BattleActionPresentationStage.None;
        Cleanup();
    }
}
