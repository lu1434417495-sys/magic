public enum EquipmentHuntRetargetPolicyKind
{
    NextNormalAction,
    PreserveMarkExpiry,
}

public sealed record EquipmentHuntProfileDefinition
{
    public int ProgressCapacity { get; init; } = 0;
    public int WeaponProgressGain { get; init; } = 0;
    public int ControlProgressGain { get; init; } = 0;
    public string ControlProgressStatusId { get; init; } = "";
    public int RequiredProgress { get; init; } = 0;
    public bool BonusOncePerRoot { get; init; } = false;
    public int CaptureCompleteCost { get; init; } = 0;
    public int CaptureCompleteDiceCount { get; init; } = 0;
    public int CaptureCompleteDiceCountLevel11 { get; init; } = 0;
    public int CaptureCompleteDiceCountLevel17 { get; init; } = 0;
    public int CaptureQuickCost { get; init; } = 0;
    public int CaptureQuickMaxHpPercent { get; init; } = 0;
    public int CaptureQuickDiceCount { get; init; } = 0;
    public int CaptureQuickDiceCountLevel11 { get; init; } = 0;
    public int CaptureQuickDiceCountLevel17 { get; init; } = 0;
    public int CaptureBattleLimit { get; init; } = 0;
    public int CaptureAttackBonus { get; init; } = 0;
    public bool CaptureFirstWeaponStageOnly { get; init; } = false;
    public bool RetargetRequiresCapture { get; init; } = false;
    public bool RetargetExpiresAfterNextNormalAction { get; init; } = false;

    public int DesignateRange { get; init; } = 8;
    public int AlliedPreyKillHealDiceCount { get; init; } = 0;
    public int AlliedPreyKillHealDiceSides { get; init; } = 6;
    public string AttackReplacementGroup { get; init; } = "";
    public string PeriodicHealingDisplayName { get; init; } = "";
    public string ProfileId { get; init; } = "";
    public string LogicalGroupId { get; init; } = "";
    public string MarkBindingId { get; init; } = "";
    public string MarkStateKey { get; init; } = "";
    public string DesignateSkillId { get; init; } = "";
    public string FormStatusId { get; init; } = "";
    public int MarkDurationTu { get; init; } = 0;
    public int AttackBonus { get; init; } = 0;
    public int SpecializedAttackBonus { get; init; } = 0;
    public string SpecializedCreatureTag { get; init; } = "";
    public int BonusDiceCount { get; init; } = 0;
    public int DiceCountLevel11 { get; init; } = 0;
    public int DiceCountLevel17 { get; init; } = 0;
    public int SpecializedBonusDiceCount { get; init; } = 0;
    public int BonusDiceSides { get; init; } = 6;
    public string BonusDamageType { get; init; } = "radiant";
    public string BonusReplacementGroup { get; init; } = "";
    public int BonusPriority { get; init; } = 0;
    public bool AddPerceptionModifier { get; init; } = false;
    public bool SilverPhysicalVsSpecialized { get; init; } = false;
    public string PeriodicHealingStatusId { get; init; } = "";
    public int PeriodicHealingMultiplierPercent { get; init; } = 100;
    public int SpecializedPeriodicHealingMultiplierPercent { get; init; } = 100;
    public int WoundDurationTu { get; init; } = 120;
    public bool GrantRetargetToken { get; init; } = false;
    public EquipmentHuntRetargetPolicyKind RetargetPolicy { get; init; } = EquipmentHuntRetargetPolicyKind.NextNormalAction;
    public int RetargetTokenDurationTu { get; init; } = 0;
    public bool RequirePersonalObservation { get; init; } = false;
    public int ConditionalArmorClassBonus { get; init; } = 0;
    public int LowestVisibleHpAttackBonus { get; init; } = 0;
    public int AlliedPreyAttackBonus { get; init; } = 0;
    public int AuraRadius { get; init; } = 0;
}
