using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class BattleUnitState
{
    private static partial class UnitCodec
    {
        private static bool ReadProfessionFeatures(Variant raw, out BattleProfessionFeatureState value)
        {
            value = null;
            if (raw.VariantType != Variant.Type.Dictionary) return false;
            GDictionary map = raw.AsGodotDictionary();
            if (!HasTemporaryKeys(map, "features", "core_assignments", "defense_next_eligible_tu", "death_sequence", "used_recovery_feature_ids")
                || map["features"].VariantType != Variant.Type.Array
                || map["core_assignments"].VariantType != Variant.Type.Dictionary
                || map["used_recovery_feature_ids"].VariantType != Variant.Type.Array
                || !ReadPredeterminedInt(map["defense_next_eligible_tu"], 0, int.MaxValue, out int nextTu)
                || map["death_sequence"].VariantType != Variant.Type.Int || map["death_sequence"].AsInt64() < 0) return false;
            var features = new List<ActiveProfessionFeature>();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (Variant entry in map["features"].AsGodotArray())
            {
                if (entry.VariantType != Variant.Type.Dictionary) return false;
                GDictionary item = entry.AsGodotDictionary();
                if (!HasTemporaryKeys(item, "source_profession_id", "feature_id", "display_name", "description", "rank", "effect")
                    || !ReadRequiredName(item["source_profession_id"], out StringName source) || source == ""
                    || !ReadRequiredName(item["feature_id"], out StringName id) || id == ""
                    || item["display_name"].VariantType != Variant.Type.String || item["description"].VariantType != Variant.Type.String
                    || !ReadPredeterminedInt(item["rank"], 1, 20, out int rank)
                    || !keys.Add(source + ":" + id)
                    || !ReadProfessionFeatureEffect(item["effect"], out ProfessionFeatureEffect effect)) return false;
                features.Add(new(source, id, item["display_name"].AsString(), item["description"].AsString(), rank, effect));
            }
            var assignments = new Dictionary<StringName, StringName>();
            foreach (var pair in map["core_assignments"].AsGodotDictionary())
            {
                if (!ReadRequiredName(pair.Key, out StringName skill) || skill == ""
                    || !ReadRequiredName(pair.Value, out StringName profession) || profession == ""
                    || !assignments.TryAdd(skill, profession)) return false;
            }
            var result = new BattleProfessionFeatureState { DefenseNextEligibleTu = nextTu, DeathSequence = map["death_sequence"].AsInt64() };
            foreach (Variant entry in map["used_recovery_feature_ids"].AsGodotArray())
                if (!ReadRequiredName(entry, out StringName id) || id == "" || !result.UsedRecoveryFeatureIds.Add(id)) return false;
            result.ReplaceProjection(features, assignments);
            value = result;
            return true;
        }

        private static bool ReadProfessionFeatureEffect(Variant raw, out ProfessionFeatureEffect effect)
        {
            effect = null;
            if (raw.VariantType != Variant.Type.Dictionary) return false;
            GDictionary map = raw.AsGodotDictionary();
            if (!map.TryGetValue("kind", out Variant kind) || kind.VariantType != Variant.Type.String) return false;
            switch (kind.AsString())
            {
                case "attributes":
                    if (!HasTemporaryKeys(map, "kind", "hp", "stamina")
                        || !ReadPredeterminedInt(map["hp"], 0, int.MaxValue, out int hp)
                        || !ReadPredeterminedInt(map["stamina"], 0, int.MaxValue, out int stamina)) return false;
                    effect = new ProfessionAttributeBonusEffect(hp, stamina); return true;
                case "physical_reduction":
                    if (!HasTemporaryKeys(map, "kind", "amount", "interval_tu")
                        || !ReadPredeterminedInt(map["amount"], 1, int.MaxValue, out int amount)
                        || !ReadPredeterminedInt(map["interval_tu"], 1, int.MaxValue, out int interval)) return false;
                    effect = new ProfessionPhysicalReductionEffect(amount, interval); return true;
                case "stamina_discount":
                    if (!HasTemporaryKeys(map, "kind", "percent", "required_skill_tag")
                        || !ReadPredeterminedInt(map["percent"], 1, 100, out int percent)
                        || !ReadRequiredName(map["required_skill_tag"], out StringName tag) || tag == "") return false;
                    effect = new ProfessionStaminaDiscountEffect(percent, tag); return true;
                case "save_bonus":
                    if (!HasTemporaryKeys(map, "kind", "bonus", "save_tags")
                        || !ReadPredeterminedInt(map["bonus"], 1, int.MaxValue, out int bonus)
                        || map["save_tags"].VariantType != Variant.Type.Array) return false;
                    var tags = new List<StringName>();
                    foreach (Variant entry in map["save_tags"].AsGodotArray())
                    {
                        if (!ReadRequiredName(entry, out StringName saveTag) || saveTag == "" || tags.Contains(saveTag)
                            || BattleSaveContentRules.ToSaveTagKind(saveTag) == BattleSaveTagKind.Unknown) return false;
                        tags.Add(saveTag);
                    }
                    if (tags.Count == 0) return false;
                    effect = new ProfessionSaveBonusEffect(tags, bonus); return true;
                case "low_health_recovery":
                    if (!HasTemporaryKeys(map, "kind", "threshold_percent", "hp", "stamina")
                        || !ReadPredeterminedInt(map["threshold_percent"], 1, 100, out int threshold)
                        || !ReadPredeterminedInt(map["hp"], 0, int.MaxValue, out int recoveryHp)
                        || !ReadPredeterminedInt(map["stamina"], 0, int.MaxValue, out int recoveryStamina)
                        || (recoveryHp == 0 && recoveryStamina == 0)) return false;
                    effect = new ProfessionLowHealthRecoveryEffect(threshold, recoveryHp, recoveryStamina); return true;
                default: return false;
            }
        }
    }
}
