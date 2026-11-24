using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleHudUnitProjector
{
    private const int QueueEntryLimit = 7;

    private readonly record struct PortraitData(
        string PortraitKey,
        string Glyph,
        Color PrimaryColor,
        Color SecondaryColor,
        Color EdgeColor
    );

    private readonly record struct PortraitPalette(
        Color PrimaryColor,
        Color SecondaryColor,
        Color EdgeColor
    );

    private readonly HashSet<StringName> _queueReadyLookup = new();

    internal void Clear() => _queueReadyLookup.Clear();

    internal static string BuildHeaderSubtitle(
        BattleState battleState,
        BattleUnitState activeUnit
    ) =>
        $"阶段 {BattleHudFormatting.FormatPhase(battleState.phase)}  |  友军 {battleState.ally_unit_ids.Count}  |  敌军 {battleState.enemy_unit_ids.Count}  |  当前 {BattleHudFormatting.FormatUnitName(activeUnit, "无")}";

    internal static BattleHudRoundBadgeSnapshot BuildRoundBadge(BattleState battleState)
    {
        if (battleState.timeline == null)
            return new BattleHudRoundBadgeSnapshot("TU --", "就绪 0");
        return new BattleHudRoundBadgeSnapshot(
            $"TU {battleState.timeline.current_tu}",
            $"就绪 {battleState.timeline.ready_unit_ids.Count}"
        );
    }

    internal static StringName ResolveUnitSpriteAssetId(BattleUnitState unit)
    {
        if (unit == null)
            return "";
        if (unit.battle_sprite_asset_id != "" || unit.source_member_id == "")
            return unit.battle_sprite_asset_id;
        BattleWeaponProjectionValues weapon = unit.GetWeaponProjectionReadViewTyped().Values;
        if (weapon.ProfileTypeId == "greatsword")
            return "battle.unit.player.greatsword_warrior";
        StringName family = weapon.Family;
        if (family == "bow" || family == "crossbow")
            return "battle.unit.player.archer";
        if (family == "staff")
            return "battle.unit.player.mage";
        return "battle.unit.player.warrior";
    }

    internal IReadOnlyList<BattleHudQueueEntrySnapshot> BuildQueueEntries(
        IBattleHudContext context,
        BattleState battleState
    )
    {
        var queueEntries = new List<BattleHudQueueEntrySnapshot>();
        if (battleState == null)
            return queueEntries;

        _queueReadyLookup.Clear();
        if (battleState.timeline != null)
        {
            foreach (StringName unitId in battleState.timeline.ready_unit_ids)
                _queueReadyLookup.Add(unitId);
        }

        var orderedIds = new List<StringName>();
        var seenIds = new HashSet<StringName>();
        if (BattleHudFormatting.IsLivingUnit(battleState, battleState.active_unit_id))
        {
            orderedIds.Add(battleState.active_unit_id);
            seenIds.Add(battleState.active_unit_id);
        }

        if (battleState.timeline != null)
        {
            foreach (StringName readyUnitId in battleState.timeline.ready_unit_ids)
            {
                if (
                    seenIds.Contains(readyUnitId)
                    || !BattleHudFormatting.IsLivingUnit(battleState, readyUnitId)
                )
                    continue;
                orderedIds.Add(readyUnitId);
                seenIds.Add(readyUnitId);
            }
        }

        var remainingUnits = new List<BattleUnitState>();
        foreach (BattleUnitState unitState in battleState.Units())
        {
            if (
                unitState == null
                || !unitState.IsAlive()
                || seenIds.Contains(unitState.unit_id)
            )
                continue;
            remainingUnits.Add(unitState);
        }
        remainingUnits.Sort(CompareQueueCandidates);

        foreach (BattleUnitState unitState in remainingUnits)
            orderedIds.Add(unitState.unit_id);

        orderedIds.RemoveAll(
            id =>
                !BattleObservationRules.IsKnownToPlayer(
                    battleState,
                    BattleHudFormatting.GetUnit(battleState, id)
                )
        );
        int totalEntries = Mathf.Min(orderedIds.Count, QueueEntryLimit);
        for (int index = 0; index < totalEntries; index++)
        {
            StringName unitId = orderedIds[index];
            BattleUnitState unitState = BattleHudFormatting.GetUnit(battleState, unitId);
            if (unitState == null)
                continue;
            PortraitData portraitData = BuildPortraitData(context, unitState, battleState);
            BattleUnitCombatResourceValues combatResources =
                unitState.GetCombatResourcesReadViewTyped().Values;
            int hpMax = BattleHudFormatting.GetSnapshotValue(unitState, "hp_max", 1);
            int apMax = Mathf.Max(
                BattleHudFormatting.GetSnapshotValue(
                    unitState,
                    "action_points",
                    Mathf.Max(combatResources.Ap, 1)
                ),
                1
            );
            int moveMax = unitState.GetMovePointCapacity();
            (int shieldCurrent, int shieldMax, _) = ReadActiveShield(unitState);
            string moveText = $"移动 {combatResources.MovePoints}/{moveMax}";
            queueEntries.Add(
                new BattleHudQueueEntrySnapshot
                {
                    SlotIndex = index + 1,
                    UnitId = unitId,
                    Coord = unitState.GetAnchorCoord(),
                    Name = BattleHudFormatting.FormatUnitName(unitState, "单位"),
                    Glyph = portraitData.Glyph,
                    PortraitKey = portraitData.PortraitKey,
                    SpriteAssetId = ResolveUnitSpriteAssetId(unitState),
                    PrimaryColor = portraitData.PrimaryColor,
                    SecondaryColor = portraitData.SecondaryColor,
                    EdgeColor = portraitData.EdgeColor,
                    HpRatio = BattleHudFormatting.GetRatio(combatResources.Hp, hpMax),
                    HpText = $"HP {combatResources.Hp}/{hpMax}",
                    ShieldCurrent = shieldCurrent,
                    ShieldMax = shieldMax,
                    ApCurrent = combatResources.Ap,
                    ApMax = apMax,
                    MoveCurrent = combatResources.MovePoints,
                    MoveMax = moveMax,
                    ApText = $"AP {combatResources.Ap}/{apMax} · {moveText}",
                    MoveText = moveText,
                    IsActive = unitId == battleState.active_unit_id,
                    IsReady = _queueReadyLookup.Contains(unitId),
                    IsEnemy = battleState.enemy_unit_ids.Contains(unitId),
                }
            );
        }

        if (orderedIds.Count > QueueEntryLimit)
        {
            queueEntries.Add(
                BattleHudQueueEntrySnapshot.Overflow($"+{orderedIds.Count - QueueEntryLimit}")
            );
        }
        return queueEntries.AsReadOnly();
    }

    internal static IReadOnlyList<BattleHudAllyOverviewEntrySnapshot> BuildAllyOverviewEntries(
        IBattleHudContext context,
        BattleState battleState
    )
    {
        var entries = new List<BattleHudAllyOverviewEntrySnapshot>();
        if (battleState == null)
            return entries.AsReadOnly();

        var readyLookup = new HashSet<StringName>();
        if (battleState.timeline?.ready_unit_ids != null)
        {
            foreach (StringName readyId in battleState.timeline.ready_unit_ids)
                readyLookup.Add(readyId);
        }

        var seenIds = new HashSet<StringName>();
        foreach (StringName unitId in battleState.ally_unit_ids)
        {
            if (BattleHudFormatting.IsEmpty(unitId) || !seenIds.Add(unitId))
                continue;
            BattleUnitState unitState = BattleHudFormatting.GetUnit(battleState, unitId);
            if (unitState == null)
                continue;
            PortraitData portraitData = BuildPortraitData(context, unitState, battleState);
            BattleUnitCombatResourceValues combatResources =
                unitState.GetCombatResourcesReadViewTyped().Values;
            int hpMax = Mathf.Max(
                BattleHudFormatting.GetSnapshotValue(
                    unitState,
                    "hp_max",
                    Mathf.Max(combatResources.Hp, 1)
                ),
                1
            );
            int apMax = Mathf.Max(
                BattleHudFormatting.GetSnapshotValue(
                    unitState,
                    "action_points",
                    Mathf.Max(combatResources.Ap, 1)
                ),
                1
            );
            int moveMax = unitState.GetMovePointCapacity();
            (int shieldCurrent, int shieldMax, _) = ReadActiveShield(unitState);
            bool isAlive = unitState.IsAlive();
            bool isActive = isAlive && unitId == battleState.active_unit_id;
            bool isReady = isAlive && readyLookup.Contains(unitId);
            entries.Add(
                new BattleHudAllyOverviewEntrySnapshot(
                    UnitId: unitId,
                    Name: BattleHudFormatting.FormatUnitName(unitState, "友军"),
                    Glyph: portraitData.Glyph,
                    PortraitKey: portraitData.PortraitKey,
                    Coord: unitState.GetAnchorCoord(),
                    HpCurrent: Math.Max(combatResources.Hp, 0),
                    HpMax: hpMax,
                    ShieldCurrent: shieldCurrent,
                    ShieldMax: shieldMax,
                    ApCurrent: Math.Max(combatResources.Ap, 0),
                    ApMax: apMax,
                    MoveCurrent: Math.Max(combatResources.MovePoints, 0),
                    MoveMax: moveMax,
                    IsAlive: isAlive,
                    IsActive: isActive,
                    IsReady: isReady,
                    StatusSummary: BuildCompactAllyStatusSummary(context, unitState, battleState),
                    PrimaryColor: portraitData.PrimaryColor,
                    EdgeColor: portraitData.EdgeColor,
                    SpriteAssetId: ResolveUnitSpriteAssetId(unitState)
                )
            );
        }
        return entries.AsReadOnly();
    }

    internal static BattleHudFocusUnitSnapshot BuildFocusUnitSnapshot(
        IBattleHudContext context,
        BattleUnitState unitState,
        BattleState battleState
    )
    {
        if (unitState == null)
        {
            return new BattleHudFocusUnitSnapshot(
                "待命",
                "未选中单位",
                BuildResourceInfo(null),
                "?",
                "",
                new Color(0.42f, 0.3f, 0.22f, 1.0f),
                new Color(0.16f, 0.1f, 0.07f, 1.0f),
                new Color(0.88f, 0.72f, 0.48f, 1.0f),
                0,
                1,
                0,
                1,
                0,
                1,
                0,
                1,
                0,
                1,
                0,
                BattleUnitState.DefaultMovePointsPerTurn,
                BattleHudReactionBudgetSnapshot.Hidden
            );
        }

        PortraitData portraitData = BuildPortraitData(context, unitState, battleState);
        BattleUnitCombatResourceValues combatResources =
            unitState.GetCombatResourcesReadViewTyped().Values;
        int hpMax = BattleHudFormatting.GetSnapshotValue(
            unitState,
            "hp_max",
            Mathf.Max(combatResources.Hp, 1)
        );
        int mpMax = BattleHudFormatting.GetSnapshotValue(
            unitState,
            "mp_max",
            Mathf.Max(combatResources.Mp, 0)
        );
        int staminaMax = BattleHudFormatting.GetSnapshotValue(
            unitState,
            "stamina_max",
            Mathf.Max(combatResources.Stamina, 0)
        );
        int auraMax = BattleHudFormatting.GetSnapshotValue(
            unitState,
            "aura_max",
            Mathf.Max(combatResources.Aura, 0)
        );
        int apMax = BattleHudFormatting.GetSnapshotValue(
            unitState,
            "action_points",
            Mathf.Max(combatResources.Ap, 1)
        );
        int moveMax = unitState.GetMovePointCapacity();
        (int shieldCurrent, int shieldMax, int shieldRemainingTu) = ReadActiveShield(unitState);
        string shieldSummaryText = shieldCurrent > 0
            ? $"护盾 {shieldCurrent}/{Mathf.Max(shieldMax, shieldCurrent)}（剩 {shieldRemainingTu} TU）"
            : "";
        BattlePendingCastState pendingCast = unitState.pending_cast;
        bool hasPendingCast = unitState.IsCasting() && pendingCast != null;
        string pendingCastName = hasPendingCast
            ? ResolveSkillDisplayName(context, pendingCast.SkillId)
            : "";
        int pendingCastRemainingTu = hasPendingCast
            ? Math.Max(pendingCast.RemainingCastProgress, 0)
            : 0;
        bool canCancelPendingCast =
            hasPendingCast
            && BattleHudFormatting.IsManualUnitActing(battleState, unitState);
        return new BattleHudFocusUnitSnapshot(
            BattleHudFormatting.FormatUnitName(unitState, "单位"),
            BuildFocusRoleText(unitState, battleState),
            BuildResourceInfo(unitState),
            portraitData.Glyph,
            portraitData.PortraitKey,
            portraitData.PrimaryColor,
            portraitData.SecondaryColor,
            portraitData.EdgeColor,
            combatResources.Hp,
            Mathf.Max(hpMax, 1),
            combatResources.Mp,
            Mathf.Max(mpMax, 1),
            combatResources.Stamina,
            Mathf.Max(staminaMax, 1),
            combatResources.Aura,
            Mathf.Max(auraMax, 1),
            combatResources.Ap,
            Mathf.Max(apMax, 1),
            combatResources.MovePoints,
            moveMax,
            BuildReactionBudgetSnapshot(unitState),
            BattleHudStatusEffectProjector.BuildStatusEffectSnapshotsWithPredetermined(
                context,
                unitState,
                battleState
            ),
            ShieldCurrent: shieldCurrent,
            ShieldMax: shieldMax,
            ShieldRemainingTu: shieldCurrent > 0 ? shieldRemainingTu : -1,
            ShieldSummaryText: shieldSummaryText,
            HasPendingCast: hasPendingCast,
            PendingCastName: pendingCastName,
            PendingCastRemainingTu: pendingCastRemainingTu,
            CanCancelPendingCast: canCancelPendingCast,
            UnitId: unitState.unit_id,
            Coord: unitState.GetAnchorCoord(),
            SpriteAssetId: ResolveUnitSpriteAssetId(unitState)
        );
    }

    internal static BattleHoverTargetUnitSnapshot BuildHoverTargetUnitSnapshot(
        IBattleHudContext context,
        BattleUnitState unitState,
        BattleState battleState
    )
    {
        if (unitState == null)
            return null;

        PortraitData portraitData = BuildPortraitData(context, unitState, battleState);
        BattleUnitCombatResourceValues combatResources =
            unitState.GetCombatResourcesReadViewTyped().Values;
        int hpMax = BattleHudFormatting.GetSnapshotValue(
            unitState,
            "hp_max",
            Mathf.Max(combatResources.Hp, 1)
        );
        int mpMax = BattleHudFormatting.GetSnapshotValue(
            unitState,
            "mp_max",
            Mathf.Max(combatResources.Mp, 0)
        );
        int staminaMax = BattleHudFormatting.GetSnapshotValue(
            unitState,
            "stamina_max",
            Mathf.Max(combatResources.Stamina, 0)
        );
        int auraMax = BattleHudFormatting.GetSnapshotValue(
            unitState,
            "aura_max",
            Mathf.Max(combatResources.Aura, 0)
        );
        int apMax = BattleHudFormatting.GetSnapshotValue(
            unitState,
            "action_points",
            Mathf.Max(combatResources.Ap, 1)
        );
        bool isEnemy =
            battleState != null && battleState.enemy_unit_ids.Contains(unitState.unit_id);
        bool isSelf = battleState != null && unitState.unit_id == battleState.active_unit_id;
        var unitReadView = new BattleUnitReadView(unitState);
        int currentTu = battleState?.timeline?.current_tu ?? 0;
        int temporaryHpRemainingTu = unitReadView.TemporaryHpExpiresTu < 0
            ? -1
            : Math.Max(unitReadView.TemporaryHpExpiresTu - currentTu, 0);
        int temporaryHpCurrent = temporaryHpRemainingTu > 0
            ? Math.Max(unitReadView.CurrentTemporaryHp, 0)
            : 0;
        (int shieldCurrent, int shieldMax, int shieldRemainingTu) = ReadActiveShield(unitState);
        int armorClass = BattleHudFormatting.GetSnapshotValue(
            unitState,
            AttributeService.ToStringName(AttributeIdKind.ArmorClass),
            0
        );
        IReadOnlyList<BattleHudStatusEffectSnapshot> statusEffects =
            BattleHudStatusEffectProjector.BuildHoverStatusEffectSnapshots(
                context,
                unitState,
                battleState
            );
        var concealmentText = new List<string>();
        foreach (var status in statusEffects)
            if (status.StatusId.StartsWith("observation::", StringComparison.Ordinal))
                concealmentText.Add(status.TooltipText);
        IReadOnlyList<Vector2I> threatRangeCoords =
            isEnemy && unitState.IsAlive() && battleState != null
                ? ComputeEnemyThreatRangeCoords(context, unitState, battleState)
                : Array.Empty<Vector2I>();
        return new BattleHoverTargetUnitSnapshot(
            UnitId: unitState.unit_id,
            Name: BattleHudFormatting.FormatUnitName(unitState, "单位"),
            Glyph: portraitData.Glyph,
            PortraitKey: portraitData.PortraitKey,
            PrimaryColor: portraitData.PrimaryColor,
            EdgeColor: portraitData.EdgeColor,
            HpCurrent: combatResources.Hp,
            HpMax: Mathf.Max(hpMax, 1),
            TemporaryHpCurrent: temporaryHpCurrent,
            TemporaryHpRemainingTu: temporaryHpCurrent > 0 ? temporaryHpRemainingTu : -1,
            ShieldCurrent: shieldCurrent,
            ShieldMax: shieldMax,
            ShieldRemainingTu: shieldCurrent > 0 ? shieldRemainingTu : -1,
            ArmorClass: armorClass,
            CombatStatsText: BuildHoverCombatStatsText(unitState, armorClass),
            ResistancesText: BuildUnitResistancesText(unitState),
            ThreatRangeCoords: threatRangeCoords,
            MpCurrent: combatResources.Mp,
            MpMax: Mathf.Max(mpMax, 1),
            MpVisible: IsResourceUnlocked(
                unitState,
                CombatResourceIds.ToStringName(CombatResourceIdKind.Mp)
            ),
            StaminaCurrent: combatResources.Stamina,
            StaminaMax: Mathf.Max(staminaMax, 1),
            AuraCurrent: combatResources.Aura,
            AuraMax: Mathf.Max(auraMax, 1),
            AuraVisible: IsResourceUnlocked(
                unitState,
                CombatResourceIds.ToStringName(CombatResourceIdKind.Aura)
            ),
            ApCurrent: combatResources.Ap,
            ApMax: Mathf.Max(apMax, 1),
            IsEnemy: isEnemy,
            IsSelf: isSelf,
            StatusEffects: statusEffects,
            Resources: BuildResourceInfo(unitState),
            AttributesText: BuildHoverAttributesText(unitState)
                + (concealmentText.Count == 0 ? "" : "\n" + string.Join("\n", concealmentText)),
            SpriteAssetId: ResolveUnitSpriteAssetId(unitState)
        );
    }

    internal static (int Current, int Max, int RemainingTu) ReadActiveShield(
        BattleUnitState unitState
    )
    {
        if (unitState == null)
            return (0, 0, -1);
        BattleUnitShieldSnapshot shield = unitState.GetShieldStateTyped();
        if (shield.CurrentHp <= 0 || shield.MaxHp <= 0 || shield.Duration <= 0)
            return (0, 0, -1);
        return (shield.CurrentHp, Math.Max(shield.MaxHp, shield.CurrentHp), shield.Duration);
    }

    internal static string BuildHoverCombatStatsText(BattleUnitState unit, int armorClass)
    {
        if (unit == null)
            return "";
        var topParts = new List<string>();
        if (armorClass > 0 || unit.attribute_snapshot?.HasValue(AttributeService.ToStringName(AttributeIdKind.ArmorClass)) == true)
            topParts.Add($"AC {armorClass}");

        int bab = BattleHudFormatting.GetSnapshotValue(unit, AttributeService.BASE_ATTACK_BONUS, 0);
        int attackBonus = BattleHudFormatting.GetSnapshotValue(unit, AttributeService.ATTACK_BONUS, 0);
        int totalHitBonus = bab + attackBonus;
        if (
            totalHitBonus != 0
            || unit.attribute_snapshot?.HasValue(AttributeService.BASE_ATTACK_BONUS) == true
            || unit.attribute_snapshot?.HasValue(AttributeService.ATTACK_BONUS) == true
        )
        {
            topParts.Add($"命中 {FormatSigned(totalHitBonus)}");
        }

        string weaponSummary = FormatWeaponSummary(unit);
        if (!string.IsNullOrEmpty(weaponSummary))
            topParts.Add($"武器 {weaponSummary}");

        var lines = new List<string>();
        if (topParts.Count > 0)
            lines.Add(string.Join(" · ", topParts));

        string savesLine = BuildCompactSavesLine(unit);
        if (!string.IsNullOrEmpty(savesLine))
            lines.Add(savesLine);

        return string.Join("\n", lines);
    }

    internal static string FormatWeaponSummary(BattleUnitState unit)
    {
        if (unit == null)
            return "";
        BattleWeaponProjectionValues weapon = unit.GetWeaponProjectionReadViewTyped().Values;
        int range = weapon.AttackRange > 0
            ? weapon.AttackRange
            : BattleRangeService.GetWeaponAttackRange(unit);
        BattleWeaponDiceValues dice = weapon.ActiveDice;
        if (range <= 0 && !dice.HasUsableDice)
            return "";

        var parts = new List<string>();
        if (range > 0)
            parts.Add($"射程{range}格");
        if (dice.HasUsableDice)
        {
            string diceText = dice.FlatBonus > 0
                ? $"{dice.DiceCount}d{dice.DiceSides}+{dice.FlatBonus}"
                : dice.FlatBonus < 0
                    ? $"{dice.DiceCount}d{dice.DiceSides}{dice.FlatBonus}"
                    : $"{dice.DiceCount}d{dice.DiceSides}";
            string tagLabel = !BattleHudFormatting.IsEmpty(weapon.PhysicalDamageTag)
                ? FormatDamageTagLabel(weapon.PhysicalDamageTag)
                : "";
            parts.Add(string.IsNullOrEmpty(tagLabel) ? diceText : $"{diceText} {tagLabel}");
        }
        return string.Join(" ", parts);
    }

    internal static string BuildUnitResistancesText(BattleUnitState unit)
    {
        if (unit == null)
            return "";

        var immuneTags = new List<string>();
        var resistTags = new List<string>();
        var vulnerableTags = new List<string>();
        var seenImmune = new HashSet<string>(StringComparer.Ordinal);
        var seenResist = new HashSet<string>(StringComparer.Ordinal);
        var seenVulnerable = new HashSet<string>(StringComparer.Ordinal);

        void CollectDamageTier(StringName tag, StringName tier)
        {
            if (BattleHudFormatting.IsEmpty(tag) || BattleHudFormatting.IsEmpty(tier))
                return;
            string label = FormatDamageTagLabel(tag);
            if (string.IsNullOrEmpty(label))
                return;
            switch (DamageTagContentRules.ToMitigationTierKind(tier))
            {
                case DamageMitigationTierKind.Immune:
                    if (seenImmune.Add(label))
                        immuneTags.Add(label);
                    break;
                case DamageMitigationTierKind.Half:
                    if (!seenImmune.Contains(label) && seenResist.Add(label))
                        resistTags.Add(label);
                    break;
                case DamageMitigationTierKind.Double:
                    if (!seenImmune.Contains(label) && seenVulnerable.Add(label))
                        vulnerableTags.Add(label);
                    break;
            }
        }

        BattleUnitDamageResistanceReadView resistanceView = unit.GetDamageResistancesReadViewTyped();
        if (resistanceView.OwnerPresent && resistanceView.Resistances.Count > 0)
        {
            var enumerator = resistanceView.Resistances.GetEnumerator();
            while (enumerator.MoveNext())
                CollectDamageTier(enumerator.Current.Key, enumerator.Current.Value);
        }

        var saveImmuneTags = new List<string>();
        var seenSaveImmune = new HashSet<string>(StringComparer.Ordinal);
        BattleUnitSaveModifierReadView saveView = unit.GetSaveModifiersReadViewTyped();
        if (saveView.OwnerPresent)
        {
            foreach (StringName tag in saveView.ImmunityTags)
            {
                string label = FormatSaveTagLabel(tag);
                if (!string.IsNullOrEmpty(label) && seenSaveImmune.Add(label))
                    saveImmuneTags.Add(label);
            }
        }

        foreach (BattleStatusEffectState status in unit.GetStatusEffectsTyped())
        {
            if (status == null || status.IsEmpty())
                continue;
            if (!BattleHudFormatting.IsEmpty(status.mitigation_tier))
            {
                if (!BattleHudFormatting.IsEmpty(status.damage_tag))
                    CollectDamageTier(status.damage_tag, status.mitigation_tier);
                foreach (StringName tag in status.damage_tags ?? (IList<StringName>)Array.Empty<StringName>())
                    CollectDamageTier(tag, status.mitigation_tier);
            }
            foreach (StringName tag in status.save_immunity_tags ?? (IList<StringName>)Array.Empty<StringName>())
            {
                string label = FormatSaveTagLabel(tag);
                if (!string.IsNullOrEmpty(label) && seenSaveImmune.Add(label))
                    saveImmuneTags.Add(label);
            }
        }

        var groups = new List<string>();
        if (immuneTags.Count > 0)
            groups.Add($"免疫：{string.Join("、", immuneTags)}");
        if (resistTags.Count > 0)
            groups.Add($"抗性：{string.Join("、", resistTags)}");
        if (vulnerableTags.Count > 0)
            groups.Add($"弱点：{string.Join("、", vulnerableTags)}");
        if (saveImmuneTags.Count > 0)
            groups.Add($"豁免免疫：{string.Join("、", saveImmuneTags)}");
        return string.Join(" · ", groups);
    }

    internal static string FormatDamageTagLabel(StringName damageTag) =>
        BattleHudFormatting.FormatDamageTag(damageTag);

    internal static string FormatSaveTagLabel(StringName saveTag) =>
        BattleHudFormatting.FormatSaveTag(saveTag);

    internal static int ComputeUnitAbilitySaveModifier(
        BattleUnitState unit,
        UnitBaseAttributeKind abilityKind
    )
    {
        if (unit == null)
            return 0;
        StringName abilityId = UnitBaseAttributes.ToStringName(abilityKind);
        StringName modifierId = AttributeSnapshot.GetBaseAttributeModifierId(abilityId);
        int baseMod = 0;
        if (unit.attribute_snapshot != null)
        {
            if (unit.attribute_snapshot.HasValue(modifierId))
                baseMod = unit.attribute_snapshot.GetValue(modifierId);
            else if (unit.attribute_snapshot.HasValue(abilityId))
                baseMod = AttributeSnapshot.CalculateScoreModifier(
                    unit.attribute_snapshot.GetValue(abilityId)
                );
        }
        int abilityBonus = unit.GetSaveBonusByAbilityTyped(abilityId, 0);
        int statusFlatBonus = 0;
        foreach (BattleStatusEffectState status in unit.GetStatusEffectsTyped())
        {
            if (status != null && !status.IsEmpty())
                statusFlatBonus += status.save_bonus;
        }
        return baseMod + abilityBonus + statusFlatBonus;
    }

    private static string BuildCompactSavesLine(BattleUnitState unit)
    {
        if (unit?.attribute_snapshot == null)
            return "";
        var parts = new List<string>();
        foreach (
            (UnitBaseAttributeKind kind, string shortLabel) in new[]
            {
                (UnitBaseAttributeKind.Strength, "力"),
                (UnitBaseAttributeKind.Agility, "敏"),
                (UnitBaseAttributeKind.Constitution, "体"),
                (UnitBaseAttributeKind.Perception, "感"),
                (UnitBaseAttributeKind.Intelligence, "智"),
                (UnitBaseAttributeKind.Willpower, "意"),
            }
        )
        {
            StringName abilityId = UnitBaseAttributes.ToStringName(kind);
            StringName modifierId = AttributeSnapshot.GetBaseAttributeModifierId(abilityId);
            if (
                !unit.attribute_snapshot.HasValue(abilityId)
                && !unit.attribute_snapshot.HasValue(modifierId)
                && unit.GetSaveBonusByAbilityTyped(abilityId, 0) == 0
            )
            {
                continue;
            }
            int saveMod = ComputeUnitAbilitySaveModifier(unit, kind);
            parts.Add($"{shortLabel}{FormatSigned(saveMod)}");
        }
        return parts.Count > 0 ? $"豁免 {string.Join(" ", parts)}" : "";
    }

    private static IReadOnlyList<Vector2I> ComputeEnemyThreatRangeCoords(
        IBattleHudContext context,
        BattleUnitState enemyUnit,
        BattleState battleState
    )
    {
        if (enemyUnit == null || battleState == null || !enemyUnit.IsAlive())
            return Array.Empty<Vector2I>();
        Vector2I anchor = enemyUnit.GetAnchorCoord();
        if (!battleState.ContainsCell(anchor))
            return Array.Empty<Vector2I>();

        int attackRange = ResolveEnemyMaxOffensiveRange(context, enemyUnit);
        int moveBudget = ResolveEnemyThreatMoveBudget(enemyUnit, battleState);
        if (moveBudget <= 0 && attackRange <= 0)
            return Array.Empty<Vector2I>();

        IReadOnlyList<Vector2I> reachableAnchors;
        using (var grid = new BattleGridService())
        using (var movementQuery = new BattleMovementQueryService())
        {
            movementQuery.Setup(
                1L,
                battleState,
                grid,
                (_, _, toCoord) => Math.Max(battleState.GetCell(toCoord)?.move_cost ?? 1, 1)
            );
            MovementReachabilityResult reach = movementQuery.CollectReachableAnchors(
                enemyUnit.unit_id,
                anchor,
                moveBudget,
                overlay: null,
                options: BattleMovementQueryService.MovementQueryOptions.ForPathSearchBudget(
                    maxCandidateCount: 0,
                    includeOrigin: true,
                    preferProgress: false
                )
            );
            reachableAnchors = reach.Ok && reach.Coords.Count > 0
                ? reach.Coords
                : new[] { anchor };
        }

        Vector2I footprintSize = enemyUnit.GetFootprintSize();
        int fpX = Math.Max(footprintSize.X, 1);
        int fpY = Math.Max(footprintSize.Y, 1);
        var threatSet = new HashSet<Vector2I>();
        if (attackRange <= 0)
        {
            foreach (Vector2I reachableAnchor in reachableAnchors)
            {
                if (battleState.ContainsCell(reachableAnchor))
                    threatSet.Add(reachableAnchor);
            }
        }
        else
        {
            int clampedRange = Math.Min(attackRange, 20);
            foreach (Vector2I reachableAnchor in reachableAnchors)
            {
                for (int fy = 0; fy < fpY; fy++)
                {
                    for (int fx = 0; fx < fpX; fx++)
                    {
                        Vector2I origin = reachableAnchor + new Vector2I(fx, fy);
                        for (int dy = -clampedRange; dy <= clampedRange; dy++)
                        {
                            int maxDx = clampedRange - Math.Abs(dy);
                            for (int dx = -maxDx; dx <= maxDx; dx++)
                            {
                                Vector2I candidate = new(origin.X + dx, origin.Y + dy);
                                if (battleState.ContainsCell(candidate))
                                    threatSet.Add(candidate);
                            }
                        }
                    }
                }
            }
        }

        var result = new List<Vector2I>(threatSet);
        result.Sort((a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));
        return result.AsReadOnly();
    }

    private static int ResolveEnemyThreatMoveBudget(
        BattleUnitState enemyUnit,
        BattleState battleState
    )
    {
        if (BattleStatusSemanticTable.HasSkipTurnControl(enemyUnit))
            return 0;
        if (
            battleState.active_unit_id == enemyUnit.unit_id
            && enemyUnit.GetCurrentMovePoints() > 0
        )
            return enemyUnit.GetCurrentMovePoints();
        return Math.Max(enemyUnit.GetMovePointCapacity(), 0);
    }

    private static int ResolveEnemyMaxOffensiveRange(
        IBattleHudContext context,
        BattleUnitState enemyUnit
    )
    {
        int maxRange = Math.Max(BattleRangeService.GetWeaponAttackRange(enemyUnit), 0);
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefs =
            BattleHudFormatting.GetSkillDefinitions(context);
        ISkillCatalog skillCatalog = context?.GetSkillCatalog();
        foreach (StringName skillId in enemyUnit.GetKnownActiveSkillsViewTyped())
        {
            SkillDefinition skillDef = BattleHudFormatting.GetSkillDefinition(skillDefs, skillId);
            CombatSkillDefinition profile = skillDef?.CombatProfile;
            if (profile == null)
                continue;
            if (
                profile.TargetMode == new StringName("self")
                || profile.TargetTeamFilter == new StringName("ally")
                || BattleRangeService.IsGroundRelocationSkill(skillDef)
            )
            {
                continue;
            }
            int skillRange = BattleRangeService.GetEffectiveSkillRange(
                enemyUnit,
                skillDef,
                skillCatalog
            );
            if (skillRange > maxRange)
                maxRange = skillRange;
        }
        return maxRange > 0 ? maxRange : 1;
    }

    private static string BuildCompactAllyStatusSummary(
        IBattleHudContext context,
        BattleUnitState unitState,
        BattleState battleState
    )
    {
        if (unitState == null)
            return "";
        if (!unitState.IsAlive())
            return "倒下";
        if (unitState.IsCasting() && unitState.pending_cast != null)
        {
            string castName = ResolveSkillDisplayName(context, unitState.pending_cast.SkillId);
            int remainingTu = Math.Max(unitState.pending_cast.RemainingCastProgress, 0);
            return $"读条 {castName}({remainingTu}TU)";
        }
        IReadOnlyList<BattleHudStatusEffectSnapshot> statuses =
            BattleHudStatusEffectProjector.BuildStatusEffectSnapshots(unitState, battleState);
        if (statuses == null || statuses.Count == 0)
            return "";
        var labels = new List<string>();
        for (int i = 0; i < Math.Min(statuses.Count, 2); i++)
        {
            BattleHudStatusEffectSnapshot status = statuses[i];
            if (status == null)
                continue;
            string label = string.IsNullOrEmpty(status.Label) ? status.StatusId : status.Label;
            if (status.Stacks > 1)
                label += $"×{status.Stacks}";
            labels.Add(label);
        }
        if (statuses.Count > 2)
            labels.Add($"+{statuses.Count - 2}");
        return string.Join("·", labels);
    }

    private static string ResolveSkillDisplayName(IBattleHudContext context, StringName skillId)
    {
        if (BattleHudFormatting.IsEmpty(skillId))
            return "";
        SkillDefinition def = BattleHudFormatting.GetSkillDefinition(
            BattleHudFormatting.GetSkillDefinitions(context),
            skillId
        );
        return !string.IsNullOrWhiteSpace(def?.DisplayName)
            ? def.DisplayName
            : skillId.ToString();
    }

    private static string FormatSigned(int value) => value >= 0 ? $"+{value}" : value.ToString();

    private static string BuildHoverAttributesText(BattleUnitState unit)
    {
        var values = new List<string>();
        foreach (
            (UnitBaseAttributeKind kind, string label) in new[]
            {
                (UnitBaseAttributeKind.Strength, "力量"),
                (UnitBaseAttributeKind.Agility, "敏捷"),
                (UnitBaseAttributeKind.Constitution, "体质"),
                (UnitBaseAttributeKind.Perception, "感知"),
                (UnitBaseAttributeKind.Intelligence, "智力"),
                (UnitBaseAttributeKind.Willpower, "意志"),
            }
        )
        {
            StringName id = UnitBaseAttributes.ToStringName(kind);
            if (unit.attribute_snapshot?.HasValue(id) == true)
                values.Add($"{label} {unit.attribute_snapshot.GetValue(id)}");
        }
        var rows = new List<string>();
        for (int i = 0; i < values.Count; i += 3)
            rows.Add(string.Join("　", values.GetRange(i, Math.Min(3, values.Count - i))));
        return string.Join("\n", rows);
    }

    private static BattleHudReactionBudgetSnapshot BuildReactionBudgetSnapshot(
        BattleUnitState unitState
    )
    {
        if (unitState == null || unitState.source_member_id == new StringName(""))
            return BattleHudReactionBudgetSnapshot.Hidden;
        BattleUnitReactionSnapshot snapshot = unitState.CaptureReactionRawTyped();
        return snapshot.OwnerPresent
            ? new BattleHudReactionBudgetSnapshot(
                true,
                snapshot.ChargesRemaining,
                snapshot.ChargeCapacity,
                snapshot.NextRechargeAtTu
            )
            : BattleHudReactionBudgetSnapshot.Hidden;
    }

    private static BattleHudResourceInfoSnapshot BuildResourceInfo(BattleUnitState unitState)
    {
        BattleUnitCombatResourceValues combatResources =
            unitState?.GetCombatResourcesReadViewTyped().Values ?? default;
        int hpCurrent = combatResources.Hp;
        int mpCurrent = combatResources.Mp;
        int staminaCurrent = combatResources.Stamina;
        int auraCurrent = combatResources.Aura;
        int apCurrent = combatResources.Ap;
        int moveCurrent = combatResources.MovePoints;
        int hpMax = BattleHudFormatting.GetSnapshotValue(unitState, "hp_max", Mathf.Max(hpCurrent, 1));
        int mpMax = BattleHudFormatting.GetSnapshotValue(unitState, "mp_max", Mathf.Max(mpCurrent, 0));
        int staminaMax = BattleHudFormatting.GetSnapshotValue(
            unitState,
            "stamina_max",
            Mathf.Max(staminaCurrent, 0)
        );
        int auraMax = BattleHudFormatting.GetSnapshotValue(
            unitState,
            "aura_max",
            Mathf.Max(auraCurrent, 0)
        );
        int apMax = BattleHudFormatting.GetSnapshotValue(
            unitState,
            "action_points",
            Mathf.Max(apCurrent, 1)
        );
        int moveMax = unitState?.GetMovePointCapacity() ?? BattleUnitState.DefaultMovePointsPerTurn;
        return new BattleHudResourceInfoSnapshot(
            ResourceLine(hpCurrent, Mathf.Max(hpMax, 1), "HP", true),
            ResourceLine(
                mpCurrent,
                Mathf.Max(mpMax, 1),
                "MP",
                IsResourceUnlocked(unitState, CombatResourceIds.ToStringName(CombatResourceIdKind.Mp))
            ),
            ResourceLine(staminaCurrent, Mathf.Max(staminaMax, 1), "体力", true),
            ResourceLine(
                auraCurrent,
                Mathf.Max(auraMax, 1),
                "斗气",
                IsResourceUnlocked(
                    unitState,
                    CombatResourceIds.ToStringName(CombatResourceIdKind.Aura)
                )
            ),
            ResourceLine(apCurrent, Mathf.Max(apMax, 1), "AP", true),
            ResourceLine(moveCurrent, moveMax, "移动", true)
        );
    }

    private static BattleHudResourceLineSnapshot ResourceLine(
        int current,
        int max,
        string label,
        bool visible
    ) => new(current, Mathf.Max(max, 1), BattleHudFormatting.GetRatio(current, max), label, visible);

    private static bool IsResourceUnlocked(BattleUnitState unitState, StringName resourceId) =>
        unitState != null && unitState.HasCombatResourceUnlocked(resourceId);

    private static string BuildFocusRoleText(BattleUnitState unitState, BattleState battleState)
    {
        string factionText =
            battleState != null && battleState.enemy_unit_ids.Contains(unitState.unit_id)
                ? "敌方"
                : "我方";
        return $"{factionText}  ·  {BattleHudFormatting.FormatControlMode(unitState.control_mode)}  ·  体型 {Mathf.Max(unitState.GetBodySize(), 1)}";
    }

    private static PortraitData BuildPortraitData(
        IBattleHudContext context,
        BattleUnitState unitState,
        BattleState battleState
    )
    {
        string portraitKey = "";
        if (unitState != null && !BattleHudFormatting.IsEmpty(unitState.source_member_id))
        {
            PartyMemberState memberState = BattleHudFormatting.GetPartyMemberState(
                context,
                unitState.source_member_id
            );
            if (memberState != null)
                portraitKey = memberState.portrait_id.ToString();
        }
        if (string.IsNullOrEmpty(portraitKey) && unitState != null)
            portraitKey = unitState.unit_id.ToString();

        bool isEnemy =
            battleState != null
            && unitState != null
            && battleState.enemy_unit_ids.Contains(unitState.unit_id);
        PortraitPalette palette = BuildPortraitPalette(portraitKey, isEnemy);
        return new PortraitData(
            portraitKey,
            BuildUnitGlyph(unitState),
            palette.PrimaryColor,
            palette.SecondaryColor,
            palette.EdgeColor
        );
    }

    private static PortraitPalette BuildPortraitPalette(string portraitKey, bool isEnemy)
    {
        string normalizedKey = portraitKey.ToLower(
            System.Globalization.CultureInfo.GetCultureInfo("")
        );
        if (normalizedKey.Contains("sword"))
        {
            return new PortraitPalette(
                new Color(0.28f, 0.55f, 0.85f, 1.0f),
                new Color(0.1f, 0.18f, 0.32f, 1.0f),
                new Color(0.96f, 0.83f, 0.54f, 1.0f)
            );
        }
        if (normalizedKey.Contains("axe"))
        {
            return new PortraitPalette(
                new Color(0.78f, 0.34f, 0.22f, 1.0f),
                new Color(0.28f, 0.09f, 0.05f, 1.0f),
                new Color(0.98f, 0.77f, 0.44f, 1.0f)
            );
        }
        if (normalizedKey.Contains("spear"))
        {
            return new PortraitPalette(
                new Color(0.24f, 0.72f, 0.53f, 1.0f),
                new Color(0.07f, 0.2f, 0.14f, 1.0f),
                new Color(0.96f, 0.85f, 0.52f, 1.0f)
            );
        }

        int hashValue = Math.Abs((int)StringExtensions.Hash(normalizedKey));
        float hue = (hashValue % 360) / 360.0f;
        Color baseColor = Color.FromHsv(
            hue,
            isEnemy ? 0.72f : 0.46f,
            isEnemy ? 0.82f : 0.88f,
            1.0f
        );
        return new PortraitPalette(
            baseColor,
            baseColor.Darkened(0.62f),
            isEnemy
                ? new Color(0.9f, 0.46f, 0.3f, 1.0f)
                : new Color(0.94f, 0.79f, 0.5f, 1.0f)
        );
    }

    private static string BuildUnitGlyph(BattleUnitState unitState)
    {
        if (unitState == null)
            return "?";
        string displayName = BattleHudFormatting.FormatUnitName(unitState, "?");
        return displayName.Length == 0
            ? "?"
            : displayName.Substring(0, Math.Min(displayName.Length, 1));
    }

    private int CompareQueueCandidates(BattleUnitState a, BattleUnitState b)
    {
        if (a == null)
            return 1;
        if (b == null)
            return -1;
        bool aReady = _queueReadyLookup.Contains(a.unit_id);
        bool bReady = _queueReadyLookup.Contains(b.unit_id);
        if (aReady != bReady)
            return aReady ? -1 : 1;
        int aActionProgress = a.GetActionProgressTyped();
        int bActionProgress = b.GetActionProgressTyped();
        if (aActionProgress != bActionProgress)
            return bActionProgress.CompareTo(aActionProgress);
        int aCurrentAp = a.GetCurrentAp();
        int bCurrentAp = b.GetCurrentAp();
        if (aCurrentAp != bCurrentAp)
            return bCurrentAp.CompareTo(aCurrentAp);
        return string.Compare(a.unit_id.ToString(), b.unit_id.ToString(), StringComparison.Ordinal);
    }
}
