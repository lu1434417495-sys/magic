using System.Collections.Generic;
using Godot;

internal sealed class BattleSkillPreviewAvailabilityCache
{
    private readonly Dictionary<StringName, BattleSkillAvailabilityView> _viewsByUnit = new();

    internal bool TryGet(StringName unitId, out BattleSkillAvailabilityView view) =>
        _viewsByUnit.TryGetValue(unitId, out view);

    internal void Set(StringName unitId, BattleSkillAvailabilityView view)
    {
        if (unitId != "" && view != null)
        {
            _viewsByUnit[unitId] = view;
        }
    }

    internal void Clear() => _viewsByUnit.Clear();
}

/// <see cref="BattleCommandPreviewService"/> 需要的运行时能力面。
///
/// 与 <see cref="IBattleTimelineRuntimePort"/> / <see cref="IBattleChargeRuntimePort"/> 同一套模式。
/// 这里全部是行为，没有服务访问器：预览路径对每个下层协作者都只有一两处调用，
/// 包成行为反而更省（见 <see cref="IBattleChargeRuntimePort"/> 里的分界线说明）。
///
/// <see cref="ValidateSkillCommandEntryAccess"/> 尤其值得留意：它在 hub 侧一次性吃掉了
/// 四个内容索引（skill catalog / skill definition / equipment ability binding / item def）
/// 加 <c>_state</c> 加世界步数，消费者因此完全不必知道这些索引的存在。
internal interface IBattleCommandPreviewRuntimePort
{
    bool TryPreviewMovementFollowup(BattleCommand command, BattlePreview preview);
    void EnsureSidecarsReady();

    BattleStateReadView GetStateView();
    BattleDetachedPreviewState CreateDetachedReactionPreview(StringName sourceId);
    BattleSourceRetreatPlan BuildBonusStepPlan(BattleUnitReadView actor, Vector2I target);
    BattlePreparedMovementPlan BuildPreparedMovementPlan(BattleUnitReadView actor, Vector2I target);
    BattleBonusStepPathPreview PreviewBonusStepPath(BattleUnitReadView actor, IReadOnlyList<Vector2I> path) => null;

    void PreviewCancelCast(BattleCommand command, BattlePreview preview);
    void PreviewPredeterminedRoll(BattleCommand command, BattlePreview preview);
    bool IsTemporarySkillPreparationCommand(BattleCommand command);
    void PreviewTemporarySkillPreparation(BattleCommand command, BattlePreview preview);

    void PreviewObjectiveInteraction(
        BattleUnitReadView activeUnit,
        BattleCommand command,
        BattlePreview preview
    );

    bool IsMovementBlocked(BattleUnitReadView activeUnit);

    BattleMovePathResult ResolveMovePathResult(BattleUnitReadView activeUnit, Vector2I targetCoord);
    IReadOnlyList<string> DescribeOpportunityAttacks(BattleUnitReadView activeUnit, IReadOnlyList<Vector2I> path);

    IReadOnlyList<Vector2I> GetUnitFootprintCoords(
        BattleUnitReadView activeUnit,
        Vector2I anchorCoord
    );

    void PreviewSkillCommand(
        BattleUnitReadView activeUnit,
        BattleCommand command,
        BattlePreview preview,
        BattleAvailableSkillEntry skillEntry,
        bool includePostPreviewAugments
    );

    BattleEquipmentSkillUseOutcomePreview PreviewEquipmentGrantedSkillOutcome(
        BattleCommand command,
        BattleAvailableSkillEntry skillEntry,
        BattleDetachedPreviewState detachedState,
        BattlePreview preview
    );

    bool ResolveEquipmentGrantedSkillUsed(BattleEquipmentAbilityGrantedSkillUsedContext context);

    BattleSkillAccessResult ValidateSkillCommandEntryAccess(
        BattleCommand command,
        BattleSkillAvailabilityConsumer consumer,
        BattleSkillPreviewAvailabilityCache skillAvailabilityCache
    );

    void PreviewChangeEquipmentCommand(
        BattleUnitReadView activeUnit,
        BattleCommand command,
        BattlePreview preview
    );
}

internal sealed record BattleEquipmentSkillUseOutcomePreview(
    bool Supported,
    string UnsupportedReason,
    BattleEquipmentSkillUseOutcome Outcome
)
{
    internal static BattleEquipmentSkillUseOutcomePreview Unsupported(string reason) =>
        new(false, reason ?? "", BattleEquipmentSkillUseOutcome.Empty);
}
