using System;
using System.Collections.Generic;
using Godot;

public enum BattleSaveDegreeKind
{
    Unknown = 0,
    CriticalFailure,
    Failure,
    Success,
    CriticalSuccess,
}

public readonly record struct BattleSaveSource(
    StringName SourceId,
    string Type,
    StringName Tag,
    StringName Mode
)
{
    internal Dictionary<string, object> ToTraceDictionary()
    {
        return new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["source_id"] = SourceId.ToString(),
            ["type"] = Type ?? "",
            ["tag"] = Tag.ToString(),
            ["mode"] = Mode.ToString(),
        };
    }

}

public readonly struct BattleSaveContext
{
    private static readonly int[] EmptyRollOverrides = Array.Empty<int>();
    private readonly int[] _saveRollOverrides;

    public StringName SkillId { get; }
    internal BattleState BattleState { get; }
    internal IBattleEquipmentSaveModifierQuery EquipmentSaveModifierQuery { get; }
    internal IBattleEquipmentSaveModifierSink EquipmentSaveModifierSink { get; }
    internal bool IsPreview { get; }
    internal BattleDamageOriginKind DamageOriginKind { get; }
    internal bool IncludesForcedMoveRider { get; }
    internal BattleRootDamageCommandState RootCommand { get; }

    public IReadOnlyList<int> SaveRollOverrides => _saveRollOverrides ?? EmptyRollOverrides;

    public static BattleSaveContext Empty => default;

    public BattleSaveContext(StringName skillId, IReadOnlyList<int> saveRollOverrides)
        : this(
            skillId,
            saveRollOverrides,
            null,
            null,
            null,
            false,
            BattleDamageOriginKind.Unknown
        )
    {
    }

    private BattleSaveContext(
        StringName skillId,
        IReadOnlyList<int> saveRollOverrides,
        BattleState battleState,
        IBattleEquipmentSaveModifierQuery equipmentSaveModifierQuery,
        IBattleEquipmentSaveModifierSink equipmentSaveModifierSink,
        bool isPreview,
        BattleDamageOriginKind damageOriginKind,
        bool includesForcedMoveRider = false,
        BattleRootDamageCommandState rootCommand = null
    )
    {
        SkillId = skillId ?? new StringName("");
        _saveRollOverrides = CopyRollOverrides(saveRollOverrides);
        BattleState = battleState;
        EquipmentSaveModifierQuery = equipmentSaveModifierQuery;
        EquipmentSaveModifierSink = equipmentSaveModifierSink;
        IsPreview = isPreview;
        DamageOriginKind = damageOriginKind;
        IncludesForcedMoveRider = includesForcedMoveRider;
        RootCommand = rootCommand;
    }

    public static BattleSaveContext ForSkill(StringName skillId) =>
        new(skillId, EmptyRollOverrides);

    public static BattleSaveContext WithSaveRollOverride(
        int saveRollOverride,
        StringName skillId = default
    ) => new(skillId, new[] { saveRollOverride });

    public static BattleSaveContext WithSaveRollOverrides(
        IReadOnlyList<int> saveRollOverrides,
        StringName skillId = default
    ) => new(skillId, saveRollOverrides);

    internal BattleSaveContext WithEquipmentSaveModifierPorts(
        BattleState battleState,
        IBattleEquipmentSaveModifierQuery query,
        IBattleEquipmentSaveModifierSink sink,
        bool isPreview,
        BattleDamageOriginKind damageOriginKind = BattleDamageOriginKind.Unknown
    ) => new(
        SkillId,
        SaveRollOverrides,
        battleState,
        query,
        sink,
        isPreview,
        damageOriginKind,
        IncludesForcedMoveRider, RootCommand
    );

    internal BattleSaveContext WithForcedMoveRider(bool includesForcedMoveRider = true) => new(
        SkillId, SaveRollOverrides, BattleState, EquipmentSaveModifierQuery,
        EquipmentSaveModifierSink, IsPreview, DamageOriginKind, includesForcedMoveRider, RootCommand);

    internal BattleSaveContext WithRootCommand(BattleRootDamageCommandState rootCommand) => new(
        SkillId, SaveRollOverrides, BattleState, EquipmentSaveModifierQuery,
        EquipmentSaveModifierSink, IsPreview, DamageOriginKind, IncludesForcedMoveRider, rootCommand);

    private static int[] CopyRollOverrides(IReadOnlyList<int> saveRollOverrides)
    {
        if (saveRollOverrides == null || saveRollOverrides.Count == 0)
        {
            return EmptyRollOverrides;
        }

        int[] result = new int[saveRollOverrides.Count];
        for (int index = 0; index < saveRollOverrides.Count; index++)
        {
            result[index] = Math.Clamp(saveRollOverrides[index], 1, 20);
        }
        return result;
    }
}

public readonly record struct BattleSaveResult(
    bool HasSave,
    bool Immune,
    bool Success,
    int NaturalRoll,
    int RollTotal,
    int Dc,
    StringName Ability,
    StringName SaveTag,
    StringName AdvantageState,
    int AbilityValue,
    int AbilityModifier,
    int Bonus,
    IReadOnlyList<BattleSaveSource> Sources
)
{
    public BattleSaveDegreeKind Degree { get; init; }
    public bool WasRerolled { get; init; }
    public int InitialNaturalRoll { get; init; }
    public int InitialRollTotal { get; init; }
    public BattleSaveDegreeKind InitialDegree { get; init; }
    public StringName RerollSourceId { get; init; } = "";

    public static BattleSaveResult Empty(StringName advantageState)
    {
        return new BattleSaveResult(
            false,
            false,
            false,
            0,
            0,
            0,
            "",
            "",
            advantageState,
            0,
            0,
            0,
            Array.Empty<BattleSaveSource>()
        );
    }

}

public readonly record struct BattleSaveProbabilityResult(
    bool HasSave,
    bool Immune,
    int SuccessProbabilityBasisPoints,
    int FailureProbabilityBasisPoints,
    int Dc,
    StringName Ability,
    StringName SaveTag,
    StringName AdvantageState,
    int AbilityValue,
    int AbilityModifier,
    int Bonus,
    IReadOnlyList<BattleSaveSource> Sources
)
{
    public int PredeterminedNaturalRoll { get; init; }
    public bool RerollAvailable { get; init; }
    public StringName RerollSourceId { get; init; } = "";
    public int SingleRollSuccessProbabilityBasisPoints { get; init; }
    internal int RerollSuccessProbabilityBasisPoints { get; init; }
    internal BattleEquipmentSaveModifierCandidate RerollCandidate { get; init; }
    internal BattleEquipmentSaveModifierCandidate AdvantageCandidate { get; init; }

    public static BattleSaveProbabilityResult Empty(StringName advantageState)
    {
        return new BattleSaveProbabilityResult(
            false,
            false,
            0,
            10000,
            0,
            "",
            "",
            advantageState,
            0,
            0,
            0,
            Array.Empty<BattleSaveSource>()
        );
    }

}

public static class BattleSaveResolver
{
    private static readonly StringName AdvantageStateNormal =
        BattleSaveContentRules.ToStringName(BattleSaveAdvantageStateKind.Normal);
    private static readonly StringName AdvantageStateAdvantage =
        BattleSaveContentRules.ToStringName(BattleSaveAdvantageStateKind.Advantage);
    private static readonly StringName AdvantageStateDisadvantage =
        BattleSaveContentRules.ToStringName(BattleSaveAdvantageStateKind.Disadvantage);
    private static readonly StringName SaveModeImmunity = "immunity";

    private static readonly StringName StrengthModifier = "strength_modifier";
    private static readonly StringName AgilityModifier = "agility_modifier";
    private static readonly StringName ConstitutionModifier = "constitution_modifier";
    private static readonly StringName PerceptionModifier = "perception_modifier";
    private static readonly StringName IntelligenceModifier = "intelligence_modifier";
    private static readonly StringName WillpowerModifier = "willpower_modifier";
    private static readonly StringName SpellProficiencyBonus = "spell_proficiency_bonus";

    private const int SpellSaveDcBase = 8;

    private sealed class BattleSaveTagState
    {
        public bool Immune { get; set; }
        public bool Advantage { get; set; }
        public bool Disadvantage { get; set; }
        public List<BattleSaveSource> Sources { get; } = new();
    }

    private static void ApplyStatusSemanticImmunity(BattleUnitState target,
        CombatEffectDefinition effect, BattleSaveTagState state, BattleState battle = null)
    {
        if (state.Immune || effect?.EffectType != "status") return;
        if (BattleEquipmentResourceRules.IsStatusImmune(battle, target, effect.StatusId))
        { state.Immune = true; return; }
        StringName tag = BattleStatusSemanticTable.GetApplicationImmunityTag(effect.StatusId);
        if (tag == "" || tag == effect.SaveTag) return;
        BattleSaveTagState semantic = CollectSaveTagState(target, tag);
        if (!semantic.Immune) return;
        state.Immune = true;
        foreach (BattleSaveSource source in semantic.Sources)
            if (source.Mode == SaveModeImmunity) state.Sources.Add(source);
    }

    public static BattleSaveResult ResolveSaveResult(
        BattleUnitState source_unit,
        BattleUnitState target_unit,
        CombatEffectDefinition effect_definition,
        BattleSaveContext context = default,
        int additionalSaveBonus = 0
    )
    {
        int resolvedDc = ResolveSaveDc(source_unit, effect_definition, context);
        if (target_unit == null || effect_definition == null || resolvedDc <= 0)
        {
            return BattleSaveResult.Empty(AdvantageStateNormal);
        }

        StringName saveTag = ToStringName(effect_definition.SaveTag);
        StringName saveAbility = ToStringName(effect_definition.SaveAbility);
        BattleSaveTagState tagState = CollectSaveTagState(target_unit, saveTag);
        ApplyStatusSemanticImmunity(target_unit, effect_definition, tagState, context.BattleState);
        int insightPenalty = BattleEquipmentInsightRules.SavePenalty(source_unit, target_unit,
            effect_definition, context, tagState.Immune, commit: !context.IsPreview);
        if (tagState.Immune)
        {
            BattleSaveResult immuneResult = new(
                true,
                true,
                true,
                0,
                0,
                resolvedDc,
                saveAbility,
                saveTag,
                AdvantageStateNormal,
                GetTargetAbilityValue(target_unit, saveAbility),
                GetTargetAbilityModifier(target_unit, saveAbility),
                0,
                tagState.Sources.ToArray()
            )
            {
                Degree = BattleSaveDegreeKind.CriticalSuccess,
            };
            ConsumeOneShotSaveStatuses(target_unit);
            return immuneResult;
        }

        bool hasPredetermined = BattlePredeterminedRollRules.TryConsume(context.BattleState,
            target_unit, PredeterminedCheckKind.SavingThrow, out var predetermined);
        BattleEquipmentSaveModifierContext modifierContext =
            CreateEquipmentSaveModifierContext(
                source_unit,
                target_unit,
                effect_definition,
                saveAbility,
                saveTag,
                context,
                isPreview: context.IsPreview
            );
        IReadOnlyList<BattleEquipmentSaveModifierCandidate> equipmentSaveModifiers = null;
        if (!hasPredetermined) ApplyEquipmentSaveModifier(
            modifierContext,
            context,
            tagState,
            commitUsage: !context.IsPreview,
            equipmentSaveModifiers: ref equipmentSaveModifiers
        );

        StringName advantageState = ResolveAdvantageState(tagState);
        int abilityValue = GetTargetAbilityValue(target_unit, saveAbility);
        int abilityModifier = GetTargetAbilityModifier(target_unit, saveAbility);
        int saveBonus =
            GetStatusAndTraitSaveBonus(target_unit, saveTag, saveAbility)
            + BattleEquipmentDefenseRules.SaveBonus(target_unit, context.BattleState?.timeline?.current_tu ?? 0,
                context.IncludesForcedMoveRider || effect_definition.EffectKind == BattleEffectKind.ForcedMove || effect_definition.ForcedMoveModeKind != BattleForcedMoveMode.Unknown,
                effect_definition.StatusId == "prone" || effect_definition.SaveFailureStatusId == "prone")
            + additionalSaveBonus
            + insightPenalty
            + BattleEquipmentCheckAuraRules.CollectSaveBonus(
                modifierContext,
                context.EquipmentSaveModifierQuery
            );
        if (hasPredetermined) advantageState = AdvantageStateNormal;
        int initialNaturalRoll = hasPredetermined ? predetermined.NaturalRoll : RollSaveDie(advantageState, context, 0);
        int initialRollTotal = initialNaturalRoll + abilityModifier + saveBonus;
        bool initialSuccess = DoesNaturalSaveRollSucceed(
            initialNaturalRoll,
            resolvedDc,
            abilityModifier,
            saveBonus
        );
        int naturalRoll = initialNaturalRoll;
        int rollTotal = initialRollTotal;
        bool success = initialSuccess;
        BattleEquipmentSaveModifierResolution rerollResolution =
            BattleEquipmentSaveModifierResolution.None;
        if (!initialSuccess && !hasPredetermined)
        {
            rerollResolution = BattleEquipmentSaveModifierService.ResolveFailedSaveReroll(
                modifierContext,
                equipmentSaveModifiers ??= CollectEquipmentSaveModifiers(
                    modifierContext, context.EquipmentSaveModifierQuery),
                context.EquipmentSaveModifierSink,
                commitUsage: !context.IsPreview
            );
            if (rerollResolution.RerollsFailure)
            {
                naturalRoll = RollSaveDie(
                    advantageState,
                    context,
                    RollCountForAdvantageState(advantageState)
                );
                rollTotal = naturalRoll + abilityModifier + saveBonus;
                success = DoesNaturalSaveRollSucceed(
                    naturalRoll,
                    resolvedDc,
                    abilityModifier,
                    saveBonus
                );
                AppendEquipmentSaveSource(
                    tagState,
                    rerollResolution.Candidate,
                    "reroll_on_failure"
                );
            }
        }
        BattleSaveResult result = new(
            true,
            false,
            success,
            naturalRoll,
            rollTotal,
            resolvedDc,
            saveAbility,
            saveTag,
            advantageState,
            abilityValue,
            abilityModifier,
            saveBonus,
            tagState.Sources.ToArray()
        )
        {
            Degree = ResolveSaveDegree(naturalRoll, rollTotal, resolvedDc),
            WasRerolled = rerollResolution.RerollsFailure,
            InitialNaturalRoll = initialNaturalRoll,
            InitialRollTotal = initialRollTotal,
            InitialDegree = ResolveSaveDegree(
                initialNaturalRoll,
                initialRollTotal,
                resolvedDc
            ),
            RerollSourceId = ResolveEquipmentSaveSourceId(rerollResolution.Candidate),
        };
        ConsumeOneShotSaveStatuses(target_unit);
        BattlePredeterminedRollRules.Complete(context.BattleState, predetermined);
        return result;
    }

    private static void ConsumeOneShotSaveStatuses(BattleUnitState targetUnit)
    {
        if (targetUnit == null)
            return;
        List<StringName> consumedStatusIds = new();
        foreach (StringName statusId in targetUnit.GetSortedStatusEffectIdsTyped())
        {
            BattleStatusEffectState status = targetUnit.GetStatusEffect(statusId);
            if (status?.consume_on_next_save == true)
                consumedStatusIds.Add(statusId);
        }
        foreach (StringName statusId in consumedStatusIds)
            targetUnit.EraseStatusEffect(statusId);
    }

    internal static BattleSaveDegreeKind ResolveSaveDegree(int naturalRoll, int rollTotal, int dc)
    {
        // 基线：total < DC 为 failure，否则 success；natural 1 降一级，natural 20 升一级。
        int degreeStep = rollTotal >= dc ? 2 : 1;
        if (naturalRoll <= 1)
        {
            degreeStep -= 1;
        }
        if (naturalRoll >= 20)
        {
            degreeStep += 1;
        }
        degreeStep = Math.Clamp(degreeStep, 0, 3);
        return degreeStep switch
        {
            0 => BattleSaveDegreeKind.CriticalFailure,
            1 => BattleSaveDegreeKind.Failure,
            2 => BattleSaveDegreeKind.Success,
            _ => BattleSaveDegreeKind.CriticalSuccess,
        };
    }

    public static BattleSaveProbabilityResult EstimateSaveSuccessProbabilityResult(
        BattleUnitState source_unit,
        BattleUnitState target_unit,
        CombatEffectDefinition effect_definition,
        BattleSaveContext context = default,
        int additionalSaveBonus = 0
    )
    {
        int resolvedDc = ResolveSaveDc(source_unit, effect_definition, context);
        if (target_unit == null || effect_definition == null || resolvedDc <= 0)
        {
            return BattleSaveProbabilityResult.Empty(AdvantageStateNormal);
        }

        StringName saveTag = ToStringName(effect_definition.SaveTag);
        StringName saveAbility = ToStringName(effect_definition.SaveAbility);
        int abilityValue = GetTargetAbilityValue(target_unit, saveAbility);
        int abilityModifier = GetTargetAbilityModifier(target_unit, saveAbility);
        BattleSaveTagState tagState = CollectSaveTagState(target_unit, saveTag);
        ApplyStatusSemanticImmunity(target_unit, effect_definition, tagState, context.BattleState);
        if (tagState.Immune)
        {
            return new BattleSaveProbabilityResult(
                true,
                true,
                10000,
                0,
                resolvedDc,
                saveAbility,
                saveTag,
                AdvantageStateNormal,
                abilityValue,
                abilityModifier,
                0,
                tagState.Sources.ToArray()
            );
        }

        BattleEquipmentSaveModifierContext modifierContext =
            CreateEquipmentSaveModifierContext(
                source_unit,
                target_unit,
                effect_definition,
                saveAbility,
                saveTag,
                context,
                isPreview: true
            );
        var predetermined = BattlePredeterminedRollRules.Peek(context.BattleState,
            target_unit, PredeterminedCheckKind.SavingThrow);
        IReadOnlyList<BattleEquipmentSaveModifierCandidate> equipmentSaveModifiers = null;
        BattleEquipmentSaveModifierCandidate advantageCandidate = predetermined != null ? null : ApplyEquipmentSaveModifier(
            modifierContext,
            context,
            tagState,
            commitUsage: false,
            equipmentSaveModifiers: ref equipmentSaveModifiers
        );

        StringName advantageState = ResolveAdvantageState(tagState);
        int saveBonus =
            GetStatusAndTraitSaveBonus(target_unit, saveTag, saveAbility)
            + BattleEquipmentDefenseRules.SaveBonus(target_unit, context.BattleState?.timeline?.current_tu ?? 0,
                context.IncludesForcedMoveRider || effect_definition.EffectKind == BattleEffectKind.ForcedMove || effect_definition.ForcedMoveModeKind != BattleForcedMoveMode.Unknown,
                effect_definition.StatusId == "prone" || effect_definition.SaveFailureStatusId == "prone")
            + BattleEquipmentCheckAuraRules.CollectSaveBonus(
                modifierContext,
                context.EquipmentSaveModifierQuery
            )
            + additionalSaveBonus
            + BattleEquipmentInsightRules.SavePenalty(source_unit, target_unit, effect_definition,
                context, immune: false, commit: false);
        if (predetermined != null) advantageState = AdvantageStateNormal;
        int singleRollSuccessBasisPoints = predetermined != null
            ? (DoesNaturalSaveRollSucceed(predetermined.NaturalRoll, resolvedDc, abilityModifier, saveBonus) ? 10000 : 0)
            : EstimateSuccessProbabilityBasisPoints(
            advantageState,
            resolvedDc,
            abilityModifier,
            saveBonus,
            context,
            0
        );
        BattleEquipmentSaveModifierResolution rerollResolution =
            predetermined != null ? BattleEquipmentSaveModifierResolution.None : BattleEquipmentSaveModifierService.ResolveFailedSaveReroll(
                modifierContext,
                equipmentSaveModifiers ??= CollectEquipmentSaveModifiers(
                    modifierContext, context.EquipmentSaveModifierQuery),
                null,
                commitUsage: false
            );
        int successBasisPoints = singleRollSuccessBasisPoints;
        int rerollSuccessBasisPoints = 0;
        if (rerollResolution.RerollsFailure)
        {
            rerollSuccessBasisPoints = EstimateSuccessProbabilityBasisPoints(
                advantageState,
                resolvedDc,
                abilityModifier,
                saveBonus,
                context,
                RollCountForAdvantageState(advantageState)
            );
            int initialFailureBasisPoints = Math.Max(
                10000 - singleRollSuccessBasisPoints,
                0
            );
            successBasisPoints = Math.Clamp(
                singleRollSuccessBasisPoints
                    + Mathf.RoundToInt(
                        initialFailureBasisPoints * rerollSuccessBasisPoints / 10000.0f
                    ),
                0,
                10000
            );
            AppendEquipmentSaveSource(
                tagState,
                rerollResolution.Candidate,
                "reroll_on_failure"
            );
        }
        return new BattleSaveProbabilityResult(
            true,
            false,
            successBasisPoints,
            Math.Max(10000 - successBasisPoints, 0),
            resolvedDc,
            saveAbility,
            saveTag,
            advantageState,
            abilityValue,
            abilityModifier,
            saveBonus,
            tagState.Sources.ToArray()
        )
        {
            RerollAvailable = rerollResolution.RerollsFailure,
            PredeterminedNaturalRoll = predetermined?.NaturalRoll ?? 0,
            RerollSourceId = ResolveEquipmentSaveSourceId(rerollResolution.Candidate),
            SingleRollSuccessProbabilityBasisPoints = singleRollSuccessBasisPoints,
            RerollSuccessProbabilityBasisPoints = rerollSuccessBasisPoints,
            RerollCandidate = rerollResolution.Candidate,
            AdvantageCandidate = advantageCandidate,
        };
    }

    public static int ResolveSaveDc(
        BattleUnitState source_unit,
        CombatEffectDefinition effect_definition,
        BattleSaveContext context = default
    )
    {
        if (effect_definition == null)
        {
            return 0;
        }
        if (effect_definition.SaveDcModeKind == BattleSaveDcMode.CharacterLevel)
        {
            int level = source_unit?.CharacterLevel ?? 1;
            if (source_unit != null && context.RootCommand?.AcceptedCharacterLevels.TryGetValue(source_unit.unit_id, out int acceptedLevel) == true)
                level = acceptedLevel;
            return effect_definition.GetSaveDcForCharacterLevel(level);
        }
        int lockedSkillHitBonus = GetSkillLockHitBonusFromContext(source_unit, context);
        if (effect_definition.SaveDcModeKind == BattleSaveDcMode.CasterSpell)
        {
            int casterDc = ResolveCasterSpellSaveDc(source_unit, effect_definition);
            return casterDc > 0
                ? casterDc + effect_definition.SaveDcBonus + lockedSkillHitBonus
                    + (context.DamageOriginKind == BattleDamageOriginKind.MainDirectEffect
                        && source_unit?.EquipmentSpellCast is { IsEquipmentTriggered: false } spellCast && spellCast.SkillId == context.SkillId
                        ? spellCast.SaveBonus(effect_definition) : 0)
                : 0;
        }

        int staticDc = Math.Max(effect_definition.SaveDc, 0);
        return staticDc > 0 ? staticDc + lockedSkillHitBonus : 0;
    }

    public static bool IsImmune(BattleUnitState unit_state, StringName save_tag)
    {
        return CollectSaveTagState(unit_state, save_tag).Immune;
    }

    private static int ResolveCasterSpellSaveDc(
        BattleUnitState sourceUnit,
        CombatEffectDefinition effectDefinition
    )
    {
        if (sourceUnit == null || sourceUnit.attribute_snapshot == null || effectDefinition == null)
        {
            return 0;
        }
        StringName sourceAbility = ToStringName(effectDefinition.SaveDcSourceAbility);
        if (IsEmpty(sourceAbility))
        {
            return 0;
        }
        int abilityModifier = GetSourceAbilityModifier(sourceUnit, sourceAbility);
        int proficiencyBonus = GetSourceSpellProficiencyBonus(sourceUnit);
        return Math.Max(SpellSaveDcBase + abilityModifier + proficiencyBonus, 1);
    }

    private static BattleSaveTagState CollectSaveTagState(
        BattleUnitState unitState,
        StringName saveTag
    )
    {
        var state = new BattleSaveTagState();
        if (unitState == null || IsEmpty(saveTag))
        {
            return state;
        }

        // 豁免标签语义写死:字段即语义,值只接受裸 save tag(如 "poison"),
        // 不存在 "*_advantage/_disadvantage/_immunity" 后缀解析——后缀写法由
        // 各内容注册层在加载期拒绝。
        BattleUnitSaveModifierReadView saveModifiers =
            unitState.GetSaveModifiersReadViewTyped();
        ApplySaveTagValues(
            state,
            saveModifiers.AdvantageTags,
            saveTag,
            "unit",
            "save_advantage_tags",
            AdvantageStateAdvantage
        );
        ApplySaveTagValues(
            state,
            saveModifiers.DisadvantageTags,
            saveTag,
            "unit",
            "save_disadvantage_tags",
            AdvantageStateDisadvantage
        );
        ApplySaveTagValues(
            state,
            saveModifiers.ImmunityTags,
            saveTag,
            "unit",
            "save_immunity_tags",
            SaveModeImmunity
        );
        foreach (StringName statusId in unitState.GetSortedStatusEffectIdsTyped())
        {
            BattleStatusEffectState statusEntry = unitState.GetStatusEffect(statusId);
            if (statusEntry == null)
            {
                continue;
            }
            ApplySaveTagValues(
                state,
                statusEntry.save_advantage_tags,
                saveTag,
                statusId,
                "save_advantage_tags",
                AdvantageStateAdvantage
            );
            ApplySaveTagValues(
                state,
                statusEntry.save_disadvantage_tags,
                saveTag,
                statusId,
                "save_disadvantage_tags",
                AdvantageStateDisadvantage
            );
            ApplySaveTagValues(
                state,
                statusEntry.save_immunity_tags,
                saveTag,
                statusId,
                "save_immunity_tags",
                SaveModeImmunity
            );
        }
        return state;
    }

    private static BattleEquipmentSaveModifierCandidate ApplyEquipmentSaveModifier(
        BattleEquipmentSaveModifierContext modifierContext,
        BattleSaveContext saveContext,
        BattleSaveTagState tagState,
        bool commitUsage,
        ref IReadOnlyList<BattleEquipmentSaveModifierCandidate> equipmentSaveModifiers
    )
    {
        if (tagState == null || tagState.Immune || tagState.Advantage)
            return null;

        BattleEquipmentSaveModifierResolution resolution =
            BattleEquipmentSaveModifierService.Resolve(
                modifierContext,
                tagState.Advantage,
                equipmentSaveModifiers ??= CollectEquipmentSaveModifiers(
                    modifierContext, saveContext.EquipmentSaveModifierQuery),
                saveContext.EquipmentSaveModifierSink,
                commitUsage
            );
        if (!resolution.GrantsAdvantage || resolution.Candidate?.Definition == null)
            return null;

        tagState.Advantage = true;
        AppendEquipmentSaveSource(
            tagState,
            resolution.Candidate,
            AdvantageStateAdvantage
        );
        return resolution.Candidate;
    }

    private static IReadOnlyList<BattleEquipmentSaveModifierCandidate>
        CollectEquipmentSaveModifiers(
            BattleEquipmentSaveModifierContext modifierContext,
            IBattleEquipmentSaveModifierQuery query
        ) => query?.CollectSaveModifiers(modifierContext)
            ?? Array.Empty<BattleEquipmentSaveModifierCandidate>();

    private static BattleEquipmentSaveModifierContext CreateEquipmentSaveModifierContext(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        StringName saveAbility,
        StringName saveTag,
        BattleSaveContext saveContext,
        bool isPreview
    ) => new()
    {
        SourceUnit = sourceUnit,
        TargetUnit = targetUnit,
        BattleState = saveContext.BattleState,
        SkillId = saveContext.SkillId,
        SaveAbility = saveAbility,
        SaveTag = saveTag,
        DamageTags = CollectEffectDamageTags(effectDefinition),
        DamageOriginKind = saveContext.DamageOriginKind,
        IsPreview = isPreview,
    };

    private static void AppendEquipmentSaveSource(
        BattleSaveTagState tagState,
        BattleEquipmentSaveModifierCandidate candidate,
        StringName mode
    )
    {
        if (tagState == null || candidate?.Definition == null)
            return;
        tagState.Sources.Add(
            new BattleSaveSource(
                ResolveEquipmentSaveSourceId(candidate),
                "equipment_save_modifier",
                candidate.Definition.ModifierId,
                mode
            )
        );
    }

    private static StringName ResolveEquipmentSaveSourceId(
        BattleEquipmentSaveModifierCandidate candidate
    )
    {
        if (candidate == null)
            return "";
        return candidate.EquipmentInstanceId != ""
            ? candidate.EquipmentInstanceId
            : candidate.Definition?.ModifierId ?? new StringName("");
    }

    private static IReadOnlyList<StringName> CollectEffectDamageTags(
        CombatEffectDefinition effectDefinition
    )
    {
        if (effectDefinition == null)
            return Array.Empty<StringName>();

        var result = new List<StringName>();
        AddUniqueNonEmpty(result, effectDefinition.DamageTag);
        foreach (StringName damageTag in effectDefinition.DamageTags ?? Array.Empty<StringName>())
            AddUniqueNonEmpty(result, damageTag);
        return result.AsReadOnly();
    }

    private static void AddUniqueNonEmpty(List<StringName> values, StringName value)
    {
        if (IsEmpty(value))
            return;
        foreach (StringName current in values)
            if (current == value)
                return;
        values.Add(value);
    }

    private static void ApplySaveTagValues(
        BattleSaveTagState state,
        IEnumerable<StringName> values,
        StringName saveTag,
        StringName sourceId,
        string sourceType,
        StringName mode
    )
    {
        if (values == null || IsEmpty(saveTag))
        {
            return;
        }
        foreach (StringName parsedValue in values)
            ApplySaveTagValue(
                state,
                parsedValue,
                saveTag,
                sourceId,
                sourceType,
                mode
            );
    }

    private static void ApplySaveTagValues(
        BattleSaveTagState state,
        BattleSaveModifierTagReadView values,
        StringName saveTag,
        StringName sourceId,
        string sourceType,
        StringName mode
    )
    {
        if (IsEmpty(saveTag))
            return;

        List<StringName>.Enumerator enumerator = values.GetEnumerator();
        while (enumerator.MoveNext())
        {
            ApplySaveTagValue(
                state,
                enumerator.Current,
                saveTag,
                sourceId,
                sourceType,
                mode
            );
        }
    }

    private static void ApplySaveTagValue(
        BattleSaveTagState state,
        StringName parsedValue,
        StringName saveTag,
        StringName sourceId,
        string sourceType,
        StringName mode
    )
    {
        if (parsedValue != saveTag)
            return;

        if (mode == AdvantageStateAdvantage)
        {
            state.Advantage = true;
        }
        else if (mode == AdvantageStateDisadvantage)
        {
            state.Disadvantage = true;
        }
        else if (mode == SaveModeImmunity)
        {
            state.Immune = true;
        }

        state.Sources.Add(
            new BattleSaveSource(
                sourceId,
                sourceType,
                parsedValue,
                mode
            )
        );
    }

    private static StringName ResolveAdvantageState(BattleSaveTagState tagState)
    {
        bool hasAdvantage = tagState?.Advantage ?? false;
        bool hasDisadvantage = tagState?.Disadvantage ?? false;
        if (hasAdvantage && !hasDisadvantage)
        {
            return AdvantageStateAdvantage;
        }
        if (hasDisadvantage && !hasAdvantage)
        {
            return AdvantageStateDisadvantage;
        }
        return AdvantageStateNormal;
    }

    private static int RollSaveDie(
        StringName advantageState,
        BattleSaveContext context,
        int rollOffset
    )
    {
        IReadOnlyList<int> rolls = context.SaveRollOverrides;
        if (rollOffset >= 0 && rolls.Count > rollOffset)
        {
            return SelectSaveRollForAdvantageState(advantageState, rolls, rollOffset);
        }
        int firstRoll = TrueRandomSeedService.RandiRange(1, 20);
        if (advantageState == AdvantageStateNormal)
        {
            return firstRoll;
        }
        int secondRoll = TrueRandomSeedService.RandiRange(1, 20);
        return advantageState == AdvantageStateAdvantage
            ? Math.Max(firstRoll, secondRoll)
            : Math.Min(firstRoll, secondRoll);
    }

    private static int SelectSaveRollForAdvantageState(
        StringName advantageState,
        IReadOnlyList<int> rolls,
        int rollOffset = 0
    )
    {
        if (rolls.Count <= rollOffset || rollOffset < 0)
        {
            return 1;
        }
        if (advantageState == AdvantageStateAdvantage && rolls.Count > rollOffset + 1)
        {
            return Math.Max(rolls[rollOffset], rolls[rollOffset + 1]);
        }
        if (advantageState == AdvantageStateDisadvantage && rolls.Count > rollOffset + 1)
        {
            return Math.Min(rolls[rollOffset], rolls[rollOffset + 1]);
        }
        return Math.Clamp(rolls[rollOffset], 1, 20);
    }

    private static int RollCountForAdvantageState(StringName advantageState) =>
        advantageState == AdvantageStateNormal ? 1 : 2;

    private static int EstimateSuccessProbabilityBasisPoints(
        StringName advantageState,
        int dc,
        int abilityModifier,
        int saveBonus,
        BattleSaveContext context,
        int rollOffset = 0
    )
    {
        IReadOnlyList<int> rolls = context.SaveRollOverrides;
        if (rolls.Count > rollOffset && rollOffset >= 0)
        {
            int selectedRoll = SelectSaveRollForAdvantageState(
                advantageState,
                rolls,
                rollOffset
            );
            return DoesNaturalSaveRollSucceed(selectedRoll, dc, abilityModifier, saveBonus)
                ? 10000
                : 0;
        }

        int successCount = 0;
        int totalCount = 0;
        if (advantageState == AdvantageStateAdvantage)
        {
            for (int firstRoll = 1; firstRoll <= 20; firstRoll++)
            {
                for (int secondRoll = 1; secondRoll <= 20; secondRoll++)
                {
                    totalCount++;
                    int naturalRoll = Math.Max(firstRoll, secondRoll);
                    if (DoesNaturalSaveRollSucceed(naturalRoll, dc, abilityModifier, saveBonus))
                    {
                        successCount++;
                    }
                }
            }
        }
        else if (advantageState == AdvantageStateDisadvantage)
        {
            for (int firstRoll = 1; firstRoll <= 20; firstRoll++)
            {
                for (int secondRoll = 1; secondRoll <= 20; secondRoll++)
                {
                    totalCount++;
                    int naturalRoll = Math.Min(firstRoll, secondRoll);
                    if (DoesNaturalSaveRollSucceed(naturalRoll, dc, abilityModifier, saveBonus))
                    {
                        successCount++;
                    }
                }
            }
        }
        else
        {
            for (int naturalRoll = 1; naturalRoll <= 20; naturalRoll++)
            {
                totalCount++;
                if (DoesNaturalSaveRollSucceed(naturalRoll, dc, abilityModifier, saveBonus))
                {
                    successCount++;
                }
            }
        }
        if (totalCount <= 0)
        {
            return 0;
        }
        return Math.Clamp(Mathf.RoundToInt((float)successCount * 10000.0f / totalCount), 0, 10000);
    }

    private static bool DoesNaturalSaveRollSucceed(
        int naturalRoll,
        int dc,
        int abilityModifier,
        int saveBonus
    )
    {
        if (naturalRoll <= 1)
        {
            return false;
        }
        if (naturalRoll >= 20)
        {
            return true;
        }
        return naturalRoll + abilityModifier + saveBonus >= dc;
    }

    private static int GetTargetAbilityValue(BattleUnitState targetUnit, StringName saveAbility)
    {
        if (targetUnit == null || targetUnit.attribute_snapshot == null || IsEmpty(saveAbility))
        {
            return 0;
        }
        return GetAttributeValue(targetUnit.attribute_snapshot, saveAbility);
    }

    private static int GetTargetAbilityModifier(BattleUnitState targetUnit, StringName saveAbility)
    {
        if (targetUnit == null || targetUnit.attribute_snapshot == null || IsEmpty(saveAbility))
        {
            return 0;
        }
        StringName modifierId = GetBaseAttributeModifierId(saveAbility);
        return IsEmpty(modifierId)
            ? 0
            : GetAttributeValue(targetUnit.attribute_snapshot, modifierId);
    }

    private static int GetSourceAbilityModifier(
        BattleUnitState sourceUnit,
        StringName sourceAbility
    )
    {
        if (sourceUnit == null || sourceUnit.attribute_snapshot == null || IsEmpty(sourceAbility))
        {
            return 0;
        }
        StringName modifierId = GetBaseAttributeModifierId(sourceAbility);
        return IsEmpty(modifierId)
            ? 0
            : GetAttributeValue(sourceUnit.attribute_snapshot, modifierId);
    }

    private static int GetSourceSpellProficiencyBonus(BattleUnitState sourceUnit)
    {
        if (sourceUnit == null || sourceUnit.attribute_snapshot == null)
        {
            return 0;
        }
        return Math.Max(GetAttributeValue(sourceUnit.attribute_snapshot, SpellProficiencyBonus), 0);
    }

    private static int GetSkillLockHitBonusFromContext(
        BattleUnitState sourceUnit,
        BattleSaveContext context
    )
    {
        if (sourceUnit == null)
        {
            return 0;
        }
        StringName skillId = context.SkillId;
        if (IsEmpty(skillId))
        {
            return 0;
        }
        return Math.Max(sourceUnit.GetKnownSkillLockHitBonusTyped(skillId), 0);
    }

    private static int GetUnitAbilitySaveBonus(BattleUnitState targetUnit, StringName saveAbility)
    {
        if (targetUnit == null || IsEmpty(saveAbility))
        {
            return 0;
        }
        return targetUnit.GetSaveBonusByAbilityTyped(saveAbility);
    }

    private static int GetStatusAndTraitSaveBonus(BattleUnitState unit, StringName saveTag, StringName saveAbility)
    {
        int status = GetStatusSaveBonus(unit, saveTag);
        int ability = GetUnitAbilitySaveBonus(unit, saveAbility);
        int tag = GetUnitTagSaveBonus(unit, saveTag);
        int positive = Math.Max(status, 0) + Math.Max(ability, 0) + Math.Max(tag, 0);
        return status + ability + tag + BattleProfessionSkillRules.SaveBonusDelta(unit, saveTag, positive);
    }

    private static int GetUnitTagSaveBonus(BattleUnitState targetUnit, StringName saveTag)
    {
        if (targetUnit == null || IsEmpty(saveTag))
        {
            return 0;
        }
        return targetUnit.GetSaveBonusByTagTyped(saveTag);
    }

    private static int GetStatusSaveBonus(BattleUnitState targetUnit, StringName saveTag)
    {
        if (targetUnit == null)
        {
            return 0;
        }
        int bonus = 0;
        foreach (StringName statusId in targetUnit.GetSortedStatusEffectIdsTyped())
        {
            BattleStatusEffectState statusEntry = targetUnit.GetStatusEffect(statusId);
            if (statusEntry == null)
            {
                continue;
            }
            bonus = Math.Max(bonus, statusEntry.save_bonus);
            if (IsControlSaveTag(saveTag))
            {
                bonus = Math.Max(bonus, statusEntry.control_save_bonus);
            }
            if (
                !IsEmpty(saveTag)
                && statusEntry.save_bonus_by_tag.TryGetValue(saveTag, out int tagBonus)
            )
            {
                bonus = Math.Max(bonus, tagBonus);
            }
        }
        return bonus;
    }

    private static int GetAttributeValue(AttributeSnapshot attributeSnapshot, StringName attributeId)
    {
        if (attributeSnapshot == null || IsEmpty(attributeId))
        {
            return 0;
        }
        return attributeSnapshot.GetValue(attributeId);
    }

    private static StringName GetBaseAttributeModifierId(StringName attributeId)
    {
        if (attributeId == BattleSaveContentRules.ToStringName(BattleSaveTagKind.Strength))
            return StrengthModifier;
        if (attributeId == BattleSaveContentRules.ToStringName(BattleSaveTagKind.Agility))
            return AgilityModifier;
        if (attributeId == BattleSaveContentRules.ToStringName(BattleSaveTagKind.Constitution))
            return ConstitutionModifier;
        if (attributeId == BattleSaveContentRules.ToStringName(BattleSaveTagKind.Perception))
            return PerceptionModifier;
        if (attributeId == BattleSaveContentRules.ToStringName(BattleSaveTagKind.Intelligence))
            return IntelligenceModifier;
        if (attributeId == BattleSaveContentRules.ToStringName(BattleSaveTagKind.Willpower))
            return WillpowerModifier;
        return "";
    }

    private static bool IsControlSaveTag(StringName saveTag)
    {
        return BattleSaveContentRules.IsControlSaveTag(saveTag);
    }

    private static StringName ToStringName(object rawValue)
    {
        return ProgressionDataUtils.to_string_name(rawValue);
    }

    private static StringName ToStringName(StringName value)
    {
        return value ?? new StringName("");
    }

    private static bool IsEmpty(StringName value)
    {
        return value == null || string.IsNullOrEmpty(value.ToString());
    }
}
