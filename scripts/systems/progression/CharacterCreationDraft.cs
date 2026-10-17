using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

/// <summary>
/// Plain, login-owned state for an in-progress character creation flow.
/// Godot collections are created only when projecting a sealed payload across the UI boundary.
/// </summary>
public sealed class CharacterCreationDraft
{
    public enum CreationPhase
    {
        Name,
        Attributes,
        Race,
        Age,
        IdentityOptions,
    }

    public sealed class Payload
    {
        public string DisplayName { get; }
        public int RerollCount { get; }
        public IReadOnlyDictionary<string, int> RawAttributes { get; }
        public string RaceId { get; }
        public string SubraceId { get; }
        public string OriginId { get; }
        public int AgeYears { get; }
        public string AgeStageId { get; }
        public string VersatilityPick { get; }

        internal Payload(CharacterCreationDraft draft)
        {
            DisplayName = draft.Name;
            RerollCount = draft.RerollCount;
            RawAttributes = new ReadOnlyDictionary<string, int>(
                new Dictionary<string, int>(draft.RawAttributes)
            );
            RaceId = draft.RaceId;
            SubraceId = draft.SubraceId;
            OriginId = draft.OriginId;
            AgeYears = draft.AgeYears;
            AgeStageId = draft.AgeStageId;
            VersatilityPick = draft.VersatilityPick;
        }

        public GDictionary ToDictionary()
        {
            var result = new GDictionary
            {
                ["display_name"] = DisplayName,
                ["reroll_count"] = RerollCount,
                ["race_id"] = new StringName(RaceId),
                ["subrace_id"] = new StringName(SubraceId),
                ["origin_id"] = new StringName(OriginId),
                ["age_years"] = AgeYears,
                ["versatility_pick"] = new StringName(VersatilityPick),
            };
            foreach (KeyValuePair<string, int> item in RawAttributes)
                result[item.Key] = item.Value;
            return result;
        }
    }

    private Payload _sealedPayload;
    private bool _consumed;

    public string Name { get; private set; } = "";
    public int RerollCount { get; private set; }
    public bool HasRolled { get; private set; }
    private readonly Dictionary<string, int> _rawAttributes = new();
    public IReadOnlyDictionary<string, int> RawAttributes =>
        new ReadOnlyDictionary<string, int>(_rawAttributes);
    public string RaceId { get; private set; } = "human";
    public string SubraceId { get; private set; } = "";
    public string OriginId { get; private set; } = "";
    public int AgeYears { get; private set; }
    public string AgeStageId { get; private set; } = "adult";
    public string VersatilityPick { get; private set; } = "strength";
    public CreationPhase Phase { get; private set; } = CreationPhase.Name;
    public bool IsSealed => _sealedPayload != null;
    public bool IsConsumed => _consumed;

    public void Update(
        string name,
        int rerollCount,
        bool hasRolled,
        IReadOnlyDictionary<string, int> rawAttributes,
        string raceId,
        string subraceId,
        string originId,
        int ageYears,
        string ageStageId,
        string versatilityPick,
        CreationPhase phase
    )
    {
        EnsureEditable();
        int normalizedRerollCount = Math.Max(0, rerollCount);
        if (normalizedRerollCount < RerollCount)
            throw new InvalidOperationException("Character creation reroll count cannot move backwards.");
        if (HasRolled && !hasRolled)
            throw new InvalidOperationException("A completed initial roll cannot be cleared.");
        Name = name ?? "";
        RerollCount = normalizedRerollCount;
        HasRolled |= hasRolled;
        _rawAttributes.Clear();
        if (rawAttributes != null)
        {
            foreach (KeyValuePair<string, int> item in rawAttributes)
                _rawAttributes[item.Key] = item.Value;
        }
        RaceId = raceId ?? "";
        SubraceId = subraceId ?? "";
        OriginId = originId ?? "";
        AgeYears = Math.Max(0, ageYears);
        AgeStageId = ageStageId ?? "";
        VersatilityPick = versatilityPick ?? "";
        Phase = phase;
    }

    public Payload Seal()
    {
        _sealedPayload ??= new Payload(this);
        return _sealedPayload;
    }

    public Payload Snapshot() => new(this);

    public void MarkConsumed()
    {
        if (!IsSealed)
            throw new InvalidOperationException("A character creation draft must be sealed before consumption.");
        _consumed = true;
    }

    private void EnsureEditable()
    {
        if (IsSealed)
            throw new InvalidOperationException("A sealed character creation draft cannot be changed.");
    }
}
