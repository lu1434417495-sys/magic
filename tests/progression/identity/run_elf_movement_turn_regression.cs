using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_elf_movement_turn_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private ContentSnapshot _content;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            _content = GameSessionTestFactory.GetProcessSnapshot();
            TestIdentityMovementAcrossRealTurns("elf", "wood_elf", 3, "木精灵");
            TestIdentityMovementAcrossRealTurns("half_elf", "wood_half_elf", 3, "木半精灵");
            TestIdentityMovementAcrossRealTurns("elf", "high_elf", 2, "高等精灵对照");
        }
        catch (Exception exception)
        {
            _test.Fail($"精灵移动与回合恢复回归出现未处理异常：{exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Elf movement turn regression"));
        }
    }

    private void TestIdentityMovementAcrossRealTurns(
        StringName raceId,
        StringName subraceId,
        int expectedCapacity,
        string label
    )
    {
        PartyMemberState member = CreateMember(raceId, subraceId);
        _test.True(member != null, $"{label}应可通过正式建卡入口创建。" );
        if (member == null)
            return;

        var party = new PartyState
        {
            leader_member_id = member.member_id,
            main_character_member_id = member.member_id,
            active_member_ids = new StringNameList { member.member_id },
        };
        party.SetMemberState(member);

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

        var projectionRuntime = new BattleRuntimeModule();
        BattleTestFixture fixture = null;
        BattleUnitState projectedUnit = null;
        BattleUnitState enemy = null;
        try
        {
            projectionRuntime.setup(manager, _content.Skills, item_defs: _content.Items);
            IReadOnlyList<BattleUnitState> units = projectionRuntime._unit_factory.BuildAllyUnits(
                party,
                new GDictionary()
            );
            _test.Eq(units.Count, 1, $"{label}正式战斗工厂应只投影一个参战单位。" );
            projectedUnit = units.SingleOrDefault();
            if (projectedUnit == null)
                return;

            _test.Eq(projectedUnit.source_member_id, member.member_id,
                $"{label}战斗单位应保留正式建卡成员来源。" );
            _test.Eq(projectedUnit.GetMovePointCapacity(), expectedCapacity,
                $"{label}正式战斗投影的移动容量应为{expectedCapacity}。" );
            _test.Eq(projectedUnit.GetCurrentMovePoints(), expectedCapacity,
                $"{label}初始移动点应填充到容量{expectedCapacity}。" );

            projectedUnit.SetAnchorCoord(new Vector2I(1, 1));
            enemy = BattleTestFixture.BuildUnit(
                $"{subraceId}_movement_enemy",
                "enemy",
                new Vector2I(6, 2)
            );
            fixture = BattleTestFixture.CreateFlatBattle(
                $"{subraceId}_movement_turn",
                new Vector2I(8, 4),
                new[] { projectedUnit },
                new[] { enemy }
            );
            enemy = null;

            IssueAdjacentMove(fixture, projectedUnit, new Vector2I(2, 1), label);
            _test.Eq(projectedUnit.GetCurrentMovePoints(), expectedCapacity - 1,
                $"{label}相邻真实移动应消耗1点移动力。" );

            projectionRuntime._unit_factory.RefreshEquipmentProjection(projectedUnit);
            _test.Eq(projectedUnit.GetMovePointCapacity(), expectedCapacity,
                $"{label}刷新后应保留正式移动容量{expectedCapacity}。" );
            _test.Eq(projectedUnit.GetCurrentMovePoints(), expectedCapacity - 1,
                $"{label}刷新不得返还已经由真实移动消耗的移动力。" );

            EndManualTurn(fixture, projectedUnit, label);
            ActivateReadyUnitThroughTimeline(fixture, projectedUnit, label);
            _test.Eq(projectedUnit.GetCurrentMovePoints(), expectedCapacity,
                $"{label}下一回合应通过正式timeline入口恢复到容量{expectedCapacity}。" );

            EndManualTurn(fixture, projectedUnit, label);
            ActivateReadyUnitThroughTimeline(fixture, projectedUnit, label);
            _test.Eq(projectedUnit.GetCurrentMovePoints(), expectedCapacity,
                $"{label}连续下一回合应重置到容量而非叠加移动点。" );
        }
        finally
        {
            if (fixture != null)
            {
                fixture.Dispose();
                projectedUnit = null;
            }
            else
            {
                BattleTestFixture.DisposeBattleUnit(projectedUnit);
                BattleTestFixture.DisposeBattleUnit(enemy);
            }
            projectionRuntime.Dispose();
        }
    }

    private void IssueAdjacentMove(
        BattleTestFixture fixture,
        BattleUnitState unit,
        Vector2I destination,
        string label
    )
    {
        Vector2I origin = unit.GetAnchorCoord();
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Move,
            unit_id = unit.unit_id,
            target_coord = destination,
        };
        try
        {
            using BattleEventBatch batch = fixture.Runtime.IssueCommand(command);
            _test.Eq(unit.GetAnchorCoord(), destination,
                $"{label}移动命令应从{origin}实际到达相邻格{destination}。" );
            _test.True(
                batch != null && batch.Presentations<BattleMovementPresentation>().Count > 0,
                $"{label}真实移动命令应发布移动事实。" );
        }
        finally
        {
            BattleTestFixture.DisposeBattleCommand(command);
        }
    }

    private void EndManualTurn(
        BattleTestFixture fixture,
        BattleUnitState unit,
        string label
    )
    {
        var waitCommand = new BattleCommand
        {
            CommandKind = BattleCommandKind.Wait,
            unit_id = unit.unit_id,
        };
        try
        {
            using BattleEventBatch waitBatch = fixture.Runtime.IssueCommand(waitCommand);
            _test.Eq(fixture.State.PhaseKind, BattlePhaseKind.ChoosingFacing,
                $"{label}等待命令应进入正式结束面向阶段。" );
        }
        finally
        {
            BattleTestFixture.DisposeBattleCommand(waitCommand);
        }

        var confirmCommand = new BattleCommand
        {
            CommandKind = BattleCommandKind.ConfirmFacing,
            unit_id = unit.unit_id,
            Facing = unit.Facing,
        };
        try
        {
            using BattleEventBatch confirmBatch = fixture.Runtime.IssueCommand(confirmCommand);
            _test.Eq(fixture.State.PhaseKind, BattlePhaseKind.TimelineRunning,
                $"{label}确认面向后应由正式回合结束入口返回timeline。" );
        }
        finally
        {
            BattleTestFixture.DisposeBattleCommand(confirmCommand);
        }
    }

    private void ActivateReadyUnitThroughTimeline(
        BattleTestFixture fixture,
        BattleUnitState unit,
        string label
    )
    {
        fixture.State.timeline.ready_unit_ids.Clear();
        fixture.State.timeline.ready_unit_ids.Add(unit.unit_id);
        using BattleEventBatch activationBatch = fixture.Runtime.advance(0);
        _test.Eq(fixture.State.PhaseKind, BattlePhaseKind.UnitActing,
            $"{label}ready单位应由timeline进入正式行动回合。" );
        _test.Eq(fixture.State.active_unit_id, unit.unit_id,
            $"{label}timeline应激活指定的正式投影单位。" );
    }

    private PartyMemberState CreateMember(StringName raceId, StringName subraceId)
    {
        AgeProfileDefinition ageProfile = RacialGrowthRules.ResolveAgeProfile(
            _content.IdentityCatalog,
            raceId,
            subraceId
        );
        StringName stageId = RacialGrowthRules.ResolveNaturalAgeStage(ageProfile, 18);
        using var payload = new GDictionary
        {
            ["display_name"] = $"{subraceId} Movement Test",
            ["race_id"] = raceId,
            ["subrace_id"] = subraceId,
            ["age_years"] = 18,
            ["biological_age_years"] = 18,
            ["astral_memory_years"] = 0,
            ["birth_at_world_step"] = 0,
            ["age_profile_id"] = ageProfile?.ProfileId ?? new StringName(),
            ["natural_age_stage_id"] = stageId,
            ["effective_age_stage_id"] = stageId,
            ["effective_age_stage_source_type"] = "",
            ["effective_age_stage_source_id"] = "",
            ["strength"] = 10,
            ["agility"] = 10,
            ["constitution"] = 14,
            ["perception"] = 10,
            ["intelligence"] = 10,
            ["willpower"] = 10,
            ["action_threshold"] = 30,
            ["reroll_count"] = 0,
        };
        return CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
            $"{subraceId}_movement_member",
            payload,
            _content.IdentityCatalog,
            creationWorldStep: 0
        );
    }
}
