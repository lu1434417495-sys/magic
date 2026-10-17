using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_battle_round_trip_e2e : run_enter_battle_e2e
{
    private const int ManualActionLimit = 160;
    private const int ManualTurnMaxFrames = 24000;
    private const ulong ManualTurnTimeoutMsec = 20000;
    private const ulong JourneyTimeoutMsec = 90000;
    private const int UiStateMaxFrames = 1200;
    private const ulong UiStateTimeoutMsec = 10000;
    private const string SkillActionId = "skill";
    private const string MoveActionId = "move";
    private const string WaitActionId = "wait";
    private const string InteractActionId = "interact";
    private static readonly Vector2I[] CardinalDirections =
    {
        Vector2I.Right,
        Vector2I.Down,
        Vector2I.Left,
        Vector2I.Up,
    };

    private readonly Dictionary<StringName, HashSet<Vector2I>> _visitedMoveCoordsByUnit = new();

    private protected override string ScenarioLabel =>
        "E2E battle action, resolution, and world return";

    private protected override async Task RunScenarioAsync()
    {
        await base.RunScenarioAsync();

        WorldMapSystem worldMap = CurrentScene as WorldMapSystem;
        await CompleteActiveBattleAndReturnThroughUiAsync(worldMap);
    }

    private protected async Task CompleteActiveBattleAndReturnThroughUiAsync(
        WorldMapSystem worldMap
    )
    {
        Test.True(worldMap != null, "Battle journey should remain in the real world-map scene.");
        if (worldMap == null)
            return;

        _visitedMoveCoordsByUnit.Clear();

        GameRuntimeFacade runtime = worldMap._runtime;
        GameSession gameSession = worldMap._game_session;
        BattleMapPanel battlePanel = worldMap.battle_map_panel;
        Test.True(runtime != null, "Battle journey should retain the scene-owned runtime.");
        Test.True(gameSession != null, "Battle journey should retain the canonical GameSession.");
        Test.True(battlePanel != null, "Battle journey should retain the production battle panel.");
        if (runtime == null || gameSession == null || battlePanel == null)
            return;

        StringName encounterId = runtime.GetActiveBattleEncounterId();
        Vector2I encounterCoord = runtime.GetPlayerCoord();
        Test.True(encounterId != "", "The entered world encounter should expose a stable ID.");
        if (encounterId == "")
            return;

        WorldRuntimeData enteredWorldData = runtime.GetActiveWorldRuntimeData();
        EncounterAnchorData enteredEncounter = enteredWorldData?.EncounterAnchors.FirstOrDefault(
            anchor => anchor != null && anchor.entity_id == encounterId
        );
        BattleEncounterDefinition encounterDefinition = null;
        bool foundEncounterDefinition =
            enteredEncounter != null
            && gameSession
                .GetBattleEncounterDefinitions()
                .TryGetValue(
                    enteredEncounter.encounter_profile_id,
                    out encounterDefinition
                );
        Test.True(
            foundEncounterDefinition,
            "The entered encounter should resolve its typed battle/world-resolution definition."
        );
        if (!foundEncounterDefinition)
            return;

        BattleWorldResolutionMode expectedSuccessResolution =
            encounterDefinition.WorldResolution.PlayerSuccessMode;
        int enteredSuppressedUntilStep = enteredEncounter.suppressed_until_step;
        int enteredWorldStep = enteredWorldData.WorldStep;
        BattleState enteredBattleState = runtime.GetBattleState();
        Test.True(enteredBattleState != null, "The interactive encounter should retain its battle state.");
        if (enteredBattleState == null)
            return;

        ulong journeyStartedAtMsec = Time.GetTicksMsec();
        ulong journeyTimeoutMsec = enteredBattleState.ObjectiveRuntimeState is BattleBossObjectiveRuntimeState
            ? JourneyTimeoutMsec * 2
            : JourneyTimeoutMsec;
        int manualActionCount = 0;
        int skillActionCount = 0;
        int moveActionCount = 0;
        int waitActionCount = 0;
        int objectiveInteractionCount = 0;
        int promotionConfirmCount = 0;
        string lastBattleSnapshot = DescribeBattle(runtime);

        while (runtime.IsBattleActive())
        {
            if (manualActionCount >= ManualActionLimit)
            {
                throw new InvalidOperationException(
                    $"Battle E2E exceeded {ManualActionLimit} manual commands. Last state: {lastBattleSnapshot}"
                );
            }
            if (Time.GetTicksMsec() - journeyStartedAtMsec >= journeyTimeoutMsec)
            {
                throw new TimeoutException(
                    $"Battle E2E exceeded {journeyTimeoutMsec} ms. Last state: {lastBattleSnapshot}; metrics={DescribePlayerMetrics(runtime)}; logs={DescribeRecentBattleLogs(enteredBattleState)}"
                );
            }

            string activeModalId = runtime.GetActiveModalId();
            if (activeModalId == "promotion")
            {
                await ConfirmPromotionThroughUiAsync(worldMap, runtime);
                promotionConfirmCount++;
                continue;
            }
            if (!string.IsNullOrEmpty(activeModalId))
            {
                throw new InvalidOperationException(
                    $"Battle E2E encountered unsupported modal '{activeModalId}'. Last state: {lastBattleSnapshot}"
                );
            }

            await Wait.UntilAsync(
                () =>
                    !runtime.IsBattleActive()
                    || runtime.GetActiveModalId() == "promotion"
                    || HasTerminalDecision(runtime.GetBattleState())
                    || IsManualCommandSurfaceReady(runtime, battlePanel),
                ManualTurnMaxFrames,
                ManualTurnTimeoutMsec,
                "the battle to resolve, request promotion, or expose a manual player command"
            );
            if (!runtime.IsBattleActive())
                break;
            if (runtime.GetActiveModalId() == "promotion")
                continue;
            if (HasTerminalDecision(runtime.GetBattleState()))
            {
                throw new InvalidOperationException(
                    $"Battle reached a terminal decision but formal finalization retained the active runtime. {DescribeBattle(runtime)}"
                );
            }

            if (runtime.GetBattleState()?.PhaseKind == BattlePhaseKind.ChoosingFacing)
            {
                StringName facingActorId =
                    runtime.GetBattleState()?.active_unit_id ?? new StringName("");
                await Input.ClickAsync(battlePanel.resolve_button);
                await WaitForBattleFactAsync(
                    () =>
                        !runtime.IsBattleActive()
                        || runtime.GetActiveModalId() == "promotion"
                        || runtime.GetBattleState()?.PhaseKind
                            != BattlePhaseKind.ChoosingFacing,
                    runtime,
                    $"the real resolve button to confirm {facingActorId}'s facing",
                    battlePanel
                );
                manualActionCount++;
                continue;
            }

            BattleUnitState actor = ResolveManualPlayerActor(runtime);
            if (actor == null)
                continue;

            lastBattleSnapshot = DescribeBattle(runtime);
            if (await TryAdvanceRescueObjectiveThroughUiAsync(runtime, battlePanel, actor))
            {
                manualActionCount++;
                objectiveInteractionCount++;
                continue;
            }
            if (
                runtime.GetBattleState()?.ObjectiveRuntimeState is BattleBossObjectiveRuntimeState
                && GetLivingEnemies(runtime, runtime.GetBattleState())
                    .All(enemy => DistanceBetweenUnitAndUnit(actor, enemy) > 1)
                && await TryIssueMoveThroughUiAsync(runtime, battlePanel, actor)
            )
            {
                manualActionCount++;
                moveActionCount++;
                continue;
            }
            if (await TryIssueSkillThroughUiAsync(runtime, battlePanel, actor))
            {
                manualActionCount++;
                skillActionCount++;
                if (enteredBattleState.ObjectiveRuntimeState is BattleBossObjectiveRuntimeState)
                    GD.Print($"BOSS_UI_ACTION actor={actor.unit_id}; metrics={DescribePlayerMetrics(runtime)}; logs={DescribeRecentBattleLogs(enteredBattleState)}");
                continue;
            }
            if (await TryIssueMoveThroughUiAsync(runtime, battlePanel, actor))
            {
                manualActionCount++;
                moveActionCount++;
                continue;
            }

            await ClearSelectedSkillThroughUiAsync(runtime, battlePanel);
            await Wait.NextFrameAsync();
            if (!runtime.IsBattleActive())
                continue;
            if (runtime.GetActiveModalId() == "promotion")
                continue;
            if (runtime.GetBattleState()?.PhaseKind == BattlePhaseKind.ChoosingFacing)
                continue;

            BattleUnitState waitActor = ResolveManualPlayerActor(runtime);
            if (waitActor == null || waitActor.unit_id != actor.unit_id)
                continue;

            int waitCountBefore = GetActionCount(runtime, waitActor.unit_id, WaitActionId);
            await Input.ClickAsync(battlePanel.resolve_button);
            await WaitForBattleFactAsync(
                () =>
                    !runtime.IsBattleActive()
                    || runtime.GetActiveModalId() == "promotion"
                    || runtime.GetBattleState()?.PhaseKind
                        == BattlePhaseKind.ChoosingFacing
                    || GetActionCount(runtime, waitActor.unit_id, WaitActionId)
                        > waitCountBefore,
                runtime,
                $"the first real resolve click to begin {waitActor.unit_id}'s wait/facing completion",
                battlePanel
            );
            if (
                runtime.IsBattleActive()
                && runtime.GetActiveModalId() != "promotion"
                && runtime.GetBattleState()?.PhaseKind == BattlePhaseKind.ChoosingFacing
            )
            {
                await Input.ClickAsync(battlePanel.resolve_button);
                await WaitForBattleFactAsync(
                    () =>
                        !runtime.IsBattleActive()
                        || runtime.GetActiveModalId() == "promotion"
                        || GetActionCount(runtime, waitActor.unit_id, WaitActionId)
                            > waitCountBefore,
                    runtime,
                    $"the second real resolve click to confirm {waitActor.unit_id}'s facing and issue wait",
                    battlePanel
                );
            }
            manualActionCount++;
            waitActionCount++;
        }

        if (runtime.GetActiveModalId() == "game_over")
        {
            throw new InvalidOperationException(
                $"Battle E2E ended in game_over. actions=skill:{skillActionCount},move:{moveActionCount},wait:{waitActionCount}; metrics={DescribePlayerMetrics(runtime)}; last={lastBattleSnapshot}; logs={DescribeRecentBattleLogs(enteredBattleState)}"
            );
        }
        await CompleteKnownPostBattleModalsAsync(worldMap, runtime);

        BattleFinalDecision finalDecision = enteredBattleState.FinalDecision;
        WorldRuntimeData resolvedWorldData = runtime.GetActiveWorldRuntimeData();
        EncounterAnchorData resolvedEncounter = resolvedWorldData?.EncounterAnchors.FirstOrDefault(
            anchor => anchor != null && anchor.entity_id == encounterId
        );
        bool worldResolutionApplied = expectedSuccessResolution switch
        {
            BattleWorldResolutionMode.Clear => resolvedEncounter == null,
            BattleWorldResolutionMode.Suppress =>
                resolvedEncounter != null
                && resolvedEncounter.suppressed_until_step
                    >= Math.Max(
                        enteredSuppressedUntilStep,
                        enteredWorldStep
                            + encounterDefinition.WorldResolution.SuppressionSteps
                    ),
            BattleWorldResolutionMode.Preserve => resolvedEncounter != null,
            _ => false,
        };

        bool isRescueObjective =
            enteredBattleState.ObjectiveRuntimeState is BattleRescueObjectiveRuntimeState;
        if (
            finalDecision?.Outcome != BattleOutcomeKind.PlayerSuccess
            || !worldResolutionApplied
        )
        {
            throw new InvalidOperationException(
                $"Battle E2E did not reach persisted player success. outcome={finalDecision?.Outcome ?? BattleOutcomeKind.Unknown}; world_resolution_applied={worldResolutionApplied}; expected_resolution={expectedSuccessResolution}; actions=skill:{skillActionCount},move:{moveActionCount},wait:{waitActionCount},objective:{objectiveInteractionCount},promotion:{promotionConfirmCount}; metrics={DescribePlayerMetrics(runtime)}; last={lastBattleSnapshot}; current={DescribeBattle(runtime)}; logs={DescribeRecentBattleLogs(enteredBattleState)}"
            );
        }
        Test.True(
            isRescueObjective ? objectiveInteractionCount > 0 : skillActionCount > 0,
            isRescueObjective
                ? "The completed rescue journey must issue the real objective interaction through the battle board."
                : "The completed journey must issue at least one real player skill command."
        );
        Test.True(
            manualActionCount > 0,
            "The completed journey must drive at least one manual battle command."
        );
        Test.True(
            finalDecision != null,
            "The completed journey should retain the objective owner's terminal decision."
        );
        Test.Eq(
            finalDecision?.Outcome ?? BattleOutcomeKind.Unknown,
            BattleOutcomeKind.PlayerSuccess,
            $"The deterministic UI journey should end in player success. actions=skill:{skillActionCount},move:{moveActionCount},wait:{waitActionCount},objective:{objectiveInteractionCount},promotion:{promotionConfirmCount}; last={lastBattleSnapshot}"
        );
        Test.True(
            worldResolutionApplied,
            $"Player success should apply the encounter's declared {expectedSuccessResolution} world resolution. encounter={encounterId}, profile={enteredEncounter.encounter_profile_id}"
        );

        await Wait.UntilAsync(
            () =>
                !runtime.IsBattleActive()
                && !gameSession.IsBattleSaveLocked()
                && string.IsNullOrEmpty(runtime.GetActiveModalId())
                && worldMap.world_map_view.IsVisibleInTree()
                && worldMap.bottom_action_bar.IsVisibleInTree()
                && !worldMap.battle_map_panel.IsVisibleInTree(),
            UiStateMaxFrames,
            UiStateTimeoutMsec,
            "successful battle finalization to restore the world-map interaction surface"
        );

        BattleState finalBattleState = runtime.GetBattleState();
        Test.False(runtime.IsBattleActive(), "The resolved battle should no longer be active.");
        Test.True(
            finalBattleState == null || finalBattleState.IsEmpty(),
            "Resolved battle state should be cleared from the world runtime."
        );
        Test.Eq(
            runtime.GetActiveBattleEncounterId(),
            new StringName(""),
            "Resolved battle context should clear the active encounter ID."
        );
        Test.False(
            gameSession.IsBattleSaveLocked(),
            "Successful finalization should release the canonical battle save lock."
        );
        Test.False(
            gameSession.HasPendingSave(),
            "Successful finalization should flush the battle and world writeback."
        );
        Test.Eq(
            runtime.GetPlayerCoord(),
            encounterCoord,
            "Returning to the world should retain the encounter cell reached through real input."
        );
        Test.Eq(
            gameSession.GetPlayerCoord(),
            encounterCoord,
            "The canonical session should agree with the returned world coordinate."
        );
        Test.True(
            FileAccess.FileExists(gameSession.GetActiveSavePath()),
            "The isolated save should exist after formal battle finalization."
        );
        Test.True(worldMap.world_map_view.IsVisibleInTree(), "The world map should be visible again.");
        Test.True(
            worldMap.bottom_action_bar.IsVisibleInTree(),
            "World actions should be usable again after battle."
        );
        Test.False(
            worldMap.battle_map_panel.IsVisibleInTree(),
            "The battle panel should hide after the runtime returns to the world."
        );
    }

    private async Task WaitForBattleFactAsync(
        Func<bool> predicate,
        GameRuntimeFacade runtime,
        string description,
        BattleMapPanel battlePanel = null
    )
    {
        try
        {
            await Wait.UntilAsync(
                predicate,
                UiStateMaxFrames,
                UiStateTimeoutMsec,
                description
            );
        }
        catch (TimeoutException exception)
        {
            throw new TimeoutException(
                $"Timed out waiting for {description}. current={DescribeBattle(runtime)}; presentation_busy={battlePanel?.IsPresentationBusy}; selected_skill={runtime.GetSelectedBattleSkillId()}; status={runtime.GetStatusText()}",
                exception
            );
        }
    }

    private async Task<bool> TryAdvanceRescueObjectiveThroughUiAsync(
        GameRuntimeFacade runtime,
        BattleMapPanel battlePanel,
        BattleUnitState actor
    )
    {
        BattleState state = runtime.GetBattleState();
        if (
            state?.ObjectiveRuntimeState is not BattleRescueObjectiveRuntimeState rescue
            || rescue.TargetSecured
            || actor.GetCurrentAp() <= 0
        )
        {
            return false;
        }

        BattleUnitState target = state.GetUnit(rescue.TargetUnitId);
        if (target?.IsAlive() != true)
            return false;

        await ClearSelectedSkillThroughUiAsync(runtime, battlePanel);
        if (
            battlePanel.IsPresentationBusy
            || ResolveManualPlayerActor(runtime)?.unit_id != actor.unit_id
        )
        {
            return false;
        }
        if (DistanceBetweenUnitAndUnit(actor, target) <= 1)
        {
            if (!IsBattleCoordClickable(battlePanel, target.GetAnchorCoord()))
                return false;
            int interactCountBefore = GetActionCount(
                runtime,
                actor.unit_id,
                InteractActionId
            );
            await ClickBattleCoordAsync(battlePanel, target.GetAnchorCoord());
            try
            {
                await Wait.UntilAsync(
                () =>
                    !runtime.IsBattleActive()
                    || GetActionCount(runtime, actor.unit_id, InteractActionId)
                        > interactCountBefore,
                UiStateMaxFrames,
                UiStateTimeoutMsec,
                $"the real battle-board click to rescue {target.display_name}"
                );
            }
            catch (TimeoutException exception)
            {
                throw new TimeoutException($"Rescue interaction failed: actor={actor.unit_id},ap={actor.GetCurrentAp()},target={target.GetAnchorCoord()},selected={runtime.GetSelectedBattleSkillId()},busy={battlePanel.IsPresentationBusy},status={runtime.GetStatusText()},state={DescribeBattle(runtime)}", exception);
            }
            return true;
        }

        IReadOnlyList<Vector2I> reachableCoords = runtime.GetBattleMovementReachableCoords();
        Vector2I? approachCoord = reachableCoords
            .Where(coord =>
                coord != actor.GetAnchorCoord()
                && IsBattleCoordClickable(battlePanel, coord)
            )
            .Select(coord => new
            {
                Coord = coord,
                TargetDistance = DistanceBetweenCoordAndUnit(coord, target),
                TravelDistance = ManhattanDistance(actor.GetAnchorCoord(), coord),
            })
            .Where(candidate =>
                candidate.TargetDistance < DistanceBetweenUnitAndUnit(actor, target)
            )
            .OrderBy(candidate => candidate.TargetDistance)
            .ThenByDescending(candidate => candidate.TravelDistance)
            .ThenBy(candidate => candidate.Coord.X)
            .ThenBy(candidate => candidate.Coord.Y)
            .Select(candidate => (Vector2I?)candidate.Coord)
            .FirstOrDefault();
        if (!approachCoord.HasValue)
            return false;

        int moveCountBefore = GetActionCount(runtime, actor.unit_id, MoveActionId);
        await ClickBattleCoordAsync(battlePanel, approachCoord.Value);
        await Wait.UntilAsync(
            () =>
                !runtime.IsBattleActive()
                || GetActionCount(runtime, actor.unit_id, MoveActionId) > moveCountBefore,
            UiStateMaxFrames,
            UiStateTimeoutMsec,
            $"the real battle-board click to approach rescue target {target.display_name}"
        );
        GetVisitedMoveCoords(actor.unit_id).Add(approachCoord.Value);
        return true;
    }

    private async Task<bool> TryIssueSkillThroughUiAsync(
        GameRuntimeFacade runtime,
        BattleMapPanel battlePanel,
        BattleUnitState actor
    )
    {
        await ClearSelectedSkillThroughUiAsync(runtime, battlePanel);
        if (
            battlePanel.IsPresentationBusy
            || ResolveManualPlayerActor(runtime)?.unit_id != actor.unit_id
        )
        {
            return false;
        }
        int enabledSkillCount = CollectEnabledSkillButtons(battlePanel.skill_grid).Count;
        for (int index = 0; index < enabledSkillCount; index++)
        {
            if (!runtime.IsBattleActive() || ResolveManualPlayerActor(runtime) == null)
                return false;

            await ClearSelectedSkillThroughUiAsync(runtime, battlePanel);
            if (
                battlePanel.IsPresentationBusy
                || ResolveManualPlayerActor(runtime)?.unit_id != actor.unit_id
            )
            {
                return false;
            }
            List<BattleSkillSlotButton> currentButtons = CollectEnabledSkillButtons(
                battlePanel.skill_grid
            );
            if (index >= currentButtons.Count)
                break;

            int skillCountBefore = GetActionCount(runtime, actor.unit_id, SkillActionId);
            await Input.ClickAsync(currentButtons[index]);
            if (
                await DidSkillCommandAdvanceAsync(
                    runtime,
                    battlePanel,
                    actor,
                    skillCountBefore
                )
            )
                return true;
            if (runtime.GetSelectedBattleSkillId() == "")
                continue;

            Vector2I? targetCoord = FindVisibleSelectedEnemyTarget(runtime, battlePanel, actor);
            if (!targetCoord.HasValue)
                continue;

            await ClickBattleCoordAsync(battlePanel, targetCoord.Value);
            if (
                await DidSkillCommandAdvanceAsync(
                    runtime,
                    battlePanel,
                    actor,
                    skillCountBefore
                )
            )
                return true;
        }

        await ClearSelectedSkillThroughUiAsync(runtime, battlePanel);
        if (
            battlePanel.IsPresentationBusy
            || ResolveManualPlayerActor(runtime)?.unit_id != actor.unit_id
        )
        {
            return false;
        }
        Vector2I? directTarget = FindVisibleLivingEnemyCoord(runtime, battlePanel, actor);
        if (directTarget.HasValue)
        {
            int directSkillCountBefore = GetActionCount(
                runtime,
                actor.unit_id,
                SkillActionId
            );
            await ClickBattleCoordAsync(battlePanel, directTarget.Value);
            bool directSkillIssued = await DidSkillCommandAdvanceAsync(
                runtime,
                battlePanel,
                actor,
                directSkillCountBefore
            );
            if (directSkillIssued)
                return true;
        }

        await ClearSelectedSkillThroughUiAsync(runtime, battlePanel);
        if (
            battlePanel.IsPresentationBusy
            || ResolveManualPlayerActor(runtime)?.unit_id != actor.unit_id
        )
        {
            return false;
        }
        BattleState currentState = runtime.GetBattleState();
        Vector2I? adjacentEnemyCoord = IsStandardElimination(currentState)
            ? CardinalDirections
                .Select(direction => actor.GetAnchorCoord() + direction)
                .Where(coord =>
                    GetLivingEnemies(runtime, currentState)
                        .Any(enemy => enemy.OccupiesCoord(coord))
                )
                .Select(coord => (Vector2I?)coord)
                .FirstOrDefault()
            : OrderEnemiesForManualTactics(runtime, currentState, actor)
                .Where(enemy => DistanceBetweenUnitAndUnit(actor, enemy) == 1)
                .SelectMany(enemy => enemy.GetOccupiedCoordsTyped())
                .Where(coord => ManhattanDistance(actor.GetAnchorCoord(), coord) == 1)
                .Select(coord => (Vector2I?)coord)
                .FirstOrDefault();
        if (!adjacentEnemyCoord.HasValue)
            return false;

        int directionalSkillCountBefore = GetActionCount(
            runtime,
            actor.unit_id,
            SkillActionId
        );
        await Input.TapKeyAsync(KeyForDirection(adjacentEnemyCoord.Value - actor.GetAnchorCoord()));
        return
            !runtime.IsBattleActive()
            || GetActionCount(runtime, actor.unit_id, SkillActionId)
                > directionalSkillCountBefore;
    }

    private async Task<bool> DidSkillCommandAdvanceAsync(
        GameRuntimeFacade runtime,
        BattleMapPanel battlePanel,
        BattleUnitState actor,
        int skillCountBefore
    )
    {
        if (!runtime.IsBattleActive())
            return true;
        if (battlePanel.IsPresentationBusy)
        {
            await WaitForBattleFactAsync(
                () => !runtime.IsBattleActive() || !battlePanel.IsPresentationBusy,
                runtime,
                $"the presentation triggered while trying {actor.unit_id}'s skill",
                battlePanel
            );
        }
        if (!runtime.IsBattleActive())
            return true;
        return GetActionCount(runtime, actor.unit_id, SkillActionId) > skillCountBefore
            || ResolveManualPlayerActor(runtime)?.unit_id != actor.unit_id;
    }

    private async Task<bool> TryIssueMoveThroughUiAsync(
        GameRuntimeFacade runtime,
        BattleMapPanel battlePanel,
        BattleUnitState actor
    )
    {
        await ClearSelectedSkillThroughUiAsync(runtime, battlePanel);
        if (
            battlePanel.IsPresentationBusy
            || ResolveManualPlayerActor(runtime)?.unit_id != actor.unit_id
        )
        {
            return false;
        }
        BattleState state = runtime.GetBattleState();
        if (state == null)
            return false;

        List<BattleUnitState> enemies = OrderEnemiesForManualTactics(runtime, state, actor);
        if (enemies.Count == 0)
            return false;

        BattleUnitState focusEnemy = enemies[0];
        BattleUnitState defenseTarget = ResolveDefenseTarget(state);
        bool standardElimination = IsStandardElimination(state);
        HashSet<Vector2I> visitedCoords = GetVisitedMoveCoords(actor.unit_id);
        visitedCoords.Add(actor.GetAnchorCoord());
        int currentDistance = standardElimination
            ? enemies.Min(enemy => DistanceBetweenUnitAndUnit(actor, enemy))
            : DistanceBetweenUnitAndUnit(actor, focusEnemy);
        int currentDefenseDistance = defenseTarget != null
            ? DistanceBetweenUnitAndUnit(actor, defenseTarget)
            : int.MaxValue;
        IReadOnlyList<Vector2I> reachableCoords = runtime.GetBattleMovementReachableCoords();

        if (defenseTarget == null && state.ObjectiveRuntimeState is not BattleBossObjectiveRuntimeState)
        {
            Vector2I? cardinalMoveCoord = CardinalDirections
                .Select(direction => actor.GetAnchorCoord() + direction)
                .Where(reachableCoords.Contains)
                .Select(coord => new
                {
                    Coord = coord,
                    EnemyDistance = standardElimination
                        ? enemies.Min(enemy => DistanceBetweenCoordAndUnit(coord, enemy))
                        : DistanceBetweenCoordAndUnit(coord, focusEnemy),
                    Visited = visitedCoords.Contains(coord),
                })
                .Where(candidate =>
                    !candidate.Visited || candidate.EnemyDistance < currentDistance
                )
                .OrderBy(candidate => candidate.EnemyDistance)
                .ThenBy(candidate => candidate.Visited)
                .ThenBy(candidate => candidate.Coord.X)
                .ThenBy(candidate => candidate.Coord.Y)
                .Select(candidate => (Vector2I?)candidate.Coord)
                .FirstOrDefault();
            if (cardinalMoveCoord.HasValue)
            {
                int cardinalMoveCountBefore = GetActionCount(
                    runtime,
                    actor.unit_id,
                    MoveActionId
                );
                await Input.TapKeyAsync(
                    KeyForDirection(cardinalMoveCoord.Value - actor.GetAnchorCoord())
                );
                bool cardinalMoveIssued =
                    !runtime.IsBattleActive()
                    || GetActionCount(runtime, actor.unit_id, MoveActionId)
                        > cardinalMoveCountBefore;
                if (cardinalMoveIssued)
                    visitedCoords.Add(cardinalMoveCoord.Value);
                return cardinalMoveIssued;
            }

            Vector2I? fallbackMoveCoord = reachableCoords
                .Where(coord =>
                    coord != actor.GetAnchorCoord()
                    && IsBattleCoordClickable(battlePanel, coord)
                )
                .Select(coord => new
                {
                    Coord = coord,
                    EnemyDistance = standardElimination
                        ? enemies.Min(enemy => DistanceBetweenCoordAndUnit(coord, enemy))
                        : DistanceBetweenCoordAndUnit(coord, focusEnemy),
                    Visited = visitedCoords.Contains(coord),
                })
                .Where(candidate =>
                    !candidate.Visited || candidate.EnemyDistance < currentDistance
                )
                .OrderBy(candidate => candidate.EnemyDistance)
                .ThenBy(candidate => candidate.Visited)
                .ThenBy(candidate => candidate.Coord.X)
                .ThenBy(candidate => candidate.Coord.Y)
                .Select(candidate => (Vector2I?)candidate.Coord)
                .FirstOrDefault();
            if (!fallbackMoveCoord.HasValue)
                return false;

            int fallbackMoveCountBefore = GetActionCount(
                runtime,
                actor.unit_id,
                MoveActionId
            );
            await ClickBattleCoordAsync(battlePanel, fallbackMoveCoord.Value);
            bool fallbackMoveIssued =
                !runtime.IsBattleActive()
                || GetActionCount(runtime, actor.unit_id, MoveActionId)
                    > fallbackMoveCountBefore;
            if (fallbackMoveIssued)
                visitedCoords.Add(fallbackMoveCoord.Value);
            return fallbackMoveIssued;
        }

        Vector2I? moveCoord = reachableCoords
            .Where(coord =>
                coord != actor.GetAnchorCoord()
                && IsBattleCoordClickable(battlePanel, coord)
            )
            .Select(coord => new
            {
                Coord = coord,
                EnemyDistance = DistanceBetweenCoordAndUnit(coord, focusEnemy),
                DefenseDistance = defenseTarget != null
                    ? DistanceBetweenCoordAndUnit(coord, defenseTarget)
                    : int.MaxValue,
                TravelDistance = ManhattanDistance(actor.GetAnchorCoord(), coord),
                Visited = visitedCoords.Contains(coord),
            })
            .Where(candidate =>
                !candidate.Visited
                || candidate.EnemyDistance < currentDistance
                || (
                    defenseTarget != null
                    && candidate.EnemyDistance == currentDistance
                    && candidate.DefenseDistance < currentDefenseDistance
                )
            )
            .OrderBy(candidate => candidate.EnemyDistance)
            .ThenBy(candidate => candidate.DefenseDistance)
            .ThenBy(candidate => candidate.Visited)
            .ThenByDescending(candidate => candidate.TravelDistance)
            .ThenBy(candidate => candidate.Coord.X)
            .ThenBy(candidate => candidate.Coord.Y)
            .Select(candidate => (Vector2I?)candidate.Coord)
            .FirstOrDefault();
        if (!moveCoord.HasValue)
            return false;

        int moveCountBefore = GetActionCount(runtime, actor.unit_id, MoveActionId);
        await ClickBattleCoordAsync(battlePanel, moveCoord.Value);
        bool issued =
            !runtime.IsBattleActive()
            || GetActionCount(runtime, actor.unit_id, MoveActionId) > moveCountBefore;
        if (issued)
            visitedCoords.Add(moveCoord.Value);
        return issued;
    }

    private async Task ClearSelectedSkillThroughUiAsync(
        GameRuntimeFacade runtime,
        BattleMapPanel battlePanel
    )
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (!runtime.IsBattleActive() || runtime.GetSelectedBattleSkillId() == "")
                return;

            await WaitForBattleFactAsync(
                () =>
                    !runtime.IsBattleActive()
                    || runtime.GetBattleState()?.PhaseKind != BattlePhaseKind.UnitActing
                    || !battlePanel.IsPresentationBusy,
                runtime,
                "battle presentation to finish before clearing the selected skill",
                battlePanel
            );
            if (
                !runtime.IsBattleActive()
                || runtime.GetBattleState()?.PhaseKind != BattlePhaseKind.UnitActing
                || runtime.GetSelectedBattleSkillId() == ""
            )
            {
                return;
            }

            await Input.TapKeyAsync(Key.Escape);
            await WaitForBattleFactAsync(
                () =>
                    !runtime.IsBattleActive()
                    || runtime.GetBattleState()?.PhaseKind != BattlePhaseKind.UnitActing
                    || runtime.GetSelectedBattleSkillId() == ""
                    || battlePanel.IsPresentationBusy,
                runtime,
                "the real Escape input to clear the selected battle skill",
                battlePanel
            );
        }

        throw new InvalidOperationException(
            $"Three real Escape attempts did not clear the battle skill. current={DescribeBattle(runtime)}; presentation_busy={battlePanel.IsPresentationBusy}; selected_skill={runtime.GetSelectedBattleSkillId()}; status={runtime.GetStatusText()}"
        );
    }

    private async Task ClickBattleCoordAsync(BattleMapPanel battlePanel, Vector2I coord)
    {
        if (!IsBattleCoordClickable(battlePanel, coord))
            throw new InvalidOperationException($"Battle coordinate {coord} is outside the live viewport.");
        Vector2 localPosition = battlePanel._battle_board.CoordToViewportPosition(coord);
        await Input.ClickAtAsync(battlePanel.map_viewport_container, localPosition);
    }

    private async Task ConfirmPromotionThroughUiAsync(
        WorldMapSystem worldMap,
        GameRuntimeFacade runtime
    )
    {
        PromotionChoiceWindow window = worldMap.promotion_choice_window;
        Button confirmButton = window?.GetNodeOrNull<Button>("%ConfirmButton");
        await Wait.UntilAsync(
            () => IsClickable(window, confirmButton),
            UiStateMaxFrames,
            UiStateTimeoutMsec,
            "the default promotion choice to become confirmable"
        );
        await Input.ClickAsync(confirmButton);
        await Wait.NextFrameAsync();
    }

    private protected async Task CompleteKnownPostBattleModalsAsync(
        WorldMapSystem worldMap,
        GameRuntimeFacade runtime
    )
    {
        for (int handledCount = 0; handledCount < 12; handledCount++)
        {
            string modalId = runtime.GetActiveModalId();
            if (string.IsNullOrEmpty(modalId))
                return;
            if (modalId == "promotion")
            {
                await ConfirmPromotionThroughUiAsync(worldMap, runtime);
                continue;
            }
            if (modalId == "reward")
            {
                MasteryRewardWindow window = worldMap.character_reward_window;
                Button confirmButton = window?.GetNodeOrNull<Button>("%ConfirmButton");
                int pendingRewardCountBefore = runtime.GetPendingRewardCount();
                StringName rewardIdBefore = runtime.GetActiveReward()?.reward_id ?? new StringName("");
                await Wait.UntilAsync(
                    () => IsClickable(window, confirmButton),
                    UiStateMaxFrames,
                    UiStateTimeoutMsec,
                    "the post-battle reward confirmation to become clickable"
                );
                await Input.ClickAsync(confirmButton);
                await Wait.UntilAsync(
                    () =>
                        runtime.GetActiveModalId() != "reward"
                        || runtime.GetPendingRewardCount() < pendingRewardCountBefore
                        || runtime.GetActiveReward()?.reward_id != rewardIdBefore,
                    UiStateMaxFrames,
                    UiStateTimeoutMsec,
                    "the real reward confirmation to advance the reward queue"
                );
                continue;
            }

            throw new InvalidOperationException(
                $"Battle E2E reached unsupported post-battle modal '{modalId}'."
            );
        }

        throw new InvalidOperationException("Battle E2E exceeded the post-battle modal limit.");
    }

    private static bool IsManualCommandSurfaceReady(
        GameRuntimeFacade runtime,
        BattleMapPanel battlePanel
    )
    {
        return (ResolveManualPlayerActor(runtime) != null
                || runtime.GetBattleState()?.PhaseKind == BattlePhaseKind.ChoosingFacing)
            && battlePanel != null
            && battlePanel.IsVisibleInTree()
            && !battlePanel.IsPresentationBusy
            && battlePanel.IsBattleRenderContentReady()
            && IsClickable(battlePanel, battlePanel.resolve_button)
            && battlePanel.map_viewport_container != null
            && battlePanel._battle_board != null;
    }

    private static BattleUnitState ResolveManualPlayerActor(GameRuntimeFacade runtime)
    {
        BattleState state = runtime?.GetBattleState();
        if (
            state == null
            || state.IsEmpty()
            || state.PhaseKind != BattlePhaseKind.UnitActing
            || state.timeline == null
            || state.timeline.frozen
            || !string.IsNullOrEmpty(runtime.GetActiveModalId())
        )
        {
            return null;
        }

        BattleUnitState actor = state.GetUnit(state.active_unit_id);
        if (
            actor == null
            || !actor.IsAlive()
            || actor.ControlModeKind != BattleUnitControlMode.Manual
            || !string.Equals(
                actor.faction_id.ToString(),
                runtime.GetPlayerFactionId(),
                StringComparison.Ordinal
            )
        )
        {
            return null;
        }
        return actor;
    }

    private static List<BattleUnitState> GetLivingEnemies(
        GameRuntimeFacade runtime,
        BattleState state
    )
    {
        if (runtime == null || state == null)
            return new List<BattleUnitState>();
        string playerFactionId = runtime.GetPlayerFactionId();
        return state
            .Units()
            .Where(unit =>
                unit != null
                && unit.IsAlive()
                && !string.Equals(
                    unit.faction_id.ToString(),
                    playerFactionId,
                    StringComparison.Ordinal
                )
            )
            .OrderBy(unit => unit.unit_id.ToString(), StringComparer.Ordinal)
            .ToList();
    }

    private static List<BattleUnitState> OrderEnemiesForManualTactics(
        GameRuntimeFacade runtime,
        BattleState state,
        BattleUnitState actor
    )
    {
        List<BattleUnitState> enemies = GetLivingEnemies(runtime, state);
        if (actor == null || enemies.Count <= 1)
            return enemies;

        return state.ObjectiveRuntimeState switch
        {
            BattleBossObjectiveRuntimeState boss => enemies
                .OrderBy(enemy => enemy.unit_id == boss.TargetUnitId ? 1 : 0)
                .ThenBy(enemy => DistanceBetweenUnitAndUnit(actor, enemy))
                .ThenBy(enemy => enemy.unit_id.ToString(), StringComparer.Ordinal)
                .ToList(),
            BattleDefenseObjectiveRuntimeState defense => enemies
                .OrderBy(enemy =>
                    state.GetUnit(defense.TargetUnitId) is BattleUnitState defenseTarget
                        ? DistanceBetweenUnitAndUnit(defenseTarget, enemy)
                        : int.MaxValue
                )
                .ThenBy(enemy => DistanceBetweenUnitAndUnit(actor, enemy))
                .ThenBy(enemy => enemy.unit_id.ToString(), StringComparer.Ordinal)
                .ToList(),
            _ => enemies
                .OrderBy(enemy => DistanceBetweenUnitAndUnit(actor, enemy))
                .ThenBy(enemy => enemy.unit_id.ToString(), StringComparer.Ordinal)
                .ToList(),
        };
    }

    private static BattleUnitState ResolveDefenseTarget(BattleState state) =>
        state?.ObjectiveRuntimeState is BattleDefenseObjectiveRuntimeState defense
            ? state.GetUnit(defense.TargetUnitId)
            : null;

    private static bool IsStandardElimination(BattleState state) =>
        state?.ObjectiveRuntimeState is BattleEliminationObjectiveRuntimeState;

    private HashSet<Vector2I> GetVisitedMoveCoords(StringName unitId)
    {
        if (!_visitedMoveCoordsByUnit.TryGetValue(unitId, out HashSet<Vector2I> coords))
        {
            coords = new HashSet<Vector2I>();
            _visitedMoveCoordsByUnit[unitId] = coords;
        }
        return coords;
    }

    private static Vector2I? FindVisibleSelectedEnemyTarget(
        GameRuntimeFacade runtime,
        BattleMapPanel battlePanel,
        BattleUnitState actor
    )
    {
        BattleState state = runtime.GetBattleState();
        if (state == null)
            return null;
        if (IsStandardElimination(state))
        {
            List<BattleUnitState> enemies = GetLivingEnemies(runtime, state);
            return runtime
                .GetBattleOverlayTargetCoords()
                .Where(coord =>
                    enemies.Any(enemy => enemy.OccupiesCoord(coord))
                    && IsBattleCoordClickable(battlePanel, coord)
                )
                .OrderBy(coord => ManhattanDistance(actor.GetAnchorCoord(), coord))
                .ThenBy(coord => coord.X)
                .ThenBy(coord => coord.Y)
                .Select(coord => (Vector2I?)coord)
                .FirstOrDefault();
        }
        HashSet<Vector2I> overlayCoords = runtime
            .GetBattleOverlayTargetCoords()
            .Where(coord => IsBattleCoordClickable(battlePanel, coord))
            .ToHashSet();
        foreach (BattleUnitState enemy in OrderEnemiesForManualTactics(runtime, state, actor))
        {
            Vector2I? targetCoord = enemy
                .GetOccupiedCoordsTyped()
                .Where(overlayCoords.Contains)
                .OrderBy(coord => ManhattanDistance(actor.GetAnchorCoord(), coord))
                .ThenBy(coord => coord.X)
                .ThenBy(coord => coord.Y)
                .Select(coord => (Vector2I?)coord)
                .FirstOrDefault();
            if (targetCoord.HasValue)
                return targetCoord;
        }
        return null;
    }

    private static Vector2I? FindVisibleLivingEnemyCoord(
        GameRuntimeFacade runtime,
        BattleMapPanel battlePanel,
        BattleUnitState actor
    )
    {
        BattleState state = runtime.GetBattleState();
        if (state == null)
            return null;
        if (IsStandardElimination(state))
        {
            return GetLivingEnemies(runtime, state)
                .SelectMany(enemy => enemy.GetOccupiedCoordsTyped())
                .Where(coord => IsBattleCoordClickable(battlePanel, coord))
                .OrderBy(coord => ManhattanDistance(actor.GetAnchorCoord(), coord))
                .ThenBy(coord => coord.X)
                .ThenBy(coord => coord.Y)
                .Select(coord => (Vector2I?)coord)
                .FirstOrDefault();
        }
        foreach (BattleUnitState enemy in OrderEnemiesForManualTactics(runtime, state, actor))
        {
            Vector2I? targetCoord = enemy
                .GetOccupiedCoordsTyped()
                .Where(coord => IsBattleCoordClickable(battlePanel, coord))
                .OrderBy(coord => ManhattanDistance(actor.GetAnchorCoord(), coord))
                .ThenBy(coord => coord.X)
                .ThenBy(coord => coord.Y)
                .Select(coord => (Vector2I?)coord)
                .FirstOrDefault();
            if (targetCoord.HasValue)
                return targetCoord;
        }
        return null;
    }

    private static bool IsBattleCoordClickable(BattleMapPanel battlePanel, Vector2I coord)
    {
        if (
            battlePanel?.map_viewport_container == null
            || battlePanel._battle_board == null
            || !GodotObject.IsInstanceValid(battlePanel.map_viewport_container)
            || !GodotObject.IsInstanceValid(battlePanel._battle_board)
            || !battlePanel.map_viewport_container.IsVisibleInTree()
            || !battlePanel._battle_board.IsCoordInViewport(coord)
        )
        {
            return false;
        }

        Vector2 position = battlePanel._battle_board.CoordToViewportPosition(coord);
        Vector2 size = battlePanel.map_viewport_container.Size;
        return float.IsFinite(position.X)
            && float.IsFinite(position.Y)
            && position.X >= 0.0f
            && position.Y >= 0.0f
            && position.X <= size.X
            && position.Y <= size.Y;
    }

    private static List<BattleSkillSlotButton> CollectEnabledSkillButtons(Node root)
    {
        var result = new List<BattleSkillSlotButton>();
        CollectEnabledSkillButtons(root, result);
        return result;
    }

    private static void CollectEnabledSkillButtons(
        Node node,
        List<BattleSkillSlotButton> result
    )
    {
        if (node == null || !GodotObject.IsInstanceValid(node))
            return;
        foreach (Node child in node.GetChildren())
        {
            if (
                child is BattleSkillSlotButton button
                && IsClickable(button, button)
            )
            {
                result.Add(button);
            }
            CollectEnabledSkillButtons(child, result);
        }
    }

    private static bool IsClickable(CanvasItem owner, Button button)
    {
        if (
            owner == null
            || button == null
            || !GodotObject.IsInstanceValid(owner)
            || !GodotObject.IsInstanceValid(button)
            || !owner.IsInsideTree()
            || !button.IsInsideTree()
            || !owner.IsVisibleInTree()
            || !button.IsVisibleInTree()
            || button.Disabled
        )
        {
            return false;
        }
        Rect2 rect = button.GetGlobalRect();
        return rect.Size.X > 0.0f && rect.Size.Y > 0.0f;
    }

    private static int GetActionCount(
        GameRuntimeFacade runtime,
        StringName unitId,
        string actionId
    )
    {
        BattleMetricsState metrics = runtime?.GetBattleRuntime()?.GetBattleMetricsTyped();
        if (
            metrics == null
            || unitId == ""
            || !metrics.Units.TryGetValue(unitId.ToString(), out BattleMetricEntry entry)
            || entry == null
            || !entry.ActionCounts.TryGetValue(actionId, out int count)
        )
        {
            return 0;
        }
        return count;
    }

    private static string DescribeBattle(GameRuntimeFacade runtime)
    {
        BattleState state = runtime?.GetBattleState();
        if (state == null)
            return "battle_state=null";

        string units = string.Join(
            ",",
            state
                .Units()
                .Where(unit => unit != null)
                .OrderBy(unit => unit.unit_id.ToString(), StringComparer.Ordinal)
                .Select(unit =>
                    $"{unit.unit_id}:{unit.faction_id}:hp={unit.GetCurrentHp()}:alive={unit.IsAlive()}:coord={unit.GetAnchorCoord()}"
                )
        );
        return
            $"phase={state.phase},tu={state.timeline?.current_tu ?? -1},active={state.active_unit_id},modal={runtime.GetActiveModalId()},units=[{units}]";
    }

    private static string DescribePlayerMetrics(GameRuntimeFacade runtime)
    {
        BattleMetricsState metrics = runtime?.GetBattleRuntime()?.GetBattleMetricsTyped();
        if (metrics == null)
            return "metrics=null";
        List<BattleMetricEntry> entries = metrics
            .Units.Values.Where(candidate =>
                candidate != null
                && string.Equals(
                    candidate.FactionId,
                    runtime.GetPlayerFactionId(),
                    StringComparison.Ordinal
                )
            )
            .OrderBy(candidate => candidate.UnitId, StringComparer.Ordinal)
            .ToList();
        if (entries.Count == 0)
            return "player_metrics=missing";
        return string.Join(
            " | ",
            entries.Select(entry =>
                $"{entry.UnitId}:actions=[{FormatCounts(entry.ActionCounts)}],attempts=[{FormatCounts(entry.SkillAttemptCounts)}],success=[{FormatCounts(entry.SkillSuccessCounts)}],damage={entry.TotalDamageDone},taken={entry.TotalDamageTaken},kills={entry.KillCount},deaths={entry.DeathCount}"
            )
        );
    }

    private static string DescribeRecentBattleLogs(BattleState state)
    {
        if (state?.log_entries == null || state.log_entries.Count == 0)
            return "none";
        int start = Math.Max(state.log_entries.Count - 16, 0);
        return string.Join(
            " | ",
            Enumerable
                .Range(start, state.log_entries.Count - start)
                .Select(index => state.log_entries[index])
        );
    }

    private static string FormatCounts(IReadOnlyDictionary<string, int> counts)
    {
        if (counts == null || counts.Count == 0)
            return "";
        return string.Join(
            ",",
            counts
                .OrderBy(entry => entry.Key, StringComparer.Ordinal)
                .Select(entry => $"{entry.Key}:{entry.Value}")
        );
    }

    private static int ManhattanDistance(Vector2I left, Vector2I right) =>
        Math.Abs(left.X - right.X) + Math.Abs(left.Y - right.Y);

    private static int DistanceBetweenCoordAndUnit(Vector2I coord, BattleUnitState unit)
    {
        IReadOnlyList<Vector2I> occupiedCoords = unit?.GetOccupiedCoordsTyped();
        if (occupiedCoords == null || occupiedCoords.Count == 0)
            return unit != null ? ManhattanDistance(coord, unit.GetAnchorCoord()) : int.MaxValue;
        return occupiedCoords.Min(occupiedCoord => ManhattanDistance(coord, occupiedCoord));
    }

    private static int DistanceBetweenUnitAndUnit(
        BattleUnitState first,
        BattleUnitState second
    )
    {
        IReadOnlyList<Vector2I> firstCoords = first?.GetOccupiedCoordsTyped();
        if (firstCoords == null || firstCoords.Count == 0)
            return DistanceBetweenCoordAndUnit(first?.GetAnchorCoord() ?? Vector2I.Zero, second);
        return firstCoords.Min(coord => DistanceBetweenCoordAndUnit(coord, second));
    }

    private static bool HasTerminalDecision(BattleState state) =>
        state != null
        && (
            state.FinalDecision != null
            || state.PhaseKind == BattlePhaseKind.BattleEnded
        );

    private static Key KeyForDirection(Vector2I direction)
    {
        if (direction == Vector2I.Left)
            return Key.Left;
        if (direction == Vector2I.Right)
            return Key.Right;
        if (direction == Vector2I.Up)
            return Key.Up;
        if (direction == Vector2I.Down)
            return Key.Down;
        throw new InvalidOperationException(
            $"Battle input requested a non-cardinal direction: {direction}."
        );
    }
}
