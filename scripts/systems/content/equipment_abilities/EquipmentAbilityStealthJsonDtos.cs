#nullable enable
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentStealthProfileJsonDto
{
    [JsonPropertyName("profile_id")]
    public string ProfileId { get; set; } = "";
    [JsonPropertyName("skill_id")]
    public string SkillId { get; set; } = "";
    [JsonPropertyName("required_status_id")]
    public string RequiredStatusId { get; set; } = "";
    [JsonPropertyName("operation")]
    public string Operation { get; set; } = "none";
    [JsonPropertyName("duration_tu")]
    public int DurationTu { get; set; } = 0;
    [JsonPropertyName("radius")]
    public int Radius { get; set; } = 0;
    [JsonPropertyName("effect_group_id")]
    public string EffectGroupId { get; set; } = "";
    [JsonPropertyName("perception_penalty")]
    public int PerceptionPenalty { get; set; } = 0;
    [JsonPropertyName("ends_after_next_action")]
    public bool EndsAfterNextAction { get; set; } = false;
    [JsonPropertyName("preserve_concealment")]
    public bool PreserveConcealment { get; set; } = false;
    [JsonPropertyName("once_per_accepted_action")]
    public bool OncePerAcceptedAction { get; set; } = false;
    [JsonPropertyName("usage_group_id")]
    public string UsageGroupId { get; set; } = "";
    [JsonPropertyName("block_while_effect_active")]
    public bool BlockWhileEffectActive { get; set; } = false;
    [JsonPropertyName("ap_cost_override")]
    public int ApCostOverride { get; set; } = -1;
    [JsonPropertyName("ignore_unit_obstacles")]
    public bool IgnoreUnitObstacles { get; set; } = false;
    [JsonPropertyName("opportunity_attack_immunity")]
    public bool OpportunityAttackImmunity { get; set; } = false;
    [JsonPropertyName("rear_attack_bonus")]
    public int RearAttackBonus { get; set; } = 0;
    [JsonPropertyName("require_unaware_target")]
    public bool RequireUnawareTarget { get; set; } = false;
    [JsonPropertyName("target_hp_percent_exclusive")]
    public int TargetHpPercentExclusive { get; set; } = 0;
    [JsonPropertyName("ordinary_execution")]
    public bool OrdinaryExecution { get; set; } = false;
    [JsonPropertyName("require_observed_landing")]
    public bool RequireObservedLanding { get; set; } = false;
}
