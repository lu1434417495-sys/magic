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

    internal BattleUnitReadView GetUnit(StringName unitId) =>
        new(_state?.GetUnit(unitId));

    internal BattleUnitReadView GetAliveUnit(StringName unitId) =>
        new(_state?.GetAliveUnit(unitId));

    internal BattleUnitReadView GetActiveUnit() => GetAliveUnit(ActiveUnitId);

    internal BattleUnitReadView GetUnitAtCoord(BattleGridService grid, Vector2I coord) =>
        new(grid?.GetUnitAtCoord(_state, coord));

    internal BattleCellReadView GetCell(Vector2I coord) =>
        new(_state?.GetCell(coord));

    internal bool ContainsCell(Vector2I coord) =>
        _state?.ContainsCell(coord) == true;

    internal IEnumerable<BattleUnitReadView> Units()
    {
        if (_state == null)
            yield break;
        foreach (BattleUnitState unitState in _state.Units())
            yield return new BattleUnitReadView(unitState);
    }

    internal IEnumerable<BattleUnitReadView> AliveUnits()
    {
        if (_state == null)
            yield break;
        foreach (BattleUnitState unitState in _state.AliveUnits())
            yield return new BattleUnitReadView(unitState);
    }

    internal IEnumerable<BattleCellReadView> Cells()
    {
        if (_state == null)
            yield break;
        foreach (BattleCellState cellState in _state.Cells())
            yield return new BattleCellReadView(cellState);
    }
}

internal readonly partial struct BattleUnitReadView
{
    private readonly BattleUnitState _unit;

    internal BattleUnitReadView(BattleUnitState unit)
    {
        _unit = unit;
    }

    // 规则层唯一读入口：State 隐式降级为只读视图（null → IsValid=false，与 unit==null 守卫等价）。
    // 操作符必须声明在 view 侧：State 是 public，成员若暴露 internal 返回类型会编译错误。
    public static implicit operator BattleUnitReadView(BattleUnitState unit) => new(unit);

    internal bool IsValid => _unit != null;
    // A mutable rule input must be explicitly detached; no caller can recover the borrowed owner.
    internal BattleUnitState DuplicateForPreview() => _unit?.DuplicateForPreview();
    internal BattleUnitControlMode ControlModeKind => _unit?.ControlModeKind ?? BattleUnitControlMode.Unknown;
    internal SkillProgressionEligibility CurrentSkillProgressionEligibility =>
        _unit?.CurrentSkillProgressionEligibility ?? default;
    internal StringName UnitId => _unit?.unit_id ?? "";
    internal int CharacterLevel => _unit?.CharacterLevel ?? 0;
    internal double? ChallengeRating => _unit?.ChallengeRating;
    internal StringName SourceMemberId => _unit?.source_member_id ?? "";
    internal string DisplayName => _unit?.display_name ?? "";
    internal StringName FactionId => _unit?.faction_id ?? "";
    internal StringName ControlMode => _unit?.control_mode ?? "";
    internal BattleCognitionKind BaseCognitionKind =>
        _unit?.GetBaseCognitionKindTyped()
        ?? BattleCognitionKind.Unknown;
    internal BattleCognitionKind EffectiveCognitionKind =>
        _unit?.GetEffectiveCognitionKindTyped()
        ?? BattleCognitionKind.Unknown;
    internal bool MadnessTargetAnyTeam => _unit?.ai_blackboard?.madness_target_any_team == true;
    private BattleUnitGeometryReadView Geometry =>
        _unit?.GetGeometryReadViewTyped()
        ?? BattleUnitGeometryReadView.MissingOwner;
    internal Vector2I Coord => Geometry.AnchorCoord;
    internal BattleFacing Facing => _unit?.Facing ?? BattleFacing.East;
    internal Vector2I FootprintSize => Geometry.FootprintSize;
    internal int BodySize => Geometry.BodySize;
    internal StringName BodySizeCategory => Geometry.BodySizeCategory;
    private BattleUnitCombatResourceValues CombatResources =>
        _unit?.GetCombatResourcesReadViewTyped().Values ?? default;

    internal bool IsAlive => CombatResources.IsAlive;
    internal int CurrentHp => CombatResources.Hp;
    internal int CurrentShieldHp =>
        _unit?.GetShieldStateTyped().CurrentHp ?? 0;
    internal int CurrentTemporaryHp =>
        _unit?.GetTemporaryHitPointStateRawTyped().Remaining ?? 0;
    internal int TemporaryHpExpiresTu =>
        _unit?.GetTemporaryHitPointStateRawTyped().ExpiresTu ?? -1;
    internal int CurrentMp => CombatResources.Mp;
    internal int CurrentStamina => CombatResources.Stamina;
    internal int CurrentAura => CombatResources.Aura;
    internal int CurrentAp => CombatResources.Ap;
    internal int CurrentMovePoints => CombatResources.MovePoints;
    internal int MovePointCapacity => _unit?.GetMovePointCapacity() ?? 0;
    internal bool HasTakenActionThisTurn =>
        _unit?.HasTakenActionThisTurnTyped() ?? false;
    internal bool HasMovedThisTurn =>
        _unit?.HasMovedThisTurnTyped() ?? false;
    internal bool CanUseLockedMovePointsThisTurn =>
        _unit?.CanUseLockedMovePointsThisTurnTyped() ?? false;
    internal bool TurnCastingExhausted =>
        _unit?.IsTurnCastingExhaustedTyped() ?? false;
    private BattleWeaponProjectionValues WeaponProjection =>
        _unit?.GetWeaponProjectionReadViewTyped().Values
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

    internal bool OccupiesCoord(Vector2I coord) =>
        _unit != null && _unit.OccupiesCoord(coord);

    internal bool HasKnownSkillLevel(StringName skillId) =>
        _unit?.HasKnownSkillLevelTyped(skillId) == true;

    internal int GetKnownSkillLevel(StringName skillId, int fallback = 0) =>
        _unit?.GetKnownSkillLevelTyped(skillId, fallback) ?? fallback;

    internal int GetKnownSkillLockHitBonus(StringName skillId, int fallback = 0) =>
        _unit?.GetKnownSkillLockHitBonusTyped(skillId, fallback) ?? fallback;

    internal int GetCooldown(StringName skillId) =>
        _unit?.GetCooldownTyped(skillId) ?? 0;

    internal bool HasStatusEffect(StringName statusId) =>
        _unit?.HasStatusEffect(statusId) == true;

    internal bool HasCreatureTypeTag(StringName tag) =>
        _unit?.HasCreatureTypeTag(tag) == true;

    internal int GetStatusPower(StringName statusId)
    {
        BattleStatusEffectState status = _unit?.GetStatusEffect(statusId);
        return status?.power ?? 0;
    }

    internal int GetStatusStacks(StringName statusId)
    {
        BattleStatusEffectState status = _unit?.GetStatusEffect(statusId);
        return status?.stacks ?? 0;
    }

    internal int GetStatusRangeBonus(StringName statusId)
    {
        BattleStatusEffectState status = _unit?.GetStatusEffect(statusId);
        return status?.range_bonus ?? 0;
    }

    internal StringName GetStatusSourceUnitId(StringName statusId)
    {
        BattleStatusEffectState status = _unit?.GetStatusEffect(statusId);
        return status?.source_unit_id ?? "";
    }

    internal bool HasLockDodgeBonusStatus()
    {
        if (_unit == null)
            return false;
        foreach (StringName statusId in _unit.GetSortedStatusEffectIdsTyped())
        {
            BattleStatusEffectState status = _unit.GetStatusEffect(statusId);
            if (status?.lock_dodge_bonus == true)
                return true;
        }
        return false;
    }

    internal bool HasLockCritStatus()
    {
        if (_unit == null)
            return false;
        foreach (StringName statusId in _unit.GetSortedStatusEffectIdsTyped())
        {
            BattleStatusEffectState status = _unit.GetStatusEffect(statusId);
            if (status?.lock_crit == true)
                return true;
        }
        return false;
    }

    internal int GetAttackRollPenalty()
    {
        if (_unit == null)
            return 0;
        // 攻击惩罚默认跨状态累加;语义表中标记为取大的特殊来源单独进取大池
        // (池内只生效最大值),再与累加池求和。
        int additivePenalty = 0;
        int takeMaxPenalty = 0;
        foreach (StringName statusId in _unit.GetSortedStatusEffectIdsTyped())
        {
            BattleStatusEffectState status = _unit.GetStatusEffect(statusId);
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

    internal bool HasCombatResourceUnlocked(StringName resourceId) =>
        _unit != null
        && resourceId != ""
        && _unit.HasCombatResourceUnlocked(resourceId);

    internal EquipmentState DuplicateEquipmentView() =>
        _unit?.GetEquipmentView()?.DuplicateState();

    internal StringName FirstKnownActiveSkillId =>
        _unit != null
        && _unit.TryGetFirstKnownActiveSkillIdTyped(out StringName skillId)
            ? skillId
            : "";

    internal bool KnowsActiveSkill(StringName skillId) =>
        _unit?.KnowsActiveSkill(skillId) == true;

    internal bool HasAttributeValue(StringName attributeId)
    {
        AttributeSnapshot snapshot = _unit?.attribute_snapshot;
        return snapshot != null && snapshot.HasValue(attributeId);
    }

    internal int GetAttributeValue(StringName attributeId, int fallback = 0)
    {
        AttributeSnapshot snapshot = _unit?.attribute_snapshot;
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
        _unit?.HasPerBattleChargeTyped(chargeKey) == true;

    internal bool HasAtWillIdentitySkill(StringName skillId) =>
        _unit?.HasAtWillIdentitySkillTyped(skillId) == true;

    internal int GetPerBattleCharge(StringName chargeKey) =>
        _unit?.GetPerBattleChargeTyped(chargeKey) ?? 0;

    internal bool HasPerTurnCharge(StringName chargeKey) =>
        _unit?.HasPerTurnChargeTyped(chargeKey) == true;

    internal int GetPerTurnCharge(StringName chargeKey) =>
        _unit?.GetPerTurnChargeTyped(chargeKey) ?? 0;

    internal bool HasMovementTag(StringName tag) =>
        _unit?.HasMovementTag(tag) == true;

    // 零拷贝：读取写入口已经维护好的稳定投影；read view 不归一化或替换引用。
    internal IReadOnlyList<Vector2I> GetOccupiedCoords() =>
        Geometry.OccupiedCoords;

    internal IReadOnlyList<Vector2I> GetTargetCoords(Vector2I anchorCoord)
    {
        var result = new List<Vector2I>();
        Vector2I size = FootprintSize;
        if (size == Vector2I.Zero)
            size = BattleUnitState.GetFootprintSizeForBodySize(BodySize);
        size = new Vector2I(Mathf.Max(size.X, 1), Mathf.Max(size.Y, 1));
        for (int y = 0; y < size.Y; y++)
        {
            for (int x = 0; x < size.X; x++)
                result.Add(anchorCoord + new Vector2I(x, y));
        }
        return result;
    }

    internal BattleMovementTagReadView GetMovementTags() =>
        _unit == null
            ? new BattleMovementTagReadView(null)
            : _unit.GetMovementTagsReadViewTyped().Tags;

    internal IReadOnlyList<StringName> GetSortedStatusEffectIds() =>
        (IReadOnlyList<StringName>)_unit?.GetSortedStatusEffectIdsTyped()
            ?? System.Array.Empty<StringName>();

    internal BattleStatusReadView GetStatus(StringName statusId) =>
        new(_unit?.GetStatusEffect(statusId));

    internal IEnumerable<BattleStatusReadView> StatusEffects()
    {
        if (_unit == null)
            yield break;
        foreach (BattleStatusEffectState statusState in _unit.GetStatusEffectsTyped())
            yield return new BattleStatusReadView(statusState);
    }

    internal int GetStatusMoveCostDelta()
    {
        if (_unit == null)
            return 0;
        int totalDelta = 0;
        foreach (StringName statusId in _unit.GetSortedStatusEffectIdsTyped())
            totalDelta += BattleStatusSemanticTable.GetMoveCostDelta(_unit.GetStatusEffect(statusId));
        return Mathf.Max(totalDelta, 0);
    }

    internal BattleWeaponDamageDiceReadData CurrentWeaponDamageDice() =>
        BattleWeaponDamageDiceReadData.FromUnit(_unit);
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
    private readonly BattleStatusEffectState _status;

    internal BattleStatusReadView(BattleStatusEffectState status)
    {
        _status = status;
    }

    internal bool IsValid => _status != null;
    internal StringName StatusId => _status?.status_id ?? "";
    internal StringName SourceUnitId => _status?.source_unit_id ?? "";
    internal string DisplayLabel => _status?.display_label ?? "";
    internal int Stacks => _status?.stacks ?? 0;
    internal bool CountsAsDebuffOverride => _status?.counts_as_debuff_override ?? false;
    internal bool CountsAsDebuff => _status?.counts_as_debuff ?? false;
    internal int MainSkillLockOtherDebuffCount =>
        _status?.main_skill_lock_other_debuff_count ?? 0;
    internal bool LockCounterattack => _status?.lock_counterattack ?? false;
    internal bool LockGuard => _status?.lock_guard ?? false;
    internal bool LockFacing => _status?.lock_facing ?? false;
    internal bool ConsumeAfterNormalTurn => _status?.consume_after_normal_turn ?? false;
    internal bool SkipTurn => _status?.skip_turn ?? false;
    internal bool ForcedMoveImmune => _status?.forced_move_immune ?? false;
    internal int Power => _status?.power ?? 0;
    internal int RangeBonus => _status?.range_bonus ?? 0;
    internal int AttackRollBonus => _status?.attack_roll_bonus ?? 0;
    internal int ArmorClassBonusPerStack =>
        _status?.armor_class_bonus_per_stack ?? 0;
    internal StringName ComboAttackBonusStatusId =>
        _status?.combo_attack_bonus_status_id ?? "";
    internal int ComboAttackBonusStackDivisor =>
        _status?.combo_attack_bonus_stack_divisor ?? 0;
    internal bool AttackRollAdvantage => _status?.attack_roll_advantage ?? false;
    internal bool IncomingAttackRollDisadvantage => _status?.incoming_attack_roll_disadvantage ?? false;
    internal int DurationTu => _status?.duration ?? 0;
    internal int SourceBoundAttackRollPenalty =>
        _status?.source_bound_attack_roll_penalty ?? 0;
    internal int SourceBoundAttackRollPenaltyMinStacks =>
        _status?.source_bound_attack_roll_penalty_min_stacks ?? 1;
    internal int SourceBoundIncomingAttackRollBonusPerStack =>
        _status?.source_bound_incoming_attack_roll_bonus_per_stack ?? 0;
    internal int SourceBoundIncomingAttackRollBonusMinStacks =>
        _status?.source_bound_incoming_attack_roll_bonus_min_stacks ?? 1;
}

internal readonly struct BattleCellReadView
{
    private readonly BattleCellState _cell;

    internal BattleCellReadView(BattleCellState cell)
    {
        _cell = cell;
    }

    internal bool IsValid => _cell != null;
    internal Vector2I Coord => _cell?.coord ?? Vector2I.Zero;
    internal int CurrentHeight => _cell?.current_height ?? 0;
    internal bool Passable => _cell?.passable ?? false;
    internal int MoveCost => _cell?.move_cost ?? 0;
    internal StringName BaseTerrain => _cell?.base_terrain ?? "";
    internal StringName OccupantUnitId => _cell?.occupant_unit_id ?? "";

    internal bool HasTerrainEffect(StringName effectId)
    {
        if (_cell == null || effectId == "")
            return false;
        if (_cell.terrain_effect_ids?.Contains(effectId) == true)
            return true;
        foreach (
            BattleTerrainEffectState effectState in _cell.timed_terrain_effects
                ?? new List<BattleTerrainEffectState>()
        )
        {
            if (effectState?.effect_id == effectId)
                return true;
        }
        return false;
    }
}
