using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// A command-owned opportunity retains the hit footprint and selected source package.
internal sealed record BattleBonusStepOpportunity(StringName ActorId, StringName AnchorInstanceId,
    string SourceKey, StringName UsageGroupId, EquipmentBonusStepDefinition Definition,
    IReadOnlyList<Vector2I> FrozenTargetCoords, BattleAttackActionId TriggeringAttackId = default,
    long RootBoundaryId = 0)
{
    internal BattleBonusStepOpportunity Copy() => this with
    { FrozenTargetCoords = Array.AsReadOnly(FrozenTargetCoords.ToArray()) };
}

public partial class BattleState
{
    internal BattleBonusStepOpportunity BonusStep { get; set; }
    internal bool BonusStepEndsActivation { get; set; }
    // End intent belongs to the activation, so source loss or consuming the
    // retreat opportunity must not erase an explicit Wait request.
    internal bool BonusStepEndRequestedByWait { get; set; }

    private sealed class BonusStepStateComponent : IBattleStateComponent
    {
        private readonly BattleState _owner;
        public BonusStepStateComponent(BattleState owner) => _owner = owner;
        public string ComponentKey => "bonus_step";
        public void CloneForPreview(BattleState targetState) => targetState?.CopyBonusStepFrom(_owner);
        public void ClearForBattleReset() => _owner.ClearBonusStep();
        public object CaptureMutationStableValue() => _owner.CaptureBonusStep();
    }
    internal void ClearBonusStep() { BonusStep = null; BonusStepEndsActivation = false; }
    internal void CopyBonusStepFrom(BattleState source)
    {
        BonusStep = source?.BonusStep?.Copy();
        BonusStepEndsActivation = source?.BonusStepEndsActivation ?? false;
        BonusStepEndRequestedByWait = source?.BonusStepEndRequestedByWait ?? false;
    }
    internal IReadOnlyDictionary<string, object> CaptureBonusStep() => new Dictionary<string, object>
    {
        ["actor"] = BonusStep?.ActorId.ToString() ?? "",
        ["anchor"] = BonusStep?.AnchorInstanceId.ToString() ?? "",
        ["source"] = BonusStep?.SourceKey ?? "",
        ["triggering_attack"] = BonusStep?.TriggeringAttackId.Value ?? 0,
        ["root_boundary"] = BonusStep?.RootBoundaryId ?? 0,
        ["group"] = BonusStep?.UsageGroupId.ToString() ?? "",
        ["ends_activation"] = BonusStepEndsActivation,
        ["end_requested_by_wait"] = BonusStepEndRequestedByWait,
        ["target_cells"] = BonusStep?.FrozenTargetCoords.ToArray() ?? Array.Empty<Vector2I>(),
        ["distance"] = BonusStep?.Definition.MaxDistance ?? 0,
        ["cooldown"] = BonusStep?.Definition.CooldownTu ?? 0,
        ["smoke_radius"] = BonusStep?.Definition.SmokeRadius ?? 0,
        ["smoke_duration"] = BonusStep?.Definition.SmokeDurationTu ?? 0,
        ["smoke_group"] = BonusStep?.Definition.SmokeGroupId.ToString() ?? "",
        ["smoke_subgroup"] = BonusStep?.Definition.SmokeSubgroupId.ToString() ?? "",
    };
}
