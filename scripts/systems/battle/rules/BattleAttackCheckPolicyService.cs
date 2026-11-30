using System;
using System.Collections.Generic;
using Godot;

internal class BattleAttackCheckPolicyService
{
    private static readonly StringName ROUTE_SKILL_ATTACK_CHECK = "skill_attack_check";
    private static readonly StringName ROUTE_SKILL_ATTACK_PREVIEW = "skill_attack_preview";
    private static readonly StringName ROUTE_REPEAT_ATTACK_PREVIEW = "repeat_attack_preview";
    private static readonly StringName ROUTE_FORCE_HIT_NO_CRIT_PREVIEW = "force_hit_no_crit_preview";
    private static readonly StringName ROLL_KIND_SPELL_ATTACK = "spell_attack";
    private static readonly StringName ROLL_KIND_REPEAT_WEAPON_STAGE = "repeat_weapon_stage";
    private static readonly StringName SOURCE_DOMAIN_OBSERVATION = "observation";
    private static readonly StringName SOURCE_DOMAIN_EQUIPMENT = "equipment";
    private static readonly StringName SOURCE_DOMAIN_IDENTITY_TRAIT = "identity_trait";
    private static readonly StringName SOURCE_DOMAIN_SKILL_STATUS_STACK = "skill_status_stack";
    private static readonly StringName SOURCE_DOMAIN_STATUS = "status";
    private static readonly StringName SOURCE_DOMAIN_TERRAIN = "terrain";
    private static readonly StringName SOURCE_ID_UNSEEN_TARGET = "unseen_target";
    private static readonly StringName SOURCE_ID_REAR_ATTACK = "rear_attack";
    private static readonly StringName STACK_KEY_VISUAL_OBSCUREMENT = "visual_obscurement";
    private static readonly StringName STACK_KEY_EQUIPMENT_REAR_ATTACK = "equipment_rear_attack";
    private static readonly StringName STACK_MODE_MAX = "max";
    private static readonly StringName ENDPOINT_MODE_ATTACKER = "attacker";
    private static readonly StringName ENDPOINT_MODE_TARGET = "target";
    private static readonly StringName TARGET_TEAM_FILTER_ANY = "any";
    private static readonly StringName FOOTPRINT_MODE_ANY_CELL = "any_cell";
    private static readonly StringName COVERAGE_MODE_ENDPOINT = "endpoint";
    private static readonly StringName DELIVERY_FILTER_ANY = "any";
    private static readonly StringName APPLIES_TO_ATTACK_ROLL = "attack_roll";
    private static readonly StringName APPLIES_TO_ATTACK_ADVANTAGE = "attack_advantage";
    private static readonly StringName APPLIES_TO_ATTACK_DISADVANTAGE = "attack_disadvantage";

    private const int RepeatAttackPreviewStageGuard = 32;
    private BattleHitResolver _hitResolver;
    private IBattleEquipmentAttackCheckQuery _equipmentAttackCheckQuery;
    private BattleGridService _observationGrid;

    internal void Setup(
        BattleHitResolver hit_resolver,
        IBattleEquipmentAttackCheckQuery equipmentAttackCheckQuery = null,
        BattleGridService observationGrid = null
    )
    {
        _hitResolver = hit_resolver;
        _equipmentAttackCheckQuery = equipmentAttackCheckQuery;
        _observationGrid = observationGrid;
    }

    internal void Dispose()
    {
        _hitResolver = null;
        _equipmentAttackCheckQuery = null;
        _observationGrid = null;
    }

    internal void UnbindEquipmentAttackCheckQuery()
    {
        _equipmentAttackCheckQuery = null;
    }

    public BattleAttackRollModifierBundle BuildModifierBundle(
        BattleAttackCheckPolicyContext context
    )
    {
        var bundle = new BattleAttackRollModifierBundle();
        if (context == null)
        {
            return bundle;
        }

        var filteredSpecs = new List<BattleAttackRollModifierSpec>();
        foreach (BattleAttackRollModifierSpec candidate in CollectModifierCandidates(context))
        {
            if (ModifierApplies(candidate, context))
            {
                filteredSpecs.Add(candidate);
            }
        }

        BattleTerrainAttackDisadvantageResolution terrainDisadvantage =
            BattleTerrainAttackDisadvantageRules.Resolve(
                context,
                spec => ModifierApplies(spec, context)
            );
        if (terrainDisadvantage.IsValid && ModifierApplies(terrainDisadvantage.Spec, context))
            filteredSpecs.Add(terrainDisadvantage.Spec);

        if (_observationGrid != null && context.attacker_view.VisualAttackDisadvantage(context.battle_state, _observationGrid, context.target_view))
            filteredSpecs.Add(new BattleAttackRollModifierSpec
            {
                source_domain = SOURCE_DOMAIN_OBSERVATION, source_id = SOURCE_ID_UNSEEN_TARGET, source_instance_id = "unseen_target",
                label = "无法清楚看见目标", applies_to = APPLIES_TO_ATTACK_DISADVANTAGE, modifier_delta = 1,
                stack_key = STACK_KEY_VISUAL_OBSCUREMENT, stack_mode = STACK_MODE_MAX,
            });
        if (context.delivery_kind == BattleAttackDeliveryKind.MeleeWeapon)
        {
            int bonus = BattleEquipmentStealthRules.RearAttackBonus(context.attacker_view, context.target_view);
            if (bonus > 0) filteredSpecs.Add(new BattleAttackRollModifierSpec
            {
                source_domain = SOURCE_DOMAIN_EQUIPMENT, source_id = SOURCE_ID_REAR_ATTACK, source_instance_id = "rear_attack",
                label = "背击", applies_to = APPLIES_TO_ATTACK_ROLL, modifier_delta = bonus,
                stack_key = STACK_KEY_EQUIPMENT_REAR_ATTACK, stack_mode = STACK_MODE_MAX,
            });
        }

        foreach (BattleAttackRollModifierSpec spec in ResolveStackedSpecs(filteredSpecs))
        {
            bundle.AddSpec(spec);
        }
        if (
            terrainDisadvantage.IsValid
            && ContainsTerrainDisadvantage(bundle, terrainDisadvantage.Spec.source_instance_id)
        )
        {
            bundle.SetTerrainAttackDisadvantage(terrainDisadvantage.Contribution);
        }
        return bundle;
    }

    private static bool ContainsTerrainDisadvantage(
        BattleAttackRollModifierBundle bundle,
        string sourceInstanceId
    )
    {
        foreach (BattleAttackRollModifierSpec spec in bundle?.Breakdown
            ?? Array.Empty<BattleAttackRollModifierSpec>())
        {
            if (
                spec.AppliesToKind == BattleAttackRollModifierApplyTarget.AttackDisadvantage
                && spec.source_instance_id == sourceInstanceId
            )
                return true;
        }
        return false;
    }

    public BattleAttackCheckPolicyContext BuildSkillDefinitionAttackContext(
        BattleState battle_state,
        BattleUnitState active_unit,
        BattleUnitState target_unit,
        SkillDefinition skill_definition,
        StringName check_route,
        StringName trace_source,
        bool force_hit_no_crit,
        IReadOnlyList<CombatEffectDefinition> effective_effect_definitions = null
    )
    {
        BattleAttackCheckPolicyContext context = BuildContext(
            battle_state,
            active_unit,
            target_unit,
            skill_definition,
            ROLL_KIND_SPELL_ATTACK,
            check_route,
            trace_source,
            effective_effect_definitions
        );
        context.force_hit_no_crit = force_hit_no_crit;
        return context;
    }

    internal BattleAttackCheckPolicyContext BuildSkillDefinitionAttackContext(
        BattleState battle_state,
        BattleUnitReadView active_unit,
        BattleUnitReadView target_unit,
        SkillDefinition skill_definition,
        StringName check_route,
        StringName trace_source,
        bool force_hit_no_crit,
        IReadOnlyList<CombatEffectDefinition> effective_effect_definitions = null
    )
    {
        BattleAttackCheckPolicyContext context = BuildContext(
            battle_state,
            active_unit,
            target_unit,
            skill_definition,
            ROLL_KIND_SPELL_ATTACK,
            check_route,
            trace_source,
            effective_effect_definitions
        );
        context.force_hit_no_crit = force_hit_no_crit;
        return context;
    }

    public AttackCheckInput BuildAttackCheck(
        BattleAttackCheckPolicyContext context,
        int flat_bonus,
        int flat_penalty
    )
    {
        if (_hitResolver == null || context == null)
        {
            return new AttackCheckInput(invalid: true);
        }
        if (IsEmpty(context.roll_kind))
        {
            context.roll_kind = ROLL_KIND_SPELL_ATTACK;
        }

        BattleAttackRollModifierBundle modifierBundle = BuildModifierBundle(context);
        EquipmentAttackDefenseAdjustment defenseAdjustment = BuildAttackDefenseAdjustment(context);
        AttackCheckInput attackCheck = CopyAttackCheckWithModifiers(
            _hitResolver.BuildSkillDefinitionAttackCheck(
                context.attacker_view,
                context.target_view,
                context.skill_definition,
                flat_bonus + modifierBundle.TotalBonus,
                flat_penalty + modifierBundle.TotalPenalty,
                defenseAdjustment
            ),
            modifierBundle
        );
        return CopyAttackCheckWithCriticalOverride(context, attackCheck);
    }

    internal static BattleAttackCheckPolicyContext AsPrimaryCommandPreview(BattleAttackCheckPolicyContext context)
    {
        if (context != null && context.attack_action == null && context.delivery_kind != BattleAttackDeliveryKind.Unknown)
            context.attack_action = new BattleAttackActionContext(new BattleAttackActionId(1), 1,
                BattleEffectOrigin.PlayerCommand(), context.delivery_kind,
                new BattleRootDamageCommandState(context.battle_state));
        return context;
    }

    public AttackPreviewData BuildAttackPreview(
        BattleAttackCheckPolicyContext context,
        int flat_bonus = 0,
        int flat_penalty = 0
    )
    {
        var result = BuildAttackPreviewCore(context, flat_bonus, flat_penalty);
        CompleteDetachedPrecisionPreviewCheck(context, result);
        return result;
    }

    private static void CompleteDetachedPrecisionPreviewCheck(BattleAttackCheckPolicyContext context, AttackPreviewData result)
    {
        if (context == null) return;
        var source = context.attacker;
        var target = context.target;
        if (source?.EquipmentRangedCommandState?.PreviewOnly == true && source.EquipmentRangedCommandState.Qualified
            && context.force_hit_no_crit == false && result?.Stages?.Count > 0)
            BattleEquipmentCommandSupportRules.ConsumePrecisionOnAttackCheck(context.battle_state,
                source, target, context.attack_action, context.delivery_kind);
    }

    private AttackPreviewData BuildAttackPreviewCore(
        BattleAttackCheckPolicyContext context,
        int flat_bonus,
        int flat_penalty
    )
    {
        if (_hitResolver == null || context == null)
        {
            return new AttackPreviewData();
        }
        if (IsEmpty(context.roll_kind))
        {
            context.roll_kind = ROLL_KIND_SPELL_ATTACK;
        }

        if (context.force_hit_no_crit)
        {
            AttackPreviewData forcePreview = _hitResolver.BuildForceHitNoCritAttackPreview();
            context.check_route = ROUTE_FORCE_HIT_NO_CRIT_PREVIEW;
            AppendModifierBundlePayload(forcePreview, BuildModifierBundle(context));
            return forcePreview;
        }

        if (IsEmpty(context.check_route))
        {
            context.check_route = ROUTE_SKILL_ATTACK_PREVIEW;
        }

        BattleAttackRollModifierBundle modifierBundle = BuildModifierBundle(context);
        EquipmentAttackDefenseAdjustment defenseAdjustment = BuildAttackDefenseAdjustment(context);
        bool hasCriticalOverride =
            _equipmentAttackCheckQuery
                ?.ResolveCriticalHitOverride(context)
                ?.ForceCriticalOnHit == true;
        if (
            modifierBundle.IsEmpty()
            && defenseAdjustment.IsEmpty
            && !hasCriticalOverride
            && flat_bonus == 0
            && flat_penalty == 0
        )
        {
            return ApplyDefenderCriticalPreview(_hitResolver.BuildSkillDefinitionAttackPreview(
                context.battle_state,
                context.attacker_view,
                context.target_view,
                context.skill_definition,
                false
            ), context);
        }

        AttackCheckInput attackCheck = BuildAttackCheck(
            context,
            flat_bonus,
            flat_penalty
        );
        AttackCheckInput resolvedCheck = _hitResolver.BuildFateAwareAttackCheckPreview(
            context.battle_state,
            context.attacker_view,
            context.target_view,
            attackCheck
        );
        int successRate = resolvedCheck.SuccessRatePercent;
        int baseHitRate = resolvedCheck.BaseHitRatePercent;
        string previewText = resolvedCheck.PreviewText;
        bool forceCriticalOnHit =
            resolvedCheck.ForceCriticalOnHit
            && !resolvedCheck.CritLocked
            && !resolvedCheck.ForceHitNoCrit;

        var preview = new AttackPreviewData
        {
            SummaryText = forceCriticalOnHit
                ? $"预计命中率 {previewText}；命中后必定暴击"
                : $"预计命中率 {previewText}",
            Stages = new List<AttackPreviewStage>
            {
                new AttackPreviewStage(
                    hitRatePercent: successRate,
                    successRatePercent: successRate,
                    baseHitRatePercent: baseHitRate,
                    requiredRoll: resolvedCheck.RequiredRoll,
                    displayRequiredRoll: resolvedCheck.DisplayRequiredRoll,
                    previewText: previewText
                ),
            },
            HitRatePercent = successRate,
            SuccessRatePercent = successRate,
            BaseHitRatePercent = baseHitRate,
            ForceCriticalOnHit = forceCriticalOnHit,
            CritLocked = resolvedCheck.CritLocked,
            FatePreview = BattleFatePreviewData.FromAttackCheck(resolvedCheck),
        };
        AppendModifierBundlePayload(preview, modifierBundle);
        BattleHitResolver.AttachHitBreakdown(
            preview,
            resolvedCheck,
            modifierBundle.Breakdown,
            context.battle_state,
            context.attacker_view,
            context.target_view
        );
        return ApplyDefenderCriticalPreview(preview, context);
    }

    public AttackPreviewData BuildRepeatAttackPreview(
        BattleAttackCheckPolicyContext context,
        List<BattleRepeatAttackStageSpec> stage_specs
    )
    {
        var result = BuildRepeatAttackPreviewCore(context, stage_specs);
        CompleteDetachedPrecisionPreviewCheck(context, result);
        return result;
    }

    private AttackPreviewData BuildRepeatAttackPreviewCore(
        BattleAttackCheckPolicyContext context,
        List<BattleRepeatAttackStageSpec> stage_specs
    )
    {
        if (
            _hitResolver == null
            || context == null
            || !context.attacker_view.IsValid
            || !context.target_view.IsValid
            || context.skill_definition == null
            || stage_specs == null
            || stage_specs.Count == 0
        )
        {
            return new AttackPreviewData();
        }

        int normalizedStageCount = Mathf.Min(
            Mathf.Max(stage_specs.Count, 1),
            RepeatAttackPreviewStageGuard
        );
        var summaryChecks = new List<AttackCheckInput>();
        var stages = new List<AttackPreviewStage>();
        var combinedBreakdown = new List<BattleAttackRollModifierSpec>();
        BattleUnitState peekAttacker = context.attacker;
        if (peekAttacker == null && context.battle_state != null)
            context.battle_state.TryResolveUnitReadOnly(context.attacker_view.UnitId, out peekAttacker);
        BattlePredeterminedRollPreparation prepared = BattlePredeterminedRollRules.Peek(context.battle_state,
            peekAttacker, PredeterminedCheckKind.Attack);
        BattleDetachedPreviewState spentPreview = prepared != null ? BattleDetachedPreviewState.Create(context.battle_state,
            context.attacker, context.target) : null;
        if (spentPreview != null)
        {
            BattlePredeterminedRollRules.TryConsume(spentPreview.State,
                spentPreview.GetUnit(context.attacker_view.UnitId), PredeterminedCheckKind.Attack, out var consumed);
            BattlePredeterminedRollRules.Complete(spentPreview.State, consumed);
        }
        double pendingWeight = prepared != null ? 1.0 : 0.0;
        double spentWeight = prepared != null ? 0.0 : 1.0;
        int stageReachProbabilityBasisPoints = 10000;
        int expectedDamageBasisPoints = 0;
        int potentialDamageBasisPoints = 0;

        for (int stageIndex = 0; stageIndex < normalizedStageCount; stageIndex++)
        {
            BattleRepeatAttackStageSpec stageSpec = stage_specs[stageIndex];
            stageSpec = stageSpec.WithFateAware(true);
            BattleAttackCheckPolicyContext stageContext = CopyContextForRepeatStage(
                context,
                stageSpec,
                ROUTE_REPEAT_ATTACK_PREVIEW
            );
            AttackCheckInput attackCheck = BuildFateAwareRepeatAttackStageHitCheck(stageContext);
            if (spentPreview != null)
            {
                BattleAttackCheckPolicyContext ordinaryContext = CopyContextForRepeatStage(stageContext, stageSpec, ROUTE_REPEAT_ATTACK_PREVIEW);
                ordinaryContext.battle_state = spentPreview.State;
                ordinaryContext.attacker = spentPreview.GetUnit(context.attacker_view.UnitId);
                ordinaryContext.target = spentPreview.GetUnit(context.target_view.UnitId);
                AttackCheckInput ordinaryCheck = BuildFateAwareRepeatAttackStageHitCheck(ordinaryContext);
                attackCheck = _hitResolver.BlendPredeterminedSequenceCheck(context.battle_state,
                    context.attacker_view, context.target_view, prepared, attackCheck, ordinaryCheck,
                    stageSpec.stop_on_miss, stageIndex, ref pendingWeight, ref spentWeight);
            }
            summaryChecks.Add(attackCheck);
            int stageSuccessRate = attackCheck.SuccessRatePercent;
            stages.Add(
                new AttackPreviewStage(
                    hitRatePercent: stageSuccessRate,
                    successRatePercent: stageSuccessRate,
                    baseHitRatePercent: attackCheck.BaseHitRatePercent,
                    requiredRoll: attackCheck.RequiredRoll,
                    displayRequiredRoll: attackCheck.DisplayRequiredRoll,
                    previewText: attackCheck.PreviewText,
                    reachProbabilityBasisPoints: stageReachProbabilityBasisPoints,
                    damageMultiplierPercent: stageSpec.stage_damage_multiplier_percent
                )
            );
            expectedDamageBasisPoints = SaturatingAdd(
                expectedDamageBasisPoints,
                ResolveExpectedStageDamageBasisPoints(
                    stageReachProbabilityBasisPoints,
                    stageSuccessRate,
                    stageSpec.stage_damage_multiplier_percent
                )
            );
            potentialDamageBasisPoints = SaturatingAdd(
                potentialDamageBasisPoints,
                SaturatingMultiply(stageSpec.stage_damage_multiplier_percent, 100)
            );
            if (stageSpec.stop_on_miss)
            {
                stageReachProbabilityBasisPoints = Mathf.Clamp(
                    (int)Math.Round(
                        (double)stageReachProbabilityBasisPoints
                            * stageSuccessRate
                            / 100.0
                    ),
                    0,
                    10000
                );
            }
            foreach (BattleAttackRollModifierSpec spec in BuildModifierBundle(stageContext).Breakdown)
            {
                combinedBreakdown.Add(spec);
            }
        }

        var preview = new AttackPreviewData
        {
            SummaryText = AppendRepeatAttackStageSummary(
                _hitResolver.FormatRepeatAttackPreviewSummary(summaryChecks),
                stages
            ),
            Stages = stages,
            HitRatePercent = AverageStageRate(stages, stage => stage.SuccessRatePercent),
            SuccessRatePercent = AverageStageRate(stages, stage => stage.SuccessRatePercent),
            BaseHitRatePercent = AverageStageRate(stages, stage => stage.BaseHitRatePercent),
            BaseAttackBonus = stage_specs[0].stage_base_attack_bonus,
            FollowUpAttackPenalty = stage_specs[0].follow_up_attack_penalty,
            RepeatAttackExpectedDamageBasisPoints = expectedDamageBasisPoints,
            RepeatAttackPotentialDamageBasisPoints = potentialDamageBasisPoints,
            ForceCriticalOnHit = summaryChecks.Exists(
                check => check.ForceCriticalOnHit && !check.CritLocked && !check.ForceHitNoCrit
            ),
            CritLocked = summaryChecks.Count > 0 && summaryChecks[0].CritLocked,
            FatePreview = summaryChecks.Count > 0
                ? BattleFatePreviewData.FromAttackCheck(summaryChecks[0])
                : null,
        };
        if (combinedBreakdown.Count != 0)
        {
            preview.SetAttackRollModifierBreakdown(combinedBreakdown);
        }
        if (summaryChecks.Count > 0)
        {
            BattleHitResolver.AttachHitBreakdown(
                preview,
                summaryChecks[0],
                combinedBreakdown,
                context.battle_state,
                context.attacker_view,
                context.target_view
            );
        }
        return ApplyDefenderCriticalPreview(preview, context);
    }

    private static AttackPreviewData ApplyDefenderCriticalPreview(
        AttackPreviewData preview, BattleAttackCheckPolicyContext context)
    {
        if (preview == null || preview.ForceHitNoCrit || preview.CritLocked) return preview;
        BattleUnitState target = context.target;
        if (target == null && context.battle_state != null)
            context.battle_state.TryResolveUnitReadOnly(context.target_view.UnitId, out target);
        int chance = BattleEquipmentDefenseRules.GetCriticalDowngradeChance(context.battle_state, target);
        if (chance <= 0) return preview;
        preview.DefenderCriticalDowngradeBasisPoints = chance;
        preview.ForceCriticalOnHit = false;
        preview.FatePreview = preview.FatePreview?.WithDefenderCriticalDowngrade(chance);
        preview.SummaryText = preview.SummaryText.Replace("命中后必定暴击", "命中后先判为暴击")
            + $"；目标有 {chance / 100.0:0.##}% 概率将暴击降为普通命中";
        return preview;
    }

    public BattleAttackCheckPolicyContext BuildRepeatAttackStageContext(
        BattleState battle_state,
        BattleUnitState active_unit,
        BattleUnitState target_unit,
        SkillDefinition skill_definition,
        BattleRepeatAttackStageSpec stage_spec,
        StringName check_route,
        StringName trace_source
    )
    {
        BattleAttackCheckPolicyContext context = BuildContext(
            battle_state,
            active_unit,
            target_unit,
            skill_definition,
            ROLL_KIND_REPEAT_WEAPON_STAGE,
            check_route,
            trace_source
        );
        context.repeat_stage_spec = stage_spec;
        context.has_repeat_stage_spec = !stage_spec.Equals(default(BattleRepeatAttackStageSpec));
        return context;
    }

    internal BattleAttackCheckPolicyContext BuildRepeatAttackStageContext(
        BattleState battle_state,
        BattleUnitReadView active_unit,
        BattleUnitReadView target_unit,
        SkillDefinition skill_definition,
        BattleRepeatAttackStageSpec stage_spec,
        StringName check_route,
        StringName trace_source
    )
    {
        BattleAttackCheckPolicyContext context = BuildContext(
            battle_state,
            active_unit,
            target_unit,
            skill_definition,
            ROLL_KIND_REPEAT_WEAPON_STAGE,
            check_route,
            trace_source
        );
        context.repeat_stage_spec = stage_spec;
        context.has_repeat_stage_spec = !stage_spec.Equals(default(BattleRepeatAttackStageSpec));
        return context;
    }

    public AttackCheckInput BuildRepeatAttackStageHitCheck(BattleAttackCheckPolicyContext context)
    {
        if (_hitResolver == null || context == null || !context.has_repeat_stage_spec)
        {
            return new AttackCheckInput(invalid: true);
        }

        context.roll_kind = ROLL_KIND_REPEAT_WEAPON_STAGE;
        BattleRepeatAttackStageSpec resolvedStageSpec = context.repeat_stage_spec;
        BattleAttackRollModifierBundle modifierBundle = BuildModifierBundle(context);
        EquipmentAttackDefenseAdjustment defenseAdjustment = BuildAttackDefenseAdjustment(context);
        AttackCheckInput attackCheck = CopyAttackCheckWithModifiers(
            _hitResolver.BuildSkillDefinitionAttackCheck(
                context.attacker_view,
                context.target_view,
                context.skill_definition,
                resolvedStageSpec.stage_base_attack_bonus + modifierBundle.TotalBonus,
                resolvedStageSpec.ResolveStageAttackPenalty() + modifierBundle.TotalPenalty,
                defenseAdjustment
            ),
            modifierBundle
        );
        return CopyAttackCheckWithCriticalOverride(context, attackCheck);
    }

    public AttackCheckInput BuildFateAwareRepeatAttackStageHitCheck(
        BattleAttackCheckPolicyContext context
    )
    {
        if (_hitResolver == null || context == null || !context.has_repeat_stage_spec)
        {
            return new AttackCheckInput(invalid: true);
        }
        context.repeat_stage_spec = context.repeat_stage_spec.WithFateAware(true);
        AttackCheckInput baseAttackCheck = BuildRepeatAttackStageHitCheck(context);
        return _hitResolver.BuildFateAwareAttackCheckPreview(
            context.battle_state,
            context.attacker_view,
            context.target_view,
            baseAttackCheck
        );
    }

    public AttackRollResult RollAttackCheck(BattleState battle_state, AttackCheckInput attack_check)
    {
        return _hitResolver != null
            ? _hitResolver.RollAttackCheck(battle_state, attack_check)
            : new AttackRollResult();
    }

    public List<BattleAttackRollModifierSpec> ResolveStackedSpecs(
        IReadOnlyList<BattleAttackRollModifierSpec> candidates
    )
    {
        var grouped = new Dictionary<string, List<BattleAttackRollModifierSpec>>();
        var order = new List<string>();

        for (int index = 0; index < (candidates?.Count ?? 0); index++)
        {
            BattleAttackRollModifierSpec spec = candidates[index];
            if (spec == null)
            {
                continue;
            }
            string stackKey = IsEmpty(spec.stack_key)
                ? $"__unique_{index}_{spec.source_domain}_{spec.source_id}_{spec.source_instance_id}"
                : spec.stack_key.ToString();
            if (!grouped.ContainsKey(stackKey))
            {
                grouped[stackKey] = new List<BattleAttackRollModifierSpec>();
                order.Add(stackKey);
            }
            grouped[stackKey].Add(spec);
        }

        var resolvedSpecs = new List<BattleAttackRollModifierSpec>();
        foreach (string stackKey in order)
        {
            BattleAttackRollModifierSpec resolved = ResolveStackGroup(grouped[stackKey]);
            if (resolved != null)
            {
                resolvedSpecs.Add(resolved);
            }
        }
        resolvedSpecs.Sort((a, b) => BuildSortKey(a).CompareTo(BuildSortKey(b)));

        return resolvedSpecs;
    }

    private BattleAttackCheckPolicyContext BuildContext(
        BattleState battleState,
        BattleUnitState activeUnit,
        BattleUnitState targetUnit,
        SkillDefinition skillDefinition,
        StringName rollKind,
        StringName checkRoute,
        StringName traceSource,
        IReadOnlyList<CombatEffectDefinition> effectiveEffectDefinitions = null
    )
    {
        // read view 只消费写入口已维护好的 footprint，再回填 State 引用供
        // 不纯消费方（装备能力运行时）使用；此处不得修复 live state。
        BattleAttackCheckPolicyContext context = BuildContext(
            battleState,
            (BattleUnitReadView)activeUnit,
            (BattleUnitReadView)targetUnit,
            skillDefinition,
            rollKind,
            checkRoute,
            traceSource,
            effectiveEffectDefinitions
        );
        context.attacker = activeUnit;
        context.target = targetUnit;
        return context;
    }

    private BattleAttackCheckPolicyContext BuildContext(
        BattleState battleState,
        BattleUnitReadView activeUnit,
        BattleUnitReadView targetUnit,
        SkillDefinition skillDefinition,
        StringName rollKind,
        StringName checkRoute,
        StringName traceSource,
        IReadOnlyList<CombatEffectDefinition> effectiveEffectDefinitions = null
    )
    {
        return new BattleAttackCheckPolicyContext
        {
            battle_state = battleState,
            attacker_view = activeUnit,
            target_view = targetUnit,
            skill_definition = skillDefinition,
            effective_effect_definitions = effectiveEffectDefinitions,
            roll_kind = rollKind,
            check_route = checkRoute,
            trace_source = traceSource,
            distance = ResolveDistance(activeUnit, targetUnit),
            delivery_kind = BattleAttackDeliveryRules.Resolve(
                skillDefinition,
                effectiveEffectDefinitions,
                activeUnit
            ),
            source_coord = activeUnit.IsValid ? activeUnit.Coord : new Vector2I(-1, -1),
            target_coord = targetUnit.IsValid ? targetUnit.Coord : new Vector2I(-1, -1),
        };
    }

    private List<BattleAttackRollModifierSpec> CollectModifierCandidates(
        BattleAttackCheckPolicyContext context
    )
    {
        var candidates = new List<BattleAttackRollModifierSpec>();
        foreach (BattleAttackRollModifierSpec spec in CollectTerrainModifierCandidates(context))
        {
            candidates.Add(spec);
        }
        foreach (BattleAttackRollModifierSpec spec in CollectStatusModifierCandidates(context))
        {
            candidates.Add(spec);
        }
        BattleAttackRollModifierSpec configuredStatusBonus =
            BuildConfiguredStatusStackBonus(context);
        if (configuredStatusBonus != null)
        {
            candidates.Add(configuredStatusBonus);
        }
        foreach (BattleAttackRollModifierSpec spec in CollectEquipmentAbilityModifierCandidates(context))
        {
            candidates.Add(spec);
        }
        BattleAttackRollModifierSpec nearbyAllyBonus =
            BuildNearbyAllyMeleeAttackBonus(context);
        if (nearbyAllyBonus != null)
        {
            candidates.Add(nearbyAllyBonus);
        }
        return candidates;
    }

    private static BattleAttackRollModifierSpec BuildNearbyAllyMeleeAttackBonus(
        BattleAttackCheckPolicyContext context
    )
    {
        BattleUnitReadView attacker = context?.attacker_view ?? default;
        int bonus = BattleInnateTraitRules.GetNearbyAllyMeleeAttackBonus(attacker);
        if (
            bonus <= 0
            || context?.delivery_kind != BattleAttackDeliveryKind.MeleeWeapon
            || !BattleNearbyAllyRules.HasEligibleMeleeSupport(
                new BattleStateReadView(context.battle_state),
                attacker
            )
        )
        {
            return null;
        }
        return new BattleAttackRollModifierSpec
        {
            source_domain = SOURCE_DOMAIN_IDENTITY_TRAIT,
            source_id = BattleInnateTraitRules.NearbyAllyMeleeAttackStatusId,
            source_instance_id = attacker.UnitId.ToString(),
            label = "邻近协同",
            modifier_delta = bonus,
            stack_key = BattleInnateTraitRules.NearbyAllyMeleeAttackStatusId,
            stack_mode = STACK_MODE_MAX,
            endpoint_mode = ENDPOINT_MODE_ATTACKER,
            target_team_filter = TARGET_TEAM_FILTER_ANY,
            footprint_mode = FOOTPRINT_MODE_ANY_CELL,
            coverage_mode = COVERAGE_MODE_ENDPOINT,
            attack_delivery_filter = DELIVERY_FILTER_ANY,
            applies_to = APPLIES_TO_ATTACK_ROLL,
        };
    }

    private static BattleAttackRollModifierSpec BuildConfiguredStatusStackBonus(
        BattleAttackCheckPolicyContext context
    )
    {
        CombatSkillDefinition profile = context?.skill_definition?.CombatProfile;
        BattleUnitReadView attacker = context?.attacker_view ?? default;
        StringName statusId = profile?.AttackRollBonusStatusId ?? default;
        int divisor = profile?.AttackRollBonusStatusStackDivisor ?? 0;
        if (!attacker.IsValid || IsEmpty(statusId) || divisor <= 0)
        {
            return null;
        }
        int stacks = Math.Max(attacker.GetStatusStacks(statusId), 0);
        int bonus = stacks / divisor;
        if (bonus <= 0)
        {
            return null;
        }
        return new BattleAttackRollModifierSpec
        {
            source_domain = SOURCE_DOMAIN_SKILL_STATUS_STACK,
            source_id = statusId,
            source_instance_id = context.skill_definition.SkillId.ToString(),
            label = $"{statusId}层数",
            modifier_delta = bonus,
            stack_key = context.skill_definition.SkillId,
            stack_mode = STACK_MODE_MAX,
            target_team_filter = TARGET_TEAM_FILTER_ANY,
            endpoint_mode = ENDPOINT_MODE_TARGET,
            footprint_mode = FOOTPRINT_MODE_ANY_CELL,
            applies_to = APPLIES_TO_ATTACK_ROLL,
        };
    }

    private static List<BattleAttackRollModifierSpec> CollectStatusModifierCandidates(
        BattleAttackCheckPolicyContext context
    )
    {
        if (context == null)
            return new List<BattleAttackRollModifierSpec>();
        return CollectStatusModifierCandidates(context.attacker_view, context.target_view);
    }

    private static List<BattleAttackRollModifierSpec> CollectStatusModifierCandidates(
        BattleUnitReadView attacker,
        BattleUnitReadView target
    )
    {
        var candidates = new List<BattleAttackRollModifierSpec>();
        if (!attacker.IsValid || !target.IsValid)
            return candidates;

        foreach (BattleStatusReadView status in attacker.StatusEffects())
        {
            if (status.AttackRollAdvantage)
            {
                candidates.Add(
                    new BattleAttackRollModifierSpec
                    {
                        source_domain = SOURCE_DOMAIN_STATUS,
                        source_id = status.StatusId,
                        source_instance_id = status.SourceUnitId.ToString(),
                        label = ResolveStatusModifierLabel(status),
                        modifier_delta = 0,
                        stack_key = status.StatusId,
                        stack_mode = STACK_MODE_MAX,
                        target_team_filter = TARGET_TEAM_FILTER_ANY,
                        endpoint_mode = ENDPOINT_MODE_TARGET,
                        footprint_mode = FOOTPRINT_MODE_ANY_CELL,
                        applies_to = APPLIES_TO_ATTACK_ADVANTAGE,
                    }
                );
            }

            int penalty = Math.Max(status.SourceBoundAttackRollPenalty, 0);
            if (penalty <= 0)
                continue;
            int minStacks = Math.Max(status.SourceBoundAttackRollPenaltyMinStacks, 1);
            if (Math.Max(status.Stacks, 0) < minStacks)
                continue;
            if (ProgressionDataUtils.to_string_name(status.SourceUnitId) != target.UnitId)
                continue;

            candidates.Add(
                new BattleAttackRollModifierSpec
                {
                    source_domain = SOURCE_DOMAIN_STATUS,
                    source_id = status.StatusId,
                    source_instance_id = status.SourceUnitId.ToString(),
                    label = ResolveStatusModifierLabel(status),
                    modifier_delta = -penalty,
                    stack_key = status.StatusId,
                    stack_mode = STACK_MODE_MAX,
                    target_team_filter = TARGET_TEAM_FILTER_ANY,
                    endpoint_mode = ENDPOINT_MODE_TARGET,
                    footprint_mode = FOOTPRINT_MODE_ANY_CELL,
                    applies_to = APPLIES_TO_ATTACK_ROLL,
                }
            );
        }
        foreach (BattleStatusReadView status in target.StatusEffects())
        {
            int bonusPerStack = Math.Max(status.SourceBoundIncomingAttackRollBonusPerStack, 0);
            if (bonusPerStack <= 0)
                continue;
            int minStacks = Math.Max(status.SourceBoundIncomingAttackRollBonusMinStacks, 1);
            int stacks = Math.Max(status.Stacks, 0);
            if (stacks < minStacks)
                continue;
            if (ProgressionDataUtils.to_string_name(status.SourceUnitId) != attacker.UnitId)
                continue;

            candidates.Add(
                new BattleAttackRollModifierSpec
                {
                    source_domain = SOURCE_DOMAIN_STATUS,
                    source_id = status.StatusId,
                    source_instance_id = status.SourceUnitId.ToString(),
                    label = ResolveStatusModifierLabel(status),
                    modifier_delta = bonusPerStack * stacks,
                    stack_key = status.StatusId,
                    stack_mode = STACK_MODE_MAX,
                    target_team_filter = TARGET_TEAM_FILTER_ANY,
                    endpoint_mode = ENDPOINT_MODE_TARGET,
                    footprint_mode = FOOTPRINT_MODE_ANY_CELL,
                    applies_to = APPLIES_TO_ATTACK_ROLL,
                }
            );
        }
        return candidates;
    }

    private static string ResolveStatusModifierLabel(BattleStatusReadView status)
    {
        string label = status.DisplayLabel;
        return string.IsNullOrWhiteSpace(label) ? status.StatusId.ToString() : label;
    }

    private IReadOnlyList<BattleAttackRollModifierSpec> CollectEquipmentAbilityModifierCandidates(
        BattleAttackCheckPolicyContext context
    )
    {
        return _equipmentAttackCheckQuery != null
            ? _equipmentAttackCheckQuery.CollectAttackRollModifierCandidates(context)
            : Array.Empty<BattleAttackRollModifierSpec>();
    }

    private EquipmentAttackDefenseAdjustment BuildAttackDefenseAdjustment(
        BattleAttackCheckPolicyContext context
    )
    {
        return _equipmentAttackCheckQuery != null
            ? _equipmentAttackCheckQuery.CollectAttackDefenseAdjustment(context)
            : new EquipmentAttackDefenseAdjustment();
    }

    private List<BattleAttackRollModifierSpec> CollectTerrainModifierCandidates(
        BattleAttackCheckPolicyContext context
    )
    {
        var candidates = new List<BattleAttackRollModifierSpec>();
        BattleState state = context?.battle_state;
        if (state == null)
        {
            return candidates;
        }

        foreach (Vector2I coord in CollectEndpointCoords(context))
        {
            if (!state.TryGetCellReadView(coord, out BattleCellReadView cellView))
            {
                continue;
            }
            foreach (BattleTerrainEffectState effectState in cellView.GetTimedTerrainEffectsReadOnly())
            {
                if (
                    effectState == null
                    || !effectState.IsActiveAt(state.timeline?.current_tu ?? 0)
                )
                {
                    continue;
                }
                BattleAttackRollModifierSpec spec = effectState.accuracy_modifier_spec?.Clone();
                if (spec == null)
                {
                    continue;
                }
                if (spec.CoverageModeKind == BattleAttackRollModifierCoverageMode.AttackRay)
                {
                    continue;
                }
                if (!EffectCoordMatchesEndpointMode(coord, spec, context))
                {
                    continue;
                }
                if (IsEmpty(spec.source_domain))
                {
                    spec.source_domain = SOURCE_DOMAIN_TERRAIN;
                }
                if (IsEmpty(spec.source_id))
                {
                    spec.source_id = effectState.effect_id;
                }
                if (string.IsNullOrEmpty(spec.source_instance_id))
                {
                    spec.source_instance_id = effectState.field_instance_id.ToString();
                }
                candidates.Add(spec);
            }
        }
        return candidates;
    }

    private bool ModifierApplies(
        BattleAttackRollModifierSpec spec,
        BattleAttackCheckPolicyContext context
    )
    {
        if (spec == null || context == null)
        {
            return false;
        }
        if (
            spec.AppliesToKind != BattleAttackRollModifierApplyTarget.AttackRoll
            && spec.AppliesToKind != BattleAttackRollModifierApplyTarget.AttackAdvantage
            && spec.AppliesToKind != BattleAttackRollModifierApplyTarget.AttackDisadvantage
        )
        {
            return false;
        }
        if (
            spec.AppliesToKind == BattleAttackRollModifierApplyTarget.AttackRoll
            && spec.modifier_delta == 0
        )
        {
            return false;
        }
        if (
            spec.DeliveryFilterKind == BattleAttackRollModifierDeliveryFilter.RangedAttack
            && !BattleAttackDeliveryRules.IsRangedAttack(context.delivery_kind)
        )
        {
            return false;
        }
        if (!IsEmpty(spec.roll_kind_filter) && spec.roll_kind_filter != context.roll_kind)
        {
            return false;
        }
        if (spec.distance_min_exclusive >= 0 && context.distance <= spec.distance_min_exclusive)
        {
            return false;
        }
        if (spec.distance_max_inclusive >= 0 && context.distance > spec.distance_max_inclusive)
        {
            return false;
        }
        if (!TeamFilterApplies(spec.target_team_filter, context))
        {
            return false;
        }
        return true;
    }

    private BattleAttackRollModifierSpec ResolveStackGroup(List<BattleAttackRollModifierSpec> group)
    {
        if (group == null || group.Count == 0)
        {
            return null;
        }
        BattleAttackRollModifierSpec first = group[0];
        if (first == null)
        {
            return null;
        }

        bool hasBonus = false;
        bool hasPenalty = false;
        foreach (BattleAttackRollModifierSpec spec in group)
        {
            if (spec == null)
            {
                continue;
            }
            hasBonus = hasBonus || spec.modifier_delta > 0;
            hasPenalty = hasPenalty || spec.modifier_delta < 0;
        }
        // 同 stack_key 正负同现不整组丢弃:修正默认累加,直接求和取净值,
        // 净值条目保留在 breakdown 中可见(净 0 也保留,标记冲突相抵)。
        // 同号组继续走各自配置的堆叠模式。
        if (hasBonus && hasPenalty)
        {
            return SumStackGroup(group);
        }

        if (first.StackModeKind == BattleAttackRollModifierStackMode.Exclusive)
        {
            return group.Count == 1 ? first : null;
        }
        if (first.StackModeKind == BattleAttackRollModifierStackMode.Max)
        {
            return PickMaxStackSpec(group);
        }
        if (first.StackModeKind == BattleAttackRollModifierStackMode.Min)
        {
            return PickMinStackSpec(group);
        }
        return SumStackGroup(group);
    }

    private BattleAttackRollModifierSpec PickMaxStackSpec(List<BattleAttackRollModifierSpec> group)
    {
        BattleAttackRollModifierSpec best = group[0];
        foreach (BattleAttackRollModifierSpec spec in group)
        {
            if (spec == null)
            {
                continue;
            }
            if (best.modifier_delta < 0 || spec.modifier_delta < 0)
            {
                if (spec.modifier_delta < best.modifier_delta)
                {
                    best = spec;
                }
            }
            else if (spec.modifier_delta > best.modifier_delta)
            {
                best = spec;
            }
        }
        return best;
    }

    private BattleAttackRollModifierSpec PickMinStackSpec(List<BattleAttackRollModifierSpec> group)
    {
        BattleAttackRollModifierSpec best = group[0];
        foreach (BattleAttackRollModifierSpec spec in group)
        {
            if (spec == null)
            {
                continue;
            }
            if (
                best.modifier_delta > 0
                && spec.modifier_delta > 0
                && spec.modifier_delta < best.modifier_delta
            )
            {
                best = spec;
            }
            else if (
                best.modifier_delta < 0
                && spec.modifier_delta < 0
                && spec.modifier_delta > best.modifier_delta
            )
            {
                best = spec;
            }
        }
        return best;
    }

    private BattleAttackRollModifierSpec SumStackGroup(List<BattleAttackRollModifierSpec> group)
    {
        BattleAttackRollModifierSpec source = group[0];
        if (source == null)
        {
            return null;
        }

        var summed = new BattleAttackRollModifierSpec
        {
            source_domain = source.source_domain,
            source_id = source.source_id,
            source_instance_id = source.source_instance_id,
            label = source.label,
            stack_key = source.stack_key,
            stack_mode = source.stack_mode,
            roll_kind_filter = source.roll_kind_filter,
            endpoint_mode = source.endpoint_mode,
            distance_min_exclusive = source.distance_min_exclusive,
            distance_max_inclusive = source.distance_max_inclusive,
            target_team_filter = source.target_team_filter,
            footprint_mode = source.footprint_mode,
            coverage_mode = source.coverage_mode,
            attack_delivery_filter = source.attack_delivery_filter,
            applies_to = source.applies_to,
        };
        foreach (BattleAttackRollModifierSpec spec in group)
        {
            if (spec != null)
            {
                summed.modifier_delta += spec.modifier_delta;
            }
        }
        return summed;
    }

    private void AppendModifierBundlePayload(
        AttackPreviewData target,
        BattleAttackRollModifierBundle modifierBundle
    )
    {
        if (target == null || modifierBundle == null || modifierBundle.IsEmpty())
        {
            return;
        }
        target.SetAttackRollModifierBreakdown(modifierBundle.Breakdown);
        if (modifierBundle.TerrainAttackDisadvantage?.IsValid == true)
        {
            target.SetTerrainAttackDisadvantage(modifierBundle.TerrainAttackDisadvantage);
            if (!target.SummaryText.Contains("沙尘：攻击劣势", StringComparison.Ordinal))
                target.SummaryText += "；沙尘：攻击劣势";
        }
    }

    private static AttackCheckInput CopyAttackCheckWithModifiers(
        AttackCheckInput source,
        BattleAttackRollModifierBundle bundle
    )
    {
        if (bundle == null || bundle.IsEmpty() || source.Invalid)
            return source;
        return new AttackCheckInput(
            attackerBaseAttackBonus: source.AttackerBaseAttackBonus,
            attackerAttackBonus: source.AttackerAttackBonus,
            attackerBab: source.AttackerBab,
            targetArmorClass: source.TargetArmorClass,
            attackSide: source.AttackSide,
            facingArmorClassPenalty: source.FacingArmorClassPenalty,
            skillAttackBonus: source.SkillAttackBonus,
            lockedSkillHitBonus: source.LockedSkillHitBonus,
            situationalAttackBonus: source.SituationalAttackBonus,
            situationalAttackPenalty: source.SituationalAttackPenalty,
            requiredRoll: source.RequiredRoll,
            displayRequiredRoll: source.DisplayRequiredRoll,
            hitRatePercent: source.HitRatePercent,
            successRatePercent: source.SuccessRatePercent,
            baseHitRatePercent: source.BaseHitRatePercent,
            naturalOneAutoMiss: source.NaturalOneAutoMiss,
            naturalTwentyAutoHit: source.NaturalTwentyAutoHit,
            critThreshold: source.CritThreshold,
            fumbleLowEnd: source.FumbleLowEnd,
            critLocked: source.CritLocked,
            critGateDie: source.CritGateDie,
            effectiveLuck: source.EffectiveLuck,
            forceHitNoCrit: source.ForceHitNoCrit,
            forceCriticalOnHit: source.ForceCriticalOnHit,
            forcedCriticalSourceEquipmentInstanceId: source.ForcedCriticalSourceEquipmentInstanceId,
            forcedCriticalSourceBindingId: source.ForcedCriticalSourceBindingId,
            forcedCriticalSourceActionId: source.ForcedCriticalSourceActionId,
            skillId: source.SkillId,
            followUpAttackPenalty: source.FollowUpAttackPenalty,
            exponentialPenalty: source.ExponentialPenalty,
            isDisadvantage: source.IsDisadvantage || bundle.HasDisadvantage,
            isAdvantage: source.IsAdvantage || bundle.HasAdvantage,
            invalid: source.Invalid,
            errorId: source.ErrorId,
            errorMessage: source.ErrorMessage,
            previewText: source.PreviewText,
            hasNonTerrainDisadvantage:
                source.HasNonTerrainDisadvantage || bundle.HasNonTerrainDisadvantage,
            terrainAttackDisadvantage:
                bundle.TerrainAttackDisadvantage ?? source.TerrainAttackDisadvantage
        );
    }

    private AttackCheckInput CopyAttackCheckWithCriticalOverride(
        BattleAttackCheckPolicyContext context,
        AttackCheckInput source
    )
    {
        if (source.Invalid || source.ForceHitNoCrit || context?.force_hit_no_crit == true)
            return source;
        BattleEquipmentAbilityCriticalHitOverrideResult criticalOverride =
            _equipmentAttackCheckQuery?.ResolveCriticalHitOverride(context);
        if (criticalOverride?.ForceCriticalOnHit != true)
            return source;
        return new AttackCheckInput(
            attackerBaseAttackBonus: source.AttackerBaseAttackBonus,
            attackerAttackBonus: source.AttackerAttackBonus,
            attackerBab: source.AttackerBab,
            targetArmorClass: source.TargetArmorClass,
            attackSide: source.AttackSide,
            facingArmorClassPenalty: source.FacingArmorClassPenalty,
            skillAttackBonus: source.SkillAttackBonus,
            lockedSkillHitBonus: source.LockedSkillHitBonus,
            situationalAttackBonus: source.SituationalAttackBonus,
            situationalAttackPenalty: source.SituationalAttackPenalty,
            requiredRoll: source.RequiredRoll,
            displayRequiredRoll: source.DisplayRequiredRoll,
            hitRatePercent: source.HitRatePercent,
            successRatePercent: source.SuccessRatePercent,
            baseHitRatePercent: source.BaseHitRatePercent,
            naturalOneAutoMiss: source.NaturalOneAutoMiss,
            naturalTwentyAutoHit: source.NaturalTwentyAutoHit,
            critThreshold: source.CritThreshold,
            fumbleLowEnd: source.FumbleLowEnd,
            critLocked: source.CritLocked,
            critGateDie: source.CritGateDie,
            effectiveLuck: source.EffectiveLuck,
            forceHitNoCrit: source.ForceHitNoCrit,
            forceCriticalOnHit: true,
            forcedCriticalSourceEquipmentInstanceId: criticalOverride.SourceEquipmentInstanceId,
            forcedCriticalSourceBindingId: criticalOverride.BindingId,
            forcedCriticalSourceActionId: criticalOverride.ActionId,
            skillId: source.SkillId,
            followUpAttackPenalty: source.FollowUpAttackPenalty,
            exponentialPenalty: source.ExponentialPenalty,
            isDisadvantage: source.IsDisadvantage,
            isAdvantage: source.IsAdvantage,
            invalid: source.Invalid,
            errorId: source.ErrorId,
            errorMessage: source.ErrorMessage,
            previewText: source.PreviewText,
            hasNonTerrainDisadvantage: source.HasNonTerrainDisadvantage,
            terrainAttackDisadvantage: source.TerrainAttackDisadvantage
        );
    }

    private BattleAttackCheckPolicyContext CopyContextForRepeatStage(
        BattleAttackCheckPolicyContext sourceContext,
        BattleRepeatAttackStageSpec stageSpec,
        StringName checkRoute
    )
    {
        var context = new BattleAttackCheckPolicyContext();
        if (sourceContext == null)
        {
            context.repeat_stage_spec = stageSpec;
            context.has_repeat_stage_spec = true;
            return context;
        }
        context.battle_state = sourceContext.battle_state;
        context.attacker = sourceContext.attacker;
        context.target = sourceContext.target;
        context.attacker_view = sourceContext.attacker_view;
        context.target_view = sourceContext.target_view;
        context.skill_definition = sourceContext.skill_definition;
        context.effective_effect_definitions = sourceContext.effective_effect_definitions;
        context.roll_kind = ROLL_KIND_REPEAT_WEAPON_STAGE;
        context.check_route = !IsEmpty(checkRoute) ? checkRoute : sourceContext.check_route;
        context.trace_source = sourceContext.trace_source;
        context.distance = sourceContext.distance;
        context.force_hit_no_crit = sourceContext.force_hit_no_crit;
        context.delivery_kind = sourceContext.delivery_kind;
        context.attack_action = sourceContext.attack_action;
        context.source_coord = sourceContext.source_coord;
        context.target_coord = sourceContext.target_coord;
        context.repeat_stage_spec = stageSpec;
        context.has_repeat_stage_spec = true;
        return context;
    }

    private List<Vector2I> CollectEndpointCoords(BattleAttackCheckPolicyContext context)
    {
        var coords = new List<Vector2I>();
        if (context == null)
        {
            return coords;
        }
        if (context.attacker_view.IsValid)
        {
            AppendUnitCoords(coords, context.attacker_view, context.source_coord);
        }
        if (context.target_view.IsValid)
        {
            AppendUnitCoords(coords, context.target_view, context.target_coord);
        }
        return coords;
    }

    private void AppendUnitCoords(
        List<Vector2I> coords,
        BattleUnitReadView unitState,
        Vector2I fallbackCoord
    )
    {
        if (!unitState.IsValid)
        {
            return;
        }
        IReadOnlyList<Vector2I> occupiedCoords = unitState.GetOccupiedCoords();
        if (occupiedCoords.Count == 0)
        {
            AppendCoordUnique(coords, fallbackCoord);
            return;
        }
        foreach (Vector2I coord in occupiedCoords)
        {
            AppendCoordUnique(coords, coord);
        }
    }

    private bool EffectCoordMatchesEndpointMode(
        Vector2I coord,
        BattleAttackRollModifierSpec spec,
        BattleAttackCheckPolicyContext context
    )
    {
        bool attackerContains = UnitContainsCoord(
            context?.attacker_view ?? default,
            coord
        );
        bool targetContains = UnitContainsCoord(
            context?.target_view ?? default,
            coord
        );
        if (spec.EndpointModeKind == BattleAttackRollModifierEndpointMode.Attacker)
        {
            return attackerContains;
        }
        if (spec.EndpointModeKind == BattleAttackRollModifierEndpointMode.Target)
        {
            return targetContains;
        }
        if (spec.EndpointModeKind == BattleAttackRollModifierEndpointMode.Both)
        {
            return attackerContains && targetContains;
        }
        return attackerContains || targetContains;
    }

    private bool UnitContainsCoord(BattleUnitReadView unitState, Vector2I coord)
    {
        if (!unitState.IsValid)
        {
            return false;
        }
        IReadOnlyList<Vector2I> occupiedCoords = unitState.GetOccupiedCoords();
        if (occupiedCoords.Count == 0)
        {
            return unitState.Coord == coord;
        }
        foreach (Vector2I occupiedCoord in occupiedCoords)
        {
            if (occupiedCoord == coord)
            {
                return true;
            }
        }
        return false;
    }

    private void AppendCoordUnique(List<Vector2I> coords, Vector2I coord)
    {
        if (coord.X < 0 || coord.Y < 0)
        {
            return;
        }
        if (coords.Contains(coord))
        {
            return;
        }
        coords.Add(coord);
    }

    private bool TeamFilterApplies(
        StringName filter,
        BattleAttackCheckPolicyContext context
    )
    {
        if (context == null)
        {
            return false;
        }
        return BattleTargetTeamRules.IsUnitValidForFilter(
            context.attacker_view,
            context.target_view,
            filter,
            default
        );
    }

    private int ResolveDistance(BattleUnitReadView activeUnit, BattleUnitReadView targetUnit)
    {
        if (!activeUnit.IsValid || !targetUnit.IsValid)
        {
            return -1;
        }
        int bestDistance = 999999;
        foreach (Vector2I activeCoord in activeUnit.GetOccupiedCoords())
        {
            foreach (Vector2I targetCoord in targetUnit.GetOccupiedCoords())
            {
                bestDistance = Math.Min(
                    bestDistance,
                    BattleGridDistanceService.GetDistance(activeCoord, targetCoord)
                );
            }
        }
        return bestDistance;
    }

    private static string BuildSortKey(BattleAttackRollModifierSpec spec)
    {
        return $"{spec.source_domain}|{spec.stack_key}|{spec.source_id}|{spec.source_instance_id}|{spec.label}";
    }

    private static int AverageStageRate(
        IReadOnlyList<AttackPreviewStage> stages,
        Func<AttackPreviewStage, int> selector
    )
    {
        if (stages == null || stages.Count == 0 || selector == null)
        {
            return 0;
        }
        int total = 0;
        foreach (AttackPreviewStage stage in stages)
        {
            total += selector(stage);
        }
        return Mathf.RoundToInt((float)total / stages.Count);
    }

    private static int ResolveExpectedStageDamageBasisPoints(
        int reachProbabilityBasisPoints,
        int successRatePercent,
        int damageMultiplierPercent
    ) =>
        (int)Math.Clamp(
            (long)Mathf.Clamp(reachProbabilityBasisPoints, 0, 10000)
                * Mathf.Clamp(successRatePercent, 0, 100)
                * Math.Max(damageMultiplierPercent, 1)
                / 10000L,
            0L,
            int.MaxValue
        );

    private static int SaturatingMultiply(int left, int right) =>
        (int)Math.Clamp((long)left * right, 0L, int.MaxValue);

    private static int SaturatingAdd(int left, int right) =>
        (int)Math.Clamp((long)left + right, 0L, int.MaxValue);

    private static string AppendRepeatAttackStageSummary(
        string summary,
        IReadOnlyList<AttackPreviewStage> stages
    )
    {
        if (stages == null || stages.Count <= 1)
        {
            return summary ?? "";
        }
        var parts = new List<string>();
        for (int index = 1; index < stages.Count; index++)
        {
            AttackPreviewStage stage = stages[index];
            string reachPercent = (stage.ReachProbabilityBasisPoints / 100.0).ToString("0.#");
            parts.Add(
                $"第{index + 1}段到达率 {reachPercent}%，伤害 {stage.DamageMultiplierPercent}%"
            );
        }
        return $"{summary}；{string.Join("；", parts)}";
    }

    private static bool IsEmpty(StringName value)
    {
        return value == null || value.IsEmpty;
    }
}
