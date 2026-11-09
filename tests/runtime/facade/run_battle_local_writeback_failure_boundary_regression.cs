using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_battle_local_writeback_failure_boundary_regression
    : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        AssertConflictFailureKeepsProjectionSchema();
        RequestTestExit(_test.Finish("Battle-local writeback failure boundary regression"));
    }

    private void AssertConflictFailureKeepsProjectionSchema()
    {
        StringName mainHand = EquipmentRules.ToStringName(EquipmentSlotKind.MainHand);
        EquipmentInstanceState equippedInstance = EquipmentInstanceState.CreateInstance(
            "iron_sword",
            "eq_writeback_conflict"
        );
        PartyMemberState member = new()
        {
            member_id = "hero",
            equipment_state = new EquipmentState(),
            progression = new UnitProgress { unit_id = "hero" },
        };
        _test.True(
            member.equipment_state.SetEquippedEntry(
                mainHand,
                "iron_sword",
                new[] { mainHand },
                equippedInstance
            ),
            "回归前置：成员应持有测试装备实例。"
        );

        PartyState partyState = new();
        partyState.SetMemberState(member);
        WarehouseState backpack = new();
        backpack.AddEquipmentInstance(equippedInstance.DuplicateState());
        BattleState battleState = new();
        battleState.SetPartyBackpackView(backpack);
        var hero = BattleTestFixture.BuildUnit("battle_hero", "player", Vector2I.Zero);
        hero.source_member_id = "hero";
        hero.PersistentHpMaxPenalty = 10;
        hero.SetEquipmentView(member.equipment_state);
        battleState.SetUnit(hero);
        battleState.ally_unit_ids.Add(hero.unit_id);
        var port = new CapturePort();

        using GameRuntimeBattleWritebackService service = new();
        service.Setup(port);
        try
        {
            GameRuntimeBattleWritebackService.BattleLocalWritebackResult result =
                service.CommitBattleLocalViewsToPartyStateTyped(battleState, partyState);

            _test.False(result.Ok, "背包与装备槽共享 instance_id 时写回应失败。");
            _test.Eq(member.progression.PersistentHpMaxPenalty, 0, "候选写回失败不得泄漏战斗余痕到正式成员。");
            _test.True(port.Candidate == null, "失败不得发布含余痕的候选队伍。");
            _test.Eq(
                result.ErrorCode,
                "battle_local_writeback_instance_conflict",
                "typed failure 应保留原有错误码。"
            );
            _test.False(
                (object)result.Details is GDictionary,
                "typed failure details 应保持 plain managed graph。"
            );
            _test.Eq(
                ReadPlainString(result.Details, "instance_id"),
                "eq_writeback_conflict",
                "plain details 应保留冲突实例。"
            );
            _test.Eq(
                ReadPlainString(result.Details, "owner"),
                "equipment:hero:main_hand",
                "plain details 应保留当前 owner。"
            );
            _test.Eq(
                ReadPlainString(result.Details, "previous_owner"),
                "backpack",
                "plain details 应保留先前 owner。"
            );

            LifecycleAuditSnapshot baseline = LifecycleAuditRegistry.Shared.CaptureSnapshot();
            using (
                GodotProjectionLease<GDictionary> lease =
                    GameRuntimeBattleWritebackProjection.ProjectLease(result)
            )
            {
                GDictionary payload = lease.Value;
                _test.False(payload["ok"].AsBool(), "投影 schema 应保留 ok=false。");
                _test.Eq(
                    payload["error_code"].AsString(),
                    "battle_local_writeback_instance_conflict",
                    "投影 schema 应保留错误码。"
                );
                using GDictionary details = payload["details"].AsGodotDictionary();
                _test.Eq(
                    details["instance_id"].AsString(),
                    "eq_writeback_conflict",
                    "投影 details 应保留冲突实例。"
                );
                _test.Eq(
                    LifecycleAuditRegistry.Shared.CaptureSnapshot().ActiveLeaseCount,
                    baseline.ActiveLeaseCount + 1,
                    "writeback failure 投影应只登记当前 root lease。"
                );
            }

            LifecycleAuditSnapshot drained = LifecycleAuditRegistry.Shared.CaptureSnapshot();
            _test.Eq(
                drained.ActiveLeaseCount,
                baseline.ActiveLeaseCount,
                "writeback failure 投影关闭后 lease 应回基线。"
            );
            _test.Eq(
                drained.ActiveOwnerCount,
                baseline.ActiveOwnerCount,
                "writeback failure 投影关闭后 owner 应回基线。"
            );
            battleState.SetPartyBackpackView(new WarehouseState());
            var retry = service.CommitBattleLocalViewsToPartyStateTyped(battleState, partyState);
            _test.True(retry.Ok, "修正冲突后应能重试写回。");
            _test.Eq(port.Candidate?.GetMemberState("hero")?.progression.PersistentHpMaxPenalty ?? -1, 10,
                "正式写回应发布一次非叠加余痕。");
            var repeated = service.CommitBattleLocalViewsToPartyStateTyped(battleState, port.Candidate);
            _test.True(repeated.Ok, "重复写回应保持幂等。");
            _test.Eq(port.Candidate?.GetMemberState("hero")?.progression.PersistentHpMaxPenalty ?? -1, 10,
                "重复战斗写回不能把10点余痕累加成20。");
            hero.PersistentHpMaxPenalty = 0;
            var ordinaryBattle = service.CommitBattleLocalViewsToPartyStateTyped(battleState, port.Candidate);
            _test.True(ordinaryBattle.Ok, "普通战斗写回应成功。");
            _test.Eq(port.Candidate?.GetMemberState("hero")?.progression.PersistentHpMaxPenalty ?? -1, 10,
                "普通战斗单位没有新余痕也不能清除已有正式余痕。");
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(battleState);
        }
    }

    private sealed class CapturePort : IGameRuntimeBattleWritebackPort
    {
        internal PartyState Candidate;
        public void ApplyBattleLocalPartyState(PartyState candidateParty) => Candidate = candidateParty;
        public void ReportBattleLocalWritebackInvariantFailure(string statusMessage, string contextJson) { }
    }

    private static string ReadPlainString(
        System.Collections.Generic.IReadOnlyDictionary<string, object> source,
        string key
    ) =>
        source != null && source.TryGetValue(key, out object value)
            ? value?.ToString() ?? ""
            : "";
}
