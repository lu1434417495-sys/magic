using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class BattleUnitState
{
    private static partial class UnitCodec
    {
        private static bool ReadTemporarySkillState(Variant raw, out BattleTemporarySkillState value)
        {
            value = null;
            if (raw.VariantType != Variant.Type.Dictionary) return false;
            GDictionary map = raw.AsGodotDictionary();
            if (!HasTemporaryKeys(map, "next_grant_id", "observations", "grants")
                || !ReadPredeterminedInt(map["next_grant_id"], 0, int.MaxValue, out int nextId)
                || map["observations"].VariantType != Variant.Type.Array
                || map["grants"].VariantType != Variant.Type.Array) return false;
            var observations = map["observations"].AsGodotArray();
            var grants = map["grants"].AsGodotArray();
            if (observations.Count > 4 || grants.Count > 1) return false;
            var observed = new List<BattleObservedSkill>();
            var observedIds = new HashSet<StringName>();
            foreach (Variant entry in observations)
            {
                if (entry.VariantType != Variant.Type.Dictionary) return false;
                var item = entry.AsGodotDictionary();
                if (!HasTemporaryKeys(item, "skill_id", "level", "observed_at_tu")
                    || !ReadRequiredName(item["skill_id"], out StringName skillId) || skillId == ""
                    || !ReadPredeterminedInt(item["level"], 0, int.MaxValue, out int level)
                    || !ReadPredeterminedInt(item["observed_at_tu"], 0, int.MaxValue, out int at)
                    || !observedIds.Add(skillId)) return false;
                observed.Add(new(skillId, level, at));
            }
            var restored = new List<BattleTemporarySkillGrant>();
            var grantIds = new HashSet<string>(StringComparer.Ordinal);
            var grantKinds = new HashSet<EquipmentTemporarySkillActionKind>();
            foreach (Variant entry in grants)
            {
                if (entry.VariantType != Variant.Type.Dictionary) return false;
                var item = entry.AsGodotDictionary();
                if (!HasTemporaryKeys(item, "grant_id", "skill_id", "level", "remaining_uses", "expires_at_tu",
                    "kind", "source_binding_id", "source_equipment_instance_id", "source_effective_instance_key", "required_trait_id")
                    || !ReadRequiredName(item["grant_id"], out StringName grantId)
                    || !TryTemporaryGrantSequence(grantId.ToString(), out int sequence) || sequence > nextId
                    || !grantIds.Add(grantId.ToString())
                    || !ReadRequiredName(item["skill_id"], out StringName skillId) || skillId == ""
                    || !ReadPredeterminedInt(item["level"], 0, int.MaxValue, out int level)
                    || !ReadPredeterminedInt(item["remaining_uses"], 1, 1, out int uses)
                    || !ReadPredeterminedInt(item["expires_at_tu"], 1, int.MaxValue, out int expires)
                    || item["kind"].VariantType != Variant.Type.String
                    || !TryTemporaryGrantKind(item["kind"].AsString(), out var kind) || !grantKinds.Add(kind)
                    || !ReadRequiredName(item["source_binding_id"], out StringName binding) || binding == ""
                    || !ReadName(item["source_equipment_instance_id"], out StringName instance)
                    || !ReadName(item["source_effective_instance_key"], out StringName effective)
                    || !ReadName(item["required_trait_id"], out StringName requiredTrait)) return false;
                restored.Add(new BattleTemporarySkillGrant
                {
                    GrantId = grantId, SkillId = skillId, SkillLevel = level, RemainingUses = uses,
                    ExpiresAtTu = expires, Kind = kind, SourceBindingId = binding,
                    SourceEquipmentInstanceId = instance, SourceEffectiveInstanceKey = effective, RequiredTraitId = requiredTrait,
                });
            }
            value = BattleTemporarySkillState.RestoreValidated(nextId, observed, restored);
            return true;
        }

        private static bool HasTemporaryKeys(GDictionary map, params string[] keys)
        {
            if (map.Count != keys.Length) return false;
            foreach (string key in keys) if (!map.ContainsKey(key)) return false;
            return true;
        }

        private static bool TryTemporaryGrantSequence(string id, out int sequence)
        {
            const string prefix = "temporary_grant_";
            sequence = 0;
            if (!id.StartsWith(prefix, StringComparison.Ordinal)) return false;
            string suffix = id.Substring(prefix.Length);
            return int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out sequence)
                && sequence > 0 && sequence.ToString(CultureInfo.InvariantCulture) == suffix;
        }

        private static bool TryTemporaryGrantKind(string wire, out EquipmentTemporarySkillActionKind kind)
        {
            kind = wire switch
            {
                "Copy" => EquipmentTemporarySkillActionKind.Copy,
                "Study" => EquipmentTemporarySkillActionKind.Study,
                _ => EquipmentTemporarySkillActionKind.Review,
            };
            return kind is EquipmentTemporarySkillActionKind.Copy or EquipmentTemporarySkillActionKind.Study;
        }
    }
}
