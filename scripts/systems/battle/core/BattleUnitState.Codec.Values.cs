using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class BattleUnitState
{
    private static partial class UnitCodec
    {
        private static bool ReadPredeterminedRollState(Variant raw, out BattleUnitPredeterminedRollState value)
        {
            value = null;
            if (raw.VariantType != Variant.Type.Array) return false;
            var result = new BattleUnitPredeterminedRollState();
            var grants = new HashSet<long>();
            foreach (Variant entry in raw.AsGodotArray())
            {
                if (entry.VariantType != Variant.Type.Dictionary) return false;
                var map = entry.AsGodotDictionary();
                string[] keys = { "grant_id", "check_kind", "natural_roll", "source_unit_id", "target_unit_id", "option_id", "expires_at_tu", "mp_recovery" };
                if (map.Count != keys.Length) return false;
                foreach (string key in keys) if (!map.ContainsKey(key)) return false;
                if (map["grant_id"].VariantType != Variant.Type.Int || map["grant_id"].AsInt64() <= 0
                    || !ReadPredeterminedInt(map["check_kind"], 0, 1, out int kind)
                    || !ReadPredeterminedInt(map["natural_roll"], 1, 20, out int roll)
                    || !ReadRequiredName(map["source_unit_id"], out StringName source) || source == ""
                    || !ReadRequiredName(map["target_unit_id"], out StringName target) || target == ""
                    || map["option_id"].VariantType != Variant.Type.String || string.IsNullOrEmpty(map["option_id"].AsString())
                    || !ReadPredeterminedInt(map["expires_at_tu"], 1, int.MaxValue, out int expires)
                    || !ReadPredeterminedInt(map["mp_recovery"], 0, int.MaxValue, out int recovery)
                    || result.Get((PredeterminedCheckKind)kind) != null || !grants.Add(map["grant_id"].AsInt64())) return false;
                result.Set(new(map["grant_id"].AsInt64(), (PredeterminedCheckKind)kind, roll, source,
                    target, map["option_id"].AsString(), expires, recovery));
            }
            value = result;
            return true;
        }

        private static bool ReadPredeterminedInt(Variant raw, int minimum, int maximum, out int value)
        {
            value = 0;
            if (raw.VariantType != Variant.Type.Int || raw.AsInt64() < minimum || raw.AsInt64() > maximum) return false;
            value = raw.AsInt32();
            return true;
        }

        private static object Scalar<T>(T value, Projection _) => value;
        private static object EncodeName(StringName value, Projection _) => value.ToString();
        private static object EncodeDisplayName(string value, Projection mode) =>
            mode == Projection.Detached ? value ?? "" : value;
        private static object EncodeCognition(BattleCognitionKind value, Projection _) =>
            BattleCognitionContentRules.ToStringName(value).ToString();

        // Root integers historically use AsInt32 conversion. Counterattack's nested
        // schema retains its separate, range-checked TryReadStrictInt32 contract.
        private static bool ReadInt(Variant raw, out int value)
        {
            value = 0;
            if (raw.VariantType != Variant.Type.Int)
                return false;
            value = raw.AsInt32();
            return true;
        }

        private static bool ReadPositiveInt(Variant raw, out int value) =>
            ReadInt(raw, out value) && value > 0;

        private static bool ReadNonnegativeInt(Variant raw, out int value) =>
            ReadInt(raw, out value) && value >= 0;

        private static bool ReadChallengeRating(Variant raw, out double? value)
        {
            value = null;
            if (raw.VariantType == Variant.Type.Nil)
                return true;
            if (raw.VariantType != Variant.Type.Float && raw.VariantType != Variant.Type.Int)
                return false;
            double rating = raw.AsDouble();
            if (!double.IsFinite(rating) || rating < 0)
                return false;
            value = rating;
            return true;
        }

        private static bool ReadBoolValue(Variant raw, out bool value)
        {
            value = false;
            if (raw.VariantType != Variant.Type.Bool)
                return false;
            value = raw.AsBool();
            return true;
        }

        private static bool ReadVector(Variant raw, out Vector2I value)
        {
            value = default;
            if (raw.VariantType != Variant.Type.Vector2I)
                return false;
            value = raw.AsVector2I();
            return true;
        }

        private static bool ReadFacing(Variant raw, out BattleFacing value)
        {
            value = default;
            if (raw.VariantType != Variant.Type.Int
                || raw.AsInt64() < 0 || raw.AsInt64() > 3)
                return false;
            value = (BattleFacing)raw.AsInt32();
            return true;
        }

        private static bool ReadName(Variant raw, out StringName value)
        {
            value = null;
            if (!IsStringNamePayloadType(raw.VariantType.ToString()))
                return false;
            value = ToStringName(raw);
            return true;
        }

        private static bool ReadRequiredName(Variant raw, out StringName value) =>
            ReadName(raw, out value) && !IsEmpty(value);

        // battle_sprite_asset_id has always used conversion without a type gate.
        private static bool ReadConvertedName(Variant raw, out StringName value)
        {
            value = ToStringName(raw);
            return true;
        }

        private static bool ReadDisplayName(Variant raw, out string value)
        {
            value = null;
            if (!ReadRequiredName(raw, out _))
                return false;
            value = raw.AsString();
            return true;
        }

        private static bool ReadBodySizeCategory(Variant raw, out StringName value) =>
            ReadRequiredName(raw, out value)
            && BattleUnitGeometryState.IsValidBodySizeCategory(value);

        private static bool ReadCognition(Variant raw, out BattleCognitionKind value)
        {
            value = default;
            if (!ReadName(raw, out StringName name))
                return false;
            value = BattleCognitionContentRules.ToKind(name);
            return BattleCognitionContentRules.IsKnown(value);
        }

        private static bool ReadWeaponProfileKind(Variant raw, out StringName value) =>
            ReadConvertedName(raw, out value) && IsValidWeaponProfileKind(value);
        private static bool ReadDamageNature(Variant raw, out DamageNatureKind value)
        {
            value = DamageNatureKind.Unknown;
            return ReadName(raw, out StringName name) && DamageNatureContentRules.TryParse(name.ToString(), out value);
        }

        private static bool ReadWeaponGrip(Variant raw, out StringName value) =>
            ReadConvertedName(raw, out value) && IsValidWeaponGrip(value);

        private static bool ReadWeaponMaterial(Variant raw, out WeaponMaterialKind value)
        {
            value = WeaponMaterialKind.Unspecified;
            return ReadName(raw, out StringName name) && WeaponMaterialContentRules.TryParse(name.ToString(), out value);
        }

        private static bool ReadOccupiedCoords(Variant raw, out Vector2IList value)
        {
            value = null;
            if (raw.VariantType != Variant.Type.Array)
                return false;
            var parsed = new Vector2IList();
            foreach (Variant element in raw.AsGodotArray())
            {
                if (!ReadVector(element, out Vector2I coord))
                    return false;
                parsed.Add(coord);
            }
            value = parsed;
            return true;
        }

        private static bool ReadUniqueNames(Variant raw, out StringNameList value)
        {
            value = raw.VariantType == Variant.Type.Array
                ? _unique_string_name_array_from_payload(raw.AsGodotArray()) : null;
            return value != null;
        }

        private static bool ReadResourceIds(Variant raw, out StringNameList value)
        {
            value = raw.VariantType == Variant.Type.Array
                ? _combat_resource_array_from_payload(raw.AsGodotArray()) : null;
            return value != null && value.Count != 0;
        }

        private static bool ReadDictionary<T>(Variant raw, Func<GDictionary, T> parse, out T value)
            where T : class
        {
            value = raw.VariantType == Variant.Type.Dictionary
                ? parse(raw.AsGodotDictionary()) : null;
            return value != null;
        }

        private static bool ReadAttributes(Variant raw, out AttributeSnapshot value) =>
            ReadDictionary(raw, AttributeSnapshotFromDictionary, out value);

        private static bool ReadEquipment(Variant raw, out EquipmentState value) =>
            ReadDictionary(raw, EquipmentFromDict, out value);

        private static bool ReadWeaponDice(Variant raw, out WeaponDice value) =>
            ReadDictionary(raw, StrictWeaponDiceFromDictionary, out value);

        private static bool ReadResistances(Variant raw, out BattleStringNameMap value) =>
            ReadDictionary(raw, _damage_resistance_map_from_dict, out value);

        private static bool ReadSkillMap(Variant raw, out BattleStringNameIntMap value) =>
            ReadDictionary(raw, map => BattleStringNameIntMap.FromPayloadOrNull(map, true), out value);

        private static bool ReadLockHitMap(Variant raw, out BattleStringNameIntMap value)
        {
            if (!ReadSkillMap(raw, out value))
                return false;
            foreach (StringName skillId in value.Keys)
                if (value.Get(skillId) < 0)
                    return false;
            return true;
        }

        // These two fields intentionally tolerate both wrong container types and
        // malformed maps; this is the current schema's empty-map fallback.
        private static bool ReadSaveBonus(Variant raw, out BattleStringNameIntMap value)
        {
            value = raw.VariantType == Variant.Type.Dictionary
                ? BattleStringNameIntMap.FromPayloadOrNull(raw.AsGodotDictionary(), true)
                    ?? new BattleStringNameIntMap()
                : new BattleStringNameIntMap();
            return true;
        }

        private static bool ReadCooldowns(Variant raw, out BattleStringNameIntMap value)
        {
            value = null;
            if (raw.VariantType != Variant.Type.Dictionary)
                return false;
            value = BattleStringNameIntMap.FromPayloadOrNull(raw.AsGodotDictionary(), false)
                ?? new BattleStringNameIntMap();
            return true;
        }

        private static bool ReadEffectiveTraits(Variant raw,
            out List<BattleEffectiveTraitInstanceState> value)
        {
            value = raw.VariantType == Variant.Type.Array
                ? EffectiveTraitInstancesFromPayloadArray(raw.AsGodotArray()) : null;
            return value != null;
        }

        private static bool ReadEquipmentSources(Variant raw,
            out List<BattleEquipmentAbilitySourceState> value)
        {
            value = raw.VariantType == Variant.Type.Array
                ? EquipmentAbilitySourcesFromPayloadArray(raw.AsGodotArray()) : null;
            return value != null;
        }

        private static bool ReadStatuses(Variant raw, out BattleStatusEffectCollection value)
        {
            value = null;
            if (raw.VariantType != Variant.Type.Dictionary)
                return false;
            try
            {
                value = BattleStatusEffectCollection.FromDictionary(raw.AsGodotDictionary());
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        private static bool ReadReaction(Variant raw, out BattleUnitReactionSnapshot value)
        {
            value = BattleUnitReactionSnapshot.MissingOwner;
            return raw.VariantType == Variant.Type.Dictionary
                && TryReadReactionSnapshotStrict(raw.AsGodotDictionary(), out value);
        }

        private static bool ReadCounterattack(Variant raw,
            out BattleUnitCounterattackCapabilitySnapshot value)
        {
            value = BattleUnitCounterattackCapabilitySnapshot.MissingOwner;
            return raw.VariantType == Variant.Type.Dictionary
                && TryReadCounterattackCapabilitySnapshotStrict(raw.AsGodotDictionary(), out value);
        }
    }
}
