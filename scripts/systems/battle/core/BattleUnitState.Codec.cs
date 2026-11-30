using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class BattleUnitState
{
    // Wire layout and preview equivalence share a field registry. Gameplay owners
    // and mutation-exact capture keep their independent state contracts.
    private static partial class UnitCodec
    {
        private enum Scope { Shared, DetachedOnly }
        internal enum Projection { Canonical, Detached }
        private delegate bool ValueReader<T>(Variant raw, out T value);

        private abstract class Field
        {
            internal string Key { get; }
            internal int Order { get; }
            internal Scope Scope { get; }

            protected Field(string key, Scope scope)
            {
                Key = key;
                Scope = scope;
                Order = Registration.Count;
                Registration.Add(this);
            }

            internal abstract object Encode(EncodeContext context, Projection projection);
            internal abstract void AppendPreviewSignature(EncodeContext context, BattlePreviewSignatureWriter writer);
            internal abstract bool TryDecode(Variant raw, out object value);
        }

        private sealed class Field<T> : Field
        {
            private readonly Func<EncodeContext, Projection, object> _encode;
            private readonly ValueReader<T> _read;
            private readonly Action<EncodeContext, BattlePreviewSignatureWriter> _signature;

            internal Field(string key, Scope scope,
                Func<EncodeContext, Projection, object> encode, ValueReader<T> read,
                Action<EncodeContext, BattlePreviewSignatureWriter> signature)
                : base(key, scope)
            {
                _encode = encode;
                _read = read;
                _signature = signature;
            }

            internal override object Encode(EncodeContext context, Projection projection) =>
                _encode(context, projection);

            internal override void AppendPreviewSignature(EncodeContext context, BattlePreviewSignatureWriter writer)
            {
                if (_signature != null)
                    _signature(context, writer);
                else
                    writer.AppendValue(Encode(context, Projection.Detached));
            }

            internal override bool TryDecode(Variant raw, out object value)
            {
                if (_read != null && _read(raw, out T parsed))
                {
                    value = parsed;
                    return true;
                }
                value = null;
                return false;
            }
        }

        // Registration is open only during static initialization, then discarded.
        private static List<Field> Registration = new();

        private static Field<TValue> Shared<TSource, TValue>(string key,
            Func<EncodeContext, TSource> accessor,
            Func<TSource, Projection, object> encode, ValueReader<TValue> read,
            Action<BattlePreviewSignatureWriter, TSource> signature = null) =>
            new(key, Scope.Shared, (context, mode) => encode(accessor(context), mode), read,
                signature == null ? null : (context, writer) => signature(writer, accessor(context)));

        private static Field<T> Detached<T>(string key, Func<EncodeContext, T> accessor,
            Func<T, Projection, object> encode, Action<BattlePreviewSignatureWriter, T> signature = null) =>
            new(key, Scope.DetachedOnly, (context, mode) => encode(accessor(context), mode), null,
                signature == null ? null : (context, writer) => signature(writer, accessor(context)));

        private static Field<T> DetachedComponent<T>(string key, Func<EncodeContext, T> accessor,
            Action<BattlePreviewSignatureWriter, T> signature = null)
            where T : class, IBattleUnitStateComponent =>
            Detached(key, accessor, (v, _) => v?.CaptureMutationStableValue(), signature);

        // Declaration order is wire order; there is no second root-key list.
        // Canonical payloads are unit seeds; battle-local ledgers are detached only.
        private static readonly Field<BattleRelicUsageState> RelicUsage =
            Detached<BattleRelicUsageState>("relic_usage",
                c => c.Unit.RelicUsage, (v, _) => v.ToPlainSnapshot(), WriteRelicUsage);
        private static readonly Field<BattleSummonState> SummonState =
            Detached<BattleSummonState>("summon_state",
                c => c.Unit.SummonState, (v, _) => v.ToPlainSnapshot(), WriteSummon);
        private static readonly Field<AuthoredMindReadFactsDefinition> MindReadFacts =
            Detached<AuthoredMindReadFactsDefinition>("mind_read_facts",
                c => c.Unit.MindReadFacts, (v, _) => v?.ToPlainSnapshot());
        private static readonly Field<BattleEquipmentChargeState> EquipmentChargeState =
            DetachedComponent("equipment_charge_state", c => c.Unit.EquipmentChargeState,
                static (writer, value) => { if (value == null) writer.AppendNull(); else value.AppendPreviewSignature(writer); });
        private static readonly Field<BattleEquipmentTemporalState> EquipmentTemporalState =
            DetachedComponent("equipment_temporal_state", c => c.Unit.EquipmentTemporalState,
                static (writer, value) => { if (value == null) writer.AppendNull(); else value.AppendPreviewSignature(writer); });
        private static readonly Field<BattleEquipmentInsightState> EquipmentInsightState =
            DetachedComponent("equipment_insight_state", c => c.Unit.EquipmentInsightState, WriteInsight);
        private static readonly Field<BattleEquipmentRitualState> EquipmentRitualState =
            DetachedComponent("equipment_ritual_state", c => c.Unit.EquipmentRitualState, WriteRitual);
        private static readonly Field<BattleEquipmentSpatialState> EquipmentSpatialState =
            DetachedComponent("equipment_spatial_state", c => c.Unit.EquipmentSpatialState, WriteSpatial);
        private static readonly Field<BattleEquipmentSpellAbsorptionState> EquipmentSpellAbsorptionState =
            DetachedComponent("equipment_spell_absorption_state", c => c.Unit.EquipmentSpellAbsorptionState, WriteSpellAbsorption);
        private static readonly Field<BattleTemporarySkillState> TemporarySkillState =
            Shared<BattleTemporarySkillState, BattleTemporarySkillState>("temporary_skills",
                c => c.Unit.TemporarySkills, (v, _) => ((IBattleUnitStateComponent)v).CaptureMutationStableValue(),
                ReadTemporarySkillState, static (w, v) => v.AppendPreviewSignature(w));
        private static readonly Field<BattleUnitPredeterminedRollState> PredeterminedRollState =
            Shared<BattleUnitPredeterminedRollState, BattleUnitPredeterminedRollState>("predetermined_rolls",
                c => c.Unit.PredeterminedRolls, (v, _) => ((IBattleUnitStateComponent)v).CaptureMutationStableValue(),
                ReadPredeterminedRollState, WritePredeterminedRolls);
        private static readonly Field<BattleEquipmentDefenseState> EquipmentDefenseState =
            DetachedComponent("equipment_defense_state", c => c.Unit.EquipmentDefenseState,
                static (writer, value) => { if (value == null) writer.AppendNull(); else value.AppendPreviewSignature(writer); });
        private static readonly Field<StringName> UnitId =
            Shared<StringName, StringName>("unit_id",
                c => c.Unit.unit_id, EncodeName, ReadRequiredName, WriteName);
        private static readonly Field<EncodeContext> ConcealmentState =
            Detached("concealment_state", c => c, (c, _) => c.Unit.ConcealmentState?.ToPlainSnapshot(
                c.ObservationState?.GetFrozenObservationProjection(c.Unit)), WriteConcealment);
        private static readonly Field<int> CharacterLevel =
            Shared<int, int>("character_level",
                c => c.Unit.CharacterLevel, Scalar, ReadInt, WriteInt);
        private static readonly Field<int> HighestProfessionRank =
            Shared<int, int>("highest_profession_rank", c => c.Unit.HighestProfessionRank, Scalar, ReadInt, WriteInt);
        private static readonly Field<BattleProfessionFeatureState> ProfessionFeatures =
            Shared<BattleProfessionFeatureState, BattleProfessionFeatureState>("profession_features",
                c => c.Unit.ProfessionFeatureState, (v, _) => ((IBattleUnitStateComponent)v).CaptureMutationStableValue(),
                ReadProfessionFeatures, WriteProfessionFeatures);
        private static readonly Field<int> PersistentHpMaxPenalty =
            Shared<int, int>("persistent_hp_max_penalty", c => c.Unit.PersistentHpMaxPenalty, Scalar, ReadInt, WriteInt);
        private static readonly Field<double?> ChallengeRating =
            Shared<double?, double?>("challenge_rating",
                c => c.Unit.ChallengeRating, Scalar, ReadChallengeRating, WriteChallengeRating);
        private static readonly Field<BattleEquipmentStealthState> EquipmentStealthState =
            DetachedComponent("equipment_stealth_state", c => c.Unit.EquipmentStealthState, WriteStealth);
        private static readonly Field<BattleAmbushUsageState> AmbushUsage =
            DetachedComponent("ambush_usage", c => c.Unit.AmbushUsage,
                static (w, v) => { if (v == null) w.AppendNull(); else v.AppendPreviewSignature(w); });
        private static readonly Field<BattleAmbushCommandPlan> PendingAmbushPlan =
            Detached<BattleAmbushCommandPlan>("pending_ambush_plan",
                c => c.Unit.pending_cast?.CostTransaction?.AmbushPlan, (v, _) => v?.ToPlainSnapshot());
        private static readonly Field<BattleMovementAttackCommandPlan> PendingMovementAttackPlan =
            Detached<BattleMovementAttackCommandPlan>("pending_movement_attack_plan",
                c => c.Unit.pending_cast?.CostTransaction?.MovementAttackPlan, (v, _) => v?.ToPlainSnapshot());
        private static readonly Field<List<BattleHuntRootPlan>> PendingHuntPlans =
            Detached<List<BattleHuntRootPlan>>("pending_hunt_plans",
                c => c.Unit.pending_cast?.CostTransaction?.HuntPlans,
                (v, _) => v?.Select(plan => plan?.Signature()).ToArray());
        private static readonly Field<Dictionary<StringName, int>> PendingHuntAcceptedLevels =
            Detached<Dictionary<StringName, int>>("pending_hunt_accepted_character_levels",
                c => c.Unit.pending_cast?.CostTransaction?.HuntAcceptedCharacterLevels,
                (v, _) => v?.ToDictionary(pair => pair.Key.ToString(), pair => (object)pair.Value));
        private static readonly Field<BattleTemporarySkillCastOrigin> PendingTemporarySkillOrigin =
            Detached<BattleTemporarySkillCastOrigin>("pending_temporary_skill_origin",
                c => c.Unit.pending_cast?.CostTransaction?.TemporarySkillOrigin, (v, _) => v?.ToPlainSnapshot());
        private static readonly Field<StringName> SourceMemberId =
            Shared<StringName, StringName>("source_member_id",
                c => c.Unit.source_member_id, EncodeName, ReadName, WriteName);
        private static readonly Field<StringName> EnemyTemplateId =
            Shared<StringName, StringName>("enemy_template_id",
                c => c.Unit.enemy_template_id, EncodeName, ReadName, WriteName);
        private static readonly Field<StringName> EncounterActorId =
            Shared<StringName, StringName>("encounter_actor_id",
                c => c.Unit.encounter_actor_id, EncodeName, ReadName, WriteName);
        private static readonly Field<string> DisplayName =
            Shared<string, string>("display_name",
                c => c.Unit.display_name, EncodeDisplayName, ReadDisplayName, static (w, v) => w.Append(v ?? ""));
        private static readonly Field<StringName> BattleSpriteAssetId =
            Shared<StringName, StringName>("battle_sprite_asset_id",
                c => c.Unit.battle_sprite_asset_id, EncodeName, ReadConvertedName, WriteName);
        private static readonly Field<StringName> FactionId =
            Shared<StringName, StringName>("faction_id",
                c => c.Unit.faction_id, EncodeName, ReadRequiredName, WriteName);
        private static readonly Field<StringName> ControlMode =
            Shared<StringName, StringName>("control_mode",
                c => c.Unit.control_mode, EncodeName, ReadRequiredName, WriteName);
        private static readonly Field<StringName> AiBrainId =
            Shared<StringName, StringName>("ai_brain_id",
                c => c.Unit.ai_brain_id, EncodeName, ReadName, WriteName);
        private static readonly Field<StringName> AiStateId =
            Shared<StringName, StringName>("ai_state_id",
                c => c.Unit.ai_state_id, EncodeName, ReadName, WriteName);
        private static readonly Field<BattleCognitionKind> CognitionKind =
            Shared<BattleCognitionKind, BattleCognitionKind>("cognition_kind",
                c => c.Unit._baseCognitionKind, EncodeCognition, ReadCognition,
                static (w, v) => w.Append((int)(BattleCognitionContentRules.IsKnown(v) ? v : BattleCognitionKind.Unknown)));
        private static readonly Field<Vector2I> Coord =
            Shared<Vector2I, Vector2I>("coord",
                c => c.geometry.AnchorCoord, Scalar, ReadVector, WriteCoord);
        private static readonly Field<BattleFacing> Facing =
            Shared<BattleFacing, BattleFacing>("facing",
                c => c.Unit._facing, (v, _) => (int)v, ReadFacing, static (w, v) => w.Append((int)v));
        private static readonly Field<int> BodySize =
            Shared<int, int>("body_size",
                c => c.geometry.BodySize, Scalar, ReadPositiveInt, WriteInt);
        private static readonly Field<StringName> BodySizeCategory =
            Shared<StringName, StringName>("body_size_category",
                c => c.geometry.BodySizeCategory, EncodeName, ReadBodySizeCategory, WriteName);
        private static readonly Field<Vector2I> FootprintSize =
            Shared<Vector2I, Vector2I>("footprint_size",
                c => c.geometry.FootprintSize, Scalar, ReadVector, WriteCoord);
        private static readonly Field<Vector2IList> OccupiedCoords =
            Shared<BattleOccupiedCoordReadView, Vector2IList>("occupied_coords",
                c => c.geometry.OccupiedCoords, (v, _) => ProjectVector2IListPlain(v), ReadOccupiedCoords, WriteCoords);
        private static readonly Field<bool> IsAlive =
            Shared<bool, bool>("is_alive",
                c => c.combatResources.IsAlive, Scalar, ReadBoolValue, WriteBool);
        private static readonly Field<AttributeSnapshot> AttributeSnapshot =
            Shared<AttributeSnapshot, AttributeSnapshot>("attribute_snapshot",
                c => c.Unit.attribute_snapshot, (v, _) => AttributeSnapshotToPlain(v), ReadAttributes, WriteAttributes);
        private static readonly Field<EquipmentState> EquipmentView =
            Shared<EquipmentState, EquipmentState>("equipment_view",
                c => c.Equipment, (v, _) => EquipmentViewToPlain(v), ReadEquipment, WriteEquipment);
        private static readonly Field<int> CurrentHp =
            Shared<int, int>("current_hp",
                c => c.combatResources.Hp, Scalar, ReadInt, WriteInt);
        private static readonly Field<int> CurrentMp =
            Shared<int, int>("current_mp",
                c => c.combatResources.Mp, Scalar, ReadInt, WriteInt);
        private static readonly Field<int> CurrentStamina =
            Shared<int, int>("current_stamina",
                c => c.combatResources.Stamina, Scalar, ReadInt, WriteInt);
        private static readonly Field<int> CurrentAura =
            Shared<int, int>("current_aura",
                c => c.combatResources.Aura, Scalar, ReadInt, WriteInt);
        private static readonly Field<int> AuraMax =
            Shared<int, int>("aura_max",
                c => c.Unit.GetAuraMax(), Scalar, ReadInt, WriteInt);
        private static readonly Field<int> CurrentAp =
            Shared<int, int>("current_ap",
                c => c.combatResources.Ap, Scalar, ReadInt, WriteInt);
        private static readonly Field<int> CurrentMovePoints =
            Shared<int, int>("current_move_points",
                c => c.combatResources.MovePoints, Scalar, ReadNonnegativeInt, WriteInt);
        private static readonly Field<StringNameList> UnlockedCombatResourceIds =
            Shared<BattleCombatResourceUnlockReadView, StringNameList>("unlocked_combat_resource_ids",
                c => c.combatResourceUnlockState.ResourceIds, (v, _) => CombatResourceUnlockViewToPlain(v), ReadResourceIds, WriteUnlockedResources);
        private static readonly Field<int> StaminaRecoveryProgress =
            Shared<int, int>("stamina_recovery_progress",
                c => c.combatResources.StaminaRecoveryProgress, Scalar, ReadInt, WriteInt);
        private static readonly Field<bool> IsResting =
            Shared<bool, bool>("is_resting",
                c => c.IsResting, Scalar, ReadBoolValue, WriteBool);
        private static readonly Field<bool> HasTakenActionThisTurn =
            Shared<bool, bool>("has_taken_action_this_turn",
                c => c.turnState.HasTakenActionThisTurn, Scalar, ReadBoolValue, WriteBool);
        private static readonly Field<bool> CanUseLockedMovePointsThisTurn =
            Shared<bool, bool>("can_use_locked_move_points_this_turn",
                c => c.turnState.CanUseLockedMovePointsThisTurn, Scalar, ReadBoolValue, WriteBool);
        private static readonly Field<int> CurrentShieldHp =
            Shared<int, int>("current_shield_hp",
                c => c.shieldState.CurrentHp, Scalar, ReadInt, WriteInt);
        private static readonly Field<int> ShieldMaxHp =
            Shared<int, int>("shield_max_hp",
                c => c.shieldState.MaxHp, Scalar, ReadInt, WriteInt);
        private static readonly Field<int> ShieldDuration =
            Shared<int, int>("shield_duration",
                c => c.shieldState.Duration, Scalar, ReadInt, WriteInt);
        private static readonly Field<StringName> ShieldFamily =
            Shared<StringName, StringName>("shield_family",
                c => c.shieldState.Family, EncodeName, ReadName, WriteName);
        private static readonly Field<StringName> ShieldSourceUnitId =
            Shared<StringName, StringName>("shield_source_unit_id",
                c => c.shieldState.SourceUnitId, EncodeName, ReadName, WriteName);
        private static readonly Field<StringName> ShieldSourceSkillId =
            Shared<StringName, StringName>("shield_source_skill_id",
                c => c.shieldState.SourceSkillId, EncodeName, ReadName, WriteName);
        private static readonly Field<int> ActionProgress =
            Shared<int, int>("action_progress",
                c => c.actionClockState.ActionProgress, Scalar, ReadInt, WriteInt);
        private static readonly Field<int> ActionThreshold =
            Shared<int, int>("action_threshold",
                c => c.actionClockState.ActionThreshold, Scalar, ReadInt, WriteInt);
        private static readonly Field<StringNameList> KnownActiveSkillIds =
            Shared<BattleKnownActiveSkillReadView, StringNameList>("known_active_skill_ids",
                c => c.knownSkillState.ActiveSkills, (v, _) => KnownActiveSkillViewToPlain(v), ReadUniqueNames, WriteActiveSkills);
        private static readonly Field<BattleStringNameIntMap> KnownSkillLevelMap =
            Shared<BattleKnownSkillLevelReadView, BattleStringNameIntMap>("known_skill_level_map",
                c => c.knownSkillState.SkillLevels, (v, _) => KnownSkillLevelViewToPlain(v), ReadSkillMap, WriteIntMap);
        private static readonly Field<BattleStringNameIntMap> KnownSkillLockHitBonusMap =
            Shared<BattleKnownSkillLevelReadView, BattleStringNameIntMap>("known_skill_lock_hit_bonus_map",
                c => c.knownSkillState.LockHitBonuses, (v, _) => KnownSkillLevelViewToPlain(v), ReadLockHitMap, WriteIntMap);
        private static readonly Field<StringNameList> MovementTags =
            Shared<BattleMovementTagReadView, StringNameList>("movement_tags",
                c => c.Unit.GetMovementTagsReadViewTyped().Tags, (v, _) => StringNameListToPlain(v), ReadUniqueNames, WriteNames);
        private static readonly Field<StringNameList> VisionTags =
            Shared<BattleVisionProficiencyTagReadView, StringNameList>("vision_tags",
                c => c.Unit.GetVisionProficiencyReadViewTyped().VisionTags, (v, _) => StringNameListToPlain(v), ReadUniqueNames, WriteNames);
        private static readonly Field<StringNameList> ProficiencyTags =
            Shared<BattleVisionProficiencyTagReadView, StringNameList>("proficiency_tags",
                c => c.Unit.GetVisionProficiencyReadViewTyped().ProficiencyTags, (v, _) => StringNameListToPlain(v), ReadUniqueNames, WriteNames);
        private static readonly Field<StringNameList> SaveAdvantageTags =
            Shared<BattleSaveModifierTagReadView, StringNameList>("save_advantage_tags",
                c => c.saveModifiers.AdvantageTags, (v, _) => StringNameListToPlain(v), ReadUniqueNames, WriteNames);
        private static readonly Field<StringNameList> SaveDisadvantageTags =
            Shared<BattleSaveModifierTagReadView, StringNameList>("save_disadvantage_tags",
                c => c.saveModifiers.DisadvantageTags, (v, _) => StringNameListToPlain(v), ReadUniqueNames, WriteNames);
        private static readonly Field<StringNameList> SaveImmunityTags =
            Shared<BattleSaveModifierTagReadView, StringNameList>("save_immunity_tags",
                c => c.saveModifiers.ImmunityTags, (v, _) => StringNameListToPlain(v), ReadUniqueNames, WriteNames);
        private static readonly Field<BattleStringNameMap> DamageResistances =
            Shared<BattleDamageResistanceReadView, BattleStringNameMap>("damage_resistances",
                c => c.damageResistances.Resistances, (v, _) => DamageResistanceViewToPlain(v), ReadResistances, WriteResistances);
        private static readonly Field<BattleStringNameIntMap> SaveBonusByAbility =
            Shared<BattleSaveAbilityBonusReadView, BattleStringNameIntMap>("save_bonus_by_ability",
                c => c.saveModifiers.BonusByAbility, (v, _) => SaveAbilityBonusViewToPlain(v), ReadSaveBonus, WriteIntMap);
        private static readonly Field<BattleStringNameIntMap> SaveBonusByTag =
            Shared<BattleSaveAbilityBonusReadView, BattleStringNameIntMap>("save_bonus_by_tag",
                c => c.saveModifiers.BonusByTag, (v, _) => SaveAbilityBonusViewToPlain(v), ReadSaveBonus, WriteIntMap);
        private static readonly Field<List<BattleEffectiveTraitInstanceState>> EffectiveTraitInstances =
            Shared<BattleEffectiveTraitInstanceListReadView, List<BattleEffectiveTraitInstanceState>>("effective_trait_instances",
                c => c.effectiveTraits.Instances, (v, _) => EffectiveTraitInstancesToPlain(v), ReadEffectiveTraits, WriteEffectiveTraits);
        private static readonly Field<StringNameList> EffectiveTraitIds =
            Shared<BattleEffectiveTraitIdReadView, StringNameList>("effective_trait_ids",
                c => c.Unit.GetCanonicalEffectiveTraitIdsReadViewTyped(), (v, _) => StringNameListToPlain(v), ReadUniqueNames, WriteNames);
        private static readonly Field<List<BattleEquipmentAbilitySourceState>> EquipmentAbilitySources =
            Shared<BattleEquipmentAbilitySourceListReadView, List<BattleEquipmentAbilitySourceState>>("equipment_ability_sources",
                c => c.equipmentAbilityProjection.Sources, (v, _) => EquipmentAbilitySourcesToPlain(v), ReadEquipmentSources, WriteEquipmentAbilitySources);
        private static readonly Field<StringNameList> CreatureTypeTags =
            Shared<BattleCreatureTypeTagReadView, StringNameList>("creature_type_tags",
                c => c.Unit.GetCreatureTypeTagsReadViewTyped().Tags, (v, _) => StringNameListToPlain(v), ReadUniqueNames, WriteNames);
        private static readonly Field<StringName> VersatilityPick =
            Shared<StringName, StringName>("versatility_pick",
                c => c.Unit.versatility_pick, EncodeName, ReadName, WriteName);
        private static readonly Field<StringName> WeaponProfileKind =
            Shared<StringName, StringName>("weapon_profile_kind",
                c => c.weaponProjection.ProfileKind, EncodeName, ReadWeaponProfileKind, WriteName);
        private static readonly Field<StringName> WeaponItemId =
            Shared<StringName, StringName>("weapon_item_id",
                c => c.weaponProjection.ItemId, EncodeName, ReadName, WriteName);
        private static readonly Field<StringName> WeaponProfileTypeId =
            Shared<StringName, StringName>("weapon_profile_type_id",
                c => c.weaponProjection.ProfileTypeId, EncodeName, ReadName, WriteName);
        private static readonly Field<StringName> WeaponRangeType =
            Shared<StringName, StringName>("weapon_range_type",
                c => c.weaponProjection.RangeType, EncodeName, ReadName, WriteName);
        private static readonly Field<StringName> WeaponFamily =
            Shared<StringName, StringName>("weapon_family",
                c => c.weaponProjection.Family, EncodeName, ReadName, WriteName);
        private static readonly Field<StringName> WeaponCurrentGrip =
            Shared<StringName, StringName>("weapon_current_grip",
                c => c.weaponProjection.CurrentGrip, EncodeName, ReadWeaponGrip, WriteName);
        private static readonly Field<int> WeaponAttackRange =
            Shared<int, int>("weapon_attack_range",
                c => c.weaponProjection.AttackRange, Scalar, ReadInt, WriteInt);
        private static readonly Field<WeaponDice> WeaponOneHandedDice =
            Shared<BattleWeaponDiceValues, WeaponDice>("weapon_one_handed_dice",
                c => c.weaponProjection.OneHandedDice, (v, _) => WeaponDiceToPlain(v), ReadWeaponDice, WriteDice);
        private static readonly Field<WeaponDice> WeaponTwoHandedDice =
            Shared<BattleWeaponDiceValues, WeaponDice>("weapon_two_handed_dice",
                c => c.weaponProjection.TwoHandedDice, (v, _) => WeaponDiceToPlain(v), ReadWeaponDice, WriteDice);
        private static readonly Field<bool> WeaponIsVersatile =
            Shared<bool, bool>("weapon_is_versatile",
                c => c.weaponProjection.IsVersatile, Scalar, ReadBoolValue, WriteBool);
        private static readonly Field<bool> WeaponUsesTwoHands =
            Shared<bool, bool>("weapon_uses_two_hands",
                c => c.weaponProjection.UsesTwoHands, Scalar, ReadBoolValue, WriteBool);
        private static readonly Field<StringName> WeaponPhysicalDamageTag =
            Shared<StringName, StringName>("weapon_physical_damage_tag",
                c => c.weaponProjection.PhysicalDamageTag, EncodeName, ReadName, WriteName);
        private static readonly Field<DamageNatureKind> WeaponDamageNature =
            Shared<DamageNatureKind, DamageNatureKind>("weapon_damage_nature",
                c => c.weaponProjection.DamageNature,
                (v, mode) => EncodeName(DamageNatureContentRules.ToStringName(v), mode), ReadDamageNature, static (w, v) => w.Append((int)v));
        private static readonly Field<WeaponMaterialKind> WeaponMaterial =
            Shared<WeaponMaterialKind, WeaponMaterialKind>("weapon_material", c => c.weaponProjection.Material,
                (v, mode) => EncodeName(WeaponMaterialContentRules.ToStringName(v), mode), ReadWeaponMaterial, static (w, v) => w.Append((int)v));
        private static readonly Field<BattleStringNameIntMap> Cooldowns =
            Shared<BattleStringNameIntMap, BattleStringNameIntMap>("cooldowns",
                c => c.cooldownState.Cooldowns, (v, _) => StringNameIntMapToStringNameKeyPlain(v), ReadCooldowns, WriteNameIntMap);
        private static readonly Field<int> LastTurnTu =
            Shared<int, int>("last_turn_tu",
                c => c.cooldownState.LastTurnTu, Scalar, ReadInt, WriteInt);
        private static readonly Field<BattleStatusEffectCollection> StatusEffects =
            Shared<BattleStatusEffectCollection, BattleStatusEffectCollection>("status_effects",
                c => c.Unit._statusEffects, (v, _) => v.BuildSnapshotPlain(), ReadStatuses, WriteStatuses);
        private static readonly Field<BattleUnitReactionSnapshot> ReactionState =
            Shared<BattleUnitState, BattleUnitReactionSnapshot>("reaction_state",
                c => c.Unit, (v, _) => v.BuildReactionStatePlain(), ReadReaction, WriteReaction);
        private static readonly Field<BattleUnitCounterattackCapabilitySnapshot> CounterattackCapabilityState =
            Shared<BattleUnitState, BattleUnitCounterattackCapabilitySnapshot>("counterattack_capability_state",
                c => c.Unit, (v, _) => v.BuildCounterattackCapabilityStatePlain(), ReadCounterattack, WriteCounterattack);

        private static readonly Field[] Fields = FreezeFields();
        private static readonly HashSet<string> SharedKeys = BuildSharedKeys();

        private static Field[] FreezeFields()
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (Field field in Registration)
                if (string.IsNullOrEmpty(field.Key) || !keys.Add(field.Key))
                    throw new InvalidOperationException("Duplicate or empty battle unit codec key.");
            Field[] result = Registration.ToArray();
            Registration = null;
            return result;
        }

        private static HashSet<string> BuildSharedKeys()
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (Field field in Fields)
                if (field.Scope == Scope.Shared)
                    keys.Add(field.Key);
            return keys;
        }

        // One-call owner captures, never a mirrored unit or retained mutable graph.
        private sealed class EncodeContext
        {
            internal readonly BattleUnitState Unit;
            private readonly bool _forSignature;
            internal bool IsResting => _forSignature ? Unit._restState?.IsResting() == true : Unit.IsRestingTyped();
            internal EquipmentState Equipment => _forSignature ? Unit.equipment_view : Unit.GetEquipmentView();
            internal readonly BattleState ObservationState;
            internal readonly BattleUnitTurnSnapshot turnState;
            internal readonly BattleUnitShieldSnapshot shieldState;
            internal readonly BattleUnitCooldownSnapshot cooldownState;
            internal readonly BattleUnitActionClockSnapshot actionClockState;
            internal readonly BattleUnitKnownSkillReadView knownSkillState;
            internal readonly BattleUnitCombatResourceUnlockReadView combatResourceUnlockState;
            internal readonly BattleUnitCombatResourceValues combatResources;
            internal readonly BattleUnitGeometryReadView geometry;
            internal readonly BattleUnitSaveModifierReadView saveModifiers;
            internal readonly BattleUnitDamageResistanceReadView damageResistances;
            internal readonly BattleUnitEffectiveTraitReadView effectiveTraits;
            internal readonly BattleUnitEquipmentAbilityProjectionReadView equipmentAbilityProjection;
            internal readonly BattleWeaponProjectionValues weaponProjection;

            internal EncodeContext(BattleUnitState unit, BattleState observationState, bool forSignature = false)
            {
                Unit = unit;
                ObservationState = observationState;
                _forSignature = forSignature;
                unit.EnsureBodySizeProjectionInvariant();
                if (!forSignature)
                    unit.SyncDefaultCombatResourceUnlocks();
                turnState = forSignature ? unit.CaptureTurnForMutationSnapshotExact() : unit.GetTurnStateTyped();
                shieldState = forSignature
                    ? unit._shieldState?.ReadCanonical() ?? BattleUnitShieldState.EmptySnapshot
                    : unit.CaptureShieldStateCanonical();
                cooldownState = forSignature
                    ? unit._cooldownState?.ReadForPreviewSignature() ?? new BattleUnitCooldownSnapshot(null, -1)
                    : unit.GetCooldownStateTyped();
                actionClockState = forSignature
                    ? unit._actionClockState?.CaptureRaw() ?? BattleUnitActionClockSnapshot.Present(0, DefaultActionThreshold, 0)
                    : unit.GetActionClockStateTyped();
                knownSkillState = unit.GetKnownSkillsReadViewTyped();
                combatResourceUnlockState = unit.GetCombatResourceUnlocksReadViewTyped();
                combatResources = unit.GetCombatResourcesReadViewTyped().Values;
                geometry = unit.GetGeometryReadViewTyped();
                saveModifiers = unit.GetSaveModifiersReadViewTyped();
                damageResistances = unit.GetDamageResistancesReadViewTyped();
                effectiveTraits = unit.GetEffectiveTraitsReadViewTyped();
                equipmentAbilityProjection = unit.GetEquipmentAbilityProjectionReadViewTyped();
                if (!forSignature)
                    unit.NormalizeWeaponProjection();
                weaponProjection = forSignature
                    ? unit._weaponProjectionState?.ReadCanonical() ?? BattleWeaponProjectionValues.Clear
                    : unit.GetWeaponProjectionReadViewTyped().Values;
            }
        }

        internal static Dictionary<string, object> Write(
            BattleUnitState unit, Projection projection, BattleState observationState = null)
        {
            var context = new EncodeContext(unit, observationState);
            var result = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (Field field in Fields)
                if (projection == Projection.Detached || field.Scope == Scope.Shared)
                    result.Add(field.Key, field.Encode(context, projection));
            return result;
        }

        internal static void AppendPreviewSignature(BattleUnitState unit, BattleState observationState,
            BattlePreviewSignatureWriter writer)
        {
            var context = new EncodeContext(unit, observationState, forSignature: true);
            foreach (Field field in Fields)
                field.AppendPreviewSignature(context, writer);
        }

        // This temporary typed lookup exists only for one strict parse. A failed
        // field never publishes a unit, and no gameplay setters run while parsing.
        private sealed class DecodedValues
        {
            private readonly object[] _values = new object[Fields.Length];
            internal T Get<T>(Field<T> field) => (T)_values[field.Order];

            internal static bool TryRead(GDictionary payload, out DecodedValues result)
            {
                result = null;
                if (payload == null || payload.Count != SharedKeys.Count)
                    return false;
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (Variant key in payload.Keys)
                {
                    if (!IsStringNamePayloadType(key.VariantType.ToString()))
                        return false;
                    string name = key.AsString();
                    if (!SharedKeys.Contains(name) || !seen.Add(name))
                        return false;
                }
                var parsed = new DecodedValues();
                foreach (Field field in Fields)
                    if (field.Scope == Scope.Shared
                        && !field.TryDecode(payload[field.Key], out parsed._values[field.Order]))
                        return false;
                result = parsed;
                return true;
            }
        }

        internal static BattleUnitState Read(GDictionary payload)
        {
            if (!DecodedValues.TryRead(payload, out DecodedValues values))
                return null;

            // These are the actual cross-field contracts. In particular, raw
            // weapon combinations remain accepted until canonical preparation.
            int bodySize = values.Get(BodySize);
            Vector2I expectedFootprint = GetFootprintSizeForBodySize(bodySize);
            if (BattleUnitGeometryState.GetBodySizeForCategory(values.Get(BodySizeCategory)) != bodySize
                || values.Get(FootprintSize) != expectedFootprint
                || !BattleUnitGeometryState.OccupiedCoordsMatch(
                    values.Get(Coord), expectedFootprint, values.Get(OccupiedCoords)))
                return null;
            if (!StringNameSetEquals(values.Get(EffectiveTraitIds),
                BattleUnitEffectiveTraitState.DeriveTraitIds(values.Get(EffectiveTraitInstances))))
                return null;
            foreach (PredeterminedCheckKind kind in Enum.GetValues<PredeterminedCheckKind>())
                if (values.Get(PredeterminedRollState).Get(kind) is { } preparation
                    && preparation.TargetUnitId != values.Get(UnitId))
                    return null;

            BattleUnitState unitState = new()
            {
                unit_id = values.Get(UnitId),
                PredeterminedRolls = values.Get(PredeterminedRollState),
                TemporarySkills = values.Get(TemporarySkillState),
                CharacterLevel = values.Get(CharacterLevel),
                HighestProfessionRank = values.Get(HighestProfessionRank),
                ProfessionFeatureState = values.Get(ProfessionFeatures),
                PersistentHpMaxPenalty = values.Get(PersistentHpMaxPenalty),
                ChallengeRating = values.Get(ChallengeRating),
                source_member_id = values.Get(SourceMemberId),
                enemy_template_id = values.Get(EnemyTemplateId),
                encounter_actor_id = values.Get(EncounterActorId),
                display_name = values.Get(DisplayName),
                battle_sprite_asset_id = values.Get(BattleSpriteAssetId),
                _facing = values.Get(Facing),
                faction_id = values.Get(FactionId),
                control_mode = values.Get(ControlMode),
                ai_brain_id = values.Get(AiBrainId),
                ai_state_id = values.Get(AiStateId),
                _baseCognitionKind = values.Get(CognitionKind),
                ai_blackboard = new BattleAiBlackboard(),
                GeometryState = BattleUnitGeometryState.FromRaw(
                    BattleUnitGeometrySnapshot.Present(
                        values.Get(Coord),
                        values.Get(BodySize),
                        values.Get(BodySizeCategory),
                        values.Get(FootprintSize),
                        values.Get(OccupiedCoords)
                    )
                ),
                attribute_snapshot = values.Get(AttributeSnapshot),
                equipment_view = values.Get(EquipmentView),
                equipment_view_initialized = true,
                CombatResourceState =
                    BattleUnitCombatResourceState.FromRaw(
                        BattleUnitCombatResourceSnapshot.Present(
                            new BattleUnitCombatResourceValues(
                                values.Get(CurrentHp),
                                values.Get(CurrentMp),
                                values.Get(CurrentStamina),
                                values.Get(CurrentAura),
                                values.Get(CurrentAp),
                                values.Get(CurrentMovePoints),
                                values.Get(StaminaRecoveryProgress),
                                values.Get(IsAlive)
                            )
                        )
                    ),
                CombatResourceUnlockState =
                    BattleUnitCombatResourceUnlockState.FromRaw(
                        BattleUnitCombatResourceUnlockSnapshot.Present(
                            values.Get(UnlockedCombatResourceIds)
                        )
                    ),
                RestState = BattleUnitRestState.FromRaw(
                    BattleUnitRestSnapshot.Present(
                        values.Get(IsResting)
                    )
                ),
                TurnState = BattleUnitTurnState.FromRaw(
                    BattleUnitTurnSnapshot.Present(
                        values.Get(HasTakenActionThisTurn),
                        false,
                        values.Get(CanUseLockedMovePointsThisTurn),
                        false
                    )
                ),
                ShieldState = BattleUnitShieldState.FromRaw(
                    new BattleUnitShieldSnapshot(
                        values.Get(CurrentShieldHp),
                        values.Get(ShieldMaxHp),
                        values.Get(ShieldDuration),
                        values.Get(ShieldFamily),
                        values.Get(ShieldSourceUnitId),
                        values.Get(ShieldSourceSkillId)
                    )
                ),
                ActionClockState = BattleUnitActionClockState.FromRaw(
                    BattleUnitActionClockSnapshot.Present(
                        values.Get(ActionProgress),
                        values.Get(ActionThreshold),
                        0
                    )
                ),
                _knownSkillState = BattleUnitKnownSkillState.FromRaw(
                    BattleUnitKnownSkillSnapshot.Present(
                        values.Get(KnownActiveSkillIds),
                        values.Get(KnownSkillLevelMap),
                        values.Get(KnownSkillLockHitBonusMap)
                    )
                ),
                MovementTagState = BattleUnitMovementTagState.FromRaw(
                    BattleUnitMovementTagSnapshot.Present(
                        values.Get(MovementTags)
                    )
                ),
                VisionProficiencyState =
                    BattleUnitVisionProficiencyState.FromRaw(
                        BattleUnitVisionProficiencySnapshot.Present(
                            values.Get(VisionTags),
                            values.Get(ProficiencyTags)
                        )
                    ),
                SaveModifierState =
                    BattleUnitSaveModifierState.FromRaw(
                        BattleUnitSaveModifierSnapshot.Present(
                            values.Get(SaveAdvantageTags),
                            values.Get(SaveDisadvantageTags),
                            values.Get(SaveImmunityTags),
                            values.Get(SaveBonusByAbility),
                            values.Get(SaveBonusByTag)
                        )
                    ),
                DamageResistanceState =
                    BattleUnitDamageResistanceState.FromRaw(
                        BattleUnitDamageResistanceSnapshot.Present(
                            values.Get(DamageResistances)
                        )
                    ),
                EffectiveTraitState = BattleUnitEffectiveTraitState.FromRaw(
                    BattleUnitEffectiveTraitSnapshot.Present(
                        values.Get(EffectiveTraitInstances),
                        values.Get(EffectiveTraitIds)
                    )
                ),
                EquipmentAbilityProjectionState =
                    BattleUnitEquipmentAbilityProjectionState
                        .FromSourcesNormalized(
                            values.Get(EquipmentAbilitySources)
                        ),
                CreatureTypeState = BattleUnitCreatureTypeState.FromRaw(
                    BattleUnitCreatureTypeSnapshot.Present(
                        values.Get(CreatureTypeTags)
                    )
                ),
                versatility_pick = values.Get(VersatilityPick),
                WeaponProjectionState = BattleUnitWeaponProjectionState.FromRaw(
                    BattleUnitWeaponProjectionSnapshot.Present(
                        new BattleWeaponProjectionValues(
                            values.Get(WeaponProfileKind),
                            values.Get(WeaponItemId),
                            new StringName(""),
                            values.Get(WeaponProfileTypeId),
                            values.Get(WeaponRangeType),
                            values.Get(WeaponFamily),
                            values.Get(WeaponCurrentGrip),
                            values.Get(WeaponAttackRange),
                            BattleWeaponDiceValues.FromRaw(
                                values.Get(WeaponOneHandedDice)
                            ),
                            BattleWeaponDiceValues.FromRaw(
                                values.Get(WeaponTwoHandedDice)
                            ),
                            values.Get(WeaponIsVersatile),
                            values.Get(WeaponUsesTwoHands),
                            false,
                            values.Get(WeaponPhysicalDamageTag)
                        ) { DamageNature = values.Get(WeaponDamageNature), Material = values.Get(WeaponMaterial) }
                    )
                ),
                CooldownState = BattleUnitCooldownState.FromRaw(
                    new BattleUnitCooldownSnapshot(
                        values.Get(Cooldowns),
                        values.Get(LastTurnTu)
                    )
                ),
                StatusEffectCollection = values.Get(StatusEffects),
            };
            unitState.RestoreReactionRawTyped(
                values.Get(ReactionState)
            );
            unitState.RestoreCounterattackCapabilitiesRawTyped(
                values.Get(CounterattackCapabilityState)
            );
            unitState.attribute_snapshot.SetValue("aura_max", values.Get(AuraMax));
            unitState.NormalizeShieldState();
            unitState.EnsureBodySizeProjectionInvariant();
            return unitState;
        }
    }
}
