using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Godot;

// Locks the observable choreography of every ground-impact player against a
// committed text baseline. Each preview kind plays authored result branches on
// the production board with a fixed clock. The trace keeps readable events
// (sound requests, stage changes, contact, captions) and segment hashes of
// token, effect, caption and camera state, so a player refactor that changes
// timing, audio, feedback or cleanup is reported with the frame it diverges.
//
// MAGIC_GROUND_TRACE_RECORD=1     rewrite baselines (each kind is played twice first)
// MAGIC_GROUND_TRACE_KINDS=a,b    only these preview kinds
// MAGIC_GROUND_TRACE_EXCLUDE=a,b  skip these preview kinds
// MAGIC_GROUND_TRACE_DUMP_DIR=dir write the full sampled state for manual diffing
public partial class run_ground_impact_playback_trace_regression : LifecycleTestSceneTree
{
    private const string BaselineDirectory = "res://tests/battle_runtime/presentation/fixtures/ground_impact_trace";
    private const int SampleEvery = 3;
    private const int SegmentFrames = 30;
    private const int MaxFrames = 1800;

    private sealed record TraceCase(string Name, BattleAnimationPreviewResult Result, StringName Appearance,
        BattleFacing Facing, int Distance, int Height, int Count);

    private static readonly StringName Mage = "battle.unit.player.mage";
    // An appearance without attack art drives the caster-lean fallback path.
    private static readonly StringName ArtlessCaster = "battle.unit.enemy.militia";
    private static readonly TraceCase[] Cases =
    {
        new("damage", BattleAnimationPreviewResult.Damage, Mage, BattleFacing.East, 3, 0, 4),
        new("save", BattleAnimationPreviewResult.Save, Mage, BattleFacing.East, 3, 0, 4),
        new("shield", BattleAnimationPreviewResult.Shield, Mage, BattleFacing.East, 3, 0, 4),
        new("kill", BattleAnimationPreviewResult.Kill, Mage, BattleFacing.East, 3, 0, 4),
        new("blocked", BattleAnimationPreviewResult.Blocked, Mage, BattleFacing.East, 3, 0, 4),
        new("fizzle", BattleAnimationPreviewResult.Fizzle, Mage, BattleFacing.East, 3, 0, 4),
        new("north_height", BattleAnimationPreviewResult.Damage, Mage, BattleFacing.North, 2, 2, 2),
        new("artless_caster", BattleAnimationPreviewResult.Damage, ArtlessCaster, BattleFacing.East, 3, 0, 4),
    };

    private static readonly Dictionary<Type, FieldInfo[]> TracedFields = new();
    private static readonly Assembly GameAssembly = typeof(BattleDamageCaption).Assembly;

    private readonly TestHarness _test = new();
    private BattleAnimationPreview _preview;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            var wait = new E2eWait(this);
            new DisplaySettingsService().ApplySettings(new(new(1600, 900), false), Root);
            _preview = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(
                "res://scenes/dev_tools/battle_animation_preview.tscn").Instantiate<BattleAnimationPreview>();
            Root.AddChild(_preview);
            _preview.SetProcess(false);
            await wait.FramesAsync(4);
            _test.True(_preview.Playback != null && _preview.Profiles != null, "preview board and profiles load");

            bool record = System.Environment.GetEnvironmentVariable("MAGIC_GROUND_TRACE_RECORD") == "1";
            string dumpDirectory = System.Environment.GetEnvironmentVariable("MAGIC_GROUND_TRACE_DUMP_DIR");
            HashSet<string> only = EnvironmentList("MAGIC_GROUND_TRACE_KINDS");
            HashSet<string> excluded = EnvironmentList("MAGIC_GROUND_TRACE_EXCLUDE");
            string baselineDirectory = ProjectSettings.GlobalizePath(BaselineDirectory);
            List<BattleAnimationPreviewKind> kinds = GroundKinds()
                .Where(kind => (only.Count == 0 || only.Contains(kind.ToString())) && !excluded.Contains(kind.ToString()))
                .ToList();
            _test.True(kinds.Count > 0, "at least one ground-impact preview kind is selected");

            foreach (BattleAnimationPreviewKind kind in kinds)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                string trace = TraceKind(kind, dumpDirectory);
                ConsoleProcessOutput.WriteStandard($"traced {kind} in {clock.ElapsedMilliseconds} ms");
                string path = Path.Combine(baselineDirectory, kind + ".trace");
                if (record)
                {
                    string repeat = TraceKind(kind,
                        dumpDirectory == null ? null : Path.Combine(dumpDirectory, "repeat"));
                    if (repeat != trace)
                    {
                        _test.Fail($"{kind} trace is not deterministic; baseline not written.\n"
                            + DescribeDifference(trace, repeat));
                        continue;
                    }
                    Directory.CreateDirectory(baselineDirectory);
                    File.WriteAllText(path, trace, new UTF8Encoding(false));
                    ConsoleProcessOutput.WriteStandard($"recorded {kind}");
                    continue;
                }
                if (!File.Exists(path))
                {
                    _test.Fail($"{kind} has no playback trace baseline; record it with MAGIC_GROUND_TRACE_RECORD=1.");
                    continue;
                }
                string expected = File.ReadAllText(path).Replace("\r\n", "\n");
                if (expected != trace)
                    _test.Fail($"{kind} playback trace differs from its baseline.\n" + DescribeDifference(expected, trace));
            }
            ConsoleProcessOutput.WriteStandard($"ground-impact playback traces checked: {kinds.Count}");
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally
        {
            _preview?.Playback?.Dispose();
            _preview?.QueueFree();
            RequestTestExit(_test.Finish("Ground impact playback trace regression"));
        }
    }

    private static HashSet<string> EnvironmentList(string name) =>
        (System.Environment.GetEnvironmentVariable(name) ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.Ordinal);

    private static IEnumerable<BattleAnimationPreviewKind> GroundKinds()
    {
        foreach (BattleAnimationPreviewKind kind in Enum.GetValues<BattleAnimationPreviewKind>())
        {
            BattleAnimationPreviewSample sample;
            try { sample = BattleAnimationPreviewSample.Create(Settings(kind, Cases[0])); }
            catch (ArgumentException) { continue; }
            if (sample.Action is BattleGroundImpactPresentation) yield return kind;
        }
    }

    private static BattleAnimationPreviewSettings Settings(BattleAnimationPreviewKind kind, TraceCase traceCase) =>
        new(kind, traceCase.Result, traceCase.Appearance, traceCase.Facing,
            traceCase.Distance, traceCase.Height, traceCase.Count);

    private string TraceKind(BattleAnimationPreviewKind kind, string dumpDirectory)
    {
        var lines = new List<string> { $"kind {kind}" };
        foreach (TraceCase traceCase in Cases)
        {
            BattleAnimationPreviewSample sample;
            try { sample = BattleAnimationPreviewSample.Create(Settings(kind, traceCase)); }
            catch (ArgumentException)
            {
                lines.Add($"case {traceCase.Name} unsupported");
                continue;
            }
            StringBuilder dump = dumpDirectory == null ? null : new StringBuilder();
            RecordCase(sample, traceCase, lines, dump);
            if (dump != null)
            {
                string directory = Path.Combine(dumpDirectory, kind.ToString());
                Directory.CreateDirectory(directory);
                File.WriteAllText(Path.Combine(directory, traceCase.Name + ".txt"), dump.ToString(), new UTF8Encoding(false));
            }
        }
        return string.Join("\n", lines) + "\n";
    }

    private void RecordCase(BattleAnimationPreviewSample sample, TraceCase traceCase, List<string> lines, StringBuilder dump)
    {
        BattleBoardController controller = _preview.Board._controller;
        BattleAnimationPreviewPlayback playback = _preview.Playback;
        controller.CancelPresentation();
        var sounds = new BattlePresentationSoundRecord();
        controller.PlaybackOptions.SoundRecord = sounds;
        try
        {
            playback.Load(sample, _preview.Profiles, muted: true);
            IBattleActionPresentationPlayer player = controller.CurrentActionPlayer;
            lines.Add($"case {traceCase.Name}");
            lines.Add($"player {player?.GetType().Name ?? "none"}"
                + TimingProperty(player, "ContactTime") + TimingProperty(player, "DurationSeconds"));

            var tokenIds = sample.Before.Concat(sample.After).Select(unit => unit.UnitId.ToString()).ToHashSet();
            var segments = new Dictionary<string, List<ulong>>
                { ["tokens"] = new(), ["effects"] = new(), ["captions"] = new(), ["camera"] = new() };
            var seenCaptions = new HashSet<string>();
            int soundCursor = 0;
            BattleActionPresentationStage stage = controller.CurrentActionStage;
            bool impact = false;
            lines.Add($"stage 0 {stage}");

            void Observe(int at)
            {
                for (; soundCursor < sounds.Entries.Count; soundCursor++)
                {
                    BattlePresentationSoundEntry entry = sounds.Entries[soundCursor];
                    lines.Add($"sound {at} {entry.Owner} {entry.Cue} {F(entry.VolumeDb)} {F(entry.Pitch)}");
                }
                if (controller.CurrentActionStage != stage)
                {
                    stage = controller.CurrentActionStage;
                    lines.Add($"stage {at} {stage}");
                }
                if (!impact && controller.CurrentActionPlayer?.ImpactApplied == true)
                {
                    impact = true;
                    lines.Add($"impact {at}");
                }
                if (at % SampleEvery != 0) return;
                Dictionary<string, string> state = Sample(tokenIds, at, lines, seenCaptions);
                dump?.Append("@frame ").Append(at).Append('\n');
                foreach ((string category, string text) in state)
                {
                    int segment = at / SegmentFrames;
                    List<ulong> list = segments[category];
                    while (list.Count <= segment) list.Add(Fnv.Offset);
                    list[segment] = Fnv.Mix(list[segment], text);
                    dump?.Append('#').Append(category).Append('\n').Append(text);
                }
            }

            int frame = 0;
            Observe(frame);
            while (!playback.Finished && frame < MaxFrames)
            {
                playback.AdvanceFrame();
                Observe(++frame);
            }
            lines.Add($"end {frame} finished={playback.Finished}");
            Dictionary<string, string> final = Sample(tokenIds, -1, null, null);
            dump?.Append("@final\n");
            ulong finalHash = Fnv.Offset;
            foreach ((string category, string text) in final)
            {
                finalHash = Fnv.Mix(finalHash, category + "\n" + text);
                dump?.Append('#').Append(category).Append('\n').Append(text);
            }
            foreach ((string category, List<ulong> list) in segments)
                lines.Add($"hash {category} " + string.Join(" ", list.Select(Fnv.Short)));
            lines.Add($"final {Fnv.Short(finalHash)}");
        }
        finally
        {
            controller.CancelPresentation();
            controller.PlaybackOptions.SoundRecord = null;
        }
    }

    private static string TimingProperty(IBattleActionPresentationPlayer player, string name)
    {
        PropertyInfo property = player?.GetType().GetProperty(name,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        return property?.GetValue(player) is double value ? $" {name}={value.ToString("F4", CultureInfo.InvariantCulture)}" : "";
    }

    private Dictionary<string, string> Sample(HashSet<string> tokenIds, int frame, List<string> lines,
        HashSet<string> seenCaptions)
    {
        var tokens = new StringBuilder();
        var effects = new StringBuilder();
        var captions = new StringBuilder();
        foreach (Node child in _preview.Board.unit_layer.GetChildren())
        {
            if (child is AudioStreamPlayer) continue;
            if (child is BattleDamageCaption caption)
            {
                AppendNode(captions, caption, 0);
                if (lines != null && seenCaptions.Add(caption.Name))
                    lines.Add($"caption {frame} {caption.Name} \"{caption.Text}\"" + string.Concat(
                        caption.FindChildren("*", "Label", true, false).OfType<Label>()
                            .Select(label => $" {label.Name}=\"{label.Text}\"")));
            }
            else if (tokenIds.Contains(child.Name)) AppendNode(tokens, child, 0);
            else AppendNode(effects, child, 0);
        }
        Transform2D canvas = _preview.Board.unit_layer.GetViewport().CanvasTransform;
        return new Dictionary<string, string>
        {
            ["tokens"] = tokens.ToString(), ["effects"] = effects.ToString(),
            ["captions"] = captions.ToString(), ["camera"] = $"{V(canvas.X)} {V(canvas.Y)} {V(canvas.Origin)}\n",
        };
    }

    private static void AppendNode(StringBuilder builder, Node node, int depth)
    {
        string name = node.Name.ToString();
        builder.Append(depth).Append(' ').Append(name.StartsWith('@') ? "@" + node.GetType().Name : name)
            .Append(' ').Append(node.GetType().Name);
        if (node is CanvasItem item)
            builder.Append(" v=").Append(item.Visible).Append(" m=").Append(C(item.Modulate))
                .Append(" sm=").Append(C(item.SelfModulate)).Append(" z=").Append(item.ZIndex)
                .Append(" mat=").Append(item.Material?.GetType().Name ?? "-");
        if (node is Node2D node2D)
            builder.Append(" p=").Append(V(node2D.Position)).Append(" r=").Append(F(node2D.Rotation))
                .Append(" s=").Append(V(node2D.Scale)).Append(" k=").Append(F(node2D.Skew));
        if (node is Sprite2D sprite)
            builder.Append(" tex=").Append(sprite.Texture?.ResourcePath ?? "-").Append(" fh=").Append(sprite.FlipH)
                .Append(" off=").Append(V(sprite.Offset)).Append(" frame=").Append(sprite.Frame);
        if (node is Control control)
            builder.Append(" cp=").Append(V(control.Position)).Append(" cs=").Append(V(control.Size));
        if (node is Label label) builder.Append(" text=\"").Append(label.Text).Append('"');
        AppendFields(builder, node);
        builder.Append('\n');
        foreach (Node child in node.GetChildren()) AppendNode(builder, child, depth + 1);
    }

    // Script state of game-owned node types: Seek inputs, phases, seeds and
    // other value fields that drive drawing or shader parameters.
    private static void AppendFields(StringBuilder builder, Node node)
    {
        Type type = node.GetType();
        if (!TracedFields.TryGetValue(type, out FieldInfo[] fields))
        {
            var collected = new List<FieldInfo>();
            for (Type current = type; current != null && current.Assembly == GameAssembly; current = current.BaseType)
                collected.AddRange(current.GetFields(BindingFlags.Instance | BindingFlags.Public
                    | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Where(field => IsValueField(field.FieldType)));
            TracedFields[type] = fields = collected.OrderBy(field => field.DeclaringType?.Name)
                .ThenBy(field => field.Name, StringComparer.Ordinal).ToArray();
        }
        foreach (FieldInfo field in fields)
            builder.Append(' ').Append(field.Name).Append('=').Append(Value(field.GetValue(node)));
    }

    private static bool IsValueField(Type type) => type.IsPrimitive || type.IsEnum || type == typeof(string)
        || type == typeof(StringName) || type == typeof(Vector2) || type == typeof(Vector2I)
        || type == typeof(Color) || type == typeof(Rect2) || type == typeof(Transform2D);

    private static string Value(object value) => value switch
    {
        null => "-",
        float number => F(number),
        double number => F((float)number),
        Vector2 vector => V(vector),
        Vector2I vector => $"{vector.X},{vector.Y}",
        Color color => C(color),
        Rect2 rect => $"{V(rect.Position)}:{V(rect.Size)}",
        Transform2D transform => $"{V(transform.X)}:{V(transform.Y)}:{V(transform.Origin)}",
        _ => Convert.ToString(value, CultureInfo.InvariantCulture),
    };

    private static string F(float value)
    {
        string text = value.ToString("F3", CultureInfo.InvariantCulture);
        return text == "-0.000" ? "0.000" : text;
    }

    private static string V(Vector2 value) => $"{F(value.X)},{F(value.Y)}";
    private static string C(Color value) => $"{F(value.R)},{F(value.G)},{F(value.B)},{F(value.A)}";

    private static string DescribeDifference(string expected, string actual)
    {
        string[] left = expected.Split('\n'), right = actual.Split('\n');
        var report = new StringBuilder();
        string currentCase = "";
        int shown = 0;
        for (int i = 0; i < Math.Max(left.Length, right.Length) && shown < 12; i++)
        {
            string a = i < left.Length ? left[i] : "<missing>", b = i < right.Length ? right[i] : "<missing>";
            if (a.StartsWith("case ", StringComparison.Ordinal)) currentCase = a;
            if (a == b) continue;
            report.Append($"  [{currentCase}] line {i + 1}\n    expected: {a}\n    actual:   {b}\n");
            shown++;
        }
        return report.ToString();
    }

    private static class Fnv
    {
        internal const ulong Offset = 14695981039346656037;
        private const ulong Prime = 1099511628211;

        internal static ulong Mix(ulong hash, string text)
        {
            foreach (char character in text)
            {
                hash ^= character;
                hash *= Prime;
            }
            return hash;
        }

        internal static string Short(ulong hash) => ((uint)(hash ^ (hash >> 32))).ToString("x8");
    }
}
