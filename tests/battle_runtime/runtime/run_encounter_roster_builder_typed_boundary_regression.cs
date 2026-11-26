using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;

public partial class run_encounter_roster_builder_typed_boundary_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        TestTypedEnemyUnitBuildMatchesPublicBoundary();
        TestEncounterBuilderUnlocksCasterMpResources();
        TestEncounterBuilderProjectsTemplateCognition();
        TestEncounterBuilderProjectsEnemyPracticeProfile();
        TestEncounterBuilderSeedsLegacyAuraCaster();
        TestEnemyAttackEquipmentProjectsAbilitySourceAndCreatureTags();
        TestPlainLootPreviewMatchesTypedDefinitions();
        RequestTestExit(_test.Finish("Encounter roster builder typed boundary regression"));
    }

    private void TestTypedEnemyUnitBuildMatchesPublicBoundary()
    {
        using GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        using EncounterRosterBuilder builder = new();
        using BattleRuntimeModule runtime = new();
        builder.Setup(
            gameSession.GetBattleEncounterDefinitions(),
            gameSession.GetEncounterRosterDefinitions(),
            gameSession.GetEnemyTemplateDefinitions()
        );
        runtime.setup(
            null,
            gameSession.GetSkillDefinitionsTyped(),
            gameSession.GetEnemyTemplateDefinitions(),
            gameSession.GetEnemyAiBrainDefinitions(),
            builder,
            null,
            gameSession.GetItemDefsTyped()
        );

        EncounterAnchorData encounterAnchor = new()
        {
            entity_id = "mist_hollow_typed_boundary",
            display_name = "雾沼伏猎群",
            world_coord = new Vector2I(9, 9),
            faction_id = "hostile",
            region_tag = "south_wilds",
            vision_range = 2,
            encounter_kind = EncounterAnchorData.ToStringName(EncounterAnchorKind.Single),
            encounter_profile_id = "mist_hollow",
            growth_stage = 2,
            suppressed_until_step = 0,
        };

        using GodotProjectionLease<GArray> typedUnitsLease =
            builder.BuildEnemyUnitsFromDefinitionsLease(
            encounterAnchor,
            runtime.GetSkillDefinitionIndexTyped(),
            runtime.GetEnemyTemplateIndexTyped(),
            runtime.GetEnemyAiBrainIndexTyped(),
            runtime.BuildItemDefIndexSnapshotTyped()
        );
        using GodotProjectionLease<GArray> sessionUnitsLease = builder.BuildEnemyUnitsLease(
            encounterAnchor,
            gameSession.GetContentCatalogTyped().GetSkillDefinitionsTyped(),
            gameSession.GetEnemyTemplateDefinitions(),
            gameSession.GetEnemyAiBrainDefinitions(),
            gameSession.GetItemDefsTyped()
        );
        GArray typedUnits = typedUnitsLease.Value;
        GArray sessionUnits = sessionUnitsLease.Value;

        _test.Eq(typedUnits.Count, 5, "mist_hollow stage 2 应构建 5 个敌方单位。");
        _test.Eq(
            CountUnitsByTemplate(typedUnits, "mist_beast"),
            2,
            "mist_hollow stage 2 应包含 2 只 mist_beast。"
        );
        _test.Eq(
            CountUnitsByTemplate(typedUnits, "mist_harrier"),
            2,
            "mist_hollow stage 2 应包含 2 只 mist_harrier。"
        );
        _test.Eq(
            CountUnitsByTemplate(typedUnits, "mist_weaver"),
            1,
            "mist_hollow stage 2 应包含 1 只 mist_weaver。"
        );
        _test.Eq(typedUnits.Count, sessionUnits.Count, "不同 typed 输入源构建的 enemy unit 数量应一致。");
        _test.Eq(
            SummarizeUnits(typedUnits),
            SummarizeUnits(sessionUnits),
            "不同 typed 输入源构建的 enemy unit 结果应保持一致。"
        );
    }

    private void TestEncounterBuilderUnlocksCasterMpResources()
    {
        using GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        using EncounterRosterBuilder builder = new();
        builder.Setup(
            gameSession.GetBattleEncounterDefinitions(),
            gameSession.GetEncounterRosterDefinitions(),
            gameSession.GetEnemyTemplateDefinitions()
        );

        foreach (StringName templateId in new[] { new StringName("mist_beast"), new StringName("mist_weaver"), new StringName("wolf_shaman") })
        {
            BattleUnitState unit = BuildSingleTemplateUnit(builder, gameSession, templateId);
            _test.True(unit != null, $"{templateId} caster resource visibility 回归应能构建单位。");
            if (unit == null)
            {
                continue;
            }

            _test.True(unit.GetCurrentMp() > 0, $"{templateId} 模板应带有真实 MP 池。");
            _test.True(
                unit.HasCombatResourceUnlocked(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp)),
                $"{templateId} 通过 EncounterRosterBuilder 入场时应解锁 MP 资源显示。"
            );
        }
    }

    private void TestEncounterBuilderProjectsTemplateCognition()
    {
        using GameSession gameSession =
            GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        using EncounterRosterBuilder builder = new();
        builder.Setup(
            gameSession.GetBattleEncounterDefinitions(),
            gameSession.GetEncounterRosterDefinitions(),
            gameSession.GetEnemyTemplateDefinitions()
        );

        var expectedByTemplate =
            new Dictionary<StringName, BattleCognitionKind>
            {
                ["skeleton_soldier"] =
                    BattleCognitionKind.Mindless,
                ["wolf_raider"] =
                    BattleCognitionKind.Instinctive,
                ["red_dragon"] =
                    BattleCognitionKind.Sapient,
            };
        foreach (
            (StringName templateId, BattleCognitionKind expected)
                in expectedByTemplate
        )
        {
            BattleUnitState unit = BuildSingleTemplateUnit(
                builder,
                gameSession,
                templateId
            );
            _test.True(
                unit != null,
                $"{templateId} 应能通过正式 EncounterRosterBuilder 构建战斗单位。"
            );
            _test.Eq(
                unit?.GetBaseCognitionKindTyped()
                    ?? BattleCognitionKind.Unknown,
                expected,
                $"{templateId} 的模板认知应原样投影到 BattleUnitState。"
            );
            _test.Eq(
                unit?.GetEffectiveCognitionKindTyped()
                    ?? BattleCognitionKind.Unknown,
                expected,
                $"{templateId} 无临时限制时的有效认知应等于模板基础认知。"
            );
        }
    }

    private void TestEnemyAttackEquipmentProjectsAbilitySourceAndCreatureTags()
    {
        using EncounterRosterBuilder builder = new();
        StringName grantedSkillId = "enemy_flame_equipment_skill";
        TestItemDefinitionBuilder weapon = MakeWeapon("enemy_flame_blade");
        weapon.trait_ids = new GStringNameArray { "trait.weapon.flame" };
        weapon.tags = new GStringNameArray { "blade" };
        ItemDefinition weaponDefinition = weapon.ToDefinition();
        var itemDefinitions = new Dictionary<StringName, ItemDefinition>
        {
            [weaponDefinition.ItemId] = weaponDefinition,
        };
        var traitDefs = new Dictionary<StringName, TraitDefinition>
        {
            ["trait.weapon.flame"] = new TraitDefinition(
                "trait.weapon.flame",
                "Flame Weapon",
                "Fixture trait.",
                [new StringName("weapon_feat")],
                [new StringName("equipment_fixed")],
                "halfling_luck",
                "on_natural_one",
                "stack_by_instance",
                "none",
                "none",
                "",
                0,
                0,
                System.Array.Empty<AttributeModifierDefinition>(),
                System.Array.Empty<StringName>(),
                System.Array.Empty<StringName>(),
                System.Array.Empty<StringName>(),
                System.Array.Empty<TraitDamageResistanceEntryDefinition>(),
                System.Array.Empty<TraitSaveBonusEntryDefinition>(),
                System.Array.Empty<TraitSaveTagBonusEntryDefinition>(),
                System.Array.Empty<TraitPassiveStatusEffectDefinition>(),
                System.Array.Empty<TraitRollValueSchemaEntryDefinition>()
            ),
        };
        var bindings = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
        {
            ["binding.weapon.flame"] = new EquipmentAbilityBindingDefinition
            {
                BindingId = "binding.weapon.flame",
                TraitId = "trait.weapon.flame",
                AllowedSourceKinds = new HashSet<StringName> { "equipment_fixed" },
                RequiredTraitCategories = new HashSet<StringName> { "weapon_feat" },
                RequiredItemTags = new HashSet<StringName> { "blade" },
                SupportedEquipmentTypeIds = new HashSet<StringName> { "weapon" },
                GrantedActions = new EquipmentGrantedActionDefinition[]
                {
                    new()
                    {
                        GrantedActionId = "grant.enemy_flame_equipment_skill",
                        GrantedKind = EquipmentGrantedActionKind.Skill,
                        SkillId = grantedSkillId,
                        SkillLevel = 1,
                    },
                },
            },
        };
        TestEnemyTemplateDefinitionBuilder templateBuilder = BuildEnemyTemplate(
            "flame_enemy",
            weapon.item_id
        );
        templateBuilder.Tags.Add("undead");
        EnemyTemplateDefinition template = templateBuilder.Build(itemDefinitions);
        var enemyTemplates = new Dictionary<StringName, EnemyTemplateDefinition>
        {
            [template.TemplateId] = template,
        };
        SetupSingleTemplateEncounter(
            builder,
            "flame_enemy_encounter",
            template.TemplateId
        );

        using GodotProjectionLease<GArray> enemyUnitsLease =
            builder.BuildEnemyUnitsFromDefinitionsLease(
            BuildEncounterAnchor("flame_enemy_encounter", template.TemplateId),
            new Dictionary<StringName, SkillDefinition>(),
            enemyTemplates,
            new Dictionary<StringName, EnemyAiBrainDefinition>(),
            itemDefinitions,
            traitDefs: traitDefs,
            equipmentAbilityBindings: bindings
        );
        GArray enemyUnits = enemyUnitsLease.Value;

        _test.Eq(enemyUnits.Count, 1, "enemy template fixture 应生成一个敌方单位。");
        BattleUnitState unit = enemyUnits.Count > 0
            && BattleUnitState.TryReadUnitPayload(enemyUnits[0], out BattleUnitState parsed)
                ? parsed
                : null;
        _test.True(unit != null, "enemy template fixture 生成的 payload 应能读取为 BattleUnitState。");
        if (unit == null)
        {
            return;
        }

        templateBuilder.Tags.Clear();
        templateBuilder.Tags.Add("construct");
        _test.True(
            BattleEquipmentAbilityProjectionService.UnitHasCreatureTypeTag(unit, "undead"),
            "creature type check 应读取 BattleUnitState.creature_type_tags，而不是回查敌人模板。"
        );
        _test.True(
            !BattleEquipmentAbilityProjectionService.UnitHasCreatureTypeTag(unit, "construct"),
            "模板后续变化不应改变已投影单位的 creature type check。"
        );
        _test.Eq(
            unit.GetEquipmentAbilitySourcesReadViewTyped().Count,
            1,
            "enemy attack equipment 应投影 battle-only equipment ability source。"
        );
        BattleEquipmentAbilitySourceReadView source =
            unit.GetEquipmentAbilitySourcesReadViewTyped()[0];
        _test.Eq(
            source.SourceKind,
            EquipmentAbilitySourceKind.EnemyBattleOnlyEquipment,
            "enemy equipment ability source 应标记为 battle-only。"
        );
        _test.Eq(
            source.SourceEquipmentInstanceId,
            new StringName(""),
            "enemy battle-only equipment source 不应携带持久装备 instance id。"
        );
        _test.Eq(
            source.EquipmentDefId,
            weapon.item_id,
            "enemy equipment ability source 应保留攻击装备 item id。"
        );
        _test.True(
            source.AbilityIds.Contains("binding.weapon.flame"),
            "enemy equipment ability source 应列出匹配绑定 id。"
        );

        SkillDefinition grantedSkill = TestSkillDefinitionProjection.BuildSkill(
            grantedSkillId,
            displayName: "enemy flame equipment skill",
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(grantedSkillId)
        );
        BattleSkillAvailabilityService service = new(
            new Dictionary<StringName, SkillDefinition>
            {
                [grantedSkillId] = grantedSkill,
            },
            bindings
        );
        BattleState usageState = new();
        BattleSkillAvailabilityView view = service.BuildView(
            new BattleSkillAvailabilityQuery
            {
                User = unit,
                IncludeKnownSkills = false,
                IncludeEquipmentSkills = true,
                Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                WorldStep = 0,
                BattleState = usageState,
            }
        );
        _test.True(
            TryFindSkillEntry(view, grantedSkillId, out BattleAvailableSkillEntry entry),
            "enemy battle-only equipment source 应生成装备技能入口。"
        );
        _test.True(entry?.IsSelectable == true, "enemy battle-only 装备技能首次应可用。");
        _test.True(
            EquipmentAbilityUsageRuntime.TryCommitUsage(unit, entry, worldStep: 0, usageState),
            "enemy battle-only 装备技能应能用 effective key 提交同回合使用。"
        );
        StringName expectedTurnUseKey = new(
            $"equipment_skill_turn_use:{EquipmentAbilityUsageRuntime.ResolveOwner(unit, source).StableKey}:grant.enemy_flame_equipment_skill"
        );
        _test.True(
            unit.HasPerTurnChargeTyped(expectedTurnUseKey),
            $"enemy battle-only 装备技能应写入 effective key 同回合 charge。entry_key={entry?.EntryRef.SourceEquipmentEffectiveInstanceKey} source_key={source.EffectiveInstanceKey} charges={SummarizeCharges(unit)}"
        );
        BattleSkillAvailabilityView sameTurnView = service.BuildView(
            new BattleSkillAvailabilityQuery
            {
                User = unit,
                IncludeKnownSkills = false,
                IncludeEquipmentSkills = true,
                Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                WorldStep = 0,
                BattleState = usageState,
            }
        );
        _test.True(
            TryFindSkillEntry(sameTurnView, grantedSkillId, out BattleAvailableSkillEntry sameTurnEntry),
            "enemy battle-only 装备技能提交后入口仍应可见。"
        );
        _test.False(sameTurnEntry?.IsSelectable ?? true, "enemy battle-only 装备技能同一行动回合不能再次使用。");
        _test.Eq(
            sameTurnEntry?.DisabledReason ?? new StringName(""),
            EquipmentAbilityUsageRuntime.PerActionTurnUseExhaustedReason,
            "enemy battle-only 装备技能同回合限制应使用 effective key 生效。"
        );
    }

    private void TestEncounterBuilderProjectsEnemyPracticeProfile()
    {
        using GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        using EncounterRosterBuilder builder = new();
        TestEnemyTemplateDefinitionBuilder templateBuilder = BuildEnemyTemplate(
            "practice_profile_enemy", "practice_profile_enemy_weapon");
        templateBuilder.PracticeProfile = new EnemyPracticeProfileDefinition(
            "monster_balanced_elite", "adult", 100, 100, true, 4,
            PrimalAspectKind.EternalSpring,
            new[] { new StringName("af_root_stance"), new StringName("af_turtle_pulse") }
        );
        ItemDefinition weapon = MakeWeapon("practice_profile_enemy_weapon").ToDefinition();
        var itemDefinitions = new Dictionary<StringName, ItemDefinition> { [weapon.ItemId] = weapon };
        EnemyTemplateDefinition template = templateBuilder.Build(itemDefinitions);
        StringName encounterId = "practice_profile_enemy_encounter";
        SetupSingleTemplateEncounter(
            builder, encounterId, template.TemplateId,
            new Dictionary<StringName, EnemyTemplateDefinition> { [template.TemplateId] = template },
            gameSession.GetContentCatalogTyped().GetPracticeDefinitionsTyped());

        IReadOnlyList<BattleUnitState> units = builder.BuildEnemyUnitStatesFromDefinitions(
            BuildEncounterAnchor(encounterId, template.TemplateId),
            gameSession.GetSkillDefinitionsTyped(),
            new Dictionary<StringName, EnemyTemplateDefinition> { [template.TemplateId] = template },
            new Dictionary<StringName, EnemyAiBrainDefinition>(), itemDefinitions);
        BattleUnitState unit = units.Count == 1 ? units[0] : null;
        _test.True(unit != null, "带修炼 profile 的敌方模板应经 roster 构建单位。");
        if (unit == null) return;
        BattleUnitPracticeReadView practice = ((BattleUnitReadView)unit).Practice;
        _test.True(practice.OwnerPresent && practice.Values.AuraActive,
            "roster 投影应冻结敌方修炼头并保留开局斗气激发态。");
        _test.True(practice.Header.HarmonyResonanceTier == 4
            && practice.Header.PrimalAspect == PrimalAspectKind.EternalSpring
            && practice.HasAffix(PracticeAffixKind.RootStance),
            "roster 投影应保留敌方混元层级、法相和签名词条。");
        _test.Eq(unit.GetCurrentMp(), unit.attribute_snapshot.GetValue(AttributeService.MP_MAX),
            "100% MP 填充应把敌方当前 MP 精确设为修炼后的上限。");
        _test.Eq(unit.GetCurrentAura(), unit.attribute_snapshot.GetValue(AttributeService.AURA_MAX),
            "100% 斗气填充应把敌方当前斗气精确设为修炼后的上限。");
    }

    private void TestEncounterBuilderSeedsLegacyAuraCaster()
    {
        using GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        using EncounterRosterBuilder builder = new();
        TestEnemyTemplateDefinitionBuilder templateBuilder = BuildEnemyTemplate(
            "legacy_aura_enemy", "legacy_aura_enemy_weapon");
        templateBuilder.SkillIds.Add("aura_activation");
        ItemDefinition weapon = MakeWeapon("legacy_aura_enemy_weapon").ToDefinition();
        var itemDefinitions = new Dictionary<StringName, ItemDefinition> { [weapon.ItemId] = weapon };
        EnemyTemplateDefinition template = templateBuilder.Build(itemDefinitions);
        StringName encounterId = "legacy_aura_enemy_encounter";
        SetupSingleTemplateEncounter(
            builder,
            encounterId,
            template.TemplateId,
            new Dictionary<StringName, EnemyTemplateDefinition> { [template.TemplateId] = template }
        );

        IReadOnlyList<BattleUnitState> units = builder.BuildEnemyUnitStatesFromDefinitions(
            BuildEncounterAnchor(encounterId, template.TemplateId),
            gameSession.GetSkillDefinitionsTyped(),
            new Dictionary<StringName, EnemyTemplateDefinition> { [template.TemplateId] = template },
            new Dictionary<StringName, EnemyAiBrainDefinition>(),
            itemDefinitions
        );
        BattleUnitState unit = units.Count == 1 ? units[0] : null;
        _test.True(unit != null, "无 profile 的存量斗气施法敌方应经 roster 构建单位。");
        if (unit == null) return;
        int auraMax = unit.attribute_snapshot.GetValue(AttributeService.AURA_MAX);
        _test.True(auraMax > 0, "无 profile 的耗斗气敌方应获得兼容性斗气容器。");
        _test.Eq(unit.GetCurrentAura(), auraMax,
            "无 profile 的耗斗气敌方入场时应以满斗气初始化。");
        _test.True(
            unit.HasCombatResourceUnlocked(CombatResourceIds.ToStringName(CombatResourceIdKind.Aura)),
            "无 profile 的耗斗气敌方应解锁斗气资源。"
        );
    }

    private void TestPlainLootPreviewMatchesTypedDefinitions()
    {
        using GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        using EncounterRosterBuilder builder = new();
        builder.Setup(
            gameSession.GetBattleEncounterDefinitions(),
            gameSession.GetEncounterRosterDefinitions(),
            gameSession.GetEnemyTemplateDefinitions()
        );

        EncounterAnchorData encounterAnchor = new()
        {
            entity_id = "wolf_den_typed_loot_boundary",
            display_name = "Wolf Den",
            world_coord = new Vector2I(4, 4),
            faction_id = "hostile",
            region_tag = "north_wilds",
            vision_range = 2,
            encounter_kind = EncounterAnchorData.ToStringName(EncounterAnchorKind.Settlement),
            encounter_profile_id = "wolf_den",
            growth_stage = 0,
            suppressed_until_step = 0,
        };

        IReadOnlyList<IReadOnlyDictionary<string, object>> plainLoot =
            builder.BuildLootEntriesPlain(encounterAnchor);
        IReadOnlyList<IReadOnlyDictionary<string, object>> explicitPlainLoot =
            builder.BuildLootEntriesPlain(
            encounterAnchor,
            gameSession.GetContentCatalogTyped().GetSkillDefinitionsTyped(),
            gameSession.GetEnemyTemplateDefinitions(),
            gameSession.GetEnemyAiBrainDefinitions(),
            gameSession.GetItemDefsTyped()
        );

        _test.Eq(plainLoot.Count, 2, "wolf_den stage 0 应聚合为两条战利品预览（荒狼皮与封缄急件）。");
        IReadOnlyDictionary<string, object> hideEntry = null;
        IReadOnlyDictionary<string, object> dispatchEntry = null;
        foreach (IReadOnlyDictionary<string, object> entry in plainLoot)
        {
            string itemId = PlainString(entry, "item_id");
            if (itemId == "beast_hide")
                hideEntry = entry;
            else if (itemId == "sealed_dispatch")
                dispatchEntry = entry;
        }
        _test.True(hideEntry != null, "wolf_den stage 0 应预览荒狼皮掉落。");
        if (hideEntry != null)
        {
            _test.Eq(
                PlainString(hideEntry, "drop_source_kind"),
                "encounter_roster",
                "wolf_den 战利品应标记 encounter_roster 来源。"
            );
            _test.Eq(
                PlainString(hideEntry, "drop_source_id"),
                "wolf_den",
                "wolf_den 战利品应保留 roster id。"
            );
            _test.Eq(
                PlainInt(hideEntry, "quantity", 0),
                2,
                "wolf_den stage 0 的两只 wolf_raider 应聚合为 2 个 beast_hide。"
            );
        }
        _test.True(dispatchEntry != null, "wolf_den stage 0 应预览封缄急件掉落。");
        if (dispatchEntry != null)
        {
            _test.Eq(
                PlainInt(dispatchEntry, "quantity", 0),
                2,
                "wolf_den stage 0 的两只 wolf_raider 应聚合为 2 个 sealed_dispatch。"
            );
        }
        _test.Eq(plainLoot.Count, explicitPlainLoot.Count, "plain loot preview 数量应一致。");
        _test.Eq(
            SummarizeLoot(plainLoot),
            SummarizeLoot(explicitPlainLoot),
            "不同 typed definition 输入源的 plain loot preview 结果应保持一致。"
        );
    }

    private static string SummarizeUnits(GArray units)
    {
        List<string> values = new();
        foreach (Variant unitValue in units ?? new GArray())
        {
            if (!BattleUnitState.TryReadUnitPayload(unitValue, out BattleUnitState unit) || unit == null)
            {
                values.Add("null");
                continue;
            }
            BattleWeaponProjectionValues weapon =
                unit.GetWeaponProjectionReadViewTyped().Values;
            values.Add(
                $"{unit.enemy_template_id}|{unit.ai_brain_id}|{unit.ai_state_id}|{unit.display_name}|{weapon.ProfileKind}|{weapon.ItemId}|{unit.GetCurrentHp()}|{unit.GetCurrentStamina()}|{unit.GetKnownSkillLevelTyped("basic_attack", 0)}"
            );
        }
        return string.Join(" || ", values);
    }

    private static int CountUnitsByTemplate(GArray units, StringName templateId)
    {
        int count = 0;
        foreach (Variant unitValue in units ?? new GArray())
        {
            if (
                BattleUnitState.TryReadUnitPayload(unitValue, out BattleUnitState unit)
                && unit?.enemy_template_id == templateId
            )
            {
                count += 1;
            }
        }
        return count;
    }

    private static string SummarizeLoot(
        IReadOnlyList<IReadOnlyDictionary<string, object>> lootEntries
    )
    {
        List<string> values = new();
        foreach (
            IReadOnlyDictionary<string, object> entry in
            lootEntries ?? System.Array.Empty<IReadOnlyDictionary<string, object>>()
        )
        {
            if (entry == null)
            {
                values.Add("non_dict");
                continue;
            }
            values.Add(
                $"{PlainString(entry, "drop_source_kind")}|{PlainString(entry, "drop_source_id")}|{PlainString(entry, "drop_entry_id")}|{PlainString(entry, "item_id")}|{PlainInt(entry, "quantity", 0)}"
            );
        }
        return string.Join(" || ", values);
    }

    private static string PlainString(
        IReadOnlyDictionary<string, object> values,
        string key,
        string fallback = ""
    )
    {
        return values != null
            && values.TryGetValue(key, out object value)
            && value is string text
                ? text
                : fallback;
    }

    private static int PlainInt(
        IReadOnlyDictionary<string, object> values,
        string key,
        int fallback = 0
    )
    {
        return values != null
            && values.TryGetValue(key, out object value)
            && value is int number
                ? number
                : fallback;
    }

    private static bool TryFindSkillEntry(
        BattleSkillAvailabilityView view,
        StringName skillId,
        out BattleAvailableSkillEntry result
    )
    {
        result = null;
        foreach (BattleAvailableSkillEntry entry in view?.SkillEntries ?? new List<BattleAvailableSkillEntry>())
        {
            if (entry?.EntryRef.SkillId == skillId)
            {
                result = entry;
                return true;
            }
        }
        return false;
    }

    private static string SummarizeCharges(BattleUnitState unit)
    {
        List<string> values = new();
        foreach ((StringName key, int value) in unit?.GetPerTurnChargesTyped() ?? new Dictionary<StringName, int>())
            values.Add($"{key}:{value}");
        return string.Join(",", values);
    }

    private static BattleUnitState BuildSingleTemplateUnit(
        EncounterRosterBuilder builder,
        GameSession gameSession,
        StringName templateId
    )
    {
        StringName encounterProfileId = $"test_{templateId}_encounter";
        SetupSingleTemplateEncounter(builder, encounterProfileId, templateId);
        EncounterAnchorData encounterAnchor = new()
        {
            entity_id = $"{templateId}_typed_mp_unlock",
            display_name = templateId.ToString(),
            world_coord = new Vector2I(3, 3),
            faction_id = "hostile",
            region_tag = "typed_tests",
            vision_range = 2,
            encounter_kind = EncounterAnchorData.ToStringName(EncounterAnchorKind.Single),
            encounter_profile_id = encounterProfileId,
            growth_stage = 0,
            suppressed_until_step = 0,
        };

        using GodotProjectionLease<GArray> enemyUnitsLease = builder.BuildEnemyUnitsLease(
            encounterAnchor,
            gameSession.GetContentCatalogTyped().GetSkillDefinitionsTyped(),
            gameSession.GetEnemyTemplateDefinitions(),
            gameSession.GetEnemyAiBrainDefinitions(),
            gameSession.GetItemDefsTyped()
        );
        GArray enemyUnits = enemyUnitsLease.Value;
        return enemyUnits.Count > 0
            && BattleUnitState.TryReadUnitPayload(enemyUnits[0], out BattleUnitState unit)
                ? unit
                : null;
    }

    private static EncounterAnchorData BuildEncounterAnchor(StringName encounterId, StringName templateId)
    {
        return new EncounterAnchorData
        {
            entity_id = encounterId,
            display_name = templateId.ToString(),
            world_coord = new Vector2I(3, 3),
            faction_id = "hostile",
            region_tag = "typed_tests",
            vision_range = 2,
            encounter_kind = EncounterAnchorData.ToStringName(EncounterAnchorKind.Single),
            encounter_profile_id = encounterId,
            growth_stage = 0,
            suppressed_until_step = 0,
        };
    }

    private static void SetupSingleTemplateEncounter(
        EncounterRosterBuilder builder,
        StringName encounterProfileId,
        StringName templateId,
        IReadOnlyDictionary<StringName, EnemyTemplateDefinition> enemyTemplates = null,
        PracticeCatalogDefinition practiceCatalog = null
    )
    {
        StringName rosterProfileId = $"{encounterProfileId}_roster";
        WildEncounterRosterDefinition roster = new(
            rosterProfileId,
            templateId.ToString(),
            0,
            1,
            new[]
            {
                new WildEncounterRosterStageDefinition(
                    0,
                    new[]
                    {
                        new WildEncounterRosterUnitEntryDefinition(
                            templateId,
                            1,
                            templateId.ToString()
                        ),
                    }
                ),
            }
        );
        BattleEncounterDefinition encounter = new(
            encounterProfileId,
            templateId.ToString(),
            rosterProfileId,
            BattleEliminationObjectiveDefinition.Instance,
            new BattleEncounterWorldResolutionDefinition(
                BattleWorldResolutionMode.Clear,
                BattleWorldResolutionMode.Preserve,
                BattleWorldResolutionMode.Preserve,
                0
            )
        );
        builder.Setup(
            new Dictionary<StringName, BattleEncounterDefinition>
            {
                [encounterProfileId] = encounter,
            },
            new Dictionary<StringName, WildEncounterRosterDefinition>
            {
                [rosterProfileId] = roster,
            },
            enemyTemplates ?? new Dictionary<StringName, EnemyTemplateDefinition>(),
            practiceCatalog: practiceCatalog
        );
    }

    private static TestEnemyTemplateDefinitionBuilder BuildEnemyTemplate(
        StringName templateId,
        StringName attackEquipmentItemId
    )
    {
        var builder = new TestEnemyTemplateDefinitionBuilder
        {
            TemplateId = templateId,
            DisplayName = templateId.ToString(),
            BrainId = "",
            CognitionKind = "sapient",
            EnemyCount = 1,
            BodySize = BattleUnitState.BodySizeMedium,
            AttackEquipmentItemId = attackEquipmentItemId,
        };
        builder.BaseAttributeOverrides["strength"] = 10;
        builder.BaseAttributeOverrides["agility"] = 10;
        builder.BaseAttributeOverrides["constitution"] = 10;
        builder.BaseAttributeOverrides["perception"] = 10;
        builder.BaseAttributeOverrides["intelligence"] = 10;
        builder.BaseAttributeOverrides["willpower"] = 10;
        return builder;
    }

    private static TestItemDefinitionBuilder MakeWeapon(StringName itemId)
    {
        return new TestItemDefinitionBuilder
        {
            item_id = itemId,
            CategoryKind = ItemCategoryKind.Equipment,
            EquipmentTypeKind = ItemEquipmentTypeKind.Weapon,
            equipment_slot_ids = new Godot.Collections.Array<string> { "main_hand" },
            is_stackable = false,
            max_stack = 1,
            weapon_profile = new TestWeaponProfileDefinitionBuilder
            {
                weapon_type_id = "shortsword",
                training_group = "martial",
                range_type = "melee",
                family = "sword",
                damage_tag = TestItemDefinitionBuilder.ToStringName(WeaponPhysicalDamageTagKind.Slash),
                attack_range = 1,
                one_handed_dice = new TestWeaponDamageDiceDefinitionBuilder
                {
                    dice_count = 1,
                    dice_sides = 6,
                    flat_bonus = 0,
                },
            },
        };
    }

    private static int DictInt(GDictionary dictionary, string key, int fallback)
    {
        if (dictionary == null || !dictionary.ContainsKey(key))
        {
            return fallback;
        }
        Variant value = dictionary[key];
        return value.VariantType == Variant.Type.Int ? value.AsInt32() : fallback;
    }

    private static string DictString(GDictionary dictionary, string key)
    {
        if (dictionary == null || !dictionary.ContainsKey(key))
        {
            return "";
        }
        Variant value = dictionary[key];
        return value.VariantType == Variant.Type.Nil ? "" : value.ToString();
    }

}
