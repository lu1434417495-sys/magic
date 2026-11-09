using System.Collections.Generic;
using Godot;

public sealed class SnapshotTestRuntime : IGameRuntimeSnapshotSource, IBattleHudContext
{
    public PartyState PartyState { get; set; }
    public RuntimeModalKind ActiveModalKind { get; set; } = RuntimeModalKind.None;
    public IReadOnlyDictionary<StringName, ItemDefinition> ItemDefinitions { get; set; }
    public IReadOnlyDictionary<StringName, GearSetDefinition> GearSetDefinitions { get; set; }
    public IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> EquipmentAbilityBindings { get; set; }
    public IReadOnlyDictionary<StringName, TraitDefinition> TraitDefinitions { get; set; }
    public IReadOnlyDictionary<StringName, SkillDefinition> SkillDefinitions { get; set; }
    public int WorldStep { get; set; }
    public Dictionary<string, object> ContractBoardWindowData { get; set; } = new();
    public Dictionary<string, object> NpcQuestOfferWindowData { get; set; } = new();
    public Dictionary<string, object> ForgeWindowData { get; set; } = new();
    public Dictionary<string, object> ActiveShopContext { get; set; } = new();
    public Dictionary<string, object> WarehouseWindowData { get; set; } = new();
    public Dictionary<string, object> LastBattleLootSnapshot { get; set; } = new();
    public Dictionary<string, object> GameOverContext { get; set; } = new();
    public BattleState BattleState { get; set; }
    public BattleRuntimeModule BattleRuntime { get; set; }
    public Vector2I BattleSelectedCoord { get; set; } = Vector2I.Zero;
    public StringName ActiveBattleEncounterId { get; set; } = "snapshot_test_anchor";
    public string ActiveBattleEncounterName { get; set; } = "快照测试遭遇";

    public bool IsBattleActive() => BattleState != null && !BattleState.IsEmpty();

    public string GetStatusText() => "";

    public string GetActiveModalId() => RuntimeModalKinds.ToPayloadValue(ActiveModalKind);

    public RuntimeModalKind GetActiveModalKind() => ActiveModalKind;

    public System.Collections.Generic.IReadOnlyDictionary<string, object> GetLogSnapshotPlain(
        int limit
    ) => new System.Collections.Generic.Dictionary<string, object>();

    public WorldMapSettlementData GetSelectedSettlementData() => null;

    public WorldMapNpcData GetSelectedWorldNpcData() => null;

    public EncounterAnchorData GetSelectedEncounterAnchor() => null;

    public WorldMapEventData GetSelectedWorldEventData() => null;

    public IReadOnlyList<IReadOnlyDictionary<string, object>> GetNearbyEncounterEntriesSnapshotPlain(
        int limit
    ) => System.Array.Empty<IReadOnlyDictionary<string, object>>();

    public IReadOnlyList<IReadOnlyDictionary<string, object>> GetNearbyWorldEventEntriesSnapshotPlain(
        int limit
    ) => System.Array.Empty<IReadOnlyDictionary<string, object>>();

    public string GetActiveMapId() => "";

    public string GetActiveMapDisplayName() => "";

    public bool IsSubmapActive() => false;

    public int GetWorldStep() => WorldStep;

    public Vector2I GetPlayerCoord() => Vector2I.Zero;

    public bool IsPlayerVisibleOnWorldMap() => false;

    public Vector2I GetSelectedCoord() => Vector2I.Zero;

    public IReadOnlyDictionary<string, object> GetPendingSubmapPromptSnapshotPlain() =>
        new Dictionary<string, object>();

    public string GetSubmapReturnHintText() => "";

    public IReadOnlyDictionary<string, object> GetGameOverContextSnapshotPlain() =>
        RuntimePlainPayload.CloneDictionary(GameOverContext);

    public PartyState GetPartyState() => PartyState;

    public StringName GetPartySelectedMemberId() => "";

    public int GetPendingRewardCount() => 0;

    public IReadOnlyDictionary<string, object> GetMemberAchievementSummarySnapshotPlain(
        StringName member_id
    ) => new Dictionary<string, object>();

    public AttributeSnapshot GetMemberAttributeSnapshot(StringName member_id) => null;

    public IReadOnlyList<IReadOnlyDictionary<string, object>> GetMemberEquippedEntriesSnapshotPlain(
        StringName member_id
    ) => System.Array.Empty<IReadOnlyDictionary<string, object>>();

    public GearSetEvaluationSnapshot GetMemberGearSetEvaluationTyped(StringName member_id)
    {
        EquipmentState equipment = PartyState?.GetMemberState(member_id)?.equipment_state;
        return GearSetEvaluationService.Evaluate(equipment, ItemDefinitions, GearSetDefinitions);
    }

    public IReadOnlyList<GearSetGrantedActionSummary> GetMemberGearSetGrantedActionSummariesTyped(
        StringName member_id
    )
    {
        EquipmentState equipment = PartyState?.GetMemberState(member_id)?.equipment_state;
        if (equipment == null)
            return System.Array.Empty<GearSetGrantedActionSummary>();
        return GearSetGrantedActionProjection.Build(
            GetMemberGearSetEvaluationTyped(member_id),
            equipment,
            EquipmentAbilityBindings,
            TraitDefinitions,
            ItemDefinitions,
            SkillDefinitions,
            WorldStep
        );
    }

    public int GetBattleWorldStep() => WorldStep;

    public BattlePreview PreviewBattleCommand(BattleCommand command) => null;

    public IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> GetEquipmentAbilityBindings() =>
        EquipmentAbilityBindings;

    public IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefinitions() =>
        ItemDefinitions;

    public IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitions() =>
        SkillDefinitions;

    public ISkillCatalog GetSkillCatalog() => null;

    public PartyMemberState GetPartyMemberState(StringName memberId) =>
        PartyState?.GetMemberState(memberId);

    public AttributeSnapshot GetMemberAttributeSnapshotForEquipmentView(
        StringName memberId,
        EquipmentState equipmentView
    ) => null;

    public string GetBattleSkillCastBlockMessage(BattleUnitState activeUnit, StringName skillId) => "";

    string IBattleHudContext.GetBattleSkillEntryCastBlockMessage(BattleUnitState activeUnit, BattleAvailableSkillEntry entry) =>
        BattleRuntime?.GetBattleSkillEntryCastBlockMessage(activeUnit, entry) ?? "";

    BattleEquipmentSpellCast IBattleHudContext.CaptureHudEquipmentSpellCast(BattleUnitState unit,
        SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects, BattleAvailableSkillEntry entry) =>
        BattleRuntime?.CaptureHudEquipmentSpellCast(unit, skill, effects, entry);

    bool IBattleHudContext.CanDiscardTemporarySkill(StringName unitId, StringName grantId) =>
        BattleRuntime?.CanDiscardTemporarySkill(unitId, grantId) == true;

    bool IBattleHudContext.TryDiscardTemporarySkill(StringName unitId, StringName grantId) =>
        BattleRuntime?.TryDiscardTemporarySkill(unitId, grantId) == true;

    public GearSetEvaluationSnapshot EvaluateUnitGearSets(BattleUnitState unit) =>
        unit == null
            ? GearSetEvaluationSnapshot.Empty
            : GearSetEvaluationService.Evaluate(
                unit.GetEquipmentView(),
                ItemDefinitions,
                GearSetDefinitions
            );

    public IReadOnlyDictionary<StringName, TraitDefinition> GetTraitDefinitions() =>
        TraitDefinitions;

    public string GetMemberDisplayName(StringName member_id)
    {
        PartyMemberState memberState = PartyState?.GetMemberState(member_id);
        return memberState != null ? memberState.display_name : "";
    }

    public string GetResolvedSettlementId() => "";

    public IReadOnlyDictionary<string, object> GetSettlementHeadlessFactsPlain(
        string settlement_id
    ) => new Dictionary<string, object>();

    public string GetSettlementFeedbackText() => "";

    public IReadOnlyDictionary<string, object> GetShopWindowDataSnapshotPlain() =>
        new Dictionary<string, object>();

    public IReadOnlyDictionary<string, object> GetContractBoardWindowDataSnapshotPlain() =>
        RuntimePlainPayload.CloneDictionary(ContractBoardWindowData);

    public IReadOnlyDictionary<string, object> GetNpcQuestOfferWindowDataSnapshotPlain() =>
        RuntimePlainPayload.CloneDictionary(NpcQuestOfferWindowData);

    public IReadOnlyDictionary<string, object> GetBountyBoardWindowDataSnapshotPlain() =>
        new Dictionary<string, object>();

    public IReadOnlyDictionary<string, object> GetForgeWindowDataSnapshotPlain() =>
        ForgeWindowData.Count > 0
            ? RuntimePlainPayload.CloneDictionary(ForgeWindowData)
            : ForgeFallbackPlain();

    public IReadOnlyDictionary<string, object> GetStagecoachWindowDataSnapshotPlain() =>
        new Dictionary<string, object>();

    public IReadOnlyDictionary<string, object> GetCharacterInfoContextSnapshotPlain() =>
        new Dictionary<string, object>();

    public string GetActiveWarehouseEntryLabel() => "";

    public IReadOnlyDictionary<string, object> GetWarehouseWindowDataSnapshotPlain() =>
        RuntimePlainPayload.CloneDictionary(WarehouseWindowData);

    public ContingencySetupMutationResult GetLastContingencyCommandResultTyped() =>
        ContingencySetupMutationResult.Failure("", "", "");

    public BattleState GetBattleState() => BattleState;

    public BattleRuntimeModule GetBattleRuntime() => BattleRuntime;

    public Vector2I GetBattleSelectedCoord() => BattleSelectedCoord;

    public StringName GetSelectedBattleSkillEntryId() => "";

    public StringName GetSelectedBattleSkillId() => "";

    public StringName GetSelectedBattleSkillVariantId() => "";

    public BattleEquipmentSpellOptionSnapshot GetSelectedEquipmentSpellOption() =>
        BattleEquipmentSpellOptionSnapshot.None;

    public string GetSelectedBattleSkillName() => "";

    public string GetSelectedBattleSkillVariantName() => "";

    public System.Collections.Generic.IReadOnlyList<Vector2I> GetSelectedBattleSkillTargetCoordsSnapshotPlain() =>
        System.Array.Empty<Vector2I>();

    public System.Collections.Generic.IReadOnlyList<StringName> GetSelectedBattleSkillTargetUnitIdsSnapshotPlain() =>
        System.Array.Empty<StringName>();

    public int GetSelectedBattleSkillRequiredCoordCount() => 0;

    public BattlePreview GetSelectedBattleSkillPreview() => null;

    public StringName GetActiveBattleEncounterId() => ActiveBattleEncounterId;

    public string GetActiveBattleEncounterName() => ActiveBattleEncounterName;

    public string GetBattleActiveUnitName()
    {
        if (BattleState == null || !BattleState.ContainsUnit(BattleState.active_unit_id))
            return "";
        BattleUnitState activeUnit =
            BattleState.GetUnit(BattleState.active_unit_id);
        return activeUnit != null ? activeUnit.display_name : "";
    }

    public IReadOnlyDictionary<string, object> GetPendingBattleStartPromptSnapshotPlain() =>
        new Dictionary<string, object>();

    public IReadOnlyDictionary<string, int> GetBattleTerrainCountsSnapshotTyped() =>
        new Dictionary<string, int>();

    public PendingCharacterReward GetSnapshotReward() => null;

    public IReadOnlyDictionary<string, object> GetLastBattleLootSnapshotPlain() =>
        RuntimePlainPayload.CloneDictionary(LastBattleLootSnapshot);

    public IReadOnlyDictionary<string, object> GetCurrentPromotionPromptSnapshotPlain() =>
        new Dictionary<string, object>();

    public GameSession GetGameSession() => null;

    private IReadOnlyDictionary<string, object> ForgeFallbackPlain()
    {
        Dictionary<string, object> context = RuntimePlainPayload.CloneDictionary(
            ActiveShopContext
        );
        return context.TryGetValue("panel_kind", out object panelKind)
            && panelKind is string panelKindText
            && panelKindText == SettlementPanelKinds.ToPayloadValue(SettlementPanelKind.Forge)
                ? context
                : new Dictionary<string, object>();
    }
}
