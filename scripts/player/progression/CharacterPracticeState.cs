#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

public sealed class CharacterPracticeState
{
    private static readonly BigInteger MaximumRecoveryWork = BigInteger.Pow(10, 15);

    public PracticeTrackState Mp { get; set; } = new();
    public PracticeTrackState Aura { get; set; } = new();
    public int NextFocusStep { get; set; }
    public int PostBattleWeaknessSteps { get; set; }
    public PracticeFocusState? Focus { get; set; }
    public Dictionary<StringName, PracticeMethodState> MethodStates { get; private set; } = new();
    public HashSet<StringName> ComprehendedAffixIds { get; private set; } = new();

    public PracticeMethodState GetOrCreateMethodState(StringName methodId)
    {
        if (methodId == "")
            throw new ArgumentException("Method id is required.", nameof(methodId));
        if (!MethodStates.TryGetValue(methodId, out PracticeMethodState? state) || state == null)
        {
            state = new PracticeMethodState { MethodId = methodId };
            MethodStates[methodId] = state;
        }
        return state;
    }

    public CharacterPracticeState DuplicateState()
    {
        var copy = new CharacterPracticeState
        {
            Mp = Mp.DuplicateState(),
            Aura = Aura.DuplicateState(),
            NextFocusStep = NextFocusStep,
            PostBattleWeaknessSteps = PostBattleWeaknessSteps,
            Focus = Focus?.DuplicateState(),
        };
        foreach (var pair in MethodStates)
            copy.MethodStates[pair.Key] = pair.Value.DuplicateState();
        foreach (StringName affixId in ComprehendedAffixIds)
            copy.ComprehendedAffixIds.Add(affixId);
        return copy;
    }

    public GDictionary ToDictionary()
    {
        Validate();
        var methodDict = new GDictionary();
        foreach (string key in SortedStringNames(MethodStates.Keys))
        {
            var id = new StringName(key);
            methodDict[key] = MethodStates[id].ToDictionary();
        }
        var comprehended = new GArray();
        foreach (string affix in SortedStringNames(ComprehendedAffixIds))
            comprehended.Add(affix);

        var payload = new GDictionary
        {
            ["mp"] = Mp.ToDictionary(),
            ["aura"] = Aura.ToDictionary(),
            ["next_focus_step"] = NextFocusStep,
            ["post_battle_weakness_steps"] = PostBattleWeaknessSteps,
            ["method_states"] = methodDict,
            ["comprehended_affix_ids"] = comprehended,
        };
        payload["focus"] = Focus == null ? default(Variant) : Focus.ToDictionary();
        return payload;
    }

    public Dictionary<string, object> BuildPlainSnapshot()
    {
        Validate();
        var methodsPlain = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (string key in SortedStringNames(MethodStates.Keys))
            methodsPlain[key] = MethodStates[new StringName(key)].BuildPlainSnapshot();

        var comprehendedPlain = SortedStringNames(ComprehendedAffixIds);
        return new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["mp"] = Mp.BuildPlainSnapshot(),
            ["aura"] = Aura.BuildPlainSnapshot(),
            ["next_focus_step"] = NextFocusStep,
            ["post_battle_weakness_steps"] = PostBattleWeaknessSteps,
            ["method_states"] = methodsPlain,
            ["comprehended_affix_ids"] = comprehendedPlain,
            ["focus"] = Focus?.BuildPlainSnapshot()!,
        };
    }

    public static CharacterPracticeState? FromDictionary(
        GDictionary payload,
        out string reason
    )
    {
        reason = string.Empty;
        if (payload == null)
            return Fail<CharacterPracticeState>("practice_state payload is required", out reason);
        string[] fields =
        [
            "mp", "aura", "next_focus_step", "post_battle_weakness_steps",
            "method_states", "comprehended_affix_ids", "focus",
        ];
        if (!HasExactFields(payload, fields, out reason))
            return null;

        if (!TryGetDictionary(payload, "mp", out GDictionary mpPayload, out reason)
            || !TryGetDictionary(payload, "aura", out GDictionary auraPayload, out reason)
            || !TryGetInt(payload, "next_focus_step", out int nextFocusStep, out reason)
            || !TryGetInt(payload, "post_battle_weakness_steps", out int weaknessSteps, out reason)
            || !TryGetDictionary(payload, "method_states", out GDictionary methodsPayload, out reason)
            || !TryGetArray(payload, "comprehended_affix_ids", out GArray comprehendedPayload, out reason))
            return null;

        PracticeTrackState? mp = PracticeTrackState.FromDictionary(mpPayload, out reason);
        if (mp == null) return null;
        PracticeTrackState? aura = PracticeTrackState.FromDictionary(auraPayload, out reason);
        if (aura == null) return null;

        var parsedMethods = new Dictionary<StringName, PracticeMethodState>();
        foreach (Variant rawKey in methodsPayload.Keys)
        {
            if (rawKey.VariantType != Variant.Type.String)
                return Fail<CharacterPracticeState>("practice_state.method_states keys must be strings", out reason);
            string keyText = rawKey.AsString();
            if (string.IsNullOrEmpty(keyText))
                return Fail<CharacterPracticeState>("practice_state.method_states key cannot be empty", out reason);
            Variant entryVar = methodsPayload[rawKey];
            if (entryVar.VariantType != Variant.Type.Dictionary)
                return Fail<CharacterPracticeState>($"practice_state.method_states.{keyText} must be a dictionary", out reason);
            PracticeMethodState? methodState = PracticeMethodState.FromDictionary(entryVar.AsGodotDictionary(), out reason);
            if (methodState == null)
                return null;
            if (methodState.MethodId != keyText || !parsedMethods.TryAdd(methodState.MethodId, methodState))
                return Fail<CharacterPracticeState>($"practice_state.method_states key mismatch for '{keyText}'", out reason);
        }

        var parsedComprehended = new HashSet<StringName>();
        foreach (Variant rawAffix in comprehendedPayload)
        {
            if (rawAffix.VariantType != Variant.Type.String)
                return Fail<CharacterPracticeState>("comprehended_affix_ids items must be strings", out reason);
            string affixText = rawAffix.AsString();
            var affixName = new StringName(affixText);
            if (string.IsNullOrEmpty(affixText)
                || !PracticeAffixDefinition.TryResolveKind(affixName, out _)
                || !parsedComprehended.Add(affixName))
            {
                return Fail<CharacterPracticeState>($"invalid or duplicate comprehended affix '{affixText}'", out reason);
            }
        }

        Variant focusValue = GetValue(payload, "focus");
        PracticeFocusState? focus = null;
        if (focusValue.VariantType != Variant.Type.Nil)
        {
            if (focusValue.VariantType != Variant.Type.Dictionary)
                return Fail<CharacterPracticeState>("practice_state.focus must be a dictionary or nil", out reason);
            focus = PracticeFocusState.FromDictionary(focusValue.AsGodotDictionary(), out reason);
            if (focus == null)
                return null;
        }

        var result = new CharacterPracticeState
        {
            Mp = mp,
            Aura = aura,
            NextFocusStep = nextFocusStep,
            PostBattleWeaknessSteps = weaknessSteps,
            Focus = focus,
            MethodStates = parsedMethods,
            ComprehendedAffixIds = parsedComprehended,
        };
        return TryValidate(result, out reason) ? result : null;
    }

    private void Validate()
    {
        if (!TryValidate(this, out string reason))
            throw new InvalidOperationException(reason);
    }

    private static bool TryValidate(CharacterPracticeState state, out string reason)
    {
        reason = string.Empty;
        if (state.Mp == null || state.Aura == null || state.MethodStates == null || state.ComprehendedAffixIds == null)
        {
            reason = "practice_state members are required";
            return false;
        }
        if (state.NextFocusStep < 0 || state.PostBattleWeaknessSteps < 0)
        {
            reason = "practice_state step counters must be non-negative";
            return false;
        }
        foreach (StringName affixId in state.ComprehendedAffixIds)
        {
            if (affixId == "" || !PracticeAffixDefinition.TryResolveKind(affixId, out _))
            {
                reason = $"practice_state.comprehended_affix_ids contains unknown id '{affixId}'";
                return false;
            }
        }
        foreach (var (key, methodState) in state.MethodStates)
        {
            if (key == "" || methodState == null || methodState.MethodId != key
                || !methodState.TryValidate($"practice_state.method_states.{key}", out reason))
            {
                if (reason.Length == 0)
                    reason = $"practice_state.method_states has an invalid key or state for '{key}'";
                return false;
            }
            for (int slot = 1; slot < PracticeMethodState.MaxSlotCount; slot++)
            {
                StringName affixId = methodState.GetCustomSlotAffix(slot);
                if (affixId != "" && !state.ComprehendedAffixIds.Contains(affixId))
                {
                    reason = $"practice_state.method_states.{key} references an uncomprehended affix '{affixId}'";
                    return false;
                }
            }
        }
        if ((state.Mp.ActiveMethodId != "" && !state.MethodStates.ContainsKey(state.Mp.ActiveMethodId))
            || (state.Aura.ActiveMethodId != "" && !state.MethodStates.ContainsKey(state.Aura.ActiveMethodId))
            || (state.Mp.ActiveMethodId != "" && state.Mp.ActiveMethodId == state.Aura.ActiveMethodId))
        {
            reason = "practice_state has invalid active method references";
            return false;
        }
        return state.Mp.TryValidate("practice_state.mp", out reason)
            && state.Aura.TryValidate("practice_state.aura", out reason)
            && (state.Focus == null || state.Focus.TryValidate(out reason));
    }

    private static List<string> SortedStringNames(IEnumerable<StringName> source)
    {
        var list = new List<string>();
        foreach (StringName item in source)
            list.Add(item.ToString());
        list.Sort(StringComparer.Ordinal);
        return list;
    }

    internal static bool HasExactFields(
        GDictionary payload,
        IReadOnlyCollection<string> allowedFields,
        out string reason
    )
    {
        reason = string.Empty;
        var allowed = new HashSet<string>(allowedFields, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Variant rawKey in payload.Keys)
        {
            if (rawKey.VariantType != Variant.Type.String)
            {
                reason = "dictionary field names must be strings";
                return false;
            }
            string key = rawKey.AsString();
            if (!seen.Add(key))
            {
                reason = $"duplicate field '{key}'";
                return false;
            }
            if (!allowed.Contains(key))
            {
                reason = $"unknown field '{key}'";
                return false;
            }
        }
        foreach (string field in allowed)
        {
            if (!seen.Contains(field))
            {
                reason = $"missing required field '{field}'";
                return false;
            }
        }
        return true;
    }

    internal static bool TryGetDictionary(GDictionary payload, string key, out GDictionary value, out string reason)
    {
        Variant raw = GetValue(payload, key);
        if (raw.VariantType != Variant.Type.Dictionary)
        {
            value = new GDictionary();
            reason = $"{key} must be a dictionary";
            return false;
        }
        value = raw.AsGodotDictionary();
        reason = string.Empty;
        return true;
    }

    internal static bool TryGetArray(GDictionary payload, string key, out GArray value, out string reason)
    {
        Variant raw = GetValue(payload, key);
        if (raw.VariantType != Variant.Type.Array)
        {
            value = new GArray();
            reason = $"{key} must be an array";
            return false;
        }
        value = raw.AsGodotArray();
        reason = string.Empty;
        return true;
    }

    internal static bool TryGetInt(GDictionary payload, string key, out int value, out string reason)
    {
        Variant raw = GetValue(payload, key);
        if (raw.VariantType != Variant.Type.Int)
        {
            value = 0;
            reason = $"{key} must be an int";
            return false;
        }
        long rawValue = raw.AsInt64();
        if (rawValue < int.MinValue || rawValue > int.MaxValue)
        {
            value = 0;
            reason = $"{key} is outside Int32 range";
            return false;
        }
        value = (int)rawValue;
        reason = string.Empty;
        return true;
    }

    internal static bool TryGetBool(GDictionary payload, string key, out bool value, out string reason)
    {
        Variant raw = GetValue(payload, key);
        if (raw.VariantType != Variant.Type.Bool)
        {
            value = false;
            reason = $"{key} must be a bool";
            return false;
        }
        value = raw.AsBool();
        reason = string.Empty;
        return true;
    }

    internal static bool TryGetString(GDictionary payload, string key, out string value, out string reason)
    {
        Variant raw = GetValue(payload, key);
        if (raw.VariantType != Variant.Type.String)
        {
            value = string.Empty;
            reason = $"{key} must be a string";
            return false;
        }
        value = raw.AsString();
        reason = string.Empty;
        return true;
    }

    internal static bool TryGetBigInteger(GDictionary payload, string key, out BigInteger value, out string reason)
    {
        if (!TryGetString(payload, key, out string text, out reason))
        {
            value = BigInteger.Zero;
            return false;
        }
        return TryParseBigInteger(text, key, out value, out reason);
    }

    internal static bool TryParseBigInteger(string text, string field, out BigInteger value, out string reason)
    {
        value = BigInteger.Zero;
        if (text.Length is < 1 or > 64 || (text.Length > 1 && text[0] == '0'))
        {
            reason = $"{field} must be a canonical non-negative decimal string of at most 64 digits";
            return false;
        }
        for (int index = 0; index < text.Length; index++)
        {
            if (text[index] is < '0' or > '9')
            {
                reason = $"{field} must be a canonical non-negative decimal string of at most 64 digits";
                return false;
            }
        }
        if (!BigInteger.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value))
        {
            reason = $"{field} is not a valid BigInteger";
            return false;
        }
        reason = string.Empty;
        return true;
    }

    internal static Variant GetValue(GDictionary payload, string key) => payload[key];

    internal static T? Fail<T>(string failure, out string reason) where T : class
    {
        reason = failure;
        return null;
    }

    internal static string BigIntegerString(BigInteger value) =>
        value.ToString(CultureInfo.InvariantCulture);

    internal static BigInteger RecoveryLimit => MaximumRecoveryWork;
}

public sealed class PracticeMethodState
{
    public const int MaxSlotCount = 4;

    public StringName MethodId { get; set; } = "";
    public int MasteryCentipointRemainder { get; set; }
    private readonly StringName[] _customSlotAffixIds = ["", "", "", ""];

    public StringName GetCustomSlotAffix(int slotIndex) =>
        slotIndex is >= 0 and < MaxSlotCount ? _customSlotAffixIds[slotIndex] : "";

    public void SetCustomSlotAffix(int slotIndex, StringName affixId)
    {
        if (slotIndex is <= 0 or >= MaxSlotCount)
            throw new ArgumentOutOfRangeException(nameof(slotIndex));
        _customSlotAffixIds[slotIndex] = affixId ?? "";
    }

    internal StringName ResolveSlotAffix(PracticeMethodDefinition method, int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= method.DefaultSlotAffixIds.Count)
            return "";
        if (slotIndex == 0)
            return method.DefaultSlotAffixIds[0];
        StringName custom = _customSlotAffixIds[slotIndex];
        return custom != "" ? custom : method.DefaultSlotAffixIds[slotIndex];
    }

    public PracticeMethodState DuplicateState()
    {
        var copy = new PracticeMethodState
        {
            MethodId = MethodId,
            MasteryCentipointRemainder = MasteryCentipointRemainder,
        };
        for (int i = 0; i < MaxSlotCount; i++)
            copy._customSlotAffixIds[i] = _customSlotAffixIds[i];
        return copy;
    }

    public GDictionary ToDictionary()
    {
        if (!TryValidate("practice_method_state", out string reason))
            throw new InvalidOperationException(reason);
        var slots = new GArray();
        for (int i = 0; i < MaxSlotCount; i++)
            slots.Add(_customSlotAffixIds[i].ToString());
        return new GDictionary
        {
            ["method_id"] = MethodId.ToString(),
            ["mastery_centipoint_remainder"] = MasteryCentipointRemainder,
            ["custom_slot_affix_ids"] = slots,
        };
    }

    public Dictionary<string, object> BuildPlainSnapshot()
    {
        if (!TryValidate("practice_method_state", out string reason))
            throw new InvalidOperationException(reason);
        var slots = new List<string>(MaxSlotCount);
        for (int i = 0; i < MaxSlotCount; i++)
            slots.Add(_customSlotAffixIds[i].ToString());
        return new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["method_id"] = MethodId.ToString(),
            ["mastery_centipoint_remainder"] = MasteryCentipointRemainder,
            ["custom_slot_affix_ids"] = slots,
        };
    }

    public static PracticeMethodState? FromDictionary(GDictionary payload, out string reason)
    {
        reason = string.Empty;
        if (payload == null)
            return CharacterPracticeState.Fail<PracticeMethodState>("method state payload is required", out reason);
        string[] fields = ["method_id", "mastery_centipoint_remainder", "custom_slot_affix_ids"];
        if (!CharacterPracticeState.HasExactFields(payload, fields, out reason))
            return null;
        if (!CharacterPracticeState.TryGetString(payload, "method_id", out string methodId, out reason)
            || !CharacterPracticeState.TryGetInt(payload, "mastery_centipoint_remainder", out int remainder, out reason)
            || !CharacterPracticeState.TryGetArray(payload, "custom_slot_affix_ids", out GArray slotsArray, out reason))
            return null;
        if (slotsArray.Count != MaxSlotCount)
            return CharacterPracticeState.Fail<PracticeMethodState>("custom_slot_affix_ids must contain 4 entries", out reason);

        var result = new PracticeMethodState
        {
            MethodId = new StringName(methodId),
            MasteryCentipointRemainder = remainder,
        };
        for (int i = 0; i < MaxSlotCount; i++)
        {
            Variant item = slotsArray[i];
            if (item.VariantType != Variant.Type.String)
                return CharacterPracticeState.Fail<PracticeMethodState>("custom_slot_affix_ids entries must be strings", out reason);
            result._customSlotAffixIds[i] = new StringName(item.AsString());
        }
        return result.TryValidate("practice_method_state", out reason) ? result : null;
    }

    internal bool TryValidate(string path, out string reason)
    {
        reason = string.Empty;
        if (MethodId == "" || MasteryCentipointRemainder is < 0 or > 99)
        {
            reason = $"{path} has invalid method_id or remainder";
            return false;
        }
        if (_customSlotAffixIds[0] != "")
        {
            reason = $"{path}.custom_slot_affix_ids[0] must remain empty (locked signature slot)";
            return false;
        }
        var seenOverrides = new HashSet<StringName>();
        for (int i = 1; i < MaxSlotCount; i++)
        {
            StringName id = _customSlotAffixIds[i];
            if (id == "") continue;
            if (!PracticeAffixDefinition.TryResolveKind(id, out _) || !seenOverrides.Add(id))
            {
                reason = $"{path}.custom_slot_affix_ids has unknown or duplicate affix '{id}'";
                return false;
            }
        }
        return true;
    }
}

public sealed class PracticeTrackState
{
    public StringName ActiveMethodId { get; set; } = "";
    public int AttunementRemainingSteps { get; set; }
    public int LastSettledWorldStep { get; set; }
    public bool SeedGranted { get; set; }
    public int PricingThreshold { get; set; }
    public int PricingCurveFlags { get; set; }
    public BigInteger InvestedWork { get; set; }
    public int WorkStepRemainder { get; set; }
    public BigInteger RecoveryWork { get; set; }
    public int RecoveryStepRemainder { get; set; }
    public int TemperDayIndex { get; set; } = -1;
    public int TemperCountToday { get; set; }

    public PracticeTrackState DuplicateState() => new()
    {
        ActiveMethodId = ActiveMethodId,
        AttunementRemainingSteps = AttunementRemainingSteps,
        LastSettledWorldStep = LastSettledWorldStep,
        SeedGranted = SeedGranted,
        PricingThreshold = PricingThreshold,
        PricingCurveFlags = PricingCurveFlags,
        InvestedWork = InvestedWork,
        WorkStepRemainder = WorkStepRemainder,
        RecoveryWork = RecoveryWork,
        RecoveryStepRemainder = RecoveryStepRemainder,
        TemperDayIndex = TemperDayIndex,
        TemperCountToday = TemperCountToday,
    };

    public GDictionary ToDictionary()
    {
        Validate();
        return new GDictionary
        {
            ["active_method_id"] = ActiveMethodId.ToString(),
            ["attunement_remaining_steps"] = AttunementRemainingSteps,
            ["last_settled_world_step"] = LastSettledWorldStep,
            ["seed_granted"] = SeedGranted,
            ["pricing_threshold"] = PricingThreshold,
            ["pricing_curve_flags"] = PricingCurveFlags,
            ["invested_work"] = CharacterPracticeState.BigIntegerString(InvestedWork),
            ["work_step_remainder"] = WorkStepRemainder,
            ["recovery_work"] = CharacterPracticeState.BigIntegerString(RecoveryWork),
            ["recovery_step_remainder"] = RecoveryStepRemainder,
            ["temper_day_index"] = TemperDayIndex,
            ["temper_count_today"] = TemperCountToday,
        };
    }

    public Dictionary<string, object> BuildPlainSnapshot()
    {
        Validate();
        return new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["active_method_id"] = ActiveMethodId.ToString(),
            ["attunement_remaining_steps"] = AttunementRemainingSteps,
            ["last_settled_world_step"] = LastSettledWorldStep,
            ["seed_granted"] = SeedGranted,
            ["pricing_threshold"] = PricingThreshold,
            ["pricing_curve_flags"] = PricingCurveFlags,
            ["invested_work"] = CharacterPracticeState.BigIntegerString(InvestedWork),
            ["work_step_remainder"] = WorkStepRemainder,
            ["recovery_work"] = CharacterPracticeState.BigIntegerString(RecoveryWork),
            ["recovery_step_remainder"] = RecoveryStepRemainder,
            ["temper_day_index"] = TemperDayIndex,
            ["temper_count_today"] = TemperCountToday,
        };
    }

    public static PracticeTrackState? FromDictionary(GDictionary payload, out string reason)
    {
        reason = string.Empty;
        if (payload == null)
            return CharacterPracticeState.Fail<PracticeTrackState>("practice track payload is required", out reason);
        string[] fields =
        [
            "active_method_id", "attunement_remaining_steps",
            "last_settled_world_step", "seed_granted", "pricing_threshold", "pricing_curve_flags",
            "invested_work", "work_step_remainder", "recovery_work", "recovery_step_remainder",
            "temper_day_index", "temper_count_today",
        ];
        if (!CharacterPracticeState.HasExactFields(payload, fields, out reason))
            return null;
        if (!CharacterPracticeState.TryGetString(payload, "active_method_id", out string activeMethodId, out reason)
            || !CharacterPracticeState.TryGetInt(payload, "attunement_remaining_steps", out int attunementSteps, out reason)
            || !CharacterPracticeState.TryGetInt(payload, "last_settled_world_step", out int lastSettled, out reason)
            || !CharacterPracticeState.TryGetInt(payload, "pricing_curve_flags", out int flags, out reason)
            || !CharacterPracticeState.TryGetInt(payload, "temper_day_index", out int temperDay, out reason)
            || !CharacterPracticeState.TryGetInt(payload, "temper_count_today", out int temperCount, out reason)
            || !CharacterPracticeState.TryGetBool(payload, "seed_granted", out bool seedGranted, out reason)
            || !CharacterPracticeState.TryGetInt(payload, "pricing_threshold", out int threshold, out reason)
            || !CharacterPracticeState.TryGetBigInteger(payload, "invested_work", out BigInteger invested, out reason)
            || !CharacterPracticeState.TryGetInt(payload, "work_step_remainder", out int workRemainder, out reason)
            || !CharacterPracticeState.TryGetBigInteger(payload, "recovery_work", out BigInteger recovery, out reason)
            || !CharacterPracticeState.TryGetInt(payload, "recovery_step_remainder", out int recoveryRemainder, out reason))
            return null;
        var result = new PracticeTrackState
        {
            ActiveMethodId = new StringName(activeMethodId),
            AttunementRemainingSteps = attunementSteps,
            PricingCurveFlags = flags,
            TemperDayIndex = temperDay,
            TemperCountToday = temperCount,
            LastSettledWorldStep = lastSettled,
            SeedGranted = seedGranted,
            PricingThreshold = threshold,
            InvestedWork = invested,
            WorkStepRemainder = workRemainder,
            RecoveryWork = recovery,
            RecoveryStepRemainder = recoveryRemainder,
        };
        return result.TryValidate("practice_track", out reason) ? result : null;
    }

    internal bool TryValidate(string path, out string reason)
    {
        reason = string.Empty;
        if (AttunementRemainingSteps < 0
            || (ActiveMethodId == "" && AttunementRemainingSteps != 0)
            || !PracticeCurveFlagsRules.IsValid(PricingCurveFlags)
            || TemperDayIndex < -1 || TemperCountToday < 0
            || (TemperDayIndex == -1 && TemperCountToday != 0)
            || LastSettledWorldStep < 0 || PricingThreshold < 0 || InvestedWork < BigInteger.Zero
            || WorkStepRemainder is < 0 or > 14 || RecoveryWork < BigInteger.Zero
            || RecoveryWork >= CharacterPracticeState.RecoveryLimit
            || RecoveryStepRemainder is < 0 or > 14)
        {
            reason = $"{path} has a value outside its allowed range";
            return false;
        }
        if (PricingThreshold == 0 && InvestedWork != BigInteger.Zero)
        {
            reason = $"{path}.pricing_threshold may be zero only when invested_work is zero";
            return false;
        }
        if (CharacterPracticeState.BigIntegerString(InvestedWork).Length > 64
            || CharacterPracticeState.BigIntegerString(RecoveryWork).Length > 64)
        {
            reason = $"{path} BigInteger value exceeds 64 digits";
            return false;
        }
        return true;
    }

    private void Validate()
    {
        if (!TryValidate("practice_track", out string reason))
            throw new InvalidOperationException(reason);
    }
}

public enum PracticeFocusStatus
{
    Running,
    Completed,
    Cancelled,
}

public sealed class PracticeFocusState
{
    public string FocusId { get; set; } = string.Empty;
    public StringName SkillId { get; set; } = string.Empty;
    public PracticeGrowthResource Resource { get; set; }
    public int StartStep { get; set; }
    public int CompletesStep { get; set; }
    public PracticeFocusStatus Status { get; set; }
    public bool PayoutApplied { get; set; }
    public int Threshold { get; set; }
    public int PricingCurveFlags { get; set; }
    public int MasteryCentipoints { get; set; }
    public BigInteger DailyWork { get; set; }
    public BigInteger DailyRecovery { get; set; }

    public PracticeFocusState DuplicateState() => new()
    {
        FocusId = FocusId,
        SkillId = SkillId,
        Resource = Resource,
        StartStep = StartStep,
        CompletesStep = CompletesStep,
        Status = Status,
        PayoutApplied = PayoutApplied,
        Threshold = Threshold,
        PricingCurveFlags = PricingCurveFlags,
        MasteryCentipoints = MasteryCentipoints,
        DailyWork = DailyWork,
        DailyRecovery = DailyRecovery,
    };

    public GDictionary ToDictionary()
    {
        Validate();
        return new GDictionary
        {
            ["focus_id"] = FocusId,
            ["skill_id"] = SkillId.ToString(),
            ["resource"] = Resource.ToString().ToLowerInvariant(),
            ["start_step"] = StartStep,
            ["completes_step"] = CompletesStep,
            ["status"] = Status.ToString().ToLowerInvariant(),
            ["payout_applied"] = PayoutApplied,
            ["threshold"] = Threshold,
            ["pricing_curve_flags"] = PricingCurveFlags,
            ["mastery_centipoints"] = MasteryCentipoints,
            ["daily_work"] = CharacterPracticeState.BigIntegerString(DailyWork),
            ["daily_recovery"] = CharacterPracticeState.BigIntegerString(DailyRecovery),
        };
    }

    public Dictionary<string, object> BuildPlainSnapshot()
    {
        Validate();
        return new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["focus_id"] = FocusId,
            ["skill_id"] = SkillId.ToString(),
            ["resource"] = Resource.ToString().ToLowerInvariant(),
            ["start_step"] = StartStep,
            ["completes_step"] = CompletesStep,
            ["status"] = Status.ToString().ToLowerInvariant(),
            ["payout_applied"] = PayoutApplied,
            ["threshold"] = Threshold,
            ["pricing_curve_flags"] = PricingCurveFlags,
            ["mastery_centipoints"] = MasteryCentipoints,
            ["daily_work"] = CharacterPracticeState.BigIntegerString(DailyWork),
            ["daily_recovery"] = CharacterPracticeState.BigIntegerString(DailyRecovery),
        };
    }

    public static PracticeFocusState? FromDictionary(GDictionary payload, out string reason)
    {
        reason = string.Empty;
        if (payload == null)
            return CharacterPracticeState.Fail<PracticeFocusState>("practice focus payload is required", out reason);
        string[] fields =
        [
            "focus_id", "skill_id", "resource", "start_step", "completes_step", "status",
            "payout_applied", "threshold", "pricing_curve_flags", "mastery_centipoints", "daily_work", "daily_recovery",
        ];
        if (!CharacterPracticeState.HasExactFields(payload, fields, out reason))
            return null;
        if (!CharacterPracticeState.TryGetString(payload, "focus_id", out string focusId, out reason)
            || !CharacterPracticeState.TryGetString(payload, "skill_id", out string skillId, out reason)
            || !CharacterPracticeState.TryGetString(payload, "resource", out string resourceText, out reason)
            || !CharacterPracticeState.TryGetInt(payload, "start_step", out int startStep, out reason)
            || !CharacterPracticeState.TryGetInt(payload, "completes_step", out int completesStep, out reason)
            || !CharacterPracticeState.TryGetString(payload, "status", out string statusText, out reason)
            || !CharacterPracticeState.TryGetBool(payload, "payout_applied", out bool payoutApplied, out reason)
            || !CharacterPracticeState.TryGetInt(payload, "threshold", out int threshold, out reason)
            || !CharacterPracticeState.TryGetInt(payload, "pricing_curve_flags", out int flags, out reason)
            || !CharacterPracticeState.TryGetInt(payload, "mastery_centipoints", out int mastery, out reason)
            || !CharacterPracticeState.TryGetBigInteger(payload, "daily_work", out BigInteger dailyWork, out reason)
            || !CharacterPracticeState.TryGetBigInteger(payload, "daily_recovery", out BigInteger dailyRecovery, out reason))
            return null;
        if (!TryParseResource(resourceText, out PracticeGrowthResource resource)
            || !TryParseStatus(statusText, out PracticeFocusStatus status))
            return CharacterPracticeState.Fail<PracticeFocusState>("practice focus resource or status is invalid", out reason);

        var result = new PracticeFocusState
        {
            FocusId = focusId,
            SkillId = new StringName(skillId),
            Resource = resource,
            StartStep = startStep,
            CompletesStep = completesStep,
            Status = status,
            PayoutApplied = payoutApplied,
            Threshold = threshold,
            PricingCurveFlags = flags,
            MasteryCentipoints = mastery,
            DailyWork = dailyWork,
            DailyRecovery = dailyRecovery,
        };
        return result.TryValidate(out reason) ? result : null;
    }

    internal bool TryValidate(out string reason)
    {
        reason = string.Empty;
        if (string.IsNullOrEmpty(FocusId) || SkillId == "" || StartStep < 0
            || StartStep > int.MaxValue - 3 || CompletesStep != StartStep + 3
            || !Enum.IsDefined(Resource) || !Enum.IsDefined(Status) || Threshold <= 0
            || !PracticeCurveFlagsRules.IsValid(PricingCurveFlags)
            || MasteryCentipoints < 0
            || DailyWork < BigInteger.Zero || DailyRecovery < BigInteger.Zero
            || !MatchesStatusPayout(Status, PayoutApplied))
        {
            reason = "practice_state.focus has an invalid value";
            return false;
        }
        if (CharacterPracticeState.BigIntegerString(DailyWork).Length > 64
            || CharacterPracticeState.BigIntegerString(DailyRecovery).Length > 64)
        {
            reason = "practice_state.focus BigInteger value exceeds 64 digits";
            return false;
        }
        return true;
    }

    private void Validate()
    {
        if (!TryValidate(out string reason))
            throw new InvalidOperationException(reason);
    }

    private static bool MatchesStatusPayout(PracticeFocusStatus status, bool payoutApplied) =>
        status == PracticeFocusStatus.Completed ? payoutApplied : !payoutApplied;

    private static bool TryParseResource(string value, out PracticeGrowthResource resource)
    {
        resource = value switch
        {
            "mp" => PracticeGrowthResource.Mp,
            "aura" => PracticeGrowthResource.Aura,
            _ => (PracticeGrowthResource)(-1),
        };
        return Enum.IsDefined(resource);
    }

    private static bool TryParseStatus(string value, out PracticeFocusStatus status)
    {
        status = value switch
        {
            "running" => PracticeFocusStatus.Running,
            "completed" => PracticeFocusStatus.Completed,
            "cancelled" => PracticeFocusStatus.Cancelled,
            _ => (PracticeFocusStatus)(-1),
        };
        return Enum.IsDefined(status);
    }
}
