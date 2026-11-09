using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed class BattleAiTypedActionHelper
{
    private static readonly StringName EmptyStringName = "";
    private static readonly StringName TargetFilterAny = "any";
    private static readonly StringName TargetFilterSelf = "self";
    private static readonly StringName TargetFilterAlly = "ally";
    private static readonly StringName TargetFilterEnemy = "enemy";
    private static readonly StringName SelectorNearestEnemy = "nearest_enemy";
    private static readonly StringName SelectorLowestHpEnemy = "lowest_hp_enemy";
    private static readonly StringName SelectorNearestAlly = "nearest_ally";
    private static readonly StringName SelectorLowestHpAlly = "lowest_hp_ally";
    private static readonly StringName SelectorSelf = "self";
    private static readonly StringName SelectorNearestRoleThreatEnemy = "nearest_role_threat_enemy";

    private const int HpBasisPointsDenominator = 10000;
    private const int RoleThreatMinEffectiveRange = 4;
    private const int RoleThreatDistanceWindow = 4;
    private const int RoleThreatMaxApproachDistance = 7;
    private const int RoleThreatMaxContactRange = 2;

    internal BattlePreview ResolveBarrierAwareUnitSkillPreview(
        BattleAiContext context,
        BattleCommand command,
        BattlePreview fastPreview,
        BattleAvailableSkillEntry skillEntry = null
    )
    {
        if (context?.SelectPreparedSpellOption(command) == true)
            return context.PreviewCommand(command) ?? new BattlePreview();
        if (skillEntry?.EntryRef.SourceKind == BattleSkillEntrySourceKind.TemporaryStudy)
            return context?.PreviewCommand(command) ?? new BattlePreview();
        if (
            fastPreview?.allowed != true
            || context?.state == null
            || (
                context.state.LayeredBarrierFieldCount <= 0
                && !RequiresCanonicalUnitSkillPreview(context, command, skillEntry)
            )
        )
        {
            return fastPreview;
        }
        return context.PreviewCommand(command) ?? new BattlePreview();
    }

    private static bool RequiresCanonicalUnitSkillPreview(
        BattleAiContext context,
        BattleCommand command,
        BattleAvailableSkillEntry skillEntry
    )
    {
        if (skillEntry?.EntryRef.SourceKind is BattleSkillEntrySourceKind.EquipmentSkill
            or BattleSkillEntrySourceKind.TemporaryStudy)
            return true;
        SkillDefinition skillDefinition = context?.GetSkillDefinitionTyped(
            command?.skill_id ?? new StringName("")
        );
        if (skillDefinition?.CombatProfile == null)
            return false;
        if (BattleEffectTargetRequirementRules.AllowsDeadUnitTarget(skillDefinition)) return true;
        if (
            skillDefinition.CombatProfile.TargetSelectionModeKind
            == BattleTargetSelectionMode.NearbyUnits
        )
            return true;
        // Ranged equipment passives are carried by the canonical preview even when
        // no optional volley is selected. Compare ordinary and augmented candidates
        // using that same projection, including multi-unit weapon-damage variants.
        if (BattleAttackDeliveryRules.Resolve(skillDefinition, context.unit_state)
            == BattleAttackDeliveryKind.RangedWeapon)
            return true;
        foreach (CombatCastVariantDefinition variant in skillDefinition.CombatProfile.CastVariants)
        {
            if (variant != null
                && BattleAttackDeliveryRules.Resolve(
                    skillDefinition, variant.EffectDefinitions, context.unit_state)
                    == BattleAttackDeliveryKind.RangedWeapon)
                return true;
        }
        if (
            skillDefinition.CombatProfile.Windup != null
            || skillDefinition.CombatProfile.ApproachAttack != null
            || skillDefinition.CombatProfile.RearAttack != null
            || skillDefinition.CombatProfile.LineThroughAttack != null
            || skillDefinition.CombatProfile.SequentialLineHit != null
            || skillDefinition.CombatProfile.ExcludedTargetCreatureTypeTags.Count > 0
            || skillDefinition.CombatProfile.RequiredTargetCreatureTypeTags.Count > 0
        )
            return true;
        // Single-unit damage candidates need canonical hit facts before scoring. The canonical
        // resolver also decides whether direct/save effects require an attack check.
        bool requiresHitPreview = skillDefinition.CombatProfile.TargetSelectionModeKind
            == BattleTargetSelectionMode.SingleUnit;
        foreach (CombatEffectDefinition effect in skillDefinition.CombatProfile.EffectDefinitions)
        {
            if (
                (requiresHitPreview && effect?.EffectKind is BattleEffectKind.Damage
                    or BattleEffectKind.RepeatAttackUntilFail
                    or BattleEffectKind.FixedRepeatAttack)
                || effect?.EffectKind
                is BattleEffectKind.VaultBehindTarget
                    or BattleEffectKind.SourceRetreat
                    or BattleEffectKind.PositionSwap
                    or BattleEffectKind.ChainDamage
                || effect?.ForcedMoveModeKind == BattleForcedMoveMode.AirbornePull
            )
                return true;
        }
        foreach (CombatCastVariantDefinition castVariant in skillDefinition.CombatProfile.CastVariants)
        {
            if (castVariant == null)
                continue;
            foreach (CombatEffectDefinition effect in castVariant.EffectDefinitions)
            {
                if (
                    (requiresHitPreview && effect?.EffectKind is BattleEffectKind.Damage
                        or BattleEffectKind.RepeatAttackUntilFail
                        or BattleEffectKind.FixedRepeatAttack)
                    || effect?.EffectKind
                    is BattleEffectKind.VaultBehindTarget
                        or BattleEffectKind.SourceRetreat
                        or BattleEffectKind.PositionSwap
                        or BattleEffectKind.ChainDamage
                    || effect?.ForcedMoveModeKind == BattleForcedMoveMode.AirbornePull
                )
                    return true;
            }
        }
        return false;
    }

    public List<StringName> ResolveKnownSkillIds(
        BattleAiContext context,
        IEnumerable<StringName> preferredSkillIds
    )
    {
        var results = new List<StringName>();
        foreach (BattleAvailableSkillEntry entry in ResolveAvailableSkillEntries(context, preferredSkillIds))
        {
            StringName skillId = entry.EntryRef.SkillId;
            if (!IsEmpty(skillId))
                results.Add(skillId);
        }
        return results;
    }

    internal List<BattleAvailableSkillEntry> ResolveAvailableSkillEntries(
        BattleAiContext context,
        IEnumerable<StringName> preferredSkillIds
    )
    {
        var results = new List<BattleAvailableSkillEntry>();
        BattleUnitState unitState = context?.unit_state;
        if (unitState == null)
            return results;

        BattleSkillAvailabilityService availabilityService = new(
            context?.skill_catalog,
            context?.GetSkillDefinitionIndexTyped(),
            context?.GetEquipmentAbilityBindingIndexTyped(),
            context?.GetItemDefinitionIndexTyped()
        );
        BattleSkillAvailabilityView availabilityView = availabilityService.BuildView(
            new BattleSkillAvailabilityQuery
            {
                User = unitState,
                Consumer = BattleSkillAvailabilityConsumer.AiPlanning,
                IncludeKnownSkills = true,
                IncludeEquipmentSkills = true,
                IncludeScopedAutoCast = false,
                WorldStep = context?.state?.GetEnvironmentSnapshot()?.WorldStep ?? -1,
                BattleState = context?.state,
            }
        );

        List<StringName> preferred = CopyStringNameList(preferredSkillIds);
        if (preferred.Count == 0)
        {
            foreach (BattleAvailableSkillEntry entry in availabilityView.SkillEntries)
            {
                if (entry?.IsSelectable == true
                    && (context.RestrictedSkillEntryId == "" || entry.EntryRef.SkillEntryId == context.RestrictedSkillEntryId))
                    results.Add(entry);
            }
            return results;
        }

        var seen = new HashSet<StringName>();
        foreach (StringName rawSkillId in preferred)
        {
            StringName skillId = ProgressionDataUtils.to_string_name(rawSkillId);
            if (IsEmpty(skillId) || seen.Contains(skillId))
                continue;
            seen.Add(skillId);
            foreach (BattleAvailableSkillEntry entry in availabilityView.SkillEntries)
            {
                if (entry?.IsSelectable == true && entry.EntryRef.SkillId == skillId
                    && (context.RestrictedSkillEntryId == "" || entry.EntryRef.SkillEntryId == context.RestrictedSkillEntryId))
                {
                    results.Add(entry);
                }
            }
        }
        return results;
    }

    public SkillDefinition GetSkillDefinition(BattleAiContext context, StringName skillId)
    {
        return context?.GetSkillDefinitionTyped(skillId);
    }

    public SkillDefinition GetSkillDefinition(
        BattleAiContext context,
        BattleAvailableSkillEntry entry
    )
    {
        return entry?.SkillDefinition ?? GetSkillDefinition(context, entry?.EntryRef.SkillId ?? "");
    }

    private static List<StringName> CopyStringNameList(IEnumerable<StringName> values)
    {
        var result = new List<StringName>();
        foreach (StringName value in values ?? Array.Empty<StringName>())
        {
            StringName normalizedValue = ProgressionDataUtils.to_string_name(value);
            if (!IsEmpty(normalizedValue))
            {
                result.Add(normalizedValue);
            }
        }
        return result;
    }

    public BattleSkillCastBlockReasonKind GetSkillCastBlockReason(
        BattleAiContext context,
        SkillDefinition skillDefinition
    )
    {
        BattleUnitState unitState = context?.unit_state;
        if (unitState == null || skillDefinition?.CombatProfile == null)
            return BattleSkillCastBlockReasonKind.InvalidSkillOrTarget;

        BattleSkillCastBlockReasonKind reason = context.skill_cast_block_reason_callback == null
            ? BattleSkillCastBlockReasonKind.SkillCastCheckUnbound
            : context.skill_cast_block_reason_callback.Invoke(unitState, skillDefinition);
        // A full-price resource prefilter must not hide a legal discounted candidate.
        // Other block reasons remain intact, and canonical preview validates the final cost.
        if (reason == BattleSkillCastBlockReasonKind.InsufficientMp
            && context.QueryEquipmentSpellOption(skillDefinition, skillDefinition.CombatProfile.EffectDefinitions).Prepared.Available)
            return BattleSkillCastBlockReasonKind.None;
        return reason;
    }

    public List<BattleUnitState> SortTargetUnits(
        BattleAiContext context,
        StringName targetFilter,
        StringName selector,
        bool allowDeadTargets = false
    )
    {
        StringName effectiveFilter = targetFilter;
        BattleUnitState actor = context?.unit_state;
        if (
            actor != null
            && actor.ai_blackboard?.madness_target_any_team == true
            && selector != SelectorSelf
        )
        {
            effectiveFilter = TargetFilterAny;
        }
        else if (
            selector == SelectorNearestEnemy
            || selector == SelectorLowestHpEnemy
            || selector == SelectorNearestRoleThreatEnemy
        )
        {
            effectiveFilter = TargetFilterEnemy;
        }
        else if (selector == SelectorNearestAlly || selector == SelectorLowestHpAlly)
        {
            effectiveFilter = TargetFilterAlly;
        }
        else if (selector == SelectorSelf)
        {
            effectiveFilter = TargetFilterSelf;
        }

        List<BattleUnitState> units = CollectUnitsByFilter(context, effectiveFilter, allowDeadTargets);
        BattleUnitState forcedTarget = context?.ResolveForcedTargetUnit(effectiveFilter);
        if (forcedTarget != null)
            return new List<BattleUnitState> { forcedTarget };
        BattleUnitState objectiveTarget = ResolvePriorityObjectiveTarget(
            context,
            actor,
            units
        );
        if (selector == SelectorSelf)
            return units;

        int nearestDistance = ResolveNearestDistance(context, units);
        var sorted = new List<BattleUnitState>(units);
        sorted.Sort(
            (left, right) => CompareTargets(context, left, right, selector, nearestDistance)
        );
        if (objectiveTarget != null)
        {
            sorted.Remove(objectiveTarget);
            sorted.Insert(0, objectiveTarget);
        }
        BattleUnitState commandedSummonTarget = ResolveCommandedSummonTarget(
            context,
            actor,
            sorted
        );
        if (commandedSummonTarget != null)
        {
            sorted.Remove(commandedSummonTarget);
            sorted.Insert(0, commandedSummonTarget);
        }
        return sorted;
    }

    private static BattleUnitState ResolveCommandedSummonTarget(
        BattleAiContext context,
        BattleUnitState actor,
        IReadOnlyList<BattleUnitState> candidates
    )
    {
        StringName targetUnitId = actor?.ai_blackboard?.summon_command_target_unit_id ?? "";
        if (
            actor?.ai_blackboard?.summoned != true
            || targetUnitId == ""
            || context?.state == null
            || context.grid_service == null
        )
        {
            return null;
        }
        foreach (BattleUnitState candidate in candidates ?? Array.Empty<BattleUnitState>())
        {
            if (
                candidate?.unit_id == targetUnitId
                && candidate.IsAlive()
                && BattleObservationRules.CanTarget(
                    context.state,
                    context.grid_service,
                    actor,
                    candidate
                )
            )
            {
                return candidate;
            }
        }
        return null;
    }

    private static BattleUnitState ResolvePriorityObjectiveTarget(
        BattleAiContext context,
        BattleUnitState actor,
        IReadOnlyList<BattleUnitState> candidates
    )
    {
        if (actor == null)
            return null;

        StringName targetUnitId;
        IReadOnlyList<StringName> priorityActorUnitIds;
        switch (context?.state?.ObjectiveRuntimeState)
        {
            case BattleBossObjectiveRuntimeState bossObjective:
                targetUnitId = bossObjective.TargetUnitId;
                priorityActorUnitIds = bossObjective.RequiredPartyUnitIds;
                break;
            case BattleInterceptObjectiveRuntimeState interceptObjective:
                targetUnitId = interceptObjective.TargetUnitId;
                priorityActorUnitIds = interceptObjective.RequiredPartyUnitIds;
                break;
            case BattleDefenseObjectiveRuntimeState defenseObjective:
                targetUnitId = defenseObjective.TargetUnitId;
                priorityActorUnitIds = context.state.GetEnemyUnitIdsTyped();
                break;
            default:
                return null;
        }
        if (!priorityActorUnitIds.Contains(actor.unit_id))
        {
            return null;
        }
        foreach (BattleUnitState candidate in candidates ?? Array.Empty<BattleUnitState>())
        {
            if (
                candidate?.unit_id == targetUnitId
                && candidate.IsAlive()
            )
            {
                return candidate;
            }
        }
        return null;
    }

    public List<CombatCastVariantDefinition> GetUnitCastVariantDefinitions(
        BattleAiContext context,
        SkillDefinition skillDefinition
    )
    {
        BattleUnitState actor = context?.unit_state;
        int skillLevel = actor != null ? GetSkillLevel(actor, skillDefinition?.SkillId ?? "") : 0;
        return GetUnitCastVariantDefinitions(context, skillDefinition, skillLevel);
    }

    public List<CombatCastVariantDefinition> GetUnitCastVariantDefinitions(
        BattleAiContext context,
        SkillDefinition skillDefinition,
        int skillLevel
    )
    {
        var options = new List<CombatCastVariantDefinition>();
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (combatProfile == null)
            return options;
        if (combatProfile.CastVariants.Count == 0)
        {
            options.Add(null);
            return options;
        }

        SkillEffectiveCombatDefinition effectiveDefinition =
            context?.skill_catalog?.GetEffectiveCombatDefinition(skillDefinition.SkillId, skillLevel)
            ?? SkillEffectiveCombatDefinition.BuildUncached(skillDefinition, skillLevel);
        foreach (CombatCastVariantDefinition castVariant in effectiveDefinition.UnlockedCastVariants)
        {
            if (
                castVariant != null
                && GetCastVariantTargetModeKind(combatProfile, castVariant) == BattleTargetMode.Unit
            )
                options.Add(castVariant);
        }
        return options;
    }

    public Dictionary<string, object> BuildPositionMetadata(
        UseUnitSkillActionDefinition action,
        BattleAiContext context,
        BattleUnitState targetUnit,
        SkillDefinition skillDefinition
    )
    {
        Dictionary<string, object> metadata = ResolveDesiredDistanceContract(
            action,
            context,
            skillDefinition
        );
        if (action.DistanceReferenceKind == EnemyAiDistanceReference.TargetUnit)
        {
            metadata["position_target_unit_id"] = targetUnit?.unit_id ?? EmptyStringName;
        }
        else if (action.DistanceReferenceKind == EnemyAiDistanceReference.EnemyFrontline)
        {
            BattleUnitState frontlineUnit = ResolveEnemyFrontlineUnit(context);
            if (frontlineUnit != null)
                metadata["position_target_unit_id"] = frontlineUnit.unit_id;
            else
                metadata["position_objective_kind"] = new StringName("none");
        }
        else
        {
            metadata["position_objective_kind"] = new StringName("none");
        }
        return metadata;
    }

    public List<CombatEffectDefinition> CollectUnitSkillEffectDefinitions(
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant,
        BattleUnitState activeUnit
    )
    {
        int skillLevel =
            activeUnit != null ? GetSkillLevel(activeUnit, skillDefinition?.SkillId ?? "") : 0;
        return CollectUnitSkillEffectDefinitions(skillDefinition, castVariant, skillLevel, activeUnit != null);
    }

    public List<CombatEffectDefinition> CollectUnitSkillEffectDefinitions(
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant,
        int skillLevel
    ) => CollectUnitSkillEffectDefinitions(skillDefinition, castVariant, skillLevel, true);

    private List<CombatEffectDefinition> CollectUnitSkillEffectDefinitions(
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant,
        int skillLevel,
        bool shouldFilter
    )
    {
        var effectDefinitions = new List<CombatEffectDefinition>();
        if (skillDefinition?.CombatProfile != null)
        {
            AddUnlockedEffectDefinitions(
                effectDefinitions,
                skillDefinition.CombatProfile.EffectDefinitions,
                skillLevel,
                shouldFilter
            );
        }
        if (castVariant != null)
        {
            AddUnlockedEffectDefinitions(
                effectDefinitions,
                castVariant.EffectDefinitions,
                skillLevel,
                shouldFilter
            );
        }
        return effectDefinitions;
    }

    public BattleTargetMode GetCastVariantTargetModeKind(
        CombatSkillDefinition combatProfile,
        CombatCastVariantDefinition castVariant
    )
    {
        if (castVariant == null)
            return BattleTargetMode.Unknown;
        BattleTargetMode targetMode = castVariant.TargetModeKind;
        return targetMode != BattleTargetMode.Unknown
            ? targetMode
            : combatProfile?.TargetModeKind ?? BattleTargetMode.Unknown;
    }

    public BattleCommand BuildUnitSkillCommand(
        BattleAiContext context,
        StringName skillId,
        BattleUnitState targetUnit,
        StringName skillVariantId
    ) => BuildUnitSkillCommand(
        context,
        new BattleSkillEntryRef(
            BattleSkillEntryIds.KnownSkill(skillId),
            ProgressionDataUtils.to_string_name(skillId),
            BattleSkillEntrySourceKind.KnownSkill,
            ""
        ),
        targetUnit,
        skillVariantId
    );

    public BattleCommand BuildUnitSkillCommand(
        BattleAiContext context,
        BattleAvailableSkillEntry entry,
        BattleUnitState targetUnit,
        StringName skillVariantId
    ) => BuildUnitSkillCommand(context, entry?.EntryRef ?? default, targetUnit, skillVariantId);

    public BattleCommand BuildUnitSkillCommand(
        BattleAiContext context,
        BattleSkillEntryRef entryRef,
        BattleUnitState targetUnit,
        StringName skillVariantId
    )
    {
        BattleUnitState actor = context?.unit_state;
        if (actor == null || targetUnit == null || IsEmpty(entryRef.SkillId))
            return null;
        return new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = actor.unit_id,
            skill_entry_id = entryRef.SkillEntryId,
            skill_id = entryRef.SkillId,
            skill_variant_id = skillVariantId,
            windup_tier =
                context.GetSkillDefinitionTyped(entryRef.SkillId)?.CombatProfile?.Windup != null
                    ? 1
                    : 0,
            target_unit_id = targetUnit.unit_id,
            target_coord = targetUnit.GetAnchorCoord(),
        };
    }

    public BattleAiDecision CreateDecision(
        UseUnitSkillActionDefinition action,
        BattleCommand command,
        string reasonText
    )
    {
        return new BattleAiDecision
        {
            command = command,
            action_id = action?.ActionId ?? EmptyStringName,
            reason_text = reasonText,
            score_bucket_id = action?.ScoreBucketId ?? EmptyStringName,
        };
    }

    public BattleAiDecision CreateScoredDecision(
        UseUnitSkillActionDefinition action,
        BattleCommand command,
        BattleAiScoreInput scoreInput,
        string reasonText
    )
    {
        BattleAiDecision decision = CreateDecision(action, command, reasonText);
        decision.skill_score_input = scoreInput;
        decision.score_input = scoreInput;
        return decision;
    }

    private List<BattleUnitState> CollectUnitsByFilter(BattleAiContext context, StringName targetFilter, bool allowDeadTargets)
    {
        var results = new List<BattleUnitState>();
        BattleState state = context?.state;
        BattleUnitState actor = context?.unit_state;
        if (state == null || actor == null)
            return results;
        foreach (BattleUnitState unit in state.GetUnitsTyped())
        {
            if (unit == null || (!unit.IsAlive() && !allowDeadTargets))
                continue;
            if (!MatchesTargetFilter(context, unit, targetFilter, allowDeadTargets))
                continue;
            results.Add(unit);
        }
        return results;
    }

    private static bool MatchesTargetFilter(
        BattleAiContext context,
        BattleUnitState targetUnit,
        StringName targetFilter,
        bool allowDeadTargets = false
    )
    {
        BattleUnitState actor = context?.unit_state;
        if (actor == null || targetUnit == null)
            return false;
        return BattleTargetTeamRules.IsUnitValidForFilter(
            actor,
            targetUnit,
            targetFilter,
            new BattleTargetTeamRules.TargetFilterOptions(
                AllowDeadTargets: allowDeadTargets,
                MadnessTargetAnyTeam: actor.ai_blackboard?.madness_target_any_team == true
            )
        );
    }

    private static int ResolveNearestDistance(
        BattleAiContext context,
        IReadOnlyList<BattleUnitState> units
    )
    {
        int nearestDistance = 999999;
        BattleUnitState actor = context?.unit_state;
        foreach (BattleUnitState unit in units ?? Array.Empty<BattleUnitState>())
        {
            if (unit == null)
                continue;
            nearestDistance = Math.Min(nearestDistance, DistanceBetweenUnits(actor, unit));
        }
        return nearestDistance;
    }

    private int CompareTargets(
        BattleAiContext context,
        BattleUnitState left,
        BattleUnitState right,
        StringName selector,
        int nearestDistance
    )
    {
        BattleUnitState actor = context?.unit_state;
        int leftHp = GetHpBasisPoints(left);
        int rightHp = GetHpBasisPoints(right);
        int leftDistance = DistanceBetweenUnits(actor, left);
        int rightDistance = DistanceBetweenUnits(actor, right);

        if (selector == SelectorNearestRoleThreatEnemy)
        {
            int leftThreat = GetRoleThreatSelectorScore(context, left, nearestDistance, leftDistance);
            int rightThreat = GetRoleThreatSelectorScore(context, right, nearestDistance, rightDistance);
            if (leftThreat != rightThreat)
                return rightThreat.CompareTo(leftThreat);
        }
        if (selector == SelectorLowestHpEnemy || selector == SelectorLowestHpAlly)
        {
            if (leftHp != rightHp)
                return leftHp.CompareTo(rightHp);
            if (leftDistance != rightDistance)
                return leftDistance.CompareTo(rightDistance);
        }
        else
        {
            if (leftDistance != rightDistance)
                return leftDistance.CompareTo(rightDistance);
            if (leftHp != rightHp)
                return leftHp.CompareTo(rightHp);
        }
        return CompareTargetUnitIds(left, right);
    }

    private static int CompareTargetUnitIds(BattleUnitState left, BattleUnitState right) =>
        string.CompareOrdinal(
            left?.unit_id.ToString() ?? "",
            right?.unit_id.ToString() ?? ""
        );

    private int GetRoleThreatSelectorScore(
        BattleAiContext context,
        BattleUnitState unit,
        int nearestDistance,
        int distance
    )
    {
        if (unit == null)
            return 0;
        int threatRange = ResolveUnitEffectiveThreatRange(context, unit);
        bool isLocalRoleThreat =
            threatRange >= RoleThreatMinEffectiveRange
            && distance <= nearestDistance + RoleThreatDistanceWindow
            && distance <= RoleThreatMaxApproachDistance;
        if (isLocalRoleThreat)
            return 1000 + threatRange * 10;
        return ResolveUnitContactThreatRange(context, unit) > 0 ? 500 : 0;
    }

    private int ResolveUnitContactThreatRange(BattleAiContext context, BattleUnitState threatUnit)
    {
        if (context == null || threatUnit == null)
            return -1;
        int bestRange = -1;
        foreach (
            StringName rawSkillId in threatUnit.GetKnownActiveSkillsViewTyped()
        )
        {
            StringName skillId = ProgressionDataUtils.to_string_name(rawSkillId);
            if (IsEmpty(skillId))
                continue;
            SkillDefinition skillDefinition = GetSkillDefinition(context, skillId);
            if (!IsHostileThreatSkill(skillDefinition))
                continue;
            if (!SkillHasTag(skillDefinition, "melee") && !SkillHasTag(skillDefinition, "weapon"))
                continue;
            int effectiveRange = BattleRangeService.GetEffectiveSkillRange(
                threatUnit,
                skillDefinition
            );
            if (effectiveRange <= 0 && SkillHasTag(skillDefinition, "melee"))
                effectiveRange = 1;
            if (effectiveRange > RoleThreatMaxContactRange)
                continue;
            bestRange = Math.Max(bestRange, effectiveRange);
        }

        int weaponRange = BattleRangeService.GetWeaponAttackRange(threatUnit);
        if (weaponRange > 0 && weaponRange <= RoleThreatMaxContactRange)
            bestRange = Math.Max(bestRange, weaponRange);
        return bestRange;
    }

    private int ResolveUnitEffectiveThreatRange(BattleAiContext context, BattleUnitState threatUnit)
    {
        if (context == null || threatUnit == null)
            return -1;
        int bestRange = -1;
        foreach (
            StringName rawSkillId in threatUnit.GetKnownActiveSkillsViewTyped()
        )
        {
            StringName skillId = ProgressionDataUtils.to_string_name(rawSkillId);
            if (IsEmpty(skillId))
                continue;
            SkillDefinition skillDefinition = GetSkillDefinition(context, skillId);
            if (!IsHostileThreatSkill(skillDefinition))
                continue;
            bestRange = Math.Max(
                bestRange,
                BattleRangeService.GetEffectiveSkillThreatRange(threatUnit, skillDefinition)
            );
        }
        if (bestRange < 0)
            bestRange = BattleRangeService.GetWeaponAttackRange(threatUnit);
        return bestRange;
    }

    private static Dictionary<string, object> ResolveDesiredDistanceContract(
        UseUnitSkillActionDefinition action,
        BattleAiContext context,
        SkillDefinition skillDefinition
    )
    {
        int configuredMin = action?.DesiredMinDistance ?? 0;
        int configuredMax = action?.DesiredMaxDistance ?? 0;
        int effectiveAttackRange = ResolveEffectiveAttackRange(context, skillDefinition);
        int resolvedMax = configuredMax;
        if (effectiveAttackRange >= 0)
            resolvedMax = effectiveAttackRange;
        int resolvedMin = configuredMin;
        if (resolvedMax >= 0 && resolvedMin > resolvedMax)
            resolvedMin = resolvedMax;
        return new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["desired_min_distance"] = resolvedMin,
            ["desired_max_distance"] = Math.Max(resolvedMax, resolvedMin),
            ["configured_desired_min_distance"] = configuredMin,
            ["configured_desired_max_distance"] = configuredMax,
            ["effective_attack_range"] = effectiveAttackRange,
        };
    }

    private static int ResolveEffectiveAttackRange(
        BattleAiContext context,
        SkillDefinition skillDefinition
    )
    {
        BattleUnitState actor = context?.unit_state;
        if (actor == null || skillDefinition == null)
            return -1;
        return BattleRangeService.GetEffectiveSkillThreatRange(actor, skillDefinition);
    }

    private BattleUnitState ResolveEnemyFrontlineUnit(BattleAiContext context)
    {
        List<BattleUnitState> targets = SortTargetUnits(
            context,
            TargetFilterEnemy,
            SelectorNearestEnemy
        );
        return targets.Count > 0 ? targets[0] : null;
    }

    internal static bool IsHostileThreatSkill(SkillDefinition skillDefinition)
    {
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (combatProfile == null)
            return false;
        if (
            combatProfile.TargetFilterKind == BattleTargetFilter.Ally
            || combatProfile.TargetFilterKind == BattleTargetFilter.Self
        )
        {
            return false;
        }
        if (
            SkillHasTag(skillDefinition, "output")
            || SkillHasTag(skillDefinition, "melee")
            || SkillHasTag(skillDefinition, "bow")
            || SkillHasTag(skillDefinition, "weapon")
        )
        {
            return true;
        }
        if (EffectListHasHostileThreat(combatProfile.EffectDefinitions))
            return true;
        foreach (CombatCastVariantDefinition castVariant in combatProfile.CastVariants)
        {
            if (castVariant != null && EffectListHasHostileThreat(castVariant.EffectDefinitions))
                return true;
        }
        return false;
    }

    private static bool EffectListHasHostileThreat(
        IEnumerable<CombatEffectDefinition> effectDefinitions
    )
    {
        foreach (
            CombatEffectDefinition effectDefinition in effectDefinitions
                ?? System.Array.Empty<CombatEffectDefinition>()
        )
        {
            if (effectDefinition == null)
                continue;
            if (
                effectDefinition.EffectKind == BattleEffectKind.Damage
                || effectDefinition.EffectKind == BattleEffectKind.AdvanceStatusTicks
                || effectDefinition.EffectKind == BattleEffectKind.ChainDamage
                || effectDefinition.EffectKind == BattleEffectKind.Execute
                || effectDefinition.EffectKind == BattleEffectKind.Charge
                || effectDefinition.EffectKind == BattleEffectKind.ForcedMove
                || effectDefinition.EffectKind == BattleEffectKind.PathStepAoe
                || effectDefinition.EffectKind == BattleEffectKind.Status
            )
            {
                return true;
            }
        }
        return false;
    }

    private static bool SkillHasTag(SkillDefinition skillDefinition, StringName expectedTag)
    {
        return skillDefinition != null && !IsEmpty(expectedTag) && skillDefinition.HasTag(expectedTag);
    }

    private static void AddUnlockedEffectDefinitions(
        List<CombatEffectDefinition> target,
        IEnumerable<CombatEffectDefinition> source,
        int skillLevel,
        bool shouldFilter
    )
    {
        foreach (
            CombatEffectDefinition effectDefinition in source
                ?? System.Array.Empty<CombatEffectDefinition>()
        )
        {
            if (IsEffectUnlockedForSkillLevel(effectDefinition, skillLevel, shouldFilter))
                target.Add(effectDefinition);
        }
    }

    private static bool IsEffectUnlockedForSkillLevel(
        CombatEffectDefinition effectDefinition,
        int skillLevel,
        bool shouldFilter
    )
    {
        if (effectDefinition == null)
            return false;
        if (!shouldFilter)
            return true;
        int minLevel = Math.Max(effectDefinition.MinSkillLevel, 0);
        int maxLevel = effectDefinition.MaxSkillLevel;
        return skillLevel >= minLevel && (maxLevel < 0 || skillLevel <= maxLevel);
    }

    private static int GetHpBasisPoints(BattleUnitState unit)
    {
        if (unit?.attribute_snapshot == null)
            return HpBasisPointsDenominator;
        int hpMax = Math.Max(unit.attribute_snapshot.GetValue("hp_max"), 1);
        int currentHp = Math.Clamp(unit.GetCurrentHp(), 0, hpMax);
        return Math.Clamp(
            (currentHp * HpBasisPointsDenominator) / hpMax,
            0,
            HpBasisPointsDenominator
        );
    }

    private static int DistanceBetweenUnits(BattleUnitState firstUnit, BattleUnitState secondUnit)
    {
        return BattleGridDistanceService.GetDistanceBetweenUnits(firstUnit, secondUnit);
    }

    private static int GetSkillLevel(BattleUnitState unitState, StringName skillId)
    {
        if (unitState == null || IsEmpty(skillId))
            return 0;
        int knownSkillLevel = unitState.GetKnownSkillLevelTyped(skillId);
        return knownSkillLevel > 0
            ? Math.Max(knownSkillLevel, 0)
            : unitState.KnowsActiveSkill(skillId)
                ? 1
                : 0;
    }

    private static bool IsEmpty(StringName value)
    {
        return value == null || string.IsNullOrEmpty(value.ToString());
    }
}
