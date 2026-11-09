using System;
using System.Collections.Generic;
using Godot;

/// <summary>Battle-only state for one wearer, equipment set and resource pool.</summary>
internal sealed class BattleEquipmentResourceState
{
    internal int Amount { get; set; }
    internal bool Initialized { get; set; }
    internal int NextGainTu { get; set; }
    internal int FormEndsAtTu { get; set; }
    internal int CoolingEndsAtTu { get; set; }
    internal Dictionary<StringName, int> ActionCooldowns { get; } = new();

    internal bool IsFormActive(int nowTu) => FormEndsAtTu > nowTu;
    internal bool IsCooling(int nowTu) => CoolingEndsAtTu > nowTu;
    internal int NextActionTu(StringName actionId) => ActionCooldowns.TryGetValue(actionId, out int value) ? value : 0;

    internal void Initialize(int initialAmount, int capacity, bool eligible)
    {
        if (Initialized) return;
        Initialized = true;
        Amount = eligible ? Math.Clamp(initialAmount, 0, capacity) : 0;
    }

    internal int Gain(int amount, int capacity)
    {
        int gained = Math.Min(Math.Max(amount, 0), Math.Max(capacity - Amount, 0));
        Amount += gained;
        return gained;
    }

    internal bool TryGainFromDamage(int nowTu, int cooldownTu, int capacity, int gainAmount)
    {
        if (IsCooling(nowTu) || nowTu < NextGainTu || Gain(gainAmount, capacity) == 0) return false;
        NextGainTu = checked(nowTu + cooldownTu);
        return true;
    }

    internal bool CanSpend(int amount) => amount >= 0 && Amount >= amount;
    internal void Spend(int amount)
    {
        if (!CanSpend(amount)) throw new InvalidOperationException("Insufficient battle resource.");
        Amount -= amount;
    }

    internal void SetActionCooldown(StringName skillId, int nowTu, int durationTu) =>
        ActionCooldowns[skillId] = checked(nowTu + durationTu);

    internal bool TryStartForm(int nowTu, int durationTu)
    {
        if (IsFormActive(nowTu) || durationTu <= 0) return false;
        FormEndsAtTu = checked(nowTu + durationTu);
        return true;
    }

    internal bool EndForm(int nowTu, int coolingDurationTu)
    {
        if (FormEndsAtTu == 0) return false;
        FormEndsAtTu = 0;
        CoolingEndsAtTu = checked(nowTu + coolingDurationTu);
        return true;
    }

    internal void ClearAmount() => Amount = 0;

    // Resolve natural expiry at its own deadline even when the timeline jumps past it.
    internal void Advance(int nowTu, bool qualified, bool alive, bool formQualified, EquipmentBattleResourceProfileDefinition profile)
    {
        if (!qualified || !alive) ClearAmount();
        if (FormEndsAtTu == 0) return;
        if (FormEndsAtTu <= nowTu)
            EndForm(FormEndsAtTu, profile.CoolingDurationTu);
        else if (!qualified || !alive || !formQualified)
            EndForm(nowTu, profile.CoolingDurationTu);
    }

    internal BattleEquipmentResourceState Clone()
    {
        var copy = new BattleEquipmentResourceState
        {
            Amount = Amount,
            Initialized = Initialized,
            NextGainTu = NextGainTu,
            FormEndsAtTu = FormEndsAtTu,
            CoolingEndsAtTu = CoolingEndsAtTu,
        };
        foreach (var pair in ActionCooldowns) copy.ActionCooldowns.Add(pair.Key, pair.Value);
        return copy;
    }
}
