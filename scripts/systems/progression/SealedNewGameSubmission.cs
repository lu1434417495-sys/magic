using System;
using System.Collections.Generic;
using Godot;

// Owned by the login flow, deliberately outside GameSession rollback state.
// Stores only immutable content references and plain snapshots, never Godot containers.
internal sealed class SealedNewGameSubmission
{
    internal bool IsPersisted { get; set; }
    internal CharacterCreationDraft Draft { get; set; }
    internal StartingBoonReceipt Receipt { get; set; }
    internal StartingBoonDefinition Boon { get; set; }
    internal string RewardDisplayName => Boon?.DisplayName ?? "";
    internal string RewardDescription => Boon?.Description ?? "";
    internal StringName WorldId { get; set; }
    internal StringName PresetId { get; set; }
    internal string PresetName { get; set; }
    internal string SaveId { get; set; }
    internal Dictionary<string, object> Baseline { get; set; }
    internal Dictionary<string, object> Prepared { get; set; }
    internal Dictionary<StringName, StringName> StartingSkills { get; } = new();
    private readonly Dictionary<StringName, int> _manaRolls = new();

    internal IRandomStartingManaPoolRoller ManaRoller(StringName memberId) =>
        new CachedManaRoller(this, memberId);

    private sealed class CachedManaRoller : IRandomStartingManaPoolRoller
    {
        private readonly SealedNewGameSubmission _owner;
        private readonly StringName _memberId;
        internal CachedManaRoller(SealedNewGameSubmission owner, StringName memberId)
        {
            _owner = owner;
            _memberId = memberId;
        }
        public int Roll()
        {
            if (!_owner._manaRolls.TryGetValue(_memberId, out int value))
            {
                value = new TrueRandomStartingManaPoolRoller().Roll();
                _owner._manaRolls.Add(_memberId, value);
            }
            return value;
        }
    }
}
