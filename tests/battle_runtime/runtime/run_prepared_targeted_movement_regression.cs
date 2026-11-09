using System;
using System.Linq;
using Godot;

public partial class run_prepared_targeted_movement_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try { RecipientsAndMovement(); NoRecipientGate(); SkipTurnPreservesPendingGrant(); PendingCastBlocksMovement(); TargetDeathAndExpiry(); SourceLoss(); SourceReanchor(); FlagDowngrade(); RegrantDoesNotResetQuota(); TerrainStopsMovement(); ScopedOpportunityImmunity(); BonusStepCompletion(); }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Prepared targeted movement regression"));
    }

    private void RecipientsAndMovement()
    {
        using var f = new Fixture(8);
        int nonce = f.State.attack_roll_nonce;
        int ap = f.Captain.GetCurrentAp();
        var usage = f.State.CaptureEquipmentPeriodUses().ToArray();
        var command = f.Skill("equipment_pirate_boarding_command");
        var preview = f.Runtime.PreviewCommand(command);
        _test.True(preview.allowed, "有合法目标时号令可预览。");
        _test.Eq(f.State.attack_roll_nonce, nonce, "号令预览不消耗随机数。");
        _test.Eq(f.Captain.GetCurrentAp(), ap, "号令预览不扣 AP。");
        _test.True(usage.SequenceEqual(f.State.CaptureEquipmentPeriodUses()), "号令预览不改次数账本。");
        _test.False(HasPreparation(f, f.Captain), "预览不发放准备。");
        BattleTestFixture.DisposeBattlePreview(preview);
        using (var batch = f.Runtime.IssueCommand(command)) { }
        BattleTestFixture.DisposeBattleCommand(command);
        _test.True(HasPreparation(f, f.Captain), "船长本人应收到准备。");
        _test.True(HasPreparation(f, f.A), "最近友军应收到准备。");
        if (BattlePreparedMovementRules.TryGetPreparation(f.State, f.A, out var preparation))
        {
            _test.Eq(preparation.TargetUnitId, f.Target.unit_id, "准备记录所选敌人。");
            _test.Eq(preparation.ExpiresAtTu, 180, "准备于发放后 180 TU 到期。");
            _test.Eq(preparation.GroupId, new StringName("boarding_step"), "替换和使用额度共用正式组。");
        }
        _test.True(HasPreparation(f, f.B), "第二位友军应收到准备。");
        _test.True(HasPreparation(f, f.C), "第三位友军应收到准备。");
        _test.False(HasPreparation(f, f.D), "第四位其他友军不应收到准备。");
        _test.Eq(f.State.active_unit_id, f.Captain.unit_id, "给队友发放不能中断当前行动者。");
        f.Activate(f.A);
        f.A.SetCurrentMovePoints(0);
        f.A.MarkActionTakenThisTurnTyped();
        int beforeAp = f.A.GetCurrentAp();
        var move = f.Move(f.A, new Vector2I(5, 3));
        int moveNonce = f.State.attack_roll_nonce;
        var moveUsage = f.State.CaptureEquipmentPeriodUses().ToArray();
        _test.True(f.Runtime.PreviewCommand(move).allowed, "零普通移动点仍可直线接近目标。");
        _test.True(HasPreparation(f, f.A), "移动预览不消费准备。");
        _test.Eq(f.State.attack_roll_nonce, moveNonce, "移动预览不消费随机数。");
        _test.True(moveUsage.SequenceEqual(f.State.CaptureEquipmentPeriodUses()), "移动预览不修改装备账本。");
        _test.False(f.Runtime.PreviewCommand(f.Move(f.A, new Vector2I(2, 3))).allowed, "不能朝远离目标的方向移动。");
        using (var batch = f.Runtime.IssueCommand(move)) { }
        _test.Eq(f.A.GetAnchorCoord(), new Vector2I(5, 3), "接舷应沿直线向目标移动两格。");
        _test.Eq(f.A.GetCurrentAp(), beforeAp, "接舷不消耗 AP。");
        _test.Eq(f.A.GetCurrentMovePoints(), 0, "接舷不消耗普通移动点。");
        _test.True(f.A.IsNormalMovementLockedThisTurnTyped(), "接舷保留已有普通移动锁。");
        _test.False(HasPreparation(f, f.A), "接受接舷后准备已消费。");
        BattleTestFixture.DisposeBattleCommand(move);
    }

    private void NoRecipientGate()
    {
        using (var f = new Fixture(8))
        {
            foreach (var actor in new[] { f.Captain, f.A, f.B, f.C, f.D })
                actor.SetStatusEffect(new BattleStatusEffectState { status_id = "rooted", stacks = 1, duration = 120 });
            var command = f.Skill("equipment_pirate_boarding_command");
            int ap = f.Captain.GetCurrentAp();
            var usage = f.State.CaptureEquipmentPeriodUses().ToArray();
            _test.False(f.Runtime.PreviewCommand(command).allowed, "无合法受益者时号令预览拒绝。");
            using (var batch = f.Runtime.IssueCommand(command)) { }
            _test.Eq(f.Captain.GetCurrentAp(), ap, "拒绝的号令不扣 AP。");
            _test.True(usage.SequenceEqual(f.State.CaptureEquipmentPeriodUses()), "拒绝的号令不扣次数或冷却。");
            BattleTestFixture.DisposeBattleCommand(command);
        }
        using (var f = new Fixture(10))
        {
            foreach (var actor in new[] { f.Captain, f.A, f.B, f.C, f.D })
                actor.SetStatusEffect(new BattleStatusEffectState { status_id = "rooted", stacks = 1, duration = 120 });
            var command = f.Skill("equipment_pirate_black_flag");
            _test.True(f.Runtime.PreviewCommand(command).allowed, "无合法受益者时升旗仍可开启领域。");
            using (var batch = f.Runtime.IssueCommand(command)) { }
            _test.True(f.Captain.HasStatusEffect("pirate_black_flag"), "零受益者升旗仍实际开启领域。");
            BattleTestFixture.DisposeBattleCommand(command);
        }
    }

    private void SkipTurnPreservesPendingGrant()
    {
        using (var f = new Fixture(8))
        {
            f.Grant("equipment_pirate_boarding_command");
            f.A.SetStatusEffect(new BattleStatusEffectState { status_id = "stunned", stacks = 1, duration = 60, skip_turn = true });
            _test.True(BattleStatusSemanticTable.HasSkipTurnControl(f.A), "夹具应具有正式控制跳过状态。");
            // The timeline starts then ends a skipped turn without accepting an activation.
            f.Runtime.OnEquipmentActivationStarted(f.A);
            f.Runtime.OnEquipmentActivationEnded(f.A);
            _test.True(HasPreparation(f, f.A), "控制跳过未接受正常行动，未绑定准备应保留。");
            f.A.EraseStatusEffect("stunned");
            f.Activate(f.A);
            _test.True(f.Runtime.PreviewCommand(f.Move(f.A, new Vector2I(5, 3))).allowed,
                "到期前下次真正接受行动仍可接舷。");
        }
        using (var f = new Fixture(8))
        {
            f.Grant("equipment_pirate_boarding_command");
            f.Activate(f.A);
            _test.True(HasPreparation(f, f.A), "已接受行动绑定准备。");
            f.Runtime.OnEquipmentActivationEnded(f.A);
            _test.False(HasPreparation(f, f.A), "已接受行动结束时未使用准备应清除。");
        }
    }

    private void PendingCastBlocksMovement()
    {
        using var f = new Fixture(8);
        f.Grant("equipment_pirate_boarding_command"); f.Activate(f.A);
        var pending = new BattlePendingCastState
        {
            SourceUnitId = f.A.unit_id, SkillId = "test_casting_skill", TargetMode = BattleTargetMode.Ground,
            BindingMode = PendingCastBindingModeKind.GroundBind, StartedCoord = f.A.GetAnchorCoord(),
            StartedTu = f.State.timeline.current_tu, BaseCastingTimeTu = 10, RemainingCastProgress = 1000,
            LastMaintenanceCheckpointHp = f.A.GetCurrentHp(), CastSequence = f.State.AllocateCastSequence(),
        };
        pending.SetTargetCoords(new[] { f.A.GetAnchorCoord() });
        f.A.SetPendingCast(pending); f.A.SetCurrentAp(0);
        var start = f.A.GetAnchorCoord();
        var command = f.Move(f.A, new Vector2I(5, 3));
        _test.False(f.Runtime.PreviewCommand(command).allowed, "读条期间不得预览接舷移动。");
        using (var batch = f.Runtime.IssueCommand(command)) { }
        _test.Eq(f.A.GetAnchorCoord(), start, "读条期间拒绝的命令不移动单位。");
        _test.Eq(f.A.GetCurrentAp(), 0, "拒绝的命令不修改 AP。");
        _test.True(HasPreparation(f, f.A), "拒绝的命令不消费准备。");
        _test.True(f.A.HasPendingCast(), "拒绝的命令不打断读条。");
        f.A.ClearPendingCast();
        f.Runtime.OnEquipmentActivationEnded(f.A);
        _test.False(HasPreparation(f, f.A), "读条所在的已接受行动结束后清除准备。");
        BattleTestFixture.DisposeBattleCommand(command);
    }

    private void TargetDeathAndExpiry()
    {
        using (var f = new Fixture(8))
        {
            f.Grant("equipment_pirate_boarding_command");
            _test.True(HasPreparation(f, f.A), "号令应先发放准备。");
            f.Target.SetCurrentHp(0);
            f.Activate(f.A);
            _test.False(f.Runtime.PreviewCommand(f.Move(f.A, new Vector2I(4, 3))).allowed, "目标死亡后不能接舷。");
        }
        using (var f = new Fixture(8))
        {
            f.Grant("equipment_pirate_boarding_command");
            f.State.timeline.current_tu = 180;
            f.Activate(f.A);
            _test.False(f.Runtime.PreviewCommand(f.Move(f.A, new Vector2I(4, 3))).allowed, "180 TU 同刻准备已到期。");
        }
    }

    private void SourceLoss()
    {
        using (var f = new Fixture(8))
        {
            f.Grant("equipment_pirate_boarding_command");
            f.Captain.SetCurrentHp(0);
            f.Activate(f.A);
            _test.False(f.Runtime.PreviewCommand(f.Move(f.A, new Vector2I(4, 3))).allowed,
                "发令者死亡后不能使用准备。");
        }
        using (var f = new Fixture(8))
        {
            f.Grant("equipment_pirate_boarding_command");
            f.Captain.SetEquipmentView(new EquipmentState());
            f.Runtime._unit_factory.RefreshEquipmentProjection(f.Captain);
            f.Activate(f.A);
            _test.False(f.Runtime.PreviewCommand(f.Move(f.A, new Vector2I(4, 3))).allowed,
                "发令者低于八件后不能使用准备。");
        }
    }

    private void SourceReanchor()
    {
        using var f = new Fixture(8);
        f.Grant("equipment_pirate_boarding_command");
        f.ReplaceHeadWithTrinket();
        f.Activate(f.A);
        _test.True(f.Runtime.PreviewCommand(f.Move(f.A, new Vector2I(5, 3))).allowed,
            "仍有八件时更换阈值锚不得取消准备。");
        using (var batch = f.Runtime.IssueCommand(f.Move(f.A, new Vector2I(4, 3)))) { }
        _test.False(f.Runtime.PreviewCommand(f.Move(f.A, new Vector2I(5, 3))).allowed,
            "更换来源锚不能增加本次行动使用次数。");
    }

    private void FlagDowngrade()
    {
        using var f = new Fixture(10);
        f.Grant("equipment_pirate_black_flag");
        f.Activate(f.A);
        _test.True(f.Runtime.PreviewCommand(f.Move(f.A, new Vector2I(6, 3))).allowed, "有效黑帆将登船上限强化到三格。");
        f.Captain.EraseStatusEffect("pirate_black_flag");
        _test.False(f.Runtime.PreviewCommand(f.Move(f.A, new Vector2I(6, 3))).allowed, "黑帆失效后不能再走三格。");
        _test.True(f.Runtime.PreviewCommand(f.Move(f.A, new Vector2I(5, 3))).allowed, "八件仍有效时未用准备降回两格。");
    }

    private void RegrantDoesNotResetQuota()
    {
        using var f = new Fixture(10);
        f.Grant("equipment_pirate_boarding_command");
        f.Activate(f.A);
        _test.False(f.A.IsNormalMovementLockedThisTurnTyped(), "新行动开始时普通移动未锁定。");
        using (var batch = f.Runtime.IssueCommand(f.Move(f.A, new Vector2I(4, 3)))) { }
        _test.False(f.A.IsNormalMovementLockedThisTurnTyped(), "接舷本身不新增普通移动锁。");
        // Return the command owner to the captain without starting a second beneficiary activation.
        f.Activate(f.Captain);
        f.Grant("equipment_pirate_black_flag");
        f.State.active_unit_id = f.A.unit_id;
        f.State.PhaseKind = BattlePhaseKind.UnitActing;
        _test.False(f.Runtime.PreviewCommand(f.Move(f.A, new Vector2I(5, 3))).allowed,
            "同一正常行动重新发放不得重置已用额度。");
    }

    private void TerrainStopsMovement()
    {
        using var f = new Fixture(8);
        f.Grant("equipment_pirate_boarding_command"); f.Activate(f.A);
        f.State.GetCell(new Vector2I(4, 3)).timed_terrain_effects.Add(new BattleTerrainEffectState
        {
            field_instance_id = "boarding_tripwire", effect_id = "boarding_tripwire", effect_type = "terrain_effect",
            source_unit_id = f.Target.unit_id, target_team_filter = "enemy", remaining_tu = 120,
            terrain_contact_mode = "interrupt_movement_on_failed_save", terrain_remaining_effective_triggers = 1,
            terrain_requires_ground_contact = true, contact_save_dc = 99, contact_save_ability = "agility", contact_save_tag = "movement",
        });
        f.Runtime._terrain_effect_system.ConfigureMovementContactSaveRollOverridesForTests(new[] { 1 });
        using (var batch = f.Runtime.IssueCommand(f.Move(f.A, new Vector2I(5, 3)))) { }
        _test.Eq(f.A.GetAnchorCoord(), new Vector2I(4, 3), "危险地形中止接舷时保留实际第一步。");
        _test.False(f.Runtime.PreviewCommand(f.Move(f.A, new Vector2I(5, 3))).allowed,
            "地形中止后本行动额度仍已消费。");
    }

    private void ScopedOpportunityImmunity()
    {
        using var f = new Fixture(8);
        var threat = BattleTestFixture.BuildUnit("pirate_threat", "enemy", new Vector2I(2, 2), currentHp: 200);
        BonusStepRuntimeFixture.EnsureCombatAttributes(threat);
        threat.ApplyWeaponProjectionTyped(new WeaponProjection
        {
            weapon_profile_kind = "equipped", weapon_item_id = "pirate_test_spear", weapon_instance_id = "pirate_test_spear",
            weapon_profile_type_id = "spear", weapon_range_type = "melee", weapon_family = "spear",
            weapon_current_grip = "one_handed", weapon_attack_range = 2,
            weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 4, flat_bonus = 40 },
            weapon_two_handed_dice = new WeaponDice(), weapon_physical_damage_tag = "physical_pierce",
        });
        WeaponAbilityCommandTestSupport.PrimeBasicAttack(threat);
        f.State.SetUnit(threat); f.State.enemy_unit_ids.Add(threat.unit_id);
        f.Runtime.GetGridService().PlaceUnit(f.State, threat, new Vector2I(2, 2));
        f.Grant("equipment_pirate_boarding_command"); f.Activate(f.A);
        using (var batch = f.Runtime.IssueCommand(f.Move(f.A, new Vector2I(5, 3)))) { }
        _test.True(threat.EquipmentStealthState.OpportunityAvailable, "登船命令离开威胁圈不触发借机。");
        f.Runtime.GetGridService().MoveUnitForce(f.State, f.A, new Vector2I(3, 3));
        using var ordinary = new BattleEventBatch();
        BattleReactionRootTestHelper.ExecuteInReactionRoot(f.Runtime, ordinary, () =>
            f.Runtime._movement_service.MoveUnitAlongValidatedPathTyped(f.A,
                new[] { new Vector2I(3, 3), new Vector2I(4, 3) }, new Vector2I(4, 3), ordinary));
        _test.False(threat.EquipmentStealthState.OpportunityAvailable, "后续普通移动不继承登船免借机。");
    }

    private void BonusStepCompletion()
    {
        using (var f = new BonusStepRuntimeFixture())
        using (var pirate = new Fixture(8))
        {
            f.Hit();
            InstallCombinedPreparation(f, pirate);
            _test.Eq(f.State.PhaseKind, BattlePhaseKind.ChoosingBonusStep, "耗尽 AP 后旧撤步进入选择阶段。");
            using (var batch = f.Runtime.IssueCommand(new BattleCommand { CommandKind = BattleCommandKind.SkipBonusStep, unit_id = f.Actor.unit_id })) { }
            _test.Eq(f.State.PhaseKind, BattlePhaseKind.UnitActing, "自动收尾的旧撤步结束后，仍可使用准备移动。");
            _test.True(f.Runtime.PreviewCommand(new BattleCommand { CommandKind = BattleCommandKind.PreparedMove,
                unit_id = f.Actor.unit_id, target_coord = new Vector2I(6, 4) }).allowed,
                "零 AP 时仍应可预览已准备的登船步。");
        }
        using (var f = new BonusStepRuntimeFixture())
        using (var pirate = new Fixture(8))
        {
            f.Begin(2); f.Hit();
            InstallCombinedPreparation(f, pirate);
            using (var batch = f.Runtime.IssueCommand(new BattleCommand { CommandKind = BattleCommandKind.Wait, unit_id = f.Actor.unit_id })) { }
            _test.Eq(f.State.PhaseKind, BattlePhaseKind.ChoosingBonusStep, "主动等待先处理尚未选择的旧撤步。");
            _test.True(f.State.BonusStepEndRequestedByWait, "等待意图应保留到旧撤步结束。");
            var clone = BattleDetachedPreviewState.Create(f.State).State;
            _test.True(clone.BonusStepEndRequestedByWait, "detached clone 应保留显式等待意图。");
            using (var batch = f.Runtime.IssueCommand(new BattleCommand { CommandKind = BattleCommandKind.SkipBonusStep, unit_id = f.Actor.unit_id })) { }
            _test.Eq(f.State.PhaseKind, BattlePhaseKind.ChoosingFacing, "显式等待后完成旧撤步，必须继续原面向/结束流程。");
        }
    }
    private static void InstallCombinedPreparation(BonusStepRuntimeFixture f, Fixture pirate)
    {
        f.Runtime.GetGridService().MoveUnitForce(f.State, f.Enemy, new Vector2I(8, 4));
        var issuer = pirate.Captain.clone();
        issuer.SetAnchorCoord(new Vector2I(2, 2));
        f.State.SetUnit(issuer); f.State.ally_unit_ids.Add(issuer.unit_id);
        f.Runtime.GetGridService().PlaceUnit(f.State, issuer, issuer.GetAnchorCoord());
        f.Actor.EquipmentTemporalState.PreparedMovements["boarding_step"] = new BattlePreparedMovementPreparation(
            1, issuer.unit_id, "pirate_captain_set", "boarding_step", f.Actor.unit_id, f.Enemy.unit_id,
            "pirate_captain_set_8", "pirate_black_flag", 2, 3, 180,
            f.Actor.EquipmentTemporalState.NormalActionSerial);
    }

    private static bool HasPreparation(Fixture f, BattleUnitState unit) =>
        BattlePreparedMovementRules.TryGetPreparation(f.State, unit, out BattlePreparedMovementPreparation _);

    internal sealed class Fixture : IDisposable
    {
        private readonly CharacterManagementModule _characters = new();
        private readonly ContentSnapshot _snapshot = GameSessionTestFactory.GetProcessSnapshot();
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Captain, A, B, C, D, Target;
        internal Fixture(int pieces)
        {
            var party = new PartyState();
            var member = new PartyMemberState { member_id = "pirate_captain", display_name = "船长",
                progression = new UnitProgress { unit_id = "pirate_captain", character_level = 12 }, equipment_state = new() };
            foreach (var itemId in _snapshot.GearSets["pirate_captain_set"].MemberItemIds.Take(pieces))
            {
                var item = _snapshot.Items[itemId];
                member.equipment_state.SetEquippedEntry(item.GetEquipmentSlotIdsTyped()[0], itemId,
                    item.GetEquipmentSlotIdsTyped(), EquipmentInstanceState.CreateInstance(itemId, "pirate-test:" + itemId));
            }
            party.SetMemberState(member); party.active_member_ids.Add(member.member_id); party.leader_member_id = member.member_id;
            _characters.setup(party, _snapshot.Skills, _snapshot.Professions, _snapshot.Achievements, _snapshot.Items,
                _snapshot.Quests, _snapshot.Traits, null, new ProgressionIdentityCatalogData(), _snapshot.GearSets);
            Runtime.setup(_characters, _snapshot.Skills, item_defs: _snapshot.Items, trait_defs: _snapshot.Traits,
                equipment_ability_bindings: _snapshot.EquipmentAbilityBindings, basic_attack_skill_id: "basic_attack");
            Captain = Runtime._unit_factory.BuildAllyUnits(party, null).Single();
            Captain.SetAnchorCoord(new(2, 4)); Captain.faction_id = "player"; Captain.control_mode = "manual";
            Captain.attribute_snapshot.SetValue("hp_max", 300); Captain.SetCurrentHp(300);
            BonusStepRuntimeFixture.EnsureCombatAttributes(Captain);
            A = Ally("pirate_a", new(3, 3)); B = Ally("pirate_b", new(3, 4));
            C = Ally("pirate_c", new(3, 5)); D = Ally("pirate_d", new(2, 6));
            Target = BattleTestFixture.BuildUnit("pirate_target", "enemy", new(7, 3), currentHp: 1000);
            BonusStepRuntimeFixture.EnsureCombatAttributes(Target);
            State = BattleTestFixture.BuildFlatState("pirate_prepared_move", new(12, 10));
            State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
            BattleTestFixture.InstallUnits(State, new[] { Captain, A, B, C, D }, new[] { Target });
            Runtime.SetupStateForTests(State);
            Activate(Captain);
        }
        private static BattleUnitState Ally(StringName id, Vector2I coord)
        {
            var unit = BattleTestFixture.BuildUnit(id, "player", coord, currentAp: 3, currentHp: 200);
            BonusStepRuntimeFixture.EnsureCombatAttributes(unit);
            return unit;
        }
        internal void ReplaceHeadWithTrinket()
        {
            var equipment = Captain.GetEquipmentView().DuplicateState();
            equipment.ClearSlot("head");
            var itemId = new StringName("acc_pirate_captain_trinket");
            var item = _snapshot.Items[itemId];
            equipment.SetEquippedEntry(item.GetEquipmentSlotIdsTyped()[0], itemId,
                item.GetEquipmentSlotIdsTyped(), EquipmentInstanceState.CreateInstance(itemId, "pirate-test:replacement"));
            Captain.SetEquipmentView(equipment);
            Runtime._unit_factory.RefreshEquipmentProjection(Captain);
        }
        internal void Activate(BattleUnitState actor)
        {
            actor.ResetTurnStateForTurnStartTyped(); actor.ResetPerTurnCharges(); actor.SetCurrentAp(3);
            actor.SetCurrentStamina(100); actor.SetCurrentMovePoints(5);
            State.PhaseKind = BattlePhaseKind.UnitActing; State.active_unit_id = actor.unit_id;
            Runtime.OnEquipmentActivationStarted(actor); Runtime.OnEquipmentActivationAccepted(actor);
        }
        internal BattleCommand Skill(StringName skillId, BattleUnitState target = null)
        {
            var entry = new BattleSkillAvailabilityService(_snapshot.Skills, _snapshot.EquipmentAbilityBindings, _snapshot.Items)
                .BuildView(new BattleSkillAvailabilityQuery { User = Captain, IncludeKnownSkills = false, IncludeEquipmentSkills = true,
                    Consumer = BattleSkillAvailabilityConsumer.ManualSelection, BattleState = State, WorldStep = 0 }).SkillEntries
                .Single(value => value.EntryRef.SkillId == skillId);
            return WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(Captain, target ?? Target, entry, skillId);
        }
        internal void Grant(StringName skillId)
        {
            var command = Skill(skillId);
            using (var batch = Runtime.IssueCommand(command)) { }
            BattleTestFixture.DisposeBattleCommand(command);
        }
        internal BattleCommand Move(BattleUnitState actor, Vector2I destination) => new()
            { CommandKind = BattleCommandKind.PreparedMove, unit_id = actor.unit_id, target_coord = destination };
        public void Dispose() { BattleTestFixture.DisposeBattleFixture(Runtime, State); _characters.Dispose(); }
    }
}
