using System;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;

internal sealed class BattleUnitFactory
{
    private static readonly StringName DEFAULT_ENEMY_MELEE_DAMAGE_TAG = "physical_slash";
    private IBattleUnitFactoryRuntimePort _runtime;

    private StringName BasicAttackSkillId => _runtime?.GetBasicAttackSkillId() ?? "";

    private static AttributeSnapshot _snap(BattleUnitState us) =>
        us?.attribute_snapshot as AttributeSnapshot;

    private static int _gv(BattleUnitState us, StringName k) => _snap(us)?.GetValue(k) ?? 0;

    private static void _sv(BattleUnitState us, StringName k, int v)
    {
        var s = _snap(us);
        if (s != null)
            s.SetValue(k, v);
    }

    private sealed class AllyUnitDefaults
    {
        public IReadOnlyDictionary<StringName, int> BaseAttributes { get; }
        public int HpMax { get; }
        public int MpMax { get; }
        public int StaminaMax { get; }
        public int AuraMax { get; }
        public int ActionPoints { get; }
        public int ActionThreshold { get; }
        public int AttackBonus { get; }
        public int ArmorAcBonus { get; }
        public int ShieldAcBonus { get; }
        public int DodgeBonus { get; }
        public int DeflectionBonus { get; }

        public AllyUnitDefaults(Godot.Collections.Dictionary context)
        {
            BaseAttributes = ReadBaseAttributeDefaults(context, "default_ally", 10);
            HpMax = ReadInt(context, "default_ally_hp", 24, 1);
            MpMax = ReadInt(context, "default_ally_mp", 0, 0);
            StaminaMax = ReadInt(context, "default_ally_stamina", 0, 0);
            AuraMax = ReadInt(context, "default_ally_aura", 0, 0);
            ActionPoints = ReadInt(context, "default_ally_ap", 6, 1);
            ActionThreshold = ReadInt(
                context,
                "default_ally_action_threshold",
                AttributeService.DEFAULT_CHARACTER_ACTION_THRESHOLD,
                1
            );
            AttackBonus = ReadInt(context, "default_ally_attack_bonus", 4);
            ArmorAcBonus = ReadInt(context, "default_ally_armor_ac_bonus", 0);
            ShieldAcBonus = ReadInt(context, "default_ally_shield_ac_bonus", 0);
            DodgeBonus = ReadInt(context, "default_ally_dodge_bonus", 0);
            DeflectionBonus = ReadInt(context, "default_ally_deflection_bonus", 0);
        }
    }

    private sealed class EnemyUnitDefaults
    {
        public IReadOnlyDictionary<StringName, int> BaseAttributes { get; }
        public int HpMax { get; }
        public int MpMax { get; }
        public int StaminaMax { get; }
        public int ActionPoints { get; }
        public int AttackBonus { get; }
        public int ArmorAcBonus { get; }
        public int ShieldAcBonus { get; }
        public int DodgeBonus { get; }
        public int DeflectionBonus { get; }
        public int SpellProficiencyBonus { get; }
        public int CharacterLevel { get; }
        public int ActionThreshold { get; }
        public EnemyWeaponDefaults Weapon { get; }

        public EnemyUnitDefaults(Godot.Collections.Dictionary context)
        {
            BaseAttributes = ReadBaseAttributeDefaults(context, "default_enemy", 4);
            HpMax = ReadInt(context, "default_enemy_hp", 12, 1);
            MpMax = ReadInt(context, "default_enemy_mp", 0, 0);
            StaminaMax = ReadInt(context, "default_enemy_stamina", 0, 0);
            ActionPoints = ReadInt(context, "default_enemy_ap", 1, 1);
            AttackBonus = ReadInt(context, "default_enemy_attack_bonus", 4);
            ArmorAcBonus = ReadInt(context, "default_enemy_armor_ac_bonus", 0);
            ShieldAcBonus = ReadInt(context, "default_enemy_shield_ac_bonus", 0);
            DodgeBonus = ReadInt(context, "default_enemy_dodge_bonus", 0);
            DeflectionBonus = ReadInt(context, "default_enemy_deflection_bonus", 0);
            int characterLevel = ReadInt(context, "default_enemy_character_level", 0);
            CharacterLevel = characterLevel;
            SpellProficiencyBonus = context != null
                && context.ContainsKey("default_enemy_spell_proficiency_bonus")
                ? ReadInt(context, "default_enemy_spell_proficiency_bonus", 0)
                : AttributeSnapshot.CalculateSpellProficiencyBonus(characterLevel);
            ActionThreshold = ReadInt(
                context,
                "default_enemy_action_threshold",
                BattleUnitState.DefaultActionThreshold
            );
            Weapon = new EnemyWeaponDefaults(context);
        }
    }

    private sealed class EnemyWeaponDefaults
    {
        public bool HasExplicitProjection { get; }
        public int AttackRange { get; }
        public StringName ProfileTypeId { get; }
        public StringName PhysicalDamageTag { get; }
        public StringName WeaponFamily { get; }

        public EnemyWeaponDefaults(Godot.Collections.Dictionary context)
        {
            HasExplicitProjection =
                context != null
                && (
                    context.ContainsKey("default_enemy_weapon_attack_range")
                    || context.ContainsKey("default_enemy_weapon_profile_type_id")
                    || context.ContainsKey("default_enemy_weapon_physical_damage_tag")
                );
            AttackRange = ReadInt(context, "default_enemy_weapon_attack_range", 1, 0);
            ProfileTypeId = ReadStringName(
                context,
                "default_enemy_weapon_profile_type_id",
                "natural_weapon"
            );
            PhysicalDamageTag = ReadStringName(
                context,
                "default_enemy_weapon_physical_damage_tag",
                DEFAULT_ENEMY_MELEE_DAMAGE_TAG
            );
            WeaponFamily = ReadStringName(context, "default_enemy_weapon_family", "");
        }
    }

    internal void Setup(IBattleUnitFactoryRuntimePort runtime)
    {
        _runtime = runtime;
    }

    internal void DisposeRuntime()
    {
        _runtime = null;
    }

    private IBattleRuntimeCharacterGateway GetCharacterGateway() =>
        _runtime?.GetCharacterGatewayTyped();

    private IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitionIndex() =>
        _runtime?.GetSkillDefinitionIndexTyped() ?? new Dictionary<StringName, SkillDefinition>();

    private BattleTerrainGenerator GetTerrainGenerator() => _runtime?.GetTerrainGenerator();

    private Dictionary<StringName, ItemDefinition> BuildItemDefIndexSnapshotWithGatewayItem(
        StringName itemId
    )
    {
        Dictionary<StringName, ItemDefinition> itemDefinitions =
            _runtime?.BuildItemDefIndexSnapshotTyped()
            ?? new Dictionary<StringName, ItemDefinition>();
        StringName normalizedItemId = ProgressionDataUtils.to_string_name(itemId);
        if (normalizedItemId == "")
        {
            return itemDefinitions;
        }
        ItemDefinition gatewayItemDefinition = GetCharacterGateway()?.GetItemDef(
            normalizedItemId
        );
        if (gatewayItemDefinition == null)
        {
            return itemDefinitions;
        }
        itemDefinitions[normalizedItemId] = gatewayItemDefinition;
        StringName defItemId = ProgressionDataUtils.to_string_name(
            gatewayItemDefinition.ItemId
        );
        if (defItemId != "")
        {
            itemDefinitions[defItemId] = gatewayItemDefinition;
        }
        return itemDefinitions;
    }

    private IReadOnlyDictionary<StringName, TraitDefinition> GetTraitDefIndex() =>
        _runtime?.GetTraitDefIndexTyped() ?? new Dictionary<StringName, TraitDefinition>();

    private IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> GetEquipmentAbilityBindingIndex() =>
        _runtime?.GetEquipmentAbilityBindingIndexTyped()
        ?? new Dictionary<StringName, EquipmentAbilityBindingDefinition>();

    private Dictionary<StringName, ItemDefinition> BuildItemDefIndexSnapshotWithEquipmentView(
        EquipmentState equipmentView
    )
    {
        Dictionary<StringName, ItemDefinition> itemDefinitions =
            _runtime?.BuildItemDefIndexSnapshotTyped()
            ?? new Dictionary<StringName, ItemDefinition>();
        if (equipmentView == null)
            return itemDefinitions;
        foreach (StringName entrySlotId in equipmentView.GetEntrySlotIdsTyped())
        {
            EquipmentEntryState entry = equipmentView.GetEntry(entrySlotId);
            if (entry == null || entry.item_id == "")
                continue;
            ItemDefinition gatewayItemDefinition = GetCharacterGateway()?.GetItemDef(
                entry.item_id
            );
            if (gatewayItemDefinition == null)
                continue;
            itemDefinitions[entry.item_id] = gatewayItemDefinition;
            StringName defItemId = ProgressionDataUtils.to_string_name(
                gatewayItemDefinition.ItemId
            );
            if (defItemId != "")
                itemDefinitions[defItemId] = gatewayItemDefinition;
        }
        return itemDefinitions;
    }

    private PartyMemberState GetMemberState(StringName memberId)
    {
        IBattleRuntimeCharacterGateway gateway = GetCharacterGateway();
        if (gateway != null)
            return gateway.GetMemberState(memberId);
        return null;
    }

    private AttributeSnapshot GetMemberAttributeSnapshot(
        StringName memberId,
        EquipmentState equipmentView
    )
    {
        IBattleRuntimeCharacterGateway gateway = GetCharacterGateway();
        if (gateway != null)
            return gateway.GetMemberAttributeSnapshotForEquipmentView(memberId, equipmentView);
        return null;
    }

    private WeaponProjection GetMemberWeaponProjectionTyped(
        StringName memberId,
        EquipmentState equipmentView
    )
    {
        IBattleRuntimeCharacterGateway gateway = GetCharacterGateway();
        if (gateway != null)
            return gateway.GetMemberWeaponProjectionForEquipmentViewTyped(memberId, equipmentView)
            ?? new WeaponProjection();
        return new WeaponProjection();
    }

    private BattleEffectiveTraitProjection GetMemberEffectiveTraitProjection(
        StringName memberId,
        EquipmentState equipmentView
    )
    {
        IBattleRuntimeCharacterGateway gateway = GetCharacterGateway();
        return gateway?.BuildEffectiveTraitProjectionForEquipmentView(memberId, equipmentView)
            ?? BattleEffectiveTraitProjection.Empty;
    }

    private PassiveSourceContext BuildPassiveSourceContext(StringName memberId, UnitProgress progression)
    {
        IBattleRuntimeCharacterGateway gateway = GetCharacterGateway();
        return gateway?.BuildPassiveSourceContext(memberId, progression);
    }

    internal IReadOnlyList<BattleUnitState> BuildAllyUnits(
        PartyState party_state,
        Godot.Collections.Dictionary context,
        NativeLeaseScope owner = null,
        BattleStartContextReferenceRole contextRole =
            BattleStartContextReferenceRole.OwnedByStartScope
    )
    {
        NativeLeaseScope localScope = null;
        NativeLeaseScope contextScope = owner;
        if (contextScope == null)
        {
            localScope = new NativeLeaseScope("BattleUnitFactory.BuildAllyUnits", LifetimeDomain.Request);
            contextScope = localScope;
        }

        using (localScope)
        {
            if (contextRole == BattleStartContextReferenceRole.OwnedByStartScope)
            {
                context = contextScope.Own(
                    context ?? new Godot.Collections.Dictionary(),
                    "context"
                );
            }
            else if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }
            using Godot.Collections.Array battleParty = ReadArray(context, "battle_party");
            if (battleParty.Count > 0)
            {
                return _normalize_unit_payloads(battleParty);
            }
            var memberIds = new List<StringName>();
            if (party_state?.active_member_ids != null && party_state.active_member_ids.Count > 0)
            {
                foreach (var memberId in party_state.active_member_ids)
                    memberIds.Add(memberId);
            }
            if (memberIds.Count == 0)
                memberIds.AddRange(_extract_ally_member_ids(context));
            var units = new List<BattleUnitState>();
            for (int i = 0; i < memberIds.Count; i++)
            {
                StringName mid = ProgressionDataUtils.to_string_name(memberIds[i]);
                var ms = party_state?.GetMemberState(mid);
                if (ms != null && ms.progression == null)
                    continue;
                var us = _build_runtime_ally_unit(mid, ms, i, context);
                if (us != null)
                    units.Add(us);
            }
            return units;
        }
    }

    internal void RefreshBattleUnit(BattleUnitState us)
    {
        if (us == null || (string)us.source_member_id == "" || _runtime == null)
            return;
        PartyMemberState ms = GetMemberState(us.source_member_id);
        if (ms == null)
            return;
        var ev = _ensure_unit_equipment_view(us, ms);
        var snap =
            _build_member_attribute_snapshot(
                ms,
                new Godot.Collections.Dictionary(),
                ev
            ) ?? new AttributeSnapshot();
        _apply_member_identity_projection(us, ms);
        us.attribute_snapshot = snap;
        us.CharacterLevel = ms.progression.character_level;
        ApplyRitualCharacterFacts(us, ms.progression);
        _apply_member_effective_trait_projection(us, us.source_member_id, ev);
        _apply_player_equipment_ability_projection(us);
        RefreshWeaponProjection(us);
        int hpMax = Mathf.Max(snap.GetValue(AttributeService.HP_MAX), 1);
        int mpMax = Mathf.Max(snap.GetValue(AttributeService.MP_MAX), 0);
        int stamMax = Mathf.Max(snap.GetValue(AttributeService.STAMINA_MAX), 0);
        int auraMax = Mathf.Max(snap.GetValue(AttributeService.AURA_MAX), 0);
        int apMax = Mathf.Max(snap.GetValue(AttributeService.ACTION_POINTS), 1);
        us.ClampCombatResources(
            new BattleResourceCaps(
                hpMax,
                mpMax,
                stamMax,
                auraMax,
                apMax,
                us.GetMovePointCapacity()
            )
        );
        us.SetActionThresholdTyped(_resolve_action_threshold_from_snapshot(snap));
        UnitProgress prog = ms.progression;
        us.SetKnownActiveSkillIds(_collect_known_active_skill_ids(prog));
        us.SetKnownSkillLevelsTyped(_collect_known_skill_level_map(prog));
        us.SetKnownSkillLockHitBonusesTyped(_collect_known_skill_lock_hit_bonus_map(prog));
        _sync_unlocked_resources_from_progression(us, prog);
        _filter_skills_by_equipment_requirements(us);
        _ensure_basic_attack_skill(us);
        _sync_passive_battle_statuses(us, prog, ms);
        _sync_trait_passive_projection(us);
    }

    internal void RefreshKnownSkills(BattleUnitState us)
    {
        if (us == null || (string)us.source_member_id == "" || _runtime == null)
            return;
        PartyMemberState ms = GetMemberState(us.source_member_id);
        if (ms == null)
            return;
        UnitProgress prog = ms.progression;
        us.SetKnownActiveSkillIds(_collect_known_active_skill_ids(prog));
        us.SetKnownSkillLevelsTyped(_collect_known_skill_level_map(prog));
        us.SetKnownSkillLockHitBonusesTyped(_collect_known_skill_lock_hit_bonus_map(prog));
        _sync_unlocked_resources_from_progression(us, prog);
        _filter_skills_by_equipment_requirements(us);
        _ensure_basic_attack_skill(us);
        _sync_passive_battle_statuses(us, prog, ms);
        _sync_trait_passive_projection(us);
    }

    internal void RefreshWeaponProjection(BattleUnitState us)
    {
        if (us == null)
            return;
        if (us.source_member_id == "")
        {
            EnemyTemplateDefinition template = _runtime?.GetEnemyTemplateTyped(us.enemy_template_id);
            if (template != null)
            {
                WeaponProjection baseline = ResolveEnemyWeaponProjectionBaseline(us, template);
                if (baseline == null || baseline.IsEmpty())
                {
                    us.ClearWeaponProjection();
                }
                else
                {
                    us.ApplyWeaponProjectionTyped(EquipmentWeaponProfileOverlayService.ApplyOverlays(
                        us, baseline, GetEquipmentAbilityBindingIndex(), _runtime.GetItemDefIndexTyped()));
                }
            }
            _runtime?.ReconcileRangedEquipmentSources(us);
            return;
        }
        _apply_member_weapon_projection(us, us.source_member_id, us.GetEquipmentView());
        _runtime?.ReconcileRangedEquipmentSources(us);
    }

    private WeaponProjection ResolveEnemyWeaponProjectionBaseline(
        BattleUnitState unit,
        EnemyTemplateDefinition template
    )
    {
        WeaponProjection baseline = template?.Weapon?.ToRuntimeProjection();
        if (baseline == null || baseline.IsEmpty())
            return baseline;
        StringName attackItemId = ProgressionDataUtils.to_string_name(template.AttackEquipmentItemId);
        EquipmentState equipmentView = unit?.GetEquipmentView();
        if (attackItemId == "" || equipmentView == null)
            return baseline;
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefs = _runtime?.GetItemDefIndexTyped();
        bool foundEquippedAttackItem = false;
        bool hasActiveEquippedAttackItem = false;
        foreach (StringName slotId in equipmentView.GetEntrySlotIdsTyped())
        {
            EquipmentEntryState entry = equipmentView.GetEntry(slotId);
            if (entry == null || entry.IsEmpty() || entry.item_id != attackItemId)
                continue;
            foundEquippedAttackItem = true;
            ItemDefinition itemDef = itemDefs != null && itemDefs.TryGetValue(entry.item_id, out ItemDefinition found)
                ? found
                : null;
            if (EquipmentRules.IsActiveEquipmentEntry(slotId, equipmentView, entry, itemDef))
            {
                hasActiveEquippedAttackItem = true;
                break;
            }
        }
        if (foundEquippedAttackItem && !hasActiveEquippedAttackItem)
            return WeaponProjection.CreateUnarmed();
        return baseline;
    }

    internal IReadOnlyList<StringName> RefreshEquipmentProjection(BattleUnitState us)
    {
        if (us == null || _runtime == null)
            return Array.Empty<StringName>();
        if ((string)us.source_member_id == "")
            return RefreshEnemyEquipmentProjection(us);
        PartyMemberState ms = GetMemberState(us.source_member_id);
        if (ms == null)
            return Array.Empty<StringName>();
        var snap =
            _build_member_attribute_snapshot(
                ms,
                new Godot.Collections.Dictionary(),
                us.GetEquipmentView()
            ) ?? new AttributeSnapshot();
        var prevSnap = _snap(us);
        int prevHpMax =
            prevSnap != null
                ? Mathf.Max(prevSnap.GetValue(AttributeService.HP_MAX), 1)
                : Mathf.Max(snap.GetValue(AttributeService.HP_MAX), 1);
        int prevMpMax =
            prevSnap != null
                ? Mathf.Max(prevSnap.GetValue(AttributeService.MP_MAX), 0)
                : Mathf.Max(snap.GetValue(AttributeService.MP_MAX), 0);
        int prevStamMax =
            prevSnap != null
                ? Mathf.Max(prevSnap.GetValue(AttributeService.STAMINA_MAX), 0)
                : Mathf.Max(snap.GetValue(AttributeService.STAMINA_MAX), 0);
        int prevAuraMax =
            prevSnap != null
                ? Mathf.Max(prevSnap.GetValue(AttributeService.AURA_MAX), 0)
                : Mathf.Max(snap.GetValue(AttributeService.AURA_MAX), 0);
        BattleUnitEffectiveTraitReadView previousEffectiveTraits =
            us.GetEffectiveTraitsReadViewTyped();
        us.attribute_snapshot = snap;
        _apply_member_effective_trait_projection(us, us.source_member_id, us.GetEquipmentView());
        us.CharacterLevel = ms.progression.character_level;
        ApplyRitualCharacterFacts(us, ms.progression);
        _apply_player_equipment_ability_projection(us);
        IReadOnlyList<StringName> changedUnitIds = _runtime
            .ClearTargetMarksForRemovedEquipmentSources(_runtime.GetState(), us)
            ?? Array.Empty<StringName>();
        IReadOnlyList<StringName> statusChangedUnitIds = _runtime
            .ClearSourceBoundStatusesForRemovedEquipmentSources(_runtime.GetState(), us)
            ?? Array.Empty<StringName>();
        if (statusChangedUnitIds.Count > 0)
        {
            var merged = new List<StringName>(changedUnitIds);
            foreach (StringName statusChangedUnitId in statusChangedUnitIds)
            {
                if (!merged.Contains(statusChangedUnitId))
                    merged.Add(statusChangedUnitId);
            }
            changedUnitIds = merged;
        }
        TraitTriggerHooks.ReconcileChargesAfterEffectiveTraitProjection(
            us,
            previousEffectiveTraits.Instances
        );
        RefreshWeaponProjection(us);
        int hpMax = Mathf.Max(snap.GetValue(AttributeService.HP_MAX), 1),
            mpMax = Mathf.Max(snap.GetValue(AttributeService.MP_MAX), 0);
        int stamMax = Mathf.Max(snap.GetValue(AttributeService.STAMINA_MAX), 0),
            auraMax = Mathf.Max(snap.GetValue(AttributeService.AURA_MAX), 0);
        us.SetCurrentHp(hpMax < prevHpMax ? Mathf.Clamp(us.GetCurrentHp(), 0, hpMax) : us.GetCurrentHp());
        us.SetCurrentMp(mpMax < prevMpMax ? Mathf.Clamp(us.GetCurrentMp(), 0, mpMax) : us.GetCurrentMp());
        us.SetCurrentStamina(
            stamMax < prevStamMax ? Mathf.Clamp(us.GetCurrentStamina(), 0, stamMax) : us.GetCurrentStamina()
        );
        us.SetCurrentAura(auraMax < prevAuraMax ? Mathf.Clamp(us.GetCurrentAura(), 0, auraMax) : us.GetCurrentAura());
        us.SetActionThresholdTyped(_resolve_action_threshold_from_snapshot(snap));
        UnitProgress prog = ms.progression;
        us.SetKnownActiveSkillIds(_collect_known_active_skill_ids(prog));
        us.SetKnownSkillLevelsTyped(_collect_known_skill_level_map(prog));
        us.SetKnownSkillLockHitBonusesTyped(_collect_known_skill_lock_hit_bonus_map(prog));
        _sync_unlocked_resources_from_progression(us, prog);
        _filter_skills_by_equipment_requirements(us);
        _ensure_basic_attack_skill(us);
        _sync_passive_battle_statuses(us, prog, ms);
        _sync_trait_passive_projection(us);
        changedUnitIds = ReconcileEquipmentTemporalChanges(changedUnitIds);
        us.ClampCurrentMovePointsToCapacity();
        return changedUnitIds;
    }

    private IReadOnlyList<StringName> RefreshEnemyEquipmentProjection(BattleUnitState unit)
    {
        EnemyTemplateDefinition template = _runtime.GetEnemyTemplateTyped(
            unit?.enemy_template_id ?? ""
        );
        if (unit == null || template == null)
            return Array.Empty<StringName>();
        AttributeSnapshot previousSnapshot = _snap(unit);
        int previousHpMax = Mathf.Max(
            previousSnapshot?.GetValue(AttributeService.HP_MAX) ?? 1,
            1
        );
        int previousMpMax = Mathf.Max(
            previousSnapshot?.GetValue(AttributeService.MP_MAX) ?? 0,
            0
        );
        int previousStaminaMax = Mathf.Max(
            previousSnapshot?.GetValue(AttributeService.STAMINA_MAX) ?? 0,
            0
        );
        int previousAuraMax = Mathf.Max(
            previousSnapshot?.GetValue(AttributeService.AURA_MAX) ?? 0,
            0
        );
        AttributeSnapshot snapshot = EnemyBattleEquipmentProjectionService.BuildAttributeSnapshot(
            template,
            unit.GetEquipmentView(),
            _runtime.GetItemDefIndexTyped()
        );
        if (unit.PracticeState.IsInitialized && previousSnapshot != null
            && template.PracticeProfile is { } practiceProfile)
        {
            if (practiceProfile.MpFillRatioPercent > 0)
            {
                snapshot.SetValue(AttributeService.MP_MAX, previousSnapshot.GetValue(AttributeService.MP_MAX));
                snapshot.SetValue(AttributeService.MP_MAX_UNRESERVED, previousSnapshot.GetValue(AttributeService.MP_MAX_UNRESERVED));
            }
            if (practiceProfile.AuraFillRatioPercent > 0)
                snapshot.SetValue(AttributeService.AURA_MAX, previousSnapshot.GetValue(AttributeService.AURA_MAX));
        }
        unit.attribute_snapshot = snapshot;
        unit.CharacterLevel = template.CreatureLevel;
        unit.ChallengeRating = template.ChallengeRating;
        unit.MindReadFacts = template.MindReadFacts;
        BattleEquipmentAbilityProjectionResult equipmentAbilityProjection =
            BattleEquipmentAbilityProjectionService.ProjectEnemyBattleOnly(
                unit,
                template,
                GetEquipmentAbilityBindingIndex(),
                _runtime.GetTraitDefIndexTyped(),
                _runtime.GetItemDefIndexTyped()
            );
        unit.ReplaceEquipmentAbilityProjectionTyped(
            equipmentAbilityProjection.Sources,
            equipmentAbilityProjection.TemporalProgressModifiers,
            equipmentAbilityProjection.CognitionCeilingModifiers
        );
        BattleEquipmentIlluminationRules.ProjectBindings(unit, GetEquipmentAbilityBindingIndex());
        BattleEquipmentHuntRules.ProjectBindings(unit, GetEquipmentAbilityBindingIndex());
        RefreshWeaponProjection(unit);
        IReadOnlyList<StringName> changedUnitIds = _runtime
            .ClearTargetMarksForRemovedEquipmentSources(_runtime.GetState(), unit)
            ?? Array.Empty<StringName>();
        IReadOnlyList<StringName> statusChangedUnitIds = _runtime
            .ClearSourceBoundStatusesForRemovedEquipmentSources(_runtime.GetState(), unit)
            ?? Array.Empty<StringName>();
        if (statusChangedUnitIds.Count > 0)
        {
            var merged = new List<StringName>(changedUnitIds);
            foreach (StringName statusChangedUnitId in statusChangedUnitIds)
            {
                if (!merged.Contains(statusChangedUnitId))
                    merged.Add(statusChangedUnitId);
            }
            changedUnitIds = merged;
        }
        int hpMax = Mathf.Max(snapshot.GetValue(AttributeService.HP_MAX), 1);
        int mpMax = Mathf.Max(snapshot.GetValue(AttributeService.MP_MAX), 0);
        int staminaMax = Mathf.Max(snapshot.GetValue(AttributeService.STAMINA_MAX), 0);
        int auraMax = Mathf.Max(snapshot.GetValue(AttributeService.AURA_MAX), 0);
        unit.SetCurrentHp(
            hpMax < previousHpMax ? Mathf.Clamp(unit.GetCurrentHp(), 0, hpMax) : unit.GetCurrentHp()
        );
        unit.SetCurrentMp(
            mpMax < previousMpMax ? Mathf.Clamp(unit.GetCurrentMp(), 0, mpMax) : unit.GetCurrentMp()
        );
        unit.SetCurrentStamina(
            staminaMax < previousStaminaMax
                ? Mathf.Clamp(unit.GetCurrentStamina(), 0, staminaMax)
                : unit.GetCurrentStamina()
        );
        unit.SetCurrentAura(
            auraMax < previousAuraMax
                ? Mathf.Clamp(unit.GetCurrentAura(), 0, auraMax)
                : unit.GetCurrentAura()
        );
        unit.SetActionThresholdTyped(_resolve_action_threshold_from_snapshot(snapshot));
        changedUnitIds = ReconcileEquipmentTemporalChanges(changedUnitIds);
        unit.ClampCurrentMovePointsToCapacity();
        return changedUnitIds;
    }

    private IReadOnlyList<StringName> ReconcileEquipmentTemporalChanges(IReadOnlyList<StringName> changedUnitIds)
    {
        using var batch = new BattleEventBatch();
        _runtime.ReconcileEquipmentTemporalState(batch);
        if (batch.ChangedUnitIdsTyped.Count == 0) return changedUnitIds;
        var merged = new List<StringName>(changedUnitIds);
        foreach (StringName changedUnitId in batch.ChangedUnitIdsTyped)
            if (!merged.Contains(changedUnitId)) merged.Add(changedUnitId);
        return merged;
    }

    internal IReadOnlyList<BattleUnitState> BuildEnemyUnits(
        EncounterAnchorData enc,
        Godot.Collections.Dictionary ctx,
        NativeLeaseScope owner = null,
        BattleStartContextReferenceRole contextRole =
            BattleStartContextReferenceRole.OwnedByStartScope
    )
    {
        NativeLeaseScope localScope = null;
        NativeLeaseScope contextScope = owner;
        if (contextScope == null)
        {
            localScope = new NativeLeaseScope("BattleUnitFactory.BuildEnemyUnits", LifetimeDomain.Request);
            contextScope = localScope;
        }

        using (localScope)
        {
            if (contextRole == BattleStartContextReferenceRole.OwnedByStartScope)
            {
                ctx = contextScope.Own(
                    ctx ?? new Godot.Collections.Dictionary(),
                    "context"
                );
            }
            else if (ctx == null)
            {
                throw new ArgumentNullException(nameof(ctx));
            }
            using Godot.Collections.Array enemyUnits = ReadArray(ctx, "enemy_units");
            if (enemyUnits.Count > 0)
            {
                return _normalize_unit_payloads(enemyUnits);
            }
            var aid = enc != null ? (string)enc.entity_id : "unknown";
            GameLog.Warning($"BattleUnitFactory cannot build fallback enemy units for {aid}.", "battle.factory.fallback_failed", "battle");
            return Array.Empty<BattleUnitState>();
        }
    }

    private List<BattleUnitState> _normalize_unit_payloads(Godot.Collections.Array pl)
    {
        var r = new List<BattleUnitState>();
        foreach (var v in pl)
        {
            if (BattleUnitState.TryReadUnitPayload(v, out BattleUnitState bs) && bs != null)
            {
                r.Add(bs.clone());
                continue;
            }
        }
        return r;
    }

    internal BattleTerrainLayout BuildTerrainLayout(
        EncounterAnchorData enc,
        long seed,
        Godot.Collections.Dictionary ctx
    )
    {
        using NativeLeaseScope contextOwner = new(
            "battle-terrain-context",
            LifetimeDomain.Battle
        );
        Godot.Collections.Dictionary tc = contextOwner.Own(
            new Godot.Collections.Dictionary(),
            "BattleUnitFactory.BuildTerrainLayout.context"
        );
        CopyTerrainContext(ctx, tc, contextOwner);
        tc.Remove("map_size");
        BattleTerrainGenerator terrainGenerator = GetTerrainGenerator();
        if (terrainGenerator != null)
        {
            BattleTerrainLayout terrainLayout =
                terrainGenerator.GenerateTyped(enc, seed, tc);
            try
            {
                ApplyTerrainContextOverrides(terrainLayout, tc);
                return terrainLayout;
            }
            catch
            {
                terrainLayout?.Dispose();
                throw;
            }
        }
        return new BattleTerrainLayout();
    }

    private static void ApplyTerrainContextOverrides(
        BattleTerrainLayout terrainLayout,
        Godot.Collections.Dictionary context
    )
    {
        ArgumentNullException.ThrowIfNull(terrainLayout);
        if (terrainLayout.IsEmpty)
            return;
        using Godot.Collections.Array allySpawns = ReadArray(context, "ally_spawns");
        if (allySpawns.Count > 0)
            terrainLayout.OverrideAllySpawns(ToVector2IList(allySpawns));
        using Godot.Collections.Array enemySpawns = ReadArray(context, "enemy_spawns");
        if (enemySpawns.Count > 0)
            terrainLayout.OverrideEnemySpawns(ToVector2IList(enemySpawns));
    }

    private static void CopyTerrainContext(
        Godot.Collections.Dictionary source,
        Godot.Collections.Dictionary target,
        NativeLeaseScope owner
    )
    {
        if (source == null || target == null)
            return;
        CopyTerrainContextValue(source, target, owner, "world_coord");
        CopyTerrainContextValue(source, target, owner, "action_points");
        CopyTerrainContextValue(source, target, owner, "battle_terrain_profile");
        CopyTerrainContextValue(source, target, owner, "battle_map_size");
        CopyTerrainContextValue(source, target, owner, "battle_test_vertical_slice");
        CopyTerrainContextValue(source, target, owner, "ally_spawns");
        CopyTerrainContextValue(source, target, owner, "enemy_spawns");
    }

    private static void CopyTerrainContextValue(
        Godot.Collections.Dictionary source,
        Godot.Collections.Dictionary target,
        NativeLeaseScope owner,
        string key
    )
    {
        if (!source.ContainsKey(key))
            return;
        Variant value = source[key];
        if (value.VariantType != Variant.Type.Array)
        {
            target[key] = value;
            return;
        }
        using Godot.Collections.Array borrowed = value.AsGodotArray();
        Godot.Collections.Array copy = owner.Own(
            new Godot.Collections.Array(),
            $"BattleUnitFactory.CopyTerrainContextValue.{key}"
        );
        foreach (Variant item in borrowed)
            copy.Add(item);
        target[key] = copy;
    }

    private static List<Vector2I> ToVector2IList(Godot.Collections.Array source)
    {
        var result = new List<Vector2I>();
        if (source == null)
            return result;
        foreach (Variant value in source)
        {
            if (value.VariantType == Variant.Type.Vector2I)
                result.Add(value.AsVector2I());
        }
        return result;
    }

    private BattleUnitState _build_runtime_ally_unit(
        StringName mid,
        PartyMemberState ms,
        int idx,
        Godot.Collections.Dictionary ctx
    )
    {
        AllyUnitDefaults defaults = new(ctx);
        var us = new BattleUnitState();
        us.unit_id = (string)mid != "" ? mid : $"ally_{idx + 1}";
        us.source_member_id = mid;
        us.CharacterLevel = ms?.progression?.character_level ?? 0;
        us.display_name =
            ms != null && !string.IsNullOrEmpty(ms.display_name)
                ? ms.display_name
                : $"队员{idx + 1}";
        us.faction_id = "player";
        us.ControlModeKind = ms != null ? ms.ControlModeKind : BattleUnitControlMode.Manual;
        _apply_member_identity_projection(us, ms);
        us.SetEquipmentView(_get_member_equipment_state(ms));
        var snap = _build_member_attribute_snapshot(ms, ctx, us.GetEquipmentView());
        us.attribute_snapshot = snap;
        ApplyRitualCharacterFacts(us, ms?.progression);
        _apply_member_effective_trait_projection(us, mid, us.GetEquipmentView());
        _apply_player_equipment_ability_projection(us);
        _apply_member_weapon_projection(us, mid, us.GetEquipmentView());
        int hpMax = Mathf.Max(snap.GetValue(AttributeService.HP_MAX), 1),
            mpMax = Mathf.Max(snap.GetValue(AttributeService.MP_MAX), 0);
        int stamMax = Mathf.Max(snap.GetValue(AttributeService.STAMINA_MAX), 0),
            auraMax = Mathf.Max(snap.GetValue(AttributeService.AURA_MAX), 0);
        int ap = Mathf.Max(snap.GetValue(AttributeService.ACTION_POINTS), 1);
        us.SetCombatResources(
            Mathf.Clamp(ms != null ? ms.current_hp : hpMax, 0, hpMax),
            Mathf.Clamp(ms != null ? ms.current_mp : mpMax, 0, mpMax),
            stamMax,
            Mathf.Clamp(
                ms != null ? ms.current_aura : auraMax,
                0,
                auraMax
            ),
            ap,
            us.GetMovePointCapacity()
        );
        FreezeAllyPracticeState(us, ms);
        us.SetActionThresholdTyped(
            _resolve_action_threshold_from_snapshot(snap, defaults.ActionThreshold)
        );
        UnitProgress prog = ms?.progression;
        us.SetKnownActiveSkillIds(_collect_known_active_skill_ids(prog));
        us.SetKnownSkillLevelsTyped(_collect_known_skill_level_map(prog));
        us.SetKnownSkillLockHitBonusesTyped(_collect_known_skill_lock_hit_bonus_map(prog));
        _sync_unlocked_resources_from_progression(us, prog);
        _sync_passive_battle_statuses(us, prog, ms);
        _sync_trait_passive_projection(us);
        _filter_skills_by_equipment_requirements(us);
        using Godot.Collections.Array allyMovementTags = ReadArray(ctx, "ally_movement_tags");
        us.ReplaceMovementTagsTyped(
            _extract_movement_tags(allyMovementTags)
        );
        using Godot.Collections.Array defaultActiveSkillIds = ReadArray(
            ctx,
            "default_active_skill_ids"
        );
        if (
            us.GetKnownActiveSkillsViewTyped().Count == 0
            && defaultActiveSkillIds.Count > 0
        )
            foreach (var sv in defaultActiveSkillIds)
            {
                var ns = ProgressionDataUtils.to_string_name(sv);
                us.AddKnownActiveSkill(ns);
                us.SetKnownSkillLevelTyped(ns, 1);
            }
        _ensure_basic_attack_skill(us);
        return us;
    }

    private void FreezeAllyPracticeState(BattleUnitState unit, PartyMemberState member)
    {
        if (unit == null || member?.progression == null)
            return;

        IBattleRuntimeCharacterGateway characterGateway = GetCharacterGateway();
        PracticeTrackSnapshot mp = characterGateway?.GetPracticeSnapshot(
            member.member_id,
            PracticeGrowthResource.Mp
        );
        PracticeTrackSnapshot aura = characterGateway?.GetPracticeSnapshot(
            member.member_id,
            PracticeGrowthResource.Aura
        );
        ulong affixMask = (mp?.EffectiveAffixMask ?? 0UL)
            | (aura?.EffectiveAffixMask ?? 0UL);
        PracticeHarmonySnapshot harmony = mp?.Harmony ?? aura?.Harmony;
        var header = new BattlePracticeFrozenHeader(
            mp?.SkillId ?? new StringName(""),
            aura?.SkillId ?? new StringName(""),
            mp?.IsAttuning == true,
            aura?.IsAttuning == true,
            affixMask,
            harmony?.Tier ?? 0,
            harmony?.PrimalAspect ?? PrimalAspectKind.None,
            mp?.MethodRecoveryPercent ?? 0
        );

        unit.PracticeState.InitializeFrozen(header, startAuraActive: false);
        BattlePracticeAffixRules.RefreshManaWaterline(unit);
        if (header.HasAffix(PracticeAffixKind.ImmovablePeak))
            unit.ClampCurrentMovePointsToCapacity();
    }

    private BattleUnitState _build_runtime_enemy_unit(
        EncounterAnchorData enc,
        string mn,
        int idx,
        Godot.Collections.Dictionary ctx
    )
    {
        EnemyUnitDefaults defaults = new(ctx);
        var us = new BattleUnitState();
        us.CharacterLevel = defaults.CharacterLevel;
        var aid = enc != null ? (string)enc.entity_id : "wild";
        us.unit_id = $"{aid}_{(idx + 1):D2}";
        us.source_member_id = "";
        us.display_name = idx == 0 ? mn : $"{mn}·从属{idx + 1}";
        us.faction_id =
            enc != null && (string)enc.faction_id != ""
                ? enc.faction_id
                : "hostile";
        us.ControlModeKind = BattleUnitControlMode.Ai;
        us.SetBodySizeCategory(BodySizeContentRules.ToStringName(BodySizeCategoryKind.Medium));
        int hpMax = defaults.HpMax;
        int mpMax = defaults.MpMax;
        int stamMax = defaults.StaminaMax;
        int ap = defaults.ActionPoints;
        ApplyBaseAttributeDefaults(us, defaults.BaseAttributes);
        _sv(us, "hp_max", hpMax);
        _sv(us, "mp_max", mpMax);
        _sv(us, "stamina_max", stamMax);
        _sv(us, "action_points", ap);
        _sv(us, AttributeService.ATTACK_BONUS, defaults.AttackBonus);
        _sv(us, AttributeContentRules.ArmorAcBonus, defaults.ArmorAcBonus);
        _sv(us, AttributeContentRules.ShieldAcBonus, defaults.ShieldAcBonus);
        _sv(us, AttributeContentRules.DodgeBonus, defaults.DodgeBonus);
        _sv(us, AttributeContentRules.DeflectionBonus, defaults.DeflectionBonus);
        _sv(us, AttributeService.ARMOR_CLASS, _resolve_snapshot_armor_class(_snap(us)));
        _sv(us, AttributeService.SPELL_PROFICIENCY_BONUS, defaults.SpellProficiencyBonus);
        if (defaults.Weapon.HasExplicitProjection)
        {
            _aenwp(
                us,
                defaults.Weapon.ProfileTypeId,
                defaults.Weapon.PhysicalDamageTag,
                defaults.Weapon.AttackRange,
                defaults.Weapon.WeaponFamily
            );
        }
        else
            us.SetUnarmedWeaponProjection();
        us.SetActionThresholdTyped(defaults.ActionThreshold);
        us.SetCombatResources(hpMax, mpMax, stamMax, us.GetCurrentAura(), ap, BattleUnitState.DefaultMovePointsPerTurn);
        using Godot.Collections.Array enemyMovementTags = ReadArray(ctx, "enemy_movement_tags");
        us.ReplaceMovementTagsTyped(
            _extract_movement_tags(enemyMovementTags)
        );
        using Godot.Collections.Array enemySkillIds = ReadArray(ctx, "enemy_skill_ids");
        if (enemySkillIds.Count > 0)
        {
            var configuredSkillIds = new List<StringName>();
            foreach (var sv in enemySkillIds)
            {
                var ns = ProgressionDataUtils.to_string_name(sv);
                configuredSkillIds.Add(ns);
            }
            us.SetKnownActiveSkillIds(configuredSkillIds);
            foreach (StringName ns in configuredSkillIds)
                us.SetKnownSkillLevelTyped(ns, 1);
        }
        if (us.GetKnownActiveSkillsViewTyped().Count == 0)
        {
            us.SetKnownActiveSkillIds(
                BattleEnemyDefaultSkillRules.PickDefaultSkillIds(
                    BasicAttackSkillId,
                    GetSkillDefinitionIndex()
                )
            );
            foreach (var s in us.GetKnownActiveSkillsViewTyped())
                us.SetKnownSkillLevelTyped(s, 1);
        }
        _ensure_basic_attack_skill(us);
        _ensure_enemy_basic_attack_affordability(us);
        _sync_enemy_unlocked_resources(us);
        return us;
    }

    private void _filter_skills_by_equipment_requirements(BattleUnitState us)
    {
        if (us == null)
            return;
        var f = new StringNameList();
        foreach (var sid in us.GetKnownActiveSkillsViewTyped())
        {
            SkillDefinition skillDefinition = _skill_definition_from_runtime(sid);
            CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
            if (combatProfile == null)
                continue;
            if (combatProfile.RequiresEquippedShield && !_unit_has_equipped_shield(us))
                continue;
            if (
                !BattleRangeService.UnitMatchesRequiredWeaponFamilies(
                    us,
                    skillDefinition
                )
            )
                continue;
            if (
                !BattleRangeService.UnitMatchesRequiredWeaponTypeIds(
                    us,
                    skillDefinition
                )
            )
                continue;
            if (
                BattleRangeService.RequiresCurrentWeapon(skillDefinition)
                && !BattleRangeService.UnitHasAllowedWeaponForSkill(
                    us,
                    skillDefinition
                )
            )
                continue;
            if (
                BattleRangeService.RequiresCurrentMeleeWeapon(skillDefinition)
                && !BattleRangeService.UnitHasAllowedMeleeWeaponForSkill(
                    us,
                    skillDefinition
                )
            )
                continue;
            f.Add(sid);
        }
        us.SetKnownActiveSkillIds(f);
    }

    private bool _unit_has_equipped_shield(BattleUnitState us)
    {
        var ev = us?.GetEquipmentView();
        if (ev == null)
            return false;
        var oid = ev.GetEquippedItemId(EquipmentRules.ToStringName(EquipmentSlotKind.OffHand));
        return BattleEquipmentRequirementRules.UnitHasEquippedShield(
            us,
            BuildItemDefIndexSnapshotWithGatewayItem(oid)
        );
    }

    private static List<StringName> _extract_ally_member_ids(
        Godot.Collections.Dictionary ctx
    )
    {
        var result = new List<StringName>();
        using Godot.Collections.Array values = ReadArray(ctx, "ally_member_ids");
        foreach (Variant value in values)
        {
            StringName memberId = ProgressionDataUtils.to_string_name(value);
            if (memberId != "")
                result.Add(memberId);
        }
        return result;
    }

    private SkillDefinition _skill_definition_from_runtime(StringName sid)
    {
        var skillDefinitions = GetSkillDefinitionIndex();
        return skillDefinitions.TryGetValue(sid, out SkillDefinition skillDefinition)
            ? skillDefinition
            : null;
    }

    private AttributeSnapshot _build_member_attribute_snapshot(
        PartyMemberState ms,
        Godot.Collections.Dictionary ctx,
        EquipmentState ev = null
    )
    {
        AllyUnitDefaults defaults = new(ctx);
        var snap = new AttributeSnapshot();
        if (ms == null)
        {
            ApplyBaseAttributeDefaults(snap, defaults.BaseAttributes);
            snap.SetValue(AttributeService.HP_MAX, defaults.HpMax);
            snap.SetValue(AttributeService.MP_MAX, defaults.MpMax);
            snap.SetValue(AttributeService.STAMINA_MAX, defaults.StaminaMax);
            snap.SetValue(AttributeService.AURA_MAX, defaults.AuraMax);
            snap.SetValue(AttributeService.ACTION_POINTS, defaults.ActionPoints);
            snap.SetValue(AttributeService.ACTION_THRESHOLD, defaults.ActionThreshold);
            snap.SetValue(AttributeService.ATTACK_BONUS, defaults.AttackBonus);
            snap.SetValue(AttributeContentRules.ArmorAcBonus, defaults.ArmorAcBonus);
            snap.SetValue(AttributeContentRules.ShieldAcBonus, defaults.ShieldAcBonus);
            snap.SetValue(AttributeContentRules.DodgeBonus, defaults.DodgeBonus);
            snap.SetValue(AttributeContentRules.DeflectionBonus, defaults.DeflectionBonus);
            snap.SetValue(AttributeService.ARMOR_CLASS, _resolve_snapshot_armor_class(snap));
            return snap;
        }
        AttributeSnapshot gatewaySnapshot = GetMemberAttributeSnapshot(ms.member_id, ev);
        if (gatewaySnapshot != null)
            return ApplyContingencyReservationOverlay(ms, gatewaySnapshot);
        UnitProgress prog = ms.progression;
        if (prog != null)
        {
            int reservedMpMax = _runtime?.GetContingencySystemTyped()
                ?.GetEffectiveReservedMpMaxForMember(ms.member_id, ms.GetTotalReservedMpMax())
                ?? ms.GetTotalReservedMpMax();
            var asvc = new AttributeService();
            asvc.SetupContext(
                new AttributeSourceContext
                {
                    unit_progress = prog,
                    skill_definitions = new Dictionary<StringName, SkillDefinition>(
                        GetSkillDefinitionIndex()
                    ),
                    reserved_mp_max = reservedMpMax,
                }
            );
            return asvc.GetSnapshot();
        }
        ApplyBaseAttributeDefaults(snap, defaults.BaseAttributes);
        snap.SetValue(AttributeService.HP_MAX, Mathf.Max(ms.current_hp, 1));
        snap.SetValue(AttributeService.MP_MAX, Mathf.Max(ms.current_mp, 0));
        snap.SetValue(AttributeService.STAMINA_MAX, defaults.StaminaMax);
        snap.SetValue(AttributeService.AURA_MAX, defaults.AuraMax);
        snap.SetValue(AttributeService.ACTION_POINTS, defaults.ActionPoints);
        snap.SetValue(AttributeService.ACTION_THRESHOLD, defaults.ActionThreshold);
        snap.SetValue(AttributeService.ATTACK_BONUS, defaults.AttackBonus);
        snap.SetValue(AttributeContentRules.ArmorAcBonus, defaults.ArmorAcBonus);
        snap.SetValue(AttributeContentRules.ShieldAcBonus, defaults.ShieldAcBonus);
        snap.SetValue(AttributeContentRules.DodgeBonus, defaults.DodgeBonus);
        snap.SetValue(AttributeContentRules.DeflectionBonus, defaults.DeflectionBonus);
        snap.SetValue(AttributeService.ARMOR_CLASS, _resolve_snapshot_armor_class(snap));
        return snap;
    }

    private AttributeSnapshot ApplyContingencyReservationOverlay(
        PartyMemberState memberState,
        AttributeSnapshot snapshot
    )
    {
        if (memberState == null || snapshot == null)
            return snapshot;
        BattleContingencySystem contingencySystem = _runtime?.GetContingencySystemTyped();
        if (contingencySystem == null)
            return snapshot;
        int persistentReserved = memberState.GetTotalReservedMpMax();
        int effectiveReserved = contingencySystem.GetEffectiveReservedMpMaxForMember(
            memberState.member_id,
            persistentReserved
        );
        if (effectiveReserved == persistentReserved)
            return snapshot;

        AttributeSnapshot copy = new();
        foreach (KeyValuePair<StringName, int> entry in snapshot.GetAllValuesTyped())
            copy.SetValue(entry.Key, entry.Value);
        int unreservedMpMax = snapshot.HasValue(AttributeService.MP_MAX_UNRESERVED)
            ? snapshot.GetValue(AttributeService.MP_MAX_UNRESERVED)
            : snapshot.GetValue(AttributeService.MP_MAX) + Mathf.Max(persistentReserved, 0);
        copy.SetValue(AttributeService.MP_MAX_UNRESERVED, Mathf.Max(unreservedMpMax, 0));
        copy.SetValue(AttributeService.RESERVED_MP_MAX, Mathf.Max(effectiveReserved, 0));
        copy.SetValue(
            AttributeService.MP_MAX,
            Mathf.Max(Mathf.Max(unreservedMpMax, 0) - Mathf.Max(effectiveReserved, 0), 0)
        );
        return copy;
    }

    private static IReadOnlyDictionary<StringName, int> ReadBaseAttributeDefaults(
        Godot.Collections.Dictionary context,
        string keyPrefix,
        int defaultValue
    )
    {
        Dictionary<StringName, int> values = new();
        foreach (StringName attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
        {
            string key = $"{keyPrefix}_{(string)attributeId}";
            values[attributeId] = ReadInt(context, key, defaultValue);
        }
        return values;
    }

    private static void ApplyBaseAttributeDefaults(
        BattleUnitState unitState,
        IReadOnlyDictionary<StringName, int> values
    )
    {
        if (unitState == null || values == null)
            return;
        foreach (KeyValuePair<StringName, int> entry in values)
            _sv(unitState, entry.Key, entry.Value);
    }

    private static void ApplyBaseAttributeDefaults(
        AttributeSnapshot snapshot,
        IReadOnlyDictionary<StringName, int> values
    )
    {
        if (snapshot == null || values == null)
            return;
        foreach (KeyValuePair<StringName, int> entry in values)
            snapshot.SetValue(entry.Key, entry.Value);
    }

    private static int _resolve_snapshot_armor_class(AttributeSnapshot snap)
    {
        if (snap == null)
            return AttributeService.BASE_ARMOR_CLASS;
        int t =
            AttributeService.BASE_ARMOR_CLASS
            + AttributeSnapshot.CalculateScoreModifier(
                snap.GetValue(UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Agility))
            );
        foreach (StringName c in AttributeContentRules.ArmorClassComponentAttributeIds)
            t += Mathf.Max(snap.GetValue(c), 0);
        return Mathf.Clamp(t, 1, 99);
    }

    private void _apply_member_weapon_projection(
        BattleUnitState us,
        StringName mid,
        EquipmentState ev = null
    )
    {
        if (us == null)
            return;
        if ((string)mid == "" || _runtime == null)
        {
            us.ClearWeaponProjection();
            return;
        }
        WeaponProjection projection = GetMemberWeaponProjectionTyped(mid, ev);
        if (projection == null || projection.IsEmpty())
        {
            us.ClearWeaponProjection();
            return;
        }
        projection = EquipmentWeaponProfileOverlayService.ApplyOverlays(
            us,
            projection,
            GetEquipmentAbilityBindingIndex(),
            BuildItemDefIndexSnapshotWithEquipmentView(ev ?? us.GetEquipmentView())
        );
        us.ApplyWeaponProjectionTyped(projection);
    }

    private void _apply_member_effective_trait_projection(
        BattleUnitState us,
        StringName mid,
        EquipmentState ev = null
    )
    {
        if (us == null)
            return;
        if ((string)mid == "" || _runtime == null)
        {
            us.ReplaceEffectiveTraitsTyped(null);
            return;
        }

        BattleEffectiveTraitProjection projection = GetMemberEffectiveTraitProjection(mid, ev);
        (projection ?? BattleEffectiveTraitProjection.Empty).ApplyTo(us);
    }

    private void _apply_player_equipment_ability_projection(BattleUnitState us)
    {
        if (us == null)
            return;
        BattleEquipmentAbilityProjectionResult projection =
            BattleEquipmentAbilityProjectionService
                .ProjectPlayerPersistent(
                    us,
                    GetEquipmentAbilityBindingIndex(),
                    GetTraitDefIndex(),
                    BuildItemDefIndexSnapshotWithEquipmentView(
                        us.GetEquipmentView()
                    ),
                    GetCharacterGateway()?.GetGearSetDefinitionsTyped()
                );
        us.ReplaceEquipmentAbilityProjectionTyped(
            projection.Sources,
            projection.TemporalProgressModifiers,
            projection.CognitionCeilingModifiers
        );
        BattleEquipmentIlluminationRules.ProjectBindings(us, GetEquipmentAbilityBindingIndex());
        BattleEquipmentHuntRules.ProjectBindings(us, GetEquipmentAbilityBindingIndex());
    }

    private static void _apply_member_identity_projection(BattleUnitState us, PartyMemberState ms)
    {
        if (us == null)
            return;
        if (ms == null)
        {
            us.SetBodySizeCategory(BodySizeContentRules.ToStringName(BodySizeCategoryKind.Small));
            us.SetVersatilityPick("");
            return;
        }
        var pc = ProgressionDataUtils.to_string_name(ms.body_size_category);
        if (!us.SetBodySizeCategory(pc))
        {
            throw new InvalidOperationException(
                $"Member identity 的 body_size_category '{pc}' 非法。 " +
                $"合法值: tiny, small, medium, large, huge, gargantuan, boss"
            );
        }
        us.SetVersatilityPick(ProgressionDataUtils.to_string_name(ms.versatility_pick));
    }

    private EquipmentState _ensure_unit_equipment_view(BattleUnitState us, PartyMemberState ms)
    {
        if (us == null)
            return new EquipmentState();
        if (!us.equipment_view_initialized)
            us.SetEquipmentView(_get_member_equipment_state(ms));
        return us.GetEquipmentView();
    }

    private static EquipmentState _get_member_equipment_state(PartyMemberState ms)
    {
        if (ms == null)
            return new EquipmentState();
        var memberState = ms as PartyMemberState;
        return memberState?.equipment_state ?? new EquipmentState();
    }

    private static void _aenwp(
        BattleUnitState us,
        StringName pt,
        StringName dt,
        int ar,
        StringName fam = default
    )
    {
        if (us == null)
            return;
        if (ar <= 0 && (string)dt == "")
        {
            us.ClearWeaponProjection();
            return;
        }
        us.SetNaturalWeaponProjectionTyped(
            (string)pt != "" ? pt : "natural_weapon",
            dt,
            ar,
            null,
            fam
        );
    }

    private void _ensure_basic_attack_skill(BattleUnitState us)
    {
        StringName basicAttackSkillId = BasicAttackSkillId;
        if (us == null || basicAttackSkillId == "" || !_runtime_has_skill(basicAttackSkillId))
            return;
        us.AddKnownActiveSkill(basicAttackSkillId);
        us.SetKnownSkillLevelTyped(basicAttackSkillId, 0, preserveZero: true);
    }

    private void _ensure_enemy_basic_attack_affordability(BattleUnitState us)
    {
        StringName basicAttackSkillId = BasicAttackSkillId;
        if (us == null || basicAttackSkillId == "" || !us.KnowsActiveSkill(basicAttackSkillId))
            return;
        SkillDefinition basicAttack = _skill_definition_from_runtime(basicAttackSkillId);
        CombatSkillDefinition combatProfile = basicAttack?.CombatProfile;
        if (combatProfile == null)
            return;
        int sl = us.HasKnownSkillLevelTyped(basicAttackSkillId)
            ? Mathf.Max(us.GetKnownSkillLevelTyped(basicAttackSkillId), 0)
            : 0;
        CombatSkillResourceCosts costs = combatProfile.GetEffectiveResourceCostValues(sl);
        int sc = Mathf.Max(costs.StaminaCost, 0);
        if (sc <= 0)
            return;
        if (_gv(us, AttributeService.STAMINA_MAX) < sc)
            _sv(us, AttributeService.STAMINA_MAX, sc);
        if (us.GetCurrentStamina() < sc)
            us.SetCurrentStamina(sc);
    }

    private void _sync_unlocked_resources_from_progression(BattleUnitState us, UnitProgress prog)
    {
        if (us == null)
            return;
        if (prog == null)
        {
            us.SetUnlockedCombatResourceIds(
                BattleUnitState.CreateDefaultUnlockedCombatResourceProjection()
            );
            return;
        }
        prog.SyncDefaultCombatResourceUnlocks();
        var rids = new StringNameList();
        foreach (var rv in prog.UnlockedCombatResourceIdsTyped)
            rids.Add(rv);
        us.SetUnlockedCombatResourceIds(rids);
    }

    private void _sync_enemy_unlocked_resources(BattleUnitState us)
    {
        if (us == null)
            return;
        us.SyncDefaultCombatResourceUnlocks();
        var snap = _snap(us);
        int mM = snap != null ? snap.GetValue(AttributeService.MP_MAX) : 0,
            aM = snap != null ? snap.GetValue(AttributeService.AURA_MAX) : 0;
        if (us.GetCurrentMp() > 0 || mM > 0)
            us.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        if (us.GetCurrentAura() > 0 || aM > 0)
            us.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Aura));
        foreach (var sid in us.GetKnownActiveSkillsViewTyped())
        {
            SkillDefinition skillDefinition = _skill_definition_from_runtime(sid);
            CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
            if (combatProfile == null)
                continue;
            int sl = us.HasKnownSkillLevelTyped(sid)
                ? Mathf.Max(us.GetKnownSkillLevelTyped(sid), 1)
                : 1;
            CombatSkillResourceCosts costs = combatProfile.GetEffectiveResourceCostValues(sl);
            if (costs.MpCost > 0)
                us.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
            if (costs.AuraCost > 0)
                us.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Aura));
        }
    }

    private bool _runtime_has_skill(StringName sid)
    {
        if ((string)sid == "")
            return false;
        return GetSkillDefinitionIndex().ContainsKey(sid);
    }

    private static int _resolve_action_threshold_from_snapshot(AttributeSnapshot snap, int fb = -1)
    {
        int f = fb >= 0 ? fb : BattleUnitState.DefaultActionThreshold;
        if (snap != null && snap.HasValue(AttributeService.ACTION_THRESHOLD))
        {
            int s = snap.GetValue(AttributeService.ACTION_THRESHOLD);
            if (s > 0)
                return s;
        }
        return f;
    }

    private StringNameList _collect_known_active_skill_ids(UnitProgress prog)
    {
        var r = new StringNameList();
        if (prog == null)
            return r;
        foreach (var sid in prog.GetSortedSkillIdsTyped())
        {
            UnitSkillProgress sp = prog.GetSkillProgress(sid);
            if (sp == null)
                continue;
            SkillDefinition skillDefinition = _skill_definition_from_runtime(sid);
            if (skillDefinition == null || !sp.is_learned)
                continue;
            if (
                skillDefinition.SkillTypeKind != SkillTypeKind.Active
                || !skillDefinition.CanUseInCombat()
            )
                continue;
            r.Add(sid);
        }
        return r;
    }

    private Dictionary<StringName, int> _collect_known_skill_level_map(UnitProgress prog)
    {
        var r = new Dictionary<StringName, int>();
        if (prog == null)
            return r;
        foreach (var sid in prog.GetSortedSkillIdsTyped())
        {
            UnitSkillProgress sp = prog.GetSkillProgress(sid);
            if (sp == null)
                continue;
            SkillDefinition skillDefinition = _skill_definition_from_runtime(sid);
            if (skillDefinition == null || !sp.is_learned)
                continue;
            if (skillDefinition.SkillTypeKind != SkillTypeKind.Active)
                continue;
            r[sid] = sp.skill_level;
        }
        return r;
    }

    private Dictionary<StringName, int> _collect_known_skill_lock_hit_bonus_map(UnitProgress prog)
    {
        var r = new Dictionary<StringName, int>();
        if (prog == null)
            return r;
        foreach (var sid in prog.GetSortedSkillIdsTyped())
        {
            UnitSkillProgress sp = prog.GetSkillProgress(sid);
            SkillDefinition skillDefinition = _skill_definition_from_runtime(sid);
            if (
                sp == null
                || skillDefinition == null
                || !sp.is_learned
                || !prog.HasUsedGrowthTrigger(sid)
            )
                continue;
            int b = PromotionEligibilityRules.CompletedSkillCheckBonus;
            if (b <= 0)
                continue;
            r[sid] = b;
        }
        return r;
    }

    private void _sync_passive_battle_statuses(
        BattleUnitState us,
        UnitProgress prog,
        PartyMemberState ms = null
    )
    {
        if (us == null)
            return;
        // Refresh only the derived projection; per-battle usage survives equipment
        // refresh, profession toggles and skill/profession promotion.
        PassiveSourceContext ctx = null;
        if ((string)us.source_member_id != "")
            ctx = BuildPassiveSourceContext(us.source_member_id, prog);
        if (ctx == null)
        {
            ctx = new PassiveSourceContext
            {
                member_state = ms,
                unit_progress = prog,
            };
        }
        us.SetProfessionFeaturesTyped(ctx.profession_features, prog);
        PassiveStatusOrchestrator.ApplyToUnit(us, ctx, GetSkillDefinitionIndex());
    }

    private void _sync_trait_passive_projection(BattleUnitState us)
    {
        BattleTraitPassiveProjectionService.ProjectEffectiveTraitPassives(
            us,
            GetTraitDefIndex()
        );
    }

    private static StringNameList _extract_movement_tags(
        Godot.Collections.Array values
    )
    {
        var t = new StringNameList();
        if (values == null)
            return t;
        foreach (var rv in values)
        {
            var n = ProgressionDataUtils.to_string_name(rv);
            if ((string)n == "" || t.Contains(n))
                continue;
            t.Add(n);
        }
        return t;
    }

    private static Godot.Collections.Array ReadArray(
        Godot.Collections.Dictionary source,
        string key
    )
    {
        if (source == null || !source.ContainsKey(key))
            return new Godot.Collections.Array();
        return source[key].AsGodotArray();
    }

    private static int ReadInt(
        Godot.Collections.Dictionary source,
        string key,
        int fallback,
        int minValue = int.MinValue
    )
    {
        if (source == null || !source.ContainsKey(key))
            return Mathf.Max(fallback, minValue);
        return Mathf.Max(source[key].AsInt32(), minValue);
    }

    private static StringName ReadStringName(
        Godot.Collections.Dictionary source,
        string key,
        StringName fallback
    )
    {
        if (source == null || !source.ContainsKey(key))
            return fallback;
        StringName value = ProgressionDataUtils.to_string_name(source[key]);
        return value == "" ? fallback : value;
    }

    private static void ApplyRitualCharacterFacts(BattleUnitState unit, UnitProgress progress)
    {
        if (unit == null || progress == null) return;
        int rank = 0;
        foreach (var profession in progress.ProfessionsTyped.Values)
            rank = Math.Max(rank, profession?.rank ?? 0);
        unit.HighestProfessionRank = Math.Clamp(rank, 0, 20);
        unit.PersistentHpMaxPenalty = Math.Max(unit.PersistentHpMaxPenalty, progress.PersistentHpMaxPenalty);
        int uncommittedPenalty = Math.Max(unit.PersistentHpMaxPenalty - progress.PersistentHpMaxPenalty, 0);
        if (uncommittedPenalty > 0)
            unit.attribute_snapshot.SetValue(AttributeService.HP_MAX,
                BattleEquipmentRitualRules.ApplyHpMaxPenalty(unit.attribute_snapshot.GetValue(AttributeService.HP_MAX), uncommittedPenalty));
    }

}
