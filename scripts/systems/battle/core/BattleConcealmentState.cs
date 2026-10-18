using System;
using System.Collections.Generic;
using Godot;

internal enum BattleObservationKind { Unknown, LocatedInvisible, Visible }
internal enum BattleIlluminationKind { Unknown, Bright, Dim, Dark }
internal enum BattleSoundKind { Footstep, OrdinaryWeapon, ExplicitLoud }
internal readonly record struct BattleObservationClue(Vector2I Coord, int ObservedAtTu);

internal readonly record struct BattleConcealmentQualification(bool HiddenUndetected, bool Invisible)
{
    internal bool HasUnseenQualification => HiddenUndetected || Invisible;
}

internal readonly record struct BattleObservationResult(
    BattleObservationKind Kind, Vector2I? LastKnownCoord, int LastKnownTu)
{
    internal bool CanTarget => Kind != BattleObservationKind.Unknown;
    internal bool IsVisible => Kind == BattleObservationKind.Visible;
}

internal sealed class BattleFactionObservationState
{
    internal bool DiscoveredHidden;
    internal int SearchLocatedUntilTu;
    internal Vector2I? LastKnownCoord;
    internal int LastKnownTu = -1;
    internal BattleFactionObservationState Clone() => (BattleFactionObservationState)MemberwiseClone();
}

internal sealed class BattleConcealmentSource
{
    internal string SourceKey = "";
    internal int ExpiresAtTu;
    internal int Power;
    internal int Radius;
    internal bool UntilNextAcceptedActionEnd;
    internal int EndAfterActionSerial;
    internal BattleConcealmentSource Clone() => (BattleConcealmentSource)MemberwiseClone();
}

internal sealed class BattleConcealmentField
{
    internal string SourceKey = "";
    internal int ExpiresAtTu;
    internal List<Vector2I> Cells = new();
    internal BattleConcealmentField Clone() => new()
    { SourceKey = SourceKey, ExpiresAtTu = ExpiresAtTu, Cells = new(Cells) };
}

/// <summary>Battle-only state. Positions remain owned by unit geometry; observations are memories.</summary>
internal sealed class BattleConcealmentState
{
    internal int CurrentTu;
    internal int AcceptedActionSerial;
    internal int HideAttemptActionSerial = -1;
    internal BattleConcealmentSource Hidden;
    internal BattleConcealmentSource Invisible;
    internal int HideTotal;
    internal int InvisibleSearchDc;
    internal Dictionary<StringName, BattleFactionObservationState> Observations = new();
    internal List<BattleConcealmentSource> SoundSuppressions = new();
    internal List<BattleConcealmentSource> PerceptionObscurities = new();
    internal List<BattleConcealmentField> SmokeFields = new();
    internal List<BattleConcealmentField> DarknessFields = new();
    // Detached observation views freeze faction knowledge before removing unknown observers.
    // Formal battle owners leave this null; it never grants or changes runtime discovery.
    internal IReadOnlyDictionary<StringName, BattleObservationResult> FrozenObservationProjection;

    internal BattleFactionObservationState ForFaction(StringName faction)
    {
        if (!Observations.TryGetValue(faction, out var result))
            Observations[faction] = result = new();
        return result;
    }

    internal BattleConcealmentState Clone()
    {
        var copy = new BattleConcealmentState
        {
            CurrentTu = CurrentTu, AcceptedActionSerial = AcceptedActionSerial,
            HideAttemptActionSerial = HideAttemptActionSerial, HideTotal = HideTotal,
            InvisibleSearchDc = InvisibleSearchDc, Hidden = Hidden?.Clone(), Invisible = Invisible?.Clone(),
            FrozenObservationProjection = FrozenObservationProjection == null ? null
                : new Dictionary<StringName, BattleObservationResult>(FrozenObservationProjection),
        };
        foreach (var entry in Observations) copy.Observations.Add(entry.Key, entry.Value.Clone());
        foreach (var source in SoundSuppressions) copy.SoundSuppressions.Add(source.Clone());
        foreach (var source in PerceptionObscurities) copy.PerceptionObscurities.Add(source.Clone());
        foreach (var field in SmokeFields) copy.SmokeFields.Add(field.Clone());
        foreach (var field in DarknessFields) copy.DarknessFields.Add(field.Clone());
        return copy;
    }

    internal Dictionary<string, object> ToPlainSnapshot()
    {
        static object SourceValue(BattleConcealmentSource s) => s == null ? null : new Dictionary<string, object>
        {
            ["source_key"] = s.SourceKey, ["expires_at_tu"] = s.ExpiresAtTu, ["power"] = s.Power,
            ["radius"] = s.Radius, ["until_next_action_end"] = s.UntilNextAcceptedActionEnd,
            ["end_after_action_serial"] = s.EndAfterActionSerial,
        };
        static List<object> Sources(List<BattleConcealmentSource> sources)
        {
            var result = new List<object>();
            foreach (var source in sources) result.Add(SourceValue(source));
            return result;
        }
        static List<object> Fields(List<BattleConcealmentField> fields)
        {
            var result = new List<object>();
            foreach (var field in fields) result.Add(new Dictionary<string, object>
            {
                ["source_key"] = field.SourceKey, ["expires_at_tu"] = field.ExpiresAtTu,
                ["cells"] = new List<Vector2I>(field.Cells),
            });
            return result;
        }
        var observations = new Dictionary<string, object>();
        var keys = new List<StringName>(Observations.Keys);
        keys.Sort((a, b) => string.CompareOrdinal(a.ToString(), b.ToString()));
        foreach (var key in keys)
        {
            var memory = Observations[key];
            observations.Add(key.ToString(), new Dictionary<string, object>
            {
                ["discovered_hidden"] = memory.DiscoveredHidden,
                ["search_located_until_tu"] = memory.SearchLocatedUntilTu,
                ["last_known_coord"] = memory.LastKnownCoord,
                ["last_known_tu"] = memory.LastKnownTu,
            });
        }
        Dictionary<string, object> frozen = null;
        if (FrozenObservationProjection != null)
        {
            frozen = new();
            var factions = new List<StringName>(FrozenObservationProjection.Keys);
            factions.Sort((a, b) => string.CompareOrdinal(a.ToString(), b.ToString()));
            foreach (var faction in factions)
            {
                var observation = FrozenObservationProjection[faction];
                frozen.Add(faction.ToString(), new Dictionary<string, object>
                {
                    ["kind"] = (int)observation.Kind, ["last_known_coord"] = observation.LastKnownCoord,
                    ["last_known_tu"] = observation.LastKnownTu,
                });
            }
        }
        return new()
        {
            ["current_tu"] = CurrentTu, ["accepted_action_serial"] = AcceptedActionSerial,
            ["hide_attempt_action_serial"] = HideAttemptActionSerial, ["hide_total"] = HideTotal,
            ["invisible_search_dc"] = InvisibleSearchDc, ["hidden"] = SourceValue(Hidden),
            ["invisible"] = SourceValue(Invisible), ["observations"] = observations,
            ["sound_suppressions"] = Sources(SoundSuppressions), ["perception_obscurities"] = Sources(PerceptionObscurities),
            ["smoke_fields"] = Fields(SmokeFields), ["darkness_fields"] = Fields(DarknessFields),
            ["frozen_observation_projection"] = frozen,
        };
    }
}
