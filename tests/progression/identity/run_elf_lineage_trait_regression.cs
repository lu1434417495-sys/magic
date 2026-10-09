using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_elf_lineage_trait_regression : LifecycleTestSceneTree
{
    private static readonly StringName[] RelevantVisionTags =
    {
        "normal_vision",
        "darkvision",
        "superior_darkvision",
    };

    private static readonly StringName[] RelevantProficiencyTags =
    {
        "perception",
        "weapon_type_longsword",
        "weapon_type_shortsword",
        "weapon_type_shortbow",
        "weapon_type_longbow",
        "weapon_type_rapier",
        "weapon_type_hand_crossbow",
        "weapon_type_spear",
        "weapon_type_pike",
        "weapon_type_halberd",
        "weapon_type_glaive",
        "light_armor",
        "shield",
        "stealth",
    };

    private static readonly StringName[] RelevantTraitIds =
    {
        "fey_ancestry",
        "darkvision",
        "superior_darkvision",
        "keen_senses",
        "trance",
        "elven_weapon_training",
        "drow_weapon_training",
        "drow_magic",
        "civil_militia",
        "racial_spell_grant",
        "fleet_of_foot",
        "mask_of_the_wild",
    };

    private static readonly LineageExpectation[] Lineages =
    {
        new(
            "elf",
            "high_elf",
            new[] { "darkvision" },
            new[]
            {
                "perception",
                "weapon_type_longsword",
                "weapon_type_shortsword",
                "weapon_type_shortbow",
                "weapon_type_longbow",
            },
            new[]
            {
                Trait("fey_ancestry", "elf"),
                Trait("darkvision", "elf"),
                Trait("keen_senses", "elf"),
                Trait("trance", "elf"),
                Trait("elven_weapon_training", "elf"),
                Trait("racial_spell_grant", "high_elf"),
            }
        ),
        new(
            "elf",
            "gold_elf",
            new[] { "darkvision" },
            new[]
            {
                "perception",
                "weapon_type_longsword",
                "weapon_type_shortsword",
                "weapon_type_shortbow",
                "weapon_type_longbow",
            },
            new[]
            {
                Trait("fey_ancestry", "elf"),
                Trait("darkvision", "elf"),
                Trait("keen_senses", "elf"),
                Trait("trance", "elf"),
                Trait("elven_weapon_training", "elf"),
            }
        ),
        new(
            "elf",
            "wood_elf",
            new[] { "darkvision" },
            new[]
            {
                "perception",
                "weapon_type_longsword",
                "weapon_type_shortsword",
                "weapon_type_shortbow",
                "weapon_type_longbow",
                "stealth",
            },
            new[]
            {
                Trait("fey_ancestry", "elf"),
                Trait("darkvision", "elf"),
                Trait("keen_senses", "elf"),
                Trait("trance", "elf"),
                Trait("elven_weapon_training", "elf"),
                Trait("fleet_of_foot", "wood_elf"),
                Trait("mask_of_the_wild", "wood_elf"),
            }
        ),
        new(
            "drow",
            "lolth_sworn_drow",
            new[] { "superior_darkvision" },
            new[]
            {
                "weapon_type_rapier",
                "weapon_type_shortsword",
                "weapon_type_hand_crossbow",
            },
            new[]
            {
                Trait("fey_ancestry", "drow"),
                Trait("superior_darkvision", "drow"),
                Trait("trance", "drow"),
                Trait("drow_weapon_training", "drow"),
                Trait("drow_magic", "drow"),
            }
        ),
        new(
            "drow",
            "seldarine_drow",
            new[] { "superior_darkvision" },
            new[]
            {
                "weapon_type_rapier",
                "weapon_type_shortsword",
                "weapon_type_hand_crossbow",
            },
            new[]
            {
                Trait("fey_ancestry", "drow"),
                Trait("superior_darkvision", "drow"),
                Trait("trance", "drow"),
                Trait("drow_weapon_training", "drow"),
                Trait("drow_magic", "drow"),
            }
        ),
        new(
            "half_elf",
            "high_half_elf",
            new[] { "darkvision" },
            new[]
            {
                "weapon_type_spear",
                "weapon_type_pike",
                "weapon_type_halberd",
                "weapon_type_glaive",
                "light_armor",
                "shield",
            },
            new[]
            {
                Trait("fey_ancestry", "half_elf"),
                Trait("darkvision", "half_elf"),
                Trait("civil_militia", "half_elf"),
                Trait("racial_spell_grant", "high_half_elf"),
            }
        ),
        new(
            "half_elf",
            "wood_half_elf",
            new[] { "darkvision" },
            new[]
            {
                "weapon_type_spear",
                "weapon_type_pike",
                "weapon_type_halberd",
                "weapon_type_glaive",
                "light_armor",
                "shield",
                "stealth",
            },
            new[]
            {
                Trait("fey_ancestry", "half_elf"),
                Trait("darkvision", "half_elf"),
                Trait("civil_militia", "half_elf"),
                Trait("fleet_of_foot", "wood_half_elf"),
                Trait("mask_of_the_wild", "wood_half_elf"),
            }
        ),
        new(
            "half_elf",
            "drow_half_elf",
            new[] { "darkvision" },
            new[]
            {
                "weapon_type_spear",
                "weapon_type_pike",
                "weapon_type_halberd",
                "weapon_type_glaive",
                "light_armor",
                "shield",
            },
            new[]
            {
                Trait("fey_ancestry", "half_elf"),
                Trait("darkvision", "half_elf"),
                Trait("civil_militia", "half_elf"),
                Trait("drow_magic", "drow_half_elf"),
            },
            hasIllusionAdvantage: true
        ),
    };

    private readonly TestHarness _test = new();
    private ContentSnapshot _content;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            _content = GameSessionTestFactory.GetProcessSnapshot();
            TestLineageTraitsThroughBattleFactory();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            RequestTestExit(_test.Finish("Elf lineage trait regression"));
        }
    }

    private void TestLineageTraitsThroughBattleFactory()
    {
        var members = new Dictionary<StringName, PartyMemberState>();
        var party = new PartyState();
        foreach (LineageExpectation lineage in Lineages)
        {
            PartyMemberState member = CreateMember(lineage);
            _test.True(member != null, $"{lineage.SubraceId} 应可经正式建卡创建。" );
            if (member == null)
                continue;

            _test.Eq(member.race_id, lineage.RaceId,
                $"{lineage.SubraceId} 建卡结果不得串到其他种族。" );
            _test.Eq(member.subrace_id, lineage.SubraceId,
                $"{lineage.SubraceId} 建卡结果应保留所选亚种。" );
            _test.Eq(member.progression.SkillsTyped.Count, 0,
                $"{lineage.SubraceId} 的 trance/racial_spell_grant/drow_magic 等标记不得免费发放技能。" );

            members[lineage.SubraceId] = member;
            party.SetMemberState(member);
            party.active_member_ids.Add(member.member_id);
        }

        _test.Eq(members.Count, Lineages.Length, "八个精灵血统都应完成正式建卡。" );
        if (members.Count != Lineages.Length)
            return;

        party.leader_member_id = members[Lineages[0].SubraceId].member_id;
        party.main_character_member_id = party.leader_member_id;

        using var manager = new CharacterManagementModule();
        manager.setup(
            party,
            _content.Skills,
            _content.Professions,
            _content.Achievements,
            _content.Items,
            _content.Quests,
            _content.Traits,
            null,
            _content.IdentityCatalog
        );
        var runtime = new BattleRuntimeModule();
        try
        {
            runtime.setup(manager, _content.Skills, item_defs: _content.Items);
            IReadOnlyList<BattleUnitState> units = runtime._unit_factory.BuildAllyUnits(
                party,
                new GDictionary()
            );
            _test.Eq(units.Count, Lineages.Length,
                "BattleUnitFactory 应为八个正式创建成员各投影一个战斗单位。" );

            foreach (LineageExpectation lineage in Lineages)
            {
                PartyMemberState member = members[lineage.SubraceId];
                BattleUnitState unit = units.SingleOrDefault(
                    candidate => candidate.source_member_id == member.member_id
                );
                _test.True(unit != null,
                    $"BattleUnitFactory 应保留 {lineage.SubraceId} 的成员来源。" );
                if (unit == null)
                    continue;

                AssertVisionProjection(unit, lineage);
                AssertProficiencyProjection(unit, lineage);
                AssertEffectiveTraitOwnership(unit, lineage);
                AssertFeySaveAdvantages(unit, lineage);
                _test.Eq(member.progression.SkillsTyped.Count, 0,
                    $"{lineage.SubraceId} 完成 CharacterManagement 与战斗投影后仍不得获得免费技能。" );
            }
        }
        finally
        {
            runtime.dispose();
        }
    }

    private void AssertVisionProjection(BattleUnitState unit, LineageExpectation lineage)
    {
        BattleUnitVisionProficiencyReadView view = unit.GetVisionProficiencyReadViewTyped();
        _test.True(view.OwnerPresent, $"{lineage.SubraceId} 应具备正式视野/熟练标签 owner。" );
        _test.Eq(view.VisionTags.Count, lineage.VisionTags.Count,
            $"{lineage.SubraceId} 只应投影明确配置的普通或高级黑暗视觉标签。" );
        foreach (StringName tag in RelevantVisionTags)
        {
            bool expected = lineage.VisionTags.Contains(tag);
            _test.Eq(unit.HasVisionTag(tag), expected,
                $"{lineage.SubraceId} 的视野标签 {tag} 投影应为 {expected}。" );
        }
    }

    private void AssertProficiencyProjection(BattleUnitState unit, LineageExpectation lineage)
    {
        BattleUnitVisionProficiencyReadView view = unit.GetVisionProficiencyReadViewTyped();
        _test.Eq(view.ProficiencyTags.Count, lineage.ProficiencyTags.Count,
            $"{lineage.SubraceId} 的熟练标签数量应与该血统的明确期望一致。" );
        foreach (StringName tag in RelevantProficiencyTags)
        {
            bool expected = lineage.ProficiencyTags.Contains(tag);
            _test.Eq(unit.HasProficiencyTag(tag), expected,
                $"{lineage.SubraceId} 的熟练标签 {tag} 投影应为 {expected}。" );
        }
    }

    private void AssertEffectiveTraitOwnership(BattleUnitState unit, LineageExpectation lineage)
    {
        BattleEffectiveTraitInstanceListReadView instances =
            unit.GetEffectiveTraitsReadViewTyped().Instances;
        _test.Eq(instances.Count, lineage.Traits.Count,
            $"{lineage.SubraceId} 的真实 effective trait 数量不得混入其他亚种分支。" );

        foreach (ExpectedTrait expected in lineage.Traits)
        {
            _test.True(unit.HasEffectiveTrait(expected.TraitId),
                $"{lineage.SubraceId} 应拥有真实 effective trait {expected.TraitId}。" );
            BattleEffectiveTraitInstanceReadView instance = instances.FirstOrDefault(
                candidate => candidate.TraitId == expected.TraitId
            );
            _test.True(instance.IsPresent,
                $"{lineage.SubraceId} 的 {expected.TraitId} 应保留 effective trait 实例。" );
            if (!instance.IsPresent)
                continue;
            _test.Eq(instance.SourceType, new StringName("identity"),
                $"{lineage.SubraceId} 的 {expected.TraitId} 应归属身份来源。" );
            _test.Eq(instance.SourceId, expected.SourceId,
                $"{lineage.SubraceId} 的 {expected.TraitId} 应归属 {expected.SourceId}，不能串到其他种族或亚种。" );
        }

        foreach (StringName traitId in RelevantTraitIds)
        {
            bool expected = lineage.Traits.Any(trait => trait.TraitId == traitId);
            _test.Eq(unit.HasEffectiveTrait(traitId), expected,
                $"{lineage.SubraceId} 的 effective trait {traitId} 归属应为 {expected}。" );
        }
    }

    private void AssertFeySaveAdvantages(BattleUnitState unit, LineageExpectation lineage)
    {
        _test.True(unit.HasSaveAdvantageTag("charm"),
            $"{lineage.SubraceId} 应从妖精血统获得魅惑豁免优势。" );
        _test.True(unit.HasSaveAdvantageTag("sleep"),
            $"{lineage.SubraceId} 应从妖精血统获得睡眠豁免优势。" );
        _test.False(unit.HasSaveImmunityTag("charm"),
            $"{lineage.SubraceId} 的魅惑优势不得升级为免疫。" );
        _test.False(unit.HasSaveImmunityTag("sleep"),
            $"{lineage.SubraceId} 的睡眠优势不得升级为免疫。" );

        AssertSaveAdvantageAndCancellation(unit, FindSaveEffect(unit, "charm"), "charm",
            lineage.SubraceId);
        AssertSaveAdvantageAndCancellation(unit, FindSaveEffect(unit, "sleep"), "sleep",
            lineage.SubraceId);

        _test.Eq(unit.HasSaveAdvantageTag("illusion"), lineage.HasIllusionAdvantage,
            $"{lineage.SubraceId} 的幻术优势不得串入或漏出卓尔半精灵分支。" );
        _test.False(unit.HasSaveImmunityTag("illusion"),
            $"{lineage.SubraceId} 的幻术防护不得升级为免疫。" );
        if (lineage.HasIllusionAdvantage)
        {
            AssertSaveAdvantageAndCancellation(
                unit,
                FindSaveEffect(unit, "illusion"),
                "illusion",
                lineage.SubraceId
            );
        }
        else
        {
            AssertNormalSaveWithoutAdvantage(
                unit,
                FindSaveEffect(unit, "illusion"),
                "illusion",
                lineage.SubraceId
            );
        }
    }

    private void AssertNormalSaveWithoutAdvantage(
        BattleUnitState unit,
        CombatEffectDefinition effect,
        StringName saveTag,
        StringName subraceId
    )
    {
        _test.True(effect != null,
            $"{subraceId} 的 {saveTag} 负对照应找到带有效 DC 的生产技能效果。" );
        if (effect == null)
            return;

        BattleSaveResult result = BattleSaveResolver.ResolveSaveResult(
            unit,
            unit,
            effect,
            BattleSaveContext.WithSaveRollOverrides(new[] { 3, 17 })
        );
        _test.False(result.Immune,
            $"{subraceId} 的 {saveTag} 负对照不得短路为免疫。" );
        _test.Eq(result.AdvantageState, new StringName("normal"),
            $"{subraceId} 不得从其他分支继承 {saveTag} 优势。" );
        _test.Eq(result.NaturalRoll, 3,
            $"{subraceId} 的普通 {saveTag} 豁免应使用受控首骰 3，不能偷偷取高。" );
    }

    private void AssertSaveAdvantageAndCancellation(
        BattleUnitState unit,
        CombatEffectDefinition effect,
        StringName saveTag,
        StringName subraceId
    )
    {
        _test.True(effect != null,
            $"{subraceId} 的 {saveTag} 回归应找到带有效 DC 的生产技能效果。" );
        if (effect == null)
            return;

        BattleSaveResult advantage = BattleSaveResolver.ResolveSaveResult(
            unit,
            unit,
            effect,
            BattleSaveContext.WithSaveRollOverrides(new[] { 3, 17 })
        );
        _test.False(advantage.Immune,
            $"{subraceId} 的 {saveTag} 防护应真实投骰，不能短路为免疫。" );
        _test.Eq(advantage.AdvantageState, new StringName("advantage"),
            $"{subraceId} 的 {saveTag} 应被 BattleSaveResolver 识别为优势。" );
        _test.Eq(advantage.NaturalRoll, 17,
            $"{subraceId} 的 {saveTag} 优势应对受控投骰 3/17 取高。" );

        unit.AddSaveDisadvantageTagTyped(saveTag);
        BattleSaveResult cancelled = BattleSaveResolver.ResolveSaveResult(
            unit,
            unit,
            effect,
            BattleSaveContext.WithSaveRollOverrides(new[] { 3, 17 })
        );
        _test.Eq(cancelled.AdvantageState, new StringName("normal"),
            $"{subraceId} 的 {saveTag} 优势遇到同标签劣势应抵消为普通投骰。" );
        _test.Eq(cancelled.NaturalRoll, 3,
            $"{subraceId} 的 {saveTag} 抵消后不得继续从 3/17 中取高。" );
    }

    private CombatEffectDefinition FindSaveEffect(BattleUnitState source, StringName saveTag) =>
        _content.Skills.Values
            .Where(skill => skill.CombatProfile != null)
            .SelectMany(skill => skill.CombatProfile.EffectDefinitions)
            .FirstOrDefault(effect =>
                effect.SaveTag == saveTag
                && BattleSaveResolver.ResolveSaveDc(source, effect) > 0
            );

    private PartyMemberState CreateMember(LineageExpectation lineage)
    {
        using GDictionary payload = BuildCreationPayload(lineage);
        return CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
            $"elf_lineage_{lineage.SubraceId}",
            payload,
            _content.IdentityCatalog,
            creationWorldStep: 0
        );
    }

    private GDictionary BuildCreationPayload(LineageExpectation lineage)
    {
        AgeProfileDefinition profile = RacialGrowthRules.ResolveAgeProfile(
            _content.IdentityCatalog,
            lineage.RaceId,
            lineage.SubraceId
        );
        StringName stageId = profile?.CreationStageIds.FirstOrDefault() ?? new StringName("");
        int age = profile != null
            && stageId != ""
            && profile.DefaultAgeByStage.TryGetValue(stageId, out int defaultAge)
                ? defaultAge
                : 18;
        return new GDictionary
        {
            ["display_name"] = $"Elf Lineage {lineage.SubraceId}",
            ["race_id"] = lineage.RaceId,
            ["subrace_id"] = lineage.SubraceId,
            ["age_years"] = age,
            ["biological_age_years"] = age,
            ["astral_memory_years"] = 0,
            ["birth_at_world_step"] = 0,
            ["age_profile_id"] = profile?.ProfileId ?? new StringName(""),
            ["natural_age_stage_id"] = stageId,
            ["effective_age_stage_id"] = stageId,
            ["effective_age_stage_source_type"] = "",
            ["effective_age_stage_source_id"] = "",
            ["strength"] = 10,
            ["agility"] = 10,
            ["constitution"] = 10,
            ["perception"] = 10,
            ["intelligence"] = 10,
            ["willpower"] = 10,
            ["action_threshold"] = 30,
            ["reroll_count"] = 0,
        };
    }

    private static ExpectedTrait Trait(StringName traitId, StringName sourceId) =>
        new(traitId, sourceId);

    private readonly record struct ExpectedTrait(StringName TraitId, StringName SourceId);

    private sealed class LineageExpectation
    {
        internal LineageExpectation(
            StringName raceId,
            StringName subraceId,
            IEnumerable<string> visionTags,
            IEnumerable<string> proficiencyTags,
            IEnumerable<ExpectedTrait> traits,
            bool hasIllusionAdvantage = false
        )
        {
            RaceId = raceId;
            SubraceId = subraceId;
            VisionTags = ToStringNames(visionTags);
            ProficiencyTags = ToStringNames(proficiencyTags);
            Traits = (traits ?? Array.Empty<ExpectedTrait>()).ToArray();
            HasIllusionAdvantage = hasIllusionAdvantage;
        }

        internal StringName RaceId { get; }
        internal StringName SubraceId { get; }
        internal IReadOnlyList<StringName> VisionTags { get; }
        internal IReadOnlyList<StringName> ProficiencyTags { get; }
        internal IReadOnlyList<ExpectedTrait> Traits { get; }
        internal bool HasIllusionAdvantage { get; }

        private static IReadOnlyList<StringName> ToStringNames(IEnumerable<string> values) =>
            (values ?? Array.Empty<string>()).Select(value => new StringName(value)).ToArray();
    }
}
