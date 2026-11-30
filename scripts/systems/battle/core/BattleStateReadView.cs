using System;
using System.Collections.Generic;
using Godot;

internal readonly struct BattleStateReadView
{
    private readonly BattleState _state;

    internal BattleStateReadView(BattleState state)
    {
        _state = state;
    }

    internal bool IsValid => _state != null;
    internal StringName BattleId => _state?.battle_id ?? "";
    internal Vector2I MapSize => _state?.map_size ?? Vector2I.Zero;
    internal StringName ActiveUnitId => _state?.active_unit_id ?? "";
    internal BattleBonusStepOpportunity BonusStep => _state?.BonusStep?.Copy();
    internal bool BonusStepEndsActivation => _state?.BonusStepEndsActivation ?? false;
    internal BattlePhaseKind PhaseKind => _state?.PhaseKind ?? BattlePhaseKind.Unknown;
    internal BattleModalStateKind ModalStateKind =>
        _state?.ModalStateKind ?? BattleModalStateKind.None;
    internal BattleObjectiveMode ObjectiveMode =>
        _state?.ObjectiveRuntimeState?.Mode ?? BattleObjectiveMode.Unknown;
    internal BattleObjectiveProgressSnapshot ObjectiveProgress =>
        BattleObjectiveProgressSnapshot.Capture(_state);
    internal bool HasFinalDecision => _state?.FinalDecision != null;
    internal BattleOutcomeKind Outcome =>
        _state?.FinalDecision?.Outcome ?? BattleOutcomeKind.Unknown;
    internal BattleEndReasonKind EndReason =>
        _state?.FinalDecision?.EndReason ?? BattleEndReasonKind.None;
    internal int DecisionTu => _state?.FinalDecision?.DecisionTu ?? -1;
    internal StringName WinnerFactionId => _state?.FinalDecision?.WinnerFactionId ?? "";
    internal int UnitCount => _state?.UnitCount ?? 0;
    internal int CellCount => _state?.CellCount ?? 0;

    internal BattleUnitReadView GetUnit(StringName unitId) =>
        _state != null ? _state.GetUnitView(unitId) : default;

    internal BattleUnitReadView GetAliveUnit(StringName unitId) =>
        _state != null ? _state.GetAliveUnitView(unitId) : default;

    internal BattleUnitReadView GetActiveUnit() => GetAliveUnit(ActiveUnitId);

    internal BattleUnitReadView GetUnitAtCoord(BattleGridService grid, Vector2I coord) =>
        grid != null && _state != null ? grid.GetUnitViewAtCoord(_state, coord) : default;

    internal BattleCellReadView GetCell(Vector2I coord) =>
        _state != null ? _state.GetCellView(coord) : default;

    internal bool ContainsCell(Vector2I coord) =>
        _state?.ContainsCell(coord) == true;

    internal bool ContainsUnit(StringName unitId) =>
        _state?.ContainsUnit(unitId) == true;

    internal WarehouseState DuplicatePartyBackpackView() =>
        _state?.DuplicatePartyBackpackViewReadOnly() ?? new WarehouseState();

    internal IEnumerable<BattleUnitReadView> Units()
    {
        if (_state == null)
            yield break;
        foreach (BattleUnitReadView unitView in _state.EnumerateUnitViews())
            yield return unitView;
    }

    internal IEnumerable<BattleUnitReadView> AliveUnits()
    {
        if (_state == null)
            yield break;
        foreach (BattleUnitReadView unitView in _state.EnumerateAliveUnitViews())
            yield return unitView;
    }

    internal IEnumerable<BattleCellReadView> Cells()
    {
        if (_state == null)
            yield break;
        foreach (BattleCellReadView cellView in _state.EnumerateCellViews())
            yield return cellView;
    }
}

internal readonly partial struct BattleUnitReadView
{
    private readonly BattleState _ownerState;
    private readonly StringName _unitId;
    private readonly BattleUnitState _detachedUnit;
    private readonly bool _requireAlive;

    internal BattleUnitReadView(BattleUnitState unit)
    {
        _ownerState = null;
        _unitId = default;
        _detachedUnit = unit;
        _requireAlive = false;
    }

    private BattleUnitReadView(BattleState ownerState, StringName unitId, bool requireAlive)
    {
        _ownerState = ownerState;
        _unitId = unitId;
        _detachedUnit = null;
        _requireAlive = requireAlive;
    }

    internal static BattleUnitReadView ForOwner(
        BattleState ownerState,
        StringName unitId,
        bool requireAlive = false
    )
    {
        if (ownerState == null)
            return default;
        StringName normalized = ProgressionDataUtils.to_string_name(unitId);
        if (normalized == "")
            return default;
        return new BattleUnitReadView(ownerState, normalized, requireAlive);
    }

    internal static BattleUnitReadView FromUnitObject(BattleUnitState unit) => new(unit);

    // 规则层只读降级：保留显式 FromUnitObject 工厂用于非状态拥有的值视图；
    // 从 BattleState / BattleStateReadView 创建的视图一律通过 ForOwner 绑定所属状态动态解析。
    public static implicit operator BattleUnitReadView(BattleUnitState unit) => new(unit);

    internal bool IsOwnerBound => _ownerState != null;

    private static BattleUnitState ResolveUnit(in BattleUnitReadView view)
    {
        if (view._ownerState != null)
        {
            BattlePreviewCopyDiagnostics.RecordReadViewResolve();
            if (
                !view._ownerState.TryResolveUnitReadOnly(view._unitId, out BattleUnitState resolved)
                || resolved == null
            )
                return null;
            if (view._requireAlive && !resolved.IsAlive())
                return null;
            return resolved;
        }
        if (view._detachedUnit == null)
            return null;
        if (view._requireAlive && !view._detachedUnit.IsAlive())
            return null;
        return view._detachedUnit;
    }

    internal bool IsValid => ResolveUnit(in this) != null;

    internal BattleUnitPracticeReadView Practice =>
        ResolveUnit(in this)?.PracticeState.GetReadView() ?? BattleUnitPracticeReadView.MissingOwner;
    // A mutable rule input must be explicitly detached; no caller can recover the borrowed owner.
    internal BattleUnitState DuplicateForPreview()
    {
        BattleUnitState unit = ResolveUnit(in this);
        return _ownerState != null ? _ownerState.DuplicateUnitForPreview(unit) : unit?.DuplicateForPreview();
    }
    internal BattleUnitControlMode ControlModeKind => ResolveUnit(in this)?.ControlModeKind ?? BattleUnitControlMode.Unknown;
    internal SkillProgressionEligibility CurrentSkillProgressionEligibility =>
        ResolveUnit(in this)?.CurrentSkillProgressionEligibility ?? default;
    internal StringName UnitId => ResolveUnit(in this)?.unit_id ?? "";
    internal int CharacterLevel => ResolveUnit(in this)?.CharacterLevel ?? 0;
    internal double? ChallengeRating => ResolveUnit(in this)?.ChallengeRating;
    internal StringName SourceMemberId => ResolveUnit(in this)?.source_member_id ?? "";
    internal string DisplayName => ResolveUnit(in this)?.display_name ?? "";
    internal StringName FactionId => ResolveUnit(in this)?.faction_id ?? "";
    internal StringName ControlMode => ResolveUnit(in this)?.control_mode ?? "";
    internal BattleCognitionKind BaseCognitionKind =>
        ResolveUnit(in this)?.GetBaseCognitionKindTyped()
        ?? BattleCognitionKind.Unknown;
    internal BattleCognitionKind EffectiveCognitionKind =>
        ResolveUnit(in this)?.GetEffectiveCognitionKindTyped()
        ?? BattleCognitionKind.Unknown;
    internal bool MadnessTargetAnyTeam => ResolveUnit(in this)?.ai_blackboard?.madness_target_any_team == true;
    private BattleUnitGeometryReadView Geometry =>
        ResolveUnit(in this)?.GetGeometryReadViewTyped()
        ?? BattleUnitGeometryReadView.MissingOwner;
    internal Vector2I Coord => Geometry.AnchorCoord;
    internal BattleFacing Facing => ResolveUnit(in this)?.Facing ?? BattleFacing.East;
    internal Vector2I FootprintSize => Geometry.FootprintSize;
    internal int BodySize => Geometry.BodySize;
    internal StringName BodySizeCategory => Geometry.BodySizeCategory;
    private BattleUnitCombatResourceValues CombatResources =>
        ResolveUnit(in this)?.GetCombatResourcesReadViewTyped().Values ?? default;

    internal bool IsAlive => CombatResources.IsAlive;
    internal int CurrentHp => CombatResources.Hp;
    internal int CurrentShieldHp =>
        ResolveUnit(in this)?.GetShieldStateTyped().CurrentHp ?? 0;
    internal int CurrentTemporaryHp =>
        ResolveUnit(in this)?.GetTemporaryHitPointStateRawTyped().Remaining ?? 0;
    internal int TemporaryHpExpiresTu =>
        ResolveUnit(in this)?.GetTemporaryHitPointStateRawTyped().ExpiresTu ?? -1;
    internal int CurrentMp => CombatResources.Mp;
    internal int CurrentStamina => CombatResources.Stamina;
    internal int CurrentAura => CombatResources.Aura;
    internal int CurrentAp => CombatResources.Ap;
    internal int CurrentMovePoints => CombatResources.MovePoints;
    internal int MovePointCapacity => ResolveUnit(in this)?.GetMovePointCapacity() ?? 0;
    internal bool HasTakenActionThisTurn =>
        ResolveUnit(in this)?.HasTakenActionThisTurnTyped() ?? false;
    internal bool HasMovedThisTurn =>
        ResolveUnit(in this)?.HasMovedThisTurnTyped() ?? false;
    internal bool CanUseLockedMovePointsThisTurn =>
        ResolveUnit(in this)?.CanUseLockedMovePointsThisTurnTyped() ?? false;
    internal bool TurnCastingExhausted =>
        ResolveUnit(in this)?.IsTurnCastingExhaustedTyped() ?? false;
    private BattleWeaponProjectionValues WeaponProjection =>
        ResolveUnit(in this)?.GetWeaponProjectionReadViewTyped().Values
        ?? BattleWeaponProjectionValues.Clear;
    internal StringName WeaponFamily => WeaponProjection.Family;
    internal StringName WeaponItemId => WeaponProjection.ItemId;
    internal StringName WeaponInstanceId => WeaponProjection.InstanceId;
    internal StringName WeaponProfileTypeId => WeaponProjection.ProfileTypeId;
    internal StringName WeaponProfileKind => WeaponProjection.ProfileKind;
    internal StringName WeaponRangeType => WeaponProjection.RangeType;
    internal StringName WeaponCurrentGrip => WeaponProjection.CurrentGrip;
    internal int WeaponAttackRange => WeaponProjection.AttackRange;
    internal bool WeaponUsesTwoHands => WeaponProjection.UsesTwoHands;
    internal bool WeaponIsHeavy => WeaponProjection.IsHeavy;
    internal StringName WeaponPhysicalDamageTag =>
        WeaponProjection.PhysicalDamageTag;
    internal int CurrentWeaponDamageDiceCount =>
        CurrentWeaponDamageDice().DiceCount;
    internal int CurrentWeaponDamageDiceSides =>
        CurrentWeaponDamageDice().DiceSides;
    internal int CurrentWeaponDamageFlatBonus =>
        CurrentWeaponDamageDice().FlatBonus;

    internal bool OccupiesCoord(Vector2I coord)
    {
        BattleUnitState unit = ResolveUnit(in this);
        return unit != null && unit.OccupiesCoord(coord);
    }

    internal bool HasKnownSkillLevel(StringName skillId) =>
        ResolveUnit(in this)?.HasKnownSkillLevelTyped(skillId) == true;

    internal int GetKnownSkillLevel(StringName skillId, int fallback = 0) =>
        ResolveUnit(in this)?.GetKnownSkillLevelTyped(skillId, fallback) ?? fallback;

    internal int GetKnownSkillLockHitBonus(StringName skillId, int fallback = 0) =>
        ResolveUnit(in this)?.GetKnownSkillLockHitBonusTyped(skillId, fallback) ?? fallback;

    internal int GetCooldown(StringName skillId) =>
        ResolveUnit(in this)?.GetCooldownTyped(skillId) ?? 0;

    internal bool HasStatusEffect(StringName statusId) =>
        ResolveUnit(in this)?.HasStatusEffect(statusId) == true;

    internal bool HasCreatureTypeTag(StringName tag) =>
        ResolveUnit(in this)?.HasCreatureTypeTag(tag) == true;

    internal int GetStatusPower(StringName statusId)
    {
        BattleStatusEffectState status = ResolveUnit(in this)?.GetStatusEffect(statusId);
        return status?.power ?? 0;
    }

    internal int GetStatusStacks(StringName statusId)
    {
        BattleStatusEffectState status = ResolveUnit(in this)?.GetStatusEffect(statusId);
        return status?.stacks ?? 0;
    }

    internal int GetStatusRangeBonus(StringName statusId)
    {
        BattleStatusEffectState status = ResolveUnit(in this)?.GetStatusEffect(statusId);
        return status?.range_bonus ?? 0;
    }

    internal StringName GetStatusSourceUnitId(StringName statusId)
    {
        BattleStatusEffectState status = ResolveUnit(in this)?.GetStatusEffect(statusId);
        return status?.source_unit_id ?? "";
    }

    internal bool HasLockDodgeBonusStatus()
    {
        BattleUnitState unit = ResolveUnit(in this);
        if (unit == null)
            return false;
        foreach (StringName statusId in unit.GetSortedStatusEffectIdsTyped())
        {
            BattleStatusEffectState status = unit.GetStatusEffect(statusId);
            if (status?.lock_dodge_bonus == true)
                return true;
        }
        return false;
    }

    internal bool HasLockCritStatus()
    {
        BattleUnitState unit = ResolveUnit(in this);
        if (unit == null)
            return false;
        foreach (StringName statusId in unit.GetSortedStatusEffectIdsTyped())
        {
            BattleStatusEffectState status = unit.GetStatusEffect(statusId);
            if (status?.lock_crit == true)
                return true;
        }
        return false;
    }

    internal int GetAttackRollPenalty()
    {
        BattleUnitState unit = ResolveUnit(in this);
        if (unit == null)
            return 0;
        // 攻击惩罚默认跨状态累加;语义表中标记为取大的特殊来源单独进取大池
        // (池内只生效最大值),再与累加池求和。
        int additivePenalty = 0;
        int takeMaxPenalty = 0;
        foreach (StringName statusId in unit.GetSortedStatusEffectIdsTyped())
        {
            BattleStatusEffectState status = unit.GetStatusEffect(statusId);
            if (status == null)
                continue;
            int penalty = BattleStatusSemanticTable.GetAttackRollPenalty(status);
            if (penalty <= 0)
                continue;
            if (BattleStatusSemanticTable.IsAttackRollPenaltyTakeMax(status.status_id))
                takeMaxPenalty = Mathf.Max(takeMaxPenalty, penalty);
            else
                additivePenalty += penalty;
        }
        return additivePenalty + takeMaxPenalty;
    }

    internal bool HasCombatResourceUnlocked(StringName resourceId)
    {
        BattleUnitState unit = ResolveUnit(in this);
        return unit != null
            && resourceId != ""
            && unit.HasCombatResourceUnlocked(resourceId);
    }

    // Never call unit.GetEquipmentView() here: that mutates a null equipment_view on read-through root units.
    internal EquipmentState DuplicateEquipmentView()
    {
        BattleUnitState unit = ResolveUnit(in this);
        if (unit == null)
            return null;
        return unit.equipment_view?.DuplicateState() ?? new EquipmentState();
    }

    internal StringName FirstKnownActiveSkillId
    {
        get
        {
            BattleUnitState unit = ResolveUnit(in this);
            return unit != null
                && unit.TryGetFirstKnownActiveSkillIdTyped(out StringName skillId)
                ? skillId
                : "";
        }
    }

    internal bool KnowsActiveSkill(StringName skillId) =>
        ResolveUnit(in this)?.KnowsActiveSkill(skillId) == true;

    internal bool HasAttributeValue(StringName attributeId)
    {
        AttributeSnapshot snapshot = ResolveUnit(in this)?.attribute_snapshot;
        return snapshot != null && snapshot.HasValue(attributeId);
    }

    internal int GetAttributeValue(StringName attributeId, int fallback = 0)
    {
        AttributeSnapshot snapshot = ResolveUnit(in this)?.attribute_snapshot;
        if (snapshot == null || !snapshot.HasValue(attributeId))
            return fallback;
        return snapshot.GetValue(attributeId);
    }

    internal int GetResourceValue(CombatResourceKind resourceKind)
    {
        return resourceKind switch
        {
            CombatResourceKind.Ap => CurrentAp,
            CombatResourceKind.Aura => CurrentAura,
            CombatResourceKind.Mp => CurrentMp,
            CombatResourceKind.Stamina => CurrentStamina,
            _ => 0,
        };
    }

    internal bool IsBossTarget =>
        GetAttributeValue(BattleExecutionRules.BossTargetStatId) > 0
        || GetAttributeValue(BattleExecutionRules.FortuneMarkTargetStatId) > 1;

    internal bool IsEliteOrBossTarget =>
        GetAttributeValue(BattleExecutionRules.BossTargetStatId) > 0
        || GetAttributeValue(BattleExecutionRules.FortuneMarkTargetStatId) > 0;

    internal bool HasPerBattleCharge(StringName chargeKey) =>
        ResolveUnit(in this)?.HasPerBattleChargeTyped(chargeKey) == true;

    internal bool HasAtWillIdentitySkill(StringName skillId) =>
        ResolveUnit(in this)?.HasAtWillIdentitySkillTyped(skillId) == true;

    internal int GetPerBattleCharge(StringName chargeKey) =>
        ResolveUnit(in this)?.GetPerBattleChargeTyped(chargeKey) ?? 0;

    internal bool HasPerTurnCharge(StringName chargeKey) =>
        ResolveUnit(in this)?.HasPerTurnChargeTyped(chargeKey) == true;

    internal int GetPerTurnCharge(StringName chargeKey) =>
        ResolveUnit(in this)?.GetPerTurnChargeTyped(chargeKey) ?? 0;

    internal bool HasMovementTag(StringName tag) =>
        ResolveUnit(in this)?.HasMovementTag(tag) == true;

    // 零拷贝：读取写入口已经维护好的稳定投影；read view 不归一化或替换引用。
    internal IReadOnlyList<Vector2I> GetOccupiedCoords() =>
        Geometry.OccupiedCoords;

    // 零分配值类型访问器，避免经由 IReadOnlyList<Vector2I> 装箱 BattleOccupiedCoordReadView 与枚举器。
    internal BattleOccupiedCoordReadView GetOccupiedCoordsView() =>
        Geometry.OccupiedCoords;

    internal int GetOccupiedCoordCount() =>
        Geometry.OccupiedCoords.Count;

    internal Vector2I GetOccupiedCoordAt(int index) =>
        Geometry.OccupiedCoords[index];

    internal IReadOnlyList<Vector2I> GetTargetCoords(Vector2I anchorCoord)
    {
        var result = new List<Vector2I>();
        BattleUnitGeometryReadView geometry = Geometry;
        Vector2I size = geometry.FootprintSize;
        if (size == Vector2I.Zero)
            size = BattleUnitState.GetFootprintSizeForBodySize(geometry.BodySize);
        size = new Vector2I(Mathf.Max(size.X, 1), Mathf.Max(size.Y, 1));
        for (int y = 0; y < size.Y; y++)
        {
            for (int x = 0; x < size.X; x++)
                result.Add(anchorCoord + new Vector2I(x, y));
        }
        return result;
    }

    internal BattleMovementTagReadView GetMovementTags()
    {
        BattleUnitState unit = ResolveUnit(in this);
        return unit == null
            ? new BattleMovementTagReadView(null)
            : unit.GetMovementTagsReadViewTyped().Tags;
    }

    internal IReadOnlyList<StringName> GetSortedStatusEffectIds() =>
        (IReadOnlyList<StringName>)ResolveUnit(in this)?.GetSortedStatusEffectIdsTyped()
            ?? Array.Empty<StringName>();

    internal BattleStatusReadView GetStatus(StringName statusId)
    {
        if (_ownerState != null)
            return BattleStatusReadView.ForOwner(_ownerState, _unitId, _requireAlive, statusId);
        return new BattleStatusReadView(ResolveUnit(in this)?.GetStatusEffect(statusId));
    }

    internal IEnumerable<BattleStatusReadView> StatusEffects()
    {
        BattleUnitState unit = ResolveUnit(in this);
        if (unit == null)
            yield break;
        foreach (BattleStatusEffectState statusState in unit.GetStatusEffectsTyped())
        {
            if (statusState == null)
                continue;
            yield return _ownerState != null
                ? BattleStatusReadView.ForOwner(
                    _ownerState,
                    _unitId,
                    _requireAlive,
                    statusState.status_id
                )
                : new BattleStatusReadView(statusState);
        }
    }

    internal int GetStatusMoveCostDelta()
    {
        BattleUnitState unit = ResolveUnit(in this);
        if (unit == null)
            return 0;
        int totalDelta = 0;
        foreach (StringName statusId in unit.GetSortedStatusEffectIdsTyped())
            totalDelta += BattleStatusSemanticTable.GetMoveCostDelta(unit.GetStatusEffect(statusId));
        return Mathf.Max(totalDelta, 0);
    }

    internal BattleWeaponDamageDiceReadData CurrentWeaponDamageDice() =>
        BattleWeaponDamageDiceReadData.FromUnit(ResolveUnit(in this));
}

internal readonly record struct BattleWeaponDamageDiceReadData(
    int DiceCount,
    int DiceSides,
    int FlatBonus
)
{
    internal static BattleWeaponDamageDiceReadData Empty => new(0, 0, 0);

    internal static BattleWeaponDamageDiceReadData FromUnit(BattleUnitState unit)
    {
        if (unit == null)
            return Empty;
        return FromValues(
            unit.GetWeaponProjectionReadViewTyped().Values.ActiveDice
        );
    }

    internal static BattleWeaponDamageDiceReadData FromValues(
        BattleWeaponDiceValues dice
    )
    {
        if (!dice.HasUsableDice)
            return Empty;
        return new BattleWeaponDamageDiceReadData(
            Mathf.Max(dice.DiceCount, 0),
            Mathf.Max(dice.DiceSides, 0),
            dice.FlatBonus
        );
    }
}

internal readonly struct BattleStatusReadView
{
    private readonly BattleState _ownerState;
    private readonly StringName _unitId;
    private readonly bool _requireAlive;
    private readonly StringName _statusId;
    private readonly BattleStatusEffectState _detachedStatus;

    internal BattleStatusReadView(BattleStatusEffectState status)
    {
        _ownerState = null;
        _unitId = default;
        _requireAlive = false;
        _statusId = default;
        _detachedStatus = status;
    }

    private BattleStatusReadView(
        BattleState ownerState,
        StringName unitId,
        bool requireAlive,
        StringName statusId
    )
    {
        _ownerState = ownerState;
        _unitId = unitId;
        _requireAlive = requireAlive;
        _statusId = statusId;
        _detachedStatus = null;
    }

    internal static BattleStatusReadView ForOwner(
        BattleState ownerState,
        StringName unitId,
        bool requireAlive,
        StringName statusId
    )
    {
        if (ownerState == null || unitId == "" || statusId == "")
            return default;
        return new BattleStatusReadView(ownerState, unitId, requireAlive, statusId);
    }

    private static BattleStatusEffectState ResolveStatus(in BattleStatusReadView view)
    {
        if (view._ownerState != null)
        {
            if (
                !view._ownerState.TryResolveUnitReadOnly(view._unitId, out BattleUnitState unit)
                || unit == null
                || (view._requireAlive && !unit.IsAlive())
            )
            {
                return null;
            }
            return unit.GetStatusEffect(view._statusId);
        }
        return view._detachedStatus;
    }

    internal bool IsValid => ResolveStatus(in this) != null;
    internal StringName StatusId => ResolveStatus(in this)?.status_id ?? "";
    internal StringName SourceUnitId => ResolveStatus(in this)?.source_unit_id ?? "";
    internal string DisplayLabel => ResolveStatus(in this)?.display_label ?? "";
    internal int Stacks => ResolveStatus(in this)?.stacks ?? 0;
    internal bool CountsAsDebuffOverride => ResolveStatus(in this)?.counts_as_debuff_override ?? false;
    internal bool CountsAsDebuff => ResolveStatus(in this)?.counts_as_debuff ?? false;
    internal int MainSkillLockOtherDebuffCount =>
        ResolveStatus(in this)?.main_skill_lock_other_debuff_count ?? 0;
    internal bool LockCounterattack => ResolveStatus(in this)?.lock_counterattack ?? false;
    internal bool LockGuard => ResolveStatus(in this)?.lock_guard ?? false;
    internal bool LockFacing => ResolveStatus(in this)?.lock_facing ?? false;
    internal bool ConsumeAfterNormalTurn => ResolveStatus(in this)?.consume_after_normal_turn ?? false;
    internal bool SkipTurn => ResolveStatus(in this)?.skip_turn ?? false;
    internal bool ForcedMoveImmune => ResolveStatus(in this)?.forced_move_immune ?? false;
    internal int Power => ResolveStatus(in this)?.power ?? 0;
    internal int RangeBonus => ResolveStatus(in this)?.range_bonus ?? 0;
    internal int AttackRollBonus => ResolveStatus(in this)?.attack_roll_bonus ?? 0;
    internal int ArmorClassBonusPerStack =>
        ResolveStatus(in this)?.armor_class_bonus_per_stack ?? 0;
    internal StringName ComboAttackBonusStatusId =>
        ResolveStatus(in this)?.combo_attack_bonus_status_id ?? "";
    internal int ComboAttackBonusStackDivisor =>
        ResolveStatus(in this)?.combo_attack_bonus_stack_divisor ?? 0;
    internal bool AttackRollAdvantage => ResolveStatus(in this)?.attack_roll_advantage ?? false;
    internal bool IncomingAttackRollDisadvantage => ResolveStatus(in this)?.incoming_attack_roll_disadvantage ?? false;
    internal int DurationTu => ResolveStatus(in this)?.duration ?? 0;
    internal int SourceBoundAttackRollPenalty =>
        ResolveStatus(in this)?.source_bound_attack_roll_penalty ?? 0;
    internal int SourceBoundAttackRollPenaltyMinStacks =>
        ResolveStatus(in this)?.source_bound_attack_roll_penalty_min_stacks ?? 1;
    internal int SourceBoundIncomingAttackRollBonusPerStack =>
        ResolveStatus(in this)?.source_bound_incoming_attack_roll_bonus_per_stack ?? 0;
    internal int SourceBoundIncomingAttackRollBonusMinStacks =>
        ResolveStatus(in this)?.source_bound_incoming_attack_roll_bonus_min_stacks ?? 1;
}

internal readonly struct BattleCellReadView
{
    private readonly BattleState _ownerState;
    private readonly Vector2I _coord;
    private readonly BattleCellState _detachedCell;

    internal BattleCellReadView(BattleCellState cell)
    {
        _ownerState = null;
        _coord = Vector2I.Zero;
        _detachedCell = cell;
    }

    private BattleCellReadView(BattleState ownerState, Vector2I coord)
    {
        _ownerState = ownerState;
        _coord = coord;
        _detachedCell = null;
    }

    internal static BattleCellReadView ForOwner(BattleState ownerState, Vector2I coord) =>
        ownerState != null ? new BattleCellReadView(ownerState, coord) : default;

    internal static BattleCellReadView FromCellObject(BattleCellState cell) => new(cell);

    internal bool IsOwnerBound => _ownerState != null;

    private static BattleCellState ResolveCell(in BattleCellReadView view)
    {
        if (view._ownerState != null)
        {
            BattlePreviewCopyDiagnostics.RecordReadViewResolve();
            return view._ownerState.TryResolveCellReadOnly(view._coord, out BattleCellState resolved)
                ? resolved
                : null;
        }
        return view._detachedCell;
    }

    internal bool IsValid => ResolveCell(in this) != null;
    internal Vector2I Coord => ResolveCell(in this)?.coord ?? Vector2I.Zero;
    internal int CurrentHeight => ResolveCell(in this)?.current_height ?? 0;
    internal int BaseHeight => ResolveCell(in this)?.base_height ?? 0;
    internal int HeightOffset => ResolveCell(in this)?.height_offset ?? 0;
    internal Vector2I FlowDirection => ResolveCell(in this)?.flow_direction ?? Vector2I.Zero;
    internal bool Passable => ResolveCell(in this)?.passable ?? false;
    internal int MoveCost => ResolveCell(in this)?.move_cost ?? 0;
    internal StringName BaseTerrain => ResolveCell(in this)?.base_terrain ?? "";
    internal StringName OccupantUnitId => ResolveCell(in this)?.occupant_unit_id ?? "";

    internal IReadOnlyList<BattleTerrainEffectState> GetTimedTerrainEffectsReadOnly() =>
        (IReadOnlyList<BattleTerrainEffectState>)ResolveCell(in this)?.timed_terrain_effects
            ?? Array.Empty<BattleTerrainEffectState>();

    internal IReadOnlyList<StringName> GetTerrainEffectIdsReadOnly() =>
        (IReadOnlyList<StringName>)ResolveCell(in this)?.terrain_effect_ids
            ?? Array.Empty<StringName>();

    internal bool HasTerrainEffect(StringName effectId)
    {
        BattleCellState cell = ResolveCell(in this);
        if (cell == null || effectId == "")
            return false;
        if (cell.terrain_effect_ids?.Contains(effectId) == true)
            return true;
        List<BattleTerrainEffectState> timedEffects = cell.timed_terrain_effects;
        if (timedEffects == null)
            return false;
        foreach (BattleTerrainEffectState effectState in timedEffects)
        {
            if (effectState?.effect_id == effectId)
                return true;
        }
        return false;
    }
}
