using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;
public sealed partial class BattleAiScoreService : IDisposable
{
    private static readonly StringName PathStepAoeEffectType = "path_step_aoe";
    private static readonly StringName ChainDamageEffectType = "chain_damage";
    private static readonly StringName MeteorSwarmProfileId = "meteor_swarm";
    private static readonly StringName FortuneMarkTargetStatId = "fortune_mark_target";
    private static readonly StringName BossTargetStatId = "boss_target";

    private const int ThreatMultiplierBasisPointsDenominator = 10000;
    private const int MinRangedThreatRange = 3;
    private const int FriendlyLethalMinProbabilityThreshold = 15;

    private BattleAiScoreProfileDefinition _scoreProfile;
    private BattleAiScoreProfileDefinition _defaultProfile;
    private readonly Dictionary<StringName, BattleAiScoreProfileDefinition> _factionProfiles = new();
    private readonly Dictionary<StringName, BattleAiScoreProfileDefinition> _brainProfiles = new();
    private BattleDamageResolver _damageResolver;
    private readonly Dictionary<StringName, ThreatProfile> _threatProfileCache = new();
    private readonly Dictionary<StringName, int> _targetRoleThreatMultiplierCache = new();
    private readonly Dictionary<ThreatProjectionCacheKey, ThreatProjection> _threatProjectionCache =
        new();
    private readonly Dictionary<StringName, List<BattleUnitState>> _hostileUnitsByActorFactionCache =
        new();
    private readonly Dictionary<TargetEffectMetricsCacheKey, TargetEffectMetrics> _targetEffectMetricsCache =
        new();
    private readonly Dictionary<AnchorDistanceCacheKey, int> _anchorDistanceCache = new();
    private bool _decisionScopeActive;
    private bool _disposed;

    internal BattleAiScoreService()
    {
        _defaultProfile = BattleAiScoreProfileDefinition.Default;
        _scoreProfile = _defaultProfile;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        EndDecisionScope();
        _scoreProfile = null;
        _defaultProfile = null;
        _factionProfiles.Clear();
        _brainProfiles.Clear();
        _damageResolver = null;
    }

    internal bool DecisionScopeActive => _decisionScopeActive;

    private readonly record struct ThreatProjectionCacheKey(
        StringName ActorUnitId,
        Vector2I ActorAnchorCoord,
        long SuppressedThreatSignature
    );

    private readonly record struct TargetEffectMetricsCacheKey(
        StringName SkillId,
        StringName SourceUnitId,
        StringName TargetUnitId,
        int HitCount,
        int EffectSignature,
        int SourceSignature,
        int TargetSignature
    );

    private readonly record struct AnchorDistanceCacheKey(
        StringName ActorUnitId,
        Vector2I AnchorCoord,
        Vector2I ActorFootprintSize,
        StringName TargetUnitId
    );

    private sealed class ScoreBuildMetadata
    {
        public StringName ActionKind = "skill";
        public string ActionLabel = "";
        public StringName ActionIntent = "";
        public StringName ScoreBucketId = "";
        public BattleAiScoreRuntimeMetadata RuntimeActionMetadata = new();
        public int MoveCost;
        public int TargetCountWeight;
        public bool HasActionBaseScore;
        public int ActionBaseScore;
        public ScoreRandomChainMetadata RandomChain = new();
        public ScorePositionMetadata Position = new();
        public ScorePathStepAoeMetadata PathStepAoe = new();

        public static ScoreBuildMetadata FromMetadata(
            IReadOnlyDictionary<string, object> source,
            StringName defaultActionKind,
            string defaultActionLabel,
            StringName defaultActionIntent,
            StringName defaultScoreBucketId,
            int defaultMoveCost
        )
        {
            bool hasActionBaseScore = HasMetadataKey(source, "action_base_score");
            return new ScoreBuildMetadata
            {
                ActionKind = MetadataStringName(source, "action_kind", defaultActionKind),
                ActionLabel = MetadataString(source, "action_label", defaultActionLabel ?? ""),
                ActionIntent = MetadataStringName(source, "action_intent", defaultActionIntent),
                ScoreBucketId = MetadataStringName(source, "score_bucket_id", defaultScoreBucketId),
                RuntimeActionMetadata = BattleAiScoreRuntimeMetadata.FromMetadata(source),
                MoveCost = MetadataInt(source, "move_cost", defaultMoveCost),
                TargetCountWeight = MetadataInt(source, "target_count_weight", 0),
                HasActionBaseScore = hasActionBaseScore,
                ActionBaseScore = hasActionBaseScore ? MetadataInt(source, "action_base_score", 0) : 0,
                RandomChain = ScoreRandomChainMetadata.FromMetadata(source),
                Position = ScorePositionMetadata.FromMetadata(source),
                PathStepAoe = ScorePathStepAoeMetadata.FromMetadata(source),
            };
        }
    }

    private sealed class ScoreRandomChainMetadata
    {
        public List<StringName> CandidatePoolUnitIds = new();
        public int? MaxHitsPerTarget;
        public int? MaxAttemptCount;
        public StringName SelectionPolicy = "random_from_living_pool";
        public StringName PoolRefreshPolicy = "before_each_attempt";
        public StringName ScoreEstimatePolicy = "expected_value";

        public static ScoreRandomChainMetadata FromMetadata(IReadOnlyDictionary<string, object> source)
        {
            var result = new ScoreRandomChainMetadata
            {
                CandidatePoolUnitIds = ReadMetadataStringNameList(source, "candidate_pool_unit_ids"),
                SelectionPolicy = MetadataStringName(
                    source,
                    "random_chain_selection_policy",
                    "random_from_living_pool"
                ),
                PoolRefreshPolicy = MetadataStringName(
                    source,
                    "random_chain_pool_refresh_policy",
                    "before_each_attempt"
                ),
                ScoreEstimatePolicy = MetadataStringName(
                    source,
                    "random_chain_score_estimate_policy",
                    "expected_value"
                ),
            };
            if (HasMetadataKey(source, "random_chain_max_hits_per_target"))
            {
                result.MaxHitsPerTarget = MetadataInt(source, "random_chain_max_hits_per_target", 1);
            }
            if (HasMetadataKey(source, "random_chain_max_attempt_count"))
            {
                result.MaxAttemptCount = MetadataInt(source, "random_chain_max_attempt_count", 1);
            }
            return result;
        }
    }

    private sealed class ScorePositionMetadata
    {
        public int DesiredMinDistance = -1;
        public int DesiredMaxDistance = -1;
        public int CurrentDistance = -1;
        public int SafeDistance = -1;
        public StringName ObjectiveKind = "";
        public StringName TargetUnitId = "";
        public Vector2I AnchorCoord = new(-1, -1);

        public static ScorePositionMetadata FromMetadata(IReadOnlyDictionary<string, object> source)
        {
            int desiredMinDistance = MetadataInt(source, "desired_min_distance", -1);
            StringName targetUnitId = MetadataStringName(source, "position_target_unit_id", "");
            if (IsEmpty(targetUnitId))
            {
                targetUnitId = MetadataStringName(source, "focus_target_unit_id", "");
            }
            return new ScorePositionMetadata
            {
                DesiredMinDistance = desiredMinDistance,
                DesiredMaxDistance = MetadataInt(
                    source,
                    "desired_max_distance",
                    desiredMinDistance
                ),
                CurrentDistance = MetadataInt(source, "position_current_distance", -1),
                SafeDistance = MetadataInt(source, "position_safe_distance", -1),
                ObjectiveKind = MetadataStringName(source, "position_objective_kind", ""),
                TargetUnitId = targetUnitId,
                AnchorCoord = MetadataVector2I(
                    source,
                    "position_anchor_coord",
                    new Vector2I(-1, -1)
                ),
            };
        }
    }

    private sealed class ScorePathStepAoeMetadata
    {
        public List<PathStepHitCountEntry> HitCounts = new();
        public CombatEffectDefinition Effect;

        public static ScorePathStepAoeMetadata FromMetadata(IReadOnlyDictionary<string, object> source)
        {
            return new ScorePathStepAoeMetadata
            {
                HitCounts = ReadPathStepHitCountEntries(source),
                Effect = MetadataCombatEffectDefinition(source, "path_step_aoe_effect"),
            };
        }
    }

    internal void Setup(BattleDamageResolver damageResolver = null)
    {
        _damageResolver = damageResolver;
        ClearDecisionCaches();
    }

    internal void SetProfile(BattleAiScoreProfileDefinition profile)
    {
        _defaultProfile = profile ?? BattleAiScoreProfileDefinition.Default;
        _scoreProfile = _defaultProfile;
        ClearDecisionCaches();
    }

    // Optional per-faction score profiles. When set, the acting unit's faction profile
    // is activated for its whole decision pass (see BeginDecisionScope), falling back to
    // the default profile. This is what lets one faction be tuned against a fixed
    // baseline opponent — a mirror with a single global profile gives no win-rate signal.
    internal void SetFactionProfiles(
        IReadOnlyDictionary<StringName, BattleAiScoreProfileDefinition> profiles
    )
    {
        _factionProfiles.Clear();
        if (profiles != null)
        {
            foreach (KeyValuePair<StringName, BattleAiScoreProfileDefinition> entry in profiles)
            {
                if (entry.Key == "" || entry.Value == null)
                {
                    continue;
                }
                _factionProfiles[entry.Key] = entry.Value;
            }
        }
        ClearDecisionCaches();
    }

    internal void SetBrainProfiles(
        IReadOnlyDictionary<StringName, BattleAiScoreProfileDefinition> profiles
    )
    {
        _brainProfiles.Clear();
        if (profiles != null)
        {
            foreach (KeyValuePair<StringName, BattleAiScoreProfileDefinition> entry in profiles)
            {
                if (entry.Key == "" || entry.Value == null)
                {
                    continue;
                }
                _brainProfiles[entry.Key] = entry.Value;
            }
        }
        ClearDecisionCaches();
    }

    internal void BeginDecisionScope(
        BattleState _state,
        BattleUnitState _actorUnitState
    )
    {
        BattleAiScoreProfileDefinition resolvedProfile = null;
        if (
            _actorUnitState != null
            && _factionProfiles.TryGetValue(
                _actorUnitState.faction_id,
                out BattleAiScoreProfileDefinition factionProfile
            )
            && factionProfile != null
        )
        {
            resolvedProfile = factionProfile;
        }
        else if (
            _actorUnitState != null
            && _brainProfiles.TryGetValue(
                _actorUnitState.ai_brain_id,
                out BattleAiScoreProfileDefinition brainProfile
            )
            && brainProfile != null
        )
        {
            resolvedProfile = brainProfile;
        }
        _scoreProfile = resolvedProfile ?? _defaultProfile;
        _decisionScopeActive = true;
        ClearDecisionCaches();
    }

    internal void EndDecisionScope()
    {
        _scoreProfile = _defaultProfile;
        _decisionScopeActive = false;
        ClearDecisionCaches();
    }

    internal BattleAiScoreProfileDefinition GetProfile()
    {
        return _scoreProfile;
    }

    internal int GetBucketPriority(StringName bucketId)
    {
        return _scoreProfile != null ? _scoreProfile.GetBucketPriority(bucketId) : 0;
    }

    internal BattleAiScoreInput BuildSkillScoreInput(
        IBattleAiScoreContext context,
        SkillDefinition skillDefinition,
        BattleCommand command,
        BattlePreview preview,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions = null,
        IReadOnlyDictionary<string, object> metadata = null,
        BattleAiSkillCandidateScoreFacts? candidateScoreFacts = null
    )
    {
        using BattleAiTraceSpan overallTrace = new("build_skill_score_input");
        context = new BattleAiSelectedSkillScoreContext(context, command?.skill_entry_id ?? "");
        ScoreBuildMetadata scoreMetadata;
        using (new BattleAiTraceSpan("score_input:metadata"))
            scoreMetadata = ScoreBuildMetadata.FromMetadata(
                metadata,
                "skill",
                skillDefinition != null ? skillDefinition.DisplayName : "",
                BattleAiActionIntent.InferForSkill(skillDefinition, effectDefinitions),
                "",
                0
            );

        var scoreInput = new BattleAiScoreInput
        {
            command = command,
            skill_id = skillDefinition?.SkillId ?? new StringName(""),
            preview = preview,
            action_kind = scoreMetadata.ActionKind,
            action_label = scoreMetadata.ActionLabel,
            action_intent = scoreMetadata.ActionIntent,
            score_bucket_id = scoreMetadata.ScoreBucketId,
        };
        scoreInput.score_bucket_priority = GetBucketPriority(scoreInput.score_bucket_id);
        scoreInput.runtime_action_metadata = CloneRuntimeActionMetadata(
            scoreMetadata.RuntimeActionMetadata
        );
        scoreInput.primary_coord = ResolvePrimaryCoord(command, preview);
        scoreInput.target_unit_ids = CopyTargetUnitIds(preview);
        scoreInput.target_coords = CopyTargetCoords(preview);
        scoreInput.has_ground_terrain_effect_coords = preview?.HasGroundTerrainEffectCoords == true;
        scoreInput.ground_terrain_effect_coords = preview == null ? new() : new(preview.GroundTerrainEffectCoords);
        scoreInput.target_count = scoreInput.target_unit_ids.Count;

        List<CombatEffectDefinition> effectiveEffectDefinitions;
        using (new BattleAiTraceSpan("score_input:filter_effects"))
            effectiveEffectDefinitions = FilterEffectDefinitionsForContext(
                effectDefinitions,
                context,
                skillDefinition
            );
        effectiveEffectDefinitions = FilterRangedWeaponReactionReadinessEffects(
            effectiveEffectDefinitions,
            skillDefinition
        );
        BattleUnitState scoringActor = ContextUnitState(context);
        if (scoringActor != null && context?.equipment_spell_cast != null)
        {
            scoringActor = scoringActor.DuplicateForPreview();
            scoringActor.EquipmentSpellCast = context.equipment_spell_cast.Clone();
        }
        PopulateHitMetrics(
            scoreInput,
            context,
            skillDefinition,
            effectiveEffectDefinitions,
            scoringActor
        );
        PopulateEquipmentAuraActivationMetrics(scoreInput, context);
        PopulateEquipmentTemporaryHitPointMetrics(scoreInput, context);
        PopulateEquipmentCommandSupportMetrics(scoreInput);
        PopulateEquipmentPreparedMovementMetrics(scoreInput);
        if (scoreInput.preview?.HuntDesignation?.CreatesUsefulFocus == true)
        {
            scoreInput.estimated_status_count += 1;
            scoreInput.hit_payoff_score += Math.Max(_scoreProfile?.StatusWeight ?? 0, 0);
            if (scoringActor != null && scoreInput.CountedEffectiveTargetIdsTyped.Add(scoringActor.unit_id))
                scoreInput.effective_target_count += 1;
            if (scoringActor != null && scoreInput.CountedAllyTargetIdsTyped.Add(scoringActor.unit_id))
                scoreInput.ally_target_count += 1;
        }
        PopulateGrantedResourceRecoveryMetrics(scoreInput, context);
        PopulateCoordinatedWeaponAttackMetrics(scoreInput);
        PopulateEquipmentRangedDamageMetrics(scoreInput, context);
        PopulateHuntCaptureDamageMetrics(scoreInput, context);
        PopulateRitualAttackMetrics(scoreInput, context);
        PopulateHealingSuppressionMetrics(scoreInput, context);
        PopulateVulnerabilityMetrics(scoreInput, context, skillDefinition, effectiveEffectDefinitions);
        PopulateFacingLockMetrics(scoreInput, context, skillDefinition, effectiveEffectDefinitions);
        PopulateForcedMovePositionMetrics(scoreInput, context);
        PopulateSpellReactionThreatMetrics(scoreInput, context, skillDefinition);
        PopulateRangedWeaponReactionThreatMetrics(
            scoreInput,
            context,
            skillDefinition
        );
        PopulateIncomingAttackDefenseMetrics(scoreInput, context, effectiveEffectDefinitions);
        PopulateEquipmentDefenseActivationMetrics(
            scoreInput,
            context,
            skillDefinition,
            command
        );
        PopulateTauntAllyDamageRelief(
            scoreInput,
            context,
            effectiveEffectDefinitions
        );
        PopulateLayeredBarrierProjection(
            scoreInput,
            context,
            effectiveEffectDefinitions
        );
        using (new BattleAiTraceSpan("score_input:ground_control"))
            PopulateGroundControlMetrics(scoreInput, context, effectiveEffectDefinitions);
        PopulateRandomChainMetrics(
            scoreInput,
            context,
            skillDefinition,
            effectiveEffectDefinitions,
            scoreMetadata.RandomChain,
            scoringActor
        );
        PopulateAmbushDamageMetrics(scoreInput, context, skillDefinition, effectiveEffectDefinitions, scoringActor);
        PopulateStealthBenefitMetrics(scoreInput, context, skillDefinition, scoringActor);
        PopulateResourceSiphonMetrics(scoreInput, context, skillDefinition, effectiveEffectDefinitions, scoringActor);
        PopulateCommandEquipmentStatusMetrics(scoreInput, context, skillDefinition, effectiveEffectDefinitions, scoringActor);
        PopulateSpecialProfileMetrics(scoreInput, context);
        PopulatePathStepAoeMetrics(
            scoreInput,
            context,
            skillDefinition,
            effectiveEffectDefinitions,
            scoreMetadata.PathStepAoe,
            scoringActor
        );
        using (new BattleAiTraceSpan("score_input:resource_cost"))
        {
            PopulateResourceCostMetrics(
                scoreInput,
                skillDefinition,
                context,
                candidateScoreFacts
            );
            ApplyEquipmentSpellResourceCostMetrics(scoreInput, context);
            PopulateBattleResourceMetrics(scoreInput, context);
            PopulateHuntCaptureCostMetrics(scoreInput, context);
        }
        PopulateSelfAppliedMovementPenaltyCost(
            scoreInput,
            context,
            skillDefinition,
            effectiveEffectDefinitions
        );
        PopulateDelayedResolutionMetrics(scoreInput, candidateScoreFacts);
        using (new BattleAiTraceSpan("score_input:position"))
            PopulatePositionMetrics(scoreInput, context, scoreMetadata.Position);
        using (new BattleAiTraceSpan("score_input:post_threat_projection"))
            PopulatePostActionThreatProjection(
                scoreInput,
                context,
                scoreMetadata.Position,
                effectiveEffectDefinitions
            );
        // Must run after PopulateHitMetrics: that rewrites target_unit_ids/target_count to the
        // planned targets, so anything the command still occupies beyond them is a dead slot.
        // Ground/AoE commands carry coords rather than unit ids, hence the clamp at zero.
        scoreInput.wasted_target_slot_count = Math.Max(
            (command?.TargetUnitIdsTyped.Count ?? 0) - scoreInput.target_count,
            0
        );
        scoreInput.total_score =
            ResolveActionBaseScore(scoreInput.action_kind, scoreMetadata)
            + scoreInput.hit_payoff_score
            + scoreInput.effective_target_count * _scoreProfile.TargetCountWeight
            - scoreInput.resource_cost_score
            - scoreInput.delayed_resolution_score
            + BuildProfileScoreAdjustment(scoreInput, context, effectiveEffectDefinitions);
        return scoreInput;
    }

    internal BattleAiScoreInput BuildSkillScoreInput(
        BattleAiContext context,
        SkillDefinition skillDefinition,
        BattleCommand command,
        BattlePreview preview,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions = null,
        IReadOnlyDictionary<string, object> metadata = null,
        BattleAiSkillCandidateScoreFacts? candidateScoreFacts = null
    )
    {
        return BuildSkillScoreInput(
            (IBattleAiScoreContext)context,
            skillDefinition,
            command,
            preview,
            effectDefinitions,
            metadata,
            candidateScoreFacts
        );
    }

    internal BattleAiScoreInput BuildActionScoreInput(
        IBattleAiScoreContext context,
        StringName actionKind,
        string actionLabel,
        StringName scoreBucketId,
        BattleCommand command,
        BattlePreview preview,
        IReadOnlyDictionary<string, object> metadata = null
    )
    {
        using BattleAiTraceSpan overallTrace = new("build_action_score_input");
        ScoreBuildMetadata scoreMetadata;
        using (new BattleAiTraceSpan("score_input:metadata"))
            scoreMetadata = ScoreBuildMetadata.FromMetadata(
                metadata,
                actionKind,
                actionLabel,
                BattleAiActionIntent.DefaultForActionKind(actionKind),
                scoreBucketId,
                preview != null ? preview.move_cost : 0
            );

        var scoreInput = new BattleAiScoreInput
        {
            command = command,
            preview = preview,
            action_kind = scoreMetadata.ActionKind,
            action_label = scoreMetadata.ActionLabel,
            action_intent = scoreMetadata.ActionIntent,
            score_bucket_id = scoreMetadata.ScoreBucketId,
        };
        scoreInput.score_bucket_priority = GetBucketPriority(scoreInput.score_bucket_id);
        scoreInput.runtime_action_metadata = CloneRuntimeActionMetadata(
            scoreMetadata.RuntimeActionMetadata
        );
        scoreInput.primary_coord = ResolvePrimaryCoord(command, preview);
        scoreInput.target_unit_ids = CopyTargetUnitIds(preview);
        scoreInput.target_coords = CopyTargetCoords(preview);
        scoreInput.has_ground_terrain_effect_coords = preview?.HasGroundTerrainEffectCoords == true;
        scoreInput.ground_terrain_effect_coords = preview == null ? new() : new(preview.GroundTerrainEffectCoords);
        scoreInput.target_count = ResolveActionTargetCount(scoreInput);
        scoreInput.move_cost = scoreMetadata.MoveCost;
        using (new BattleAiTraceSpan("score_input:position"))
            PopulatePositionMetrics(scoreInput, context, scoreMetadata.Position);
        using (new BattleAiTraceSpan("score_input:post_threat_projection"))
            PopulatePostActionThreatProjection(scoreInput, context, scoreMetadata.Position);
        scoreInput.resource_cost_score =
            Math.Max(scoreInput.move_cost, 0) * _scoreProfile.MovementCostWeight;
        scoreInput.total_score =
            ResolveActionBaseScore(scoreInput.action_kind, scoreMetadata)
            + scoreInput.target_count * scoreMetadata.TargetCountWeight
            - scoreInput.resource_cost_score
            + BuildProfileScoreAdjustment(
                scoreInput,
                context,
                (IReadOnlyList<CombatEffectDefinition>)null
            );
        return scoreInput;
    }

    internal BattleAiScoreInput BuildActionScoreInput(
        BattleAiContext context,
        StringName actionKind,
        string actionLabel,
        StringName scoreBucketId,
        BattleCommand command,
        BattlePreview preview,
        IReadOnlyDictionary<string, object> metadata = null
    )
    {
        return BuildActionScoreInput(
            (IBattleAiScoreContext)context,
            actionKind,
            actionLabel,
            scoreBucketId,
            command,
            preview,
            metadata
        );
    }

    private static Vector2I ResolvePrimaryCoord(BattleCommand command, BattlePreview preview)
    {
        if (command != null && command.target_coord != new Vector2I(-1, -1))
        {
            return command.target_coord;
        }
        if (preview != null && preview.TargetCoordsTyped.Count > 0)
        {
            return preview.TargetCoordsTyped[0];
        }
        return new Vector2I(-1, -1);
    }

    private static BattleAiScoreRuntimeMetadata CloneRuntimeActionMetadata(
        BattleAiScoreRuntimeMetadata metadata
    )
    {
        return metadata?.Clone() ?? new BattleAiScoreRuntimeMetadata();
    }

    private void ClearDecisionCaches()
    {
        _threatProfileCache.Clear();
        _targetRoleThreatMultiplierCache.Clear();
        _threatProjectionCache.Clear();
        _hostileUnitsByActorFactionCache.Clear();
        _targetEffectMetricsCache.Clear();
        _anchorDistanceCache.Clear();
    }

    private static List<StringName> CopyTargetUnitIds(BattlePreview preview)
    {
        var targetUnitIds = new List<StringName>();
        if (preview == null)
        {
            return targetUnitIds;
        }
        foreach (StringName unitId in preview.TargetUnitIdsTyped)
        {
            targetUnitIds.Add(ProgressionDataUtils.to_string_name(unitId));
        }
        return targetUnitIds;
    }

    private static List<Vector2I> CopyTargetCoords(BattlePreview preview)
    {
        var targetCoords = new List<Vector2I>();
        if (preview == null)
        {
            return targetCoords;
        }
        foreach (Vector2I coord in preview.TargetCoordsTyped)
        {
            targetCoords.Add(coord);
        }
        return targetCoords;
    }

    private int BuildProfileScoreAdjustment(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions
    )
    {
        if (scoreInput == null || _scoreProfile == null)
        {
            return scoreInput?.position_objective_score ?? 0;
        }

        int total = ScaleByPercent(
            scoreInput.position_objective_score,
            _scoreProfile.PositionObjectiveWeight
        );
        total += scoreInput.enemy_target_count * _scoreProfile.EnemyTargetCountWeight;
        total += scoreInput.estimated_chain_enemy_target_count
            * _scoreProfile.ChainEnemyTargetWeight;
        total += scoreInput.estimated_post_save_damage
            * _scoreProfile.SaveReliableDamageWeight;
        total += scoreInput.estimated_control_count * _scoreProfile.ControlWeight;
        total += (int)Math.Clamp(
            (long)scoreInput.estimated_control_probability_basis_points
                * _scoreProfile.ControlWeight
                / 10000L,
            int.MinValue,
            int.MaxValue
        );
        total += scoreInput.ground_control_score * _scoreProfile.GroundControlWeight;
        total += scoreInput.position_swap_utility_score;
        total += RoundToInt(
            (double)(scoreInput.estimated_hit_rate_percent - 100)
                * _scoreProfile.HitRateReliabilityWeight
                / 100.0
        );
        total += BuildThreatProjectionScoreAdjustment(scoreInput);
        total += BuildLowHpUrgencyScoreAdjustment(scoreInput, context);
        total += BuildSafeDistanceScoreAdjustment(scoreInput);
        total += BuildEnemyHealthScoreAdjustment(scoreInput, context);
        total -= BuildOverkillPenalty(scoreInput, context);
        total -= BuildStatusRedundancyPenalty(scoreInput, context, effectDefinitions);
        return total;
    }

    private int BuildThreatProjectionScoreAdjustment(BattleAiScoreInput scoreInput)
    {
        if (scoreInput == null || !scoreInput.has_post_action_threat_projection)
        {
            return 0;
        }
        int survivalMarginGain =
            scoreInput.post_action_survival_margin - scoreInput.pre_action_survival_margin;
        int incomingThreatRelief =
            scoreInput.pre_action_threat_expected_damage
            - scoreInput.post_action_remaining_threat_expected_damage;
        int total = survivalMarginGain * _scoreProfile.SurvivalMarginGainWeight;
        total += incomingThreatRelief * _scoreProfile.IncomingThreatReliefWeight;
        total -= scoreInput.post_action_remaining_threat_expected_damage
            * _scoreProfile.PostActionThreatDamageWeight;
        total -= scoreInput.post_action_remaining_threat_count
            * _scoreProfile.PostActionThreatCountWeight;
        if (scoreInput.post_action_is_lethal_survival_risk)
        {
            total -= _scoreProfile.LethalSurvivalRiskPenalty;
        }
        return total;
    }

    private int BuildLowHpUrgencyScoreAdjustment(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context
    )
    {
        int threshold = _scoreProfile.LowHpUrgencyThresholdBp;
        int weight = _scoreProfile.LowHpUrgencyWeight;
        if (scoreInput == null || threshold <= 0 || weight == 0)
        {
            return 0;
        }
        BattleUnitState actor = ContextUnitState(context);
        int hpBasisPoints = GetUnitHpBasisPoints(actor);
        if (hpBasisPoints >= threshold)
        {
            return 0;
        }
        int selfProtectionScore = 0;
        if (scoreInput.has_post_action_threat_projection)
        {
            selfProtectionScore += Math.Max(
                scoreInput.pre_action_threat_expected_damage
                    - scoreInput.post_action_remaining_threat_expected_damage,
                0
            );
            selfProtectionScore += Math.Max(
                scoreInput.post_action_survival_margin
                    - scoreInput.pre_action_survival_margin,
                0
            );
        }
        if (selfProtectionScore <= 0)
        {
            return 0;
        }
        return RoundToInt((double)(threshold - hpBasisPoints) * weight * selfProtectionScore / 10000.0);
    }

    private int BuildSafeDistanceScoreAdjustment(BattleAiScoreInput scoreInput)
    {
        int weight = _scoreProfile.SafeDistanceAdherenceWeight;
        if (
            scoreInput == null
            || weight == 0
            || scoreInput.position_safe_distance <= 0
            || scoreInput.distance_to_primary_coord < 0
        )
        {
            return 0;
        }
        return scoreInput.distance_to_primary_coord >= scoreInput.position_safe_distance
            ? weight
            : 0;
    }

    private int BuildEnemyHealthScoreAdjustment(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context
    )
    {
        BattleState state = ContextState(context);
        BattleUnitState actor = ContextUnitState(context);
        if (scoreInput == null || state == null || actor == null)
        {
            return 0;
        }
        int executeThreshold = _scoreProfile.ExecuteTargetHpThresholdBp;
        int executeWeight = _scoreProfile.ExecuteBonusWeight;
        int focusWeight = _scoreProfile.FocusFireWoundedTargetWeight;
        if (executeWeight == 0 && focusWeight == 0)
        {
            return 0;
        }

        int total = 0;
        var seen = new HashSet<StringName>();
        foreach (StringName targetUnitId in scoreInput.target_unit_ids)
        {
            StringName normalized = ProgressionDataUtils.to_string_name(targetUnitId);
            if (IsEmpty(normalized) || !seen.Add(normalized))
            {
                continue;
            }
            BattleUnitState targetUnit = GetUnit(state, normalized);
            if (
                targetUnit == null
                || !targetUnit.IsAlive()
                || targetUnit.faction_id == actor.faction_id
            )
            {
                continue;
            }
            int hpBasisPoints = GetUnitHpBasisPoints(targetUnit);
            if (executeThreshold > 0 && hpBasisPoints <= executeThreshold)
            {
                total += executeWeight;
            }
            if (focusWeight != 0 && hpBasisPoints < ThreatMultiplierBasisPointsDenominator)
            {
                total += RoundToInt(
                    (double)(ThreatMultiplierBasisPointsDenominator - hpBasisPoints)
                        * focusWeight
                        / ThreatMultiplierBasisPointsDenominator
                );
            }
        }
        return total;
    }

    private int BuildOverkillPenalty(BattleAiScoreInput scoreInput, IBattleAiScoreContext context)
    {
        int weight = _scoreProfile.OverkillDamagePenaltyWeight;
        BattleState state = ContextState(context);
        BattleUnitState actor = ContextUnitState(context);
        if (
            scoreInput == null
            || weight == 0
            || state == null
            || actor == null
            || scoreInput.damage_estimates_by_target_id.Count == 0
        )
        {
            return 0;
        }

        int wastedDamage = 0;
        foreach (
            KeyValuePair<StringName, List<DamageEstimateBreakdown>> entry in
                scoreInput.damage_estimates_by_target_id
        )
        {
            BattleUnitState targetUnit = GetUnit(state, entry.Key);
            if (
                targetUnit == null
                || !targetUnit.IsAlive()
                || targetUnit.faction_id == actor.faction_id
            )
            {
                continue;
            }
            int targetDamage = 0;
            foreach (DamageEstimateBreakdown estimate in entry.Value ?? new List<DamageEstimateBreakdown>())
            {
                targetDamage += Math.Max(estimate?.HpDamage ?? 0, 0);
            }
            wastedDamage += Math.Max(targetDamage - Math.Max(targetUnit.GetCurrentHp(), 1), 0);
        }
        return wastedDamage * weight;
    }

    private int BuildStatusRedundancyPenalty(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions
    )
    {
        int weight = _scoreProfile.StatusRedundancyPenalty;
        BattleState state = ContextState(context);
        if (
            scoreInput == null
            || weight == 0
            || state == null
            || effectDefinitions == null
            || effectDefinitions.Count == 0
        )
        {
            return 0;
        }
        List<StringName> statusIds = CollectAppliedStatusIds(effectDefinitions);
        if (statusIds.Count == 0)
        {
            return 0;
        }
        int redundantCount = 0;
        foreach (StringName targetUnitId in scoreInput.target_unit_ids)
        {
            BattleUnitState targetUnit = GetUnit(state, targetUnitId);
            if (targetUnit == null)
            {
                continue;
            }
            foreach (StringName statusId in statusIds)
            {
                if (!IsEmpty(statusId) && targetUnit.HasStatusEffect(statusId))
                {
                    redundantCount += 1;
                }
            }
        }
        return redundantCount * weight;
    }

    private static List<StringName> CollectAppliedStatusIds(
        IEnumerable<CombatEffectDefinition> effectDefinitions
    )
    {
        var result = new List<StringName>();
        var seen = new HashSet<StringName>();
        foreach (
            CombatEffectDefinition effectDefinition in effectDefinitions
                ?? System.Array.Empty<CombatEffectDefinition>()
        )
        {
            if (effectDefinition == null)
            {
                continue;
            }
            AddStatusId(result, seen, effectDefinition.StatusId);
            AddStatusId(result, seen, effectDefinition.SaveFailureStatusId);
            AddStatusId(result, seen, effectDefinition.RepeatHitStatusId);
        }
        return result;
    }

    private static void AddStatusId(
        List<StringName> result,
        HashSet<StringName> seen,
        StringName statusId
    )
    {
        StringName normalized = ProgressionDataUtils.to_string_name(statusId);
        if (!IsEmpty(normalized) && seen.Add(normalized))
        {
            result.Add(normalized);
        }
    }

    private static int GetUnitHpBasisPoints(BattleUnitState unitState)
    {
        if (unitState == null)
        {
            return ThreatMultiplierBasisPointsDenominator;
        }
        int maxHp = GetUnitMaxHp(unitState);
        if (maxHp <= 0)
        {
            return ThreatMultiplierBasisPointsDenominator;
        }
        return Mathf.Clamp(
            RoundToInt(
                (double)Math.Max(unitState.GetCurrentHp(), 0)
                    * ThreatMultiplierBasisPointsDenominator
                    / maxHp
            ),
            0,
            ThreatMultiplierBasisPointsDenominator
        );
    }

    private static int ScaleByPercent(int value, int percent)
    {
        return RoundToInt((double)value * percent / 100.0);
    }

    private void PopulateGroundControlMetrics(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context,
        IEnumerable<CombatEffectDefinition> effectDefinitions
    )
    {
        if (scoreInput == null || scoreInput.target_coords.Count == 0)
        {
            return;
        }
        int perCellScore = EstimateGroundControlScorePerCell(effectDefinitions);
        int marginalScore = EstimateMarginalTerrainFieldScore(context, scoreInput, effectDefinitions);
        int cellCount = CountUniqueTargetCoords(scoreInput.target_coords);
        if (cellCount <= 0)
        {
            return;
        }
        scoreInput.estimated_ground_control_cell_count = cellCount;
        scoreInput.ground_control_score = cellCount * perCellScore + marginalScore;
        PopulateTerrainInterruptRouteMetrics(scoreInput, context, effectDefinitions);
        scoreInput.hit_payoff_score += scoreInput.ground_control_score;
    }

    private void PopulateTerrainInterruptRouteMetrics(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context,
        IEnumerable<CombatEffectDefinition> effectDefinitions
    )
    {
        CombatEffectDefinition interruptEffect = null;
        foreach (CombatEffectDefinition effectDefinition in effectDefinitions
            ?? Array.Empty<CombatEffectDefinition>())
        {
            if (
                effectDefinition?.TerrainContactModeKind
                == CombatTerrainContactMode.InterruptMovementOnFailedSave
            )
            {
                interruptEffect = effectDefinition;
                break;
            }
        }
        if (
            interruptEffect == null
            || context?.state == null
            || context.unit_state == null
            || context.grid_service == null
        )
        {
            return;
        }

        int terrainWeight = Math.Max(_scoreProfile?.TerrainWeight ?? 0, 0);
        int triggerCount = Math.Max(interruptEffect.TerrainEffectiveTriggerCount, 1);
        int actorDistanceReference = int.MaxValue;
        foreach (BattleUnitState candidate in context.state.GetUnitsTyped())
        {
            if (
                candidate == null
                || !candidate.IsAlive()
                || (
                    interruptEffect.TerrainRequiresGroundContact
                    && candidate.HasMovementTag(new StringName("fly"))
                )
                || !BattleTargetTeamRules.IsUnitValidForFilter(
                    context.unit_state,
                    candidate,
                    interruptEffect.EffectTargetTeamFilter != ""
                        ? interruptEffect.EffectTargetTeamFilter
                        : new StringName("enemy")
                )
            )
            {
                continue;
            }
            actorDistanceReference = context.grid_service.GetDistanceFromUnitToCoord(
                candidate,
                context.unit_state.GetAnchorCoord()
            );
            int bestDistanceToField = int.MaxValue;
            bool liesOnApproach = false;
            foreach (Vector2I fieldCoord in scoreInput.target_coords)
            {
                int distanceToField = context.grid_service.GetDistanceFromUnitToCoord(
                    candidate,
                    fieldCoord
                );
                bestDistanceToField = Math.Min(bestDistanceToField, distanceToField);
                int fieldToActor = context.grid_service.GetDistance(
                    fieldCoord,
                    context.unit_state.GetAnchorCoord()
                );
                if (distanceToField + fieldToActor <= actorDistanceReference + 1)
                {
                    liesOnApproach = true;
                }
            }
            if (!liesOnApproach)
            {
                continue;
            }
            scoreInput.estimated_terrain_interrupt_threat_count += 1;
            if (bestDistanceToField <= Math.Max(candidate.GetCurrentMovePoints(), 1))
            {
                scoreInput.estimated_terrain_interrupt_reachable_count += 1;
            }
        }
        scoreInput.ground_control_score +=
            scoreInput.estimated_terrain_interrupt_threat_count
                * terrainWeight
                * triggerCount
            + scoreInput.estimated_terrain_interrupt_reachable_count * terrainWeight;
    }

    private static int CountUniqueTargetCoords(IEnumerable<Vector2I> targetCoords)
    {
        var seen = new HashSet<Vector2I>();
        foreach (Vector2I coord in targetCoords ?? System.Array.Empty<Vector2I>())
        {
            seen.Add(coord);
        }
        return seen.Count;
    }

    private void PopulateRandomChainMetrics(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context,
        SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        ScoreRandomChainMetadata metadata,
        BattleUnitState scoringActor = null
    )
    {
        if (
            scoreInput == null
            || skillDefinition == null
            || skillDefinition.CombatProfile == null
        )
        {
            return;
        }
        if (
            skillDefinition.CombatProfile.TargetSelectionModeKind
            != BattleTargetSelectionMode.RandomChain
        )
        {
            return;
        }

        List<StringName> candidateUnitIds = DuplicateStringNameArray(
            metadata?.CandidatePoolUnitIds
        );
        if (candidateUnitIds.Count == 0 && scoreInput.preview != null)
        {
            candidateUnitIds = DuplicateStringNameArray(
                scoreInput.preview.RandomChainCandidateUnitIdsTyped
            );
        }
        scoreInput.random_chain_candidate_unit_ids = candidateUnitIds;
        scoreInput.random_chain_candidate_pool_count = candidateUnitIds.Count;
        scoreInput.random_chain_max_hits_per_target = Math.Max(
            metadata?.MaxHitsPerTarget ?? skillDefinition.CombatProfile.MaxHitsPerTarget,
            1
        );
        scoreInput.random_chain_max_attempt_count = Math.Max(
            metadata?.MaxAttemptCount
                ?? (
                    skillDefinition.CombatProfile.RandomChainAttackCount > 0
                        ? skillDefinition.CombatProfile.RandomChainAttackCount
                        : candidateUnitIds.Count * scoreInput.random_chain_max_hits_per_target
                ),
            1
        );
        scoreInput.random_chain_selection_policy =
            metadata?.SelectionPolicy ?? "random_from_living_pool";
        scoreInput.random_chain_pool_refresh_policy =
            metadata?.PoolRefreshPolicy ?? "before_each_attempt";
        scoreInput.random_chain_score_estimate_policy =
            metadata?.ScoreEstimatePolicy ?? "expected_value";

        BattleState state = ContextState(context);
        if (state == null)
        {
            return;
        }
        foreach (StringName candidateUnitId in candidateUnitIds)
        {
            BattleUnitState candidateUnit = GetUnit(state, candidateUnitId);
            if (candidateUnit == null)
            {
                continue;
            }
            PopulateTargetEffectMetrics(
                scoreInput,
                context,
                candidateUnit,
                effectDefinitions,
                scoreInput.random_chain_max_hits_per_target,
                skillDefinition: skillDefinition,
                sourceUnitOverride: scoringActor
            );
        }
    }

    private void PopulateHitMetrics(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context,
        SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        BattleUnitState scoringActor = null
    )
    {
        using BattleAiTraceSpan trace = new("_populate_hit_metrics");
        PopulateHitMetricsImpl(
            scoreInput,
            context,
            skillDefinition,
            effectDefinitions,
            scoringActor
        );
    }

    private static void PopulateLayeredBarrierProjection(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions
    )
    {
        BattleState state = ContextState(context);
        BattleUnitState actor = ContextUnitState(context);
        if (scoreInput == null || state == null || actor == null)
            return;

        CombatEffectDefinition layeredBarrierEffect = null;
        foreach (
            CombatEffectDefinition effect in effectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (effect?.EffectKind == BattleEffectKind.LayeredBarrier)
            {
                layeredBarrierEffect = effect;
                break;
            }
        }
        if (layeredBarrierEffect == null)
            return;

        BattleUnitState target = actor;
        foreach (StringName targetUnitId in scoreInput.target_unit_ids)
        {
            BattleUnitState resolvedTarget = GetUnit(state, targetUnitId);
            if (resolvedTarget != null)
            {
                target = resolvedTarget;
                break;
            }
        }
        scoreInput.layered_barrier_projection = BattleAiLayeredBarrierProjection.Build(
            context,
            actor,
            target,
            layeredBarrierEffect
        );
        if (
            scoreInput.layered_barrier_projection.utility_control_count <= 0
            && string.IsNullOrEmpty(scoreInput.low_value_penalty_reason)
        )
        {
            scoreInput.low_value_penalty_reason =
                $"layered_barrier:{scoreInput.layered_barrier_projection.reason}";
        }
    }

    private void PopulateHitMetricsImpl(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context,
        SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        BattleUnitState scoringActor = null
    )
    {
        if (scoreInput == null)
        {
            return;
        }
        scoreInput.estimated_hit_rate_percent = ResolveEstimatedHitRatePercent(scoreInput.preview?.hit_preview);
        BattleState state = ContextState(context);
        BattleUnitState actor = scoringActor ?? ContextUnitState(context);
        if (state == null || actor == null)
        {
            return;
        }
        var candidateUnits = new List<BattleUnitState>();
        foreach (StringName targetUnitId in scoreInput.target_unit_ids)
        {
            if (IsEquipmentRangedSupplementOnlyTarget(scoreInput.command, targetUnitId))
            {
                continue;
            }
            BattleUnitState candidateUnit = GetUnit(state, targetUnitId);
            if (candidateUnit != null)
            {
                candidateUnits.Add(candidateUnit);
            }
        }
        CombatDirectionalPiercingDefinition directionalPiercing =
            skillDefinition?.CombatProfile?.DirectionalPiercing;
        CombatLineThroughAttackDefinition lineThroughAttack =
            skillDefinition?.CombatProfile?.LineThroughAttack;
        CombatSequentialLineHitDefinition sequentialLineHit =
            skillDefinition?.CombatProfile?.SequentialLineHit;
        bool usesOrderedTargetSlots =
            BattleTargetSlotCostRules.UsesOrderedTargetSlots(skillDefinition);
        IReadOnlyDictionary<CombatEffectDefinition, IReadOnlyList<BattleUnitState>>
            effectTargetPlan =
                directionalPiercing == null
                    && lineThroughAttack == null
                    && sequentialLineHit == null
                    ? BuildAiEffectTargetPlan(
                        actor,
                        skillDefinition,
                        effectDefinitions,
                        candidateUnits
                    )
                    : null;
        IReadOnlyList<BattleUnitState> plannedTargets =
            usesOrderedTargetSlots
                ? candidateUnits
                : directionalPiercing == null
                && lineThroughAttack == null
                && sequentialLineHit == null
                ? CollectAiPlannedTargets(effectDefinitions, effectTargetPlan)
                : candidateUnits;
        scoreInput.target_unit_ids.Clear();
        foreach (BattleUnitState plannedTarget in plannedTargets)
        {
            scoreInput.target_unit_ids.Add(plannedTarget.unit_id);
        }
        scoreInput.target_count = plannedTargets.Count;
        int directionalTargetIndex = 0;
        int directionalBaseDamagePercent =
            directionalPiercing != null
                ? directionalPiercing.GetBaseDamagePercent(
                    GetContextSkillLevel(context, skillDefinition.SkillId)
                )
                : 100;
        CombatEffectDefinition repeatAttackEffect = FindRepeatAttackEffect(
            effectDefinitions
        );
        int repeatAttackStageCount =
            repeatAttackEffect != null
                ? Math.Max(scoreInput.preview?.hit_preview?.StageCount ?? 0, 1)
                : 0;
        BattleEquipmentDefenseCommandProjection defenseProjection =
            BuildEquipmentDefenseCommandProjection(
                scoreInput,
                context,
                skillDefinition,
                effectDefinitions,
                plannedTargets,
                actor,
                repeatAttackStageCount
            );
        foreach (BattleUnitState targetUnit in plannedTargets)
        {
            IReadOnlyList<CombatEffectDefinition> targetEffects;
            if (sequentialLineHit != null)
            {
                targetEffects = BuildSequentialLineHitExpectedEffects(
                    effectDefinitions,
                    directionalTargetIndex,
                    scoreInput.preview?.hit_preview
                );
            }
            else if (lineThroughAttack != null)
            {
                targetEffects = BuildLineThroughAttackExpectedEffects(
                        effectDefinitions,
                        lineThroughAttack,
                        GetContextSkillLevel(context, skillDefinition.SkillId),
                        directionalTargetIndex,
                        plannedTargets.Count,
                        scoreInput.preview?.hit_preview
                    );
            }
            else if (directionalPiercing == null)
            {
                targetEffects = CollectAiEffectsForTarget(
                        effectDefinitions,
                        effectTargetPlan,
                        targetUnit.unit_id
                    );
            }
            else
            {
                targetEffects = BattleDirectionalPiercingRules.BuildDirectionalPiercingEffects(
                        effectDefinitions,
                        directionalBaseDamagePercent / 100.0
                            * BattleDirectionalPiercingRules.GetExpectedDecayMultiplier(
                                directionalPiercing,
                                directionalTargetIndex,
                                scoreInput.estimated_hit_rate_percent
                            )
                    );
            }
            if (targetEffects.Count == 0)
            {
                continue;
            }
            if (repeatAttackEffect != null)
            {
                targetEffects = BattleRepeatAttackEffectRules.BuildPreviewEffects(
                    targetEffects,
                    repeatAttackEffect,
                    repeatAttackStageCount
                );
            }
            PopulateTargetEffectMetrics(
                scoreInput,
                context,
                targetUnit,
                targetEffects,
                skillDefinition: skillDefinition,
                sourceUnitOverride: actor,
                defenseProjection: GetEquipmentDefenseUnitProjection(
                    defenseProjection,
                    targetUnit.unit_id
                )
            );
            directionalTargetIndex++;
        }
        PopulateEquipmentDefenseRedirectMetrics(
            scoreInput,
            context,
            actor,
            defenseProjection,
            plannedTargets
        );
        PopulatePositionSwapMetrics(
            scoreInput,
            context,
            skillDefinition,
            effectDefinitions
        );
        PopulateChainDamageMetrics(scoreInput, context, skillDefinition, effectDefinitions);
        int healingPayoff =
            (scoreInput.estimated_ally_healing - scoreInput.estimated_enemy_healing)
            * _scoreProfile.HealWeight;
        int damagePayoff = scoreInput.hit_payoff_score - healingPayoff;
        int hitPayoffProbabilityBasisPoints = ResolveHitPayoffProbabilityBasisPoints(
            scoreInput.preview?.hit_preview,
            scoreInput.estimated_hit_rate_percent
        );
        if (lineThroughAttack != null || sequentialLineHit != null)
            hitPayoffProbabilityBasisPoints = 10000;
        scoreInput.hit_payoff_score = RoundToInt(
            (double)damagePayoff * hitPayoffProbabilityBasisPoints / 10000.0
        ) + healingPayoff;
        scoreInput.target_priority_score = RoundToInt(
            (double)scoreInput.target_priority_score
                * hitPayoffProbabilityBasisPoints
                / 10000.0
        );
    }

    private static bool IsEquipmentRangedSupplementOnlyTarget(
        BattleCommand command,
        StringName targetUnitId
    )
    {
        if (
            command == null
            || command.equipment_ranged_augment_mode
                != BattleEquipmentRangedAugmentMode.Scatter
            || targetUnitId == ""
            || !ContainsUnitId(
                command.EquipmentRangedAugmentTargetUnitIdsTyped,
                targetUnitId
            )
            || command.target_unit_id == targetUnitId
        )
        {
            return false;
        }
        return !ContainsUnitId(command.TargetUnitIdsTyped, targetUnitId);
    }

    private static bool ContainsUnitId(
        IReadOnlyList<StringName> unitIds,
        StringName targetUnitId
    )
    {
        foreach (StringName unitId in unitIds ?? Array.Empty<StringName>())
        {
            if (unitId == targetUnitId)
                return true;
        }
        return false;
    }

    private static CombatEffectDefinition FindRepeatAttackEffect(
        IEnumerable<CombatEffectDefinition> effectDefinitions
    )
    {
        foreach (
            CombatEffectDefinition effectDefinition in
                effectDefinitions ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (
                effectDefinition?.EffectKind
                is BattleEffectKind.RepeatAttackUntilFail
                    or BattleEffectKind.FixedRepeatAttack
            )
            {
                return effectDefinition;
            }
        }
        return null;
    }

    private static int ResolveHitPayoffProbabilityBasisPoints(
        AttackPreviewData hitPreview,
        int fallbackHitRatePercent
    )
    {
        if (
            hitPreview?.RepeatAttackPotentialDamageBasisPoints > 0
            && hitPreview.RepeatAttackExpectedDamageBasisPoints >= 0
        )
        {
            return (int)Math.Clamp(
                (long)hitPreview.RepeatAttackExpectedDamageBasisPoints * 10000L
                    / hitPreview.RepeatAttackPotentialDamageBasisPoints,
                0L,
                10000L
            );
        }
        return Mathf.Clamp(fallbackHitRatePercent, 0, 100) * 100;
    }

    private void PopulateSpecialProfileMetrics(BattleAiScoreInput scoreInput, IBattleAiScoreContext context)
    {
        using BattleAiTraceSpan trace = new("_populate_special_profile_metrics");
        PopulateSpecialProfileMetricsImpl(scoreInput, context);
    }

    private void PopulateSpecialProfileMetricsImpl(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context
    )
    {
        if (
            scoreInput == null
            || scoreInput.preview == null
            || scoreInput.preview.special_profile_preview_facts == null
        )
        {
            return;
        }

        BattleSpecialProfilePreviewFacts facts = scoreInput.preview.special_profile_preview_facts;
        List<MeteorSwarmNumericSummary> targetSummaries = ReadTargetNumericSummaries(facts);
        scoreInput.special_profile_preview_facts = facts;
        scoreInput.target_numeric_summary = new List<MeteorSwarmNumericSummary>(targetSummaries);
        if (facts is MeteorSwarmPreviewFacts meteorFacts)
        {
            scoreInput.friendly_fire_numeric_summary = new List<MeteorSwarmNumericSummary>(
                meteorFacts.GetFriendlyFireNumericSummariesTyped()
            );
        }
        else
        {
            scoreInput.friendly_fire_numeric_summary = new List<MeteorSwarmNumericSummary>();
        }
        scoreInput.attack_roll_modifier_breakdown = CloneModifierSpecList(
            facts.GetAttackRollModifierBreakdown()
        );
        scoreInput.estimated_terrain_effect_count += Math.Max(
            facts.GetExpectedTerrainEffectCount(),
            0
        );
        if (scoreInput.estimated_terrain_effect_count > 0)
        {
            scoreInput.hit_payoff_score +=
                scoreInput.estimated_terrain_effect_count * _scoreProfile.TerrainWeight;
        }

        if (ContextState(context) == null || ContextUnitState(context) == null)
        {
            scoreInput.meteor_use_case = ResolveMeteorUseCase(scoreInput, targetSummaries);
            return;
        }

        if (targetSummaries.Count == 0)
        {
            PopulateSpecialProfileTargetCountsWithoutNumericSummary(scoreInput, context);
        }
        else
        {
            foreach (MeteorSwarmNumericSummary summary in targetSummaries)
            {
                PopulateSpecialProfileTargetSummary(scoreInput, context, summary);
            }
        }
        scoreInput.meteor_use_case = ResolveMeteorUseCase(scoreInput, targetSummaries);
    }

    private void PopulateSpecialProfileTargetSummary(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context,
        MeteorSwarmNumericSummary summary
    )
    {
        StringName targetUnitId = summary.TargetUnitId;
        if (IsEmpty(targetUnitId))
        {
            return;
        }
        BattleUnitState actor = ContextUnitState(context);
        BattleUnitState targetUnit = GetUnit(ContextState(context), targetUnitId);
        if (actor == null || targetUnit == null)
        {
            return;
        }

        int estimatedDamage = summary.ComponentExpectedDamage;
        int worstCaseDamage = Math.Max(summary.ComponentWorstCaseDamage, estimatedDamage);
        int statusCount = summary.StatusEffectCount;
        bool isAlly = targetUnit.faction_id == actor.faction_id;
        scoreInput.estimated_damage += estimatedDamage;
        scoreInput.estimated_status_count += statusCount;
        scoreInput.estimated_control_count += statusCount;
        if (isAlly)
        {
            scoreInput.ally_target_count += 1;
            scoreInput.estimated_ally_damage += estimatedDamage;
            PopulateSpecialProfileAllyRisk(
                scoreInput,
                targetUnit,
                summary,
                estimatedDamage,
                worstCaseDamage,
                statusCount
            );
            return;
        }

        scoreInput.enemy_target_count += 1;
        scoreInput.estimated_enemy_damage += estimatedDamage;
        if (estimatedDamage > 0 || statusCount > 0 || scoreInput.estimated_terrain_effect_count > 0)
        {
            scoreInput.effective_target_count += 1;
        }
        scoreInput.hit_payoff_score += estimatedDamage * _scoreProfile.DamageWeight;
        scoreInput.hit_payoff_score += statusCount * _scoreProfile.StatusWeight;
        int targetPriorityBonus = ResolveTargetRoleThreatBonus(
            context,
            targetUnit,
            estimatedDamage,
            statusCount,
            scoreInput.estimated_terrain_effect_count,
            0
        );
        scoreInput.target_priority_score += targetPriorityBonus;
        scoreInput.hit_payoff_score += targetPriorityBonus;
        int lethalBasis = Math.Max(
            estimatedDamage,
            summary.LethalProbabilityPercent > 0 ? worstCaseDamage : estimatedDamage
        );
        int lethalBonus = ResolveLethalTargetBonus(scoreInput, context, targetUnit, lethalBasis);
        scoreInput.target_priority_score += lethalBonus;
        scoreInput.hit_payoff_score += lethalBonus;
        RecordMeteorHighPriorityTarget(
            scoreInput,
            context,
            targetUnit,
            summary,
            targetPriorityBonus + lethalBonus
        );
        if (statusCount > 0)
        {
            AppendUniqueStringName(scoreInput.estimated_control_target_ids, targetUnit.unit_id);
            if (IsPriorityThreatTarget(context, targetUnit))
            {
                AppendUniqueStringName(
                    scoreInput.estimated_control_threat_target_ids,
                    targetUnit.unit_id
                );
            }
        }
    }

    private static List<BattleAttackRollModifierSpec> CloneModifierSpecList(
        IEnumerable<BattleAttackRollModifierSpec> values
    )
    {
        var result = new List<BattleAttackRollModifierSpec>();
        if (values == null)
        {
            return result;
        }
        foreach (BattleAttackRollModifierSpec value in values)
        {
            if (value != null)
            {
                result.Add(value.Clone());
            }
        }
        return result;
    }

    private void PopulateSpecialProfileAllyRisk(
        BattleAiScoreInput scoreInput,
        BattleUnitState targetUnit,
        MeteorSwarmNumericSummary summary,
        int estimatedDamage,
        int worstCaseDamage,
        int statusCount
    )
    {
        if (estimatedDamage <= 0 && worstCaseDamage <= 0 && statusCount <= 0)
        {
            return;
        }
        scoreInput.estimated_friendly_fire_target_count += 1;
        scoreInput.estimated_friendly_fire_damage += estimatedDamage;
        if (statusCount > 0)
        {
            scoreInput.estimated_friendly_control_target_count += 1;
        }
        bool isLethal =
            worstCaseDamage >= Math.Max(targetUnit.GetCurrentHp(), 1)
            || summary.LethalProbabilityPercent >= FriendlyLethalMinProbabilityThreshold;
        int penalty =
            estimatedDamage * _scoreProfile.FriendlyFireDamageWeight
            + _scoreProfile.FriendlyFireTargetWeight
            + statusCount * _scoreProfile.FriendlyControlTargetWeight;
        if (isLethal)
        {
            scoreInput.estimated_friendly_lethal_target_count += 1;
            penalty += _scoreProfile.FriendlyLethalTargetWeight;
        }

        string rejectReason = ResolveMeteorFriendlyFireRejectReason(
            targetUnit,
            summary,
            estimatedDamage,
            worstCaseDamage,
            statusCount
        );
        if (
            !string.IsNullOrEmpty(rejectReason)
            && string.IsNullOrEmpty(scoreInput.friendly_fire_reject_reason)
        )
        {
            scoreInput.friendly_fire_reject_reason = rejectReason;
        }
        scoreInput.friendly_fire_penalty_score += penalty;
        scoreInput.hit_payoff_score -= penalty;
    }

    private static void PopulateSpecialProfileTargetCountsWithoutNumericSummary(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context
    )
    {
        BattleState state = ContextState(context);
        BattleUnitState actor = ContextUnitState(context);
        if (scoreInput == null || state == null || actor == null)
        {
            return;
        }
        foreach (StringName targetUnitId in scoreInput.target_unit_ids)
        {
            BattleUnitState targetUnit = GetUnit(state, targetUnitId);
            if (targetUnit == null)
            {
                continue;
            }
            if (targetUnit.faction_id == actor.faction_id)
            {
                scoreInput.ally_target_count += 1;
            }
            else
            {
                scoreInput.enemy_target_count += 1;
                scoreInput.effective_target_count += 1;
            }
        }
    }
}
