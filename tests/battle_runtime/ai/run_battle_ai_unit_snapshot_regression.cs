using System.Collections.Generic;
using Godot;

public partial class run_battle_ai_unit_snapshot_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        TestSnapshotCopiesUnitStateIntoTypedCollections();
        TestSnapshotPlainPayloadIsBoundaryOnly();
        RequestTestExit(_test.Finish("Battle AI unit snapshot regression"));
    }

    private void TestSnapshotCopiesUnitStateIntoTypedCollections()
    {
        BattleUnitState unit = BuildUnit();
        unit.SetFacing(BattleFacing.North);
        BattleAiUnitSnapshot snapshot = BattleAiUnitSnapshot.FromUnit(unit);

        _test.True(snapshot != null, "FromUnit 应创建 snapshot。");
        if (snapshot == null)
            return;

        _test.Eq(snapshot.unit_id, new StringName("snapshot_actor"), "unit_id 应复制。");
        _test.Eq(snapshot.occupied_coords.Count, 2, "occupied coords 应复制为 C# List。");
        _test.Eq(snapshot.known_active_skill_ids.Count, 1, "known skill ids 应复制为 C# List。");
        _test.Eq(snapshot.known_skill_level_map[new StringName("fireball")], 4, "skill level 应复制为 int map。");
        _test.Eq(snapshot.cooldowns[new StringName("fireball")], 2, "cooldown 应复制为 int map。");
        _test.True(snapshot.ai_blackboard.madness_target_any_team, "blackboard bool 应复制。");
        _test.True(snapshot.ai_blackboard.protected_ally, "protected ally bool 应复制。");
        _test.Eq(snapshot.SummonState.SourceUnitId, new StringName("summoner"), "summon source 应复制。");
        _test.True(snapshot.status_ids.Contains(new StringName("burning")), "status id 应复制到 typed list。");

        BattleUnitGeometrySnapshot geometry =
            unit.CaptureGeometryForMutationSnapshotExact();
        Vector2IList mutatedOccupied =
            new(geometry.OccupiedCoords)
            {
                new Vector2I(9, 9),
            };
        unit.RestoreGeometryForMutationSnapshotExact(
            BattleUnitGeometrySnapshot.Present(
                geometry.AnchorCoord,
                geometry.BodySize,
                geometry.BodySizeCategory,
                geometry.FootprintSize,
                mutatedOccupied
            )
        );
        unit.AddKnownActiveSkill("icebolt");
        unit.SetKnownSkillLevelTyped("fireball", 1);
        unit.SetCooldownTyped("fireball", 7);
        unit.ai_blackboard.protected_ally = false;
        unit.SummonState.SourceUnitId = "changed_source";
        _test.Eq(snapshot.SummonState.SourceUnitId, new StringName("summoner"), "AI unit snapshot 召唤身份与真实owner隔离。");
        unit.SetFacing(BattleFacing.East);
        _test.Eq(snapshot.Facing, BattleFacing.North, "AI快照面向与运行时写入隔离。");

        _test.Eq(snapshot.occupied_coords.Count, 2, "snapshot occupied coords 不应引用原 unit array。");
        _test.Eq(snapshot.known_active_skill_ids.Count, 1, "snapshot skill ids 不应引用原 unit array。");
        _test.Eq(snapshot.known_skill_level_map[new StringName("fireball")], 4, "snapshot skill level map 不应引用原 unit dictionary。");
        _test.Eq(snapshot.cooldowns[new StringName("fireball")], 2, "snapshot cooldown map 不应引用原 unit dictionary。");
        _test.True(snapshot.ai_blackboard.protected_ally, "snapshot blackboard 不应引用原 unit blackboard。");
    }

    private void TestSnapshotPlainPayloadIsBoundaryOnly()
    {
        BattleAiUnitSnapshot snapshot = BattleAiUnitSnapshot.FromUnit(BuildUnit());
        IReadOnlyDictionary<string, object> payload = snapshot?.BuildPayloadPlain();

        _test.True(payload != null, "BuildPayloadPlain 应生成纯 CLR payload。");
        if (payload == null)
            return;

        _test.Eq((StringName)payload["unit_id"], new StringName("snapshot_actor"), "payload unit_id 应保留。");
        _test.Eq(((IReadOnlyList<Vector2I>)payload["occupied_coords"]).Count, 2, "payload occupied_coords 应保留 typed list。");
        _test.Eq(
            ((IReadOnlyDictionary<StringName, int>)payload["known_skill_level_map"])["fireball"],
            4,
            "payload skill level map 应保留 typed map。"
        );
        _test.False(
            payload.ContainsKey("known_skill_lock_hit_bonus_map"),
            "AI unit snapshot 仍只投影 active skill 与 level，不应扩展 lock-hit 边界。"
        );
        _test.Eq(
            ((IReadOnlyDictionary<StringName, int>)payload["cooldowns"])["fireball"],
            2,
            "payload cooldown map 应保留 typed map。"
        );

        IReadOnlyDictionary<string, object> blackboard =
            (IReadOnlyDictionary<string, object>)payload["ai_blackboard"];
        _test.True((bool)blackboard["madness_target_any_team"], "payload blackboard 应保留 madness flag。");
        _test.True((bool)blackboard["protected_ally"], "payload blackboard 应保留 protected flag。");
        _test.False(blackboard.ContainsKey("summon_source_unit_id"), "AI 记忆边界不再持有召唤来源。");
        var summon = (IReadOnlyDictionary<string, object>)payload["summon_state"];
        _test.Eq((string)summon["source_unit_id"], "summoner", "payload 独立召唤账本应保留来源。");
    }

    private static BattleUnitState BuildUnit()
    {
        var unit = new BattleUnitState
        {
            unit_id = "snapshot_actor",
            display_name = "Snapshot Actor",
            faction_id = "hostile",
        }.WithCombatResourcesForTest(
            hp: 17,
            mp: 11,
            stamina: 9,
            aura: 1,
            ap: 2,
            movePoints: 3,
            isAlive: true
        );
        unit.RestoreGeometryForMutationSnapshotExact(
            BattleUnitGeometrySnapshot.Present(
                new Vector2I(2, 3),
                BattleUnitState.BodySizeMedium,
                new StringName("medium"),
                new Vector2I(2, 1),
                new Vector2IList
                {
                    new Vector2I(2, 3),
                    new Vector2I(3, 3),
                }
            )
        );
        unit.AddKnownActiveSkill("fireball");
        unit.SetKnownSkillLevelTyped("fireball", 4);
        unit.SetKnownSkillLockHitBonusTyped("fireball", 6);
        unit.SetCooldownTyped("fireball", 2);
        unit.ai_blackboard.madness_target_any_team = true;
        unit.ai_blackboard.protected_ally = true;
        unit.SummonState.SourceUnitId = "summoner";
        unit.SetStatusEffect(
            new BattleStatusEffectState
            {
                status_id = "burning",
                source_unit_id = "snapshot_actor",
                stacks = 1,
            }
        );
        return unit;
    }

}
