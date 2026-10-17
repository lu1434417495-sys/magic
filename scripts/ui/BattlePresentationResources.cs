using System;
using System.Collections.Generic;
using Godot;

// One playback owns its transient nodes and materials. Content assets are borrowed.
internal sealed class BattlePresentationResources : IDisposable
{
    private readonly IBattlePresentationStage _stage;
    private readonly BattleSpellVisualProfile _profile;
    private readonly BattlePresentationPlaybackOptions _options;
    private readonly string _prefix;
    private readonly List<Node> _nodes = new();
    private readonly List<AudioStreamPlayer> _audio = new();
    private NativeLeaseScope _lease;
    private CanvasItemMaterial _additive;
    private int _nextAudio;
    private bool _disposed;

    internal BattlePresentationResources(IBattlePresentationStage stage) => _stage = stage;

    internal BattlePresentationResources(IBattlePresentationStage stage, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options, string prefix)
    {
        _stage = stage; _profile = profile; _options = options; _prefix = prefix;
    }

    internal CanvasItemMaterial AdditiveMaterial
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _lease ??= new NativeLeaseScope(nameof(BattlePresentationResources), LifetimeDomain.SceneTree);
            return _additive ??= _lease.Own(new CanvasItemMaterial
                { BlendMode = CanvasItemMaterial.BlendModeEnum.Add }, "animation local light");
        }
    }

    internal T Add<T>(T node) where T : Node
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _stage.AddPresentationNode(node);
        return Track(node);
    }

    // Some effects belong under a unit token rather than the presentation layer.
    internal T Track<T>(T node) where T : Node
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_nodes.Contains(node)) _nodes.Add(node);
        return node;
    }

    internal bool Owns(Node node) => _nodes.Contains(node);

    internal void Free(Node node)
    {
        _nodes.Remove(node);
        if (node is AudioStreamPlayer audio)
        {
            _audio.Remove(audio);
            if (GodotObject.IsInstanceValid(audio)) { audio.Stop(); audio.Stream = null; }
        }
        if (!GodotObject.IsInstanceValid(node)) return;
        if (node is CanvasItem item) item.Material = null;
        node.GetParent()?.RemoveChild(node);
        node.Free();
    }

    // A caption carries no material lease; its lifetime can outlast its action.
    internal BattleDamageCaption TransferCaptionTo(BattleDamageCaption caption, BattlePresentationResources next)
    {
        if (caption == null || !_nodes.Remove(caption)) return null;
        return next.Track(caption);
    }

    internal void Play(BattleAnimationSound cue, float volumeDb, float pitch = 1)
    {
        _options?.SoundRecord?.Add(new(_prefix, cue, volumeDb, pitch));
        if (_options?.Muted == true || DisplayServer.GetName() == "headless") return;
        ObjectDisposedException.ThrowIf(_disposed, this);
        // Bounding overlapping voices also bounds their borrowed stream lifetimes.
        if (_audio.Count >= 6) Free(_audio[0]);
        var stream = EngineAssetAccess.ResolveContentAssetBorrowed<AudioStream>(_profile.Assets.Sounds[cue]);
        var audio = Add(new AudioStreamPlayer
        {
            Name = $"{_prefix}Audio_{_nextAudio++}", VolumeDb = volumeDb + _profile.VolumeDb,
            PitchScale = pitch, Stream = stream,
        });
        _audio.Add(audio);
        audio.Play();
    }

    internal void ReapAudio()
    {
        for (int i = _audio.Count - 1; i >= 0; i--)
            if (!GodotObject.IsInstanceValid(_audio[i]) || (!_audio[i].Playing && !_audio[i].StreamPaused))
                Free(_audio[i]);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        for (int i = _nodes.Count - 1; i >= 0; i--) Free(_nodes[i]);
        _additive = null;
        _lease?.Dispose(); _lease = null;
    }
}

internal sealed class BattlePresentationHitStop
{
    private double _remaining;
    internal void Hold(double duration) => _remaining = Math.Max(0, duration);
    internal double Consume(double step)
    {
        double held = Math.Min(step, _remaining);
        _remaining -= held;
        return step - held;
    }

    // For timelines whose captions continue during contact while effects hold.
    internal static double EffectTime(double elapsed, double contact, double duration) =>
        elapsed <= contact ? elapsed : elapsed - Math.Min(elapsed - contact, duration);
}

internal sealed class BattlePresentationShake : IDisposable
{
    internal readonly record struct Wave(double Duration, float FrequencyX, float FrequencyY,
        float PhaseX, float PhaseY, float VerticalScale);
    internal static readonly Wave ProjectileImpact = new(0.20, MathF.Tau * 29, MathF.Tau * 23, 0, 1.3f, 0.6f);
    internal static readonly Wave ChainImpact = new(0.10, 175, 141, 0.5f, 1.2f, 0.55f);
    private readonly IBattlePresentationStage _stage;
    private Wave _wave;
    private double _start;
    private float _amplitude;
    private bool _active;

    internal BattlePresentationShake(IBattlePresentationStage stage) => _stage = stage;
    internal void Start(double time, float amplitude, Wave wave)
    {
        _start = time; _amplitude = amplitude; _wave = wave; _active = true;
    }

    internal void Update(double time)
    {
        if (!_active) return;
        float elapsed = (float)Math.Max(0, time - _start);
        if (elapsed >= _wave.Duration) { Dispose(); return; }
        float decay = MathF.Pow(1 - elapsed / (float)_wave.Duration, 2);
        _stage.SetPresentationShake(new Vector2(MathF.Sin(elapsed * _wave.FrequencyX + _wave.PhaseX),
            MathF.Sin(elapsed * _wave.FrequencyY + _wave.PhaseY) * _wave.VerticalScale) * _amplitude * decay);
    }

    public void Dispose()
    {
        if (_active) _stage.SetPresentationShake(Vector2.Zero);
        _active = false;
    }
}
