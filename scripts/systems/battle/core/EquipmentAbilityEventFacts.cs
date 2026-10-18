using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Values an equipment-ability event captured when it fired, read by condition facts
/// (<c>hp_damage</c>, <c>skill_id</c>, kill provenance...). Holds no battle state or
/// runtime reference: live reads (HP, statuses, summons, the battle's TU) go through the
/// condition domain's explicitly injected state. The facts are consumed synchronously by
/// the event's own reactions; collections are not copied because they never outlive it.
/// </summary>
internal readonly struct EquipmentAbilityEventFacts
{
    internal static EquipmentAbilityEventFacts None => new(false);

    // Stored as TU + 1 so that default(EquipmentAbilityEventFacts) carries no event TU.
    private readonly int _eventTuPlusOne;
    internal readonly bool CriticalHit;
    internal readonly int RawDamage;
    internal readonly int HpDamage;
    internal readonly int OriginalTypeHpDamage;
    internal readonly BattleAttackActionContext AttackAction;
    internal readonly int HpBefore;
    internal readonly StringName DamageTag;
    internal readonly bool IsEquipmentGenerated;
    internal readonly bool IsSelfDamage;
    internal readonly int SkillDamagedTargetCount;
    internal readonly int SkillKilledTargetCount;
    internal readonly int SkillHpDamageDealt;
    internal readonly int SkillMovedTargetCount;
    internal readonly int SkillUnmovedTargetCount;
    internal readonly BattleKillProvenance KillProvenance;
    internal readonly BattleEquipmentTargetMarkState ExpiredTargetMark;
    internal readonly StringName SkillId;
    internal readonly StringName SaveTag;
    internal readonly IReadOnlyList<StringName> EffectCategories;
    internal readonly BattleDamageOriginKind DamageOriginKind;
    internal readonly StringName EnteredUnitId;

    internal EquipmentAbilityEventFacts(
        bool criticalHit,
        int rawDamage = 0,
        int hpDamage = 0,
        int hpBefore = 0,
        StringName damageTag = default,
        bool isEquipmentGenerated = false,
        bool isSelfDamage = false,
        int skillDamagedTargetCount = 0,
        int skillKilledTargetCount = 0,
        int skillHpDamageDealt = 0,
        int skillMovedTargetCount = 0,
        int skillUnmovedTargetCount = 0,
        BattleKillProvenance killProvenance = default,
        BattleEquipmentTargetMarkState expiredTargetMark = null,
        StringName skillId = default,
        StringName saveTag = default,
        IReadOnlyList<StringName> effectCategories = null,
        BattleDamageOriginKind damageOriginKind = BattleDamageOriginKind.Unknown,
        StringName enteredUnitId = default,
        int originalTypeHpDamage = 0,
        BattleAttackActionContext attackAction = null,
        int eventTu = -1
    )
    {
        _eventTuPlusOne = Math.Max(eventTu, -1) + 1;
        CriticalHit = criticalHit;
        RawDamage = Math.Max(rawDamage, 0);
        HpDamage = Math.Max(hpDamage, 0);
        OriginalTypeHpDamage = Math.Max(originalTypeHpDamage, 0);
        AttackAction = attackAction;
        HpBefore = Math.Max(hpBefore, 0);
        DamageTag = ProgressionDataUtils.to_string_name(damageTag);
        IsEquipmentGenerated = isEquipmentGenerated;
        IsSelfDamage = isSelfDamage;
        SkillDamagedTargetCount = Math.Max(skillDamagedTargetCount, 0);
        SkillKilledTargetCount = Math.Max(skillKilledTargetCount, 0);
        SkillHpDamageDealt = Math.Max(skillHpDamageDealt, 0);
        SkillMovedTargetCount = Math.Max(skillMovedTargetCount, 0);
        SkillUnmovedTargetCount = Math.Max(skillUnmovedTargetCount, 0);
        KillProvenance = killProvenance;
        ExpiredTargetMark = expiredTargetMark;
        SkillId = ProgressionDataUtils.to_string_name(skillId);
        SaveTag = ProgressionDataUtils.to_string_name(saveTag);
        EffectCategories = effectCategories ?? Array.Empty<StringName>();
        DamageOriginKind = damageOriginKind;
        EnteredUnitId = ProgressionDataUtils.to_string_name(enteredUnitId);
    }

    /// <summary>The event's own TU, or -1 when the event reads the injected battle's TU.</summary>
    internal int EventTu => _eventTuPlusOne - 1;

    /// <summary>The same facts stamped with the event's own TU.</summary>
    internal EquipmentAbilityEventFacts WithEventTu(int eventTu) =>
        new(
            CriticalHit,
            RawDamage,
            HpDamage,
            HpBefore,
            DamageTag,
            IsEquipmentGenerated,
            IsSelfDamage,
            SkillDamagedTargetCount,
            SkillKilledTargetCount,
            SkillHpDamageDealt,
            SkillMovedTargetCount,
            SkillUnmovedTargetCount,
            KillProvenance,
            ExpiredTargetMark,
            SkillId,
            SaveTag,
            EffectCategories,
            DamageOriginKind,
            EnteredUnitId,
            OriginalTypeHpDamage,
            AttackAction,
            eventTu
        );
}
