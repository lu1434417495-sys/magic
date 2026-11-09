using System;
using System.Linq;
using Godot;

public partial class run_equipment_battle_resource_hud_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            using (var three = new RustedGearRuntimeFixture(3))
            using (var adapter = new BattleHudAdapter())
            {
                adapter.SetupRuntimeContext(three.HudContext());
                var slot = Slot(adapter, three, "pressure_guard");
                _test.True(slot.Tooltip.LevelEffect.Contains("基础护板", StringComparison.Ordinal)
                    && slot.Tooltip.LevelEffect.Contains("16", StringComparison.Ordinal), "Three pieces expose the self-only sixteen-point guard tier.");
                _test.Eq(slot.Tooltip.Costs.ApCost, 1, "Pressure costs do not replace the ordinary AP cost.");
                _test.Eq(slot.Tooltip.Range, 0, "The self-only tier does not advertise the upgraded ally range.");
                _test.Eq(slot.Tooltip.Costs.CooldownTu, 60, "Tooltip cooldown includes the resource action's own shared ledger.");
            }
            using var fixture = new RustedGearRuntimeFixture();
            using var hud = new BattleHudAdapter(); hud.SetupRuntimeContext(fixture.HudContext());
            var initial = Snapshot(hud, fixture);
            foreach (string suffix in new[] { "emergency_plating", "life_support", "raven_strike", "prime",
                "pressure_guard", "steam_boost", "pressure_vent", "overdrive" })
                _test.True(!string.IsNullOrWhiteSpace(Slot(hud, fixture, suffix).Tooltip?.LevelEffect),
                    "Every equipment action exposes its authored current-level effect: " + suffix);
            string ventDescription = Slot(hud, fixture, "pressure_vent").Tooltip.LevelEffect;
            _test.True(ventDescription.Contains("4D8", StringComparison.Ordinal)
                && ventDescription.Contains("敏捷 DC18", StringComparison.Ordinal)
                && ventDescription.Contains("3 格锥形", StringComparison.Ordinal), "The vent tooltip includes damage, save and actual area alongside resource costs.");
            _test.True(Slot(hud, fixture, "raven_strike").Tooltip.LevelEffect.Contains("同一次豁免", StringComparison.Ordinal), "Raven explains the shared damage and armor-penalty save.");
            string formDescription = Slot(hud, fixture, "overdrive").Tooltip.LevelEffect;
            _test.True(formDescription.Contains("2D8", StringComparison.Ordinal)
                && formDescription.Contains("免疫中毒", StringComparison.Ordinal), "Overdrive explains its independent offensive and defensive benefits.");
            _test.True(initial.EquipmentMeleeStatus.SummaryText.Contains("压力 2/6", StringComparison.Ordinal), "Formal HUD displays the actual initialized pool.");
            _test.True(Slot(hud, fixture, "pressure_guard").Tooltip.LevelEffect.Contains("高压护板", StringComparison.Ordinal), "Five-piece replacement changes one existing guard entry to its upgraded tier.");
            fixture.Execute("prime"); fixture.Advance(60); fixture.Execute("prime"); fixture.Prime();
            var full = Slot(hud, fixture, "prime");
            _test.True(full.IsDisabled && full.DisabledReason.Length > 0, "Full-pool load is disabled with an explanatory canonical reason.");
            fixture.Execute("overdrive"); fixture.Prime();
            int ap = fixture.Source.GetCurrentAp(); long nonce = fixture.State.attack_roll_nonce;
            for (int index = 0; index < 3; index++)
            {
                var guard = Slot(hud, fixture, "pressure_guard");
                var vent = Slot(hud, fixture, "pressure_vent");
                _test.True(guard.Tooltip.LevelEffect.Contains("2→1 压力", StringComparison.Ordinal), "Overdrive guard advertises its actual discounted resource price.");
                _test.True(vent.Tooltip.LevelEffect.Contains("3→2 压力", StringComparison.Ordinal), "Overdrive vent advertises its actual discounted resource price.");
                _test.Eq(guard.Tooltip.Costs.ApCost, 1, "The discount leaves the guard AP price unchanged.");
                _test.Eq(vent.Tooltip.Costs.ApCost, 2, "The discount leaves the vent AP price unchanged.");
                _test.False(Slot(hud, fixture, "prime").DisabledReason.Contains("过载", StringComparison.Ordinal), "Overdrive itself does not disable loading.");
            }
            _test.Eq(fixture.Source.GetCurrentAp(), ap, "Repeated HUD queries never pay AP.");
            _test.Eq(fixture.State.attack_roll_nonce, nonce, "Repeated HUD queries never consume RNG.");
            fixture.Advance(240);
            var cooling = Snapshot(hud, fixture);
            _test.True(cooling.EquipmentMeleeStatus.SummaryText.Contains("暂停承伤产压，仍可装填和消耗压力", StringComparison.Ordinal), "Cooling tells the player which supply stops and which actions remain available.");
            _test.False(Slot(hud, fixture, "prime").IsDisabled, "Ready loading remains available during cooling.");
            _test.False(Slot(hud, fixture, "pressure_guard").IsDisabled, "An affordable beneficial guard remains available during cooling.");
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Equipment battle-resource HUD regression")); }
    }
    internal static BattleHudSnapshot Snapshot(BattleHudAdapter adapter, RustedGearRuntimeFixture fixture) => adapter.BuildSnapshot(fixture.State,
        fixture.Source.GetAnchorCoord(), "", "", "", Array.Empty<Vector2I>(), 0, Array.Empty<StringName>(), "", "失落工坊·不息机心", null);
    internal static BattleHudSkillSlotSnapshot Slot(BattleHudAdapter adapter, RustedGearRuntimeFixture fixture, string suffix) =>
        Snapshot(adapter, fixture).SkillSlots.Single(slot => slot.SkillId == "equipment_rusted_gear_" + suffix);
}
