using System;
using System.Collections.Generic;
using System.Numerics;
using Godot;

public sealed class ContingencyConsumedCommitResult
{
    public bool Ok { get; init; }
    public string ErrorCode { get; init; } = "";
    public StringName MemberId { get; init; } = "";
    public int ConsumedCount { get; init; }

    public static ContingencyConsumedCommitResult Success(
        StringName memberId,
        int consumedCount
    ) =>
        new()
        {
            Ok = true,
            MemberId = memberId,
            ConsumedCount = Mathf.Max(consumedCount, 0),
        };

    public static ContingencyConsumedCommitResult Failure(
        string errorCode,
        StringName memberId
    ) =>
        new()
        {
            Ok = false,
            ErrorCode = errorCode ?? "",
            MemberId = memberId,
        };
}

internal sealed class CharacterBattleWritebackService
{
    private const int DyingSparkWeaknessSteps = 15;
    private const int BattleTemperMaxPerDay = 3;

    private PartyState _partyState;
    private Func<StringName, AttributeSnapshot> _attributeSnapshotProvider;
    private Func<StringName, PracticeGrowthResource, PracticeTrackSnapshot>
        _practiceSnapshotProvider;

    internal void Setup(
        PartyState partyState,
        Func<StringName, AttributeSnapshot> attributeSnapshotProvider,
        Func<StringName, PracticeGrowthResource, PracticeTrackSnapshot>
            practiceSnapshotProvider = null
    )
    {
        _partyState = partyState;
        _attributeSnapshotProvider = attributeSnapshotProvider;
        _practiceSnapshotProvider = practiceSnapshotProvider;
    }

    internal void Clear()
    {
        _partyState = null;
        _attributeSnapshotProvider = null;
        _practiceSnapshotProvider = null;
    }

    internal BattleResourceCommitResult CommitResources(
        StringName memberId,
        int currentHp,
        int currentMp,
        int currentAura
    ) => CommitResources(memberId, currentHp, currentMp, currentAura, default);

    internal BattleResourceCommitResult CommitResources(
        StringName memberId,
        int currentHp,
        int currentMp,
        int currentAura,
        BattlePracticeWritebackSummary practiceSummary
    )
    {
        StringName normalizedMemberId = ProgressionDataUtils.to_string_name(memberId);
        if (normalizedMemberId == "")
            return BattleResourceCommitResult.Failure("invalid_member_id", normalizedMemberId);

        PartyMemberState memberState = _partyState?.GetMemberState(normalizedMemberId);
        if (memberState == null)
            return BattleResourceCommitResult.Failure("member_not_found", normalizedMemberId);

        AttributeSnapshot snapshot = _attributeSnapshotProvider?.Invoke(normalizedMemberId);
        if (snapshot == null)
            return BattleResourceCommitResult.Failure(
                "attribute_snapshot_missing",
                normalizedMemberId
            );

        int hpMax = Mathf.Max(
            snapshot.GetValue(AttributeService.ToStringName(AttributeIdKind.HpMax)),
            1
        );
        int mpMax = Mathf.Max(
            snapshot.GetValue(AttributeService.ToStringName(AttributeIdKind.MpMax)),
            0
        );
        int auraMax = Mathf.Max(
            snapshot.GetValue(AttributeService.ToStringName(AttributeIdKind.AuraMax)),
            0
        );
        int committedHp = Mathf.Clamp(currentHp, 0, hpMax);
        memberState.SetVitals(
            committedHp,
            Mathf.Clamp(currentMp, 0, mpMax),
            Mathf.Clamp(currentAura, 0, auraMax)
        );
        if (committedHp > 0 && memberState.progression != null)
            ApplyPostBattlePracticeEffects(memberState, hpMax, auraMax, practiceSummary);
        return BattleResourceCommitResult.Success(normalizedMemberId);
    }

    private void ApplyPostBattlePracticeEffects(
        PartyMemberState member,
        int hpMax,
        int auraMax,
        BattlePracticeWritebackSummary summary
    )
    {
        CharacterPracticeState practiceState = member.progression.PracticeState;
        if (summary.DyingSparkTriggered)
        {
            practiceState.PostBattleWeaknessSteps = Math.Max(
                practiceState.PostBattleWeaknessSteps,
                DyingSparkWeaknessSteps
            );
        }

        if (!summary.BattleWon || !summary.HasBattleTemper || _practiceSnapshotProvider == null)
            return;

        bool arduousAura = auraMax > 0
            && (long)Math.Max(summary.RealAuraSpent, 0) * 100 >= (long)auraMax * 30;
        bool arduousInjury = hpMax > 0
            && (long)Math.Max(summary.RealHpDamageTaken, 0) * 100 >= (long)hpMax * 25;
        if (!arduousAura && !arduousInjury)
            return;

        int dayIndex = WorldTimeSystem.StepToDay(Math.Max(summary.WorldStep, 0));
        PracticeTrackState auraTrack = practiceState.Aura;
        if (auraTrack.TemperDayIndex != dayIndex)
        {
            auraTrack.TemperDayIndex = dayIndex;
            auraTrack.TemperCountToday = 0;
        }
        if (auraTrack.TemperCountToday >= BattleTemperMaxPerDay)
            return;

        PracticeTrackSnapshot auraSnapshot = _practiceSnapshotProvider(
            member.member_id,
            PracticeGrowthResource.Aura
        );
        if (auraSnapshot == null)
            return;

        BigInteger temperWork = auraSnapshot.WorkFine * 35 / 100;
        PracticeGrowthService.ApplyWork(
            member,
            PracticeGrowthResource.Aura,
            auraSnapshot.Threshold,
            auraSnapshot.CurveFlags,
            temperWork
        );
        auraTrack.TemperCountToday++;
    }

    internal ContingencyConsumedCommitResult ValidateContingencyConsumedSetups(
        StringName memberId,
        IReadOnlyCollection<StringName> consumedSetupIds
    ) => TryBuildConsumedSetupsRelease(memberId, consumedSetupIds, out _);

    internal ContingencyConsumedCommitResult CommitContingencyConsumedSetups(
        StringName memberId,
        IReadOnlyCollection<StringName> consumedSetupIds
    )
    {
        ContingencyConsumedCommitResult result = TryBuildConsumedSetupsRelease(
            memberId,
            consumedSetupIds,
            out PartyMemberState nextMember
        );
        if (!result.Ok || nextMember == null)
            return result;
        _partyState.SetMemberState(nextMember);
        return result;
    }

    private ContingencyConsumedCommitResult TryBuildConsumedSetupsRelease(
        StringName memberId,
        IReadOnlyCollection<StringName> consumedSetupIds,
        out PartyMemberState nextMember
    )
    {
        nextMember = null;
        StringName normalizedMemberId = ProgressionDataUtils.to_string_name(memberId);
        if (normalizedMemberId == "")
            return ContingencyConsumedCommitResult.Failure("invalid_member_id", normalizedMemberId);

        List<StringName> normalizedSetupIds = NormalizeConsumedSetupIds(consumedSetupIds);
        if (normalizedSetupIds == null)
            return ContingencyConsumedCommitResult.Failure("invalid_setup_id", normalizedMemberId);
        if (normalizedSetupIds.Count == 0)
            return ContingencyConsumedCommitResult.Success(normalizedMemberId, 0);

        PartyMemberState memberState = _partyState?.GetMemberState(normalizedMemberId);
        if (memberState == null)
            return ContingencyConsumedCommitResult.Failure("member_not_found", normalizedMemberId);

        List<ContingencyMatrixSetupState> nextSetups = new();
        HashSet<StringName> pendingConsumedIds = new(normalizedSetupIds);
        foreach (ContingencyMatrixSetupState setup in memberState.GetContingencySetupsTyped())
        {
            if (setup == null)
                continue;
            if (!pendingConsumedIds.Remove(setup.SetupId))
            {
                nextSetups.Add(setup.DuplicateState());
                continue;
            }

            ContingencyMatrixSetupState releasedSetup = BuildConsumedSetupRelease(setup);
            if (releasedSetup == null)
                return ContingencyConsumedCommitResult.Failure(
                    "invalid_consumed_setup_release",
                    normalizedMemberId
                );
            nextSetups.Add(releasedSetup);
        }

        if (pendingConsumedIds.Count > 0)
            return ContingencyConsumedCommitResult.Failure("setup_not_found", normalizedMemberId);

        nextMember = memberState.WithContingencySetupsForMutation(nextSetups);
        return ContingencyConsumedCommitResult.Success(
            normalizedMemberId,
            normalizedSetupIds.Count
        );
    }

    internal BattleDeathCommitResult CommitDeath(StringName memberId)
    {
        PartyMemberState memberState = _partyState?.GetMemberState(memberId);
        if (memberState == null)
            return BattleDeathCommitResult.Empty;
        List<EquipmentInstanceState> salvaged = SalvageMemberEquipment(memberState);
        memberState.MarkDead();
        _partyState?.RemoveMemberFromRosters(memberId);
        return BattleDeathCommitResult.Create(memberId, salvaged);
    }

    internal int FlushAfterBattle() => (int)Error.Ok;

    private static List<StringName> NormalizeConsumedSetupIds(
        IReadOnlyCollection<StringName> consumedSetupIds
    )
    {
        List<StringName> result = new();
        HashSet<StringName> seen = new();
        foreach (StringName rawSetupId in consumedSetupIds ?? Array.Empty<StringName>())
        {
            StringName setupId = ProgressionDataUtils.to_string_name(rawSetupId);
            if (setupId == "")
                return null;
            if (seen.Add(setupId))
                result.Add(setupId);
        }
        return result;
    }

    private static ContingencyMatrixSetupState BuildConsumedSetupRelease(
        ContingencyMatrixSetupState setup
    )
    {
        return setup?.WithChargeState(
            charged: false,
            reservedMpMax: 0,
            Array.Empty<ContingencyMaterialCostState>()
        );
    }

    // 按槽位顺序取下阵亡成员的全部装备并原样返回；不入库，由战后战利品结算窗口让玩家选择，
    // 共享仓库容量在玩家确认时才校验（超容仓库会让下一场战斗的本地视图回写校验失败）。
    private static List<EquipmentInstanceState> SalvageMemberEquipment(PartyMemberState memberState)
    {
        var salvaged = new List<EquipmentInstanceState>();
        EquipmentState equipmentState = memberState?.equipment_state;
        if (equipmentState == null)
            return salvaged;
        foreach (StringName entrySlotId in equipmentState.GetEntrySlotIdsTyped())
        {
            if (equipmentState.PopEquippedInstance(entrySlotId) is EquipmentInstanceState equippedInstance)
                salvaged.Add(equippedInstance);
        }
        return salvaged;
    }
}
