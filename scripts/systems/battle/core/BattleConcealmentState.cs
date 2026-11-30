using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using Godot;

internal enum BattleObservationKind { Unknown, LocatedInvisible, Visible }
internal enum BattleIlluminationKind { Unknown, Bright, Dim, Dark }
internal enum BattleSoundKind { Footstep, OrdinaryWeapon, ExplicitLoud }
internal readonly record struct BattleObservationClue(Vector2I Coord, int ObservedAtTu);
internal readonly record struct BattleObservationSenseSource(
    string SourceKey,
    StringName OwnerUnitId,
    int ExpiresAtTu,
    int Radius,
    bool SeeInvisible,
    bool IgnoreMagicalDarkness);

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
    internal IReadOnlyList<StringName> KnownCreatureTypeTags = Array.Empty<StringName>();
    internal bool DiscoveredHidden;
    internal int SearchLocatedUntilTu;
    internal Vector2I? LastKnownCoord;
    internal int LastKnownTu = -1;
    internal BattleFactionObservationState Clone()
    {
        var copy = (BattleFactionObservationState)MemberwiseClone();
        copy.KnownCreatureTypeTags = new List<StringName>(KnownCreatureTypeTags).AsReadOnly();
        return copy;
    }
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
    internal StringName CreatorUnitId = "";
    internal StringName SmokeGroupId = "";
    internal StringName SmokeSubgroupId = "";
    internal int ExpiresAtTu;
    internal List<Vector2I> Cells = new();
    internal BattleConcealmentField Clone() => new()
    {
        SourceKey = SourceKey, CreatorUnitId = CreatorUnitId,
        SmokeGroupId = SmokeGroupId, SmokeSubgroupId = SmokeSubgroupId,
        ExpiresAtTu = ExpiresAtTu, Cells = new(Cells),
    };
}

/// <summary>Battle-only state. Positions remain owned by unit geometry; observations are memories.</summary>
internal sealed class BattleConcealmentState : IBattleUnitStateComponent
{
    string IBattleUnitStateComponent.ComponentKey => "concealment_state";
    void IBattleUnitStateComponent.CloneForPreview(BattleUnitState targetUnit)
    {
        if (targetUnit != null)
            targetUnit.ConcealmentState = Clone();
    }
    void IBattleUnitStateComponent.ClearForBattleReset()
    {
        CurrentTu = 0;
        AcceptedActionSerial = 0;
        HideAttemptActionSerial = -1;
        Hidden = null;
        Invisible = null;
        HideTotal = 0;
        InvisibleSearchDc = 0;
        Observations.Clear();
        SoundSuppressions.Clear();
        PerceptionObscurities.Clear();
        ObservationSenses.Clear();
        SmokeFields.Clear();
        DarknessFields.Clear();
        IlluminationBindings = Array.Empty<EquipmentAbilityBindingDefinition>();
        FrozenIlluminationCells.Clear();
        FrozenObservationProjection = null;
    }
    object IBattleUnitStateComponent.CaptureMutationStableValue() => ToPlainSnapshot();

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
    internal List<BattleObservationSenseSource> ObservationSenses = new();
    internal List<BattleConcealmentField> SmokeFields = new();
    internal List<BattleConcealmentField> DarknessFields = new();
    internal IReadOnlyList<EquipmentAbilityBindingDefinition> IlluminationBindings = Array.Empty<EquipmentAbilityBindingDefinition>();
    internal Dictionary<Vector2I, BattleEquipmentIlluminationResult> FrozenIlluminationCells = new();
    // Detached observation views freeze faction knowledge before removing unknown observers.
    // Formal battle owners leave this null; it never grants or changes runtime discovery.
    internal FrozenDictionary<StringName, BattleObservationResult> FrozenObservationProjection;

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
            IlluminationBindings = IlluminationBindings,
            FrozenIlluminationCells = new(FrozenIlluminationCells),
            FrozenObservationProjection = FrozenObservationProjection,
        };
        foreach (var entry in Observations) copy.Observations.Add(entry.Key, entry.Value.Clone());
        foreach (var source in SoundSuppressions) copy.SoundSuppressions.Add(source.Clone());
        foreach (var source in PerceptionObscurities) copy.PerceptionObscurities.Add(source.Clone());
        copy.ObservationSenses.AddRange(ObservationSenses);
        foreach (var field in SmokeFields) copy.SmokeFields.Add(field.Clone());
        foreach (var field in DarknessFields) copy.DarknessFields.Add(field.Clone());
        return copy;
    }

    internal Dictionary<string, object> ToPlainSnapshot(
        IReadOnlyDictionary<StringName, BattleObservationResult> frozenProjection = null)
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
                ["creator_unit_id"] = field.CreatorUnitId,
                ["smoke_group_id"] = field.SmokeGroupId,
                ["smoke_subgroup_id"] = field.SmokeSubgroupId,
                ["cells"] = new List<Vector2I>(field.Cells),
            });
            return result;
        }
        static List<object> ObservationSenseValues(List<BattleObservationSenseSource> sources)
        {
            var result = new List<object>();
            foreach (var source in sources) result.Add(new Dictionary<string, object>
            {
                ["source_key"] = source.SourceKey,
                ["owner_unit_id"] = source.OwnerUnitId,
                ["expires_at_tu"] = source.ExpiresAtTu,
                ["radius"] = source.Radius,
                ["see_invisible"] = source.SeeInvisible,
                ["ignore_magical_darkness"] = source.IgnoreMagicalDarkness,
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
                ["known_creature_type_tags"] = new List<StringName>(memory.KnownCreatureTypeTags),
            });
        }
        Dictionary<string, object> frozen = null;
        frozenProjection ??= FrozenObservationProjection;
        if (frozenProjection != null)
        {
            frozen = new();
            var factions = new List<StringName>(frozenProjection.Keys);
            factions.Sort((a, b) => string.CompareOrdinal(a.ToString(), b.ToString()));
            foreach (var faction in factions)
            {
                var observation = frozenProjection[faction];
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
            ["observation_senses"] = ObservationSenseValues(ObservationSenses),
            ["smoke_fields"] = Fields(SmokeFields), ["darkness_fields"] = Fields(DarknessFields),
            ["frozen_observation_projection"] = frozen,
            ["illumination_binding_ids"] = IlluminationBindingIds(),
            ["frozen_illumination_cells"] = FrozenIlluminationSnapshot(),
        };
    }

    internal void AppendPreviewSignature(
        BattlePreviewSignatureWriter writer,
        IReadOnlyDictionary<StringName, BattleObservationResult> frozenProjection = null)
    {
        if (writer == null)
            return;

        writer.Append(CurrentTu);
        writer.Append(AcceptedActionSerial);
        writer.Append(HideAttemptActionSerial);
        AppendSource(writer, Hidden);
        AppendSource(writer, Invisible);
        writer.Append(HideTotal);
        writer.Append(InvisibleSearchDc);
        writer.AppendNameMap(Observations, static (w, value) =>
        {
            w.Append(value.DiscoveredHidden);
            w.Append(value.SearchLocatedUntilTu);
            AppendNullableCoord(w, value.LastKnownCoord);
            w.Append(value.LastKnownTu);
            w.AppendNames(value.KnownCreatureTypeTags);
        });
        AppendSources(writer, SoundSuppressions);
        AppendSources(writer, PerceptionObscurities);
        writer.BeginSequence();
        foreach (BattleObservationSenseSource source in ObservationSenses)
        {
            writer.Append(source.SourceKey);
            writer.Append(source.OwnerUnitId);
            writer.Append(source.ExpiresAtTu);
            writer.Append(source.Radius);
            writer.Append(source.SeeInvisible);
            writer.Append(source.IgnoreMagicalDarkness);
        }
        writer.EndSequence();
        AppendFields(writer, SmokeFields);
        AppendFields(writer, DarknessFields);

        writer.BeginSequence();
        if (IlluminationBindings.Count > 0)
            foreach (StringName bindingId in IlluminationBindingIds()) writer.Append(bindingId);
        writer.EndSequence();

        writer.BeginSequence();
        if (FrozenIlluminationCells.Count > 0)
        {
            var coords = new List<Vector2I>(FrozenIlluminationCells.Keys);
            coords.Sort(static (left, right) =>
                left.X != right.X ? left.X.CompareTo(right.X) : left.Y.CompareTo(right.Y));
            foreach (Vector2I coord in coords)
            {
                writer.Append(coord);
                BattleEquipmentIlluminationResult value = FrozenIlluminationCells[coord];
                writer.Append(value.IsBright);
                writer.Append(value.SuppressesMagicalDarkness);
                writer.Append(value.BrightExpiresAtTu);
                writer.Append(value.SuppressionExpiresAtTu);
            }
        }
        writer.EndSequence();

        // A detached projection is an observation override, not another source of
        // truth. Match ToPlainSnapshot's null-coalescing precedence exactly.
        frozenProjection ??= FrozenObservationProjection;
        if (frozenProjection == null)
        {
            writer.AppendNull();
            return;
        }
        writer.AppendNameMap(frozenProjection, static (w, value) =>
        {
            w.Append((int)value.Kind);
            AppendNullableCoord(w, value.LastKnownCoord);
            w.Append(value.LastKnownTu);
        });
    }

    private static void AppendSource(BattlePreviewSignatureWriter writer, BattleConcealmentSource source)
    {
        if (source == null)
        {
            writer.AppendNull();
            return;
        }
        writer.Append(source.SourceKey);
        writer.Append(source.ExpiresAtTu);
        writer.Append(source.Power);
        writer.Append(source.Radius);
        writer.Append(source.UntilNextAcceptedActionEnd);
        writer.Append(source.EndAfterActionSerial);
    }

    private static void AppendSources(BattlePreviewSignatureWriter writer, List<BattleConcealmentSource> sources)
    {
        writer.BeginSequence();
        foreach (BattleConcealmentSource source in sources)
            AppendSource(writer, source);
        writer.EndSequence();
    }

    private static void AppendFields(BattlePreviewSignatureWriter writer, List<BattleConcealmentField> fields)
    {
        writer.BeginSequence();
        foreach (BattleConcealmentField field in fields)
        {
            writer.Append(field.SourceKey);
            writer.Append(field.CreatorUnitId);
            writer.Append(field.SmokeGroupId);
            writer.Append(field.SmokeSubgroupId);
            writer.Append(field.ExpiresAtTu);
            writer.BeginSequence();
            foreach (Vector2I cell in field.Cells)
                writer.Append(cell);
            writer.EndSequence();
        }
        writer.EndSequence();
    }

    private static void AppendNullableCoord(BattlePreviewSignatureWriter writer, Vector2I? coord)
    {
        if (coord.HasValue)
            writer.Append(coord.Value);
        else
            writer.AppendNull();
    }

    private List<StringName> IlluminationBindingIds()
    {
        var ids = new List<StringName>();
        foreach (var binding in IlluminationBindings) ids.Add(binding.BindingId);
        ids.Sort((a, b) => string.CompareOrdinal(a.ToString(), b.ToString()));
        return ids;
    }

    private List<object> FrozenIlluminationSnapshot()
    {
        var result = new List<object>();
        var coords = new List<Vector2I>(FrozenIlluminationCells.Keys);
        coords.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
        foreach (var coord in coords)
        {
            var value = FrozenIlluminationCells[coord];
            result.Add(new Dictionary<string, object>
            {
                ["coord"] = coord, ["bright"] = value.IsBright, ["suppresses_magical_darkness"] = value.SuppressesMagicalDarkness,
                ["bright_expires_at_tu"] = value.BrightExpiresAtTu, ["suppression_expires_at_tu"] = value.SuppressionExpiresAtTu,
            });
        }
        return result;
    }
}
