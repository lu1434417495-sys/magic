using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class BattleDamageResolver
{
    private sealed class EquipmentFollowupPreviewBranch
    {
        public BattleUnitState Source, Target;
        public BattleState State;
        public BattleRootDamageCommandState Root;
        public List<BattleEquipmentAbilityDamageAppliedContext> CommandFacts = new();
        public int Probability, Hp, Shield, TemporaryHp, Budget;
        public bool Broken, Intercepted;
        public long PackageId;
        public HashSet<StringName> Tags = new();
        public List<BattleEquipmentAbilityActionPreviewResult> Actions = new();
        public IReadOnlyList<BattleEquipmentDamagePacket> Resonances = Array.Empty<BattleEquipmentDamagePacket>();
        public IReadOnlyList<BattleNormalWeaponHitPacket> NormalBonuses = Array.Empty<BattleNormalWeaponHitPacket>();
        public IReadOnlyList<CombatEffectDefinition> HitRetaliations = Array.Empty<CombatEffectDefinition>();
        public EquipmentFollowupPreviewBranch Fork(BattleFatalInterceptPreviewBranch next,int probability) => new()
        {
            Source=next.SourceUnit,Target=next.TargetUnit,State=next.BattleState,Probability=probability,
            Hp=Hp,Shield=Shield,TemporaryHp=TemporaryHp,Budget=Budget,Broken=Broken,Intercepted=Intercepted || next.Intercepted,
            PackageId=PackageId,Tags=new(Tags),Resonances=Resonances,NormalBonuses=NormalBonuses,HitRetaliations=HitRetaliations,
            Actions = new(Actions), Root = next.RootDamageState ?? Root?.Clone(), CommandFacts = new(CommandFacts),
        };
    }

    private AppliedDamageResult ResolveEquipmentFollowupPreviewBranches(BattleUnitState source,BattleUnitState target,
        CombatEffectDefinition effect,DamageResolutionContext context,AppliedDamageResult primary,
        IReadOnlyList<EquipmentAbilityTaggedBonusDamageRoll> baseRolls,out int followupBudget,
        IReadOnlyList<BattleNormalWeaponHitPacket> normalBonuses)
    {
        followupBudget=0;
        if (context.DamageOriginKind is not (BattleDamageOriginKind.MainDirectEffect or BattleDamageOriginKind.EquipmentAura
            or BattleDamageOriginKind.EquipmentTriggeredSkill or BattleDamageOriginKind.SelfDamage)) return primary;
        bool saveBlockedFollowups = primary.Event.FullyAbsorbedBySave
            || (primary.Event.SaveSuccess && effect?.SavePartialOnSuccess != true);
        var primaryFacts = _commandDamageReactionScope?.Facts.ToArray()
            ?? Array.Empty<BattleEquipmentAbilityDamageAppliedContext>();
        _commandDamageReactionScope?.Facts.Clear();
        var port=_equipment_ability_damage_query as IBattleEquipmentChargeDamagePort;
        var branches=new List<EquipmentFollowupPreviewBranch>();
        BattleFatalInterceptPreviewResult fatal=primary.FatalInterceptPreview;
        bool branched=(fatal?.ContinuationBranches?.Count ?? 0)>0;
        void Seed(BattleUnitState s,BattleUnitState t,BattleState state,int probability,bool intercepted)
        {
            branches.Add(new() {Source=s,Target=t,State=state,Probability=probability,Intercepted=intercepted,
                Hp=primary.HpDamage,Shield=primary.ShieldAbsorbed,TemporaryHp=primary.TemporaryHpAbsorbed,Broken=primary.ShieldBroken,
                Root = branched ? context.DamageCommandState?.Clone() : context.DamageCommandState,
                CommandFacts = new(primaryFacts),
                PackageId=s.EquipmentChargeState.AllocatePackageId(),Tags=new(){primary.Event.DamageTag},
                Actions = new(primary.EquipmentActionPreviews ?? Array.Empty<BattleEquipmentAbilityActionPreviewResult>())});
        }
        if (branched)
            foreach(var branch in fatal.ContinuationBranches) Seed(branch.SourceUnit,branch.TargetUnit,branch.BattleState,branch.ProbabilityBasisPoints,branch.Intercepted);
        else Seed(source,target,context.BattleState,10000,false);

        foreach (var branch in branches)
            branch.NormalBonuses = normalBonuses ?? Array.Empty<BattleNormalWeaponHitPacket>();

        void Step(Func<EquipmentFollowupPreviewBranch,EquipmentAbilityTaggedBonusDamageRoll?> choose,bool useNativeEffect=false)
        {
            var nextBranches=new List<EquipmentFollowupPreviewBranch>();
            foreach(var branch in branches)
            {
                if (branch.Source?.IsAlive()!=true || branch.Target?.IsAlive()!=true)
                {nextBranches.Add(branch);continue;}
                var selected=choose(branch);
                if (selected==null) {nextBranches.Add(branch);continue;}
                var roll=selected.Value;
                if (roll.SourceKey!="" && port?.IsPacketSourceActive(branch.Source,roll.SourceKey)!=true)
                {nextBranches.Add(branch);continue;}
                var childContext=context.WithBattleState(branch.State).WithDamageCommandState(branch.Root)
                    .WithAttackAction(context.AttackAction?.CloneForDetachedPreview(branch.Root))
                    .WithDamageOriginKind(BattleDamageOriginKind.EquipmentBonus);
                var outcome=ResolveEquipmentAbilityBonusDamageOutcome(branch.Source,branch.Target,useNativeEffect ? effect : null,childContext,roll);
                var ev=outcome.Event;ev.ParentDamagePackageId=branch.PackageId;ev.EquipmentSourceKey=roll.SourceKey;ev.IsEquipmentFollowup=true;ev.CriticalHit=false;
                using var commandFacts = new CommandDamageReactionScope(this, deferOnly: true);
                var child=ApplyDamageToTargetResult(branch.Target,WithSaveResult(outcome with {Event=ev},default,null),branch.Source,childContext);
                commandFacts.Dispose();
                branch.CommandFacts.AddRange(commandFacts.Facts);
                branch.Hp+=child.HpDamage;branch.Shield+=child.ShieldAbsorbed;branch.TemporaryHp+=child.TemporaryHpAbsorbed;branch.Broken|=child.ShieldBroken;branch.Budget+=child.Event.ResolvedDamage;
                branch.Tags.Add(roll.DamageTag);
                branch.Actions.AddRange(child.EquipmentActionPreviews ?? Array.Empty<BattleEquipmentAbilityActionPreviewResult>());
                if ((child.FatalInterceptPreview?.ContinuationBranches?.Count ?? 0)>0)
                {
                    branched=true;fatal ??= child.FatalInterceptPreview;
                    int remaining=branch.Probability;
                    var children=child.FatalInterceptPreview.ContinuationBranches;
                    for(int i=0;i<children.Count;i++)
                    {
                        int probability=i==children.Count-1 ? remaining : (int)((long)branch.Probability*children[i].ProbabilityBasisPoints/10000);
                        remaining-=probability;
                        if(probability>0)nextBranches.Add(branch.Fork(children[i],probability));
                    }
                }
                else nextBranches.Add(branch);
            }
            branches=nextBranches;
        }
        EquipmentAbilityTaggedBonusDamageRoll? Packet(BattleEquipmentDamagePacket packet) => packet==null ? null : new(
            packet.DamageTag,RollDicePool(packet.DiceCount,packet.DiceSides,0,"equipment_parent_followup",context.DamageRollMode),
            false,Array.Empty<StringName>(),Array.Empty<StringName>(),packet.SourceKey);
        if(!saveBlockedFollowups && IsPrimaryMeleeSegment(source,effect,context))
            Step(branch=>Packet(port?.TryDischarge(branch.Source,branch.Target,context.WithBattleState(branch.State),primary.HpDamage)));
        if (!saveBlockedFollowups)
            foreach(var roll in baseRolls ?? Array.Empty<EquipmentAbilityTaggedBonusDamageRoll>()) Step(_=>roll,true);
        if(!saveBlockedFollowups && IsPrimaryMeleeSegment(source,effect,context))
            Step(branch=>Packet(port?.TryMeleeBurst(branch.Source,branch.Target,context.WithBattleState(branch.State))));
        foreach(var branch in branches)
            if(!saveBlockedFollowups && branch.Source.IsAlive() && branch.Target.IsAlive())
                branch.Resonances=port?.CollectResonances(branch.Source,branch.State,branch.Tags) ?? Array.Empty<BattleEquipmentDamagePacket>();
        int resonanceCount=branches.Count==0 ? 0 : branches.Max(branch=>branch.Resonances.Count);
        for(int i=0;i<resonanceCount;i++)
        {
            int ordinal=i;
            Step(branch=>ordinal<branch.Resonances.Count ? Packet(branch.Resonances[ordinal]) : null);
        }
        foreach (var branch in branches)
        {
            DispatchCommandDamagePreviewFacts(branch.CommandFacts, branch.Source, branch.Target, branch.State,
                context.AttackAction?.CloneForDetachedPreview(branch.Root), branch.Actions.Add);
            branch.CommandFacts.Clear();
            if (context.HasAttackCheck && context.AttackSuccess)
                branch.HitRetaliations = _equipment_ability_reaction_sink?.CollectHitReceivedRetaliationPreviewEffects(
                    new BattleEquipmentAbilityAfterHitContext
                    {
                        SourceUnit = branch.Target, TargetUnit = branch.Source, BattleState = branch.State,
                        AttackSucceeded = true, IsDetachedPreview = true,
                        ActualAttackHpDamage = branch.Hp,
                        AttackAction = context.AttackAction?.CloneForDetachedPreview(branch.Root),
                        DeliveryKind = context.AttackAction?.DeliveryKind ?? BattleAttackDeliveryKind.Unknown,
                        DamageOriginKind = context.DamageOriginKind,
                    }) ?? Array.Empty<CombatEffectDefinition>();
        }
        int retaliationCount = branches.Count == 0 ? 0 : branches.Max(branch => branch.HitRetaliations.Count);
        for (int i = 0; i < retaliationCount; i++)
        {
            var next = new List<EquipmentFollowupPreviewBranch>();
            foreach (var branch in branches)
            {
                if (i >= branch.HitRetaliations.Count || !branch.Source.IsAlive() || !branch.Target.IsAlive())
                { next.Add(branch); continue; }
                // Reverse source/target only for the reaction. Fatal rescue can branch
                // the attacker, so map those states back before continuing the hit.
                var working = BattleDamagePreviewWorkingSet.FromDetachedState(branch.Target, branch.Source, branch.State, branch.Root);
                var retaliationContext = DamageResolutionContext.Empty().WithBattleState(branch.State)
                    .WithDamageOriginKind(BattleDamageOriginKind.EquipmentDirectReaction)
                    .WithDamageApplicationHookContext(null, BattleEffectOrigin.EquipmentDirectReaction());
                var retaliation = ResolveDamagePreviewCore(working, branch.HitRetaliations[i], retaliationContext,
                    ToDamagePreviewRollMode(context.DamageRollMode), BattleDamagePreviewSaveMode.Expected);
                branch.Actions.AddRange(retaliation.DamageResult.EquipmentActionPreviews ?? Array.Empty<BattleEquipmentAbilityActionPreviewResult>());
                if (working.HasContinuationState)
                {
                    branched = true;
                    int remaining = branch.Probability;
                    for (int j = 0; j < working.ContinuationBranches.Count; j++)
                    {
                        var child = working.ContinuationBranches[j];
                        int probability = j == working.ContinuationBranches.Count - 1 ? remaining
                            : (int)((long)branch.Probability * child.ProbabilityBasisPoints / 10000);
                        remaining -= probability;
                        if (probability <= 0) continue;
                        next.Add(branch.Fork(new BattleFatalInterceptPreviewBranch
                        {
                            SourceUnit = child.TargetUnit, TargetUnit = child.SourceUnit,
                            BattleState = child.BattleState, RootDamageState = child.RootDamageState,
                            Intercepted = false,
                        }, probability));
                    }
                }
                else next.Add(branch);
            }
            branches = next;
        }
        int normalCount = branches.Count == 0 ? 0 : branches.Max(branch => branch.NormalBonuses.Count);
        for (int i = 0; i < normalCount; i++)
        {
            int ordinal = i;
            Step(branch =>
            {
                if (ordinal >= branch.NormalBonuses.Count) return null;
                var packet = branch.NormalBonuses[ordinal];
                if ((_equipment_ability_damage_query as IBattleEquipmentNormalWeaponHitPort)?
                    .IsNormalWeaponHitPacketActive(branch.Source, packet, branch.State, branch.Target) != true) return null;
                return new EquipmentAbilityTaggedBonusDamageRoll(packet.DamageTag,
                    RollDicePool(packet.DiceCount, packet.DiceSides, 0, "equipment_normal_weapon_hit", context.DamageRollMode),
                    false, Array.Empty<StringName>(), Array.Empty<StringName>(), packet.SourceKey);
            });
        }
        foreach (var branch in branches)
            DispatchCommandDamagePreviewFacts(branch.CommandFacts, branch.Source, branch.Target, branch.State,
                context.AttackAction?.CloneForDetachedPreview(branch.Root), branch.Actions.Add);
        int Weighted(Func<EquipmentFollowupPreviewBranch,int> value) => (int)Math.Round(branches.Sum(branch=>(long)branch.Probability*value(branch))/10000.0);
        int hp=Weighted(branch=>branch.Hp),shield=Weighted(branch=>branch.Shield),temporaryHp=Weighted(branch=>branch.TemporaryHp);
        followupBudget=Weighted(branch=>branch.Budget);
        if(branched)
            fatal=new BattleFatalInterceptPreviewResult
            {
                InterceptProbabilityBasisPoints=branches.Where(branch=>branch.Intercepted).Sum(branch=>branch.Probability),
                GuaranteedIntercept=branches.All(branch=>branch.Intercepted),
                ExpectedRecoveryHp=fatal?.ExpectedRecoveryHp ?? 0,
                ExpectedSurvivalHp=Weighted(branch=>branch.Target.IsAlive()?branch.Target.GetCurrentHp():0),
                Candidates=fatal?.Candidates ?? Array.Empty<BattleFatalInterceptCandidatePreview>(),
                SuccessActionPreviews=fatal?.SuccessActionPreviews ?? Array.Empty<BattleEquipmentAbilityActionPreviewResult>(),
                ContinuationBranches=branches.Select(branch=>new BattleFatalInterceptPreviewBranch
                {ProbabilityBasisPoints=branch.Probability,SourceUnit=branch.Source,TargetUnit=branch.Target,BattleState=branch.State,RootDamageState=branch.Root,Intercepted=branch.Intercepted}).ToArray(),
            };
        var resultEvent=primary.Event;resultEvent.HpDamage=hp;resultEvent.Damage=hp;resultEvent.ShieldAbsorbed=shield;resultEvent.TemporaryHpAbsorbed=temporaryHp;
        var weightedActions = new List<WeightedEquipmentActionPreview>();
        foreach (var branch in branches) AppendWeightedActions(weightedActions, branch.Actions, branch.Probability);
        return (primary with {Event=resultEvent,HpDamage=hp,Damage=hp,ShieldAbsorbed=shield,TemporaryHpAbsorbed=temporaryHp,
            ShieldBroken=branches.Any(branch=>branch.Broken),FatalInterceptPreview=fatal})
            .WithEquipmentActionPreviews(MergeWeightedActions(weightedActions));
    }
}
