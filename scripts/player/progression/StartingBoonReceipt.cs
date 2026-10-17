using System;
using System.Collections.Generic;
using Godot;

internal sealed class StartingBoonReceipt
{
    private static readonly string[] PayloadFields =
    {
        "draw_id",
        "tier_id",
        "boon_id",
        "birth_luck_at_draw",
    };

    internal string DrawId { get; }
    internal StringName TierId { get; }
    internal StringName BoonId { get; }
    internal int BirthLuckAtDraw { get; }

    internal StartingBoonReceipt(
        string drawId,
        StringName tierId,
        StringName boonId,
        int birthLuckAtDraw
    )
    {
        string normalizedDrawId = (drawId ?? "").StripEdges();
        if (normalizedDrawId.Length == 0)
            throw new ArgumentException("Starting boon draw id must not be blank.", nameof(drawId));
        if (tierId == "" || tierId.ToString().StripEdges().Length == 0)
            throw new ArgumentException("Starting boon tier id must not be empty.", nameof(tierId));
        if (boonId == "" || boonId.ToString().StripEdges().Length == 0)
            throw new ArgumentException("Starting boon id must not be empty.", nameof(boonId));
        if (birthLuckAtDraw is < -6 or > 2)
            throw new ArgumentOutOfRangeException(
                nameof(birthLuckAtDraw),
                birthLuckAtDraw,
                "Starting boon birth luck must be between -6 and 2."
            );
        StringName resolvedTierId = StartingBoonRules.ResolveTierId(birthLuckAtDraw);
        if (resolvedTierId == "" || resolvedTierId != tierId)
        {
            throw new ArgumentException(
                $"Starting boon tier '{tierId}' does not match birth luck {birthLuckAtDraw}.",
                nameof(tierId)
            );
        }

        DrawId = normalizedDrawId;
        TierId = tierId;
        BoonId = boonId;
        BirthLuckAtDraw = birthLuckAtDraw;
    }

    internal Godot.Collections.Dictionary ToDictionary() =>
        new()
        {
            ["draw_id"] = DrawId,
            ["tier_id"] = (string)TierId,
            ["boon_id"] = (string)BoonId,
            ["birth_luck_at_draw"] = BirthLuckAtDraw,
        };

    internal Dictionary<string, object> BuildSaveSnapshotPlain() =>
        new(StringComparer.Ordinal)
        {
            ["draw_id"] = DrawId,
            ["tier_id"] = TierId.ToString(),
            ["boon_id"] = BoonId.ToString(),
            ["birth_luck_at_draw"] = BirthLuckAtDraw,
        };

    internal static bool TryFromPayload(
        object rawValue,
        out StartingBoonReceipt receipt,
        out string failureReason
    )
    {
        receipt = null;
        failureReason = "";
        if (rawValue == null)
            return true;

        Godot.Collections.Dictionary payload;
        if (rawValue is Variant variant)
        {
            if (variant.VariantType == Variant.Type.Nil)
                return true;
            if (variant.VariantType != Variant.Type.Dictionary)
            {
                failureReason = "starting_boon: expected null or a dictionary";
                return false;
            }
            payload = variant.AsGodotDictionary();
        }
        else if (rawValue is Godot.Collections.Dictionary dictionary)
        {
            payload = dictionary;
        }
        else
        {
            failureReason = "starting_boon: expected null or a dictionary";
            return false;
        }

        if (payload.Count == 0)
            return true;
        if (!HasExactFields(payload, PayloadFields))
        {
            failureReason = "starting_boon: field set does not match the current schema";
            return false;
        }
        if (!TryReadStrictString(payload, "draw_id", out string drawId))
        {
            failureReason = "starting_boon.draw_id: expected a string";
            return false;
        }
        if (!TryReadStringName(payload, "tier_id", out StringName tierId))
        {
            failureReason = "starting_boon.tier_id: expected a nonempty string name";
            return false;
        }
        if (!TryReadStringName(payload, "boon_id", out StringName boonId))
        {
            failureReason = "starting_boon.boon_id: expected a nonempty string name";
            return false;
        }
        if (!TryReadStrictInt(payload, "birth_luck_at_draw", out int birthLuckAtDraw))
        {
            failureReason = "starting_boon.birth_luck_at_draw: expected an int";
            return false;
        }

        try
        {
            receipt = new StartingBoonReceipt(drawId, tierId, boonId, birthLuckAtDraw);
            return true;
        }
        catch (ArgumentException exception)
        {
            failureReason = $"starting_boon: {exception.Message}";
            return false;
        }
    }

    private static bool HasExactFields(
        Godot.Collections.Dictionary payload,
        IReadOnlyCollection<string> expectedFields
    )
    {
        if (payload.Count != expectedFields.Count)
            return false;
        HashSet<string> remaining = new(expectedFields, StringComparer.Ordinal);
        foreach (Variant rawKey in payload.Keys)
        {
            if (!TryAsStringLike(rawKey, out string key) || !remaining.Remove(key))
                return false;
        }
        return remaining.Count == 0;
    }

    private static bool TryReadStrictString(
        Godot.Collections.Dictionary payload,
        string key,
        out string value
    )
    {
        value = "";
        if (!payload.ContainsKey(key))
            return false;
        object rawValue = payload[key];
        if (rawValue is Variant variant && variant.VariantType == Variant.Type.String)
            value = variant.AsString();
        else if (rawValue is string stringValue)
            value = stringValue;
        else
            return false;
        value = value.StripEdges();
        return value.Length > 0;
    }

    private static bool TryReadStringName(
        Godot.Collections.Dictionary payload,
        string key,
        out StringName value
    )
    {
        value = "";
        if (!payload.ContainsKey(key) || !TryAsStringLike(payload[key], out string rawText))
            return false;
        value = new StringName(rawText);
        return value != "";
    }

    private static bool TryReadStrictInt(
        Godot.Collections.Dictionary payload,
        string key,
        out int value
    )
    {
        value = 0;
        if (!payload.ContainsKey(key))
            return false;
        object rawValue = payload[key];
        if (rawValue is Variant variant && variant.VariantType == Variant.Type.Int)
        {
            value = variant.AsInt32();
            return true;
        }
        if (rawValue is int intValue)
        {
            value = intValue;
            return true;
        }
        return false;
    }

    private static bool TryAsStringLike(object rawValue, out string value)
    {
        if (rawValue is Variant variant)
        {
            if (variant.VariantType == Variant.Type.String)
            {
                value = variant.AsString();
                return true;
            }
            if (variant.VariantType == Variant.Type.StringName)
            {
                value = variant.AsStringName().ToString();
                return true;
            }
        }
        else if (rawValue is string stringValue)
        {
            value = stringValue;
            return true;
        }
        else if (rawValue is StringName stringName)
        {
            value = stringName.ToString();
            return true;
        }
        value = "";
        return false;
    }
}
