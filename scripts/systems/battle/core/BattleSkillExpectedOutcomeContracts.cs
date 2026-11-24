using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleExpectedSaveEstimate
{
    internal bool HasSave { get; init; }
    internal int DamageBeforeSave { get; init; }
    internal int DamageAfterSaveEstimate { get; init; }
    internal int DamageOnSaveFailure { get; init; }
    internal int DamageOnSaveSuccess { get; init; }
    internal bool SavePartialOnSuccess { get; init; }
    internal int SaveSuccessProbabilityBasisPoints { get; init; }
    internal int SaveSuccessRatePercent { get; init; }
    internal int SaveFailureProbabilityBasisPoints { get; init; }
    internal int Dc { get; init; }
    internal string Ability { get; init; } = "";
    internal string SaveTag { get; init; } = "";
    internal string AdvantageState { get; init; } = "";
    internal int AbilityValue { get; init; }
    internal int AbilityModifier { get; init; }
    internal int Bonus { get; init; }
    internal bool Immune { get; init; }
    internal int HitCount { get; init; } = 1;

    internal BattleExpectedSaveEstimate Scaled(int hitCount)
    {
        int safeHitCount = Math.Max(hitCount, 1);
        return new BattleExpectedSaveEstimate
        {
            HasSave = HasSave,
            DamageBeforeSave = DamageBeforeSave * safeHitCount,
            DamageAfterSaveEstimate = DamageAfterSaveEstimate * safeHitCount,
            DamageOnSaveFailure = DamageOnSaveFailure * safeHitCount,
            DamageOnSaveSuccess = DamageOnSaveSuccess * safeHitCount,
            SavePartialOnSuccess = SavePartialOnSuccess,
            SaveSuccessProbabilityBasisPoints = SaveSuccessProbabilityBasisPoints,
            SaveSuccessRatePercent = SaveSuccessRatePercent,
            SaveFailureProbabilityBasisPoints = SaveFailureProbabilityBasisPoints,
            Dc = Dc,
            Ability = Ability,
            SaveTag = SaveTag,
            AdvantageState = AdvantageState,
            AbilityValue = AbilityValue,
            AbilityModifier = AbilityModifier,
            Bonus = Bonus,
            Immune = Immune,
            HitCount = Math.Max(HitCount, 1) * safeHitCount,
        };
    }

    internal static BattleExpectedSaveEstimate FromPreviewSaveEstimate(
        BattleDamagePreviewSaveEstimate source
    )
    {
        if (source == null || !source.HasSave)
        {
            return null;
        }
        return new BattleExpectedSaveEstimate
        {
            HasSave = true,
            DamageBeforeSave = source.DamageBeforeSave,
            DamageAfterSaveEstimate = source.DamageAfterSaveEstimate,
            DamageOnSaveFailure = source.DamageOnSaveFailure,
            DamageOnSaveSuccess = source.DamageOnSaveSuccess,
            SavePartialOnSuccess = source.SavePartialOnSuccess,
            SaveSuccessProbabilityBasisPoints = source.SaveSuccessProbabilityBasisPoints,
            SaveSuccessRatePercent = source.SaveSuccessRatePercent,
            SaveFailureProbabilityBasisPoints = source.SaveFailureProbabilityBasisPoints,
            Dc = source.Dc,
            Ability = source.Ability,
            SaveTag = source.SaveTag,
            AdvantageState = source.AdvantageState,
            AbilityValue = source.AbilityValue,
            AbilityModifier = source.AbilityModifier,
            Bonus = source.Bonus,
            Immune = source.Immune,
            HitCount = 1,
        };
    }
}

internal sealed class BattleExpectedDamageBreakdown
{
    internal int PeriodicHealingDenied { get; set; }
    internal int HpDamage { get; set; }
    internal int Damage { get; set; }
    internal int PostSaveDamage { get; init; }
    internal int IncomingBudgetDamage { get; init; }
    internal int ShieldAbsorbed { get; init; }
    internal bool ShieldBroken { get; init; }
    internal bool StableLethal { get; set; }
    internal int LethalProbabilityBasisPoints { get; set; }
    internal IReadOnlyList<BattleExpectedSaveEstimate> SaveEstimates { get; init; } =
        Array.Empty<BattleExpectedSaveEstimate>();
    internal IReadOnlyList<object> DamageEvents { get; init; } = Array.Empty<object>();
    internal IReadOnlyList<object> Diagnostics { get; init; } = Array.Empty<object>();
}

internal sealed class BattleTargetExpectedOutcome
{
    internal StringName TargetUnitId { get; init; } = "";
    internal bool IsEmpty { get; init; } = true;
    internal int Damage { get; init; }
    internal int RetimedDamage { get; init; }
    internal int PostSaveDamage { get; init; }
    internal int ShieldAbsorbed { get; init; }
    internal bool StableLethal { get; init; }
    internal int LethalProbabilityBasisPoints { get; init; }
    internal bool HasTypedLethalPreview { get; init; }
    internal bool IsExecute { get; init; }
    internal int KillProbabilityBasisPoints { get; init; }
    internal bool SoulFractureApplied { get; init; }
    internal int Healing { get; init; }
    internal int ShieldGainBasisPoints { get; init; }
    internal int EquipmentDurabilityLossBasisPoints { get; init; }
    internal int EquipmentDestructionProbabilityBasisPoints { get; init; }
    internal int HarmfulStatusCount { get; init; }
    internal int BeneficialStatusCount { get; init; }
    internal int HarmfulControlCount { get; init; }
    internal int BeneficialControlCount { get; init; }
    internal int HarmfulControlProbabilityBasisPoints { get; init; }
    internal int TerrainEffectCount { get; init; }
    internal int HeightDelta { get; init; }
    internal int EnemyMpDrained { get; init; }
    internal int SelfMpRestored { get; init; }
    internal IReadOnlyList<BattleExpectedSaveEstimate> SaveEstimates { get; init; } =
        Array.Empty<BattleExpectedSaveEstimate>();
    internal IReadOnlyList<BattleExpectedDamageBreakdown> DamageEstimates { get; init; } =
        Array.Empty<BattleExpectedDamageBreakdown>();
}

internal readonly record struct BattleRedirectedDamageExpectedOutcome(
    StringName TargetUnitId,
    int RedirectedDamage,
    int RawRedirectedDamage,
    int LethalProbabilityBasisPoints,
    bool StableLethal,
    bool WasPlannedTarget
);

internal readonly record struct BattleCommandEquipmentStatusExpectedOutcome(
    StringName TargetUnitId,
    int HarmfulStatusProbabilityBasisPoints
);

internal readonly record struct BattleAmbushTargetDamageDelta(
    StringName TargetUnitId,
    int DeltaHpDamage
);

internal sealed class BattleAmbushExpectedOutcome
{
    internal int CompletionInvisibilityProbabilityBasisPoints { get; init; }
    internal IReadOnlyList<BattleAmbushStatusPreview> StatusPreviews { get; init; } =
        Array.Empty<BattleAmbushStatusPreview>();
    internal IReadOnlyList<BattleAmbushTargetDamageDelta> TargetDamageDeltas { get; init; } =
        Array.Empty<BattleAmbushTargetDamageDelta>();
}

internal sealed class BattleSkillExpectedOutcomePreview
{
    internal IReadOnlyList<StringName> PlannedTargetUnitIds { get; init; } =
        Array.Empty<StringName>();
    internal IReadOnlyList<BattleTargetExpectedOutcome> TargetOutcomes { get; init; } =
        Array.Empty<BattleTargetExpectedOutcome>();
    internal IReadOnlyList<BattleRedirectedDamageExpectedOutcome> RedirectedOutcomes { get; init; } =
        Array.Empty<BattleRedirectedDamageExpectedOutcome>();
    internal IReadOnlyList<BattleCommandEquipmentStatusExpectedOutcome>
        CommandEquipmentStatusOutcomes { get; init; } =
        Array.Empty<BattleCommandEquipmentStatusExpectedOutcome>();
    internal BattleAmbushExpectedOutcome AmbushOutcome { get; init; }
    internal bool HasRandomChainOutcomes { get; init; }
    internal IReadOnlyList<StringName> RandomChainCandidateUnitIds { get; init; } =
        Array.Empty<StringName>();
    internal int RandomChainMaxHitsPerTarget { get; init; }
    internal int RandomChainMaxAttemptCount { get; init; }
    internal IReadOnlyList<BattleTargetExpectedOutcome> RandomChainCandidateOutcomes { get; init; } =
        Array.Empty<BattleTargetExpectedOutcome>();
    internal IReadOnlyList<StringName> AppliedStatusIds { get; init; } =
        Array.Empty<StringName>();
    internal int HitRatePercent { get; init; } = 100;
    internal int HitPayoffProbabilityBasisPoints { get; init; } = 10000;
    internal bool UsesExactStageExpectedPayoff { get; init; }
    internal ulong StateFingerprint { get; init; }
}
