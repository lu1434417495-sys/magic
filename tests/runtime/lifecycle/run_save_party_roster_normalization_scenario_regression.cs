using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_save_party_roster_normalization_scenario_regression
    : LifecycleTestSceneTree
{
    private const string TestWorldConfig = "test";

    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        try
        {
            TestDecodeNormalizesDamagedRosterWithoutDiscardingLivingMainCharacter();
            TestDecodeRefusesDuplicateRosterMemberIdsBeforeNormalization();
        }
        catch (Exception exception)
        {
            _test.Fail($"Save party roster normalization scenario: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Save party roster normalization scenario regression"));
        }
    }

    private void TestDecodeNormalizesDamagedRosterWithoutDiscardingLivingMainCharacter()
    {
        GameSession session = CreateIsolatedSession(out string ownedDirectory);
        try
        {
            Error createError = (Error)session.CreateNewSave(TestWorldConfig);
            _test.Eq(createError, Error.Ok, "测试存档应能先通过正式新档创建链建立。 ");
            if (createError != Error.Ok)
                return;

            Dictionary<string, object> payload = BuildPlainPayload(session);
            Dictionary<string, object> partyPayload = RequireDictionary(payload, "party_state");
            Dictionary<string, object> memberPayloads = RequireDictionary(partyPayload, "member_states");
            Dictionary<string, object> template = FindAnyMemberPayload(memberPayloads);
            if (template.Count == 0)
            {
                _test.Fail("正式新档 payload 应包含至少一个成员，才能覆盖 roster 正规化。 ");
                return;
            }

            string mainMemberId = session.GetPartyState().main_character_member_id.ToString();
            memberPayloads.Clear();
            memberPayloads[mainMemberId] = CloneMember(template, mainMemberId, isDead: false);
            memberPayloads["one"] = CloneMember(template, "one", isDead: false);
            memberPayloads["two"] = CloneMember(template, "two", isDead: false);
            memberPayloads["three"] = CloneMember(template, "three", isDead: false);
            memberPayloads["four"] = CloneMember(template, "four", isDead: false);
            memberPayloads["reserve"] = CloneMember(template, "reserve", isDead: false);
            memberPayloads["fallen"] = CloneMember(template, "fallen", isDead: true);

            partyPayload["main_character_member_id"] = mainMemberId;
            partyPayload["leader_member_id"] = "fallen";
            partyPayload["active_member_ids"] = StringList("one", "fallen", "two", "three", "four");
            partyPayload["reserve_member_ids"] = StringList("reserve");

            bool decoded = session._save_serializer.TryDecodePayload(
                payload,
                session.GetWorldGenerationId(),
                session.CaptureActiveSaveMetaPlain(),
                out SaveDecodeResult result
            );

            _test.True(decoded,
                $"结构完整但 roster 损坏的存档应经正式 decode 正规化，而非拒绝。 reason={result.RejectionReason}");
            _test.Eq(result.Error, (int)Error.Ok, "成功正规化后的 save decode 应返回 Ok。 ");
            if (!decoded)
                return;

            PartyState restored = result.PartyState;
            _test.Eq(restored.active_member_ids.Count, PartyRosterRules.MaxActiveMemberCount,
                "正规化应保持正式上阵人数上限。 ");
            _test.True(restored.active_member_ids.Contains(mainMemberId),
                "存活主角即使未出现在输入 roster，也必须恢复到 active roster。 ");
            _test.False(restored.active_member_ids.Contains("fallen"),
                "死亡成员不能在正规化后的 active roster 中。 ");
            _test.False(restored.reserve_member_ids.Contains("fallen"),
                "死亡成员不能在正规化后的 reserve roster 中。 ");
            _test.True(restored.reserve_member_ids.Contains("four"),
                "主角进入满员 active roster 时，原 active 尾部成员应被保留为 reserve。 ");
            _test.True(restored.reserve_member_ids.Contains("reserve"),
                "原本有效 reserve 成员应穿过 save decode 保留。 ");
            _test.Eq(restored.leader_member_id, new StringName("one"),
                "失效的死亡队长应改为正规化后 active roster 的首个成员。 ");
            _test.Eq(restored.main_character_member_id, new StringName(mainMemberId),
                "主角身份应在 roster 正规化后保持。 ");

            _test.Eq((Error)session.SetPartyState(restored), Error.Ok,
                "正式 GameSession 应接纳已正规化的 PartyState。 ");
            _test.Eq((Error)session.CommitRuntimeState("roster_normalization_acceptance"), Error.Ok,
                "接纳的 roster 应通过正式保存提交。 ");
            string saveId = session.GetActiveSaveId();
            session.UnloadActiveWorld();
            _test.Eq((Error)session.LoadSave(saveId), Error.Ok,
                "已正规化 roster 应能从隔离磁盘存档重新载入。 ");
            AssertNormalizedRoster(session.GetPartyState(), "重新载入后", mainMemberId);
        }
        finally
        {
            CleanupSession(session, ownedDirectory);
        }
    }

    private void TestDecodeRefusesDuplicateRosterMemberIdsBeforeNormalization()
    {
        GameSession session = CreateIsolatedSession(out string ownedDirectory);
        try
        {
            Error createError = (Error)session.CreateNewSave(TestWorldConfig);
            _test.Eq(createError, Error.Ok, "拒绝路径也应从正式新档 payload 开始。 ");
            if (createError != Error.Ok)
                return;

            Dictionary<string, object> payload = BuildPlainPayload(session);
            Dictionary<string, object> partyPayload = RequireDictionary(payload, "party_state");
            string mainMemberId = session.GetPartyState().main_character_member_id.ToString();
            partyPayload["active_member_ids"] = StringList(mainMemberId, mainMemberId);

            bool decoded = session._save_serializer.TryDecodePayload(
                payload,
                session.GetWorldGenerationId(),
                session.CaptureActiveSaveMetaPlain(),
                out SaveDecodeResult result
            );

            _test.False(decoded, "重复 active_member_ids 必须在 roster 正规化前被拒绝。 ");
            _test.Eq(result.Error, (int)Error.InvalidData, "重复 roster id 应返回 InvalidData。 ");
            _test.True(result.RejectionReason.Contains("active_member_ids: not a unique string-name array"),
                $"拒绝原因应定位到 active_member_ids 唯一性。 actual={result.RejectionReason}");
        }
        finally
        {
            CleanupSession(session, ownedDirectory);
        }
    }

    private void AssertNormalizedRoster(PartyState restored, string phase, string mainMemberId)
    {
        _test.Eq(restored.active_member_ids.Count, PartyRosterRules.MaxActiveMemberCount,
            $"{phase} roster 应保持正式上阵人数上限。 ");
        _test.True(restored.active_member_ids.Contains(mainMemberId),
            $"{phase} roster 应保留存活主角。 ");
        _test.False(restored.active_member_ids.Contains("fallen"),
            $"{phase} roster 不应恢复死亡 active 成员。 ");
        _test.True(restored.reserve_member_ids.Contains("four"),
            $"{phase} roster 应保留为主角让位而降级的成员。 ");
        _test.Eq(restored.leader_member_id, new StringName("one"),
            $"{phase} roster 应保留重新选出的有效队长。 ");
    }

    private static GameSession CreateIsolatedSession(out string ownedDirectory)
    {
        GameSessionPersistenceOptions options =
            GameSessionTestFactory.CreateAbsoluteTempPersistenceOptions(
                "save-party-roster-normalization",
                out ownedDirectory
            );
        if (Engine.GetMainLoop() is not SceneTree tree)
            throw new InvalidOperationException("A running SceneTree is required for the isolated save session.");
        return GameSessionTestFactory.CreateBorrowingProcessSnapshot(tree, options);
    }

    private static Dictionary<string, object> BuildPlainPayload(GameSession session)
    {
        using GodotProjectionLease<GDictionary> payloadLease = session._save_serializer.BuildSavePayloadLease(
            session.GetActiveSaveId(),
            session.GetWorldGenerationId(),
            session.CaptureActiveSaveMetaPlain(),
            session.CaptureWorldDataPlain(),
            session.GetPlayerCoord(),
            session.GetPlayerFactionId(),
            session.GetPartyState(),
            (int)Time.GetUnixTimeFromSystem()
        );
        return RuntimePlainPayload.RestoreSaveDictionary(
            payloadLease.Value,
            "save-party-roster-normalization.payload"
        );
    }

    private static Dictionary<string, object> FindAnyMemberPayload(
        IReadOnlyDictionary<string, object> memberPayloads
    )
    {
        foreach (object value in memberPayloads.Values)
        {
            if (value is Dictionary<string, object> member)
                return CloneDictionary(member);
        }
        return new Dictionary<string, object>(StringComparer.Ordinal);
    }

    private static Dictionary<string, object> CloneMember(
        IReadOnlyDictionary<string, object> template,
        string memberId,
        bool isDead
    )
    {
        Dictionary<string, object> member = CloneDictionary(template);
        member["member_id"] = memberId;
        Dictionary<string, object> progression = RequireDictionary(member, "progression");
        progression["unit_id"] = memberId;
        bool preservesAuthoredIdentity = string.Equals(
            ReadString(template, "member_id"),
            memberId,
            StringComparison.Ordinal
        );
        if (!preservesAuthoredIdentity)
            member["display_name"] = memberId;
        member["current_hp"] = isDead ? 0 : 1;
        member["is_dead"] = isDead;
        if (!preservesAuthoredIdentity)
            member["equipment_state"] = EmptyEquipmentState();
        return member;
    }

    private static string ReadString(IReadOnlyDictionary<string, object> values, string key)
    {
        return values != null && values.TryGetValue(key, out object value) && value is string text
            ? text
            : "";
    }

    private static Dictionary<string, object> EmptyEquipmentState()
    {
        using GDictionary projection = new EquipmentState().ToDictionary();
        return RuntimePlainPayload.RestoreSaveDictionary(
            projection,
            "save-party-roster-normalization.empty-equipment"
        );
    }

    private static Dictionary<string, object> RequireDictionary(
        IReadOnlyDictionary<string, object> values,
        string key
    )
    {
        if (values != null && values.TryGetValue(key, out object value)
            && value is Dictionary<string, object> dictionary)
        {
            return dictionary;
        }
        throw new InvalidOperationException($"Expected plain dictionary at '{key}'.");
    }

    private static List<object> StringList(params string[] values)
    {
        var result = new List<object>();
        foreach (string value in values)
            result.Add(value);
        return result;
    }

    private static Dictionary<string, object> CloneDictionary(IReadOnlyDictionary<string, object> source)
    {
        var copy = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, object> entry in source)
            copy[entry.Key] = CloneValue(entry.Value);
        return copy;
    }

    private static object CloneValue(object value)
    {
        if (value is Dictionary<string, object> dictionary)
            return CloneDictionary(dictionary);
        if (value is List<object> list)
        {
            var copy = new List<object>();
            foreach (object entry in list)
                copy.Add(CloneValue(entry));
            return copy;
        }
        return value;
    }

    private static void CleanupSession(GameSession session, string ownedDirectory)
    {
        try
        {
            if (session != null)
            {
                session.ClearPersistedGame();
                session.Dispose();
            }
        }
        finally
        {
            GameSessionTestFactory.DeleteAbsoluteTempPersistenceDirectory(
                "save-party-roster-normalization",
                ownedDirectory
            );
        }
    }
}
