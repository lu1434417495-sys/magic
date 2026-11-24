using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

internal sealed record BattleHoverTargetUnitSnapshot(
    StringName UnitId,
    string Name,
    string Glyph,
    string PortraitKey,
    Color PrimaryColor,
    Color EdgeColor,
    int HpCurrent,
    int HpMax,
    int MpCurrent,
    int MpMax,
    bool MpVisible,
    int StaminaCurrent,
    int StaminaMax,
    int AuraCurrent,
    int AuraMax,
    bool AuraVisible,
    int ApCurrent,
    int ApMax,
    bool IsEnemy,
    bool IsSelf,
    IReadOnlyList<BattleHudStatusEffectSnapshot> StatusEffects = null,
    BattleHudResourceInfoSnapshot Resources = null,
    string AttributesText = "",
    int TemporaryHpCurrent = 0,
    int TemporaryHpRemainingTu = -1,
    int ShieldCurrent = 0,
    int ShieldMax = 0,
    int ShieldRemainingTu = -1,
    int ArmorClass = 0,
    string CombatStatsText = "",
    string ResistancesText = "",
    IReadOnlyList<Vector2I> ThreatRangeCoords = null,
    StringName SpriteAssetId = null
) : IBattlePresentationSnapshotValue
{
    public IReadOnlyDictionary<string, object> CanonicalFacts =>
        BattlePresentationSnapshotFacts.Map(
            ("unit_id", UnitId ?? new StringName("")),
            ("name", Name ?? ""),
            ("glyph", Glyph ?? ""),
            ("portrait_key", PortraitKey ?? ""),
            ("primary_color", PrimaryColor),
            ("edge_color", EdgeColor),
            ("hp_current", HpCurrent),
            ("hp_max", HpMax),
            ("temporary_hp_current", TemporaryHpCurrent),
            ("temporary_hp_remaining_tu", TemporaryHpRemainingTu),
            ("shield_current", ShieldCurrent),
            ("shield_max", ShieldMax),
            ("shield_remaining_tu", ShieldRemainingTu),
            ("armor_class", ArmorClass),
            ("combat_stats_text", CombatStatsText ?? ""),
            ("resistances_text", ResistancesText ?? ""),
            ("threat_range_coords", (object)ThreatRangeCoords ?? Array.Empty<Vector2I>()),
            ("mp_current", MpCurrent),
            ("mp_max", MpMax),
            ("mp_visible", MpVisible),
            ("stamina_current", StaminaCurrent),
            ("stamina_max", StaminaMax),
            ("aura_current", AuraCurrent),
            ("aura_max", AuraMax),
            ("aura_visible", AuraVisible),
            ("ap_current", ApCurrent),
            ("ap_max", ApMax),
            ("is_enemy", IsEnemy),
            ("is_self", IsSelf),
            (
                "status_effects",
                (object)StatusEffects ?? Array.Empty<BattleHudStatusEffectSnapshot>()
            ),
            ("resources", (object)Resources ?? BattlePresentationPayload.Empty),
            ("attributes_text", AttributesText ?? ""),
            ("sprite_asset_id", SpriteAssetId ?? new StringName(""))
        );
}

internal sealed class BattleHoverSnapshot : IBattlePresentationSnapshotValue
{
    private readonly ReadOnlyCollection<int> _hitStageRates;
    private readonly ReadOnlyCollection<BattleHudFateBadgeSnapshot> _fateBadges;
    private readonly ReadOnlyCollection<Vector2I> _movementPathCoords;

    internal BattleHoverSnapshot(
        Vector2I hoverCoord,
        bool hoverIsValidTarget,
        bool hasSelectedSkill,
        BattlePresentationPayload hitPreview,
        IEnumerable<int> hitStageRates,
        string hitBadgeText,
        IEnumerable<BattleHudFateBadgeSnapshot> fateBadges,
        BattlePresentationPayload saveBranchPreview,
        string saveBranchPreviewText,
        int damageMin,
        int damageMax,
        string damageText,
        BattleHoverTargetUnitSnapshot targetUnit,
        string terrainText = "",
        string healingText = "",
        int healingMin = 0,
        int healingMax = 0,
        bool revives = false,
        int reviveRecoveryDelayTu = 0,
        string hitBreakdownText = "",
        string tileDetailText = "",
        IEnumerable<Vector2I> movementPathCoords = null,
        int movementPathCost = -1,
        int activeUnitMoveRemaining = -1,
        string invalidTargetReason = ""
    )
    {
        HoverCoord = hoverCoord;
        HoverIsValidTarget = hoverIsValidTarget;
        HasSelectedSkill = hasSelectedSkill;
        HitPreview = hitPreview ?? BattlePresentationPayload.Empty;
        _hitStageRates = new List<int>(hitStageRates ?? Array.Empty<int>()).AsReadOnly();
        HitBadgeText = hitBadgeText ?? "";
        _fateBadges = new List<BattleHudFateBadgeSnapshot>(
            fateBadges ?? Array.Empty<BattleHudFateBadgeSnapshot>()
        ).AsReadOnly();
        SaveBranchPreview = saveBranchPreview ?? BattlePresentationPayload.Empty;
        SaveBranchPreviewText = saveBranchPreviewText ?? "";
        DamageMin = damageMin;
        DamageMax = damageMax;
        DamageText = damageText ?? "";
        TargetUnit = targetUnit;
        TerrainText = terrainText ?? "";
        HealingText = healingText ?? "";
        HealingMin = healingMin;
        HealingMax = healingMax;
        Revives = revives;
        ReviveRecoveryDelayTu = reviveRecoveryDelayTu;
        HitBreakdownText = hitBreakdownText ?? "";
        TileDetailText = tileDetailText ?? "";
        _movementPathCoords = new List<Vector2I>(
            movementPathCoords ?? Array.Empty<Vector2I>()
        ).AsReadOnly();
        MovementPathCost = movementPathCost;
        ActiveUnitMoveRemaining = activeUnitMoveRemaining;
        InvalidTargetReason = invalidTargetReason ?? "";
    }

    internal Vector2I HoverCoord { get; }
    internal bool HoverIsValidTarget { get; }
    internal bool HasSelectedSkill { get; }
    internal BattlePresentationPayload HitPreview { get; }
    internal IReadOnlyList<int> HitStageRates => _hitStageRates;
    internal string HitBadgeText { get; }
    internal IReadOnlyList<BattleHudFateBadgeSnapshot> FateBadges => _fateBadges;
    internal BattlePresentationPayload SaveBranchPreview { get; }
    internal string SaveBranchPreviewText { get; }
    internal int DamageMin { get; }
    internal int DamageMax { get; }
    internal string DamageText { get; }
    internal BattleHoverTargetUnitSnapshot TargetUnit { get; }
    internal string TerrainText { get; }
    internal string HealingText { get; }
    internal int HealingMin { get; }
    internal int HealingMax { get; }
    internal bool Revives { get; }
    internal int ReviveRecoveryDelayTu { get; }
    internal string HitBreakdownText { get; }
    internal string TileDetailText { get; }
    internal IReadOnlyList<Vector2I> MovementPathCoords => _movementPathCoords;
    internal int MovementPathCost { get; }
    internal int ActiveUnitMoveRemaining { get; }
    internal string InvalidTargetReason { get; }

    public IReadOnlyDictionary<string, object> CanonicalFacts =>
        BattlePresentationSnapshotFacts.Map(
            ("hover_coord", HoverCoord),
            ("hover_is_valid_target", HoverIsValidTarget),
            ("has_selected_skill", HasSelectedSkill),
            ("hit_preview", HitPreview),
            ("hit_stage_rates", _hitStageRates),
            ("hit_badge_text", HitBadgeText),
            ("hit_breakdown_text", HitBreakdownText),
            ("fate_badges", _fateBadges),
            ("save_branch_preview", SaveBranchPreview),
            ("save_branch_preview_text", SaveBranchPreviewText),
            ("damage_min", DamageMin),
            ("damage_max", DamageMax),
            ("damage_text", DamageText),
            ("healing_text", HealingText),
            ("healing_min", HealingMin),
            ("healing_max", HealingMax),
            ("revives", Revives),
            ("revive_recovery_delay_tu", ReviveRecoveryDelayTu),
            ("target_unit", (object)TargetUnit ?? BattlePresentationPayload.Empty),
            ("terrain_text", TerrainText),
            ("tile_detail_text", TileDetailText),
            ("movement_path_coords", _movementPathCoords),
            ("movement_path_cost", MovementPathCost),
            ("active_unit_move_remaining", ActiveUnitMoveRemaining),
            ("invalid_target_reason", InvalidTargetReason)
        );

    internal GodotProjectionLease<GDictionary> BuildLease() =>
        BattlePresentationSnapshotProjection.BuildLease(
            this,
            "battle-hover-snapshot",
            "BattleHoverSnapshot.root"
        );
}
