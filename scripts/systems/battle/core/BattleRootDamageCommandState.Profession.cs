using System.Collections.Generic;
using Godot;

internal sealed partial class BattleRootDamageCommandState
{
    private readonly HashSet<StringName> _professionDefenseRecipients = new();
    private readonly Dictionary<StringName, long> _professionDamageRecipients = new();
    private readonly Dictionary<StringName, long> _professionInitialDeathSequences = new();

    internal bool HasProfessionDefenseUse(StringName target) => _professionDefenseRecipients.Contains(target);
    internal void RecordProfessionDefenseUse(StringName target) => _professionDefenseRecipients.Add(target);
    internal IReadOnlyDictionary<StringName, long> ProfessionDamageRecipients => _professionDamageRecipients;

    internal void CaptureProfessionInitialDeathSequence(BattleUnitState unit) =>
        _professionInitialDeathSequences.TryAdd(unit.unit_id, unit.IsAlive() ? unit.ProfessionDeathSequence : -1);

    internal void RecordProfessionDirectHpLoss(BattleUnitState unit, long deathSequenceBeforeDamage)
    {
        long initial = _professionInitialDeathSequences.GetValueOrDefault(unit.unit_id, deathSequenceBeforeDamage);
        _professionDamageRecipients.TryAdd(unit.unit_id, initial);
    }

    private void CopyProfessionFactsTo(BattleRootDamageCommandState clone)
    {
        clone._professionDefenseRecipients.UnionWith(_professionDefenseRecipients);
        foreach (var pair in _professionDamageRecipients) clone._professionDamageRecipients.Add(pair.Key, pair.Value);
        foreach (var pair in _professionInitialDeathSequences) clone._professionInitialDeathSequences.Add(pair.Key, pair.Value);
    }

    private void AppendProfessionReservations(List<string> result)
    {
        foreach (var id in _professionDefenseRecipients) result.Add($"profession_defense::{id}");
        foreach (var pair in _professionDamageRecipients) result.Add($"profession_hp_loss::{pair.Key}::{pair.Value}");
        foreach (var pair in _professionInitialDeathSequences) result.Add($"profession_initial_death::{pair.Key}::{pair.Value}");
    }
}
