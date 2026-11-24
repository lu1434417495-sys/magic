using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Owned by one board generation. Field duration is never advanced here: the
// renderer receives a fresh immutable projection when battle state changes.
internal sealed class BattleTerrainFieldPresentationController : IDisposable
{
    private sealed class Field : IDisposable
    {
        internal BattleTerrainFieldVisualSnapshot Snapshot;
        private readonly BattlePresentationResources _resources;
        private readonly NativeLeaseScope _materials;
        private readonly List<BattleSandstormEffect> _sand = new();
        private readonly List<BattleRimeBurstEffect> _rime = new();
        private float _elapsed, _retiring;
        internal bool Retiring { get; private set; }
        internal bool Finished => Retiring && _retiring >= .4f;

        internal Field(IBattlePresentationStage stage, BattleTerrainFieldVisualSnapshot snapshot)
        {
            Snapshot = snapshot;
            _resources = new(stage);
            _materials = new(nameof(BattleTerrainFieldPresentationController), LifetimeDomain.SceneTree);
            bool sand = snapshot.Kind == BattleTerrainFieldVisualKind.Sand;
            Shader shader = EngineAssetAccess.ResolveCodeAssetBorrowed<Shader>(sand
                ? "res://assets/shaders/battle_sandstorm.gdshader"
                : "res://assets/shaders/battle_rime_burst.gdshader");
            foreach (BattleGroundImpactCell cell in snapshot.Cells)
            {
                Vector2 point = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                int groundDepth = ResolveGroundOverlayDepth(stage, cell.Coord);
                int seed = cell.Coord.X * 79 + cell.Coord.Y * 137;
                var material = _materials.Own(new ShaderMaterial { Shader = shader }, "persistent terrain material");
                if (sand)
                {
                    var node = _resources.Add(new BattleSandstormEffect
                    {
                        Name = $"SandField_{cell.Coord.X}_{cell.Coord.Y}", Position = point,
                        ZIndex = groundDepth,
                        Modulate = new Color(1, 1, 1, .82f),
                    });
                    node.Configure(BattleSandstormEffectKind.Cell, stage.PresentationTileWidth,
                        stage.PresentationTileWidth, new Color(.88f, .76f, .55f), seed,
                        new Vector2(.96f, -.18f), point, material);
                    _sand.Add(node);
                }
                else
                {
                    var node = _resources.Add(new BattleRimeBurstEffect
                    {
                        Name = $"RimeField_{cell.Coord.X}_{cell.Coord.Y}", Position = point,
                        ZIndex = groundDepth,
                        Modulate = new Color(1, 1, 1, .52f),
                    });
                    node.Configure(BattleRimeBurstEffectKind.Cell, stage.PresentationTileWidth,
                        new Color(.68f, .87f, 1), seed, new Vector2(.9f, .13f), material);
                    _rime.Add(node);
                }
            }
            Advance(0);
        }

        private static int ResolveGroundOverlayDepth(IBattlePresentationStage stage, Vector2I coord) =>
            stage is BattleBoardController board
                ? board.GetGroundOverlayDetailDrawDepth(coord)
                : stage.PresentationDepth(coord)
                    - (BattleBoardController.DYNAMIC_LAYER_Z_OFFSET
                        - BattleBoardController.GROUND_OVERLAY_DETAIL_Z_OFFSET);

        internal void Retire() => Retiring = true;
        internal bool Owns(Node node) => _resources.Owns(node);

        internal void Advance(double delta)
        {
            float step = (float)Math.Clamp(delta, 0, .05);
            _elapsed += step;
            if (Retiring) _retiring += step;
            float fade = Retiring ? Math.Clamp(_retiring / .4f, 0, 1) : 0;
            // Flow alone is periodic. There are no repeated impacts or damage cues.
            foreach (var node in _sand) node.Seek(_elapsed * .48f, .65f, true, 1, false, 0, fade);
            foreach (var node in _rime) node.Seek(_elapsed * .42f, 1, true, 1, false, 0, fade);
        }

        public void Dispose()
        {
            _resources.Dispose();
            _materials.Dispose();
        }
    }

    private readonly IBattlePresentationStage _stage;
    private readonly Dictionary<StringName, Field> _fields = new();
    private readonly List<Field> _retiring = new();
    private readonly BattlePresentationPlaybackOptions _options;
    private readonly BattleAnimationProfiles _profiles;
    private BattlePresentationResources _windResources;
    private NativeLeaseScope _windLease;
    internal int ActiveCount => _fields.Count;
    internal int ActiveCellCount => _fields.Values.Sum(field => field.Snapshot.Cells.Count);
    internal IReadOnlyList<BattleTerrainFieldVisualSnapshot> ActiveSnapshots =>
        _fields.Values.Select(field => field.Snapshot).ToArray();
    internal bool Owns(Node node) => _windResources?.Owns(node) == true
        || _fields.Values.Any(field => field.Owns(node)) || _retiring.Any(field => field.Owns(node));

    internal BattleTerrainFieldPresentationController(IBattlePresentationStage stage,
        BattleAnimationProfiles profiles, BattlePresentationPlaybackOptions options)
    { _stage = stage; _profiles = profiles; _options = options; }

    internal void Sync(IReadOnlyList<BattleTerrainFieldVisualSnapshot> snapshots)
    {
        var present = new HashSet<StringName>();
        foreach (var snapshot in snapshots ?? Array.Empty<BattleTerrainFieldVisualSnapshot>())
        {
            if (snapshot.RemainingTu <= 0 || snapshot.Cells.Count == 0) continue;
            present.Add(snapshot.InstanceId);
            if (_fields.TryGetValue(snapshot.InstanceId, out var field))
            {
                if (field.Snapshot.Kind == snapshot.Kind && field.Snapshot.Cells.SequenceEqual(snapshot.Cells))
                { field.Snapshot = snapshot; continue; }
                field.Dispose(); _fields.Remove(snapshot.InstanceId);
            }
            _fields.Add(snapshot.InstanceId, new Field(_stage, snapshot));
        }
        foreach (StringName id in _fields.Keys.ToArray())
            if (!present.Contains(id))
            {
                var old = _fields[id]; old.Retire(); _retiring.Add(old); _fields.Remove(id);
            }
        SyncWind();
    }

    private void SyncWind()
    {
        bool audible = _options?.Muted != true && DisplayServer.GetName() != "headless"
            && _fields.Values.Any(field => field.Snapshot.Kind == BattleTerrainFieldVisualKind.Sand);
        if (!audible) { ClearWind(); return; }
        if (_windResources != null) return;
        var profile = _profiles.Resolve("sandstorm", BattleAnimationTemplateKind.Sandstorm);
        var source = EngineAssetAccess.ResolveContentAssetBorrowed<AudioStreamWav>(
            profile.Assets.Sounds[BattleAnimationSound.Flight]);
        _windLease = new(nameof(BattleTerrainFieldPresentationController), LifetimeDomain.SceneTree);
        var loop = _windLease.Own((AudioStreamWav)source.Duplicate(), "terrain wind loop");
        // Loop the steady middle of the existing sand recording, excluding its
        // attack/release. Never mutate the catalog's shared stream.
        loop.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
        loop.LoopBegin = (int)(loop.GetLength() * loop.MixRate * .25);
        loop.LoopEnd = (int)(loop.GetLength() * loop.MixRate * .75);
        _windResources = new(_stage);
        var voice = _windResources.Add(new AudioStreamPlayer
        { Name = "TerrainFieldWind", Stream = loop, VolumeDb = -28, PitchScale = .82f });
        voice.Play((float)(loop.GetLength() * .25));
    }

    private void ClearWind()
    {
        _windResources?.Dispose(); _windResources = null;
        _windLease?.Dispose(); _windLease = null;
    }

    internal bool Advance(double delta)
    {
        if (!double.IsFinite(delta)) return false;
        bool changed = _fields.Count > 0 || _retiring.Count > 0;
        foreach (var field in _fields.Values) field.Advance(delta);
        for (int index = _retiring.Count - 1; index >= 0; index--)
        {
            var field = _retiring[index]; field.Advance(delta);
            if (field.Finished) { field.Dispose(); _retiring.RemoveAt(index); }
        }
        // Removing the last retiring field also invalidates the cached viewport.
        return changed;
    }

    public void Dispose()
    {
        ClearWind();
        foreach (var field in _fields.Values) field.Dispose();
        foreach (var field in _retiring) field.Dispose();
        _fields.Clear(); _retiring.Clear();
    }
}
