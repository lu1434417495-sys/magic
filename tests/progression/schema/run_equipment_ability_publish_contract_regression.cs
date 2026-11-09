#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// Stage 3a of docs/archive/implementation-plans/landed/2026-10-17-equipment-ability-dispatch-fact-consolidation.md:
/// the catalog-free publish contract (EA-C01..C07 in the test-case design). Every
/// negative is a single violation on an otherwise valid pack and is checked through the
/// pure validator (<c>/packs/0</c>), JSON import (<c>/entries/0</c>) and a direct
/// ImportModel rebuild that must keep the last successful snapshot.
/// </summary>
public partial class run_equipment_ability_publish_contract_regression : LifecycleTestSceneTree
{
    private const string TraitId = "trait.contract";
    private const string SkillId = "skill.contract";
    private const string StatusId = "status.contract";
    private const string BindingId = "binding.contract";
    private const string BindingPointer = "/bindings/0";
    private const string ReactionPointer = "/bindings/0/reactions/0";
    private const string GrantConditionPointer = "/bindings/0/granted_actions/0/availability_conditions/conditions/0/payload";

    private readonly TestHarness _test = new();
    private int _conditionSequence;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestContractMatchesRuntimeRegistrations();
            TestProductionContentSatisfiesContract();
            TestOverlayConditionDomainMatrix();
            TestWorldEffectsHaveNoExecutableOwner();
            TestFatalSuccessRejectsAnyConditionObject();
            TestFatalSuccessRejectsRollGate();
            TestFactUseSiteTypesAndNestedCarriers();
            TestContainerLaneAndQueryDomainSupport();
            TestReactionFieldsFollowTheirLanes();
            TestEventFactsMustBeCapturedByEveryLane();
            TestRollGateAndCompareStructure();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected equipment ability publish contract exception: {exception}");
        }

        RequestTestExit(_test.Finish("Equipment ability publish contract regression"));
    }

    // The contract table and the runtime registrations describe the same trigger/timing
    // pairs, action kinds and wire facts; runtime-only facts stay out of the wire table.
    private void TestContractMatchesRuntimeRegistrations()
    {
        var contractPairs = new HashSet<(EquipmentAbilityTriggerKind, EquipmentAbilityTimingKind)>();
        foreach (EquipmentAbilityLaneContract lane in EquipmentAbilitySupportContract.Lanes)
        {
            bool projectable =
                EquipmentAbilityDefinitionProjection.TryParseTrigger(lane.Trigger, out EquipmentAbilityTriggerKind trigger)
                & EquipmentAbilityDefinitionProjection.TryParseTiming(lane.Timing, out EquipmentAbilityTimingKind timing);
            _test.True(projectable, $"lane {lane.LaneId} names a projectable trigger/timing");
            if (projectable)
                contractPairs.Add((trigger, timing));
            foreach (string kind in lane.ActionKinds)
            {
                _test.True(
                    EquipmentAbilityPayloadKindCatalog.Actions.ContainsKey(kind),
                    $"lane {lane.LaneId} kind {kind} is a catalog action kind"
                );
            }
        }
        var runtimePairs = new HashSet<(EquipmentAbilityTriggerKind, EquipmentAbilityTimingKind)>();
        foreach ((EquipmentAbilityTriggerKind trigger, EquipmentAbilityTriggerTimingSpec spec) in EquipmentAbilityBuiltInHandlerSpecs.BuildTriggerTimingSpecs())
        {
            foreach (EquipmentAbilityTimingKind timing in spec.AllowedTimings)
                runtimePairs.Add((trigger, timing));
        }
        _test.True(
            contractPairs.SetEquals(runtimePairs),
            $"contract lanes cover exactly the registered trigger/timing pairs: contract={contractPairs.Count} runtime={runtimePairs.Count}"
        );

        var laneKinds = new HashSet<string>(
            EquipmentAbilitySupportContract.Lanes.SelectMany(lane => lane.ActionKinds),
            StringComparer.Ordinal
        );
        foreach (string kind in EquipmentAbilityPayloadKindCatalog.Actions.Keys)
            _test.True(laneKinds.Contains(kind), $"catalog action kind {kind} has at least one runtime lane");
        foreach (string kind in EquipmentAbilitySupportContract.FatalSuccessActionKinds)
            _test.True(EquipmentAbilityPayloadKindCatalog.Actions.ContainsKey(kind), $"fatal success kind {kind} is a catalog kind");

        _test.True(
            new HashSet<string>(EquipmentAbilitySupportContract.Facts.Keys, StringComparer.Ordinal)
                .SetEquals(EquipmentAbilityClosedVocabulary.FactIdValues),
            "contract fact table equals the closed wire fact vocabulary"
        );
        foreach (string fact in EquipmentAbilitySupportContract.RuntimeOnlyFacts)
        {
            _test.False(EquipmentAbilityClosedVocabulary.IsKnownFactId(fact), $"runtime-only fact {fact} stays out of the wire vocabulary");
            _test.False(EquipmentAbilitySupportContract.Facts.ContainsKey(fact), $"runtime-only fact {fact} stays out of the wire fact table");
        }
        foreach (EquipmentAbilityLaneContract lane in EquipmentAbilitySupportContract.Lanes)
        {
            foreach (string fact in lane.CapturedEventFacts)
            {
                bool wireEventFact = EquipmentAbilitySupportContract.TryGetFact(fact, out EquipmentAbilityFactContract contract)
                    && contract.IsEventFact;
                _test.True(
                    wireEventFact || EquipmentAbilitySupportContract.RuntimeOnlyFacts.Contains(fact),
                    $"lane {lane.LaneId} captures a declared event fact {fact}"
                );
            }
        }

        // The typed kinds and the content registrations name the same wire ids, and every
        // wire id round-trips through its kind.
        _test.True(
            new HashSet<string>(EquipmentAbilityKindWire.ActionWireIds, StringComparer.Ordinal)
                .SetEquals(EquipmentAbilityPayloadKindCatalog.Actions.Keys),
            "typed action kinds equal the payload catalog's action kinds"
        );
        _test.True(
            new HashSet<string>(EquipmentAbilityKindWire.ConditionWireIds, StringComparer.Ordinal)
                .SetEquals(EquipmentAbilityPayloadKindCatalog.Conditions.Keys),
            "typed condition kinds equal the payload catalog's condition kinds"
        );
        foreach (string wireId in EquipmentAbilityKindWire.ActionWireIds)
        {
            _test.True(
                EquipmentAbilityKindWire.TryParseAction(wireId, out EquipmentAbilityActionKind kind)
                    && EquipmentAbilityKindWire.ToWireId(kind) == wireId,
                $"action kind {wireId} round-trips"
            );
        }
        foreach (EquipmentAbilityFactKind kind in Enum.GetValues<EquipmentAbilityFactKind>())
        {
            if (kind == EquipmentAbilityFactKind.None)
                continue;
            string wireId = EquipmentAbilityKindWire.ToWireId(kind);
            _test.True(
                EquipmentAbilityKindWire.TryParseFact(wireId, out EquipmentAbilityFactKind parsed) && parsed == kind,
                $"fact kind {kind} round-trips through {wireId}"
            );
            _test.Eq(
                EquipmentAbilityKindWire.IsWireAuthorable(kind),
                !EquipmentAbilitySupportContract.RuntimeOnlyFacts.Contains(wireId),
                $"fact {wireId} is authorable exactly when it is not runtime-only"
            );
        }
        _test.False(EquipmentAbilityKindWire.TryParseAction("grant_skill", out _), "a retired kind does not parse");
    }

    // Tightening must not reject any shipped pack.
    private void TestProductionContentSatisfiesContract()
    {
        ContentImportBatch<EquipmentAbilityContentPackImportModel> production =
            EquipmentAbilityContentJsonAuthoringDomain.CreateImportDescriptor(
                EquipmentAbilityContentJsonAuthoringDomain.ProductionDirectory,
                new GodotContentJsonSourceReader()
            ).Import();
        _test.False(production.HasErrors, $"production equipment ability JSON passes the publish contract: {Format(production.Diagnostics)}");
        _test.True(production.Entries.Count > 0, "production equipment ability JSON is present");
        var direct = new List<ContentJsonDiagnostic>();
        for (int index = 0; index < production.Entries.Count; index++)
            EquipmentAbilityPureContractValidator.Validate(production.Entries[index].Import, "", $"/packs/{index}", direct);
        _test.Eq(direct.Count, 0, $"production packs pass the direct-rebuild contract entry: {Format(direct)}");
    }

    // EA-C01.
    private void TestOverlayConditionDomainMatrix()
    {
        AssertValid("overlay has_equipment_tag", Pack(overlays: new[] { Overlay(Group(HasEquipmentTag("source", "main_hand"))) }));
        string kindPointer = $"{BindingPointer}/weapon_profile_overlays/0/condition_group/conditions/0/kind";
        AssertSingleViolation("overlay has_status",
            Pack(overlays: new[] { Overlay(Group(HasStatus("source", StatusId))) }),
            EquipmentAbilityPureContractValidator.OverlayConditionLeafUnsupported, kindPointer);
        AssertSingleViolation("overlay compare_fact",
            Pack(overlays: new[] { Overlay(Group(Compare(Fact("current_tu", "", "int"), "gte", IntLiteral(0)))) }),
            EquipmentAbilityPureContractValidator.OverlayConditionLeafUnsupported, kindPointer);
        AssertSingleViolation("overlay target subject",
            Pack(overlays: new[] { Overlay(Group(HasEquipmentTag("target", "main_hand"))) }),
            EquipmentAbilityPureContractValidator.ConditionSubjectUnsupported,
            $"{BindingPointer}/weapon_profile_overlays/0/condition_group/conditions/0/payload/subject");
    }

    // EA-C02: an ordinary binding's world effects have no runtime owner.
    private void TestWorldEffectsHaveNoExecutableOwner()
    {
        AssertValid("empty world effects", Pack());
        // World-effect members admit no explicit null, so the action's dice carry no terms
        // (no count_bonus_fact slot) and every wrapper is a complete object.
        var worldEffect = new EquipmentWorldEffectImportModel
        {
            world_effect_id = "world.contract",
            trigger = "on_hit",
            timing = "after_hit",
            condition_group = Group(),
            actions = new[]
            {
                Action(
                    "action.world.heal",
                    "heal",
                    new HealActionPayloadImportModel { target_selector = "source", dice = FlatDice(2) },
                    Group(),
                    ValidGate(roll: FlatDice(10))
                ),
            },
        };
        AssertSingleViolation("non-empty world effects", Pack(worldEffects: new[] { worldEffect }),
            EquipmentAbilityPureContractValidator.WorldEffectUnsupported, $"{BindingPointer}/world_effects");
    }

    // EA-C03.
    private void TestFatalSuccessRejectsAnyConditionObject()
    {
        AssertValid("fatal success without condition", FatalPack(TriggerSkill("action.fatal.skill")));
        string pointer = $"{BindingPointer}/fatal_intercepts/0/success_actions/0/condition_group";
        AssertSingleViolation("fatal success empty condition group",
            FatalPack(TriggerSkill("action.fatal.skill", condition: Group())),
            EquipmentAbilityPureContractValidator.FatalSuccessConditionGroupUnsupported, pointer);
        AssertSingleViolation("fatal success never-true condition group",
            FatalPack(TriggerSkill("action.fatal.skill", condition: Group(Compare(IntLiteral(1), "eq", IntLiteral(0))))),
            EquipmentAbilityPureContractValidator.FatalSuccessConditionGroupUnsupported, pointer);
    }

    // EA-C04.
    private void TestFatalSuccessRejectsRollGate()
    {
        // Success-action gates admit no explicit null inside, so the gate roll has no terms.
        AssertSingleViolation("fatal success roll gate",
            FatalPack(TriggerSkill("action.fatal.skill", gate: ValidGate(roll: FlatDice(10)))),
            EquipmentAbilityPureContractValidator.FatalSuccessRollGateUnsupported,
            $"{BindingPointer}/fatal_intercepts/0/success_actions/0/roll_gate");
    }

    // EA-C05.
    private void TestFactUseSiteTypesAndNestedCarriers()
    {
        string dicePointer = $"{ReactionPointer}/actions/0/payload/dice/terms/0/count_bonus_fact";
        AssertValid("integer dice count bonus", ReactionPack(Reaction("on_damage_roll", "before_damage",
            AddDamageDice("action.dice", Fact("hp_percent_bp", "source", "int")))));
        AssertSingleViolation("string dice count bonus", ReactionPack(Reaction("on_damage_roll", "before_damage",
            AddDamageDice("action.dice", Fact("weapon_range_type", "source", "string_name")))),
            EquipmentAbilityPureContractValidator.FactValueTypeMismatch, $"{dicePointer}/value_kind");
        AssertSingleViolation("set dice count bonus", ReactionPack(Reaction("on_damage_roll", "before_damage",
            AddDamageDice("action.dice", Fact("weapon_item_tags", "source", "string_name_set")))),
            EquipmentAbilityPureContractValidator.FactValueTypeMismatch, $"{dicePointer}/value_kind");

        AssertValid("integer heal amount", ReactionPack(Reaction("on_hit", "after_hit",
            HealFromFact("action.heal", Fact("hp_damage", "", "int")))));
        AssertSingleViolation("string heal amount", ReactionPack(Reaction("on_hit", "after_hit",
            HealFromFact("action.heal", Fact("weapon_range_type", "source", "string_name")))),
            EquipmentAbilityPureContractValidator.FactValueTypeMismatch,
            $"{ReactionPointer}/actions/0/payload/amount_fact/value_kind");

        AssertSingleViolation("integer fact compared with string literal", ReactionPack(Reaction("on_hit", "after_hit",
            Heal("action.heal", condition: Group(Compare(Fact("hp_percent_bp", "source", "int"), "gt", StringLiteral("melee")))))),
            EquipmentAbilityPureContractValidator.FactValueTypeMismatch,
            $"{ReactionPointer}/actions/0/condition_group/conditions/0/payload/right/value_kind");

        // Only add_damage_dice reads count_bonus_fact; other carriers would ignore it.
        AssertSingleViolation("deal_damage dice count bonus", ReactionPack(Reaction("on_hit", "after_hit",
            DealDamage("action.damage", Dice(1, 4, Fact("hp_percent_bp", "source", "int"))))),
            EquipmentAbilityPureContractValidator.FactUseSiteUnsupported,
            $"{ReactionPointer}/actions/0/payload/dice/terms/0/count_bonus_fact");
        AssertSingleViolation("roll gate dice count bonus", ReactionPack(Reaction("on_hit", "after_hit",
            new[] { Heal("action.heal") },
            gate: ValidGate(roll: Dice(1, 20, Fact("hp_percent_bp", "source", "int"), multiplier: 0.0f)))),
            EquipmentAbilityPureContractValidator.FactUseSiteUnsupported,
            $"{ReactionPointer}/roll_gate/roll/terms/0/count_bonus_fact");
    }

    // EA-C06.
    private void TestContainerLaneAndQueryDomainSupport()
    {
        foreach ((string trigger, string timing) in new[] { ("on_attack_check", "after_attack_check"), ("on_turn_end", "after_turn") })
        {
            AssertValid($"{trigger} reaction and action gates", ReactionPack(Reaction(trigger, timing,
                new[] { ConsumeStacks("action.consume", gate: ValidGate()) }, gate: ValidGate())));
            AssertSingleViolation($"{trigger} outcome table", ReactionPack(Reaction(trigger, timing,
                new[] { ConsumeStacks("action.consume") }, outcome: OutcomeTable(ConsumeStacks("action.outcome")))),
                EquipmentAbilityPureContractValidator.ActionOutcomeUnsupported, $"{ReactionPointer}/outcome_table");
        }

        AssertSingleViolation("granted skill reaction roll gate", ReactionPack(Reaction("on_granted_skill_used", "after_skill",
            new[] { Heal("action.heal") }, gate: ValidGate())),
            EquipmentAbilityPureContractValidator.ActionGateUnsupported, $"{ReactionPointer}/roll_gate");
        AssertSingleViolation("granted skill action roll gate", ReactionPack(Reaction("on_granted_skill_used", "after_skill",
            Heal("action.heal", gate: ValidGate()))),
            EquipmentAbilityPureContractValidator.ActionGateUnsupported, $"{ReactionPointer}/actions/0/roll_gate");
        AssertSingleViolation("granted skill outcome table", ReactionPack(Reaction("on_granted_skill_used", "after_skill",
            new[] { Heal("action.heal") }, outcome: OutcomeTable(Heal("action.outcome")))),
            EquipmentAbilityPureContractValidator.ActionOutcomeUnsupported, $"{ReactionPointer}/outcome_table");

        AssertValid("availability holder hp", GrantPack(Group(Compare(Fact("hp_percent_bp", "source", "int"), "lte", IntLiteral(5000)))));
        AssertSingleViolation("availability event fact", GrantPack(Group(Compare(Fact("hp_damage", "source", "int"), "eq", IntLiteral(0)))),
            EquipmentAbilityPureContractValidator.FactDomainUnsupported, $"{GrantConditionPointer}/left/fact_id");
        AssertSingleViolation("availability target subject", GrantPack(Group(Compare(Fact("hp_percent_bp", "target", "int"), "eq", IntLiteral(0)))),
            EquipmentAbilityPureContractValidator.FactSubjectUnsupported, $"{GrantConditionPointer}/left/subject");
        // Stage 3b: granted availability counts within a radius of the holder; it cannot
        // resolve any other anchor.
        AssertValid("availability summon radius around the holder", GrantPack(Group(Compare(
            Fact("summoned_unit_count", "source", "source", intLiteral: 2), "gte", IntLiteral(1)))));
        AssertSingleViolation("availability summon radius around a target", GrantPack(Group(Compare(
            Fact("summoned_unit_count", "source", "target", intLiteral: 2), "gte", IntLiteral(1)))),
            EquipmentAbilityPureContractValidator.FactParameterInvalid, $"{GrantConditionPointer}/left/value_kind");
        AssertSingleViolation("availability string equality", GrantPack(Group(Compare(StringLiteral("a"), "eq", StringLiteral("a")))),
            EquipmentAbilityPureContractValidator.FactValueTypeMismatch, $"{GrantConditionPointer}/left/value_kind");
        // Only the reaction leaf matches a status against the binding that applied it;
        // granted availability tests presence on the holder and would ignore the flag.
        AssertValid("availability holder status", GrantPack(Group(HasStatus("source", StatusId))));
        AssertSingleViolation("availability source-bound status", GrantPack(Group(HasStatus("source", StatusId, requireSourceBindingMatch: true))),
            EquipmentAbilityPureContractValidator.ConditionParameterUnsupported, $"{GrantConditionPointer}/require_source_binding_match");
        AssertValid("reaction source-bound status", ReactionPack(Reaction("on_hit", "after_hit",
            Heal("action.heal", condition: Group(HasStatus("source", StatusId, requireSourceBindingMatch: true))))));

        string summonPointer = $"{ReactionPointer}/actions/0/condition_group/conditions/0/payload/left";
        AssertValid("summon radius with anchor", ReactionPack(Reaction("on_hit", "after_hit",
            Heal("action.heal", condition: Group(Compare(Fact("summoned_unit_count", "source", "source", intLiteral: 2), "gte", IntLiteral(1)))))));
        AssertSingleViolation("summon radius without anchor", ReactionPack(Reaction("on_hit", "after_hit",
            Heal("action.heal", condition: Group(Compare(Fact("summoned_unit_count", "source", "", intLiteral: 2), "gte", IntLiteral(1)))))),
            EquipmentAbilityPureContractValidator.FactParameterInvalid, $"{summonPointer}/value_kind");

        AssertSingleViolation("unknown group mode", ReactionPack(Reaction("on_hit", "after_hit",
            new[] { Heal("action.heal") }, condition: Group("xor", Compare(IntLiteral(1), "eq", IntLiteral(1))))),
            EquipmentAbilityImportVocabularyValidator.UnknownGroupMode, $"{ReactionPointer}/condition_group/mode");
        foreach (string runtimeOnlyFact in EquipmentAbilitySupportContract.RuntimeOnlyFacts)
        {
            AssertSingleViolation($"runtime-only fact {runtimeOnlyFact}", ReactionPack(Reaction("on_damage_roll", "before_damage",
                new[] { AddDamageDice("action.dice") },
                condition: Group(Compare(Fact(runtimeOnlyFact, "", "string_name"), "eq", StringLiteral("x"))))),
                EquipmentAbilityImportVocabularyValidator.UnknownFactId,
                $"{ReactionPointer}/condition_group/conditions/0/payload/left/fact_id");
        }

        AssertValid("unit entry reads the entered unit", ReactionPack(Reaction("on_unit_enter_radius", "after_unit_enter",
            new[] { DealDamage("action.damage") },
            condition: Group(Compare(Fact("entered_unit_id", "", "string_name"), "eq", StringLiteral("unit.entered"))),
            radius: 2, teamFilter: "enemy")));
        AssertValid("weapon profile kind compares as string", ReactionPack(Reaction("on_hit", "after_hit",
            new[] { Heal("action.heal") },
            condition: Group(Compare(Fact("weapon_profile_kind", "source", "string_name"), "eq", StringLiteral("equipped"))))));
        AssertValid("bool literal compares with flag fact", ReactionPack(Reaction("on_damage_roll", "before_damage",
            new[] { AddDamageDice("action.dice") },
            condition: Group(Compare(Fact("is_opposing_faction", "target", "bool"), "eq", BoolLiteral(true))))));
    }

    // Lane-scoped reaction fields and kinds; production never sets these on other lanes.
    private void TestReactionFieldsFollowTheirLanes()
    {
        AssertSingleViolation("heal has no turn-end lane", ReactionPack(Reaction("on_turn_end", "after_turn",
            Heal("action.heal"))),
            EquipmentAbilityPureContractValidator.ActionLaneUnsupported, $"{ReactionPointer}/actions/0/kind");
        AssertSingleViolation("outcome add_damage_dice on hit", ReactionPack(Reaction("on_hit", "after_hit",
            new[] { Heal("action.heal") }, outcome: OutcomeTable(AddDamageDice("action.outcome.dice")))),
            EquipmentAbilityPureContractValidator.ActionLaneUnsupported, $"{ReactionPointer}/outcome_table/entries/0/actions/0/kind");
        // Unit entry has no damage roll; its after-hit result dice would never become damage.
        AssertSingleViolation("add_damage_dice on unit entry", ReactionPack(Reaction("on_unit_enter_radius", "after_unit_enter",
            new[] { AddDamageDice("action.dice") }, radius: 2, teamFilter: "enemy")),
            EquipmentAbilityPureContractValidator.ActionLaneUnsupported, $"{ReactionPointer}/actions/0/kind");
        AssertSingleViolation("outcome add_damage_dice on unit entry", ReactionPack(Reaction("on_unit_enter_radius", "after_unit_enter",
            new[] { Heal("action.heal") }, outcome: OutcomeTable(AddDamageDice("action.outcome.dice")),
            radius: 2, teamFilter: "enemy")),
            EquipmentAbilityPureContractValidator.ActionLaneUnsupported, $"{ReactionPointer}/outcome_table/entries/0/actions/0/kind");
        AssertValid("outcome heal on unit entry", ReactionPack(Reaction("on_unit_enter_radius", "after_unit_enter",
            new[] { Heal("action.heal") }, outcome: OutcomeTable(Heal("action.outcome.heal")),
            radius: 2, teamFilter: "enemy")));
        AssertSingleViolation("before-hit reaction roll gate", ReactionPack(Reaction("on_hit", "before_hit",
            new[] { CriticalOverride("action.critical") }, gate: ValidGate())),
            EquipmentAbilityPureContractValidator.ActionGateUnsupported, $"{ReactionPointer}/roll_gate");
        AssertValid("before-hit action roll gate", ReactionPack(Reaction("on_hit", "before_hit",
            CriticalOverride("action.critical", gate: ValidGate()))));
        AssertSingleViolation("once_scope on finalized damage", ReactionPack(Reaction("on_damage_applied", "after_damage",
            new[] { Heal("action.heal") }, onceScope: "turn")),
            EquipmentAbilityPureContractValidator.ReactionOnceScopeUnsupported, $"{ReactionPointer}/once_scope");
        AssertValid("once_scope on hit", ReactionPack(Reaction("on_hit", "after_hit",
            new[] { AddDamageDice("action.dice"), Heal("action.heal") }, onceScope: "turn")));
        AssertSingleViolation("cooldown on damage-roll query", ReactionPack(Reaction("on_damage_roll", "before_damage",
            new[] { AddDamageDice("action.dice") }, cooldownTu: 50)),
            EquipmentAbilityPureContractValidator.ReactionCooldownUnsupported, $"{ReactionPointer}/cooldown_tu");
        AssertValid("cooldown on finalized damage", ReactionPack(Reaction("on_damage_applied", "after_damage",
            new[] { Heal("action.heal") }, cooldownTu: 50)));
    }

    private void TestEventFactsMustBeCapturedByEveryLane()
    {
        string leftFact = $"{ReactionPointer}/condition_group/conditions/0/payload/left/fact_id";
        AssertSingleViolation("finalized damage fact on kill", ReactionPack(Reaction("on_kill", "after_kill",
            new[] { ConsumeStacks("action.consume") },
            condition: Group(Compare(Fact("hp_damage", "", "int"), "gt", IntLiteral(0))))),
            EquipmentAbilityPureContractValidator.FactEventUnavailable, leftFact);
        AssertSingleViolation("critical hit before the hit", ReactionPack(Reaction("on_hit", "before_hit",
            new[] { CriticalOverride("action.critical") },
            condition: Group(Compare(Fact("critical_hit", "", "int"), "eq", IntLiteral(1))))),
            EquipmentAbilityPureContractValidator.FactEventUnavailable, leftFact);
        // The bonus-dice query lane captures only critical_hit, even when the after-hit lane has hp_damage.
        AssertSingleViolation("hp_damage on a bonus-dice reaction", ReactionPack(Reaction("on_hit", "after_hit",
            new[] { AddDamageDice("action.dice"), Heal("action.heal") },
            condition: Group(Compare(Fact("hp_damage", "", "int"), "gt", IntLiteral(0))))),
            EquipmentAbilityPureContractValidator.FactEventUnavailable, leftFact);
        AssertValid("hp_damage on an after-hit-only reaction", ReactionPack(Reaction("on_hit", "after_hit",
            new[] { Heal("action.heal") },
            condition: Group(Compare(Fact("hp_damage", "", "int"), "gt", IntLiteral(0))))));
        AssertValid("skill outcome facts after a granted skill", ReactionPack(Reaction("on_granted_skill_used", "after_skill",
            HealFromFact("action.heal", Fact("skill_hp_damage_dealt", "", "int")))));
        AssertSingleViolation("granted-skill fact in a heal amount after the hit", ReactionPack(Reaction("on_hit", "after_hit",
            HealFromFact("action.heal", Fact("skill_hp_damage_dealt", "", "int")))),
            EquipmentAbilityPureContractValidator.FactEventUnavailable, $"{ReactionPointer}/actions/0/payload/amount_fact/fact_id");
    }

    private void TestRollGateAndCompareStructure()
    {
        AssertSingleViolation("roll gate compare", ReactionPack(Reaction("on_hit", "after_hit",
            new[] { Heal("action.heal") }, gate: ValidGate(compare: "le"))),
            EquipmentAbilityPureContractValidator.RollGateInvalid, $"{ReactionPointer}/roll_gate/compare");
        AssertSingleViolation("roll gate stream", ReactionPack(Reaction("on_hit", "after_hit",
            new[] { Heal("action.heal") }, gate: ValidGate(stream: ""))),
            EquipmentAbilityPureContractValidator.RollGateInvalid, $"{ReactionPointer}/roll_gate/rng_stream");
        AssertSingleViolation("roll gate without dice", ReactionPack(Reaction("on_hit", "after_hit",
            new[] { Heal("action.heal") }, gate: ValidGate(roll: new DiceExpressionImportModel()))),
            EquipmentAbilityPureContractValidator.RollGateInvalid, $"{ReactionPointer}/roll_gate/roll/terms");
        AssertSingleViolation("unknown compare operator", ReactionPack(Reaction("on_hit", "after_hit",
            new[] { Heal("action.heal") },
            condition: Group(Compare(Fact("hp_percent_bp", "source", "int"), "greater_than", IntLiteral(0))))),
            EquipmentAbilityPureContractValidator.ConditionCompareUnsupported,
            $"{ReactionPointer}/condition_group/conditions/0/payload/compare");
        AssertSingleViolation("unit fact without subject", ReactionPack(Reaction("on_hit", "after_hit",
            new[] { Heal("action.heal") },
            condition: Group(Compare(Fact("hp_percent_bp", "", "int"), "lt", IntLiteral(5000))))),
            EquipmentAbilityPureContractValidator.FactSubjectUnsupported,
            $"{ReactionPointer}/condition_group/conditions/0/payload/left/subject");
        AssertSingleViolation("fact value_kind disagrees with its type", ReactionPack(Reaction("on_hit", "after_hit",
            new[] { Heal("action.heal") },
            condition: Group(Compare(Fact("hp_percent_bp", "source", "string_name"), "lt", IntLiteral(5000))))),
            EquipmentAbilityPureContractValidator.FactValueTypeMismatch,
            $"{ReactionPointer}/condition_group/conditions/0/payload/left/value_kind");
    }

    // ---- assertions ----

    private void AssertValid(string label, EquipmentAbilityContentPackImportModel pack)
    {
        var pure = new List<ContentJsonDiagnostic>();
        EquipmentAbilityPureContractValidator.Validate(pack, "", "/packs/0", pure);
        _test.Eq(pure.Count, 0, $"{label}: pure contract accepts the pack: {Format(pure)}");

        ContentImportBatch<EquipmentAbilityContentPackImportModel> json = ImportJson(pack);
        _test.False(json.HasErrors, $"{label}: JSON import accepts the pack: {Format(json.Diagnostics)}");

        using var registry = new EquipmentAbilityContentRegistry();
        EquipmentAbilityRegistryBuildResult result = registry.Rebuild(new[] { pack }, ValidationContext());
        _test.True(result.Success, $"{label}: direct rebuild publishes the pack: {Format(result.Errors)}");
    }

    private void AssertSingleViolation(
        string label,
        EquipmentAbilityContentPackImportModel pack,
        string ruleId,
        string relativePointer
    )
    {
        var pure = new List<ContentJsonDiagnostic>();
        EquipmentAbilityPureContractValidator.Validate(pack, "", "/packs/0", pure);
        _test.Eq(pure.Count, 1, $"{label}: pure contract reports exactly one violation: {Format(pure)}");
        _test.True(
            pure.Any(diagnostic => diagnostic.RuleId == ruleId && diagnostic.JsonPointer == $"/packs/0{relativePointer}"),
            $"{label}: pure contract reports {ruleId} at /packs/0{relativePointer}: {Format(pure)}"
        );

        ContentImportBatch<EquipmentAbilityContentPackImportModel> json = ImportJson(pack);
        _test.True(json.HasErrors, $"{label}: JSON import rejects the pack");
        _test.True(
            json.Diagnostics.Any(diagnostic => diagnostic.RuleId == ruleId && diagnostic.JsonPointer == $"/entries/0{relativePointer}"),
            $"{label}: JSON import reports {ruleId} at /entries/0{relativePointer}: {Format(json.Diagnostics)}"
        );

        using var registry = new EquipmentAbilityContentRegistry();
        EquipmentAbilityRegistryBuildResult baseline = registry.Rebuild(new[] { Pack() }, ValidationContext());
        _test.True(baseline.Success, $"{label}: baseline rebuild succeeds: {Format(baseline.Errors)}");
        EquipmentAbilityBindingDefinition snapshot = registry.GetBindingDefinitionsTyped()[BindingId];
        EquipmentAbilityRegistryBuildResult invalid = registry.Rebuild(new[] { pack }, ValidationContext());
        _test.False(invalid.Success, $"{label}: direct rebuild rejects the pack");
        _test.True(
            invalid.Errors.Any(error => error.StartsWith($"{ruleId} /packs/0{relativePointer}:", StringComparison.Ordinal)),
            $"{label}: direct rebuild reports {ruleId} at /packs/0{relativePointer}: {Format(invalid.Errors)}"
        );
        _test.True(
            ReferenceEquals(registry.GetBindingDefinitionsTyped()[BindingId], snapshot),
            $"{label}: failed rebuild keeps the last published binding"
        );
    }

    private static ContentImportBatch<EquipmentAbilityContentPackImportModel> ImportJson(
        EquipmentAbilityContentPackImportModel pack
    ) =>
        EquipmentAbilityContentJsonAuthoringDomain.CreateImportDescriptor(
            "memory://equipment-contract",
            new FakeSourceReader(new ContentJsonSourceText("contract.json", EquipmentAbilityImportCanonicalJson.WriteSingleEntry(pack)))
        ).Import();

    // ---- fixtures ----

    private static EquipmentAbilityContentPackImportModel Pack(
        EquipmentAbilityReactionImportModel[]? reactions = null,
        EquipmentWeaponProfileOverlayImportModel[]? overlays = null,
        EquipmentWorldEffectImportModel[]? worldEffects = null,
        EquipmentGrantedActionImportModel[]? grants = null,
        EquipmentFatalInterceptImportModel[]? fatalIntercepts = null
    ) => new()
    {
        pack_id = "pack.contract",
        schema_version = 1,
        load_order = 10,
        bindings = new[]
        {
            new EquipmentAbilityBindingImportModel
            {
                binding_id = BindingId,
                trait_id = TraitId,
                override_mode = "add",
                allowed_source_kinds = new[] { "equipment_fixed" },
                required_trait_categories = new[] { "weapon_feat" },
                required_item_tags = new[] { "blade" },
                supported_equipment_type_ids = new[] { "weapon" },
                reactions = reactions ?? Array.Empty<EquipmentAbilityReactionImportModel>(),
                weapon_profile_overlays = overlays ?? Array.Empty<EquipmentWeaponProfileOverlayImportModel>(),
                world_effects = worldEffects ?? Array.Empty<EquipmentWorldEffectImportModel>(),
                granted_actions = grants ?? Array.Empty<EquipmentGrantedActionImportModel>(),
                fatal_intercepts = fatalIntercepts ?? Array.Empty<EquipmentFatalInterceptImportModel>(),
            },
        },
    };

    private static EquipmentAbilityContentPackImportModel ReactionPack(EquipmentAbilityReactionImportModel reaction) =>
        Pack(reactions: new[] { reaction });

    private static EquipmentAbilityContentPackImportModel GrantPack(EquipmentAbilityConditionGroupImportModel availability) =>
        Pack(grants: new[]
        {
            new EquipmentGrantedActionImportModel
            {
                granted_action_id = "grant.contract",
                granted_kind = "skill",
                skill_id = SkillId,
                skill_level = 1,
                availability_conditions = availability,
            },
        });

    private static EquipmentAbilityContentPackImportModel FatalPack(EquipmentAbilityActionImportModel successAction) =>
        Pack(fatalIntercepts: new[]
        {
            new EquipmentFatalInterceptImportModel
            {
                intercept_id = "fatal.contract",
                resolution_order = 0,
                protection_priority = 1,
                usage_period_kind = "per_battle",
                max_attempts_per_period = 1,
                recovery_kind = "max_hp_percent",
                recovery_percent_basis_points = 2500,
                success_actions = new[] { successAction },
            },
        });

    private static EquipmentAbilityReactionImportModel Reaction(
        string trigger,
        string timing,
        params EquipmentAbilityActionImportModel[] actions
    ) => Reaction(trigger, timing, actions, condition: null);

    private static EquipmentAbilityReactionImportModel Reaction(
        string trigger,
        string timing,
        EquipmentAbilityActionImportModel[] actions,
        EquipmentAbilityConditionGroupImportModel? condition = null,
        EquipmentRollGateImportModel? gate = null,
        EquipmentOutcomeTableImportModel? outcome = null,
        string onceScope = "",
        int cooldownTu = 0,
        int radius = 0,
        string teamFilter = ""
    ) => new()
    {
        reaction_id = "reaction.contract",
        trigger = trigger,
        timing = timing,
        once_scope = onceScope,
        cooldown_tu = cooldownTu,
        radius = radius,
        target_team_filter = teamFilter,
        condition_group = condition!,
        roll_gate = gate!,
        outcome_table = outcome!,
        actions = actions,
    };

    private static EquipmentWeaponProfileOverlayImportModel Overlay(EquipmentAbilityConditionGroupImportModel condition) => new()
    {
        overlay_id = "overlay.contract",
        condition_group = condition,
        one_handed_dice_overlay = DiceOverlay(),
        two_handed_dice_overlay = DiceOverlay(),
    };

    private static EquipmentWeaponDiceOverlayImportModel DiceOverlay() => new()
    {
        dice_override = new DiceExpressionImportModel(),
    };

    private static EquipmentOutcomeTableImportModel OutcomeTable(EquipmentAbilityActionImportModel action) => new()
    {
        table_id = "table.contract",
        roll = Dice(1, 4),
        entries = new[] { new EquipmentOutcomeEntryImportModel { min_roll = 1, max_roll = 4, actions = new[] { action } } },
    };

    private static EquipmentRollGateImportModel ValidGate(
        string compare = "lte",
        string stream = "equipment_ability.guard_breaker",
        DiceExpressionImportModel? roll = null
    ) => new()
    {
        rng_stream = stream,
        roll = roll ?? Dice(1, 20),
        compare = compare,
        threshold = 6,
    };

    private static DiceExpressionImportModel Dice(
        int count,
        int sides,
        EquipmentAbilityFactQueryImportModel? countBonus = null,
        float? multiplier = null
    ) => new()
    {
        terms = new[]
        {
            new DiceExpressionTermImportModel
            {
                dice_count = count,
                dice_sides = sides,
                count_bonus_fact = countBonus!,
                count_bonus_multiplier = multiplier ?? (countBonus == null ? 0.0f : 1.0f),
            },
        },
    };

    private static DiceExpressionImportModel FlatDice(int flatBonus) => new()
    {
        flat_bonus = flatBonus,
    };

    private static EquipmentAbilityActionImportModel Action(
        string actionId,
        string kind,
        IEquipmentAbilityActionPayloadImportModel payload,
        EquipmentAbilityConditionGroupImportModel? condition,
        EquipmentRollGateImportModel? gate
    ) => new()
    {
        action_id = actionId,
        kind = kind,
        payload = payload,
        condition_group = condition!,
        roll_gate = gate!,
    };

    private static EquipmentAbilityActionImportModel Heal(
        string actionId,
        EquipmentAbilityConditionGroupImportModel? condition = null,
        EquipmentRollGateImportModel? gate = null
    ) => Action(actionId, "heal", new HealActionPayloadImportModel { target_selector = "source", dice = Dice(1, 4) }, condition, gate);

    private static EquipmentAbilityActionImportModel HealFromFact(string actionId, EquipmentAbilityFactQueryImportModel amount) =>
        Action(actionId, "heal_from_fact", new HealFromFactActionPayloadImportModel
        {
            target_selector = "source",
            amount_fact = amount,
            multiplier_percent = 100,
        }, null, null);

    private static EquipmentAbilityActionImportModel AddDamageDice(
        string actionId,
        EquipmentAbilityFactQueryImportModel? countBonus = null
    ) => Action(actionId, "add_damage_dice", new AddDamageDiceActionPayloadImportModel
    {
        target_selector = "attack_target",
        damage_type = "physical_slash",
        dice = Dice(1, 6, countBonus),
    }, null, null);

    private static EquipmentAbilityActionImportModel DealDamage(string actionId, DiceExpressionImportModel? dice = null) =>
        Action(actionId, "deal_damage", new DealDamageActionPayloadImportModel
        {
            target_selector = "target",
            damage_type = "physical_slash",
            dice = dice ?? Dice(1, 4),
        }, null, null);

    private static EquipmentAbilityActionImportModel ConsumeStacks(
        string actionId,
        EquipmentRollGateImportModel? gate = null
    ) => Action(actionId, "consume_status_stacks", new ConsumeStatusStacksActionPayloadImportModel
    {
        target_selector = "source",
        status_id = StatusId,
        count = 1,
    }, null, gate);

    private static EquipmentAbilityActionImportModel TriggerSkill(
        string actionId,
        EquipmentAbilityConditionGroupImportModel? condition = null,
        EquipmentRollGateImportModel? gate = null
    ) => Action(actionId, "trigger_skill", new TriggerSkillActionPayloadImportModel
    {
        skill_id = SkillId,
        skill_level = 1,
        target_selector = "target",
    }, condition, gate);

    private static EquipmentAbilityActionImportModel CriticalOverride(
        string actionId,
        EquipmentRollGateImportModel? gate = null
    ) => Action(actionId, "critical_hit_override", new CriticalHitOverrideActionPayloadImportModel
    {
        target_selector = "attack_target",
    }, null, gate);

    private static EquipmentAbilityConditionGroupImportModel Group(params EquipmentAbilityConditionImportModel[] conditions) =>
        Group("all", conditions);

    private static EquipmentAbilityConditionGroupImportModel Group(
        string mode,
        params EquipmentAbilityConditionImportModel[] conditions
    ) => new()
    {
        mode = mode,
        conditions = conditions,
    };

    private EquipmentAbilityConditionImportModel Compare(
        EquipmentAbilityFactQueryImportModel left,
        string compare,
        EquipmentAbilityFactQueryImportModel right
    ) => new()
    {
        condition_id = $"condition.contract.{++_conditionSequence}",
        kind = "compare_fact",
        payload = new CompareFactConditionPayloadImportModel { left = left, compare = compare, right = right },
    };

    private EquipmentAbilityConditionImportModel HasEquipmentTag(string subject, string selector) => new()
    {
        condition_id = $"condition.contract.{++_conditionSequence}",
        kind = "has_equipment_tag",
        payload = new HasEquipmentTagConditionPayloadImportModel
        {
            subject = subject,
            equipment_selector = selector,
            all_tags = new[] { "blade" },
        },
    };

    private EquipmentAbilityConditionImportModel HasStatus(
        string subject,
        string statusId,
        bool requireSourceBindingMatch = false
    ) => new()
    {
        condition_id = $"condition.contract.{++_conditionSequence}",
        kind = "has_status",
        payload = new HasStatusConditionPayloadImportModel
        {
            subject = subject,
            status_id = statusId,
            require_source_binding_match = requireSourceBindingMatch,
        },
    };

    private static EquipmentAbilityFactQueryImportModel Fact(
        string factId,
        string subject,
        string valueKind,
        int intLiteral = 0
    ) => new()
    {
        query_kind = "fact",
        fact_id = factId,
        subject = subject,
        value_kind = valueKind,
        int_literal = intLiteral,
        state_key = factId == "equipment_ability_state" ? "state.contract" : "",
        status_id = factId is "status_stacks" or "source_status_total_stacks" ? StatusId : "",
    };

    private static EquipmentAbilityFactQueryImportModel IntLiteral(int value) => new()
    {
        query_kind = "literal",
        value_kind = "int",
        int_literal = value,
    };

    private static EquipmentAbilityFactQueryImportModel BoolLiteral(bool value) => new()
    {
        query_kind = "literal",
        value_kind = "bool",
        bool_literal = value,
    };

    private static EquipmentAbilityFactQueryImportModel StringLiteral(string value) => new()
    {
        query_kind = "literal",
        value_kind = "string_name",
        string_name_literal = value,
    };

    private static EquipmentAbilityContentValidationContext ValidationContext() => new()
    {
        KnownTraitIds = new HashSet<StringName> { TraitId },
        KnownSkillDefinitions = new Dictionary<StringName, SkillDefinition>
        {
            [SkillId] = TestSkillDefinitionProjection.BuildSkill(SkillId),
        },
        WindupSkillIds = new HashSet<StringName>(),
        KnownStatusIds = new HashSet<StringName> { StatusId },
    };

    private static string Format(IEnumerable<ContentJsonDiagnostic> diagnostics) =>
        string.Join(" | ", diagnostics.Select(diagnostic => $"{diagnostic.RuleId} {diagnostic.JsonPointer}"));

    private static string Format(IReadOnlyList<string> errors) => string.Join(" | ", errors);

    private sealed class FakeSourceReader : IContentJsonSourceReader
    {
        private readonly IReadOnlyList<ContentJsonSourceText> _sources;
        internal FakeSourceReader(params ContentJsonSourceText[] sources) => _sources = sources;
        public IReadOnlyList<ContentJsonSourceText> ReadUtf8Documents(string directoryPath) => _sources;
    }
}
