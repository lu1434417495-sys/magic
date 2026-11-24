using System;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_runtime_plain_projection_paths_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            foreach (bool minimizeStrings in new[] { false, true })
            {
                AssertNestedValuesAndOwnership(minimizeStrings);
                AssertEntrypoints(minimizeStrings);
                AssertFailurePathsAndCleanup(minimizeStrings);
                AssertRepeatedStringsAndIndependentCalls(minimizeStrings);
            }
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Runtime plain projection paths regression")); }
    }

    private void AssertNestedValuesAndOwnership(bool minimizeStrings)
    {
        var row = new Dictionary<string, object> {
            ["nil"] = null, ["bool"] = true, ["byte"] = (byte)2, ["short"] = (short)3,
            ["int"] = 4, ["long"] = 5L, ["float"] = 1.5f, ["double"] = 2.5,
            ["text"] = "hello", ["name"] = new StringName("named"), ["coord"] = new Vector2I(7, 8),
            ["variant"] = Variant.From(11),
            ["names"] = new Dictionary<StringName, object> {
                ["counts"] = new Dictionary<StringName, int> { ["amount"] = 17 }
            }
        };
        var source = new Dictionary<string, object> { ["rows"] = new List<object> { row } };
        LifecycleAuditSnapshot baseline = LifecycleAuditRegistry.Shared.CaptureSnapshot();
        using (var lease = RuntimePlainPayload.ProjectDictionaryLease(
            source, "plain-path-values", LifetimeDomain.Request, "root", minimizeStrings))
        {
            LifecycleAuditSnapshot active = LifecycleAuditRegistry.Shared.CaptureSnapshot();
            _test.Eq(active.ActiveOwnerCount, baseline.ActiveOwnerCount + 5, "root and all nested containers remain owned");
            _test.Eq(active.ActiveLeaseCount, baseline.ActiveLeaseCount + 1, "one request projection lease owns the graph");
            using GArray keys = (GArray)lease.Value.Keys;
            _test.Eq(keys[0].VariantType, minimizeStrings ? Variant.Type.StringName : Variant.Type.String,
                "string keys retain the selected projection type");
            using GArray rows = lease.Value["rows"].AsGodotArray();
            using GDictionary projected = rows[0].AsGodotDictionary();
            _test.Eq(projected.Count, row.Count, "all scalar and nested keys survive projection");
            _test.Eq(projected["nil"].VariantType, Variant.Type.Nil, "null remains Nil");
            _test.Eq(projected["bool"].AsBool(), true, "bool value survives");
            foreach (string key in new[] { "byte", "short", "int", "long", "variant" })
                _test.Eq(projected[key].VariantType, Variant.Type.Int, $"{key} retains Int type");
            _test.Eq(projected["float"].VariantType, Variant.Type.Float, "float retains Float type");
            _test.Eq(projected["double"].VariantType, Variant.Type.Float, "double retains Float type");
            _test.Eq(projected["text"].VariantType, minimizeStrings ? Variant.Type.StringName : Variant.Type.String,
                "string values retain the selected projection type");
            _test.Eq(projected["name"].VariantType, Variant.Type.StringName, "StringName remains StringName in both modes");
            _test.Eq(projected["coord"].VariantType, Variant.Type.Vector2I, "engine value retains Vector2I type");
            Dictionary<string, object> restored = RuntimePlainPayload.RestoreSaveDictionary(lease.Value, "root");
            var restoredRow = (Dictionary<string, object>)((List<object>)restored["rows"])[0];
            foreach (string key in new[] { "byte", "short", "int", "long" })
                _test.Eq((long)restoredRow[key], Convert.ToInt64(row[key]), $"{key} round trips without value changes");
            _test.Eq((long)restoredRow["variant"], 11L, "boxed primitive Variant round trips");
            _test.Eq((double)restoredRow["float"], 1.5, "float value round trips");
            _test.Eq((double)restoredRow["double"], 2.5, "double value round trips");
            _test.Eq((string)restoredRow["text"], "hello", "string value round trips");
            _test.Eq((string)restoredRow["name"], "named", "StringName restores as plain text");
            _test.Eq((Vector2I)restoredRow["coord"], new Vector2I(7, 8), "vector value round trips");
            var names = (Dictionary<string, object>)restoredRow["names"];
            _test.Eq((long)((Dictionary<string, object>)names["counts"])["amount"], 17L,
                "nested StringName map keys and values round trip");
            row["int"] = 99;
            _test.Eq(projected["int"].AsInt64(), 4L, "projection is detached from later plain mutations");
        }
        AssertBaseline(baseline, "successful nested projection");
    }

    private void AssertRepeatedStringsAndIndependentCalls(bool minimizeStrings)
    {
        LifecycleAuditSnapshot baseline = LifecycleAuditRegistry.Shared.CaptureSnapshot();
        using var borrowedName = new StringName("重複文字");
        using Variant borrowedVariant = Variant.From(borrowedName);
        var nested = new Dictionary<string, object>
        {
            ["重複文字"] = "重複文字",
            ["empty"] = "",
            ["borrowed_name"] = borrowedName,
            ["borrowed_variant"] = borrowedVariant,
            ["array"] = new List<object> { "重複文字", "", new Dictionary<string, object> { ["重複文字"] = "重複文字" } },
        };
        var source = new Dictionary<string, object> { ["重複文字"] = nested, ["again"] = "重複文字" };
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"magic-projection-{Guid.NewGuid():N}.dat");
        try
        {
            using (var first = RuntimePlainPayload.ProjectDictionaryLease(source, "repeat-first", LifetimeDomain.Request, "root", minimizeStrings))
            {
                using (var second = RuntimePlainPayload.ProjectDictionaryLease(source, "repeat-second", LifetimeDomain.Request, "root", minimizeStrings))
                {
                    using GDictionary secondNested = second.Value["重複文字"].AsGodotDictionary();
                    _test.Eq(secondNested["重複文字"].AsString(), "重複文字", "Repeated key and value survive an independent projection.");
                    secondNested["重複文字"] = "changed";
                    using GDictionary firstNested = first.Value["重複文字"].AsGodotDictionary();
                    _test.Eq(firstNested["重複文字"].AsString(), "重複文字", "Separate projections do not share mutable containers.");
                }
                using GDictionary projected = first.Value["重複文字"].AsGodotDictionary();
                _test.Eq(projected["empty"].AsString(), "", "Empty string survives projection.");
                _test.Eq(projected["borrowed_name"].AsString(), "重複文字", "Borrowed StringName remains readable.");
                _test.Eq(projected["borrowed_variant"].AsString(), "重複文字", "Borrowed Variant remains readable.");
                using GArray array = projected["array"].AsGodotArray();
                _test.Eq(array[0].AsString(), "重複文字", "Repeated value survives across array boundary.");
                _test.Eq(array[1].AsString(), "", "Empty array value survives.");
                using GDictionary leaf = array[2].AsGodotDictionary();
                _test.Eq(leaf["重複文字"].AsString(), "重複文字", "Repeated nested key and value survive.");
                using (FileAccess file = FileAccess.OpenCompressed(path, FileAccess.ModeFlags.Write, FileAccess.CompressionMode.Zstd))
                {
                    _test.True(file != null, "Projected payload can be opened for compressed writing.");
                    using Variant payload = Variant.From(first.Value);
                    file?.StoreVar(payload, false);
                }
            }
            _test.Eq(borrowedName.ToString(), "重複文字", "Disposing projections leaves borrowed StringName alive.");
            _test.Eq(borrowedVariant.AsString(), "重複文字", "Disposing projections leaves borrowed Variant alive.");
            using (FileAccess file = FileAccess.OpenCompressed(path, FileAccess.ModeFlags.Read, FileAccess.CompressionMode.Zstd))
            {
                _test.True(file != null, "Compressed payload reopens after projection disposal.");
                if (file != null)
                {
                    using Variant stored = file.GetVar(false);
                    _test.True(RuntimePlainPayload.TryRestoreSaveVariantDictionary(stored, "repeat-file", out var restored, out _), "Written Variant restores into plain data.");
                    if (restored.TryGetValue("重複文字", out object value) && value is Dictionary<string, object> row)
                    {
                        _test.Eq((string)row["重複文字"], "重複文字", "Disk roundtrip retains repeated non-ASCII key and value.");
                        _test.Eq((string)row["empty"], "", "Disk roundtrip retains empty string.");
                        var values = (List<object>)row["array"];
                        _test.Eq((string)values[0], "重複文字", "Disk roundtrip retains nested repeated values.");
                    }
                    else _test.Fail("Disk roundtrip should retain the nested dictionary.");
                }
            }
            AssertRejected(Wrap(new Dictionary<string, object> { ["bad"] = new object() }),
                "Plain projection does not support value type System.Object at root.rows[0].deep[1].bad.", minimizeStrings);
            using (var afterFailure = RuntimePlainPayload.ProjectDictionaryLease(source, "repeat-retry", LifetimeDomain.Request, "root", minimizeStrings))
                _test.Eq(afterFailure.Value["again"].AsString(), "重複文字", "A failed projection does not poison a later call.");
        }
        finally { if (System.IO.File.Exists(path)) System.IO.File.Delete(path); }
        AssertBaseline(baseline, "repeated strings and independent projections");
    }

    private void AssertEntrypoints(bool minimizeStrings)
    {
        LifecycleAuditSnapshot baseline = LifecycleAuditRegistry.Shared.CaptureSnapshot();
        var child = new Dictionary<string, object> { ["value"] = 9 };
        using (var lease = RuntimePlainPayload.ProjectArrayLease(
            new List<object> { child, "tail" }, "plain-path-array", LifetimeDomain.Request, "array", minimizeStrings))
        {
            using GDictionary projected = lease.Value[0].AsGodotDictionary();
            _test.Eq(projected["value"].AsInt64(), 9L, "array root projects nested dictionary");
        }
        using (var lease = RuntimePlainPayload.ProjectDictionaryArrayLease(
            new[] { child }, "plain-path-dictionaries", LifetimeDomain.Request, "array", minimizeStrings))
        {
            using GDictionary projected = lease.Value[0].AsGodotDictionary();
            _test.Eq(projected["value"].AsInt64(), 9L, "dictionary-array root projects values");
        }
        using (var lease = RuntimePlainPayload.ProjectDictionaryLease(
            new Dictionary<string, object>(), "plain-path-into", LifetimeDomain.Request, "root", minimizeStrings))
        {
            GArray array = RuntimePlainPayload.ProjectArrayInto(lease, new List<object> { child, 8 }, "root.extra", minimizeStrings);
            lease.Value["extra"] = array;
            GDictionary dictionary = RuntimePlainPayload.ProjectDictionaryInto(lease, child, "root.other", minimizeStrings);
            lease.Value["other"] = dictionary;
            _test.Eq(array[1].AsInt64(), 8L, "array-into root preserves primitives");
            _test.Eq(dictionary["value"].AsInt64(), 9L, "dictionary-into root preserves primitives");
        }
        AssertBaseline(baseline, "all projection entrypoints");
    }

    private void AssertFailurePathsAndCleanup(bool minimizeStrings)
    {
        AssertRejected(Wrap(new Dictionary<string, object> { ["bad"] = new object() }),
            "Plain projection does not support value type System.Object at root.rows[0].deep[1].bad.", minimizeStrings);
        AssertRejected(Wrap(new Dictionary<string, object> { [""] = 1 }),
            "Plain projection does not accept an empty dictionary key at root.rows[0].deep[1].", minimizeStrings);
        AssertRejected(Wrap(new Dictionary<StringName, object> { [""] = 1 }),
            "Plain projection does not accept an empty StringName dictionary key at root.rows[0].deep[1].", minimizeStrings);
        AssertRejected(Wrap(new Dictionary<StringName, int> { [""] = 1 }),
            "Plain projection does not accept an empty StringName dictionary key at root.rows[0].deep[1].", minimizeStrings);
        AssertRejected(Wrap(new Dictionary<StringName, object> { ["bad"] = new object() }),
            "Plain projection does not support value type System.Object at root.rows[0].deep[1].bad.", minimizeStrings);
        using var resource = new Resource();
        AssertRejected(Wrap(new Dictionary<string, object> { ["bad"] = Variant.From(resource) }),
            "Save payload does not accept Godot Object at root.rows[0].deep[1].bad.", minimizeStrings);
    }

    private static Dictionary<string, object> Wrap(object leaf) => new() {
        ["rows"] = new List<object> { new Dictionary<string, object> {
            ["deep"] = new List<object> { 1, leaf }
        } }
    };

    private void AssertRejected(Dictionary<string, object> source, string message, bool minimizeStrings)
    {
        LifecycleAuditSnapshot baseline = LifecycleAuditRegistry.Shared.CaptureSnapshot();
        try
        {
            using var lease = RuntimePlainPayload.ProjectDictionaryLease(
                source, "plain-path-rejection", LifetimeDomain.Request, "root", minimizeStrings);
            _test.Fail("Invalid nested payload must be rejected.");
        }
        catch (InvalidOperationException exception)
        {
            _test.Eq(exception.Message, message, "nested rejection retains its exact diagnostic path");
        }
        AssertBaseline(baseline, "failed nested projection");
    }

    private void AssertBaseline(LifecycleAuditSnapshot baseline, string label)
    {
        LifecycleAuditSnapshot after = LifecycleAuditRegistry.Shared.CaptureSnapshot();
        _test.Eq(after.ActiveOwnerCount, baseline.ActiveOwnerCount, $"{label}: owners return to baseline");
        _test.Eq(after.ActiveLeaseCount, baseline.ActiveLeaseCount, $"{label}: leases return to baseline");
        _test.Eq(after.ActiveScopeCount, baseline.ActiveScopeCount, $"{label}: scopes return to baseline");
        _test.Eq(after.ActiveContentBorrowerCount, baseline.ActiveContentBorrowerCount, $"{label}: borrowers return to baseline");
    }
}
