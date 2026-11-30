using System;
using System.Collections.Generic;
#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif

internal enum EquipmentSlotKind
{
    Unknown = 0,
    MainHand,
    OffHand,
    Head,
    Body,
    Hands,
    Feet,
    Cloak,
    Necklace,
    Ring1,
    Ring2,
    SpecialTrinket,
    Badge,
}

public static class EquipmentRules
{
    private const string MainHandId = "main_hand";
    private const string OffHandId = "off_hand";
    private const string HeadId = "head";
    private const string BodyId = "body";
    private const string HandsId = "hands";
    private const string FeetId = "feet";
    private const string CloakId = "cloak";
    private const string NecklaceId = "necklace";
    private const string Ring1Id = "ring_1";
    private const string Ring2Id = "ring_2";
    private const string SpecialTrinketId = "special_trinket";
    private const string BadgeId = "badge";
    private static readonly StringName EmptySlotName = "";
    private static readonly StringName MainHandName = MainHandId;
    private static readonly StringName OffHandName = OffHandId;
    private static readonly StringName HeadName = HeadId;
    private static readonly StringName BodyName = BodyId;
    private static readonly StringName HandsName = HandsId;
    private static readonly StringName FeetName = FeetId;
    private static readonly StringName CloakName = CloakId;
    private static readonly StringName NecklaceName = NecklaceId;
    private static readonly StringName Ring1Name = Ring1Id;
    private static readonly StringName Ring2Name = Ring2Id;
    private static readonly StringName SpecialTrinketName = SpecialTrinketId;
    private static readonly StringName BadgeName = BadgeId;

    private static readonly StringName[] AllSlotIds =
    {
        MainHandName,
        OffHandName,
        HeadName,
        BodyName,
        HandsName,
        FeetName,
        CloakName,
        NecklaceName,
        Ring1Name,
        Ring2Name,
        SpecialTrinketName,
        BadgeName,
    };

    private static readonly Dictionary<StringName, EquipmentSlotKind> SlotKindByName = new()
    {
        [MainHandName] = EquipmentSlotKind.MainHand,
        [OffHandName] = EquipmentSlotKind.OffHand,
        [HeadName] = EquipmentSlotKind.Head,
        [BodyName] = EquipmentSlotKind.Body,
        [HandsName] = EquipmentSlotKind.Hands,
        [FeetName] = EquipmentSlotKind.Feet,
        [CloakName] = EquipmentSlotKind.Cloak,
        [NecklaceName] = EquipmentSlotKind.Necklace,
        [Ring1Name] = EquipmentSlotKind.Ring1,
        [Ring2Name] = EquipmentSlotKind.Ring2,
        [SpecialTrinketName] = EquipmentSlotKind.SpecialTrinket,
        [BadgeName] = EquipmentSlotKind.Badge,
    };

    public static IReadOnlyList<StringName> GetAllSlotIdsTyped()
    {
        return new List<StringName>(AllSlotIds);
    }

    public static bool IsValidSlot(StringName slot_id)
    {
        return ToSlotKind(slot_id) != EquipmentSlotKind.Unknown;
    }

#if !CONTENT_JSON_OFFLINE
    internal static bool IsActiveEquipmentEntry(
        StringName entrySlotId,
        EquipmentState equipment,
        EquipmentEntryState entry,
        ItemDefinition itemDefinition
    )
    {
        if (
            equipment == null
            || entry == null
            || entry.IsEmpty()
            || itemDefinition == null
            || !itemDefinition.IsEquipment()
        )
        {
            return false;
        }
        EquipmentInstanceState instance = entry.GetEquipmentInstance();
        return instance != null
            && instance.current_durability > 0
            && HasValidEquipmentPlacement(entrySlotId, equipment, itemDefinition);
    }

    internal static bool HasValidEquipmentPlacement(
        StringName entrySlotId,
        EquipmentState equipment,
        ItemDefinition itemDefinition
    )
    {
        if (equipment == null || itemDefinition == null)
            return false;
        bool entrySlotAllowed = false;
        foreach (StringName allowedSlotId in itemDefinition.GetEquipmentSlotIdsTyped())
        {
            if (allowedSlotId != entrySlotId)
                continue;
            entrySlotAllowed = true;
            break;
        }
        if (!entrySlotAllowed)
            return false;
        IReadOnlyList<StringName> expected = itemDefinition.GetFinalOccupiedSlotIdsTyped(entrySlotId);
        IReadOnlyList<StringName> occupied = equipment.GetOccupiedSlotIdsForEntryTyped(entrySlotId);
        if (expected.Count == 0 || occupied.Count != expected.Count)
            return false;
        var actual = new HashSet<StringName>(occupied);
        if (actual.Count != expected.Count)
            return false;
        foreach (StringName slotId in expected)
            if (!actual.Contains(slotId))
                return false;
        return true;
    }
#endif

    public static IReadOnlyList<StringName> NormalizeSlotIdsTyped(
        IEnumerable<StringName> values
    )
    {
        var normalized = new List<StringName>();
        var seen = new HashSet<EquipmentSlotKind>();
        if (values == null)
            return normalized;
        foreach (StringName value in values)
            AddNormalizedSlotKind(normalized, seen, ToSlotKind(value));
        return normalized;
    }

    public static IReadOnlyList<StringName> NormalizeSlotIdsTyped(
        IEnumerable<string> values
    )
    {
        var normalized = new List<StringName>();
        var seen = new HashSet<EquipmentSlotKind>();
        if (values == null)
            return normalized;
        foreach (string value in values)
        {
            if (string.IsNullOrEmpty(value))
                continue;
            AddNormalizedSlotKind(normalized, seen, ToSlotKind(value));
        }
        return normalized;
    }

    private static void AddNormalizedSlotKind(
        List<StringName> normalized,
        HashSet<EquipmentSlotKind> seen,
        EquipmentSlotKind slotKind
    )
    {
        if (slotKind == EquipmentSlotKind.Unknown || !seen.Add(slotKind))
            return;
        normalized.Add(ToStringName(slotKind));
    }

    public static string GetSlotLabel(StringName slot_id)
    {
        return ToSlotKind(SkillContentNameRules.Normalize(slot_id)) switch
        {
            EquipmentSlotKind.MainHand => "主手",
            EquipmentSlotKind.OffHand => "副手",
            EquipmentSlotKind.Head => "头部",
            EquipmentSlotKind.Body => "身躯",
            EquipmentSlotKind.Hands => "手部",
            EquipmentSlotKind.Feet => "脚部",
            EquipmentSlotKind.Cloak => "披风",
            EquipmentSlotKind.Necklace => "项链",
            EquipmentSlotKind.Ring1 => "戒指一",
            EquipmentSlotKind.Ring2 => "戒指二",
            EquipmentSlotKind.SpecialTrinket => "特殊饰品",
            EquipmentSlotKind.Badge => "徽章",
            _ => slot_id.ToString(),
        };
    }

    internal static EquipmentSlotKind ToSlotKind(StringName value)
    {
        if (value is null)
            throw new NullReferenceException();
        return SlotKindByName.TryGetValue(value, out EquipmentSlotKind kind)
            ? kind
            : EquipmentSlotKind.Unknown;
    }

    private static EquipmentSlotKind ToSlotKind(string value)
    {
        return value switch
        {
            MainHandId => EquipmentSlotKind.MainHand,
            OffHandId => EquipmentSlotKind.OffHand,
            HeadId => EquipmentSlotKind.Head,
            BodyId => EquipmentSlotKind.Body,
            HandsId => EquipmentSlotKind.Hands,
            FeetId => EquipmentSlotKind.Feet,
            CloakId => EquipmentSlotKind.Cloak,
            NecklaceId => EquipmentSlotKind.Necklace,
            Ring1Id => EquipmentSlotKind.Ring1,
            Ring2Id => EquipmentSlotKind.Ring2,
            SpecialTrinketId => EquipmentSlotKind.SpecialTrinket,
            BadgeId => EquipmentSlotKind.Badge,
            _ => EquipmentSlotKind.Unknown,
        };
    }

    internal static StringName ToStringName(EquipmentSlotKind kind)
    {
        return kind switch
        {
            EquipmentSlotKind.MainHand => MainHandName,
            EquipmentSlotKind.OffHand => OffHandName,
            EquipmentSlotKind.Head => HeadName,
            EquipmentSlotKind.Body => BodyName,
            EquipmentSlotKind.Hands => HandsName,
            EquipmentSlotKind.Feet => FeetName,
            EquipmentSlotKind.Cloak => CloakName,
            EquipmentSlotKind.Necklace => NecklaceName,
            EquipmentSlotKind.Ring1 => Ring1Name,
            EquipmentSlotKind.Ring2 => Ring2Name,
            EquipmentSlotKind.SpecialTrinket => SpecialTrinketName,
            EquipmentSlotKind.Badge => BadgeName,
            _ => EmptySlotName,
        };
    }
}
