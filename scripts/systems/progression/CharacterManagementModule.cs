using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;

public sealed partial class CharacterManagementModule
    : IBattleRuntimeCharacterGateway,
        IFateCharacterGateway,
        ICharacterSkillLearningGateway,
        IDisposable
{
    private static readonly StringName RewardTypeAchievement = "achievement";
    private static readonly StringName RewardTypeQuest = "quest";

    private static readonly Dictionary<StringName, int> RewardEntryOrder = new()
    {
        ["knowledge_unlock"] = 0,
        ["skill_unlock"] = 1,
        ["skill_mastery"] = 2,
        ["attribute_progress"] = 3,
        ["attribute_delta"] = 4,
        ["racial_growth"] = 5,
    };

    internal sealed class LearnSkillOptionsData
    {
        public bool ConfirmPracticeReplacement { get; }

        public LearnSkillOptionsData(bool confirmPracticeReplacement = false)
        {
            ConfirmPracticeReplacement = confirmPracticeReplacement;
        }
    }

    private sealed class AttributeGrowthEntryData
    {
        public readonly StringName AttributeId;
        public readonly int Amount;

        public AttributeGrowthEntryData(StringName attributeId, int amount)
        {
            AttributeId = attributeId;
            Amount = amount;
        }
    }

    private sealed class CharacterTraitGatewayAdapter
        : CharacterTraitService.ICharacterTraitGateway
    {
        private readonly CharacterManagementModule _owner;

        public CharacterTraitGatewayAdapter(CharacterManagementModule owner)
        {
            _owner = owner;
        }

        public RaceDefinition GetRaceDefForTraitAggregation(StringName memberId) =>
            _owner?.GetRaceDefForMember(memberId);

        public SubraceDefinition GetSubraceDefForTraitAggregation(StringName memberId) =>
            _owner?.GetSubraceDefForMember(memberId);

        public OriginDefinition GetOriginDefForTraitAggregation(StringName memberId) =>
            _owner?.GetOriginDefForMember(memberId);

        public BloodlineDefinition GetBloodlineDefForTraitAggregation(StringName memberId) =>
            _owner?.GetBloodlineDefForMember(memberId);

        public BloodlineStageDefinition GetBloodlineStageDefForTraitAggregation(StringName memberId) =>
            _owner?.GetBloodlineStageDefForMember(memberId);

        public AscensionDefinition GetAscensionDefForTraitAggregation(StringName memberId) =>
            _owner?.GetAscensionDefForMember(memberId);

        public AscensionStageDefinition GetAscensionStageDefForTraitAggregation(StringName memberId) =>
            _owner?.GetAscensionStageDefForMember(memberId);

        public PartyMemberState GetMemberStateForTraitAggregation(StringName memberId) =>
            _owner?.GetMemberState(memberId);

        public EquipmentState GetEquipmentStateForTraitAggregation(StringName memberId) =>
            _owner?.GetMemberState(memberId)?.equipment_state;

        public ItemDefinition GetItemDefForTraitAggregation(StringName itemId) =>
            _owner?.GetItemDef(itemId);

        public IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefsForTraitAggregation() =>
            _owner?._item_def_view;
    }

    private sealed class AchievementProgressSummaryEntry
    {
        public readonly StringName AchievementId;
        public readonly string DisplayName;
        public readonly string Description;
        public readonly int CurrentValue;
        public readonly int Threshold;
        public readonly float ProgressRatio;

        public AchievementProgressSummaryEntry(
            StringName achievementId,
            string displayName,
            string description,
            int currentValue,
            int threshold
        )
        {
            AchievementId = achievementId;
            DisplayName = displayName ?? "";
            Description = description ?? "";
            CurrentValue = currentValue;
            Threshold = threshold;
            ProgressRatio = (float)currentValue / Mathf.Max(threshold, 1);
        }

    }

    public sealed class DailyPracticeGrowthResult
    {
        private readonly List<StringName> _changedMemberIds;
        public bool Applied { get; }
        public int DaysElapsed { get; }
        public GStringNameArray ChangedMemberIds => ToStringNameArray(_changedMemberIds);

        public DailyPracticeGrowthResult(
            bool applied,
            int daysElapsed,
            IEnumerable<StringName> changedMemberIds
        )
        {
            Applied = applied;
            DaysElapsed = Mathf.Max(daysElapsed, 0);
            _changedMemberIds = CloneStringNameList(changedMemberIds);
        }

    }

    private PartyState _party_state = new();
    private ProgressionIdentityCatalogData _progression_identity_catalog = new();
    private bool _has_quest_def_catalog;
    private IReadOnlyDictionary<StringName, SkillDefinition> _skill_definition_index =
        new Dictionary<StringName, SkillDefinition>();
    private IReadOnlyDictionary<StringName, StartingBoonDefinition> _starting_boon_definition_index =
        new Dictionary<StringName, StartingBoonDefinition>();
    private ProgressionContentCatalog _progression_content_catalog = ProgressionContentCatalog.Create(null, null);
    private IReadOnlyDictionary<StringName, ProfessionDefinition> _profession_def_index = new Dictionary<StringName, ProfessionDefinition>();
    private Dictionary<StringName, AchievementDefinition> _achievement_def_index = new();
    private Dictionary<StringName, ItemDefinition> _item_def_index = new();
    private IReadOnlyDictionary<StringName, ItemDefinition> _item_def_view =
        new ReadOnlyDictionary<StringName, ItemDefinition>(
            new Dictionary<StringName, ItemDefinition>()
        );
    private Dictionary<StringName, GearSetDefinition> _gear_set_def_index = new();
    private IReadOnlyDictionary<StringName, GearSetDefinition> _gear_set_def_view =
        new ReadOnlyDictionary<StringName, GearSetDefinition>(
            new Dictionary<StringName, GearSetDefinition>()
        );
    private Dictionary<StringName, QuestDefinition> _quest_def_index = new();
    private Dictionary<StringName, TraitDefinition> _trait_def_index = new();
    private Dictionary<StringName, RaceDefinition> _race_def_index = new();
    private Dictionary<StringName, SubraceDefinition> _subrace_def_index = new();
    private Dictionary<StringName, AgeProfileDefinition> _age_profile_def_index = new();
    private Dictionary<StringName, BloodlineDefinition> _bloodline_def_index = new();
    private Dictionary<StringName, BloodlineStageDefinition> _bloodline_stage_def_index = new();
    private Dictionary<StringName, AscensionDefinition> _ascension_def_index = new();
    private Dictionary<StringName, AscensionStageDefinition> _ascension_stage_def_index = new();
    private Dictionary<StringName, StageAdvancementDefinition>
        _stage_advancement_definition_index = new();
    private readonly BloodlineApplyService _bloodline_apply_service = new();
    private readonly AscensionApplyService _ascension_apply_service = new();
    private readonly StageAdvancementApplyService _stage_advancement_apply_service = new();
    private readonly PartyWarehouseService _party_warehouse_service = new();
    private readonly PartyContingencySetupService _party_contingency_setup_service = new();
    private readonly PartyEquipmentService _party_equipment_service = new();
    private readonly QuestProgressService _quest_progress_service = new();
    private readonly ProgressionServiceFactory _progression_service_factory = new();
    private readonly CharacterBattleWritebackService _battle_writeback_service = new();
    private readonly StartingBoonResourceSupportService _starting_boon_resource_support_service = new();
    private CharacterTraitService _character_trait_service;
    private Func<StringName> _equipment_instance_id_allocator;
    private bool _disposed;

    public void Dispose()
    {
        DisposeManagedModule();
    }

    private void DisposeManagedModule()
    {
        if (_disposed)
            return;
        _disposed = true;
        GC.SuppressFinalize(this);
        _party_warehouse_service.Dispose();
        _party_equipment_service.Dispose();
        _quest_progress_service.Dispose();
        _battle_writeback_service.Clear();

        _party_state = null;
        _progression_identity_catalog = new ProgressionIdentityCatalogData();
        _has_quest_def_catalog = false;
        _skill_definition_index = new Dictionary<StringName, SkillDefinition>();
        _starting_boon_definition_index = new Dictionary<StringName, StartingBoonDefinition>();
        _profession_def_index = new Dictionary<StringName, ProfessionDefinition>();
        _progression_content_catalog = ProgressionContentCatalog.Create(null, null);
        _achievement_def_index.Clear();
        _item_def_index.Clear();
        _gear_set_def_index.Clear();
        _quest_def_index.Clear();
        _trait_def_index.Clear();
        _race_def_index.Clear();
        _subrace_def_index.Clear();
        _age_profile_def_index.Clear();
        _bloodline_def_index.Clear();
        _bloodline_stage_def_index.Clear();
        _ascension_def_index.Clear();
        _ascension_stage_def_index.Clear();
        _stage_advancement_definition_index.Clear();
        _character_trait_service = null;
        _equipment_instance_id_allocator = null;
    }

    public void setup(
        PartyState party_state,
        IReadOnlyDictionary<StringName, SkillDefinition> skill_definitions = null,
        IReadOnlyDictionary<StringName, ProfessionDefinition> profession_defs = null,
        IReadOnlyDictionary<StringName, AchievementDefinition> achievement_defs = null,
        IReadOnlyDictionary<StringName, ItemDefinition> item_defs = null,
        IReadOnlyDictionary<StringName, QuestDefinition> quest_defs = null,
        Func<StringName> equipment_instance_id_allocator = null,
        ProgressionIdentityCatalogData progression_identity_catalog = null,
        IReadOnlyDictionary<StringName, GearSetDefinition> gear_set_defs = null
    ) =>
        setup(
            party_state,
            skill_definitions,
            profession_defs,
            achievement_defs,
            item_defs,
            quest_defs,
            quest_defs != null && quest_defs.Count > 0,
            equipment_instance_id_allocator,
            progression_identity_catalog,
            gear_set_defs
        );

    public void setup(
        PartyState party_state,
        IReadOnlyDictionary<StringName, SkillDefinition> skill_definitions,
        IReadOnlyDictionary<StringName, ProfessionDefinition> profession_defs,
        IReadOnlyDictionary<StringName, AchievementDefinition> achievement_defs,
        IReadOnlyDictionary<StringName, ItemDefinition> item_defs,
        IReadOnlyDictionary<StringName, QuestDefinition> quest_defs,
        IReadOnlyDictionary<StringName, TraitDefinition> trait_defs,
        Func<StringName> equipment_instance_id_allocator,
        ProgressionIdentityCatalogData progression_identity_catalog,
        IReadOnlyDictionary<StringName, GearSetDefinition> gear_set_defs = null
    ) =>
        setup(
            party_state,
            skill_definitions,
            profession_defs,
            achievement_defs,
            item_defs,
            quest_defs,
            quest_defs != null && quest_defs.Count > 0,
            trait_defs,
            equipment_instance_id_allocator,
            progression_identity_catalog,
            gear_set_defs
        );

    public void setup(
        PartyState party_state,
        IReadOnlyDictionary<StringName, SkillDefinition> skill_definitions,
        IReadOnlyDictionary<StringName, ProfessionDefinition> profession_defs,
        IReadOnlyDictionary<StringName, AchievementDefinition> achievement_defs,
        IReadOnlyDictionary<StringName, ItemDefinition> item_defs,
        IReadOnlyDictionary<StringName, QuestDefinition> quest_defs,
        bool has_quest_def_catalog,
        Func<StringName> equipment_instance_id_allocator,
        ProgressionIdentityCatalogData progression_identity_catalog,
        IReadOnlyDictionary<StringName, GearSetDefinition> gear_set_defs = null
    ) =>
        setup(
            party_state,
            skill_definitions,
            profession_defs,
            achievement_defs,
            item_defs,
            quest_defs,
            has_quest_def_catalog,
            new Dictionary<StringName, TraitDefinition>(),
            equipment_instance_id_allocator,
            progression_identity_catalog,
            gear_set_defs
        );

    public void setup(
        PartyState party_state,
        IReadOnlyDictionary<StringName, SkillDefinition> skill_definitions,
        IReadOnlyDictionary<StringName, ProfessionDefinition> profession_defs,
        IReadOnlyDictionary<StringName, AchievementDefinition> achievement_defs,
        IReadOnlyDictionary<StringName, ItemDefinition> item_defs,
        IReadOnlyDictionary<StringName, QuestDefinition> quest_defs,
        bool has_quest_def_catalog,
        IReadOnlyDictionary<StringName, TraitDefinition> trait_defs,
        Func<StringName> equipment_instance_id_allocator,
        ProgressionIdentityCatalogData progression_identity_catalog,
        IReadOnlyDictionary<StringName, GearSetDefinition> gear_set_defs = null
    )
    {
        _party_state = party_state ?? new PartyState();
        _progression_identity_catalog = progression_identity_catalog ?? new ProgressionIdentityCatalogData();
        _progression_content_catalog = ProgressionContentCatalog.Create(skill_definitions, profession_defs);
        _skill_definition_index = _progression_content_catalog.Skills;
        _starting_boon_definition_index = new Dictionary<StringName, StartingBoonDefinition>();
        _profession_def_index = _progression_content_catalog.Professions;
        _achievement_def_index = CloneContentDefIndex(achievement_defs);
        _item_def_index = CloneContentDefIndex(item_defs);
        _item_def_view = new ReadOnlyDictionary<StringName, ItemDefinition>(_item_def_index);
        _gear_set_def_index = CloneContentDefIndex(gear_set_defs);
        _gear_set_def_view = new ReadOnlyDictionary<StringName, GearSetDefinition>(
            _gear_set_def_index
        );
        _has_quest_def_catalog = has_quest_def_catalog;
        _quest_def_index = CloneContentDefIndex(quest_defs);
        _trait_def_index = CloneContentDefIndex(trait_defs);
        _race_def_index = new Dictionary<StringName, RaceDefinition>(
            _progression_identity_catalog.RaceDefs
        );
        _subrace_def_index = new Dictionary<StringName, SubraceDefinition>(
            _progression_identity_catalog.SubraceDefs
        );
        _age_profile_def_index = new Dictionary<StringName, AgeProfileDefinition>(
            _progression_identity_catalog.AgeProfileDefs
        );
        _bloodline_def_index = new Dictionary<StringName, BloodlineDefinition>(
            _progression_identity_catalog.BloodlineDefs
        );
        _bloodline_stage_def_index = new Dictionary<StringName, BloodlineStageDefinition>(
            _progression_identity_catalog.BloodlineStageDefs
        );
        _ascension_def_index = new Dictionary<StringName, AscensionDefinition>(
            _progression_identity_catalog.AscensionDefs
        );
        _ascension_stage_def_index = new Dictionary<StringName, AscensionStageDefinition>(
            _progression_identity_catalog.AscensionStageDefs
        );
        _stage_advancement_definition_index = new Dictionary<StringName, StageAdvancementDefinition>(
            _progression_identity_catalog.StageAdvancementDefs
        );
        _character_trait_service = new CharacterTraitService(
            _trait_def_index.Values,
            new CharacterTraitGatewayAdapter(this),
            _gear_set_def_view
        );
        _equipment_instance_id_allocator = equipment_instance_id_allocator;
        _party_warehouse_service.Setup(
            _party_state,
            _item_def_index,
            _equipment_instance_id_allocator
        );
        SetupContingencySetupService(() => false);
        _party_equipment_service.Setup(
            _party_state,
            _item_def_index,
            _party_warehouse_service,
            _equipment_instance_id_allocator,
            GetMemberAttributeSnapshotForEquipmentView
        );
        _quest_progress_service.Setup(
            _party_state,
            _quest_def_index,
            _has_quest_def_catalog
        );
        _setup_battle_writeback_service();
        _setup_identity_apply_services();
    }

    internal void ConfigureStartingBoonDefinitions(
        IReadOnlyDictionary<StringName, StartingBoonDefinition> startingBoonDefinitions
    )
    {
        _starting_boon_definition_index = CloneContentDefIndex(startingBoonDefinitions);
    }

    public PartyState GetPartyState() => _party_state;

    public IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefsTyped() =>
        _item_def_view;

    public IReadOnlyDictionary<StringName, GearSetDefinition> GetGearSetDefinitionsTyped() =>
        _gear_set_def_view;

    public GearSetEvaluationSnapshot EvaluateGearSets(
        StringName member_id,
        EquipmentState equipment_state_override = null
    )
    {
        PartyMemberState memberState = GetMemberState(member_id);
        EquipmentState equipment = equipment_state_override ?? memberState?.equipment_state;
        return GearSetEvaluationService.Evaluate(
            equipment,
            _item_def_view,
            _gear_set_def_view
        );
    }

    public bool HasItemDefCatalog() => _item_def_index.Count > 0;

    internal ContingencySetupMutationResult SaveContingencySetup(
        StringName member_id,
        ContingencyMatrixSetupState setup,
        Func<bool> battleMutationBlockedProvider = null
    )
    {
        SetupContingencySetupService(battleMutationBlockedProvider ?? (() => false));
        return _party_contingency_setup_service.SaveSetup(member_id, setup);
    }

    internal ContingencySetupMutationResult ChargeContingencySetup(
        StringName member_id,
        StringName setup_id,
        ContingencySetupTemplateDefinition template_definition,
        Func<bool> battleMutationBlockedProvider = null
    )
    {
        SetupContingencySetupService(battleMutationBlockedProvider ?? (() => false));
        return _party_contingency_setup_service.ChargeSetup(
            member_id,
            setup_id,
            template_definition
        );
    }

    internal ContingencySetupMutationResult ClearContingencyCharge(
        StringName member_id,
        StringName setup_id,
        Func<bool> battleMutationBlockedProvider = null
    )
    {
        SetupContingencySetupService(battleMutationBlockedProvider ?? (() => false));
        return _party_contingency_setup_service.ClearCharge(member_id, setup_id);
    }

    internal ContingencySetupMutationResult BuildContingencySetupStatus(
        StringName member_id,
        StringName setup_id
    )
    {
        SetupContingencySetupService(() => false);
        return _party_contingency_setup_service.BuildStatus(member_id, setup_id);
    }

    public void SetPartyState(PartyState party_state)
    {
        PromotionAvailabilityRevision++;
        _party_state = party_state ?? new PartyState();
        _party_warehouse_service.Setup(
            _party_state,
            _item_def_index,
            _equipment_instance_id_allocator
        );
        SetupContingencySetupService(() => false);
        _party_equipment_service.Setup(
            _party_state,
            _item_def_index,
            _party_warehouse_service,
            _equipment_instance_id_allocator,
            GetMemberAttributeSnapshotForEquipmentView
        );
        _quest_progress_service.Setup(
            _party_state,
            _quest_def_index,
            _has_quest_def_catalog
        );
        _setup_battle_writeback_service();
        _setup_identity_apply_services();
    }

    private void SetupContingencySetupService(Func<bool> battleMutationBlockedProvider)
    {
        _party_contingency_setup_service.Setup(
            _party_state,
            _party_warehouse_service,
            _skill_definition_index,
            GetMemberAttributeSnapshot,
            battleMutationBlockedProvider ?? (() => false)
        );
    }

    private RaceDefinition GetRaceDefForMember(StringName member_id)
    {
        var member_state = GetMemberState(member_id);
        return member_state == null ? null : GetRaceDef(member_state.race_id);
    }

    internal bool TryGetMemberHealthGrowthContext(
        StringName memberId,
        out CharacterHealthGrowthContext health
    ) => CharacterHealthGrowthRules.TryResolveContext(
        GetMemberState(memberId),
        _progression_identity_catalog,
        out health
    );

    private SubraceDefinition GetSubraceDefForMember(StringName member_id)
    {
        var member_state = GetMemberState(member_id);
        return member_state == null ? null : GetSubraceDef(member_state.subrace_id);
    }

    private OriginDefinition GetOriginDefForMember(StringName member_id)
    {
        var member = GetMemberState(member_id);
        return member != null && _progression_identity_catalog.OriginDefs.TryGetValue(member.origin_id, out var origin)
            ? origin : null;
    }

    private BloodlineDefinition GetBloodlineDefForMember(StringName member_id)
    {
        var member_state = GetMemberState(member_id);
        return member_state == null || member_state.bloodline_id == ""
            ? null
            : GetBloodlineDef(member_state.bloodline_id);
    }

    private BloodlineStageDefinition GetBloodlineStageDefForMember(StringName member_id)
    {
        var member_state = GetMemberState(member_id);
        return member_state == null || member_state.bloodline_stage_id == ""
            ? null
            : GetBloodlineStageDef(member_state.bloodline_stage_id);
    }

    private AscensionDefinition GetAscensionDefForMember(StringName member_id)
    {
        var member_state = GetMemberState(member_id);
        return member_state == null || member_state.ascension_id == ""
            ? null
            : GetAscensionDef(member_state.ascension_id);
    }

    private AscensionStageDefinition GetAscensionStageDefForMember(StringName member_id)
    {
        var member_state = GetMemberState(member_id);
        return member_state == null || member_state.ascension_stage_id == ""
            ? null
            : GetAscensionStageDef(member_state.ascension_stage_id);
    }

    private AgeStageRuleDefinition GetAgeStageRuleForMember(StringName member_id)
    {
        var member_state = GetMemberState(member_id);
        if (member_state == null)
            return null;
        if (RacialGrowthRules.ResolveGrowthProfile(_progression_identity_catalog,
            member_state.race_id, member_state.subrace_id) != null)
            return RacialGrowthRules.ResolveAgeRule(
                RacialGrowthRules.ResolveAgeProfile(_progression_identity_catalog,
                    member_state.race_id, member_state.subrace_id), member_state.biological_age_years);
        var age_profile = GetAgeProfileDef(member_state.age_profile_id);
        if (age_profile == null)
            return null;
        var effective_stage_id = member_state.effective_age_stage_id;
        if (effective_stage_id == "")
            effective_stage_id = member_state.natural_age_stage_id;
        foreach (AgeStageRuleDefinition stage_rule in age_profile.StageRules)
            if (stage_rule != null && stage_rule.StageId == effective_stage_id)
                return stage_rule;
        return null;
    }

    internal AttributeSourceContext build_attribute_source_context(StringName member_id) =>
        build_attribute_source_context(member_id, null);

    internal AttributeSourceContext build_attribute_source_context(
        StringName member_id,
        EquipmentState equipment_state_override
    )
    {
        var member_state = GetMemberState(member_id);
        var context = new AttributeSourceContext();
        if (member_state == null)
            return context;

        context.unit_progress = member_state.progression;
        context.skill_definitions = _progression_content_catalog.Skills;
        context.profession_defs = _progression_content_catalog.Professions;
        context.TrustedProgressionCatalog = _progression_content_catalog;
        context.race_def = GetRaceDefForMember(member_id);
        context.subrace_def = GetSubraceDefForMember(member_id);
        context.age_stage_rule = GetAgeStageRuleForMember(member_id);
        context.origin_def = GetOriginDefForMember(member_id);
        context.age_stage_source_type = member_state.effective_age_stage_source_type;
        context.age_stage_source_id = member_state.effective_age_stage_source_id;
        context.bloodline_def = GetBloodlineDefForMember(member_id);
        context.bloodline_stage_def = GetBloodlineStageDefForMember(member_id);
        context.ascension_def = GetAscensionDefForMember(member_id);
        context.ascension_stage_def = GetAscensionStageDefForMember(member_id);
        context.versatility_pick = member_state.versatility_pick;
        context.reserved_mp_max = member_state.GetTotalReservedMpMax();
        RacialGrowthRules.ApplyAttributeSources(context, member_state, _progression_identity_catalog);
        var equipment_state = equipment_state_override ?? member_state.equipment_state;
        IReadOnlyList<AttributeModifierDefinition> equipmentModifiers =
            _party_equipment_service.BuildAttributeModifiersTyped(equipment_state);
        var combinedEquipmentModifiers = new List<AttributeModifierDefinition>(
            equipmentModifiers
        );
        if (_character_trait_service != null)
        {
            EffectiveTraitSet effectiveTraits = _character_trait_service.BuildEffectiveTraits(
                member_id,
                equipment_state,
                out GearSetEvaluationSnapshot gearSetEvaluation
            );
            combinedEquipmentModifiers.AddRange(gearSetEvaluation.AttributeModifiers);
            IReadOnlyList<AttributeModifierDefinition> traitModifiers =
                _character_trait_service.ResolveTraitAttributeModifiers(effectiveTraits, equipment_state);
            context.trait_attribute_modifiers = traitModifiers;
        }
        else
        {
            combinedEquipmentModifiers.AddRange(
                EvaluateGearSets(member_id, equipment_state).AttributeModifiers
            );
        }
        context.equipment_state = combinedEquipmentModifiers.AsReadOnly();
        context.stage_advancement_modifiers = _collect_active_stage_advancement_modifiers(
            member_state
        );
        return context;
    }

    PassiveSourceContext IBattleRuntimeCharacterGateway.BuildPassiveSourceContext(
        StringName member_id,
        UnitProgress progression_state
    ) => BuildPassiveSourceContext(member_id, progression_state);

    internal PassiveSourceContext BuildPassiveSourceContext(StringName member_id) =>
        BuildPassiveSourceContext(member_id, null);

    internal PassiveSourceContext BuildPassiveSourceContext(
        StringName member_id,
        UnitProgress progression_state
    )
    {
        var member_state = GetMemberState(member_id);
        var context = new PassiveSourceContext
        {
            member_state = member_state,
            unit_progress = progression_state ?? member_state?.progression,
        };
        context.profession_features = ProfessionRankFeatureRules.Resolve(context.unit_progress, _profession_def_index);
        context.race_def = GetRaceDefForMember(member_id);
        context.subrace_def = GetSubraceDefForMember(member_id);
        context.bloodline_def = GetBloodlineDefForMember(member_id);
        context.bloodline_stage_def = GetBloodlineStageDefForMember(member_id);
        context.ascension_def = GetAscensionDefForMember(member_id);
        context.ascension_stage_def = GetAscensionStageDefForMember(member_id);
        return context;
    }

    public GDictionary GetIdentitySummaryForMember(StringName member_id)
    {
        var member_state = GetMemberState(member_id);
        if (member_state == null)
            return new GDictionary();
        var race_def = GetRaceDefForMember(member_id);
        var subrace_def = GetSubraceDefForMember(member_id);
        var bloodline_def = GetBloodlineDefForMember(member_id);
        var bloodline_stage_def = GetBloodlineStageDefForMember(member_id);
        var ascension_def = GetAscensionDefForMember(member_id);
        var ascension_stage_def = GetAscensionStageDefForMember(member_id);
        return new GDictionary
        {
            ["race_label"] = _identity_def_label(race_def, member_state.race_id),
            ["subrace_label"] = _identity_def_label(subrace_def, member_state.subrace_id),
            ["origin_id"] = (string)member_state.origin_id,
            ["origin_name"] = GetOriginDefForMember(member_id)?.DisplayName ?? "",
            ["origin_description"] = GetOriginDefForMember(member_id)?.Description ?? "",
            ["age_years"] = member_state.age_years,
            ["biological_age_years"] = member_state.biological_age_years,
            ["astral_memory_years"] = member_state.astral_memory_years,
            ["natural_age_stage_label"] = _get_age_stage_display_label(
                member_state.age_profile_id,
                member_state.natural_age_stage_id
            ),
            ["effective_age_stage_label"] = _get_age_stage_display_label(
                member_state.age_profile_id,
                member_state.effective_age_stage_id
            ),
            ["effective_age_stage_source_type"] = (string)
                member_state.effective_age_stage_source_type,
            ["effective_age_stage_source_id"] = (string)member_state.effective_age_stage_source_id,
            ["body_size"] = member_state.body_size,
            ["body_size_category"] = (string)member_state.body_size_category,
            ["bloodline_label"] = _identity_def_label(bloodline_def, member_state.bloodline_id),
            ["bloodline_stage_label"] = _identity_def_label(
                bloodline_stage_def,
                member_state.bloodline_stage_id
            ),
            ["ascension_label"] = _identity_def_label(ascension_def, member_state.ascension_id),
            ["ascension_stage_label"] = _identity_def_label(
                ascension_stage_def,
                member_state.ascension_stage_id
            ),
            ["trait_summary"] = _build_identity_trait_summary_lines(
                race_def,
                subrace_def,
                GetAgeStageRuleForMember(member_id),
                bloodline_def,
                bloodline_stage_def,
                ascension_def,
                ascension_stage_def
            ),
            ["damage_resistances"] = _collect_identity_damage_resistances(race_def, subrace_def),
            ["save_advantage_tags"] = _collect_identity_save_tags(
                race_def?.SaveAdvantageTags,
                subrace_def?.SaveAdvantageTags
            ),
            ["save_disadvantage_tags"] = _collect_identity_save_tags(
                race_def?.SaveDisadvantageTags,
                subrace_def?.SaveDisadvantageTags
            ),
            ["save_immunity_tags"] = _collect_identity_save_tags(
                race_def?.SaveImmunityTags,
                subrace_def?.SaveImmunityTags
            ),
            ["racial_skill_lines"] = _build_identity_granted_skill_lines(
                race_def,
                subrace_def,
                bloodline_def,
                bloodline_stage_def,
                ascension_def,
                ascension_stage_def
            ),
        };
    }

    public bool ApplyBloodline(
        StringName member_id,
        StringName bloodline_id,
        StringName bloodline_stage_id
    )
    {
        var member_state = GetMemberState(member_id);
        if (
            !_bloodline_apply_service.ApplyBloodline(
                member_state,
                bloodline_id,
                bloodline_stage_id
            )
        )
            return false;
        _refresh_member_identity_after_apply(member_state);
        return true;
    }

    public bool RevokeBloodline(StringName member_id)
    {
        var member_state = GetMemberState(member_id);
        if (!_bloodline_apply_service.RevokeBloodline(member_state))
            return false;
        _refresh_member_identity_after_apply(member_state);
        return true;
    }

    public bool ApplyAscension(
        StringName member_id,
        StringName ascension_id,
        StringName ascension_stage_id,
        int current_world_step
    )
    {
        var member_state = GetMemberState(member_id);
        if (
            !_ascension_apply_service.ApplyAscension(
                member_state,
                ascension_id,
                ascension_stage_id,
                current_world_step
            )
        )
            return false;
        _refresh_member_identity_after_apply(member_state);
        return true;
    }

    public bool RevokeAscension(StringName member_id) => RevokeAscension(member_id, true);

    public bool RevokeAscension(StringName member_id, bool restore_original_race)
    {
        var member_state = GetMemberState(member_id);
        if (!_ascension_apply_service.RevokeAscension(member_state, restore_original_race))
            return false;
        _refresh_member_identity_after_apply(member_state);
        return true;
    }

    public bool AddStageAdvancementModifier(StringName member_id, StringName modifier_id)
    {
        var member_state = GetMemberState(member_id);
        if (
            !_stage_advancement_apply_service.AddStageAdvancementModifier(
                member_state,
                modifier_id
            )
        )
            return false;
        _refresh_member_identity_after_apply(member_state);
        return true;
    }

    public bool RemoveStageAdvancementModifier(StringName member_id, StringName modifier_id)
    {
        var member_state = GetMemberState(member_id);
        if (
            !_stage_advancement_apply_service.RemoveStageAdvancementModifier(
                member_state,
                modifier_id
            )
        )
            return false;
        _refresh_member_identity_after_apply(member_state);
        return true;
    }

    public bool GrantRacialSkill(
        StringName member_id,
        RacialGrantedSkillDefinition grant,
        StringName source_type,
        StringName source_id
    )
    {
        var member_state = GetMemberState(member_id);
        if (member_state == null || member_state.progression == null)
            return false;
        return BuildProgressionService(member_state.progression)
            .GrantRacialSkill(grant, source_type, source_id);
    }

    public PartyMemberState GetMemberState(StringName member_id) =>
        _party_state?.GetMemberState(member_id);

    public void SetMemberState(PartyMemberState member_state)
    {
        _party_state ??= new PartyState();
        if (member_state != null)
            _party_state.SetMemberState(member_state);
    }

    public List<PendingCharacterReward> GetPendingCharacterRewards() =>
        ClonePendingCharacterRewardList(_party_state?.pending_character_rewards);

    public List<QuestState> GetActiveQuestStates() =>
        _quest_progress_service?.GetActiveQuestsTyped() ?? new List<QuestState>();

    public List<QuestState> GetClaimableQuestStates() =>
        _quest_progress_service?.GetClaimableQuestsTyped() ?? new List<QuestState>();

    public List<QuestState> GetFailedQuestStates() =>
        _quest_progress_service?.GetFailedQuestsTyped() ?? new List<QuestState>();

    public GStringNameArray GetClaimableQuestIds() =>
        ToStringNameArray(_quest_progress_service?.GetClaimableQuestIdsTyped());

    public GStringNameArray GetCompletedQuestIds() =>
        ToStringNameArray(_quest_progress_service?.GetCompletedQuestIdsTyped());

    public bool AcceptQuest(StringName quest_id) => AcceptQuest(quest_id, -1, false);

    public bool AcceptQuest(StringName quest_id, int world_step) =>
        AcceptQuest(quest_id, world_step, false);

    public bool AcceptQuest(StringName quest_id, int world_step, bool allow_reaccept)
    {
        if (_quest_progress_service == null)
            return false;
        var accepted = _quest_progress_service.AcceptQuest(quest_id, world_step, allow_reaccept);
        _party_state = _quest_progress_service.GetPartyState();
        return accepted;
    }

    public bool CompleteQuest(StringName quest_id) => CompleteQuest(quest_id, -1);

    public bool CompleteQuest(StringName quest_id, int world_step)
    {
        if (_quest_progress_service == null)
            return false;
        var completed = _quest_progress_service.CompleteQuest(quest_id, world_step);
        _party_state = _quest_progress_service.GetPartyState();
        return completed;
    }

    public bool AbandonQuest(StringName quest_id)
    {
        if (_quest_progress_service == null)
            return false;
        bool abandoned = _quest_progress_service.AbandonQuest(quest_id);
        if (abandoned)
            _party_state = _quest_progress_service.GetPartyState();
        return abandoned;
    }

    internal bool FailQuest(QuestFailureRequest request)
    {
        if (_quest_progress_service == null)
            return false;
        bool failed = _quest_progress_service.FailQuest(request);
        _party_state = _quest_progress_service.GetPartyState();
        return failed;
    }

    internal QuestSubmitItemResultData SubmitItemObjectiveTyped(
        StringName quest_id,
        StringName objective_id,
        int world_step
    )
    {
        var submission_preview = PreviewQuestSubmitItemObjective(quest_id, objective_id);
        if (!submission_preview.Ok)
        {
            return QuestSubmitItemResultData.Failed(
                string.IsNullOrEmpty(submission_preview.ErrorCode)
                    ? "objective_not_found"
                    : submission_preview.ErrorCode,
                submission_preview.ObjectiveId?.ToString() ?? "",
                submission_preview.ItemId,
                submission_preview.TargetValue,
                submission_preview.RequiredQuantity
            );
        }

        var resolved_objective_id = submission_preview.ObjectiveId;
        var item_id = submission_preview.ItemId;
        var target_value = submission_preview.TargetValue;
        var required_quantity = submission_preview.RequiredQuantity;
        if (
            resolved_objective_id == ""
            || item_id == ""
            || target_value <= 0
            || required_quantity <= 0
        )
        {
            return QuestSubmitItemResultData.Failed(
                "invalid_submit_item_objective",
                resolved_objective_id.ToString(),
                item_id,
                target_value,
                required_quantity
            );
        }

        var warehouse_state_before =
            _party_state != null && _party_state.warehouse_state != null
                ? _party_state.warehouse_state.DuplicateState()
                : null;
        var withdraw_item_ids = _build_repeated_item_ids(item_id, required_quantity);
        var warehouse_commit = _party_warehouse_service.CommitBatchSwapTyped(
            withdraw_item_ids,
            new List<StringName>()
        );
        if (!warehouse_commit.Allowed)
        {
            string errorCode =
                warehouse_commit.ErrorCode == "warehouse_missing_item"
                    ? "submit_item_missing_inventory"
                    : "submit_item_commit_failed";
            return QuestSubmitItemResultData.Failed(
                errorCode,
                resolved_objective_id.ToString(),
                item_id,
                target_value,
                required_quantity
            );
        }

        QuestProgressApplyResultData summary = ApplyDirectQuestProgressTyped(
            quest_id,
            resolved_objective_id,
            required_quantity,
            world_step,
            true,
            target_value,
            new QuestProgressEventContextData
            {
                ItemId = item_id,
                SubmittedQuantity = required_quantity,
            }
        );
        if (!summary.ContainsProgressedQuest(quest_id))
        {
            if (_party_state != null)
                _party_state.warehouse_state = warehouse_state_before;
            _party_warehouse_service.Setup(
                _party_state,
                _item_def_index,
                _equipment_instance_id_allocator
            );
            _quest_progress_service.Setup(
                _party_state,
                _quest_def_index,
                _has_quest_def_catalog
            );
            return QuestSubmitItemResultData.Failed(
                "quest_progress_failed",
                resolved_objective_id.ToString(),
                item_id,
                target_value,
                required_quantity
            );
        }

        return QuestSubmitItemResultData.Success(
            item_id,
            resolved_objective_id.ToString(),
            target_value,
            required_quantity,
            required_quantity,
            summary.CloneAcceptedQuestIds(),
            summary.CloneProgressedQuestIds(),
            summary.CloneClaimableQuestIds(),
            summary.CloneCompletedQuestIds()
        );
    }

    internal QuestClaimResultData ClaimQuestRewardTyped(
        StringName quest_id,
        int world_step,
        WorldUniqueEquipmentPoolState uniqueEquipmentPool = null,
        Func<StringName, bool> canAcquireUniqueEquipment = null
    )
    {
        if (_party_state == null || quest_id == "")
            return QuestClaimResultData.Failed("invalid_quest_id");
        if (!_party_state.HasClaimableQuest(quest_id))
            return QuestClaimResultData.Failed("quest_not_claimable");
        var quest_reward_data = _resolve_quest_reward_data(quest_id);
        if (!quest_reward_data.Found)
            return QuestClaimResultData.Failed("quest_def_missing");
        if (!string.IsNullOrEmpty(quest_reward_data.ErrorCode))
            return QuestClaimResultData.Failed(quest_reward_data.ErrorCode);
        var reward_preview = _preview_quest_reward_claim(quest_id, quest_reward_data,
            uniqueEquipmentPool, canAcquireUniqueEquipment);
        if (!reward_preview.Ok)
        {
            return QuestClaimResultData.Failed(
                string.IsNullOrEmpty(reward_preview.ErrorCode)
                    ? "invalid_reward_entry"
                    : reward_preview.ErrorCode,
                reward_preview.CloneUnsupportedRewardTypes()
            );
        }

        var reward_item_ids = reward_preview.CloneWarehouseDepositItemIds();
        var warehouse_state_before = _party_state.warehouse_state?.DuplicateState();
        string depositError = BuildQuestRewardDeposits(reward_item_ids, uniqueEquipmentPool,
            canAcquireUniqueEquipment, out var deposits, out var uniqueItemIds);
        if (depositError.Length > 0)
            return QuestClaimResultData.Failed(depositError);
        WorldUniqueEquipmentPoolState uniquePoolBefore = uniqueItemIds.Count > 0
            ? uniqueEquipmentPool.DuplicateState() : null;
        var gold_before_claim = _party_state.GetGold();
        try
        {
            foreach (StringName itemId in uniqueItemIds)
                if (!uniqueEquipmentPool.TryTakeReserveByItem(itemId, out _))
                {
                    uniqueEquipmentPool.RestoreFrom(uniquePoolBefore);
                    return QuestClaimResultData.Failed("unique_equipment_unavailable");
                }
            if (reward_item_ids.Count > 0)
            {
                var warehouse_commit = _party_warehouse_service.CommitBatchSwapEntriesTyped(
                    Array.Empty<PartyWarehouseService.WarehouseBatchItemEntry>(),
                    deposits
                );
                if (!warehouse_commit.Allowed)
                {
                    if (uniquePoolBefore != null)
                        uniqueEquipmentPool.RestoreFrom(uniquePoolBefore);
                    return QuestClaimResultData.Failed(
                        _resolve_quest_reward_warehouse_error_code(
                        warehouse_commit.ErrorCode
                        )
                    );
                }
            }

            var gold_delta = reward_preview.GoldDelta;
            if (gold_delta > 0)
                _party_state.AddGold(gold_delta);
            if (
                _quest_progress_service == null
                || !_quest_progress_service.ClaimReward(quest_id, world_step)
            )
            {
                if (gold_delta > 0)
                    _party_state.SetGold(gold_before_claim);
                _party_state.warehouse_state = warehouse_state_before;
                if (uniquePoolBefore != null)
                    uniqueEquipmentPool.RestoreFrom(uniquePoolBefore);
                return QuestClaimResultData.Failed("quest_claim_failed");
            }
            _party_state = _quest_progress_service.GetPartyState();

            var pending_character_rewards = reward_preview.ClonePendingCharacterRewards();
            if (pending_character_rewards.Count > 0)
                EnqueuePendingCharacterRewardsTyped(pending_character_rewards);
            return QuestClaimResultData.Success(
                gold_delta,
                reward_preview.CloneItemRewardsPlain(),
                RuntimePlainPayload.NormalizeDictionaryArray(
                    _pending_character_rewards_to_dicts(pending_character_rewards),
                    "CharacterManagementModule.pending_character_rewards"
                )
            );
        }
        catch
        {
            _party_state.SetGold(gold_before_claim);
            _party_state.warehouse_state = warehouse_state_before;
            if (uniquePoolBefore != null)
                uniqueEquipmentPool.RestoreFrom(uniquePoolBefore);
            throw;
        }
    }

    internal QuestProgressApplyResultData ApplyDirectQuestProgressTyped(
        StringName quest_id,
        StringName objective_id,
        int progress_delta,
        int world_step,
        bool has_target_value,
        int target_value,
        QuestProgressEventContextData context_data
    )
    {
        if (_quest_progress_service == null)
            return new QuestProgressApplyResultData();
        QuestProgressApplyResultData summary = _quest_progress_service.ApplyDirectProgressTyped(
            quest_id,
            objective_id,
            progress_delta,
            world_step,
            has_target_value,
            target_value,
            context_data
        );
        _party_state = _quest_progress_service.GetPartyState();
        return summary;
    }

    internal QuestProgressApplyResultData ApplyQuestProgressEventsTyped(
        IEnumerable<QuestProgressService.QuestProgressEventData> event_options
    )
    {
        if (_quest_progress_service == null)
            return new QuestProgressApplyResultData();
        var summary = _quest_progress_service.ApplyQuestProgressEventsTyped(event_options);
        _party_state = _quest_progress_service.GetPartyState();
        return summary;
    }

    internal void EnqueuePendingCharacterRewardsTyped(
        IEnumerable<PendingCharacterReward> rewards
    )
    {
        _party_state ??= new PartyState();
        if (rewards == null)
            return;
        foreach (PendingCharacterReward reward in rewards)
        {
            var normalizedReward = _normalize_pending_character_reward_option(reward);
            if (normalizedReward == null || normalizedReward.IsEmpty())
                continue;
            _party_state.EnqueuePendingCharacterReward(normalizedReward.DuplicateState());
        }
    }

    public AttributeSnapshot GetMemberAttributeSnapshot(StringName member_id)
    {
        var member_state = GetMemberState(member_id);
        return member_state == null || member_state.progression == null
            ? new AttributeSnapshot()
            : _build_attribute_service(member_state).GetSnapshot();
    }

    public AttributeSnapshot GetMemberAttributeSnapshotForEquipmentView(
        StringName member_id,
        EquipmentState equipment_view
    )
    {
        var member_state = GetMemberState(member_id);
        return member_state == null || member_state.progression == null
            ? new AttributeSnapshot()
            : _build_attribute_service(member_state, equipment_view ?? new EquipmentState())
                .GetSnapshot();
    }

    internal WeaponProjection GetMemberWeaponProjectionTyped(StringName member_id)
    {
        var member_state = GetMemberState(member_id);
        return member_state == null
            ? new WeaponProjection()
            : GetMemberWeaponProjectionForEquipmentViewTyped(member_id, member_state.equipment_state);
    }

    public WeaponProjection GetMemberWeaponProjectionForEquipmentViewTyped(
        StringName member_id,
        EquipmentState equipment_view
    )
    {
        var member_state = GetMemberState(member_id);
        if (member_state == null)
            return new WeaponProjection();
        var resolved_equipment_view = equipment_view ?? new EquipmentState();
        StringName mainHandEntrySlot = resolved_equipment_view.GetEntrySlotForSlot("main_hand");
        EquipmentEntryState mainHandEntry = mainHandEntrySlot != ""
            ? resolved_equipment_view.GetEntry(mainHandEntrySlot)
            : null;
        var weapon_item_id = ProgressionDataUtils.to_string_name(
            mainHandEntry?.item_id ?? new StringName("")
        );
        if (weapon_item_id == "")
            return _build_unarmed_weapon_projection();
        ItemDefinition itemDefinition = GetItemDef(weapon_item_id);
        if (itemDefinition == null || !itemDefinition.IsWeapon())
            return new WeaponProjection();
        if (
            !EquipmentRules.IsActiveEquipmentEntry(
                mainHandEntrySlot,
                resolved_equipment_view,
                mainHandEntry,
                itemDefinition
            )
        )
        {
            return _build_unarmed_weapon_projection();
        }
        return _build_weapon_projection_from_item_definition(
            itemDefinition,
            resolved_equipment_view
        );
    }

    public BattleEffectiveTraitProjection BuildEffectiveTraitProjectionForEquipmentView(
        StringName member_id,
        EquipmentState equipment_view
    )
    {
        if (_character_trait_service == null || member_id == "")
            return BattleEffectiveTraitProjection.Empty;

        EffectiveTraitSet set = _character_trait_service.BuildEffectiveTraits(
            member_id,
            equipment_view
        );
        return new BattleEffectiveTraitProjection(set.ToBattleEffectiveInstances());
    }

    public StringName GetMemberWeaponPhysicalDamageTag(StringName member_id)
    {
        WeaponProjection projection = GetMemberWeaponProjectionTyped(member_id);
        if (projection == null || projection.IsEmpty())
            return "";
        return ProgressionDataUtils.to_string_name(projection.weapon_physical_damage_tag);
    }

    private WeaponProjection _build_weapon_projection_from_item_definition(
        ItemDefinition itemDefinition,
        EquipmentState equipment_state
    )
    {
        if (itemDefinition == null || !itemDefinition.IsWeapon())
            return new WeaponProjection();
        WeaponProfileDefinition profile = itemDefinition.WeaponProfile;
        if (profile == null)
            return new WeaponProjection();
        WeaponDice one_handed_dice = _weapon_dice_to_typed(profile.OneHandedDice);
        WeaponDice two_handed_dice = _weapon_dice_to_typed(profile.TwoHandedDice);
        var properties = _weapon_profile_properties(profile);
        var is_versatile = properties.Contains(new StringName("versatile"));
        var uses_two_hands = _resolve_weapon_uses_two_hands(
            itemDefinition,
            equipment_state,
            one_handed_dice,
            two_handed_dice,
            is_versatile
        );
        return new WeaponProjection
        {
            weapon_profile_kind = BattleUnitState.ToStringName(BattleWeaponProfileKind.Equipped),
            weapon_item_id = itemDefinition.ItemId,
            weapon_instance_id = ProgressionDataUtils.to_string_name(
                equipment_state?.GetEquippedInstanceId("main_hand")
            ),
            weapon_profile_type_id = ProgressionDataUtils.to_string_name(
                profile.WeaponTypeId
            ),
            weapon_range_type = itemDefinition.GetWeaponRangeType(),
            weapon_family = ProgressionDataUtils.to_string_name(profile.Family),
            weapon_current_grip = _resolve_weapon_current_grip(
                one_handed_dice,
                two_handed_dice,
                uses_two_hands
            ),
            weapon_attack_range = Mathf.Max(profile.AttackRange, 0),
            weapon_one_handed_dice = one_handed_dice,
            weapon_two_handed_dice = two_handed_dice,
            weapon_is_versatile = is_versatile,
            weapon_uses_two_hands = uses_two_hands,
            weapon_is_heavy = properties.Contains(new StringName("heavy")),
            weapon_physical_damage_tag = itemDefinition.GetWeaponPhysicalDamageTag(),
            weapon_damage_nature = profile.DamageNature,
            weapon_material = profile.Material,
        };
    }

    private static WeaponProjection _build_unarmed_weapon_projection() =>
        new()
        {
            weapon_profile_kind = BattleUnitState.ToStringName(BattleWeaponProfileKind.Unarmed),
            weapon_item_id = "",
            weapon_profile_type_id = "unarmed",
            weapon_range_type = "melee",
            weapon_family = "unarmed",
            weapon_current_grip = BattleUnitState.ToStringName(BattleWeaponGripKind.OneHanded),
            weapon_attack_range = 1,
            weapon_one_handed_dice = new WeaponDice
            {
                dice_count = 1,
                dice_sides = 4,
                flat_bonus = 0,
            },
            weapon_two_handed_dice = new WeaponDice(),
            weapon_is_versatile = false,
            weapon_uses_two_hands = false,
            weapon_physical_damage_tag = ItemDefinition.ToStringName(
                WeaponPhysicalDamageTagKind.Blunt
            ),
            weapon_damage_nature = DamageNatureKind.Nonmagical,
        };

    private bool _resolve_weapon_uses_two_hands(
        ItemDefinition itemDefinition,
        EquipmentState equipment_state,
        WeaponDice one_handed_dice,
        WeaponDice two_handed_dice,
        bool is_versatile
    )
    {
        if (itemDefinition == null)
            return false;
        var occupied_slots = itemDefinition.GetFinalOccupiedSlotIdsTyped("main_hand");
        if (occupied_slots.Contains(new StringName("off_hand")))
            return true;
        if ((one_handed_dice == null || one_handed_dice.IsEmpty()) && two_handed_dice != null && !two_handed_dice.IsEmpty())
            return true;
        if (is_versatile && two_handed_dice != null && !two_handed_dice.IsEmpty())
            return _is_off_hand_free_for_versatile(equipment_state);
        return false;
    }

    private static StringName _resolve_weapon_current_grip(
        WeaponDice one_handed_dice,
        WeaponDice two_handed_dice,
        bool uses_two_hands
    )
    {
        if (uses_two_hands)
            return BattleUnitState.ToStringName(BattleWeaponGripKind.TwoHanded);
        if (one_handed_dice != null && !one_handed_dice.IsEmpty())
            return BattleUnitState.ToStringName(BattleWeaponGripKind.OneHanded);
        if (two_handed_dice != null && !two_handed_dice.IsEmpty())
            return BattleUnitState.ToStringName(BattleWeaponGripKind.TwoHanded);
        return "none";
    }

    private static bool _is_off_hand_free_for_versatile(EquipmentState equipment_state) =>
        equipment_state == null
        || ProgressionDataUtils.to_string_name(equipment_state.GetEntrySlotForSlot("off_hand"))
            == "";

    private static List<StringName> _weapon_profile_properties(WeaponProfileDefinition profile) =>
        profile?.GetPropertiesTyped() ?? new List<StringName>();

    private static WeaponDice _weapon_dice_to_typed(
        WeaponDamageDiceDefinition diceDefinition
    ) => WeaponDice.FromDefinition(diceDefinition);

    public bool LearnSkill(StringName member_id, StringName skill_id) =>
        LearnSkillTyped(member_id, skill_id);

    internal bool LearnSkillTyped(
        StringName member_id,
        StringName skill_id,
        LearnSkillOptionsData options = null
    ) => _learn_skill_internal(member_id, skill_id, null, options ?? new LearnSkillOptionsData());

    PracticeSkillLearnStatus ICharacterSkillLearningGateway.GetPracticeSkillLearnStatus(
        StringName memberId,
        StringName skillId
    ) => GetPracticeSkillLearnStatusTyped(memberId, skillId);

    bool ICharacterSkillLearningGateway.LearnSkill(
        StringName memberId,
        StringName skillId,
        bool confirmPracticeReplacement
    ) =>
        LearnSkillTyped(
            memberId,
            skillId,
            new LearnSkillOptionsData(confirmPracticeReplacement)
        );

    public bool LearnKnowledge(StringName member_id, StringName knowledge_id) =>
        _learn_knowledge_internal(member_id, knowledge_id);

    public PracticeSkillLearnStatus GetPracticeSkillLearnStatusTyped(
        StringName member_id,
        StringName skill_id
    )
    {
        var member_state = GetMemberState(member_id);
        if (member_state == null || member_state.progression is not UnitProgress progression)
            return PracticeSkillLearnStatus.NonPractice();
        return ValidatePracticeLearning(member_state, skill_id,
            _build_practice_growth_service().GetSkillLearnedStatusTyped(skill_id, progression));
    }

    public DailyPracticeGrowthResult ApplyDailyPracticeGrowthTyped(int days_elapsed)
    {
        if (_party_state == null || days_elapsed <= 0)
            return new DailyPracticeGrowthResult(false, days_elapsed, new GStringNameArray());
        int start = 0;
        foreach (string id in _party_state.member_states.GetSortedIdStrings())
        {
            var state = GetMemberState(new StringName(id))?.progression?.PracticeState;
            if (state != null) start = System.Math.Max(start, System.Math.Max(state.Mp.LastSettledWorldStep, state.Aura.LastSettledWorldStep));
        }
        AdvancePracticeAndNaturalProgression(start, checked(start + days_elapsed * WorldTimeSystem.StepsPerDay));
        return new DailyPracticeGrowthResult(true, days_elapsed,
            _party_state.member_states.GetSortedIdStrings().ConvertAll(id => new StringName(id)));
    }

    private bool _learn_skill_internal(
        StringName member_id,
        StringName skill_id,
        CharacterProgressionDelta delta = null,
        LearnSkillOptionsData options = null
    )
    {
        var member_state = GetMemberState(member_id);
        if (member_state == null || member_state.progression is not UnitProgress progression)
            return false;

        options ??= new LearnSkillOptionsData();
        var practice_service = _build_practice_growth_service();
        var practice_status = ValidatePracticeLearning(member_state, skill_id,
            practice_service.GetSkillLearnedStatusTyped(skill_id, progression));
        var progression_service = BuildProgressionService(progression);
        if (practice_status.IsPracticeSkill && !practice_status.CanLearn)
            return false;

        if (!progression_service.LearnSkill(skill_id))
            return false;
        if (practice_status.IsPracticeSkill)
        {
            bool firstPool = practice_service.InjectFirstUnlockStartingValues(member_state, practice_status.TrackType);
            if (firstPool)
            {
                var resource = practice_status.TrackType == (StringName)"meditation"
                    ? PracticeGrowthResource.Mp : PracticeGrowthResource.Aura;
                StringName attribute = PracticeGrowthService.ResourceAttribute(resource);
                int seed = System.Math.Min(GetPermanentPracticeAttributes(member_id).GetValue(attribute),
                    GetMemberAttributeSnapshot(member_id).GetValue(attribute));
                if (resource == PracticeGrowthResource.Mp) member_state.SetCurrentMp(seed);
                else member_state.SetCurrentAura(seed);
            }
            _clamp_member_vitals_to_current_attribute_snapshot(member_state);
            PracticeGrowthService.SyncAuraActivationUnlock(progression, _skill_definition_index);
        }
        var achievement_ids = RecordAchievementEvent(member_id, "skill_learned", 1, skill_id);
        delta?.AppendUnlockedAchievementIds(achievement_ids);
        PromotionAvailabilityRevision++;
        return true;
    }

    private bool _learn_knowledge_internal(
        StringName member_id,
        StringName knowledge_id,
        CharacterProgressionDelta delta = null
    )
    {
        var member_state = GetMemberState(member_id);
        if (member_state == null || member_state.progression is not UnitProgress progression)
            return false;
        var progression_service = BuildProgressionService(progression);
        if (!progression_service.LearnKnowledge(knowledge_id))
            return false;
        PromotionAvailabilityRevision++;
        var achievement_ids = RecordAchievementEvent(
            member_id,
            "knowledge_learned",
            1,
            knowledge_id
        );
        delta?.AppendUnlockedAchievementIds(achievement_ids);
        return true;
    }

    internal int GrantPracticeMasteryCentipoints(UnitProgress progress, StringName skillId, int centipoints)
    {
        if (centipoints <= 0 || !progress.PracticeState.MethodStates.TryGetValue(skillId, out var method)
            || progress.GetSkillProgress(skillId) is not { is_learned: true } skillProgress)
            return 0;

        int adjusted = ResolveSkillMasteryGain(progress.unit_id, centipoints);
        int combined = (int)System.Math.Min(int.MaxValue, (long)adjusted + method.MasteryCentipointRemainder);
        if (skillProgress.skill_level >= 5)
        {
            method.MasteryCentipointRemainder = 0;
            return combined;
        }

        // One stored unit is half of a raw point for every practice method.
        const int centipointsPerUnit = 50;
        int units = combined / centipointsPerUnit;
        int remainder = combined % centipointsPerUnit;
        int previousMastery = skillProgress.total_mastery_earned;
        int overflow = units > 0
            ? BuildProgressionService(progress).GrantPracticeMasteryUnits(skillId, units)
            : 0;
        int acceptedPoints = skillProgress.total_mastery_earned / 2 - previousMastery / 2;
        if (acceptedPoints > 0)
            RecordAchievementEventTyped(progress.unit_id, "skill_mastery_gained", acceptedPoints, skillId, null);
        if (skillProgress.skill_level >= 5)
        {
            ImprintMaxLevelPracticeAffixes(progress, skillId);
            method.MasteryCentipointRemainder = 0;
            return checked(overflow * centipointsPerUnit + remainder);
        }
        method.MasteryCentipointRemainder = remainder;
        return 0;
    }

    private void ImprintMaxLevelPracticeAffixes(UnitProgress progress, StringName skillId)
    {
        if (progress.GetSkillProgress(skillId) is not { is_learned: true, skill_level: 5 }
            || _practice_definitions == null
            || !_practice_definitions.Methods.TryGetValue(skillId, out var method))
            return;
        PracticeSlotRules.ImprintMaxLevelAffixes(method, method.DefaultSlotAffixIds.Count - 1,
            progress.PracticeState.ComprehendedAffixIds);
    }

    public CharacterProgressionDelta GrantBattleMastery(
        StringName member_id,
        StringName skill_id,
        int amount
    ) =>
        GrantSkillMasteryFromSource(
            member_id,
            skill_id,
            amount,
            "battle",
            _build_default_source_label("battle")
        );

    public CharacterProgressionDelta GrantSkillMasteryFromSource(
        StringName member_id,
        StringName skill_id,
        int amount,
        StringName source_type
    ) => GrantSkillMasteryFromSource(member_id, skill_id, amount, source_type, "", "", true);

    public CharacterProgressionDelta GrantSkillMasteryFromSource(
        StringName member_id,
        StringName skill_id,
        int amount,
        StringName source_type,
        string source_label
    ) =>
        GrantSkillMasteryFromSource(
            member_id,
            skill_id,
            amount,
            source_type,
            source_label,
            "",
            true
        );

    public CharacterProgressionDelta GrantSkillMasteryFromSource(
        StringName member_id,
        StringName skill_id,
        int amount,
        StringName source_type,
        string source_label,
        string reason_text
    ) =>
        GrantSkillMasteryFromSource(
            member_id,
            skill_id,
            amount,
            source_type,
            source_label,
            reason_text,
            true
        );

    public CharacterProgressionDelta GrantSkillMasteryFromSource(
        StringName member_id,
        StringName skill_id,
        int amount,
        StringName source_type,
        string source_label,
        string reason_text,
        bool emit_achievement_event
    ) =>
        _grant_skill_mastery_internal(
            member_id,
            skill_id,
            amount,
            source_type,
            string.IsNullOrEmpty(source_label)
                ? _build_default_source_label(source_type)
                : source_label,
            reason_text,
            emit_achievement_event
        );

    public GStringNameArray RecordAchievementEvent(StringName member_id, StringName event_type)
    {
        using GDictionary meta = new();
        return RecordAchievementEvent(member_id, event_type, 1, "", meta);
    }

    public GStringNameArray RecordAchievementEvent(
        StringName member_id,
        StringName event_type,
        int amount
    )
    {
        using GDictionary meta = new();
        return RecordAchievementEvent(member_id, event_type, amount, "", meta);
    }

    public GStringNameArray RecordAchievementEvent(
        StringName member_id,
        StringName event_type,
        int amount,
        StringName subject_id
    )
    {
        using GDictionary meta = new();
        return RecordAchievementEvent(member_id, event_type, amount, subject_id, meta);
    }

    public GStringNameArray RecordAchievementEvent(
        StringName member_id,
        StringName event_type,
        int amount,
        StringName subject_id,
        GDictionary meta
    ) => new(RecordAchievementEventTyped(member_id, event_type, amount, subject_id, meta));

    IReadOnlyList<StringName> IBattleRatingCharacterGateway.RecordAchievementEvent(
        StringName member_id,
        StringName event_type,
        int amount
    )
    {
        using GDictionary meta = new();
        return RecordAchievementEventTyped(member_id, event_type, amount, "", meta);
    }

    IReadOnlyList<StringName> IBattleRuntimeCharacterGateway.RecordAchievementEvent(
        StringName member_id,
        StringName event_type,
        int amount,
        StringName subject_id,
        GDictionary meta
    ) => RecordAchievementEventTyped(member_id, event_type, amount, subject_id, meta);

    private IReadOnlyList<StringName> RecordAchievementEventTyped(
        StringName member_id,
        StringName event_type,
        int amount,
        StringName subject_id,
        GDictionary meta
    )
    {
        var unlocked_ids = new List<StringName>();
        if (member_id == "" || event_type == "" || amount <= 0)
            return unlocked_ids;
        var member_state = GetMemberState(member_id);
        if (member_state == null || member_state.progression is not UnitProgress progression)
            return unlocked_ids;
        using GDictionary fallbackMeta = meta == null ? new GDictionary() : null;
        GDictionary effectiveMeta = meta ?? fallbackMeta;

        foreach (var achievement_def in _get_matching_achievement_defs(event_type, subject_id))
        {
            if (achievement_def == null)
                continue;
            var progress_state = progression.GetAchievementProgressState(
                achievement_def.AchievementId
            );
            if (progress_state == null)
                progress_state = new AchievementProgressState
                {
                    achievement_id = achievement_def.AchievementId,
                };
            if (progress_state.is_unlocked)
                continue;
            progress_state.current_value += amount;
            if (progress_state.current_value >= achievement_def.Threshold)
            {
                _finalize_achievement_unlock(
                    member_state,
                    achievement_def,
                    progress_state,
                    effectiveMeta
                );
                if (!unlocked_ids.Contains(achievement_def.AchievementId))
                    unlocked_ids.Add(achievement_def.AchievementId);
            }
            progression.SetAchievementProgressState(progress_state);
        }
        return unlocked_ids;
    }

    public bool UnlockAchievement(StringName member_id, StringName achievement_id) =>
        UnlockAchievement(member_id, achievement_id, new GDictionary());

    public bool UnlockAchievement(
        StringName memberId,
        StringName achievementId,
        string summaryText = ""
    )
    {
        GDictionary meta = new();
        if (!string.IsNullOrEmpty(summaryText))
            meta["summary_text"] = summaryText;
        return UnlockAchievement(memberId, achievementId, meta);
    }

    public bool UnlockAchievement(
        StringName member_id,
        StringName achievement_id,
        GDictionary meta
    )
    {
        if (member_id == "" || achievement_id == "")
            return false;
        var member_state = GetMemberState(member_id);
        if (member_state == null || member_state.progression is not UnitProgress progression)
            return false;
        var achievement_def = GetAchievementDef(achievement_id);
        if (achievement_def == null)
            return false;
        var progress_state = progression.GetAchievementProgressState(achievement_id);
        if (progress_state == null)
            progress_state = new AchievementProgressState { achievement_id = achievement_id };
        if (progress_state.is_unlocked)
        {
            progression.SetAchievementProgressState(progress_state);
            return false;
        }
        progress_state.current_value = Mathf.Max(
            progress_state.current_value,
            Mathf.Max(achievement_def.Threshold, 1)
        );
        _finalize_achievement_unlock(
            member_state,
            achievement_def,
            progress_state,
            meta ?? new GDictionary()
        );
        progression.SetAchievementProgressState(progress_state);
        return true;
    }

    public PendingCharacterReward BuildPendingCharacterReward(
        StringName member_id,
        StringName reward_id,
        StringName source_type,
        StringName source_id,
        string source_label,
        IEnumerable<PendingCharacterRewardEntry> entry_options
    ) =>
        BuildPendingCharacterReward(
            member_id,
            reward_id,
            source_type,
            source_id,
            source_label,
            entry_options,
            ""
        );

    public PendingCharacterReward BuildPendingCharacterReward(
        StringName member_id,
        StringName reward_id,
        StringName source_type,
        StringName source_id,
        string source_label,
        IEnumerable<PendingCharacterRewardEntry> entry_options,
        string summary_text
    )
    {
        var member_state = GetMemberState(member_id);
        if (member_state == null || member_state.progression == null)
            return null;
        if (_has_unsupported_pending_character_entry_type(entry_options))
            return null;

        var reward = new PendingCharacterReward
        {
            reward_id =
                reward_id != ""
                    ? reward_id
                    : _build_reward_id(member_id, source_id != "" ? source_id : source_type),
            member_id = member_id,
            member_name = !string.IsNullOrEmpty(member_state.display_name)
                ? member_state.display_name
                : (string)member_id,
            source_type = source_type,
            source_id = source_id != "" ? source_id : source_type,
            source_label = !string.IsNullOrEmpty(source_label)
                ? source_label
                : _build_default_source_label(source_type),
            summary_text = summary_text,
            entries = _normalize_pending_character_entries(entry_options),
        };
        return reward.IsEmpty() ? null : reward;
    }

    private void _finalize_achievement_unlock(
        PartyMemberState member_state,
        AchievementDefinition achievement_def,
        AchievementProgressState progress_state,
        GDictionary meta
    )
    {
        if (member_state == null || achievement_def == null || progress_state == null)
            return;
        progress_state.is_unlocked = true;
        progress_state.unlocked_at_unix_time = (int)Time.GetUnixTimeFromSystem();
        var reward = _build_achievement_pending_reward(
            member_state,
            achievement_def,
            meta ?? new GDictionary()
        );
        if (reward != null && !reward.IsEmpty())
            EnqueuePendingCharacterRewardsTyped(new[] { reward });
    }

    public PendingCharacterReward BuildPendingSkillMasteryReward(
        StringName member_id,
        StringName source_type,
        string source_label,
        IEnumerable<PendingCharacterRewardEntry> entry_options
    ) =>
        BuildPendingSkillMasteryReward(
            member_id,
            source_type,
            source_label,
            entry_options,
            ""
        );

    public PendingCharacterReward BuildPendingSkillMasteryReward(
        StringName member_id,
        StringName source_type,
        string source_label,
        IEnumerable<PendingCharacterRewardEntry> entry_options,
        string summary_text
    )
    {
        var member_state = GetMemberState(member_id);
        if (member_state == null || member_state.progression is not UnitProgress progression)
            return null;
        var reward = new PendingCharacterReward
        {
            reward_id = _build_reward_id(member_id, source_type),
            member_id = member_id,
            member_name = !string.IsNullOrEmpty(member_state.display_name)
                ? member_state.display_name
                : (string)member_id,
            source_type = source_type,
            source_id = source_type,
            source_label = !string.IsNullOrEmpty(source_label)
                ? source_label
                : _build_default_source_label(source_type),
            summary_text = summary_text,
            entries = _normalize_pending_skill_mastery_entries(
                progression,
                entry_options,
                source_type
            ),
        };
        return reward.IsEmpty() ? null : reward;
    }

    public CharacterProgressionDelta ApplyPendingCharacterReward(PendingCharacterReward reward)
    {
        // Maturity rewards must come from the canonical queue. Replaying a consumed
        // confirmation or changing the caller's copy cannot award growth twice.
        if (HasRacialGrowthReward(reward))
        {
            var queued = _party_state.GetPendingCharacterReward(reward.reward_id);
            if (queued == null || queued.member_id != reward.member_id)
                return _new_delta(reward.member_id);
            if (!HasValidRacialGrowthRewards(queued.member_id, queued.entries))
            {
                // An identity change can invalidate a previously queued reward.
                // Consume that stale offer through the same save/rollback transaction.
                _remove_pending_character_reward_if_present(queued.reward_id);
                GameLog.Warning("角色身份已不满足种族成长奖励，已跳过该批奖励。",
                    "progression.racial_growth_reward_invalid", "progression");
                return _new_delta(queued.member_id);
            }
            reward = queued;
        }
        var normalized_reward = _normalize_pending_character_reward_option(
            reward,
            true
        );
        var member_id = normalized_reward?.member_id ?? "";
        var delta = _new_delta(member_id);
        var member_state = GetMemberState(member_id);
        if (normalized_reward == null || normalized_reward.IsEmpty())
            return delta;
        if (member_state == null || member_state.progression is not UnitProgress progression)
        {
            _remove_pending_character_reward_if_present(normalized_reward.reward_id);
            return delta;
        }

        var before_skill_levels = _capture_skill_levels(progression);
        var before_granted_skill_ids = _capture_granted_skill_ids(progression);
        var before_profession_ranks = _capture_profession_ranks(progression);
        delta.character_level_before = progression.character_level;
        delta.AddUnlockedAchievementId(
            normalized_reward.source_type == RewardTypeAchievement
                ? normalized_reward.source_id
                : ""
        );

        var attribute_service = _build_attribute_service(member_state);
        var attribute_growth_service = new AttributeGrowthService();
        attribute_growth_service.Setup(progression);
        var mastery_source_type = _resolve_mastery_source_type(normalized_reward.source_type);
        var applied_any = false;

        foreach (var entry in _sort_pending_reward_entries(normalized_reward.entries))
        {
            if (entry == null || entry.IsEmpty())
                continue;
            if (entry.EntryKind == PendingCharacterRewardEntryKind.KnowledgeUnlock)
            {
                if (
                    _learn_knowledge_internal(
                        member_id,
                        entry.target_id,
                        delta
                    )
                )
                {
                    applied_any = true;
                    delta.AddKnowledgeChange(
                        new CharacterKnowledgeChangeFact(
                            entry.target_id,
                            _resolve_reward_target_label(
                                entry.entry_type,
                                entry.target_id,
                                entry.target_label
                            ),
                            entry.reason_text
                        )
                    );
                }
            }
            else if (entry.EntryKind == PendingCharacterRewardEntryKind.SkillUnlock)
            {
                if (
                    _learn_skill_internal(
                        member_id,
                        entry.target_id,
                        delta,
                        new LearnSkillOptionsData()
                    )
                )
                    applied_any = true;
            }
            else if (entry.EntryKind == PendingCharacterRewardEntryKind.SkillMastery)
            {
                var mastery_delta = _grant_skill_mastery_internal(
                    member_id,
                    entry.target_id,
                    entry.amount,
                    mastery_source_type,
                    normalized_reward.source_label,
                    entry.reason_text,
                    true
                );
                if (mastery_delta.MasteryChangesTyped.Count > 0)
                    applied_any = true;
                _merge_delta(delta, mastery_delta);
            }
            else if (entry.EntryKind == PendingCharacterRewardEntryKind.RacialGrowth)
            {
                int granted = RacialGrowthService.Grant(member_state, _progression_identity_catalog,
                    entry.target_id, entry.amount);
                applied_any |= granted > 0;
                delta.RacialGrowthPointsGranted += granted;
                _clamp_member_vitals_to_current_attribute_snapshot(member_state);
            }
            else if (entry.EntryKind == PendingCharacterRewardEntryKind.AttributeDelta)
            {
                if (
                    attribute_service.ApplyPermanentAttributeChange(
                        entry.target_id,
                        entry.amount,
                        new AttributePermanentChangeSource(
                            AttributePermanentChangeSourceKind.Unknown,
                            normalized_reward.source_id,
                            false
                        )
                    )
                )
                {
                    applied_any = true;
                    delta.AddAttributeChange(
                        CharacterAttributeChangeFact.PermanentDelta(
                            entry.target_id,
                            _resolve_reward_target_label(
                                entry.entry_type,
                                entry.target_id,
                                entry.target_label
                            ),
                            entry.amount,
                            entry.reason_text
                        )
                    );
                }
            }
            else if (entry.EntryKind == PendingCharacterRewardEntryKind.AttributeProgress)
            {
                var growth_result = attribute_growth_service.ApplyAttributeProgressTyped(
                    entry.target_id,
                    entry.amount,
                    entry.reason_text
                );
                if (growth_result.Applied)
                {
                    applied_any = true;
                    delta.AddAttributeChange(
                        new CharacterAttributeChangeFact(
                            entry.target_id,
                            _resolve_reward_target_label(
                                entry.entry_type,
                                entry.target_id,
                                entry.target_label
                            ),
                            growth_result.AttributeDelta,
                            entry.reason_text,
                            growth_result.ProgressDelta,
                            growth_result.ProgressBefore,
                            growth_result.ProgressAfter,
                            growth_result.AttributeBefore,
                            growth_result.AttributeAfter
                        )
                    );
                }
            }
            else
            {
                _log_unsupported_pending_character_reward_entry(normalized_reward, entry);
            }
        }

        _fill_delta_from_progression(
            delta,
            progression,
            before_skill_levels,
            before_granted_skill_ids,
            before_profession_ranks
        );
        if (!applied_any && delta.MasteryChangesTyped.Count == 0)
            delta.character_level_after = delta.character_level_before;

        _remove_pending_character_reward_if_present(normalized_reward.reward_id);
        return delta;
    }

    internal GodotProjectionLease<GDictionary> GetMemberAchievementSummaryLease(
        StringName member_id
    ) =>
        RuntimePlainPayload.ProjectDictionaryLease(
            GetMemberAchievementSummarySnapshotPlain(member_id),
            "CharacterManagementModule.GetMemberAchievementSummary",
            LifetimeDomain.Request,
            "CharacterManagementModule.GetMemberAchievementSummary"
        );

    internal IReadOnlyDictionary<string, object> GetMemberAchievementSummarySnapshotPlain(
        StringName member_id
    )
    {
        var member_state = GetMemberState(member_id);
        if (member_state == null || member_state.progression is not UnitProgress progression)
            return new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["unlocked_count"] = 0,
                ["in_progress_count"] = 0,
                ["recent_unlocked_name"] = "",
                ["active_progress_entries"] = new List<object>(),
            };

        var unlocked_count = 0;
        var in_progress_count = 0;
        var recent_unlocked_name = "";
        var recent_unlocked_time = 0;
        var active_entries = new List<AchievementProgressSummaryEntry>();

        foreach (StringName achievement_id in SortedContentKeys(_achievement_def_index))
        {
            var achievement_def = GetAchievementDef(achievement_id);
            if (achievement_def == null)
                continue;
            var progress_state = progression.GetAchievementProgressState(achievement_id);
            if (progress_state != null && progress_state.is_unlocked)
            {
                unlocked_count++;
                var unlocked_at = progress_state.unlocked_at_unix_time;
                if (unlocked_at >= recent_unlocked_time)
                {
                    recent_unlocked_time = unlocked_at;
                    recent_unlocked_name = achievement_def.DisplayName;
                }
                continue;
            }
            var current_value = progress_state?.current_value ?? 0;
            if (current_value <= 0)
                continue;
            in_progress_count++;
            active_entries.Add(
                new AchievementProgressSummaryEntry(
                    achievement_id,
                    achievement_def.DisplayName,
                    achievement_def.Description,
                    current_value,
                    achievement_def.Threshold
                )
            );
        }
        active_entries.Sort(CompareAchievementProgressEntry);
        var active_progress_entries = new List<object>();
        foreach (AchievementProgressSummaryEntry entry in active_entries)
        {
            active_progress_entries.Add(
                new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["achievement_id"] = entry.AchievementId,
                    ["display_name"] = entry.DisplayName,
                    ["description"] = entry.Description,
                    ["current_value"] = entry.CurrentValue,
                    ["threshold"] = entry.Threshold,
                    ["progress_ratio"] = entry.ProgressRatio,
                }
            );
        }
        return new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["unlocked_count"] = unlocked_count,
            ["in_progress_count"] = in_progress_count,
            ["recent_unlocked_name"] = recent_unlocked_name,
            ["active_progress_entries"] = active_progress_entries,
        };
    }

    internal long PromotionAvailabilityRevision { get; private set; }

    public IReadOnlyList<PendingProfessionChoice> GetPromotionOffers(StringName memberId)
    {
        var member = GetMemberState(memberId);
        return member?.progression == null || member.is_dead
            ? System.Array.Empty<PendingProfessionChoice>()
            : BuildProgressionService(member.progression).GetProfessionUpgradeCandidates();
    }

    public CharacterProgressionDelta PromoteProfession(StringName member_id, StringName profession_id, PromotionCommitRequest selection)
    {
        var member = GetMemberState(member_id);
        var delta = _new_delta(member_id);
        if (member?.progression == null || member.is_dead)
        {
            delta.PromotionFailure = PromotionFailureKind.NotEligible;
            return delta;
        }
        var before = member.progression;
        delta.character_level_before = before.character_level;
        var levels = _capture_skill_levels(before);
        var skills = _capture_granted_skill_ids(before);
        var ranks = _capture_profession_ranks(before);
        if (selection?.IsWellFormed != true
            || !CharacterHealthGrowthRules.TryResolveContext(
                member, _progression_identity_catalog, out CharacterHealthGrowthContext health))
        {
            delta.PromotionFailure = PromotionFailureKind.InvalidRequest;
            return delta;
        }
        var prepared = BuildProgressionService(before).PreparePromotion(profession_id, selection, health);
        delta.PromotionFailure = prepared.Failure;
        if (!prepared.Ok) return delta;
        member.progression = prepared.Candidate;
        foreach (var change in prepared.AttributeChanges)
            if (change.Applied)
                delta.AddAttributeChange(CharacterAttributeChangeFact.GrowthResult(_resolve_attribute_label(change.AttributeId), change));
        _fill_delta_from_progression(delta, member.progression, levels, skills, ranks);
        delta.AppendUnlockedAchievementIds(RecordAchievementEvent(member_id, "profession_promoted", 1, profession_id));
        return delta;
    }

    public BattleResourceCommitResult CommitBattleResources(
        StringName member_id,
        int current_hp,
        int current_mp,
        int current_aura
    ) => _battle_writeback_service.CommitResources(
        member_id,
        current_hp,
        current_mp,
        current_aura
    );

    public BattleResourceCommitResult CommitBattleResources(
        StringName member_id,
        int current_hp,
        int current_mp,
        int current_aura,
        BattlePracticeWritebackSummary practice_summary
    ) => _battle_writeback_service.CommitResources(
        member_id,
        current_hp,
        current_mp,
        current_aura,
        practice_summary
    );

    PracticeTrackSnapshot IBattleRuntimeCharacterGateway.GetPracticeSnapshot(
        StringName member_id,
        PracticeGrowthResource resource
    ) => GetPracticeSnapshot(member_id, resource);

    public ContingencyConsumedCommitResult ValidateContingencyConsumedSetups(
        StringName member_id,
        IReadOnlyCollection<StringName> consumed_setup_ids
    ) =>
        _battle_writeback_service.ValidateContingencyConsumedSetups(
            member_id,
            consumed_setup_ids
        );

    public ContingencyConsumedCommitResult CommitContingencyConsumedSetups(
        StringName member_id,
        IReadOnlyCollection<StringName> consumed_setup_ids
    ) =>
        _battle_writeback_service.CommitContingencyConsumedSetups(
            member_id,
            consumed_setup_ids
        );

    // 阵亡回收取下的装备只经 typed 结果交给战后结算窗口；无返回值入口会让这些装备凭空消失，故拒绝。
    void IBattleRuntimeCharacterGateway.CommitBattleDeath(StringName member_id) =>
        throw new InvalidOperationException(
            "Battle death must be committed through CommitBattleDeathTyped so salvaged equipment reaches the pending loot settlement."
        );

    public BattleDeathCommitResult CommitBattleDeathTyped(StringName member_id) =>
        _battle_writeback_service.CommitDeath(member_id);

    public int FlushAfterBattle() => _battle_writeback_service.FlushAfterBattle();

    private GStringNameArray CollectKnownActiveSkillIds(UnitProgress progression_state)
    {
        var skill_ids = new GStringNameArray();
        if (progression_state == null)
            return skill_ids;
        var progression = progression_state;
        foreach (StringName skill_id in progression.GetSortedSkillIdsTyped())
        {
            var skill_progress = progression.GetSkillProgress(skill_id);
            var skill_definition = GetSkillDefinition(skill_id);
            if (
                skill_progress == null
                || skill_definition == null
                || !skill_progress.is_learned
                || skill_definition.SkillTypeKind != SkillTypeKind.Active
                || !skill_definition.CanUseInCombat()
            )
                continue;
            skill_ids.Add(skill_id);
        }
        return skill_ids;
    }

    private GDictionary CollectKnownSkillLevelMap(UnitProgress progression_state)
    {
        var skill_levels = new GDictionary();
        if (progression_state == null)
            return skill_levels;
        var progression = progression_state;
        foreach (StringName skill_id in progression.GetSortedSkillIdsTyped())
        {
            var skill_progress = progression.GetSkillProgress(skill_id);
            var skill_definition = GetSkillDefinition(skill_id);
            if (
                skill_progress == null
                || skill_definition == null
                || !skill_progress.is_learned
                || skill_definition.SkillTypeKind != SkillTypeKind.Active
            )
                continue;
            skill_levels[skill_id] = skill_progress.skill_level;
        }
        return skill_levels;
    }

    private void _setup_identity_apply_services()
    {
        _bloodline_apply_service.Setup(_progression_identity_catalog);
        _ascension_apply_service.Setup(_progression_identity_catalog);
        _stage_advancement_apply_service.Setup(_progression_identity_catalog);
    }

    private void _setup_battle_writeback_service()
    {
        _battle_writeback_service.Setup(
            _party_state,
            GetMemberAttributeSnapshot,
            GetPracticeSnapshot
        );
    }

    private void _refresh_member_identity_after_apply(PartyMemberState member_state)
    {
        if (member_state == null)
            return;
        _resolve_member_body_size(member_state);
        _resolve_member_effective_age_stage(member_state);
        _revoke_orphan_racial_skills_for_member(member_state);
        _backfill_racial_granted_skills_for_member(member_state);
    }

    private void _resolve_member_body_size(PartyMemberState member_state)
    {
        var category = _resolve_body_size_category_for_member(member_state);
        if (category == "")
            return;
        member_state.SetBodySizeCategory(category);
    }

    private StringName _resolve_body_size_category_for_member(PartyMemberState member_state)
    {
        if (member_state == null)
            return "";
        var ascension_stage_def = GetAscensionStageDefForMember(member_state.member_id);
        if (
            ascension_stage_def != null
            && ascension_stage_def.BodySizeCategoryOverride != ""
            && BodySizeContentRules.IsValidBodySizeCategory(
                ascension_stage_def.BodySizeCategoryOverride
            )
        )
            return ascension_stage_def.BodySizeCategoryOverride;
        var subrace_def = GetSubraceDefForMember(member_state.member_id);
        if (
            subrace_def != null
            && subrace_def.BodySizeCategoryOverride != ""
            && BodySizeContentRules.IsValidBodySizeCategory(
                subrace_def.BodySizeCategoryOverride
            )
        )
            return subrace_def.BodySizeCategoryOverride;
        var race_def = GetRaceDefForMember(member_state.member_id);
        if (
            race_def != null
            && BodySizeContentRules.IsValidBodySizeCategory(race_def.BodySizeCategory)
        )
            return race_def.BodySizeCategory;
        return "";
    }

    private void _resolve_member_effective_age_stage(PartyMemberState member_state)
    {
        if (member_state == null)
            return;
        if (RacialGrowthRules.ResolveGrowthProfile(_progression_identity_catalog,
            member_state.race_id, member_state.subrace_id) != null)
        {
            var profile = RacialGrowthRules.ResolveAgeProfile(_progression_identity_catalog,
                member_state.race_id, member_state.subrace_id);
            StringName naturalStage = RacialGrowthRules.ResolveNaturalAgeStage(profile, member_state.biological_age_years);
            member_state.SetAgeStageProjection(profile.ProfileId, naturalStage, naturalStage, "", "");
            return;
        }
        var age_profile = GetAgeProfileDef(member_state.age_profile_id);
        var resolution = AgeStageResolver.ResolveEffectiveStage(
            member_state,
            age_profile,
            _collect_active_stage_advancement_modifiers(member_state),
            GetBloodlineDefForMember(member_state.member_id),
            GetBloodlineStageDefForMember(member_state.member_id),
            GetAscensionDefForMember(member_state.member_id),
            GetAscensionStageDefForMember(member_state.member_id)
        );
        var stage_id = resolution?.StageId ?? "";
        if (stage_id == "")
            stage_id =
                member_state.natural_age_stage_id != ""
                    ? member_state.natural_age_stage_id
                    : "adult";
        member_state.SetEffectiveAgeStage(
            stage_id,
            resolution?.SourceType ?? "",
            resolution?.SourceId ?? ""
        );
    }

    private List<StageAdvancementDefinition> _collect_active_stage_advancement_modifiers(
        PartyMemberState member_state
    )
    {
        var modifiers = new List<StageAdvancementDefinition>();
        if (member_state == null)
            return modifiers;
        foreach (var modifier_id in member_state.active_stage_advancement_modifier_ids)
        {
            if (_stage_advancement_definition_index.TryGetValue(
                modifier_id,
                out StageAdvancementDefinition modifier
            ))
                modifiers.Add(modifier);
        }
        return modifiers;
    }

    private bool _backfill_racial_granted_skills_for_member(PartyMemberState member_state) =>
        RacialSkillGrantService.BackfillMember(
            member_state,
            _progression_identity_catalog,
            _skill_definition_index,
            _profession_def_index,
            BuildProgressionService
        );

    private bool _revoke_orphan_racial_skills_for_member(PartyMemberState member_state) =>
        RacialSkillGrantService.RevokeOrphanMember(
            member_state,
            _progression_identity_catalog,
            _skill_definition_index,
            _profession_def_index,
            BuildProgressionService
        );

    private ProgressionService BuildProgressionService(UnitProgress progression)
    {
        return _progression_service_factory.Build(progression, _progression_content_catalog);
    }

    private PracticeGrowthService _build_practice_growth_service()
    {
        var service = new PracticeGrowthService();
        service.Setup(_skill_definition_index, _profession_def_index);
        service.Configure(_practice_definitions, _progression_identity_catalog);
        return service;
    }

    internal void ClampMemberVitalsToCurrentAttributes(StringName memberId) =>
        _clamp_member_vitals_to_current_attribute_snapshot(GetMemberState(memberId));

    private void _clamp_member_vitals_to_current_attribute_snapshot(PartyMemberState member_state)
    {
        if (member_state == null || member_state.member_id == "")
            return;
        AttributeSnapshot snapshot = GetMemberAttributeSnapshot(member_state.member_id);
        if (snapshot == null)
            return;
        member_state.ClampVitals(
            Mathf.Max(snapshot.GetValue(AttributeService.HP_MAX), 1),
            Mathf.Max(snapshot.GetValue(AttributeService.MP_MAX), 0),
            Mathf.Max(snapshot.GetValue(AttributeService.AURA_MAX), 0)
        );
    }

    private static List<PendingCharacterRewardEntry> _sort_pending_reward_entries(
        IEnumerable<PendingCharacterRewardEntry> entries
    )
    {
        var list = new List<PendingCharacterRewardEntry>();
        foreach (var entry in entries)
            if (entry != null)
                list.Add(entry);
        list.Sort(
            (a, b) =>
            {
                var order_a = RewardEntryOrder.TryGetValue(a.entry_type, out var oa) ? oa : 99;
                var order_b = RewardEntryOrder.TryGetValue(b.entry_type, out var ob) ? ob : 99;
                if (order_a != order_b)
                    return order_a.CompareTo(order_b);
                var label_a = !string.IsNullOrEmpty(a.target_label)
                    ? a.target_label
                    : (string)a.target_id;
                var label_b = !string.IsNullOrEmpty(b.target_label)
                    ? b.target_label
                    : (string)b.target_id;
                return string.CompareOrdinal(label_a, label_b);
            }
        );
        var result = new List<PendingCharacterRewardEntry>();
        foreach (var entry in list)
            result.Add(entry);
        return result;
    }

    private void _fill_delta_from_progression(
        CharacterProgressionDelta delta,
        UnitProgress progression,
        Dictionary<StringName, int> before_skill_levels,
        HashSet<StringName> before_granted_skill_ids,
        Dictionary<StringName, int> before_profession_ranks
    )
    {
        PromotionAvailabilityRevision++;
        delta.character_level_after = progression.character_level;
        delta.SetPendingProfessionChoices(BuildProgressionService(progression).GetProfessionUpgradeCandidates());
        delta.needs_promotion_modal = false;
        foreach (var skill_id in progression.GetSortedSkillIdsTyped())
        {
            var skill_progress = progression.GetSkillProgress(skill_id);
            if (skill_progress == null)
                continue;
            var before_level = before_skill_levels.TryGetValue(skill_id, out var captured_level)
                ? captured_level
                : -1;
            if (before_level >= 0 && skill_progress.skill_level > before_level)
                delta.AddLeveledSkillId(skill_id);
            if (
                skill_progress.profession_granted_by != ""
                && !before_granted_skill_ids.Contains(skill_id)
            )
                delta.AddGrantedSkillId(skill_id);
        }
        foreach (var profession_id in progression.GetSortedProfessionIdsTyped())
        {
            var profession_progress = progression.GetProfessionProgress(profession_id);
            if (profession_progress == null)
                continue;
            var before_rank = before_profession_ranks.TryGetValue(
                profession_id,
                out var captured_rank
            )
                ? captured_rank
                : 0;
            if (profession_progress.rank != before_rank)
                delta.AddChangedProfessionId(profession_id);
        }
    }

    private static void _merge_delta(
        CharacterProgressionDelta target,
        CharacterProgressionDelta source
    )
    {
        if (target == null || source == null)
            return;
        target.AppendUnlockedAchievementIds(source.UnlockedAchievementIdsTyped);
        foreach (StringName skillId in source.LeveledSkillIdsTyped)
            target.AddLeveledSkillId(skillId);
        foreach (StringName skillId in source.GrantedSkillIdsTyped)
            target.AddGrantedSkillId(skillId);
        foreach (StringName professionId in source.ChangedProfessionIdsTyped)
            target.AddChangedProfessionId(professionId);
        target.AppendMasteryChanges(source.MasteryChangesTyped);
        target.AppendKnowledgeChanges(source.KnowledgeChangesTyped);
        target.AppendAttributeChanges(source.AttributeChangesTyped);
        target.RacialGrowthPointsGranted += source.RacialGrowthPointsGranted;
        if (source.PendingProfessionChoicesTyped.Count > 0)
            target.SetPendingProfessionChoices(source.PendingProfessionChoicesTyped);
        target.needs_promotion_modal = target.needs_promotion_modal || source.needs_promotion_modal;
        target.character_level_after = Mathf.Max(
            target.character_level_after,
            source.character_level_after
        );
    }

    private static CharacterProgressionDelta _new_delta(StringName member_id) =>
        new() { member_id = member_id };

    private void _remove_pending_character_reward_if_present(StringName reward_id)
    {
        if (_party_state == null || reward_id == "")
            return;
        _party_state.RemovePendingCharacterReward(reward_id);
    }

    private static void _log_unsupported_pending_character_reward_entry(
        PendingCharacterReward reward,
        PendingCharacterRewardEntry entry
    )
    {
        if (reward == null || entry == null)
            return;
        GameLog.Error(
            $"Unsupported pending character reward entry_type {(string)entry.entry_type}; reward_id={(string)reward.reward_id} member_id={(string)reward.member_id} source_type={(string)reward.source_type} source_id={(string)reward.source_id} target_id={(string)entry.target_id} amount={entry.amount}.",
            "progression.reward.unsupported_entry",
            "progression"
        );
    }

    private static StringName _build_reward_id(StringName member_id, StringName source_id) =>
        ProgressionDataUtils.to_string_name(
            $"{(string)member_id}_{(string)source_id}_{Time.GetTicksUsec()}"
        );

    private static void _append_unique_string_names(
        GStringNameArray target,
        GStringNameArray values
    )
    {
        foreach (var value in values)
            _append_unique_string_name(target, value);
    }

    private static void _append_unique_string_names(
        GStringNameArray target,
        IEnumerable<StringName> values
    )
    {
        if (values == null)
            return;
        foreach (StringName value in values)
            _append_unique_string_name(target, value);
    }

    private static void _append_unique_string_names(GStringNameArray target, GArray values)
    {
        foreach (var value in values)
            _append_unique_string_name(target, ProgressionDataUtils.to_string_name(value));
    }

    private static void _append_unique_string_name(GStringNameArray target, StringName value)
    {
        if (value == "" || target.Contains(value))
            return;
        target.Add(value);
    }

    private string _resolve_skill_label(StringName skill_id)
    {
        var skill_definition = GetSkillDefinition(skill_id);
        return skill_definition != null && !string.IsNullOrEmpty(skill_definition.DisplayName)
            ? skill_definition.DisplayName
            : (string)skill_id;
    }

    private string _resolve_reward_target_label(
        StringName entry_type,
        StringName target_id,
        string fallback_label
    )
    {
        if (!string.IsNullOrEmpty(fallback_label))
            return fallback_label;
        PendingCharacterRewardEntryKind entryKind =
            PendingCharacterRewardContentRules.ToEntryKind(entry_type);
        if (entryKind == PendingCharacterRewardEntryKind.RacialGrowth)
            return "种族成长度";
        if (
            entryKind
            is PendingCharacterRewardEntryKind.SkillUnlock
                or PendingCharacterRewardEntryKind.SkillMastery
        )
            return _resolve_skill_label(target_id);
        if (
            entryKind
            is PendingCharacterRewardEntryKind.AttributeDelta
                or PendingCharacterRewardEntryKind.AttributeProgress
        )
            return _resolve_attribute_label(target_id);
        return (string)target_id;
    }

    private static string _resolve_attribute_label(StringName attribute_id)
    {
        if (attribute_id == UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Strength))
            return "力量";
        if (attribute_id == UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Agility))
            return "敏捷";
        if (attribute_id == UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Constitution))
            return "体质";
        if (attribute_id == UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Perception))
            return "感知";
        if (attribute_id == UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Intelligence))
            return "智力";
        if (attribute_id == UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Willpower))
            return "意志";
        if (attribute_id == AttributeService.ToStringName(AttributeIdKind.HpMax))
            return "生命上限";
        if (attribute_id == AttributeService.ToStringName(AttributeIdKind.CharacterHpMaxPercentBonus))
            return "人物生命加成%";
        if (attribute_id == AttributeService.ToStringName(AttributeIdKind.MpMax))
            return "法力上限";
        if (attribute_id == AttributeService.ToStringName(AttributeIdKind.StaminaMax))
            return "体力上限";
        if (attribute_id == AttributeService.ToStringName(AttributeIdKind.ActionPoints))
            return "行动点";
        if (attribute_id == AttributeService.ToStringName(AttributeIdKind.AttackBonus))
            return "攻击加值";
        if (attribute_id == AttributeService.ToStringName(AttributeIdKind.ArmorClass))
            return "AC";
        if (attribute_id == AttributeService.ToStringName(AttributeIdKind.ArmorAcBonus))
            return "护甲 AC";
        if (attribute_id == AttributeService.ToStringName(AttributeIdKind.ShieldAcBonus))
            return "盾牌 AC";
        if (attribute_id == AttributeService.ToStringName(AttributeIdKind.DodgeBonus))
            return "闪避加值";
        if (attribute_id == AttributeService.ToStringName(AttributeIdKind.DeflectionBonus))
            return "偏斜加值";
        if (attribute_id == AttributeService.ToStringName(AttributeIdKind.ArmorMaxDexBonus))
            return "护甲敏捷上限";
        return (string)attribute_id;
    }

    private static StringName _resolve_mastery_source_type(StringName source_type)
    {
        var normalized = ProgressionDataUtils.to_string_name(source_type);
        if (normalized == "battle" || normalized == "battle_rating")
            return "battle";
        if (
            normalized == "training"
            || normalized == "npc_teach"
            || normalized == "npc"
            || normalized == "teaching"
        )
            return "training";
        if (
            normalized == "heavy_hit_taken"
            || normalized == "max_damage_die_taken"
            || normalized == "elite_or_boss_damage_taken"
        )
            return normalized;
        if (normalized == "")
            return "training";
        return "training";
    }

    private static string _build_default_source_label(StringName source_type)
    {
        if (source_type == RewardTypeAchievement)
            return "成就奖励";
        if (source_type == "battle_rating")
            return "战斗结算";
        if (source_type == "battle")
            return "战斗奖励";
        if (source_type == "npc_teach" || source_type == "npc" || source_type == "teaching")
            return "NPC 传授";
        if (source_type == "training")
            return "训练收获";
        return "角色奖励";
    }

}
