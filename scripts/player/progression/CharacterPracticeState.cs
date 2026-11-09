#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public sealed class CharacterPracticeState
{
    private static readonly BigInteger MaximumRecoveryWork = BigInteger.Pow(10, 15);

    public PracticeTrackState Mp { get; set; } = new();
    public PracticeTrackState Aura { get; set; } = new();
    public int NextFocusStep { get; set; }
    public PracticeFocusState? Focus { get; set; }

    public CharacterPracticeState DuplicateState() => new()
    {
        Mp = Mp.DuplicateState(),
        Aura = Aura.DuplicateState(),
        NextFocusStep = NextFocusStep,
        Focus = Focus?.DuplicateState(),
    };

    public GDictionary ToDictionary()
    {
        Validate();
        var payload = new GDictionary
        {
            ["mp"] = Mp.ToDictionary(),
            ["aura"] = Aura.ToDictionary(),
            ["next_focus_step"] = NextFocusStep,
        };
        if (Focus == null)
            payload["focus"] = default(Variant);
        else
            payload["focus"] = Focus.ToDictionary();
        return payload;
    }

    public Dictionary<string, object> BuildPlainSnapshot()
    {
        Validate();
        return new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["mp"] = Mp.BuildPlainSnapshot(),
            ["aura"] = Aura.BuildPlainSnapshot(),
            ["next_focus_step"] = NextFocusStep,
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
        if (!HasExactFields(payload, ["mp", "aura", "next_focus_step", "focus"], out reason))
            return null;

        if (!TryGetDictionary(payload, "mp", out GDictionary mpPayload, out reason)
            || !TryGetDictionary(payload, "aura", out GDictionary auraPayload, out reason))
            return null;
        if (!TryGetInt(payload, "next_focus_step", out int nextFocusStep, out reason))
            return null;

        PracticeTrackState? mp = PracticeTrackState.FromDictionary(mpPayload, out reason);
        if (mp == null)
            return null;
        PracticeTrackState? aura = PracticeTrackState.FromDictionary(auraPayload, out reason);
        if (aura == null)
            return null;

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
            Focus = focus,
        };
        if (!TryValidate(result, out reason))
            return null;
        return result;
    }

    private void Validate()
    {
        if (!TryValidate(this, out string reason))
            throw new InvalidOperationException(reason);
    }

    private static bool TryValidate(CharacterPracticeState state, out string reason)
    {
        reason = string.Empty;
        if (state.Mp == null || state.Aura == null)
        {
            reason = "practice_state tracks are required";
            return false;
        }
        if (state.NextFocusStep < 0)
        {
            reason = "practice_state.next_focus_step must be non-negative";
            return false;
        }
        return state.Mp.TryValidate("practice_state.mp", out reason)
            && state.Aura.TryValidate("practice_state.aura", out reason)
            && (state.Focus == null || state.Focus.TryValidate(out reason));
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

    internal static bool TryGetDictionary(
        GDictionary payload,
        string key,
        out GDictionary value,
        out string reason
    )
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

    internal static bool TryGetBigInteger(
        GDictionary payload,
        string key,
        out BigInteger value,
        out string reason
    )
    {
        if (!TryGetString(payload, key, out string text, out reason))
        {
            value = BigInteger.Zero;
            return false;
        }
        return TryParseBigInteger(text, key, out value, out reason);
    }

    internal static bool TryParseBigInteger(
        string text,
        string field,
        out BigInteger value,
        out string reason
    )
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

public sealed class PracticeTrackState
{
    public int LastSettledWorldStep { get; set; }
    public bool SeedGranted { get; set; }
    public int PricingThreshold { get; set; }
    public BigInteger InvestedWork { get; set; }
    public int WorkStepRemainder { get; set; }
    public BigInteger RecoveryWork { get; set; }
    public int RecoveryStepRemainder { get; set; }

    public PracticeTrackState DuplicateState() => new()
    {
        LastSettledWorldStep = LastSettledWorldStep,
        SeedGranted = SeedGranted,
        PricingThreshold = PricingThreshold,
        InvestedWork = InvestedWork,
        WorkStepRemainder = WorkStepRemainder,
        RecoveryWork = RecoveryWork,
        RecoveryStepRemainder = RecoveryStepRemainder,
    };

    public GDictionary ToDictionary()
    {
        Validate();
        return new GDictionary
        {
            ["last_settled_world_step"] = LastSettledWorldStep,
            ["seed_granted"] = SeedGranted,
            ["pricing_threshold"] = PricingThreshold,
            ["invested_work"] = CharacterPracticeState.BigIntegerString(InvestedWork),
            ["work_step_remainder"] = WorkStepRemainder,
            ["recovery_work"] = CharacterPracticeState.BigIntegerString(RecoveryWork),
            ["recovery_step_remainder"] = RecoveryStepRemainder,
        };
    }

    public Dictionary<string, object> BuildPlainSnapshot()
    {
        Validate();
        return new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["last_settled_world_step"] = LastSettledWorldStep,
            ["seed_granted"] = SeedGranted,
            ["pricing_threshold"] = PricingThreshold,
            ["invested_work"] = CharacterPracticeState.BigIntegerString(InvestedWork),
            ["work_step_remainder"] = WorkStepRemainder,
            ["recovery_work"] = CharacterPracticeState.BigIntegerString(RecoveryWork),
            ["recovery_step_remainder"] = RecoveryStepRemainder,
        };
    }

    public static PracticeTrackState? FromDictionary(GDictionary payload, out string reason)
    {
        reason = string.Empty;
        if (payload == null)
            return CharacterPracticeState.Fail<PracticeTrackState>("practice track payload is required", out reason);
        string[] fields =
        [
            "last_settled_world_step", "seed_granted", "pricing_threshold", "invested_work",
            "work_step_remainder", "recovery_work", "recovery_step_remainder",
        ];
        if (!CharacterPracticeState.HasExactFields(payload, fields, out reason))
            return null;
        if (!CharacterPracticeState.TryGetInt(payload, "last_settled_world_step", out int lastSettled, out reason)
            || !CharacterPracticeState.TryGetBool(payload, "seed_granted", out bool seedGranted, out reason)
            || !CharacterPracticeState.TryGetInt(payload, "pricing_threshold", out int threshold, out reason)
            || !CharacterPracticeState.TryGetBigInteger(payload, "invested_work", out BigInteger invested, out reason)
            || !CharacterPracticeState.TryGetInt(payload, "work_step_remainder", out int workRemainder, out reason)
            || !CharacterPracticeState.TryGetBigInteger(payload, "recovery_work", out BigInteger recovery, out reason)
            || !CharacterPracticeState.TryGetInt(payload, "recovery_step_remainder", out int recoveryRemainder, out reason))
            return null;
        var result = new PracticeTrackState
        {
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
        if (LastSettledWorldStep < 0 || PricingThreshold < 0 || InvestedWork < BigInteger.Zero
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
            "payout_applied", "threshold", "daily_work", "daily_recovery",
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
