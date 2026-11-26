using System;
using System.Collections.Generic;
using Godot;

public sealed partial class ProgressionService
{
    private static readonly StringName HpMaxAttributeId = "hp_max";
    private static readonly StringName PracticeTrackMeditation = "meditation";
    private static readonly StringName PracticeTrackCultivation = "cultivation";
    private static readonly IReadOnlyList<StringName> PracticeTracks = Array.AsReadOnly(
        new[] { PracticeTrackMeditation, PracticeTrackCultivation }
    );
    private UnitProgress _unit_progress;
    private IReadOnlyDictionary<StringName, SkillDefinition> _skill_definitions = new Dictionary<StringName, SkillDefinition>();
    private IReadOnlyDictionary<StringName, ProfessionDefinition> _profession_defs = new Dictionary<StringName, ProfessionDefinition>();
    private ProfessionRuleService _rule_service;
    private ProfessionAssignmentService _assignment_service;
    private SkillMergeService _skill_merge_service;

    public void SetupDefinitions(
        UnitProgress unitProgress,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        IReadOnlyDictionary<StringName, ProfessionDefinition> professionDefs
    )
    {
        SetupDefinitions(unitProgress, skillDefinitions, professionDefs, null, null, null);
    }

    public void SetupDefinitions(
        UnitProgress unitProgress,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        IReadOnlyDictionary<StringName, ProfessionDefinition> professionDefs,
        ProfessionRuleService ruleService,
        ProfessionAssignmentService assignmentService,
        SkillMergeService skillMergeService
    )
    {
        SetupInternal(
            unitProgress,
            skillDefinitions,
            professionDefs,
            ruleService,
            assignmentService,
            skillMergeService
        );
    }

    private void SetupInternal(
        UnitProgress unitProgress,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        IReadOnlyDictionary<StringName, ProfessionDefinition> professionDefs,
        ProfessionRuleService ruleService,
        ProfessionAssignmentService assignmentService,
        SkillMergeService skillMergeService)
    {
        SetupWithCatalog(unitProgress, ProgressionContentCatalog.Create(skillDefinitions, professionDefs),
            ruleService, assignmentService, skillMergeService);
    }

    internal void SetupWithCatalog(UnitProgress unitProgress, ProgressionContentCatalog catalog,
        ProfessionRuleService ruleService = null, ProfessionAssignmentService assignmentService = null,
        SkillMergeService skillMergeService = null)
    {
        _unit_progress = unitProgress;
        _skill_definitions = catalog.Skills;
        _profession_defs = catalog.Professions;
        _assignment_service = assignmentService ?? new ProfessionAssignmentService();
        _assignment_service.SetupWithCatalog(unitProgress, catalog);
        _rule_service = ruleService ?? new ProfessionRuleService();
        _rule_service.SetupWithCatalog(unitProgress, catalog);
        _skill_merge_service = skillMergeService ?? new SkillMergeService();
        _skill_merge_service.SetupWithCatalog(unitProgress, catalog, _assignment_service);
    }

    public void RefreshRuntimeState()
    {
        if (_unit_progress == null)
            return;

        _unit_progress.SyncActiveCoreSkillIds();
        _unit_progress.SyncDefaultCombatResourceUnlocks();
        NormalizeSkillLevelsToEffectiveMax();
        PracticeGrowthService.SyncAuraActivationUnlock(_unit_progress, _skill_definitions);
        RecalculateCharacterLevel();
        _rule_service?.RefreshAllProfessionStates();
        SyncCombatResourceUnlocksFromLearnedSkills();
    }

    public bool LearnKnowledge(StringName knowledgeId)
    {
        if (_unit_progress == null)
            return false;
        if (!_unit_progress.LearnKnowledge(knowledgeId))
            return false;
        RefreshRuntimeState();
        return true;
    }

    public bool LearnSkill(StringName skillId)
    {
        if (!CanLearnSkill(skillId))
            return false;

        SkillDefinition skillDefinition = GetSkillDefinition(skillId);
        if (skillDefinition.UnlockModeKind == SkillUnlockMode.CompositeUpgrade)
            return LearnCompositeUpgrade(skillDefinition);

        UnitSkillProgress skillProgress = _unit_progress.GetSkillProgress(skillId);
        if (skillProgress == null)
            skillProgress = new UnitSkillProgress { skill_id = skillId };

        skillProgress.is_learned = true;
        _unit_progress.SetSkillProgress(skillProgress);
        PracticeGrowthService.BindLearnedMethod(_unit_progress, skillDefinition);
        RefreshRuntimeState();
        return true;
    }

    public bool CanLearnSkill(StringName skillId) => CanLearnSkill(skillId, false);

    // Initiation waives only the authored initial attribute/achievement gates.
    // Core selection, promotion, mastery and all other prerequisites remain ordinary.
    internal bool LearnStartingBoonSkill(StringName skillId, bool bypassInitialRequirements)
    {
        if (!CanLearnSkill(skillId, bypassInitialRequirements))
            return false;
        SkillDefinition definition = GetSkillDefinition(skillId);
        if (definition.UnlockModeKind == SkillUnlockMode.CompositeUpgrade)
            return false;
        var progress = _unit_progress.GetSkillProgress(skillId)
            ?? new UnitSkillProgress { skill_id = skillId };
        progress.is_learned = true;
        progress.skill_level = 0;
        progress.is_core = false;
        progress.current_mastery = 0;
        progress.total_mastery_earned = 0;
        progress.granted_source_type = UnitSkillProgress.ToStringName(UnitSkillGrantSourceType.Player);
        progress.granted_source_id = "character_creation";
        _unit_progress.SetSkillProgress(progress);
        RefreshRuntimeState();
        return true;
    }

    private bool CanLearnSkill(StringName skillId, bool bypassInitialRequirements)
    {
        SkillDefinition skillDefinition = GetSkillDefinition(skillId);
        if (_unit_progress == null || skillDefinition == null)
            return false;
        if (HasInvalidPracticeConfiguration(skillDefinition))
            return false;
        if (IsSkillRelearnBlocked(skillId))
            return false;
        if (IsManualSkillLearnSourceBlocked(skillDefinition.LearnSourceKind))
            return false;

        UnitSkillProgress skillProgress = _unit_progress.GetSkillProgress(skillId);
        if (skillProgress != null && skillProgress.is_learned)
            return false;
        if (!CanLearnSkillRequirements(skillDefinition.LearnRequirements))
            return false;
        if (!CanSatisfyKnowledgeRequirements(skillDefinition.KnowledgeRequirements))
            return false;
        if (!CanSatisfySkillLevelRequirements(skillDefinition.SkillLevelRequirements))
            return false;
        if (!bypassInitialRequirements && !CanSatisfyAttributeRequirements(skillDefinition.AttributeRequirements))
            return false;
        if (!bypassInitialRequirements && !CanSatisfyAchievementRequirements(skillDefinition.AchievementRequirements))
            return false;
        if (skillDefinition.UnlockModeKind == SkillUnlockMode.CompositeUpgrade)
            return CanLearnCompositeUpgrade(skillDefinition);
        return true;
    }

    public bool GrantRacialSkill(
        RacialGrantedSkillDefinition grant,
        StringName sourceType,
        StringName sourceId
    )
    {
        if (_unit_progress == null || grant == null)
            return false;
        SkillLearnSourceKind sourceKind = SkillDefinition.ToLearnSource(sourceType);
        if (!IsRacialGrantSourceType(sourceKind))
            return false;
        if (sourceId == "" || grant.SkillId == "")
            return false;

        int minimumSkillLevel = grant.MinimumSkillLevel;
        if (minimumSkillLevel < 0)
            return false;

        SkillDefinition skillDefinition = GetSkillDefinition(grant.SkillId);
        if (skillDefinition == null || skillDefinition.LearnSourceKind != sourceKind)
            return false;
        if (minimumSkillLevel > skillDefinition.MaxLevel)
            return false;

        UnitSkillProgress skillProgress = _unit_progress.GetSkillProgress(grant.SkillId);
        if (skillProgress != null && skillProgress.is_learned)
            return false;
        if (skillProgress == null)
            skillProgress = new UnitSkillProgress { skill_id = grant.SkillId };

        skillProgress.is_learned = true;
        skillProgress.skill_level = minimumSkillLevel;
        skillProgress.granted_source_type = sourceType;
        skillProgress.granted_source_id = sourceId;

        _unit_progress.SetSkillProgress(skillProgress);
        RefreshRuntimeState();
        return true;
    }

    public bool GrantSkillMastery(StringName skillId, int amount, StringName sourceType)
        => GrantSkillMastery(skillId, amount, sourceType, false, out _);

    internal int GrantPracticeMasteryUnits(StringName skillId, int amount)
    {
        GrantSkillMastery(skillId, amount, "training", true, out int overflow);
        return overflow;
    }

    private bool GrantSkillMastery(StringName skillId, int amount, StringName sourceType,
        bool practiceUnits, out int overflow)
    {
        overflow = 0;
        if (_unit_progress == null || amount <= 0)
            return false;

        SkillDefinition skillDefinition = GetSkillDefinition(skillId);
        UnitSkillProgress skillProgress = _unit_progress.GetSkillProgress(skillId);
        if (skillDefinition == null || skillProgress == null || !skillProgress.is_learned)
            return false;
        if (practiceUnits && skillDefinition.PracticeTierKind == SkillPracticeTierKind.None)
            return false;
        if (
            skillDefinition.MasterySources.Count > 0
            && !HasStringName(skillDefinition.MasterySources, sourceType)
        )
            return false;

        int effectiveMaxLevel = GetEffectiveSkillMaxLevel(skillDefinition, skillProgress);
        if (effectiveMaxLevel <= 0)
        {
            skillProgress.skill_level = 0;
            skillProgress.current_mastery = 0;
            _unit_progress.SetSkillProgress(skillProgress);
            RefreshRuntimeState();
            return false;
        }

        // Authored half-point costs keep integer state; source rewards remain whole points.
        if (!practiceUnits)
            amount = checked(amount * skillDefinition.MasteryUnitScale);
        if (skillDefinition.PracticeTier != "")
        {
            int remaining = -skillProgress.current_mastery;
            for (int level = skillProgress.skill_level; level < effectiveMaxLevel; level++)
                remaining = checked(remaining + skillDefinition.GetMasteryRequiredForLevel(level));
            int accepted = System.Math.Min(amount, System.Math.Max(0, remaining));
            overflow = amount - accepted;
            amount = accepted;
            if (amount == 0)
                return false;
        }
        skillProgress.total_mastery_earned = checked(skillProgress.total_mastery_earned + amount);
        if (sourceType == "training")
            skillProgress.mastery_from_training += amount;
        else if (sourceType == "battle")
            skillProgress.mastery_from_battle += amount;

        if (skillProgress.skill_level >= effectiveMaxLevel)
        {
            skillProgress.skill_level = effectiveMaxLevel;
            skillProgress.current_mastery = 0;
            _unit_progress.SetSkillProgress(skillProgress);
            RefreshRuntimeState();
            return true;
        }

        skillProgress.current_mastery += amount;
        while (skillProgress.skill_level < effectiveMaxLevel)
        {
            int masteryRequired = skillDefinition.GetMasteryRequiredForLevel(skillProgress.skill_level);
            if (masteryRequired <= 0 || skillProgress.current_mastery < masteryRequired)
                break;

            skillProgress.current_mastery -= masteryRequired;
            skillProgress.skill_level += 1;
        }

        if (skillProgress.skill_level >= effectiveMaxLevel)
        {
            skillProgress.skill_level = effectiveMaxLevel;
            skillProgress.current_mastery = 0;
        }

        _unit_progress.SetSkillProgress(skillProgress);
        RefreshRuntimeState();
        return true;
    }

    public bool SetSkillCore(StringName skillId, bool enabled)
    {
        if (_unit_progress == null)
            return false;

        UnitSkillProgress skillProgress = _unit_progress.GetSkillProgress(skillId);
        if (skillProgress == null || !skillProgress.is_learned)
            return false;

        if (enabled)
        {
            if (GetSkillDefinition(skillId)?.PracticeTier != "")
                return false;
            skillProgress.is_core = true;
            _unit_progress.SetSkillProgress(skillProgress);
            RefreshRuntimeState();
            return true;
        }

        StringName previousProfessionId = skillProgress.assigned_profession_id;
        skillProgress.is_core = false;
        skillProgress.ClearProfessionAssignment();
        _unit_progress.SetSkillProgress(skillProgress);

        if (previousProfessionId != "")
        {
            UnitProfessionProgress professionProgress = _unit_progress.GetProfessionProgress(previousProfessionId);
            professionProgress?.RemoveCoreSkill(skillId);
        }

        RefreshRuntimeState();
        return true;
    }

    public int RecalculateCharacterLevel()
    {
        if (_unit_progress == null)
            return 0;

        int rankTotal = 0;
        foreach (UnitProfessionProgress professionProgress in _unit_progress.ProfessionsTyped.Values)
            if (professionProgress != null)
                rankTotal += professionProgress.rank;

        _unit_progress.character_level = rankTotal;
        return rankTotal;
    }

    public static int CalculateProfessionHitPointGain(
        int racialHitDieRoll, int professionHitDieRoll, int constitutionValue)
    {
        return Mathf.Max(
            1,
            Mathf.Max(racialHitDieRoll, 1) + Mathf.Max(professionHitDieRoll, 1)
                + CalculateConstitutionModifier(constitutionValue) * 2
        );
    }

    public static int CalculateConstitutionModifier(int constitutionValue)
    {
        return AttributeSnapshot.CalculateScoreModifier(constitutionValue);
    }

    public IReadOnlyList<PendingProfessionChoice> GetProfessionUpgradeCandidates()
    {
        var projected = new List<PendingProfessionChoice>();
        foreach (PendingProfessionChoice choice in BuildPendingProfessionChoices())
            if (choice != null)
                projected.Add(choice.DuplicateState());
        return projected;
    }

    public bool IsSkillRelearnBlocked(StringName skillId)
    {
        return _unit_progress != null && _unit_progress.IsSkillRelearnBlocked(skillId);
    }

    private bool LearnCompositeUpgrade(SkillDefinition skillDefinition)
    {
        if (_unit_progress == null || skillDefinition == null || skillDefinition.SkillId == "")
            return false;
        UnitSkillProgress existingProgress = _unit_progress.GetSkillProgress(skillDefinition.SkillId);
        if (existingProgress != null && existingProgress.is_learned)
            return false;

        if (_skill_merge_service != null && skillDefinition.UpgradeSourceSkillIds.Count > 0)
        {
            if (!_skill_merge_service.ApplyCompositeUpgradeResult(
                skillDefinition.SkillId,
                skillDefinition.UpgradeSourceSkillIds,
                skillDefinition.RetainSourceSkillsOnUnlock,
                skillDefinition.CoreSkillTransitionModeKind
            ))
            {
                return false;
            }
        }
        else
        {
            UnitSkillProgress skillProgress = _unit_progress.GetSkillProgress(skillDefinition.SkillId);
            if (skillProgress == null)
                skillProgress = new UnitSkillProgress { skill_id = skillDefinition.SkillId };
            skillProgress.is_learned = true;
            skillProgress.merged_from_skill_ids = new StringNameList(
                skillDefinition.UpgradeSourceSkillIds
            );
            _unit_progress.SetSkillProgress(skillProgress);
        }

        RefreshRuntimeState();
        return true;
    }

    private void ApplyProfessionHitPointGain(
        ProfessionDefinition professionDef, CharacterHealthGrowthContext health)
    {
        if (_unit_progress?.unit_base_attributes == null || professionDef == null)
            return;

        int racialHitDieRoll = RollRacialHitDice(
            health.RacialHitDieCount,
            health.RacialHitDieSides
        );
        int professionHitDieRoll = RollProfessionHitDie(professionDef.HitDieSides);
        int hpGain = CalculateProfessionHitPointGain(
            racialHitDieRoll, professionHitDieRoll, health.ConstitutionValue);
        int currentHpMax = _unit_progress.unit_base_attributes.GetAttributeValue(HpMaxAttributeId);
        _unit_progress.unit_base_attributes.SetAttributeValue(HpMaxAttributeId, currentHpMax + hpGain);
    }

    internal static int RollRacialHitDice(int hitDieCount, int hitDieSides)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(hitDieCount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(hitDieSides);
        int total = 0;
        for (int dieIndex = 0; dieIndex < hitDieCount; dieIndex++)
            total += TrueRandomSeedService.RandiRange(1, hitDieSides);
        return total;
    }

    private static int RollProfessionHitDie(int hitDieSides)
    {
        int normalizedSides = Mathf.Max(hitDieSides, 1);
        return TrueRandomSeedService.RandiRange(1, normalizedSides);
    }

    private static bool IsManualSkillLearnSourceBlocked(SkillLearnSourceKind learnSource)
    {
        return learnSource
            is SkillLearnSourceKind.Internal
                or SkillLearnSourceKind.Profession
                or SkillLearnSourceKind.Race
                or SkillLearnSourceKind.Subrace
                or SkillLearnSourceKind.Ascension
                or SkillLearnSourceKind.Bloodline;
    }

    private static bool HasInvalidPracticeConfiguration(SkillDefinition skillDefinition)
    {
        if (skillDefinition == null)
            return false;

        int practiceTrackCount = 0;
        foreach (StringName trackType in PracticeTracks)
        {
            if (skillDefinition.HasTag(trackType))
                practiceTrackCount += 1;
        }
        if (practiceTrackCount == 0)
            return skillDefinition.PracticeTierKind != SkillPracticeTierKind.None;
        if (practiceTrackCount != 1)
            return true;
        if (skillDefinition.Tags.Count != 1)
            return true;
        return skillDefinition.PracticeTierKind
            is SkillPracticeTierKind.None
                or SkillPracticeTierKind.Unknown;
    }

    private static StringName GetExclusivePracticeTrack(SkillDefinition skillDefinition)
    {
        if (skillDefinition == null || HasInvalidPracticeConfiguration(skillDefinition))
            return "";
        foreach (StringName trackType in PracticeTracks)
        {
            if (skillDefinition.HasTag(trackType))
                return trackType;
        }
        return "";
    }

    private static bool IsRacialGrantSourceType(SkillLearnSourceKind sourceType)
    {
        return sourceType
            is SkillLearnSourceKind.Race
                or SkillLearnSourceKind.Subrace
                or SkillLearnSourceKind.Ascension
                or SkillLearnSourceKind.Bloodline;
    }

    private SkillDefinition GetSkillDefinition(StringName skillId)
    {
        return _skill_definitions.TryGetValue(skillId, out SkillDefinition skillDefinition)
            ? skillDefinition
            : null;
    }

    private ProfessionDefinition GetProfessionDef(StringName professionId)
    {
        return _profession_defs.TryGetValue(professionId, out ProfessionDefinition professionDef)
            ? professionDef
            : null;
    }

    private UnitProfessionProgress GetProfessionProgress(StringName professionId)
    {
        return _unit_progress?.GetProfessionProgress(professionId);
    }

    private void NormalizeSkillLevelsToEffectiveMax()
    {
        if (_unit_progress == null)
            return;

        foreach (StringName skillId in _unit_progress.GetSortedSkillIdsTyped())
        {
            UnitSkillProgress skillProgress = _unit_progress.GetSkillProgress(skillId);
            SkillDefinition skillDefinition = GetSkillDefinition(skillId);
            if (skillProgress == null || skillDefinition == null)
                continue;

            int effectiveMaxLevel = GetEffectiveSkillMaxLevel(skillDefinition, skillProgress);
            if (skillProgress.skill_level <= effectiveMaxLevel)
                continue;

            skillProgress.skill_level = effectiveMaxLevel;
            skillProgress.current_mastery = 0;
            _unit_progress.SetSkillProgress(skillProgress);
        }
    }

    private int GetEffectiveSkillMaxLevel(SkillDefinition skillDefinition, UnitSkillProgress skillProgress)
    {
        return SkillEffectiveMaxLevelRules.GetEffectiveMaxLevel(
            skillDefinition,
            skillProgress,
            _unit_progress
        );
    }

    private bool CanLearnSkillRequirements(IReadOnlyList<StringName> requirements)
    {
        if (_unit_progress == null)
            return false;

        foreach (StringName requiredSkillId in requirements)
        {
            UnitSkillProgress requiredSkillProgress = _unit_progress.GetSkillProgress(requiredSkillId);
            if (requiredSkillProgress == null || !requiredSkillProgress.is_learned)
                return false;
        }
        return true;
    }

    private bool CanLearnCompositeUpgrade(SkillDefinition skillDefinition)
    {
        if (_unit_progress == null || skillDefinition == null)
            return false;
        if (!CanLearnSkillRequirements(skillDefinition.LearnRequirements))
            return false;
        if (!CanSatisfyKnowledgeRequirements(skillDefinition.KnowledgeRequirements))
            return false;
        if (!CanSatisfySkillLevelRequirements(skillDefinition.SkillLevelRequirements))
            return false;
        if (!CanSatisfyAttributeRequirements(skillDefinition.AttributeRequirements))
            return false;
        if (!CanSatisfyAchievementRequirements(skillDefinition.AchievementRequirements))
            return false;
        return true;
    }

    private bool CanSatisfyKnowledgeRequirements(IReadOnlyList<StringName> requiredKnowledgeIds)
    {
        if (_unit_progress == null)
            return false;
        foreach (StringName knowledgeId in requiredKnowledgeIds)
        {
            if (!_unit_progress.HasKnowledge(knowledgeId))
                return false;
        }
        return true;
    }

    private bool CanSatisfySkillLevelRequirements(
        IReadOnlyDictionary<StringName, int> requiredSkillLevelEntries
    )
    {
        if (_unit_progress == null)
            return false;

        foreach (KeyValuePair<StringName, int> entry in requiredSkillLevelEntries)
        {
            StringName requiredSkillId = entry.Key;
            int requiredLevel = entry.Value;
            if (requiredSkillId == "" || requiredLevel <= 0)
                return false;

            UnitSkillProgress requiredSkillProgress = _unit_progress.GetSkillProgress(requiredSkillId);
            if (requiredSkillProgress == null || !requiredSkillProgress.is_learned)
                return false;
            if (requiredSkillProgress.skill_level < requiredLevel)
                return false;
        }
        return true;
    }

    private bool CanSatisfyAttributeRequirements(
        IReadOnlyDictionary<StringName, int> requiredAttributeEntries
    )
    {
        if (_unit_progress?.unit_base_attributes == null)
            return false;

        foreach (KeyValuePair<StringName, int> entry in requiredAttributeEntries)
        {
            StringName attributeId = entry.Key;
            int requiredValue = entry.Value;
            if (attributeId == "" || requiredValue <= 0)
                return false;
            if (_unit_progress.unit_base_attributes.GetAttributeValue(attributeId) < requiredValue)
                return false;
        }
        return true;
    }

    private bool CanSatisfyAchievementRequirements(
        IReadOnlyList<StringName> requiredAchievementIds
    )
    {
        if (_unit_progress == null)
            return false;
        foreach (StringName achievementId in requiredAchievementIds)
        {
            AchievementProgressState progressState = _unit_progress.GetAchievementProgressState(achievementId);
            if (progressState == null || !progressState.is_unlocked)
                return false;
        }
        return true;
    }

    private PromotionCommitRequest ResolvePromotionSelection(
        StringName professionId,
        int targetRank,
        bool isUnlock,
        PromotionSelectionDraft selection,
        StringName requiredTriggerSkillId
    )
    {
        selection ??= PromotionSelectionDraft.Empty;
        ProfessionDefinition professionDef = GetProfessionDef(professionId);
        if (professionDef == null)
            return null;

        IReadOnlyList<TagRequirementDefinition> tagRules = GetTagRulesForTarget(professionDef, targetRank, isUnlock);
        IReadOnlyList<TagRequirementDefinition> qualifierRules = GetTagRulesForRole(tagRules, TagRequirementSelectionRole.Qualifier);
        IReadOnlyList<TagRequirementDefinition> assignedCoreRules = GetTagRulesForRole(tagRules, TagRequirementSelectionRole.AssignedCore);
        bool allowUnassigned = isUnlock;
        List<StringName> requiredSkillIds = GetRequiredSkillIdsForTarget(professionDef, isUnlock);
        List<StringName> previewAssignedSkillIds = GetPreviewAssignedCoreSkillIdsForSelection(
            professionId,
            isUnlock,
            requiredTriggerSkillId
        );
        bool triggerAsQualifier = false;

        if (requiredTriggerSkillId != "")
        {
            if (CanIncludeSkillInSelection(requiredTriggerSkillId, professionId, assignedCoreRules, allowUnassigned, previewAssignedSkillIds))
            {
                if (!requiredSkillIds.Contains(requiredTriggerSkillId))
                    requiredSkillIds.Add(requiredTriggerSkillId);
            }
            else if (isUnlock && CanIncludeSkillInSelection(requiredTriggerSkillId, professionId, qualifierRules, allowUnassigned, previewAssignedSkillIds))
            {
                triggerAsQualifier = true;
            }
            else
            {
                return null;
            }
        }

        bool hasExplicitAssignedCoreSelection = selection.HasAssignedCoreSkillIds;
        List<StringName> assignedCoreSkillIds = new();
        if (hasExplicitAssignedCoreSelection)
            assignedCoreSkillIds = new List<StringName>(selection.AssignedCoreSkillIds);
        if (hasExplicitAssignedCoreSelection)
        {
            if (!ValidateExplicitSelection(
                assignedCoreSkillIds,
                professionId,
                assignedCoreRules,
                allowUnassigned,
                requiredSkillIds,
                previewAssignedSkillIds
            ))
            {
                return null;
            }
        }
        else
        {
            assignedCoreSkillIds = SelectSkillIdsForTagRules(
                professionId,
                assignedCoreRules,
                allowUnassigned,
                requiredSkillIds,
                previewAssignedSkillIds
            );
            if (assignedCoreSkillIds.Count == 0 && (assignedCoreRules.Count > 0 || requiredSkillIds.Count > 0))
                return null;
        }

        bool hasExplicitQualifierSelection = selection.HasQualifierSkillIds;
        List<StringName> qualifierSkillIds = new();
        if (hasExplicitQualifierSelection)
            qualifierSkillIds = new List<StringName>(selection.QualifierSkillIds);

        List<StringName> qualifierLockedSkillIds = new();
        if (AssignedCoreMustBeSubsetOfQualifiers(professionDef, isUnlock))
            qualifierLockedSkillIds = new List<StringName>(assignedCoreSkillIds);
        if (triggerAsQualifier && !qualifierLockedSkillIds.Contains(requiredTriggerSkillId))
            qualifierLockedSkillIds.Add(requiredTriggerSkillId);

        if (hasExplicitQualifierSelection)
        {
            if (!ValidateExplicitSelection(
                qualifierSkillIds,
                professionId,
                qualifierRules,
                allowUnassigned,
                qualifierLockedSkillIds,
                previewAssignedSkillIds
            ))
            {
                return null;
            }
        }
        else
        {
            qualifierSkillIds = SelectSkillIdsForTagRules(
                professionId,
                qualifierRules,
                allowUnassigned,
                qualifierLockedSkillIds,
                previewAssignedSkillIds
            );
            if (qualifierSkillIds.Count == 0 && qualifierRules.Count > 0)
                return null;
        }

        if (AssignedCoreMustBeSubsetOfQualifiers(professionDef, isUnlock))
        {
            foreach (StringName skillId in assignedCoreSkillIds)
            {
                if (!qualifierSkillIds.Contains(skillId))
                    return null;
            }
        }

        var resolved = new PromotionCommitRequest(requiredTriggerSkillId, targetRank, assignedCoreSkillIds, qualifierSkillIds);
        return CanApplyPromotionSelection(professionId, resolved) ? resolved : null;
    }

    private bool ValidateExplicitSelection(
        IReadOnlyList<StringName> selectedSkillIds,
        StringName professionId,
        IReadOnlyList<TagRequirementDefinition> tagRules,
        bool allowUnassigned,
        IReadOnlyList<StringName> requiredSkillIds,
        IReadOnlyList<StringName> previewAssignedSkillIds)
    {
        if (!SelectionContainsRequiredSkillIds(selectedSkillIds, requiredSkillIds))
            return false;

        foreach (StringName skillId in selectedSkillIds)
        {
            if (HasStringName(requiredSkillIds, skillId))
            {
                if (!IsRequiredSkillIdSelectable(skillId, professionId, allowUnassigned, previewAssignedSkillIds))
                    return false;
                continue;
            }
            if (!MatchesAnyTagRule(skillId, professionId, tagRules, allowUnassigned, previewAssignedSkillIds))
                return false;
        }

        return AreTagRulesSatisfied(selectedSkillIds, professionId, tagRules, allowUnassigned, previewAssignedSkillIds);
    }

    private static bool SelectionContainsRequiredSkillIds(
        IReadOnlyList<StringName> selectedSkillIds,
        IReadOnlyList<StringName> requiredSkillIds
    )
    {
        foreach (StringName requiredSkillId in requiredSkillIds)
        {
            if (!HasStringName(selectedSkillIds, requiredSkillId))
                return false;
        }
        return true;
    }

    private bool IsRequiredSkillIdSelectable(
        StringName skillId,
        StringName professionId,
        bool allowUnassigned,
        IReadOnlyList<StringName> previewAssignedSkillIds)
    {
        if (_unit_progress == null)
            return false;

        UnitSkillProgress skillProgress = _unit_progress.GetSkillProgress(skillId);
        SkillDefinition skillDefinition = GetSkillDefinition(skillId);
        if (skillProgress == null || skillDefinition == null)
            return false;
        if (!skillProgress.is_learned || (!skillProgress.is_core && !HasStringName(previewAssignedSkillIds, skillId)))
            return false;
        if (
            !PromotionEligibilityRules.HasCoreQualification(skillDefinition, skillProgress, _unit_progress, HasStringName(previewAssignedSkillIds, skillId))
        )
            return false;
        if (professionId != "" && skillProgress.assigned_profession_id == professionId)
            return true;
        if (skillProgress.assigned_profession_id != "")
            return false;
        return allowUnassigned || HasStringName(previewAssignedSkillIds, skillId);
    }

    private List<StringName> SelectSkillIdsForTagRules(
        StringName professionId,
        IReadOnlyList<TagRequirementDefinition> tagRules,
        bool allowUnassigned,
        IReadOnlyList<StringName> lockedSkillIds,
        IReadOnlyList<StringName> previewAssignedSkillIds)
    {
        List<StringName> selectedSkillIds = new();
        List<StringName> normalizedLockedSkillIds = NormalizeSkillIdSelection(lockedSkillIds);

        foreach (StringName skillId in normalizedLockedSkillIds)
        {
            if (!CanIncludeSkillInSelection(skillId, professionId, tagRules, allowUnassigned, previewAssignedSkillIds))
                return new List<StringName>();
            selectedSkillIds.Add(skillId);
        }

        if (tagRules.Count == 0)
            return selectedSkillIds;

        List<StringName> candidateSkillIds = GetRoleCandidateSkillIds(
            professionId,
            tagRules,
            allowUnassigned,
            previewAssignedSkillIds
        );
        // Dynamic programming on capped tag coverage. Each skill is visited once, so overlapping
        // tags cannot make the greedy choice hide a smaller valid selection.
        int[] initial = new int[tagRules.Count];
        foreach (StringName id in selectedSkillIds)
            for (int rule = 0; rule < tagRules.Count; rule++)
                if (_rule_service.SkillMatchesTagRequirement(id, professionId, tagRules[rule], allowUnassigned, previewAssignedSkillIds))
                    initial[rule] = Math.Min(tagRules[rule].Count, initial[rule] + 1);
        var states = new Dictionary<string, (int[] Coverage, List<StringName> Skills, int Slots)>(StringComparer.Ordinal);
        int SlotCost(StringName id) => tagRules[0].SelectionRoleKind == TagRequirementSelectionRole.AssignedCore
            && _unit_progress.GetSkillProgress(id)?.assigned_profession_id != professionId ? 1 : 0;
        int initialSlots = 0;
        foreach (StringName id in selectedSkillIds) initialSlots += SlotCost(id);
        states[string.Join(",", initial)] = (initial, selectedSkillIds, initialSlots);
        foreach (StringName id in candidateSkillIds)
        {
            if (normalizedLockedSkillIds.Contains(id)) continue;
            var previous = new List<(int[] Coverage, List<StringName> Skills, int Slots)>(states.Values);
            foreach (var state in previous)
            {
                int[] coverage = (int[])state.Coverage.Clone();
                bool advances = false;
                for (int rule = 0; rule < tagRules.Count; rule++)
                    if (coverage[rule] < tagRules[rule].Count
                        && _rule_service.SkillMatchesTagRequirement(id, professionId, tagRules[rule], allowUnassigned, previewAssignedSkillIds))
                    {
                        coverage[rule]++;
                        advances = true;
                    }
                if (!advances) continue;
                string key = string.Join(",", coverage);
                int slots = state.Slots + SlotCost(id);
                int count = state.Skills.Count + 1;
                if (states.TryGetValue(key, out var existing)
                    && (existing.Slots < slots || (existing.Slots == slots && existing.Skills.Count <= count)))
                    continue;
                List<StringName> chosen = new(state.Skills) { id };
                states[key] = (coverage, chosen, slots);
            }
        }
        int[] target = new int[tagRules.Count];
        for (int rule = 0; rule < tagRules.Count; rule++) target[rule] = tagRules[rule].Count;
        return states.TryGetValue(string.Join(",", target), out var solution)
            ? solution.Skills : new List<StringName>();
    }

    private List<StringName> GetRoleCandidateSkillIds(
        StringName professionId,
        IReadOnlyList<TagRequirementDefinition> tagRules,
        bool allowUnassigned,
        IReadOnlyList<StringName> previewAssignedSkillIds)
    {
        if (_rule_service == null || tagRules.Count == 0)
            return new List<StringName>();

        List<StringName> candidateSkillIds = new();
        foreach (
            StringName skillId in _rule_service.GetEligibleSkillIds(
                professionId,
                tagRules,
                allowUnassigned
            )
        )
        {
            if (skillId != "" && !candidateSkillIds.Contains(skillId))
                candidateSkillIds.Add(skillId);
        }
        foreach (StringName skillId in previewAssignedSkillIds)
        {
            if (skillId == "" || candidateSkillIds.Contains(skillId))
                continue;
            if (MatchesAnyTagRule(skillId, professionId, tagRules, allowUnassigned, previewAssignedSkillIds))
                candidateSkillIds.Add(skillId);
        }
        return candidateSkillIds;
    }

    private bool CanIncludeSkillInSelection(
        StringName skillId,
        StringName professionId,
        IReadOnlyList<TagRequirementDefinition> tagRules,
        bool allowUnassigned,
        IReadOnlyList<StringName> previewAssignedSkillIds)
    {
        if (tagRules.Count == 0)
            return IsRequiredSkillIdSelectable(skillId, professionId, allowUnassigned, previewAssignedSkillIds);
        return MatchesAnyTagRule(skillId, professionId, tagRules, allowUnassigned, previewAssignedSkillIds);
    }

    private Dictionary<int, int> CalculateTagRuleDeficits(
        IReadOnlyList<StringName> selectedSkillIds,
        StringName professionId,
        IReadOnlyList<TagRequirementDefinition> tagRules,
        bool allowUnassigned,
        IReadOnlyList<StringName> previewAssignedSkillIds)
    {
        Dictionary<int, int> deficits = new();
        for (int index = 0; index < tagRules.Count; index++)
        {
            TagRequirementDefinition tagRule = tagRules[index];
            if (tagRule == null || tagRule.Tag == "")
                continue;

            int matchedCount = 0;
            foreach (StringName skillId in selectedSkillIds)
            {
                if (_rule_service != null && _rule_service.SkillMatchesTagRequirement(
                    skillId,
                    professionId,
                    tagRule,
                    allowUnassigned,
                    previewAssignedSkillIds
                ))
                {
                    matchedCount += 1;
                }
            }

            int remaining = tagRule.Count - matchedCount;
            if (remaining > 0)
                deficits[index] = remaining;
        }
        return deficits;
    }

    private bool AreTagRulesSatisfied(
        IReadOnlyList<StringName> selectedSkillIds,
        StringName professionId,
        IReadOnlyList<TagRequirementDefinition> tagRules,
        bool allowUnassigned,
        IReadOnlyList<StringName> previewAssignedSkillIds)
    {
        return CalculateTagRuleDeficits(selectedSkillIds, professionId, tagRules, allowUnassigned, previewAssignedSkillIds).Count == 0;
    }

    private bool MatchesAnyTagRule(
        StringName skillId,
        StringName professionId,
        IReadOnlyList<TagRequirementDefinition> tagRules,
        bool allowUnassigned,
        IReadOnlyList<StringName> previewAssignedSkillIds)
    {
        if (_rule_service == null)
            return false;

        foreach (TagRequirementDefinition tagRule in tagRules)
        {
            if (
                _rule_service.SkillMatchesTagRequirement(
                    skillId,
                    professionId,
                    tagRule,
                    allowUnassigned,
                    previewAssignedSkillIds
                )
            )
                return true;
        }
        return false;
    }

    private static List<StringName> NormalizeSkillIdSelection(IEnumerable<StringName> values)
    {
        List<StringName> normalizedSkillIds = new();
        HashSet<StringName> seenSkillIds = new();
        if (values == null)
            return normalizedSkillIds;
        foreach (StringName skillId in values)
        {
            if (skillId == "" || !seenSkillIds.Add(skillId))
                continue;
            normalizedSkillIds.Add(skillId);
        }
        return normalizedSkillIds;
    }

    private static IReadOnlyList<TagRequirementDefinition> GetTagRulesForTarget(ProfessionDefinition professionDef, int targetRank, bool isUnlock)
    {
        IReadOnlyList<TagRequirementDefinition> emptyRules = System.Array.Empty<TagRequirementDefinition>();
        if (professionDef == null)
            return emptyRules;
        if (isUnlock)
            return professionDef.UnlockRequirement != null ? professionDef.UnlockRequirement.RequiredTagRules : emptyRules;

        ProfessionRankRequirementDefinition rankRequirement = professionDef.GetRankRequirement(targetRank);
        return rankRequirement != null ? rankRequirement.RequiredTagRules : emptyRules;
    }

    private static List<StringName> GetRequiredSkillIdsForTarget(
        ProfessionDefinition professionDef,
        bool isUnlock
    )
    {
        if (!isUnlock || professionDef == null || professionDef.UnlockRequirement == null)
            return new List<StringName>();
        return new List<StringName>(professionDef.UnlockRequirement.RequiredSkillIds);
    }

    private static bool AssignedCoreMustBeSubsetOfQualifiers(ProfessionDefinition professionDef, bool isUnlock)
    {
        return isUnlock
            && professionDef != null
            && professionDef.UnlockRequirement != null
            && professionDef.UnlockRequirement.AssignedCoreMustBeSubsetOfQualifiers;
    }

    private static IReadOnlyList<TagRequirementDefinition> GetTagRulesForRole(
        IReadOnlyList<TagRequirementDefinition> tagRules,
        TagRequirementSelectionRole selectionRole)
    {
        List<TagRequirementDefinition> roleRules = new();
        foreach (TagRequirementDefinition tagRule in tagRules)
        {
            if (tagRule == null)
                continue;
            if (tagRule.SelectionRoleKind == selectionRole)
                roleRules.Add(tagRule);
        }
        return roleRules;
    }

    private static List<StringName> MergeUniqueSkillIds(
        IReadOnlyList<StringName> firstSkillIds,
        IReadOnlyList<StringName> secondSkillIds
    )
    {
        List<StringName> mergedSkillIds = new();
        HashSet<StringName> seenSkillIds = new();

        foreach (StringName skillId in firstSkillIds)
        {
            if (skillId == "" || !seenSkillIds.Add(skillId))
                continue;
            mergedSkillIds.Add(skillId);
        }

        foreach (StringName skillId in secondSkillIds)
        {
            if (skillId == "" || !seenSkillIds.Add(skillId))
                continue;
            mergedSkillIds.Add(skillId);
        }
        return mergedSkillIds;
    }

    private List<PendingProfessionChoice> BuildPendingProfessionChoices()
    {
        List<PendingProfessionChoice> results = new();
        if (_unit_progress == null) return results;
        foreach (StringName professionId in GetSortedProfessionIds())
        {
            int targetRank = (GetProfessionProgress(professionId)?.rank ?? 0) + 1;
            if (!_rule_service.EvaluatePromotionPrerequisites(professionId, targetRank)) continue;
            foreach (StringName triggerId in _unit_progress.GetSortedSkillIdsTyped())
            {
                if (!PromotionEligibilityRules.IsReadyTrigger(GetSkillDefinition(triggerId), _unit_progress.GetSkillProgress(triggerId), _unit_progress)) continue;
                PendingProfessionChoice choice = BuildPendingProfessionChoice(professionId, targetRank, targetRank == 1, triggerId);
                if (choice != null) results.Add(choice);
            }
        }
        return results;
    }

    private PendingProfessionChoice BuildPendingProfessionChoice(
        StringName professionId,
        int targetRank,
        bool isUnlock,
        StringName triggerSkillId)
    {
        ProfessionDefinition professionDef = GetProfessionDef(professionId);
        if (professionDef == null)
            return null;

        IReadOnlyList<TagRequirementDefinition> tagRules = GetTagRulesForTarget(professionDef, targetRank, isUnlock);
        IReadOnlyList<TagRequirementDefinition> qualifierRules = GetTagRulesForRole(tagRules, TagRequirementSelectionRole.Qualifier);
        IReadOnlyList<TagRequirementDefinition> assignedCoreRules = GetTagRulesForRole(tagRules, TagRequirementSelectionRole.AssignedCore);
        bool allowUnassigned = isUnlock;
        List<StringName> previewAssignedSkillIds = GetPreviewAssignedCoreSkillIdsForSelection(
            professionId,
            isUnlock,
            triggerSkillId
        );

        PendingProfessionChoice choice = new();
        choice.AddCandidateProfessionId(professionId);
        choice.SetTargetRank(professionId, targetRank);
        choice.SetQualifierSkillPoolIds(
            GetRoleCandidateSkillIds(professionId, qualifierRules, allowUnassigned, previewAssignedSkillIds)
        );
        choice.SetAssignableSkillCandidateIds(
            GetRoleCandidateSkillIds(professionId, assignedCoreRules, allowUnassigned, previewAssignedSkillIds)
        );

        foreach (StringName requiredSkillId in GetRequiredSkillIdsForTarget(professionDef, isUnlock))
        {
            if (HasStringName(choice.AssignableSkillCandidateIdsTyped, requiredSkillId))
                continue;
            choice.AddAssignableSkillCandidateId(requiredSkillId);
        }

        PromotionCommitRequest defaultSelection = ResolvePromotionSelection(
            professionId,
            targetRank,
            isUnlock,
            PromotionSelectionDraft.Empty,
            triggerSkillId
        );
        if (triggerSkillId != "" && defaultSelection == null)
            return null;
        if (defaultSelection != null)
        {
            IReadOnlyList<StringName> defaultQualifierSkillIds =
                defaultSelection.QualifierSkillIds;
            IReadOnlyList<StringName> defaultAssignedCoreSkillIds =
                defaultSelection.AssignedCoreSkillIds;
            foreach (StringName skillId in defaultQualifierSkillIds)
                choice.AddQualifierSkillPoolId(skillId);
            foreach (StringName skillId in defaultAssignedCoreSkillIds)
                choice.AddAssignableSkillCandidateId(skillId);
            choice.SetTriggerSkillIds(new[] { triggerSkillId });
            choice.DefaultSelection = defaultSelection;
            choice.RequirementProgress = GetPromotionRequirementProgress(professionId, triggerSkillId);
            choice.required_qualifier_count = defaultQualifierSkillIds.Count;
            choice.required_assigned_core_count = defaultAssignedCoreSkillIds.Count;
        }

        return choice;
    }

    private List<StringName> GetPreviewAssignedCoreSkillIdsForSelection(StringName professionId, bool isUnlock, StringName requiredTriggerSkillId)
    {
        var skill = _unit_progress.GetSkillProgress(requiredTriggerSkillId);
        if (!PromotionEligibilityRules.IsReadyTrigger(GetSkillDefinition(requiredTriggerSkillId), skill, _unit_progress)
            || (skill.assigned_profession_id != "" && skill.assigned_profession_id != professionId))
            return new List<StringName>();
        return new List<StringName> { requiredTriggerSkillId };
    }

    private static bool HasStringName(IReadOnlyList<StringName> values, StringName target)
    {
        foreach (StringName value in values)
            if (value == target)
                return true;
        return false;
    }


    private void GrantProfessionSkills(ProfessionDefinition professionDef, UnitProfessionProgress professionProgress, int targetRank)
    {
        if (professionDef == null || professionProgress == null)
            return;

        foreach (ProfessionGrantedSkillDefinition grantedSkill in professionDef.GetGrantedSkillsForRank(targetRank))
        {
            if (grantedSkill == null || grantedSkill.SkillId == "")
                continue;

            professionProgress.AddGrantedSkill(grantedSkill.SkillId);
            UnitSkillProgress skillProgress = _unit_progress.GetSkillProgress(grantedSkill.SkillId);
            bool wasAlreadyLearned = skillProgress != null && skillProgress.is_learned;
            if (skillProgress == null)
                skillProgress = new UnitSkillProgress { skill_id = grantedSkill.SkillId };

            skillProgress.is_learned = true;
            if (skillProgress.profession_granted_by == "")
                skillProgress.profession_granted_by = professionDef.ProfessionId;
            if (!wasAlreadyLearned)
            {
                skillProgress.granted_source_type = UnitSkillProgress.ToStringName(
                    UnitSkillGrantSourceType.Profession
                );
                skillProgress.granted_source_id = professionDef.ProfessionId;
            }

            _unit_progress.SetSkillProgress(skillProgress);
        }
    }

    private void SyncCombatResourceUnlocksFromLearnedSkills()
    {
        if (_unit_progress == null)
            return;

        foreach (StringName skillId in _unit_progress.GetSortedSkillIdsTyped())
        {
            UnitSkillProgress skillProgress = _unit_progress.GetSkillProgress(skillId);
            if (skillProgress == null || !skillProgress.is_learned)
                continue;

            SkillDefinition skillDefinition = GetSkillDefinition(skillId);
            StringName practiceTrack = GetExclusivePracticeTrack(skillDefinition);
            if (practiceTrack == PracticeTrackMeditation)
                _unit_progress.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
            else if (practiceTrack == PracticeTrackCultivation)
                _unit_progress.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Aura));

        }
    }

    private UnitBaseAttributes GetUnitBaseAttributesSnapshotTyped()
    {
        if (_unit_progress?.unit_base_attributes == null)
            return new UnitBaseAttributes();
        return _unit_progress.unit_base_attributes.DuplicateState();
    }

    private List<StringName> GetSortedProfessionIds() => SortedKeys(_profession_defs);

    private static List<StringName> SortedKeys<T>(IReadOnlyDictionary<StringName, T> source)
    {
        List<StringName> keys = new(source?.Keys ?? Array.Empty<StringName>());
        keys.Sort((a, b) => string.CompareOrdinal((string)a, (string)b));
        return keys;
    }

}
