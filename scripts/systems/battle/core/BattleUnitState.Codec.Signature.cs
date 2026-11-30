using System;
using System.Collections.Generic;
using Godot;

public partial class BattleUnitState
{
    internal void AppendDamagePreviewSignature(BattleState state, BattlePreviewSignatureWriter writer)
    {
        UnitCodec.AppendPreviewSignature(this, state, writer);
        writer.AppendValue(EquipmentSpellCast?.ToPlainSnapshot());
        writer.AppendValue(pending_cast?.CostTransaction?.EquipmentSpellCast?.ToPlainSnapshot());
        bool hasRangedState = EquipmentRangedRuntimeState != null;
        writer.Append(hasRangedState);
        if (hasRangedState)
        {
            if (EquipmentRangedRuntimeState.SourceCount == 0)
            {
                writer.BeginMap();
                writer.EndMap();
            }
            else writer.AppendValue(EquipmentRangedRuntimeState.ToPlainSnapshot());
        }
        writer.AppendValue(EquipmentRangedCommandState?.ToPlainSnapshot());
        writer.AppendValue(pending_cast?.CostTransaction?.EquipmentRangedCommandState?.ToPlainSnapshot());
        ChargeState.AppendPerBattleCharges(writer);
    }

    private static partial class UnitCodec
    {
        private static void WriteInt(BattlePreviewSignatureWriter writer, int value) => writer.Append(value);
        private static void WriteBool(BattlePreviewSignatureWriter writer, bool value) => writer.Append(value);
        private static void WriteName(BattlePreviewSignatureWriter writer, StringName value) => writer.Append(value);
        private static void WriteCoord(BattlePreviewSignatureWriter writer, Vector2I value) => writer.Append(value);
        private static void WriteNames<TView>(BattlePreviewSignatureWriter writer, TView values)
            where TView : IReadOnlyList<StringName>
        {
            writer.BeginSequence();
            for (int index = 0; index < values.Count; index++)
                writer.Append(values[index]);
            writer.EndSequence();
        }

        private static void WriteChallengeRating(BattlePreviewSignatureWriter writer, double? rating)
        {
            if (rating.HasValue) writer.Append(rating.Value);
            else writer.AppendNull();
        }

        private static void WriteCoords(BattlePreviewSignatureWriter writer, BattleOccupiedCoordReadView coords)
        {
            writer.BeginSequence();
            foreach (Vector2I coord in coords) writer.Append(coord);
            writer.EndSequence();
        }

        private static void WriteAttributes(BattlePreviewSignatureWriter writer, AttributeSnapshot snapshot)
        {
            if (snapshot == null) WriteEmptyMap(writer);
            else writer.AppendNameMap(snapshot.EnumerateValuesTyped(), WriteInt);
        }

        private static void WriteEquipment(BattlePreviewSignatureWriter writer, EquipmentState equipment)
        {
            if (equipment == null)
            {
                WriteEmptyMap(writer);
                return;
            }
            writer.AppendNameMap(equipment.EnumerateEntriesTyped(), static (w, entry) =>
            {
                w.BeginSequence();
                w.AppendNames(entry.occupied_slot_ids);
                w.AppendValue(EquipmentInstanceToPlain(entry.equipment_instance));
                w.EndSequence();
            }, static entry => EquipmentRules.IsValidSlot(entry.Key) && entry.Value?.IsEmpty() == false);
        }

        private static void WriteUnlockedResources(BattlePreviewSignatureWriter writer, BattleCombatResourceUnlockReadView values)
        {
            writer.BeginSequence();
            foreach (StringName resourceId in values) writer.Append(resourceId);
            for (int index = 0; index < CombatResourceIds.DefaultUnlocked.Count; index++)
            {
                StringName resourceId = CombatResourceIds.DefaultUnlocked[index];
                if (!values.Contains(resourceId)) writer.Append(resourceId);
            }
            writer.EndSequence();
        }

        private static void WriteActiveSkills(BattlePreviewSignatureWriter writer, BattleKnownActiveSkillReadView values)
        {
            writer.BeginSequence();
            foreach (StringName skillId in values) writer.Append(skillId);
            writer.EndSequence();
        }

        private static void WriteEquipmentAbilitySources(BattlePreviewSignatureWriter writer,
            BattleEquipmentAbilitySourceListReadView sources)
        {
            writer.BeginSequence();
            foreach (BattleEquipmentAbilitySourceReadView source in sources)
            {
                if (source == null) continue;
                writer.Append(source.EffectiveInstanceKey);
                writer.Append(source.EquipmentDefId);
                writer.Append(source.SourceEquipmentInstanceId);
                writer.Append(source.GearSetId);
                writer.Append(BattleEquipmentAbilitySourceState.ToStringName(source.SourceKind));
                writer.AppendNames(source.AbilityIds);
            }
            writer.EndSequence();
        }

        private static void WriteDice(BattlePreviewSignatureWriter writer, BattleWeaponDiceValues dice)
        {
            writer.Append(dice.HasUsableDice);
            if (!dice.HasUsableDice) return;
            writer.Append(dice.DiceCount);
            writer.Append(dice.DiceSides);
            writer.Append(dice.FlatBonus);
        }

        private static void WriteNameIntMap(BattlePreviewSignatureWriter writer, BattleStringNameIntMap values)
        {
            if (values == null) WriteEmptyMap(writer);
            else writer.AppendNameMap(values.GetStructEnumerator(), WriteInt);
        }

        private static void WriteIntMap(BattlePreviewSignatureWriter writer, BattleKnownSkillLevelReadView values)
        {
            if (values.Count == 0) WriteEmptyMap(writer);
            else writer.AppendNameMap(values.GetEnumerator(), WriteInt);
        }

        private static void WriteIntMap(BattlePreviewSignatureWriter writer, BattleSaveAbilityBonusReadView values)
        {
            if (values.Count == 0) WriteEmptyMap(writer);
            else writer.AppendNameMap(values.GetEnumerator(), WriteInt);
        }

        private static void WriteResistances(BattlePreviewSignatureWriter writer, BattleDamageResistanceReadView values)
        {
            if (values.Count == 0) WriteEmptyMap(writer);
            else writer.AppendNameMap(values.GetEnumerator(), WriteName);
        }

        private static void WriteEffectiveTraits(BattlePreviewSignatureWriter writer, BattleEffectiveTraitInstanceListReadView values)
        {
            if (values.Count == 0)
            {
                writer.BeginSequence();
                writer.EndSequence();
            }
            else writer.AppendValue(EffectiveTraitInstancesToPlain(values));
        }

        private static void WriteStatuses(BattlePreviewSignatureWriter writer, BattleStatusEffectCollection statuses) =>
            writer.AppendNameMap(statuses.EnumerateEntriesTyped(),
                static (w, effect) => effect.AppendPreviewSignature(w),
                static entry => entry.Key?.IsEmpty == false && entry.Value?.IsEmpty() == false);

        private static void WriteReaction(BattlePreviewSignatureWriter writer, BattleUnitState unit)
        {
            BattleUnitReactionSnapshot value = unit.CaptureReactionRawTyped();
            writer.Append(value.OwnerPresent);
            writer.Append(value.ChargesRemaining);
            writer.Append(value.ChargeCapacity);
            writer.Append(value.RechargeIntervalTu);
            writer.Append(value.NextRechargeAtTu);
        }

        private static void WriteCounterattack(BattlePreviewSignatureWriter writer, BattleUnitState unit)
        {
            BattleUnitCounterattackCapabilityState state = unit._counterattackCapabilityState;
            writer.Append(state != null);
            writer.BeginSequence();
            foreach (BattleCounterattackCapability value in state == null ? default : state.ReadOrdered())
            {
                writer.Append(value.InstanceId);
                writer.Append(BattleCounterattackTriggerNames.ToStringName(value.TriggerKind));
                writer.Append(value.SelectionPriority);
                writer.Append(value.ChancePercent);
                writer.Append(value.AttackRollBonus);
                writer.Append(value.WeaponActionDefinitionId);
            }
            writer.EndSequence();
        }

        private static void WriteRelicUsage(BattlePreviewSignatureWriter writer, BattleRelicUsageState state)
        {
            writer.Append(state.ReverseFateUsed);
            writer.Append(state.BlackStarWedgeUsed);
        }

        private static void WriteSummon(BattlePreviewSignatureWriter writer, BattleSummonState state)
        {
            writer.Append(state.IsSummoned);
            writer.Append(state.IsTemporary);
            writer.Append(state.SourceUnitId);
            writer.Append(state.SourceEquipmentInstanceId);
            writer.Append(state.BindingId);
            writer.Append(state.StateKey);
            writer.Append(state.CommandTargetUnitId);
            writer.Append(state.ExpiresAtTu);
        }

        private static void WriteInsight(BattlePreviewSignatureWriter writer, BattleEquipmentInsightState state)
        {
            if (state == null) writer.AppendNull();
            else writer.AppendNameMap(state.Marks.GetEnumerator(), WriteInt);
        }

        private static void WriteRitual(BattlePreviewSignatureWriter writer, BattleEquipmentRitualState state)
        {
            if (state == null)
            {
                writer.AppendNull();
                return;
            }
            if (state.Profile != null)
            {
                writer.AppendValue(state.ToPlainSnapshot());
                return;
            }
            writer.BeginSequence();
            writer.Append((int)state.Phase);
            writer.Append(state.Token);
            writer.Append(state.Sequence);
            writer.Append(state.SourceEquipmentInstanceId);
            writer.Append(state.BindingId);
            writer.Append(state.SummonUnitId);
            writer.Append(state.ExpiresAtTu);
            writer.Append(state.FrozenSaveAbilityValue);
            writer.Append(state.FrozenSaveAbilityModifier);
            writer.Append(state.FrozenSaveBonus);
            writer.Append(state.FrozenSaveAdvantage);
            writer.Append(state.FrozenOnHitSaveDc);
            writer.Append(state.PreparationsGranted);
            writer.Append(state.PreparationExpiresAtTu);
            writer.Append(state.NextPreparationAtTu);
            writer.Append(state.NextOnHitSaveAtTu);
            writer.EndSequence();
        }

        private static void WriteSpatial(BattlePreviewSignatureWriter writer, BattleEquipmentSpatialState state)
        {
            if (state == null)
            {
                writer.AppendNull();
                return;
            }
            if (state.Sources.Count != 0 || state.Uses.Count != 0 || state.Cooldowns.Count != 0
                || state.ReactionEnabled.Count != 0 || state.Permissions.Count != 0 || state.AuraGrants.Count != 0
                || state.AttemptedRootActions.Count != 0 || state.PublishedTeleports.Count != 0)
            {
                writer.AppendValue(state.ToPlainSnapshot());
                return;
            }
            writer.BeginSequence();
            writer.Append(state.EvaluatedAtTu);
            writer.Append(state.NextDisplacementId);
            writer.Append(state.SpellEmpowermentExpiresAtTu);
            writer.Append(state.SpellEmpowermentPercent);
            writer.Append(state.SpellEmpowermentSourceKey);
            writer.EndSequence();
        }

        private static void WriteSpellAbsorption(BattlePreviewSignatureWriter writer, BattleEquipmentSpellAbsorptionState state)
        {
            if (state == null) writer.AppendNull();
            else if (state.Sources.Count == 0 && state.Preparation == null && state.Energy == null)
                WriteEmptyMap(writer);
            else writer.AppendValue(state.ToPlainSnapshot());
        }

        private static void WriteStealth(BattlePreviewSignatureWriter writer, BattleEquipmentStealthState state)
        {
            if (state == null) writer.AppendNull();
            else if (state.Sources.Count == 0 && state.UsedActionGroups.Count == 0 && state.EffectGroups.Count == 0)
                writer.Append(state.OpportunityAvailable);
            else writer.AppendValue(state.ToPlainSnapshot());
        }

        private static readonly PredeterminedCheckKind[] PreviewCheckKinds = Enum.GetValues<PredeterminedCheckKind>();

        private static void WritePredeterminedRolls(BattlePreviewSignatureWriter writer, BattleUnitPredeterminedRollState state)
        {
            writer.BeginSequence();
            foreach (PredeterminedCheckKind kind in PreviewCheckKinds)
            {
                if (state.Get(kind) is not { } preparation) continue;
                writer.Append(preparation.GrantId);
                writer.Append((int)preparation.CheckKind);
                writer.Append(preparation.NaturalRoll);
                writer.Append(preparation.SourceUnitId);
                writer.Append(preparation.TargetUnitId);
                writer.Append(preparation.OptionId);
                writer.Append(preparation.ExpiresAtTu);
                writer.Append(preparation.MpRecovery);
            }
            writer.EndSequence();
        }

        private static void WriteProfessionFeatures(BattlePreviewSignatureWriter writer, BattleProfessionFeatureState state)
        {
            if (state.Features.Count == 0 && state.CoreAssignments.Count == 0 && state.UsedRecoveryFeatureIds.Count == 0)
            {
                writer.BeginSequence();
                writer.Append(state.DefenseNextEligibleTu);
                writer.Append(state.DeathSequence);
                writer.EndSequence();
            }
            else writer.AppendValue(state.ToPlainSnapshot());
        }

        private static void WriteEmptyMap(BattlePreviewSignatureWriter writer)
        {
            writer.BeginMap();
            writer.EndMap();
        }

        private static void WriteConcealment(BattlePreviewSignatureWriter writer, EncodeContext context)
        {
            if (context.Unit.ConcealmentState == null) writer.AppendNull();
            else context.Unit.ConcealmentState.AppendPreviewSignature(writer,
                context.ObservationState?.GetFrozenObservationProjection(context.Unit));
        }
    }
}
