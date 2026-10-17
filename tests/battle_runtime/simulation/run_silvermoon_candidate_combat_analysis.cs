using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;

// Opt-in controlled combat experiment. The candidate is a test-side prototype,
// not production equipment, a character-build comparison, or a UI acceptance run.
public partial class run_silvermoon_candidate_combat_analysis : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private IReadOnlyDictionary<StringName, SkillDefinition> _skills;
    private readonly List<RunRow> _rows = new();
    private const int MaxIterations = 12000;
    private const int MaxTu = 8000;

    private sealed record Scenario(string Id, string PreferredSkill, int EnemyCount,
        int EnemyHp, int EnemyAc, string RadiantResistance = "normal", int HeroHp = 180);

    private sealed record RunRow(string Scenario, string Mode, int Seed, string Termination,
        bool HeroWon, int Tu, int Iterations, int HeroHpRemaining, int EnemyHpRemaining,
        int HpDealt, int HpTaken, int Commands, int ApPaid, int StaminaPaid, int AuraPaid,
        int Waits, int PendingCasts, int InterruptedCasts, int VolleyUses,
        int MoonlightHpDamage, int VolleyHpDamage, int AttackAttempts, int AttackHits,
        int EchoTriggers, Dictionary<string, int> SkillUses, Dictionary<string, int> ResolvedSkillCalls, string[] Trace);

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            _skills = GameSessionTestFactory.GetProcessSnapshot().Skills;
            int count = ReadCount();
            var scenarios = new[]
            {
                new Scenario("single_aimed", "archer_aimed_shot", 1, 300, 18),
                new Scenario("single_double", "archer_double_nock", 1, 300, 18),
                new Scenario("single_charged", "archer_long_draw", 1, 300, 18),
                new Scenario("three_targets", "archer_multishot", 3, 100, 16),
                new Scenario("five_targets", "archer_multishot", 5, 60, 16),
                new Scenario("long_single", "archer_aimed_shot", 1, 900, 20, HeroHp: 500),
                new Scenario("radiant_half", "archer_aimed_shot", 1, 300, 18, "half"),
                new Scenario("radiant_immune", "archer_aimed_shot", 1, 300, 18, "immune"),
                new Scenario("fixed_arrow", "archer_far_horizon", 1, 300, 18),
            };
            var modes = new[] { SilvermoonCandidateMode.Baseline, SilvermoonCandidateMode.Persistent,
                SilvermoonCandidateMode.DayVolley, SilvermoonCandidateMode.MoonVolley };

            foreach (Scenario scenario in scenarios)
            foreach (SilvermoonCandidateMode mode in modes)
            {
                for (int sample = 0; sample < count; sample++)
                {
                    RunRow row = RunBattle(scenario, mode, 73001 + sample);
                    _rows.Add(row);
                    _test.Eq(row.Termination, "battle_ended", $"{scenario.Id}/{mode}/{row.Seed} must finish");
                    _test.True(row.VolleyUses <= 3, "candidate cannot exceed three volleys");
                    _test.True(row.SkillUses.GetValueOrDefault(scenario.PreferredSkill) > 0,
                        $"{scenario.Id}/{mode} must actually submit its designated production skill");
                    if (mode == SilvermoonCandidateMode.Baseline)
                        _test.Eq(row.MoonlightHpDamage + row.VolleyHpDamage, 0, "baseline has no candidate damage");
                    if (scenario.RadiantResistance == "immune")
                        _test.Eq(row.MoonlightHpDamage + row.VolleyHpDamage, 0, "radiant immunity applies in real resolver");
                }
                GD.Print($"SILVERMOON_PROGRESS scenario={scenario.Id} mode={mode} processed={_rows.Count}/{scenarios.Length * modes.Length * count} completed={_rows.Count(row => row.Termination == "battle_ended")}");
            }

            string path = OS.GetEnvironment("SILVERMOON_OUTPUT");
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
                throw new InvalidOperationException("SILVERMOON_OUTPUT must be an absolute external report path.");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var summary = _rows.GroupBy(row => (row.Scenario, row.Mode)).Select(group =>
            {
                RunRow[] finished = group.Where(row => row.Termination == "battle_ended").ToArray();
                return new
                {
                scenario = group.Key.Scenario, mode = group.Key.Mode, requested = count,
                completed = finished.Length,
                wins = finished.Count(row => row.HeroWon),
                win_rate = finished.Length > 0 ? (double?)finished.Average(row => row.HeroWon ? 1.0 : 0.0) : null,
                mean_tu = Mean(finished, row => row.Tu),
                mean_winning_tu = Mean(finished.Where(row => row.HeroWon).ToArray(), row => row.Tu),
                mean_hp_dealt = Mean(finished, row => row.HpDealt), mean_hp_taken = Mean(finished, row => row.HpTaken),
                mean_hero_hp_remaining = Mean(finished, row => row.HeroHpRemaining),
                mean_commands = Mean(finished, row => row.Commands), mean_ap_paid = Mean(finished, row => row.ApPaid),
                mean_stamina_paid = Mean(finished, row => row.StaminaPaid), mean_waits = Mean(finished, row => row.Waits),
                mean_volley_uses = Mean(finished, row => row.VolleyUses),
                mean_echo_hp = Mean(finished, row => row.MoonlightHpDamage),
                mean_volley_hp = Mean(finished, row => row.VolleyHpDamage),
                mean_pending_casts = Mean(finished, row => row.PendingCasts),
                mean_interrupted_casts = Mean(finished, row => row.InterruptedCasts),
                hit_rate = finished.Sum(row => row.AttackAttempts) > 0 ? (double)finished.Sum(row => row.AttackHits) / finished.Sum(row => row.AttackAttempts) : 0,
                resolved_skill_calls = finished.SelectMany(row => row.ResolvedSkillCalls).GroupBy(pair => pair.Key)
                    .ToDictionary(calls => calls.Key, calls => calls.Sum(pair => pair.Value)),
                };
            }).ToArray();
            File.WriteAllText(path, JsonSerializer.Serialize(new
            {
                evidence_kind = "controlled_native_engine_combat_with_test_side_candidate",
                requested = scenarios.Length * modes.Length * count, completed = _rows.Count(row => row.Termination == "battle_ended"),
                seed_start = 73001, samples_per_cell = count,
                assumptions = new[]
                {
                    "Real BattleRuntimeModule commands, production skill definitions, Fate hit/crit checks, damage/mitigation/HP commits, AP/stamina/aura payment, cooldowns and timeline/pending casts are used.",
                    "Historical candidate experiment: only the ten-piece damage/echo/volley layer is prototyped in this test resolver. This experiment does not exercise the subsequently landed production items, threshold projection, HUD, AI scoring, save or acquisition.",
                    "All modes share the same controlled synthetic archer and targets. This is not a nine-piece-plus-legendary comparison or a legally levelled profession-20 character.",
                    "Archer: HP180 (long scenario500), AC20, attack bonus8, 2AP, stamina120, aura20, CON22, 1D8+4 bow, range7; enemies: scenario HP/AC, attack bonus6, 2AP, 1D8+4 bows. Flat map; both sides face each other.",
                    "Identical scripted stationary policies: hero prefers the named production skill, then aimed shot, then basic attack when unavailable; enemies use basic attack. No AI tactical/preview validation or movement/cover inference.",
                    "Production skill maximum levels are used: these are skill levels, not profession levels. Lower silvermoon thresholds, mark, single-piece utility and competing item abilities are not independently modelled.",
                    "Hit RNG, native damage RNG and candidate bonus RNG are seeded separately. Outcomes may diverge after kills; this does not make the general production RNG deterministic.",
                    "Other random producers, including any casting-maintenance checks, are not replaced or claimed deterministic. ResolvedSkillCalls counts actual native resolver entries (including misses and repeated stages), not merely submitted commands or successful hits.",
                    "Day/Moon modes select 6D8/8D8 focus or 3D8/4D8 scatter explicitly. This does not validate the missing natural/artificial moonlight producer.",
                    "Only an open ranged hero command authorizes the candidate. Pending casts retain that test-side scope. No reactions, shields, damage-trigger traits, equip changes or hidden targets exist in this fixture; their exact integration/order remains unverified.",
                }, scenarios, summary, rows = _rows,
            }, new JsonSerializerOptions { WriteIndented = true }));
            GD.Print($"SILVERMOON_REPORT requested={_rows.Count} completed={_rows.Count(row => row.Termination == "battle_ended")} output={path}");
        }
        catch (Exception ex) { _test.Fail(ex.ToString()); }
        RequestTestExit(_test.Finish("Silvermoon candidate controlled combat analysis"));
    }

    private RunRow RunBattle(Scenario scenario, SilvermoonCandidateMode mode, int seed)
    {
        BattleUnitState hero = BuildUnit("silvermoon_probe", "player", new Vector2I(1, 2), scenario.HeroHp, 20, 8, true);
        var coords = new[] { new Vector2I(5, 2), new Vector2I(5, 1), new Vector2I(5, 3), new Vector2I(6, 2), new Vector2I(6, 3) };
        var enemies = Enumerable.Range(0, scenario.EnemyCount).Select(index =>
            BuildUnit($"target_{index}", "hostile", coords[index], scenario.EnemyHp, scenario.EnemyAc, 6, false)).ToArray();
        foreach (BattleUnitState enemy in enemies) enemy.SetDamageResistanceTyped("radiant", scenario.RadiantResistance);
        foreach (string id in new[] { "basic_attack", "archer_aimed_shot", scenario.PreferredSkill }.Distinct())
        {
            hero.AddKnownActiveSkill(id);
            hero.SetKnownSkillLevelTyped(id, _skills[id].MaxLevel);
        }
        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle($"silvermoon_{scenario.Id}_{mode}_{seed}",
            new Vector2I(10, 6), new[] { hero }, enemies);
        BattleRuntimeModule runtime = fixture.Runtime;
        BattleState state = fixture.State;
        runtime.setup(null, _skills);
        var candidate = new SilvermoonCandidateDamageResolver(mode, seed);
        BattleTestFixture.ConfigureDamageResolverForTests(runtime, candidate);
        BattleTestFixture.ConfigureHitResolverForTests(runtime, new SeededHitResolver(seed));
        runtime.SetupStateForTests(state);
        state.timeline.tu_per_tick = 5;
        state.PhaseKind = BattlePhaseKind.TimelineRunning;
        state.active_unit_id = "";
        state.timeline.ready_unit_ids.Add(hero.unit_id);
        foreach (BattleUnitState enemy in enemies) state.timeline.ready_unit_ids.Add(enemy.unit_id);
        int iterations = 0, commands = 0, apPaid = 0, staminaPaid = 0, auraPaid = 0, waits = 0, pending = 0, interrupted = 0;
        var skillUses = new Dictionary<string, int>();
        var trace = new List<string>();
        bool wasPending = false;
        int attacksBeforePending = 0;

        while (state.PhaseKind != BattlePhaseKind.BattleEnded && iterations++ < MaxIterations && state.timeline.current_tu < MaxTu)
        {
            BattleEventBatch batch;
            if (state.PhaseKind == BattlePhaseKind.ChoosingFacing)
            {
                BattleUnitState active = state.GetUnit(state.active_unit_id);
                batch = runtime.IssueCommand(new BattleCommand { CommandKind = BattleCommandKind.ConfirmFacing,
                    unit_id = active.unit_id, Facing = active.Facing });
            }
            else if (state.PhaseKind == BattlePhaseKind.UnitActing)
            {
                BattleUnitState active = state.GetUnit(state.active_unit_id);
                if (active == null) throw new InvalidOperationException("Acting phase without actor.");
                BattleCommand command = active == hero ? ChooseHeroCommand(runtime, hero, enemies, scenario) : ChooseEnemyCommand(runtime, active, hero);
                int beforeAp = active.GetCurrentAp(), beforeStamina = active.GetCurrentStamina(), beforeAura = active.GetCurrentAura();
                if (active == hero && command.CommandKind == BattleCommandKind.Skill)
                {
                    if (candidate.HasOpenCommand) throw new InvalidOperationException("Overlapping hero commands.");
                    BattleUnitState anchor = state.GetUnit(command.target_unit_id);
                    var scatter = enemies.Where(enemy => enemy.IsAlive() && Chebyshev(enemy.GetAnchorCoord(), anchor.GetAnchorCoord()) <= 2)
                        .OrderBy(enemy => enemy == anchor ? 0 : 1).ThenBy(enemy => enemy.unit_id.ToString(), StringComparer.Ordinal).Take(3).ToArray();
                    candidate.BeginCommand(hero, anchor, scatter, scenario.EnemyCount > 1);
                    commands++;
                    skillUses[command.skill_id.ToString()] = skillUses.GetValueOrDefault(command.skill_id.ToString()) + 1;
                    attacksBeforePending = candidate.AttackAttempts;
                }
                if (active == hero && command.CommandKind == BattleCommandKind.Wait) waits++;
                batch = runtime.IssueCommand(command);
                if (active == hero)
                {
                    if (command.CommandKind == BattleCommandKind.Skill)
                    {
                        apPaid += Math.Max(0, beforeAp - active.GetCurrentAp());
                        staminaPaid += Math.Max(0, beforeStamina - active.GetCurrentStamina());
                        auraPaid += Math.Max(0, beforeAura - active.GetCurrentAura());
                    }
                    if (hero.HasPendingCast() && !wasPending) { pending++; wasPending = true; }
                }
            }
            else batch = runtime.advance(1);

            if (candidate.HasOpenCommand && !hero.HasPendingCast())
            {
                if (wasPending && candidate.AttackAttempts == attacksBeforePending) interrupted++;
                BattleUnitState[] livingBeforeVolley = enemies.Where(enemy => enemy.IsAlive()).ToArray();
                candidate.CompleteCommand(state);
                wasPending = false;
                // Post-command prototype damage uses the real defeat owner before the next turn.
                foreach (BattleUnitState enemy in livingBeforeVolley.Where(enemy => !enemy.IsAlive()))
                    runtime.HandleUnitDefeatedByRuntimeEffect(enemy, hero, batch, "银月候选测试伤害击倒目标。",
                        new BattleDefeatHandlingOptions(recordEnemyDefeatedAchievement: false));
            }
            if (seed == 73001 && trace.Count < 100 && batch != null)
                foreach (string line in batch.LogLinesTyped.Take(6))
                    if (trace.Count < 100) trace.Add($"TU{state.timeline.current_tu}: {line}");
        }
        string termination = state.PhaseKind == BattlePhaseKind.BattleEnded ? "battle_ended" :
            state.timeline.current_tu >= MaxTu ? "tu_budget_exhausted" : "iteration_budget_exhausted";
        int enemyHpRemaining = enemies.Sum(enemy => Math.Max(0, enemy.GetCurrentHp()));
        return new RunRow(scenario.Id, mode.ToString(), seed, termination, hero.IsAlive() && enemies.All(enemy => !enemy.IsAlive()),
            state.timeline.current_tu, iterations, Math.Max(0, hero.GetCurrentHp()), enemyHpRemaining,
            scenario.EnemyHp * scenario.EnemyCount - enemyHpRemaining, scenario.HeroHp - Math.Max(0, hero.GetCurrentHp()),
            commands, apPaid, staminaPaid, auraPaid, waits, pending, interrupted,
            candidate.VolleyUses, candidate.MoonlightHpDamage, candidate.VolleyHpDamage,
            candidate.AttackAttempts, candidate.AttackHits, candidate.EchoTriggers, skillUses,
            new Dictionary<string, int>(candidate.ResolvedSkillCalls), trace.ToArray());
    }

    private BattleCommand ChooseHeroCommand(BattleRuntimeModule runtime, BattleUnitState hero, BattleUnitState[] enemies, Scenario scenario)
    {
        BattleUnitState[] living = enemies.Where(enemy => enemy.IsAlive()).OrderBy(enemy => enemy.GetCurrentHp())
            .ThenBy(enemy => enemy.unit_id.ToString(), StringComparer.Ordinal).ToArray();
        if (living.Length == 0 || hero.HasPendingCast()) return Wait(hero);
        foreach (string id in new[] { scenario.PreferredSkill, "archer_aimed_shot", "basic_attack" }.Distinct())
        {
            BattleCommand command = Shot(hero, living[0], id);
            if (id == "archer_long_draw") command.windup_tier = 3;
            if (id == "archer_multishot")
            {
                command.skill_variant_id = "multishot_volley";
                command.ClearTargetUnitIds();
                foreach (BattleUnitState enemy in living.Take(5)) command.AddTargetUnitId(enemy.unit_id);
            }
            if (runtime.PreviewCommand(command)?.allowed == true) return command;
        }
        return Wait(hero);
    }

    private static BattleCommand ChooseEnemyCommand(BattleRuntimeModule runtime, BattleUnitState enemy, BattleUnitState hero)
    {
        BattleCommand command = Shot(enemy, hero, "basic_attack");
        return hero.IsAlive() && runtime.PreviewCommand(command)?.allowed == true ? command : Wait(enemy);
    }

    private static BattleCommand Shot(BattleUnitState source, BattleUnitState target, StringName skill)
    {
        var command = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = source.unit_id,
            skill_id = skill, skill_entry_id = BattleSkillEntryIds.KnownSkill(skill),
            target_unit_id = target.unit_id, target_coord = target.GetAnchorCoord() };
        command.AddTargetUnitId(target.unit_id);
        command.AddTargetCoord(target.GetAnchorCoord());
        return command;
    }

    private static BattleCommand Wait(BattleUnitState source) => new() { CommandKind = BattleCommandKind.Wait, unit_id = source.unit_id };
    private static int Chebyshev(Vector2I a, Vector2I b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    private BattleUnitState BuildUnit(string id, string faction, Vector2I coord, int hp, int ac, int attack, bool hero)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, currentAp: 2, currentHp: hp);
        unit.ControlModeKind = BattleUnitControlMode.Manual;
        unit.SetFacing(hero ? BattleFacing.East : BattleFacing.West);
        unit.attribute_snapshot.SetValue("armor_class", ac);
        unit.attribute_snapshot.SetValue("attack_bonus", attack);
        unit.attribute_snapshot.SetValue("action_points", 2);
        unit.attribute_snapshot.SetValue("stamina_max", 120);
        unit.attribute_snapshot.SetValue("aura_max", 20);
        unit.attribute_snapshot.SetValue("strength", 16);
        unit.attribute_snapshot.SetValue("strength_modifier", 3);
        unit.attribute_snapshot.SetValue("agility", 18);
        unit.attribute_snapshot.SetValue("agility_modifier", 4);
        unit.attribute_snapshot.SetValue("constitution", hero ? 22 : 16);
        unit.attribute_snapshot.SetValue("constitution_modifier", hero ? 6 : 3);
        unit.attribute_snapshot.SetValue("perception", 16);
        unit.attribute_snapshot.SetValue("perception_modifier", 3);
        unit.SetCombatResources(hp, 0, 120, 20, 2, 2);
        unit.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Stamina));
        unit.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Aura));
        unit.SetActionThresholdTyped(40);
        unit.AddKnownActiveSkill("basic_attack");
        unit.SetKnownSkillLevelTyped("basic_attack", _skills["basic_attack"].MaxLevel);
        unit.ApplyWeaponProjectionTyped(new WeaponProjection
        {
            weapon_profile_kind = "equipped", weapon_item_id = "silvermoon_analysis_bow",
            weapon_instance_id = $"{id}_bow", weapon_profile_type_id = "longbow", weapon_family = "bow",
            weapon_range_type = "ranged", weapon_current_grip = "two_handed", weapon_attack_range = 7,
            weapon_uses_two_hands = true, weapon_physical_damage_tag = "physical_pierce",
            weapon_one_handed_dice = new WeaponDice(),
            weapon_two_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 8, flat_bonus = 4 },
        });
        return unit;
    }

    private static int ReadCount() => int.TryParse(OS.GetEnvironment("SILVERMOON_COUNT"), out int count) ? Math.Clamp(count, 1, 256) : 32;
    private static double? Mean(RunRow[] rows, Func<RunRow, double> selector) => rows.Length > 0 ? rows.Average(selector) : null;

    private sealed class SeededHitResolver : BattleHitResolver
    {
        private readonly Random _random;
        internal SeededHitResolver(int seed) => _random = new Random(seed);
        protected override int RollTrueRandomAttackRange(int min, int max, BattleState state)
        {
            state?.NextAttackRollNonce();
            return _random.Next(min, max + 1);
        }
        protected override int RollBattleD20(BattleState state) => RollTrueRandomAttackRange(1, 20, state);
    }
}
