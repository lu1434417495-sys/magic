using System;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;
using GStringArray = Godot.Collections.Array<string>;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;
using GVector2IArray = Godot.Collections.Array<Godot.Vector2I>;

internal sealed partial class BattleSkillTargetValidationService
{
    private static readonly StringName EmptyStringName = new("");
    private static readonly StringName StatusBlackStarBrandElite = new("black_star_brand_elite");
    private static readonly StringName SourceSelectorSource = new("source");
    private static readonly StringName SourceSelectorAttacker = new("attacker");
    private static readonly StringName SourceSelectorOwner = new("owner");
    private static readonly StringName SourceSelectorCaster = new("caster");

    private WeakReference<IBattleSkillTargetValidationRuntimePort> _runtimeRef;
    private Func<BattleUnitState, StringName, int> _getScopedSkillLevel;

    private IBattleSkillTargetValidationRuntimePort _runtime
    {
        get =>
            _runtimeRef != null
            && _runtimeRef.TryGetTarget(out IBattleSkillTargetValidationRuntimePort runtime)
                ? runtime
                : null;
        set =>
            _runtimeRef =
                value != null ? new WeakReference<IBattleSkillTargetValidationRuntimePort>(value) : null;
    }

    private IBattleSkillTargetValidationRuntimePort Runtime => _runtime;

    internal void Setup(
        IBattleSkillTargetValidationRuntimePort runtime,
        Func<BattleUnitState, StringName, int> getScopedSkillLevel
    )
    {
        _runtime = runtime;
        _getScopedSkillLevel = getScopedSkillLevel;
    }

    internal void DisposeRuntime()
    {
        _runtime = null;
        _getScopedSkillLevel = null;
    }

    internal BattleUnitSkillValidationResult _validate_unit_skill_targets_result(
        BattleUnitState active_unit,
        BattleCommand command,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition cast_variant = null,
        bool requireAp = true
    )
    {
        BattleState state = Runtime?.GetState();
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (
            state == null
            || active_unit == null
            || command == null
            || skillDefinition == null
            || combatProfile == null
        )
        {
            return BattleUnitSkillValidationResult.Denied("技能或目标无效。");
        }

        bool allowRepeat = combatProfile.AllowRepeatTarget;
        GStringNameArray targetUnitIds = _normalize_target_unit_ids(command, allowRepeat);
        int skillLevel = _getScopedSkillLevel(
            active_unit,
            skillDefinition.SkillId
        );
        bool isNearbyUnits =
            combatProfile.TargetSelectionModeKind == BattleTargetSelectionMode.NearbyUnits;
        if (isNearbyUnits)
        {
            targetUnitIds = CollectNearbyUnitTargetIds(
                active_unit,
                skillDefinition,
                cast_variant,
                requireAp,
                skillLevel
            );
        }
        int minTargetCount = 1;
        int maxTargetCount = 1;
        if (_is_multi_unit_skill(skillDefinition) || isNearbyUnits)
        {
            minTargetCount = Math.Max(combatProfile.MinTargetCount, 1);
            maxTargetCount = Math.Max(
                combatProfile.GetEffectiveMaxTargetCount(skillLevel),
                minTargetCount
            );
        }
        bool isRandomChain =
            combatProfile.TargetSelectionModeKind == BattleTargetSelectionMode.RandomChain;
        if (targetUnitIds.Count == 0 && isNearbyUnits)
        {
            return BattleUnitSkillValidationResult.Denied("范围内没有符合条件的单位目标。");
        }
        if (targetUnitIds.Count == 0 && !isRandomChain)
        {
            return BattleUnitSkillValidationResult.Denied("技能或目标无效。");
        }
        if (isRandomChain)
        {
            int maxHitsPerTarget = Math.Max(
                combatProfile.MaxHitsPerTarget,
                1
            );
            List<BattleUnitState> randomChainPool = BuildRandomChainTargetPool(
                active_unit,
                skillDefinition,
                cast_variant,
                new Dictionary<StringName, int>(),
                maxHitsPerTarget
            );
            if (randomChainPool.Count == 0)
            {
                return BattleUnitSkillValidationResult.Denied("没有可用的随机连击目标。");
            }
            var candidateUnitIds = new List<StringName>();
            foreach (BattleUnitState candidate in randomChainPool)
            {
                if (candidate != null)
                {
                    candidateUnitIds.Add(candidate.unit_id);
                }
            }
            return BattleUnitSkillValidationResult.AllowedResult(
                System.Array.Empty<StringName>(),
                System.Array.Empty<BattleUnitState>(),
                candidateUnitIds
            );
        }
        if (targetUnitIds.Count < minTargetCount)
        {
            return BattleUnitSkillValidationResult.Denied($"至少需要选择 {minTargetCount} 个单位目标。");
        }
        if (targetUnitIds.Count > maxTargetCount)
        {
            return BattleUnitSkillValidationResult.Denied($"最多只能选择 {maxTargetCount} 个单位目标。");
        }
        if (!_is_multi_unit_skill(skillDefinition) && !isNearbyUnits && targetUnitIds.Count != 1)
        {
            return BattleUnitSkillValidationResult.Denied("当前技能只允许选择 1 个单位目标。");
        }
        if (
            !isNearbyUnits
            && combatProfile.SelectionOrderModeKind != BattleTargetSelectionOrderMode.Manual
        )
        {
            targetUnitIds = _sort_target_unit_ids_for_execution(targetUnitIds);
        }

        var targetUnits = new List<BattleUnitState>();
        foreach (StringName targetUnitId in targetUnitIds)
        {
            state.TryGetUnitTyped(targetUnitId, out BattleUnitState targetUnit);
            var huntProfile = BattleEquipmentHuntRules.FindDesignateProfile(state, active_unit, skillDefinition.SkillId);
            if (huntProfile != null && !BattleEquipmentHuntRules.CanDesignate(state, Runtime.GetGridService(), active_unit, targetUnit, huntProfile))
                return BattleUnitSkillValidationResult.Denied("猎物目标不满足锁定条件。");
            string specialValidationMessage = _get_unit_skill_target_validation_message(
                active_unit,
                targetUnit,
                skillDefinition,
                cast_variant
            );
            if (!string.IsNullOrEmpty(specialValidationMessage))
            {
                return BattleUnitSkillValidationResult.Denied(specialValidationMessage);
            }
            if (
                targetUnit == null
                || !_can_skill_target_unit(
                    active_unit,
                    targetUnit,
                    skillDefinition,
                    requireAp,
                    cast_variant
                )
            )
            {
                return BattleUnitSkillValidationResult.Denied("技能目标超出范围或不满足筛选条件。");
            }
            targetUnits.Add(targetUnit);
        }

        string effectApplicabilityMessage = GetEffectApplicabilityValidationMessage(
            targetUnits,
            skillDefinition
        );
        if (!string.IsNullOrEmpty(effectApplicabilityMessage))
            return BattleUnitSkillValidationResult.Denied(effectApplicabilityMessage);

        string sourceRetreatValidationMessage = GetSourceRetreatValidationMessage(
            active_unit,
            targetUnits,
            command,
            skillDefinition,
            cast_variant
        );
        if (!string.IsNullOrEmpty(sourceRetreatValidationMessage))
        {
            return BattleUnitSkillValidationResult.Denied(
                sourceRetreatValidationMessage
            );
        }
        string airbornePullValidationMessage = GetAirbornePullValidationMessage(
            active_unit,
            targetUnits,
            command,
            skillDefinition,
            cast_variant
        );
        if (!string.IsNullOrEmpty(airbornePullValidationMessage))
            return BattleUnitSkillValidationResult.Denied(airbornePullValidationMessage);
        string approachAttackValidationMessage = GetApproachAttackValidationMessage(
            active_unit,
            targetUnits,
            skillDefinition
        );
        if (!string.IsNullOrEmpty(approachAttackValidationMessage))
        {
            return BattleUnitSkillValidationResult.Denied(
                approachAttackValidationMessage
            );
        }
        string sequentialLineHitValidationMessage = GetSequentialLineHitValidationMessage(
            active_unit,
            targetUnits,
            skillDefinition
        );
        if (!string.IsNullOrEmpty(sequentialLineHitValidationMessage))
        {
            return BattleUnitSkillValidationResult.Denied(
                sequentialLineHitValidationMessage
            );
        }

        IReadOnlyList<Vector2I> emptyTargetCoords = Array.Empty<Vector2I>();
        BattleTargetCollectionResult collectedTargetCoords =
            Runtime?.GetTargetCollectionService().CollectCombatProfileTargetCoords(
                state,
                Runtime.GetGridService(),
                active_unit != null
                    ? active_unit.GetAnchorCoord()
                    : new Vector2I(-1, -1),
                combatProfile,
                emptyTargetCoords,
                active_unit,
                targetUnits,
                skillLevel
            ) ?? BattleTargetCollectionResult.UnhandledResult(emptyTargetCoords);
        List<Vector2I> previewCoords = BattleSkillTargetPlanRules.SortCoordsTyped(collectedTargetCoords.TargetCoords);
        AppendVaultDestinationPreviewCoord(
            previewCoords,
            active_unit,
            targetUnits,
            skillDefinition,
            cast_variant
        );
        return BattleUnitSkillValidationResult.AllowedResult(
            new List<StringName>(targetUnitIds),
            targetUnits,
            null,
            previewCoords
        );
    }

    internal BattleUnitSkillPreviewValidationResult _validate_unit_skill_preview_targets_result(
        BattleUnitReadView active_unit,
        BattleCommand command,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition cast_variant = null
    )
    {
        BattleState state = Runtime?.GetState();
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (
            state == null
            || !active_unit.IsValid
            || command == null
            || skillDefinition == null
            || combatProfile == null
        )
        {
            return BattleUnitSkillPreviewValidationResult.Denied("技能或目标无效。");
        }

        bool allowRepeat = combatProfile.AllowRepeatTarget;
        GStringNameArray targetUnitIds = _normalize_target_unit_ids(command, allowRepeat);
        int skillLevel = active_unit.GetKnownSkillLevel(skillDefinition.SkillId);
        bool isNearbyUnits =
            combatProfile.TargetSelectionModeKind == BattleTargetSelectionMode.NearbyUnits;
        if (isNearbyUnits)
        {
            targetUnitIds = CollectNearbyUnitTargetIds(
                active_unit,
                skillDefinition,
                cast_variant,
                requireAp: true,
                skillLevel
            );
        }
        int minTargetCount = 1;
        int maxTargetCount = 1;
        if (_is_multi_unit_skill(skillDefinition) || isNearbyUnits)
        {
            minTargetCount = Math.Max(combatProfile.MinTargetCount, 1);
            maxTargetCount = Math.Max(
                combatProfile.GetEffectiveMaxTargetCount(skillLevel),
                minTargetCount
            );
        }
        bool isRandomChain =
            combatProfile.TargetSelectionModeKind == BattleTargetSelectionMode.RandomChain;
        if (targetUnitIds.Count == 0 && isNearbyUnits)
        {
            return BattleUnitSkillPreviewValidationResult.Denied("范围内没有符合条件的单位目标。");
        }
        if (targetUnitIds.Count == 0 && !isRandomChain)
        {
            return BattleUnitSkillPreviewValidationResult.Denied("技能或目标无效。");
        }
        if (isRandomChain)
        {
            int maxHitsPerTarget = Math.Max(
                combatProfile.MaxHitsPerTarget,
                1
            );
            List<BattleUnitReadView> randomChainPool = BuildRandomChainTargetPool(
                active_unit,
                skillDefinition,
                cast_variant,
                maxHitsPerTarget
            );
            if (randomChainPool.Count == 0)
            {
                return BattleUnitSkillPreviewValidationResult.Denied("没有可用的随机连击目标。");
            }
            var candidateUnitIds = new List<StringName>();
            foreach (BattleUnitReadView candidate in randomChainPool)
            {
                if (candidate.IsValid)
                {
                    candidateUnitIds.Add(candidate.UnitId);
                }
            }
            return BattleUnitSkillPreviewValidationResult.AllowedResult(
                System.Array.Empty<StringName>(),
                System.Array.Empty<BattleUnitReadView>(),
                candidateUnitIds
            );
        }
        if (targetUnitIds.Count < minTargetCount)
        {
            return BattleUnitSkillPreviewValidationResult.Denied($"至少需要选择 {minTargetCount} 个单位目标。");
        }
        if (targetUnitIds.Count > maxTargetCount)
        {
            return BattleUnitSkillPreviewValidationResult.Denied($"最多只能选择 {maxTargetCount} 个单位目标。");
        }
        if (!_is_multi_unit_skill(skillDefinition) && !isNearbyUnits && targetUnitIds.Count != 1)
        {
            return BattleUnitSkillPreviewValidationResult.Denied("当前技能只允许选择 1 个单位目标。");
        }
        if (
            !isNearbyUnits
            && combatProfile.SelectionOrderModeKind != BattleTargetSelectionOrderMode.Manual
        )
        {
            targetUnitIds = _sort_target_unit_ids_for_execution(targetUnitIds);
        }

        BattleStateReadView stateView = state.AsReadView();
        var targetUnits = new List<BattleUnitReadView>();
        foreach (StringName targetUnitId in targetUnitIds)
        {
            BattleUnitReadView targetUnit = stateView.GetUnit(targetUnitId);
            if (!active_unit.CanDesignateHuntTarget(state, Runtime.GetGridService(), skillDefinition.SkillId, targetUnit))
                return BattleUnitSkillPreviewValidationResult.Denied("猎物目标不满足锁定条件。");
            string specialValidationMessage = _get_unit_skill_target_validation_message(
                active_unit,
                targetUnit,
                skillDefinition,
                cast_variant
            );
            if (!string.IsNullOrEmpty(specialValidationMessage))
            {
                return BattleUnitSkillPreviewValidationResult.Denied(specialValidationMessage);
            }
            if (
                !targetUnit.IsValid
                || !_can_skill_target_unit(
                    active_unit,
                    targetUnit,
                    skillDefinition,
                    true,
                    cast_variant
                )
            )
            {
                return BattleUnitSkillPreviewValidationResult.Denied("技能目标超出范围或不满足筛选条件。");
            }
            targetUnits.Add(targetUnit);
        }

        string effectApplicabilityMessage = GetEffectApplicabilityValidationMessage(
            targetUnits.ConvertAll(unit => unit.DuplicateForPreview()),
            skillDefinition
        );
        if (!string.IsNullOrEmpty(effectApplicabilityMessage))
            return BattleUnitSkillPreviewValidationResult.Denied(effectApplicabilityMessage);

        string sourceRetreatValidationMessage = GetSourceRetreatValidationMessage(
            active_unit,
            targetUnits,
            command,
            skillDefinition,
            cast_variant
        );
        if (!string.IsNullOrEmpty(sourceRetreatValidationMessage))
        {
            return BattleUnitSkillPreviewValidationResult.Denied(
                sourceRetreatValidationMessage
            );
        }
        string airbornePullValidationMessage = GetAirbornePullValidationMessage(
            active_unit,
            targetUnits,
            command,
            skillDefinition,
            cast_variant
        );
        if (!string.IsNullOrEmpty(airbornePullValidationMessage))
        {
            return BattleUnitSkillPreviewValidationResult.Denied(
                airbornePullValidationMessage
            );
        }
        string approachAttackValidationMessage = GetApproachAttackValidationMessage(
            active_unit,
            targetUnits,
            skillDefinition
        );
        if (!string.IsNullOrEmpty(approachAttackValidationMessage))
        {
            return BattleUnitSkillPreviewValidationResult.Denied(
                approachAttackValidationMessage
            );
        }
        string sequentialLineHitValidationMessage = GetSequentialLineHitValidationMessage(
            active_unit,
            targetUnits,
            skillDefinition
        );
        if (!string.IsNullOrEmpty(sequentialLineHitValidationMessage))
        {
            return BattleUnitSkillPreviewValidationResult.Denied(
                sequentialLineHitValidationMessage
            );
        }

        IReadOnlyList<Vector2I> emptyTargetCoords = Array.Empty<Vector2I>();
        BattleTargetCollectionResult collectedTargetCoords =
            Runtime?.GetTargetCollectionService().CollectCombatProfileTargetCoords(
                state,
                Runtime.GetGridService(),
                active_unit.Coord,
                combatProfile,
                emptyTargetCoords,
                active_unit,
                targetUnits,
                skillLevel
            ) ?? BattleTargetCollectionResult.UnhandledResult(emptyTargetCoords);
        List<Vector2I> previewCoords = BattleSkillTargetPlanRules.SortCoordsTyped(collectedTargetCoords.TargetCoords);
        AppendVaultDestinationPreviewCoord(
            previewCoords,
            active_unit,
            targetUnits,
            skillDefinition,
            cast_variant
        );
        return BattleUnitSkillPreviewValidationResult.AllowedResult(
            new List<StringName>(targetUnitIds),
            targetUnits,
            null,
            previewCoords
        );
    }

    private string GetSourceRetreatValidationMessage(
        BattleUnitState activeUnit,
        IReadOnlyList<BattleUnitState> targetUnits,
        BattleCommand command,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    )
    {
        IReadOnlyList<CombatEffectDefinition> effectDefinitions =
            Runtime.GetSkillResolutionRules().CollectUnitSkillEffectDefinitions(
                skillDefinition,
                castVariant,
                activeUnit
            );
        CombatEffectDefinition sourceRetreatEffect =
            BattleSourceRetreatRules.FindEffect(effectDefinitions);
        if (sourceRetreatEffect == null)
        {
            return command?.source_retreat_direction != Vector2I.Zero
                ? "当前技能不接受后撤方向。"
                : "";
        }
        if (targetUnits == null || targetUnits.Count != 1 || targetUnits[0] == null)
            return "后撤技能必须选择一个单位目标。";

        BattleSourceRetreatPlan plan = Runtime?.GetMovementService().BuildSourceRetreatPlan(
            activeUnit,
            targetUnits[0].GetAnchorCoord(),
            command?.source_retreat_direction ?? Vector2I.Zero,
            sourceRetreatEffect.SourceRetreatDistance
        );
        return plan?.Allowed == true
            ? ""
            : plan?.Message ?? "后撤方向无效。";
    }

    private string GetApproachAttackValidationMessage(
        BattleUnitState activeUnit,
        IReadOnlyList<BattleUnitState> targetUnits,
        SkillDefinition skillDefinition
    )
    {
        if (!BattleApproachAttackRules.IsApproachAttackSkill(skillDefinition))
            return "";
        if (targetUnits == null || targetUnits.Count != 1 || targetUnits[0] == null)
            return "踏步攻击必须选择一个敌方单位。";

        BattleApproachAttackPlan plan = Runtime?.GetMovementService()
            .BuildApproachAttackPlan(activeUnit, targetUnits[0], skillDefinition);
        return plan?.Allowed == true
            ? ""
            : plan?.Message ?? "当前无法完成踏步推进。";
    }

    private string GetSequentialLineHitValidationMessage(
        BattleUnitState activeUnit,
        IReadOnlyList<BattleUnitState> targetUnits,
        SkillDefinition skillDefinition
    )
    {
        if (!BattleSequentialLineHitRules.IsSequentialLineHitSkill(skillDefinition))
            return "";
        if (targetUnits == null || targetUnits.Count != 1 || targetUnits[0] == null)
            return "连续直线攻击必须选择一个敌方首目标。";
        BattleSequentialLineHitPlan plan = BattleSequentialLineHitRules.BuildPlan(
            Runtime?.GetState(),
            Runtime?.GetGridService(),
            activeUnit,
            targetUnits[0],
            skillDefinition
        );
        return plan.Allowed ? "" : plan.Message;
    }

    private string GetAirbornePullValidationMessage(
        BattleUnitState activeUnit,
        IReadOnlyList<BattleUnitState> targetUnits,
        BattleCommand command,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    )
    {
        IReadOnlyList<CombatEffectDefinition> effectDefinitions =
            Runtime.GetSkillResolutionRules().CollectUnitSkillEffectDefinitions(
                skillDefinition,
                castVariant,
                activeUnit
            );
        CombatEffectDefinition effect = BattleAirbornePullRules.FindEffect(
            effectDefinitions
        );
        if (effect == null)
        {
            return command?.forced_move_destination_coord != new Vector2I(-1, -1)
                ? "当前技能不接受强制位移落点。"
                : "";
        }
        if (targetUnits == null || targetUnits.Count != 1 || targetUnits[0] == null)
            return "空中牵引必须选择一个单位目标。";
        BattleAirbornePullPlan plan = BattleAirbornePullRules.BuildPlan(
            Runtime?.GetState(),
            Runtime?.GetGridService(),
            activeUnit,
            targetUnits[0],
            effect,
            command?.forced_move_destination_coord ?? new Vector2I(-1, -1)
        );
        return plan.Allowed ? "" : plan.Message;
    }

    private string GetSourceRetreatValidationMessage(
        BattleUnitReadView activeUnit,
        IReadOnlyList<BattleUnitReadView> targetUnits,
        BattleCommand command,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    )
    {
        IReadOnlyList<CombatEffectDefinition> effectDefinitions =
            Runtime.GetSkillResolutionRules().CollectUnitSkillEffectDefinitions(
                skillDefinition,
                castVariant,
                activeUnit
            );
        CombatEffectDefinition sourceRetreatEffect =
            BattleSourceRetreatRules.FindEffect(effectDefinitions);
        if (sourceRetreatEffect == null)
        {
            return command?.source_retreat_direction != Vector2I.Zero
                ? "当前技能不接受后撤方向。"
                : "";
        }
        if (
            targetUnits == null
            || targetUnits.Count != 1
            || !targetUnits[0].IsValid
        )
            return "后撤技能必须选择一个单位目标。";

        BattleSourceRetreatPlan plan = Runtime?.GetMovementService().BuildSourceRetreatPlan(
            activeUnit,
            targetUnits[0].Coord,
            command?.source_retreat_direction ?? Vector2I.Zero,
            sourceRetreatEffect.SourceRetreatDistance
        );
        return plan?.Allowed == true
            ? ""
            : plan?.Message ?? "后撤方向无效。";
    }

    private string GetApproachAttackValidationMessage(
        BattleUnitReadView activeUnit,
        IReadOnlyList<BattleUnitReadView> targetUnits,
        SkillDefinition skillDefinition
    )
    {
        if (!BattleApproachAttackRules.IsApproachAttackSkill(skillDefinition))
            return "";
        if (
            targetUnits == null
            || targetUnits.Count != 1
            || !targetUnits[0].IsValid
        )
        {
            return "踏步攻击必须选择一个敌方单位。";
        }

        BattleApproachAttackPlan plan = Runtime?.GetMovementService()
            .BuildApproachAttackPlan(activeUnit, targetUnits[0], skillDefinition);
        return plan?.Allowed == true
            ? ""
            : plan?.Message ?? "当前无法完成踏步推进。";
    }

    private string GetSequentialLineHitValidationMessage(
        BattleUnitReadView activeUnit,
        IReadOnlyList<BattleUnitReadView> targetUnits,
        SkillDefinition skillDefinition
    )
    {
        if (!BattleSequentialLineHitRules.IsSequentialLineHitSkill(skillDefinition))
            return "";
        if (
            !activeUnit.IsValid
            || targetUnits == null
            || targetUnits.Count != 1
            || !targetUnits[0].IsValid
        )
        {
            return "连续直线攻击必须选择一个敌方首目标。";
        }
        BattleUnitState sourceUnit = Runtime?.GetState()?.GetAliveUnit(activeUnit.UnitId);
        BattleUnitState targetUnit = Runtime?.GetState()?.GetAliveUnit(targetUnits[0].UnitId);
        BattleSequentialLineHitPlan plan = BattleSequentialLineHitRules.BuildPlan(
            Runtime?.GetState(),
            Runtime?.GetGridService(),
            sourceUnit,
            targetUnit,
            skillDefinition
        );
        return plan.Allowed ? "" : plan.Message;
    }

    private string GetAirbornePullValidationMessage(
        BattleUnitReadView activeUnit,
        IReadOnlyList<BattleUnitReadView> targetUnits,
        BattleCommand command,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    )
    {
        IReadOnlyList<CombatEffectDefinition> effectDefinitions =
            Runtime.GetSkillResolutionRules().CollectUnitSkillEffectDefinitions(
                skillDefinition,
                castVariant,
                activeUnit
            );
        CombatEffectDefinition effect = BattleAirbornePullRules.FindEffect(
            effectDefinitions
        );
        if (effect == null)
        {
            return command?.forced_move_destination_coord != new Vector2I(-1, -1)
                ? "当前技能不接受强制位移落点。"
                : "";
        }
        if (
            targetUnits == null
            || targetUnits.Count != 1
            || !targetUnits[0].IsValid
        )
        {
            return "空中牵引必须选择一个单位目标。";
        }
        BattleAirbornePullPlan plan = BattleAirbornePullRules.BuildPlan(
            Runtime?.GetState(),
            Runtime?.GetGridService(),
            activeUnit,
            targetUnits[0],
            effect,
            command?.forced_move_destination_coord ?? new Vector2I(-1, -1)
        );
        return plan.Allowed ? "" : plan.Message;
    }

    internal GStringNameArray _normalize_target_unit_ids(
        BattleCommand command,
        bool allow_repeat = false
    )
    {
        var targetUnitIds = new GStringNameArray();
        if (command == null)
        {
            return targetUnitIds;
        }
        var seenIds = new HashSet<StringName>();
        StringName singleTargetId = ProgressionDataUtils.to_string_name(
            command.target_unit_id
        );
        if (!BattleSkillTargetPlanRules.StringNameIsEmpty(singleTargetId))
        {
            seenIds.Add(singleTargetId);
            targetUnitIds.Add(singleTargetId);
        }
        foreach (StringName targetUnitIdValue in command.TargetUnitIdsTyped)
        {
            StringName targetUnitId = ProgressionDataUtils.to_string_name(targetUnitIdValue);
            if (
                BattleSkillTargetPlanRules.StringNameIsEmpty(targetUnitId)
                || (!allow_repeat && seenIds.Contains(targetUnitId))
            )
            {
                continue;
            }
            seenIds.Add(targetUnitId);
            targetUnitIds.Add(targetUnitId);
        }
        return targetUnitIds;
    }

    internal GStringNameArray _sort_target_unit_ids_for_execution(GStringNameArray target_unit_ids)
    {
        BattleState state = Runtime?.GetState();
        if (state == null)
        {
            return (GStringNameArray)target_unit_ids.Duplicate();
        }
        var ids = new List<StringName>();
        foreach (StringName id in target_unit_ids)
        {
            ids.Add(id);
        }
        ids.Sort(
            (a, b) =>
            {
                state.TryGetUnitTyped(a, out BattleUnitState unitA);
                state.TryGetUnitTyped(b, out BattleUnitState unitB);
                if (unitA == null || unitB == null)
                {
                    return string.CompareOrdinal(a.ToString(), b.ToString());
                }
                Vector2I ca = unitA.GetAnchorCoord();
                Vector2I cb = unitB.GetAnchorCoord();
                if (ca.Y != cb.Y)
                    return ca.Y.CompareTo(cb.Y);
                if (ca.X != cb.X)
                    return ca.X.CompareTo(cb.X);
                return string.CompareOrdinal(a.ToString(), b.ToString());
            }
        );
        var sorted = new GStringNameArray();
        foreach (StringName id in ids)
        {
            sorted.Add(id);
        }
        return sorted;
    }

    internal bool _is_multi_unit_skill(SkillDefinition skillDefinition)
    {
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        return combatProfile != null
            && combatProfile.TargetSelectionModeKind == BattleTargetSelectionMode.MultiUnit;
    }

    private bool CanTargetEquipmentDefense(BattleUnitReadView source, BattleUnitReadView target, SkillDefinition skill)
    {
        foreach (var entry in source.ActiveDefenseSources())
        {
            if (BattleEquipmentDefenseActivationRules.ActivationSkill(entry.Profile) != skill?.SkillId) continue;
            if (entry.Profile is EquipmentTemporaryAllyDefenseDefinition temporary && temporary.SingleTarget)
            {
                bool self = source.UnitId == target.UnitId;
                if ((self ? !temporary.IncludeSource : !BattleTargetTeamRules.IsUnitValidForFilter(source, target, BattleTypedNames.TargetFilterAlly))
                    || !source.InDefenseReach(Runtime?.GetState(), Runtime?.GetGridService(), target, temporary.Radius)) return false;
                continue;
            }
            int radius = entry.Profile switch
            {
                EquipmentCoverInterceptionDefenseDefinition cover => cover.TargetRadius,
                EquipmentDamageRedirectDefenseDefinition redirect => redirect.TargetRadius,
                _ => -1,
            };
            if (radius >= 0 && (source.UnitId == target.UnitId
                || !BattleTargetTeamRules.IsUnitValidForFilter(source, target, BattleTypedNames.TargetFilterAlly)
                || !source.InDefenseReach(Runtime?.GetState(), Runtime?.GetGridService(), target, radius))) return false;
        }
        return true;
    }

    internal bool _can_skill_target_unit(
        BattleUnitState active_unit,
        BattleUnitState target_unit,
        SkillDefinition skillDefinition,
        bool require_ap = true,
        CombatCastVariantDefinition cast_variant = null
    )
    {
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (
            active_unit == null
            || target_unit == null
            || skillDefinition == null
            || combatProfile == null
        )
        {
            return false;
        }
        CombatSkillResourceCosts costs = Runtime.GetSkillTurnResolver().GetEffectiveSkillResourceCosts(
            active_unit,
            skillDefinition
        );
        if (
            require_ap
            && active_unit.GetCurrentAp() < costs.ApCost
        )
        {
            return false;
        }
        if (!SatisfiesRevivalTarget(active_unit, target_unit, skillDefinition, cast_variant)) return false;
        bool allowDeadTargets = SkillAllowsDeadUnitTargets(skillDefinition, cast_variant);
        if (
            !BattleSkillTargetPlanRules._is_unit_valid_for_effect(
                active_unit,
                target_unit,
                combatProfile.TargetTeamFilter,
                allowDeadTargets
            )
            || !BattleSkillCreatureTypeTargetRules.Allows(combatProfile, target_unit)
        )
        {
            return false;
        }
        if (
            AllRelevantUnitEffectsExcludeSource(
                active_unit,
                target_unit,
                skillDefinition,
                cast_variant,
                allowDeadTargets
            )
        )
        {
            return false;
        }
        if (
            !string.IsNullOrEmpty(
                _get_unit_skill_target_validation_message(
                    active_unit,
                    target_unit,
                    skillDefinition,
                    cast_variant
                )
            )
        )
        {
            return false;
        }
        if (!CanTargetEquipmentDefense(active_unit, target_unit, skillDefinition)) return false;
        if (!BattleObservationRules.CanTarget(Runtime?.GetState(), Runtime?.GetGridService(), active_unit, target_unit)) return false;
        BattleGridService gridService = Runtime?.GetGridService();
        if (
            gridService == null
            || gridService.GetDistanceBetweenUnits(active_unit, target_unit)
                > Runtime.GetEffectiveSkillRange(active_unit, skillDefinition)
        )
        {
            return false;
        }
        return true;
    }

    internal bool _can_skill_target_unit(
        BattleUnitReadView active_unit,
        BattleUnitReadView target_unit,
        SkillDefinition skillDefinition,
        bool require_ap = true,
        CombatCastVariantDefinition cast_variant = null
    )
    {
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (
            !active_unit.IsValid
            || !target_unit.IsValid
            || skillDefinition == null
            || combatProfile == null
        )
        {
            return false;
        }
        CombatSkillResourceCosts costs = Runtime.GetSkillTurnResolver().GetEffectiveSkillResourceCosts(
            active_unit,
            skillDefinition
        );
        if (require_ap && active_unit.CurrentAp < costs.ApCost)
        {
            return false;
        }
        if (!SatisfiesRevivalTarget(active_unit, target_unit, skillDefinition, cast_variant)) return false;
        bool allowDeadTargets = SkillAllowsDeadUnitTargets(skillDefinition, cast_variant);
        if (
            !BattleSkillTargetPlanRules._is_unit_valid_for_effect(
                active_unit,
                target_unit,
                combatProfile.TargetTeamFilter,
                allowDeadTargets
            )
            || !BattleSkillCreatureTypeTargetRules.Allows(combatProfile, target_unit)
        )
        {
            return false;
        }
        if (
            AllRelevantUnitEffectsExcludeSource(
                active_unit,
                target_unit,
                skillDefinition,
                cast_variant,
                allowDeadTargets
            )
        )
        {
            return false;
        }
        if (
            !string.IsNullOrEmpty(
                _get_unit_skill_target_validation_message(
                    active_unit,
                    target_unit,
                    skillDefinition,
                    cast_variant
                )
            )
        )
        {
            return false;
        }
        if (!CanTargetEquipmentDefense(active_unit, target_unit, skillDefinition)) return false;
        if (!active_unit.CanObserveTarget(Runtime?.GetState(), Runtime?.GetGridService(), target_unit)) return false;
        BattleGridService gridService = Runtime?.GetGridService();
        if (
            gridService == null
            || gridService.GetDistanceBetweenUnits(active_unit, target_unit)
                > Runtime.GetEffectiveSkillRange(active_unit, skillDefinition)
        )
        {
            return false;
        }
        return true;
    }

    private bool SatisfiesRevivalTarget(BattleUnitReadView source, BattleUnitReadView target,
        SkillDefinition skill, CombatCastVariantDefinition variant)
    {
        foreach (var effect in Runtime.GetSkillResolutionRules().CollectUnitSkillEffectDefinitions(skill, variant, source))
            if (effect?.HealFatalDeadOnly == true && !target.CanRevive(Runtime?.GetState())) return false;
        return true;
    }

    private static bool SkillAllowsDeadUnitTargets(
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    )
    {
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (
            combatProfile == null
            || !BattleTargetTeamRules.IsBeneficialFilter(combatProfile.TargetTeamFilter)
        )
        {
            return false;
        }
        foreach (CombatEffectDefinition effect in combatProfile.EffectDefinitions ?? Array.Empty<CombatEffectDefinition>())
        {
            if (IsRevivingHealEffect(effect))
                return true;
        }
        foreach (CombatEffectDefinition effect in castVariant?.EffectDefinitions ?? Array.Empty<CombatEffectDefinition>())
        {
            if (IsRevivingHealEffect(effect))
                return true;
        }
        return false;
    }

    private static bool IsRevivingHealEffect(CombatEffectDefinition effect) =>
        BattleEffectTargetRequirementRules.AllowsDeadUnitTarget(effect);

    private bool AllRelevantUnitEffectsExcludeSource(
        BattleUnitState activeUnit,
        BattleUnitState targetUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant,
        bool allowDeadTargets
    )
    {
        if (
            activeUnit == null
            || targetUnit == null
            || BattleSkillTargetPlanRules.StringNameIsEmpty(activeUnit.unit_id)
            || activeUnit.unit_id != targetUnit.unit_id
        )
        {
            return false;
        }

        bool sawRelevantEffect = false;
        foreach (
            CombatEffectDefinition effectDefinition in Runtime.GetSkillResolutionRules().CollectUnitSkillEffectDefinitions(
                skillDefinition,
                castVariant,
                activeUnit
            )
        )
        {
            if (
                effectDefinition == null
                || !BattleSkillTargetPlanRules._is_unit_valid_for_effect(
                    activeUnit,
                    targetUnit,
                    BattleSkillTargetPlanRules.ResolveEffectTargetFilter(skillDefinition, effectDefinition),
                    allowDeadTargets
                )
            )
            {
                continue;
            }
            sawRelevantEffect = true;
            if (!effectDefinition.ExcludeSource)
            {
                return false;
            }
        }
        return sawRelevantEffect;
    }

    private bool AllRelevantUnitEffectsExcludeSource(
        BattleUnitReadView activeUnit,
        BattleUnitReadView targetUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant,
        bool allowDeadTargets
    )
    {
        if (
            !activeUnit.IsValid
            || !targetUnit.IsValid
            || BattleSkillTargetPlanRules.StringNameIsEmpty(activeUnit.UnitId)
            || activeUnit.UnitId != targetUnit.UnitId
        )
        {
            return false;
        }

        bool sawRelevantEffect = false;
        foreach (
            CombatEffectDefinition effectDefinition in Runtime.GetSkillResolutionRules().CollectUnitSkillEffectDefinitions(
                skillDefinition,
                castVariant,
                activeUnit
            )
        )
        {
            if (
                effectDefinition == null
                || !BattleSkillTargetPlanRules._is_unit_valid_for_effect(
                    activeUnit,
                    targetUnit,
                    BattleSkillTargetPlanRules.ResolveEffectTargetFilter(skillDefinition, effectDefinition),
                    allowDeadTargets
                )
            )
            {
                continue;
            }
            sawRelevantEffect = true;
            if (!effectDefinition.ExcludeSource)
            {
                return false;
            }
        }
        return sawRelevantEffect;
    }

    internal BattleUnitSkillTargetAffordance GetUnitSkillTargetAffordance(
        BattleUnitState activeUnit,
        BattleUnitState targetUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant = null,
        bool requireAp = true
    )
    {
        string reason = _get_unit_skill_target_validation_message(
            activeUnit,
            targetUnit,
            skillDefinition,
            castVariant
        );
        if (!string.IsNullOrEmpty(reason))
            return BattleUnitSkillTargetAffordance.Denied(reason);
        bool allowed = _can_skill_target_unit(
            activeUnit,
            targetUnit,
            skillDefinition,
            requireAp,
            castVariant
        );
        if (allowed)
        {
            return BattleUnitSkillTargetAffordance.AllowedResult();
        }
        return BattleUnitSkillTargetAffordance.Denied(
            "技能目标超出范围或不满足筛选条件。"
        );
    }

    private string GetPositionSwapValidationMessage(
        BattleUnitState activeUnit,
        BattleUnitState targetUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    )
    {
        CombatEffectDefinition effect = BattlePositionSwapRules.FindEffect(
            Runtime.GetSkillResolutionRules().CollectUnitSkillEffectDefinitions(
                skillDefinition,
                castVariant,
                activeUnit
            )
        );
        if (effect == null)
            return "";
        BattlePositionSwapPlan plan = BattlePositionSwapRules.BuildPlan(
            Runtime?.GetState(),
            Runtime?.GetGridService(),
            activeUnit,
            targetUnit
        );
        return plan.Allowed ? "" : plan.Message;
    }

    private string GetPositionSwapValidationMessage(
        BattleUnitReadView activeUnit,
        BattleUnitReadView targetUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    )
    {
        CombatEffectDefinition effect = BattlePositionSwapRules.FindEffect(
            Runtime.GetSkillResolutionRules().CollectUnitSkillEffectDefinitions(
                skillDefinition,
                castVariant,
                activeUnit
            )
        );
        if (effect == null)
            return "";
        BattlePositionSwapPlan plan = BattlePositionSwapRules.BuildPlan(
            Runtime?.GetState(),
            Runtime?.GetGridService(),
            activeUnit,
            targetUnit
        );
        return plan.Allowed ? "" : plan.Message;
    }

    private string GetFacingLockLineOfSightValidationMessage(
        BattleUnitReadView source, BattleUnitReadView target, SkillDefinition skill,
        CombatCastVariantDefinition castVariant)
    {
        if (skill?.CombatProfile?.RequiresLos != true) return "";
        foreach (CombatEffectDefinition effect in Runtime.GetSkillResolutionRules().CollectUnitSkillEffectDefinitions(
            skill, castVariant, source))
        {
            if (effect?.LockFacing != true && effect?.HealFatalDeadOnly != true) continue;
            return BattleSkillLineOfSightRules.HasClearTargetLine(Runtime.GetState(), Runtime.GetGridService(), source, target)
                ? "" : "墙体或不可通行地形遮挡了目标。";
        }
        return "";
    }

    internal string _get_unit_skill_target_validation_message(
        BattleUnitState active_unit,
        BattleUnitState target_unit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition cast_variant = null
    )
    {
        string stealthMessage = BattleEquipmentStealthRules.GetBlockReason(Runtime?.GetState(),
            Runtime?.GetGridService(), active_unit, skillDefinition?.SkillId ?? EmptyStringName, target_unit);
        if (stealthMessage != "") return stealthMessage;
        string lineOfSightMessage = GetFacingLockLineOfSightValidationMessage(
            new BattleUnitReadView(active_unit), new BattleUnitReadView(target_unit), skillDefinition, cast_variant);
        if (lineOfSightMessage != "") return lineOfSightMessage;
        if (skillDefinition?.CombatProfile?.RearAttack != null)
        {
            BattleRearAttackPlan plan = Runtime.GetMovementService().BuildRearAttackPlan(active_unit, target_unit, skillDefinition);
            if (!plan.Allowed) return plan.Message;
        }
        string positionSwapMessage = GetPositionSwapValidationMessage(
            active_unit,
            target_unit,
            skillDefinition,
            cast_variant
        );
        if (!string.IsNullOrEmpty(positionSwapMessage))
        {
            return positionSwapMessage;
        }
        string vaultMessage = GetVaultBehindTargetValidationMessage(
            active_unit,
            target_unit,
            skillDefinition,
            cast_variant
        );
        if (!string.IsNullOrEmpty(vaultMessage))
        {
            return vaultMessage;
        }
        string bodySizeOverrideMessage = _get_body_size_category_override_validation_message(
            active_unit,
            target_unit,
            skillDefinition,
            cast_variant
        );
        if (!string.IsNullOrEmpty(bodySizeOverrideMessage))
        {
            return bodySizeOverrideMessage;
        }
        string executeMessage = GetExecuteTargetValidationMessage(
            active_unit,
            target_unit,
            skillDefinition,
            cast_variant
        );
        if (!string.IsNullOrEmpty(executeMessage))
        {
            return executeMessage;
        }
        if (!BattleTemporalStatusService.CanTargetTimeStasis(target_unit, skillDefinition))
        {
            return "目标处于时间静滞，只有时间系解控技能能够作用。";
        }
        string targetStatusRequirementMessage = GetTargetStatusRequirementValidationMessage(
            active_unit,
            target_unit,
            skillDefinition,
            cast_variant
        );
        if (!string.IsNullOrEmpty(targetStatusRequirementMessage))
        {
            return targetStatusRequirementMessage;
        }
        StringName skillId = skillDefinition?.SkillId ?? EmptyStringName;
        if (
            Runtime.IsBlackCrownSealSkill(skillId)
            && !Runtime.IsBlackCrownSealTargetEligible(active_unit, target_unit)
        )
        {
            return "黑冠封印只能对 boss 施放。";
        }
        if (Runtime.IsDoomShiftSkill(skillId))
        {
            if (target_unit == null || active_unit == null)
            {
                return "断命换位的目标无效。";
            }
            if (target_unit.unit_id == active_unit.unit_id)
            {
                return "断命换位不能以自己为目标。";
            }
        }
        if (
            Runtime.IsCrownBreakSkill(skillId)
            && !Runtime.IsCrownBreakTargetEligible(active_unit, target_unit)
        )
        {
            return "折冠只能对已被黑星烙印的 elite / boss 施放。";
        }
        if (
            Runtime.IsDoomSentenceSkill(skillId)
            && !Runtime.IsDoomSentenceTargetEligible(active_unit, target_unit)
        )
        {
            return "厄命宣判只能对 elite / boss 施放。";
        }
        return "";
    }

    internal string _get_unit_skill_target_validation_message(
        BattleUnitReadView active_unit,
        BattleUnitReadView target_unit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition cast_variant = null
    )
    {
        string stealthMessage = active_unit.StealthBlockReason(Runtime?.GetState(), Runtime?.GetGridService(), skillDefinition?.SkillId ?? EmptyStringName, target_unit);
        if (stealthMessage != "") return stealthMessage;
        string lineOfSightMessage = GetFacingLockLineOfSightValidationMessage(
            active_unit, target_unit, skillDefinition, cast_variant);
        if (lineOfSightMessage != "") return lineOfSightMessage;
        if (skillDefinition?.CombatProfile?.RearAttack != null)
        {
            BattleRearAttackPlan plan = Runtime.GetMovementService().BuildRearAttackPlan(active_unit, target_unit, skillDefinition);
            if (!plan.Allowed) return plan.Message;
        }
        string positionSwapMessage = GetPositionSwapValidationMessage(
            active_unit,
            target_unit,
            skillDefinition,
            cast_variant
        );
        if (!string.IsNullOrEmpty(positionSwapMessage))
        {
            return positionSwapMessage;
        }
        string vaultMessage = GetVaultBehindTargetValidationMessage(
            active_unit,
            target_unit,
            skillDefinition,
            cast_variant
        );
        if (!string.IsNullOrEmpty(vaultMessage))
        {
            return vaultMessage;
        }
        string bodySizeOverrideMessage = _get_body_size_category_override_validation_message(
            active_unit,
            target_unit,
            skillDefinition,
            cast_variant
        );
        if (!string.IsNullOrEmpty(bodySizeOverrideMessage))
        {
            return bodySizeOverrideMessage;
        }
        string executeMessage = GetExecuteTargetValidationMessage(
            active_unit,
            target_unit,
            skillDefinition,
            cast_variant
        );
        if (!string.IsNullOrEmpty(executeMessage))
        {
            return executeMessage;
        }
        if (
            target_unit.HasStatusEffect(BattleStatusSemanticTable.STATUS_TIME_STASIS)
            && !BattleTemporalStatusService.IsTemporalReleaseSkill(skillDefinition)
        )
        {
            return "目标处于时间静滞，只有时间系解控技能能够作用。";
        }
        string targetStatusRequirementMessage = GetTargetStatusRequirementValidationMessage(
            active_unit,
            target_unit,
            skillDefinition,
            cast_variant
        );
        if (!string.IsNullOrEmpty(targetStatusRequirementMessage))
        {
            return targetStatusRequirementMessage;
        }
        StringName skillId = skillDefinition?.SkillId ?? EmptyStringName;
        if (Runtime.IsBlackCrownSealSkill(skillId))
        {
            if (
                !BattleSkillTargetPlanRules._is_unit_valid_for_effect(active_unit, target_unit, BattleTypedNames.TargetFilterEnemy)
                || !target_unit.IsBossTarget
            )
            {
                return "黑冠封印只能对 boss 施放。";
            }
        }
        if (Runtime.IsDoomShiftSkill(skillId))
        {
            if (!target_unit.IsValid || !active_unit.IsValid)
            {
                return "断命换位的目标无效。";
            }
            if (target_unit.UnitId == active_unit.UnitId)
            {
                return "断命换位不能以自己为目标。";
            }
        }
        if (Runtime.IsCrownBreakSkill(skillId))
        {
            if (
                !BattleSkillTargetPlanRules._is_unit_valid_for_effect(active_unit, target_unit, BattleTypedNames.TargetFilterEnemy)
                || !target_unit.HasStatusEffect(StatusBlackStarBrandElite)
            )
            {
                return "折冠只能对已被黑星烙印的 elite / boss 施放。";
            }
        }
        if (Runtime.IsDoomSentenceSkill(skillId))
        {
            if (
                !BattleSkillTargetPlanRules._is_unit_valid_for_effect(active_unit, target_unit, BattleTypedNames.TargetFilterEnemy)
                || !target_unit.IsEliteOrBossTarget
            )
            {
                return "厄命宣判只能对 elite / boss 施放。";
            }
        }
        return "";
    }

    private string GetVaultBehindTargetValidationMessage(
        BattleUnitState activeUnit,
        BattleUnitState targetUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    )
    {
        if (!HasVaultBehindTargetEffect(skillDefinition, castVariant, activeUnit))
            return "";
        BattleVaultBehindTargetPlan plan = BattleVaultBehindTargetRules.BuildPlan(
            Runtime?.GetState(),
            Runtime?.GetGridService(),
            activeUnit,
            targetUnit
        );
        return plan.Allowed ? "" : plan.Message;
    }

    private string GetVaultBehindTargetValidationMessage(
        BattleUnitReadView activeUnit,
        BattleUnitReadView targetUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    )
    {
        if (!HasVaultBehindTargetEffect(skillDefinition, castVariant, activeUnit))
            return "";
        BattleVaultBehindTargetPlan plan = BattleVaultBehindTargetRules.BuildPlan(
            Runtime?.GetState(),
            Runtime?.GetGridService(),
            activeUnit,
            targetUnit
        );
        return plan.Allowed ? "" : plan.Message;
    }

    private bool HasVaultBehindTargetEffect(
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant,
        BattleUnitState activeUnit
    )
    {
        foreach (
            CombatEffectDefinition effectDefinition in Runtime.GetSkillResolutionRules().CollectUnitSkillEffectDefinitions(
                skillDefinition,
                castVariant,
                activeUnit
            )
        )
        {
            if (effectDefinition?.EffectKind == BattleEffectKind.VaultBehindTarget)
                return true;
        }
        return false;
    }

    private bool HasVaultBehindTargetEffect(
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant,
        BattleUnitReadView activeUnit
    )
    {
        foreach (
            CombatEffectDefinition effectDefinition in Runtime.GetSkillResolutionRules().CollectUnitSkillEffectDefinitions(
                skillDefinition,
                castVariant,
                activeUnit
            )
        )
        {
            if (effectDefinition?.EffectKind == BattleEffectKind.VaultBehindTarget)
                return true;
        }
        return false;
    }

    private void AppendVaultDestinationPreviewCoord(
        List<Vector2I> previewCoords,
        BattleUnitState activeUnit,
        IReadOnlyList<BattleUnitState> targetUnits,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    )
    {
        if (
            previewCoords == null
            || targetUnits == null
            || targetUnits.Count != 1
            || !HasVaultBehindTargetEffect(skillDefinition, castVariant, activeUnit)
        )
            return;
        BattleVaultBehindTargetPlan plan = BattleVaultBehindTargetRules.BuildPlan(
            Runtime?.GetState(),
            Runtime?.GetGridService(),
            activeUnit,
            targetUnits[0]
        );
        if (plan.Allowed && !previewCoords.Contains(plan.Destination))
            previewCoords.Add(plan.Destination);
        previewCoords.Sort(
            (left, right) =>
                left.Y != right.Y ? left.Y.CompareTo(right.Y) : left.X.CompareTo(right.X)
        );
    }

    private void AppendVaultDestinationPreviewCoord(
        List<Vector2I> previewCoords,
        BattleUnitReadView activeUnit,
        IReadOnlyList<BattleUnitReadView> targetUnits,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    )
    {
        if (
            previewCoords == null
            || targetUnits == null
            || targetUnits.Count != 1
            || !HasVaultBehindTargetEffect(skillDefinition, castVariant, activeUnit)
        )
            return;
        BattleVaultBehindTargetPlan plan = BattleVaultBehindTargetRules.BuildPlan(
            Runtime?.GetState(),
            Runtime?.GetGridService(),
            activeUnit,
            targetUnits[0]
        );
        if (plan.Allowed && !previewCoords.Contains(plan.Destination))
            previewCoords.Add(plan.Destination);
        previewCoords.Sort(
            (left, right) =>
                left.Y != right.Y ? left.Y.CompareTo(right.Y) : left.X.CompareTo(right.X)
        );
    }

    private string GetTargetStatusRequirementValidationMessage(
        BattleUnitState activeUnit,
        BattleUnitState targetUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    )
    {
        if (activeUnit == null || targetUnit == null || skillDefinition == null)
            return "";

        bool sawRelevantRequirement = false;
        CombatEffectDefinition firstFailedRequirement = null;
        bool allowDeadTargets = SkillAllowsDeadUnitTargets(skillDefinition, castVariant);
        foreach (
            CombatEffectDefinition effectDefinition in Runtime.GetSkillResolutionRules().CollectUnitSkillEffectDefinitions(
                skillDefinition,
                castVariant,
                activeUnit
            )
        )
        {
            if (effectDefinition == null)
                continue;
            if (
                !BattleSkillTargetPlanRules._is_unit_valid_for_effect(
                    activeUnit,
                    targetUnit,
                    BattleSkillTargetPlanRules.ResolveEffectTargetFilter(skillDefinition, effectDefinition),
                    allowDeadTargets
                )
            )
            {
                continue;
            }

            if (effectDefinition.EffectKind == BattleEffectKind.AdvanceStatusTicks)
            {
                sawRelevantRequirement = true;
                firstFailedRequirement ??= effectDefinition;
                BattleState state = Runtime?.GetState();
                if (state != null && state.TryGetUnitTyped(targetUnit.unit_id, out var tickTarget)
                    && Runtime.GetDamageResolver().BuildStatusTickAdvancePlanTyped(tickTarget, effectDefinition, state).Count > 0)
                    return "";
                continue;
            }

            StringName requiredStatusId = effectDefinition.RequiredTargetStatusId;
            if (BattleSkillTargetPlanRules.StringNameIsEmpty(requiredStatusId))
                return "";

            sawRelevantRequirement = true;
            firstFailedRequirement ??= effectDefinition;
            if (TargetStatusRequirementPasses(
                activeUnit,
                targetUnit,
                effectDefinition,
                requiredStatusId
            ))
            {
                return "";
            }
        }

        return sawRelevantRequirement
            ? BuildTargetStatusRequirementMessage(firstFailedRequirement)
            : "";
    }

    private string GetTargetStatusRequirementValidationMessage(
        BattleUnitReadView activeUnit,
        BattleUnitReadView targetUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    )
    {
        if (!activeUnit.IsValid || !targetUnit.IsValid || skillDefinition == null)
            return "";

        bool sawRelevantRequirement = false;
        CombatEffectDefinition firstFailedRequirement = null;
        bool allowDeadTargets = SkillAllowsDeadUnitTargets(skillDefinition, castVariant);
        foreach (
            CombatEffectDefinition effectDefinition in Runtime.GetSkillResolutionRules().CollectUnitSkillEffectDefinitions(
                skillDefinition,
                castVariant,
                activeUnit
            )
        )
        {
            if (effectDefinition == null)
                continue;
            if (
                !BattleSkillTargetPlanRules._is_unit_valid_for_effect(
                    activeUnit,
                    targetUnit,
                    BattleSkillTargetPlanRules.ResolveEffectTargetFilter(skillDefinition, effectDefinition),
                    allowDeadTargets
                )
            )
            {
                continue;
            }

            if (effectDefinition.EffectKind == BattleEffectKind.AdvanceStatusTicks)
            {
                sawRelevantRequirement = true;
                firstFailedRequirement ??= effectDefinition;
                BattleState state = Runtime?.GetState();
                if (state != null && state.TryGetUnitTyped(targetUnit.UnitId, out var tickTarget)
                    && Runtime.GetDamageResolver().BuildStatusTickAdvancePlanTyped(tickTarget, effectDefinition, state).Count > 0)
                    return "";
                continue;
            }

            StringName requiredStatusId = effectDefinition.RequiredTargetStatusId;
            if (BattleSkillTargetPlanRules.StringNameIsEmpty(requiredStatusId))
                return "";

            sawRelevantRequirement = true;
            firstFailedRequirement ??= effectDefinition;
            if (TargetStatusRequirementPasses(
                activeUnit,
                targetUnit,
                effectDefinition,
                requiredStatusId
            ))
            {
                return "";
            }
        }

        return sawRelevantRequirement
            ? BuildTargetStatusRequirementMessage(firstFailedRequirement)
            : "";
    }

    private static bool TargetStatusRequirementPasses(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        StringName requiredStatusId
    )
    {
        BattleStatusEffectState statusEntry = targetUnit?.GetStatusEffect(requiredStatusId);
        if (statusEntry == null)
            return false;
        int requiredStacks = Math.Max(effectDefinition?.RequiredTargetStatusMinStacks ?? 0, 1);
        if (Math.Max(statusEntry.stacks, 0) < requiredStacks)
            return false;
        return TargetStatusSourceRequirementPasses(
            effectDefinition,
            statusEntry.source_unit_id,
            sourceUnit?.unit_id ?? EmptyStringName
        );
    }

    private static bool TargetStatusRequirementPasses(
        BattleUnitReadView sourceUnit,
        BattleUnitReadView targetUnit,
        CombatEffectDefinition effectDefinition,
        StringName requiredStatusId
    )
    {
        if (!targetUnit.HasStatusEffect(requiredStatusId))
            return false;
        int requiredStacks = Math.Max(effectDefinition?.RequiredTargetStatusMinStacks ?? 0, 1);
        if (Math.Max(targetUnit.GetStatusStacks(requiredStatusId), 0) < requiredStacks)
            return false;
        return TargetStatusSourceRequirementPasses(
            effectDefinition,
            targetUnit.GetStatusSourceUnitId(requiredStatusId),
            sourceUnit.UnitId
        );
    }

    private static bool TargetStatusSourceRequirementPasses(
        CombatEffectDefinition effectDefinition,
        StringName statusSourceUnitId,
        StringName sourceUnitId
    )
    {
        StringName sourceSelector = effectDefinition?.RequiredTargetStatusSourceSelector;
        if (BattleSkillTargetPlanRules.StringNameIsEmpty(sourceSelector))
            return true;
        if (
            sourceSelector == SourceSelectorSource
            || sourceSelector == SourceSelectorAttacker
            || sourceSelector == SourceSelectorOwner
            || sourceSelector == SourceSelectorCaster
        )
        {
            return !BattleSkillTargetPlanRules.StringNameIsEmpty(sourceUnitId)
                && (statusSourceUnitId ?? EmptyStringName) == sourceUnitId;
        }
        return false;
    }

    private static string BuildTargetStatusRequirementMessage(
        CombatEffectDefinition effectDefinition
    )
    {
        if (effectDefinition?.EffectKind == BattleEffectKind.AdvanceStatusTicks)
            return "目标没有符合来源条件、尚可提前结算的持续伤害。";
        StringName requiredStatusId = effectDefinition?.RequiredTargetStatusId ?? EmptyStringName;
        int requiredStacks = Math.Max(effectDefinition?.RequiredTargetStatusMinStacks ?? 0, 1);
        return $"目标缺少所需状态 {requiredStatusId} 至少 {requiredStacks} 层。";
    }

    private string GetExecuteTargetValidationMessage(
        BattleUnitState activeUnit,
        BattleUnitState targetUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    )
    {
        var lookup = FindSingleExecuteEffect(
            Runtime?.GetSkillResolutionRules()?.CollectUnitSkillEffectDefinitions(
                skillDefinition,
                castVariant,
                activeUnit
            ) ?? new List<CombatEffectDefinition>()
        );
        if (!string.IsNullOrEmpty(lookup.ErrorMessage))
        {
            return lookup.ErrorMessage;
        }
        if (lookup.Effect == null)
        {
            return "";
        }
        if (targetUnit == null)
        {
            return "律令死亡目标无效。";
        }
        if (!targetUnit.IsAlive())
        {
            return "";
        }
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (
            combatProfile == null
            || !BattleSkillTargetPlanRules._is_unit_valid_for_effect(activeUnit, targetUnit, combatProfile.TargetTeamFilter)
        )
        {
            return "";
        }
        BattleExecutePlan plan = BattleExecutionRules.BuildExecutePlan(
            activeUnit,
            targetUnit,
            BattleExecutionRuleParams.FromEffect(lookup.Effect, skillDefinition.SkillId)
        );
        return plan.CanExecute
            ? ""
            : $"{targetUnit.display_name} 当前生命高于律令死亡阈值。";
    }

    private string GetExecuteTargetValidationMessage(
        BattleUnitReadView activeUnit,
        BattleUnitReadView targetUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    )
    {
        var lookup = FindSingleExecuteEffect(
            Runtime?.GetSkillResolutionRules()?.CollectUnitSkillEffectDefinitions(
                skillDefinition,
                castVariant,
                activeUnit
            ) ?? new List<CombatEffectDefinition>()
        );
        if (!string.IsNullOrEmpty(lookup.ErrorMessage))
        {
            return lookup.ErrorMessage;
        }
        if (lookup.Effect == null)
        {
            return "";
        }
        if (!targetUnit.IsValid)
        {
            return "律令死亡目标无效。";
        }
        if (!targetUnit.IsAlive)
        {
            return "";
        }
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (
            combatProfile == null
            || !BattleSkillTargetPlanRules._is_unit_valid_for_effect(activeUnit, targetUnit, combatProfile.TargetTeamFilter)
        )
        {
            return "";
        }
        BattleExecutePlan plan = BattleExecutionRules.BuildExecutePlan(
            activeUnit,
            targetUnit,
            BattleExecutionRuleParams.FromEffect(lookup.Effect, skillDefinition.SkillId)
        );
        return plan.CanExecute
            ? ""
            : $"{targetUnit.DisplayName} 当前生命高于律令死亡阈值。";
    }

    internal (CombatEffectDefinition Effect, string ErrorMessage) FindSingleExecuteEffect(
        IReadOnlyList<CombatEffectDefinition> effectDefinitions
    )
    {
        CombatEffectDefinition found = null;
        foreach (
            CombatEffectDefinition effectDefinition in effectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (effectDefinition?.EffectKind != BattleEffectKind.Execute)
            {
                continue;
            }
            if (found != null)
            {
                return (null, "律令死亡效果配置无效。");
            }
            found = effectDefinition;
        }
        return (found, "");
    }

    internal string _get_body_size_category_override_validation_message(
        BattleUnitState active_unit,
        BattleUnitState target_unit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition cast_variant = null
    )
    {
        BattleState state = Runtime?.GetState();
        if (state == null || target_unit == null || skillDefinition == null)
        {
            return "";
        }
        BattleGridService gridService = Runtime?.GetGridService();
        if (gridService == null)
        {
            return "";
        }
        foreach (
            CombatEffectDefinition effectDefinition in Runtime.GetSkillResolutionRules().CollectUnitSkillEffectDefinitions(
                skillDefinition,
                cast_variant,
                active_unit
            )
        )
        {
            if (
                effectDefinition == null
                || effectDefinition.EffectKind != BattleEffectKind.BodySizeCategoryOverride
            )
            {
                continue;
            }
            StringName targetCategory = effectDefinition.BodySizeCategory;
            if (!BodySizeContentRules.IsValidBodySizeCategory(targetCategory))
            {
                continue;
            }
            Vector2I targetFootprint = BodySizeContentRules.GetFootprintForCategory(targetCategory);
            if (
                !gridService
                    .CanPlaceFootprint(
                        state,
                        target_unit.GetAnchorCoord(),
                        targetFootprint,
                        target_unit.unit_id,
                        target_unit
                    )
            )
            {
                return $"{target_unit.display_name} 周围空间不足，无法改变体型。";
            }
        }
        return "";
    }

    internal string _get_body_size_category_override_validation_message(
        BattleUnitReadView active_unit,
        BattleUnitReadView target_unit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition cast_variant = null
    )
    {
        BattleState state = Runtime?.GetState();
        if (state == null || !target_unit.IsValid || skillDefinition == null)
        {
            return "";
        }
        BattleGridService gridService = Runtime?.GetGridService();
        if (gridService == null)
        {
            return "";
        }
        foreach (
            CombatEffectDefinition effectDefinition in Runtime.GetSkillResolutionRules().CollectUnitSkillEffectDefinitions(
                skillDefinition,
                cast_variant,
                active_unit
            )
        )
        {
            if (
                effectDefinition == null
                || effectDefinition.EffectKind != BattleEffectKind.BodySizeCategoryOverride
            )
            {
                continue;
            }
            StringName targetCategory = effectDefinition.BodySizeCategory;
            if (!BodySizeContentRules.IsValidBodySizeCategory(targetCategory))
            {
                continue;
            }
            Vector2I targetFootprint = BodySizeContentRules.GetFootprintForCategory(targetCategory);
            if (
                !gridService
                    .CanPlaceFootprint(
                        state,
                        target_unit.Coord,
                        targetFootprint,
                        target_unit.UnitId,
                        target_unit
                    )
            )
            {
                return $"{target_unit.DisplayName} 周围空间不足，无法改变体型。";
            }
        }
        return "";
    }

    internal List<BattleUnitState> BuildRandomChainTargetPool(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant,
        IReadOnlyDictionary<StringName, int> chain_hit_counts,
        int max_hits_per_target
    )
    {
        var chainPool = new List<BattleUnitState>();
        BattleState state = Runtime?.GetState();
        if (state == null)
        {
            return chainPool;
        }
        foreach (BattleUnitState candidate in state.GetUnitsTyped())
        {
            if (
                candidate == null
                || candidate == active_unit
                || !candidate.IsAlive()
            )
            {
                continue;
            }
            StringName candidateId = ProgressionDataUtils.to_string_name(
                candidate.unit_id
            );
            if (
                BattleSkillTargetPlanRules.StringNameIsEmpty(candidateId)
                || (
                    chain_hit_counts != null
                    && chain_hit_counts.TryGetValue(candidateId, out int hitCount)
                    && hitCount >= max_hits_per_target
                )
            )
            {
                continue;
            }
            if (!_can_skill_target_unit(active_unit, candidate, skillDefinition, false, castVariant))
            {
                continue;
            }
            chainPool.Add(candidate);
        }
        return chainPool;
    }

    internal List<BattleUnitReadView> BuildRandomChainTargetPool(
        BattleUnitReadView active_unit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant,
        int max_hits_per_target
    )
    {
        var chainPool = new List<BattleUnitReadView>();
        BattleState state = Runtime?.GetState();
        if (state == null || !active_unit.IsValid)
        {
            return chainPool;
        }
        foreach (BattleUnitReadView candidate in state.AsReadView().AliveUnits())
        {
            if (
                !candidate.IsValid
                || candidate.UnitId == active_unit.UnitId
                || BattleSkillTargetPlanRules.StringNameIsEmpty(candidate.UnitId)
            )
            {
                continue;
            }
            if (max_hits_per_target <= 0)
            {
                continue;
            }
            if (!_can_skill_target_unit(active_unit, candidate, skillDefinition, false, castVariant))
            {
                continue;
            }
            chainPool.Add(candidate);
        }
        return chainPool;
    }
}
