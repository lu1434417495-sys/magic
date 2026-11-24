using System;
using System.Collections.Generic;
using Godot;

public interface IBattleCommandAugment
{
    IBattleCommandAugment CloneAugment();
}

public sealed record BattleHuntCaptureCommandAugment(
    EquipmentHuntCaptureMode Mode,
    BattleHuntCaptureQuote Quote = null
) : IBattleCommandAugment
{
    public bool IsActive => Mode != EquipmentHuntCaptureMode.None || Quote != null;

    public IBattleCommandAugment CloneAugment() => this;
}

public sealed record BattleEquipmentResourceCommandAugment : IBattleCommandAugment
{
    internal BattleEquipmentResourceActionStamp Stamp { get; init; }

    internal BattleEquipmentResourceCommandAugment(BattleEquipmentResourceActionStamp stamp)
    {
        Stamp = stamp;
    }

    public IBattleCommandAugment CloneAugment() => this;
}

public sealed record BattleEquipmentSpellCommandAugment(
    StringName SpellModifierId,
    StringName PreparedSpellModifierId,
    StringName InsightTargetId
) : IBattleCommandAugment
{
    public StringName NormalizedSpellModifierId =>
        ProgressionDataUtils.to_string_name(SpellModifierId);
    public StringName NormalizedPreparedSpellModifierId =>
        ProgressionDataUtils.to_string_name(PreparedSpellModifierId);
    public StringName NormalizedInsightTargetId =>
        ProgressionDataUtils.to_string_name(InsightTargetId);

    public bool HasAny =>
        NormalizedSpellModifierId != ""
        || NormalizedPreparedSpellModifierId != ""
        || NormalizedInsightTargetId != "";

    public IBattleCommandAugment CloneAugment() =>
        new BattleEquipmentSpellCommandAugment(
            NormalizedSpellModifierId,
            NormalizedPreparedSpellModifierId,
            NormalizedInsightTargetId
        );
}

public sealed class BattleEquipmentRangedCommandAugment : IBattleCommandAugment
{
    private readonly List<StringName> _targetUnitIds = new();

    public StringName ModifierId { get; }
    public BattleEquipmentRangedAugmentMode Mode { get; }
    public IReadOnlyList<StringName> TargetUnitIds => _targetUnitIds;

    public bool IsActive =>
        ModifierId != ""
        || Mode != BattleEquipmentRangedAugmentMode.None
        || _targetUnitIds.Count > 0;

    public BattleEquipmentRangedCommandAugment(
        StringName modifierId,
        BattleEquipmentRangedAugmentMode mode,
        IEnumerable<StringName> targetUnitIds = null
    )
    {
        ModifierId = ProgressionDataUtils.to_string_name(modifierId);
        Mode = mode;
        if (targetUnitIds == null)
        {
            return;
        }
        foreach (StringName targetUnitId in targetUnitIds)
        {
            _targetUnitIds.Add(ProgressionDataUtils.to_string_name(targetUnitId));
        }
    }

    public IBattleCommandAugment CloneAugment() =>
        new BattleEquipmentRangedCommandAugment(ModifierId, Mode, _targetUnitIds);
}

public sealed record BattleEquipmentMeleeCommandAugment(
    StringName DischargePoolId,
    StringName BurstModifierId,
    int BurstSegments
) : IBattleCommandAugment
{
    public StringName NormalizedDischargePoolId =>
        ProgressionDataUtils.to_string_name(DischargePoolId);
    public StringName NormalizedBurstModifierId =>
        ProgressionDataUtils.to_string_name(BurstModifierId);

    public bool HasAny =>
        NormalizedDischargePoolId != ""
        || NormalizedBurstModifierId != ""
        || BurstSegments != 0;

    public IBattleCommandAugment CloneAugment() =>
        new BattleEquipmentMeleeCommandAugment(
            NormalizedDischargePoolId,
            NormalizedBurstModifierId,
            BurstSegments
        );
}

public sealed record BattlePredeterminedRollCommandAugment(
    BattlePredeterminedRollSelection Selection
) : IBattleCommandAugment
{
    public bool IsActive => Selection != null;

    public IBattleCommandAugment CloneAugment() => this;
}

public static class BattleCommandAugmentExtensions
{
    public static BattleHuntCaptureCommandAugment GetHuntCaptureAugment(
        this BattleCommand command
    ) => command?.GetAugment<BattleHuntCaptureCommandAugment>();

    public static EquipmentHuntCaptureMode GetHuntCaptureMode(this BattleCommand command) =>
        command?.GetAugment<BattleHuntCaptureCommandAugment>()?.Mode
        ?? EquipmentHuntCaptureMode.None;

    public static BattleHuntCaptureQuote GetHuntCaptureQuote(this BattleCommand command) =>
        command?.GetAugment<BattleHuntCaptureCommandAugment>()?.Quote;

    public static void SetHuntCaptureAugment(
        this BattleCommand command,
        EquipmentHuntCaptureMode mode,
        BattleHuntCaptureQuote quote = null
    )
    {
        if (command == null)
        {
            return;
        }
        if (mode == EquipmentHuntCaptureMode.None && quote == null)
        {
            command.RemoveAugment<BattleHuntCaptureCommandAugment>();
            return;
        }
        command.SetAugment(new BattleHuntCaptureCommandAugment(mode, quote));
    }

    internal static BattleEquipmentResourceActionStamp GetBattleResourceStamp(
        this BattleCommand command
    ) => command?.GetAugment<BattleEquipmentResourceCommandAugment>()?.Stamp;

    internal static void SetBattleResourceStamp(
        this BattleCommand command,
        BattleEquipmentResourceActionStamp stamp
    )
    {
        if (command == null)
        {
            return;
        }
        if (stamp == null)
        {
            command.RemoveAugment<BattleEquipmentResourceCommandAugment>();
            return;
        }
        command.SetAugment(new BattleEquipmentResourceCommandAugment(stamp));
    }

    public static BattleEquipmentSpellCommandAugment GetEquipmentSpellAugment(
        this BattleCommand command
    ) => command?.GetAugment<BattleEquipmentSpellCommandAugment>();

    public static StringName GetEquipmentSpellModifierId(this BattleCommand command) =>
        command?.GetAugment<BattleEquipmentSpellCommandAugment>()?.NormalizedSpellModifierId
        ?? new StringName("");

    public static StringName GetEquipmentPreparedSpellModifierId(this BattleCommand command) =>
        command?.GetAugment<BattleEquipmentSpellCommandAugment>()?.NormalizedPreparedSpellModifierId
        ?? new StringName("");

    public static StringName GetEquipmentInsightTargetId(this BattleCommand command) =>
        command?.GetAugment<BattleEquipmentSpellCommandAugment>()?.NormalizedInsightTargetId
        ?? new StringName("");

    public static void SetEquipmentSpellAugment(
        this BattleCommand command,
        StringName spellModifierId = default,
        StringName preparedSpellModifierId = default,
        StringName insightTargetId = default
    )
    {
        if (command == null)
        {
            return;
        }
        var augment = new BattleEquipmentSpellCommandAugment(
            ProgressionDataUtils.to_string_name(spellModifierId),
            ProgressionDataUtils.to_string_name(preparedSpellModifierId),
            ProgressionDataUtils.to_string_name(insightTargetId)
        );
        if (!augment.HasAny)
        {
            command.RemoveAugment<BattleEquipmentSpellCommandAugment>();
            return;
        }
        command.SetAugment(augment);
    }

    public static void SetEquipmentSpellModifierId(
        this BattleCommand command,
        StringName spellModifierId
    )
    {
        if (command == null)
        {
            return;
        }
        BattleEquipmentSpellCommandAugment existing = command.GetEquipmentSpellAugment();
        command.SetEquipmentSpellAugment(
            spellModifierId,
            existing?.NormalizedPreparedSpellModifierId ?? new StringName(""),
            existing?.NormalizedInsightTargetId ?? new StringName("")
        );
    }

    public static void SetEquipmentPreparedSpellModifierId(
        this BattleCommand command,
        StringName preparedSpellModifierId
    )
    {
        if (command == null)
        {
            return;
        }
        BattleEquipmentSpellCommandAugment existing = command.GetEquipmentSpellAugment();
        command.SetEquipmentSpellAugment(
            existing?.NormalizedSpellModifierId ?? new StringName(""),
            preparedSpellModifierId,
            existing?.NormalizedInsightTargetId ?? new StringName("")
        );
    }

    public static void SetEquipmentInsightTargetId(
        this BattleCommand command,
        StringName insightTargetId
    )
    {
        if (command == null)
        {
            return;
        }
        BattleEquipmentSpellCommandAugment existing = command.GetEquipmentSpellAugment();
        command.SetEquipmentSpellAugment(
            existing?.NormalizedSpellModifierId ?? new StringName(""),
            existing?.NormalizedPreparedSpellModifierId ?? new StringName(""),
            insightTargetId
        );
    }

    public static BattleEquipmentRangedCommandAugment GetEquipmentRangedAugment(
        this BattleCommand command
    ) => command?.GetAugment<BattleEquipmentRangedCommandAugment>();

    public static StringName GetEquipmentRangedAugmentModifierId(this BattleCommand command) =>
        command?.GetAugment<BattleEquipmentRangedCommandAugment>()?.ModifierId
        ?? new StringName("");

    public static BattleEquipmentRangedAugmentMode GetEquipmentRangedAugmentMode(
        this BattleCommand command
    ) =>
        command?.GetAugment<BattleEquipmentRangedCommandAugment>()?.Mode
        ?? BattleEquipmentRangedAugmentMode.None;

    public static IReadOnlyList<StringName> GetEquipmentRangedAugmentTargetUnitIds(
        this BattleCommand command
    ) =>
        command?.GetAugment<BattleEquipmentRangedCommandAugment>()?.TargetUnitIds
        ?? Array.Empty<StringName>();

    public static void SetEquipmentRangedAugment(
        this BattleCommand command,
        StringName modifierId,
        BattleEquipmentRangedAugmentMode mode,
        IEnumerable<StringName> targetUnitIds = null
    )
    {
        if (command == null)
        {
            return;
        }
        var augment = new BattleEquipmentRangedCommandAugment(
            modifierId,
            mode,
            targetUnitIds
        );
        if (!augment.IsActive)
        {
            command.RemoveAugment<BattleEquipmentRangedCommandAugment>();
            return;
        }
        command.SetAugment(augment);
    }

    public static BattleEquipmentMeleeCommandAugment GetEquipmentMeleeAugment(
        this BattleCommand command
    ) => command?.GetAugment<BattleEquipmentMeleeCommandAugment>();

    public static StringName GetEquipmentDischargePoolId(this BattleCommand command) =>
        command?.GetAugment<BattleEquipmentMeleeCommandAugment>()?.NormalizedDischargePoolId
        ?? new StringName("");

    public static StringName GetEquipmentMeleeBurstModifierId(this BattleCommand command) =>
        command?.GetAugment<BattleEquipmentMeleeCommandAugment>()?.NormalizedBurstModifierId
        ?? new StringName("");

    public static int GetEquipmentMeleeBurstSegments(this BattleCommand command) =>
        command?.GetAugment<BattleEquipmentMeleeCommandAugment>()?.BurstSegments ?? 0;

    public static void SetEquipmentMeleeAugment(
        this BattleCommand command,
        StringName dischargePoolId,
        StringName burstModifierId,
        int burstSegments
    )
    {
        if (command == null)
        {
            return;
        }
        var augment = new BattleEquipmentMeleeCommandAugment(
            dischargePoolId,
            burstModifierId,
            burstSegments
        );
        if (!augment.HasAny)
        {
            command.RemoveAugment<BattleEquipmentMeleeCommandAugment>();
            return;
        }
        command.SetAugment(augment);
    }

    public static BattlePredeterminedRollSelection GetPredeterminedRollSelection(
        this BattleCommand command
    ) => command?.GetAugment<BattlePredeterminedRollCommandAugment>()?.Selection;

    public static void SetPredeterminedRollSelection(
        this BattleCommand command,
        BattlePredeterminedRollSelection selection
    )
    {
        if (command == null)
        {
            return;
        }
        if (selection == null)
        {
            command.RemoveAugment<BattlePredeterminedRollCommandAugment>();
            return;
        }
        command.SetAugment(new BattlePredeterminedRollCommandAugment(selection));
    }
}
