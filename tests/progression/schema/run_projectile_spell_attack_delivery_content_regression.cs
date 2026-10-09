using System;
using System.Collections.Generic;
using Godot;

public partial class run_projectile_spell_attack_delivery_content_regression
    : LifecycleTestSceneTree
{
    private static readonly StringName[] ProjectileSpellAttackSkillIds =
    {
        "mage_arcane_missile",
        "mage_ashen_mark",
        "mage_black_flame",
        "mage_bone_chill",
        "mage_boulder_throw",
        "mage_cinder_bolt",
        "mage_conductive_mark",
        "mage_confusion_wave",
        "mage_cryo_lock",
        "mage_death_reap",
        "mage_earthen_grasp",
        "mage_ether_pull",
        "mage_fear_whisper",
        "mage_force_lance",
        "mage_frost_bolt",
        "mage_glacial_prison",
        "mage_hex_of_frailty",
        "mage_ice_lance",
        "mage_life_drain",
        "mage_mana_burst",
        "mage_memory_spike",
        "mage_mirror_shard",
        "mage_phantasmal_blade",
        "mage_phantom_cage",
        "mage_seal_of_binding",
        "mage_shadow_bolt",
        "mage_shatter_lance",
        "mage_soul_cage",
        "mage_spark_javelin",
        "mage_spell_disjunction",
        "mage_spellbreaker",
        "mage_time_dilate",
        "mage_warding_skull",
        "mage_generated_force_needle",
    };

    private static readonly StringName[] ForceHitProjectileSpellIds =
    {
        "mage_arcane_missile",
        "mage_generated_force_needle",
    };

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
        _test.Eq(
            ProjectileSpellAttackSkillIds.Length,
            34,
            "the audited production projectile-spell declaration set should remain explicit."
        );
        foreach (StringName skillId in ProjectileSpellAttackSkillIds)
        {
            SkillDefinition skill = RequireSkill(snapshot.Skills, skillId);
            CombatSkillDefinition profile = skill?.CombatProfile;
            _test.Eq(
                profile?.AttackDeliveryKind ?? BattleSpellAttackDeliveryKind.NonWeapon,
                BattleSpellAttackDeliveryKind.ProjectileSpell,
                $"{skillId} should project its production attack_delivery_kind as projectile_spell."
            );
            _test.Eq(
                profile?.ProjectileKindTyped ?? CombatProjectileKind.None,
                CombatProjectileKind.Magical,
                $"{skillId} should retain explicit magical projectile delivery."
            );
            _test.True(
                Contains(profile?.DeliveryCategories, "spell"),
                $"{skillId} should remain an explicitly authored spell delivery."
            );
        }

        AssertNonProjectileSpell(snapshot.Skills, "mage_fireball");
        AssertNonProjectileSpell(snapshot.Skills, "mage_sandstorm");
        foreach (StringName skillId in ForceHitProjectileSpellIds)
        {
            CombatSkillDefinition profile = RequireSkill(snapshot.Skills, skillId)?.CombatProfile;
            _test.Eq(
                profile?.GetEffectiveAttackResolutionMode(0)
                    ?? CombatSkillAttackResolutionMode.Unknown,
                CombatSkillAttackResolutionMode.ForceHitNoCrit,
                $"{skillId} should keep force_hit_no_crit while retaining projectile-spell semantics."
            );
        }

        RequestTestExit(
            _test.Finish("Projectile spell attack delivery content regression")
        );
    }

    private void AssertNonProjectileSpell(
        IReadOnlyDictionary<StringName, SkillDefinition> skills,
        StringName skillId
    )
    {
        CombatSkillDefinition profile = RequireSkill(skills, skillId)?.CombatProfile;
        _test.Eq(
            profile?.AttackDeliveryKind ?? BattleSpellAttackDeliveryKind.ProjectileSpell,
            BattleSpellAttackDeliveryKind.NonWeapon,
            $"{skillId} should not become a projectile spell from range, mage tags, or magical projectile visuals alone."
        );
    }

    private SkillDefinition RequireSkill(
        IReadOnlyDictionary<StringName, SkillDefinition> skills,
        StringName skillId
    )
    {
        skills.TryGetValue(skillId, out SkillDefinition skill);
        _test.True(skill?.CombatProfile != null, $"production skill {skillId} should exist with a combat profile.");
        return skill;
    }

    private static bool Contains(
        IReadOnlyList<StringName> values,
        StringName expected
    )
    {
        foreach (StringName value in values ?? Array.Empty<StringName>())
        {
            if (value == expected)
                return true;
        }
        return false;
    }
}
