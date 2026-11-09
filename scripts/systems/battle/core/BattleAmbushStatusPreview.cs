using Godot;
using System.Collections.Generic;

// Probabilities include the command's hit and positive typed-HP branches. Both statuses
// share the one frozen save; each can still have its own canonical status immunity.
internal sealed record BattleAmbushStatusPreview(
    StringName TargetUnitId, StringName BindingId, StringName ActionId,
    StringName StatusId, int DurationTu, int ApplicationProbabilityBasisPoints,
    StringName AdditionalStatusId, int AdditionalDurationTu, int AdditionalApplicationProbabilityBasisPoints,
    int QualifiedHpProbabilityBasisPoints, int SaveDc, StringName SaveAbility, StringName SaveTag)
{
    internal IReadOnlyDictionary<string, object> ToPlainSnapshot() => new Dictionary<string, object>
    {
        ["target_unit_id"] = TargetUnitId, ["binding_id"] = BindingId, ["action_id"] = ActionId,
        ["status_id"] = StatusId, ["duration_tu"] = DurationTu,
        ["application_probability_basis_points"] = ApplicationProbabilityBasisPoints,
        ["additional_status_id"] = AdditionalStatusId, ["additional_duration_tu"] = AdditionalDurationTu,
        ["additional_application_probability_basis_points"] = AdditionalApplicationProbabilityBasisPoints,
        ["qualified_hp_probability_basis_points"] = QualifiedHpProbabilityBasisPoints,
        ["save_dc"] = SaveDc, ["save_ability"] = SaveAbility, ["save_tag"] = SaveTag,
    };
}

internal readonly record struct BattleAmbushPreparationPreview(int ExpectedAdditionalDamage,
    int ReachableTargetCount)
{
    internal bool IsUseful => ExpectedAdditionalDamage > 0 && ReachableTargetCount > 0;
}
