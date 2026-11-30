using Godot;
using GDictionary = Godot.Collections.Dictionary;

public sealed class WeaponProjection
{
    private static readonly StringName EmptyStringName = new("");
    private static readonly StringName UnarmedStringName = new("unarmed");
    private static readonly StringName MeleeStringName = new("melee");
    private static readonly StringName PhysicalBluntStringName = new("physical_blunt");
    private static readonly StringName OneHandedStringName = new("one_handed");
    private static readonly StringName TwoHandedStringName = new("two_handed");

    public StringName weapon_profile_kind { get; set; } = EmptyStringName;
    public StringName weapon_item_id { get; set; } = EmptyStringName;
    public StringName weapon_instance_id { get; set; } = EmptyStringName;
    public StringName weapon_profile_type_id { get; set; } = EmptyStringName;
    public StringName weapon_range_type { get; set; } = EmptyStringName;
    public StringName weapon_family { get; set; } = EmptyStringName;
    public StringName weapon_current_grip { get; set; } = EmptyStringName;
    public int weapon_attack_range { get; set; }
    public WeaponDice weapon_one_handed_dice { get; set; } = new();
    public WeaponDice weapon_two_handed_dice { get; set; } = new();
    public bool weapon_is_versatile { get; set; }
    public bool weapon_uses_two_hands { get; set; }
    public bool weapon_is_heavy { get; set; }
    public StringName weapon_physical_damage_tag { get; set; } = EmptyStringName;
    public DamageNatureKind weapon_damage_nature { get; set; }
    public WeaponMaterialKind weapon_material { get; set; }

    public WeaponProjection() { }

    internal static WeaponProjection CreateUnarmed() =>
        new()
        {
            weapon_profile_kind = BattleUnitState.ToStringName(BattleWeaponProfileKind.Unarmed),
            weapon_item_id = EmptyStringName,
            weapon_profile_type_id = UnarmedStringName,
            weapon_range_type = MeleeStringName,
            weapon_family = UnarmedStringName,
            weapon_current_grip = BattleUnitState.ToStringName(BattleWeaponGripKind.OneHanded),
            weapon_attack_range = 1,
            weapon_one_handed_dice = new WeaponDice
            {
                dice_count = 1,
                dice_sides = 4,
                flat_bonus = 0,
            },
            weapon_two_handed_dice = new WeaponDice(),
            weapon_is_versatile = false,
            weapon_uses_two_hands = false,
            weapon_physical_damage_tag = PhysicalBluntStringName,
            weapon_damage_nature = DamageNatureKind.Nonmagical,
        };

    internal static WeaponProjection FromDictionary(GDictionary projection)
    {
        if (projection == null || projection.Count == 0)
        {
            return new WeaponProjection();
        }

        StringName currentGrip = ReadStringName(projection, "weapon_current_grip");
        bool hasWeaponUsesTwoHands = projection.ContainsKey("weapon_uses_two_hands");
        bool usesTwoHands = hasWeaponUsesTwoHands
            ? ReadBool(projection, "weapon_uses_two_hands")
            : currentGrip == TwoHandedStringName;
        WeaponDice oneHandedDice = WeaponDice.FromDictionary(
            ReadDictionary(projection, "weapon_one_handed_dice")
        );
        if (!usesTwoHands && hasWeaponUsesTwoHands && currentGrip == TwoHandedStringName)
        {
            currentGrip = oneHandedDice != null && !oneHandedDice.IsEmpty()
                ? OneHandedStringName
                : EmptyStringName;
        }

        return new WeaponProjection
        {
            weapon_profile_kind = ReadStringName(projection, "weapon_profile_kind"),
            weapon_item_id = ReadStringName(projection, "weapon_item_id"),
            weapon_instance_id = ReadStringName(projection, "weapon_instance_id"),
            weapon_profile_type_id = ReadStringName(projection, "weapon_profile_type_id"),
            weapon_range_type = ReadStringName(projection, "weapon_range_type"),
            weapon_family = ReadStringName(projection, "weapon_family"),
            weapon_current_grip = currentGrip,
            weapon_attack_range = Mathf.Max(ReadInt(projection, "weapon_attack_range"), 0),
            weapon_one_handed_dice = oneHandedDice,
            weapon_two_handed_dice = WeaponDice.FromDictionary(
                ReadDictionary(projection, "weapon_two_handed_dice")
            ),
            weapon_is_versatile = ReadBool(projection, "weapon_is_versatile"),
            weapon_uses_two_hands = usesTwoHands,
            weapon_is_heavy = ReadBool(projection, "weapon_is_heavy"),
            weapon_physical_damage_tag = ReadStringName(
                projection,
                "weapon_physical_damage_tag"
            ),
            weapon_damage_nature = DamageNatureContentRules.ToDamageNatureKind(
                ReadStringName(projection, "weapon_damage_nature")
            ),
            weapon_material = WeaponMaterialContentRules.Parse(ReadStringName(projection, "weapon_material").ToString()),
        };
    }

    public WeaponProjection DuplicateState()
    {
        return new WeaponProjection
        {
            weapon_profile_kind = weapon_profile_kind,
            weapon_item_id = weapon_item_id,
            weapon_instance_id = weapon_instance_id,
            weapon_profile_type_id = weapon_profile_type_id,
            weapon_range_type = weapon_range_type,
            weapon_family = weapon_family,
            weapon_current_grip = weapon_current_grip,
            weapon_attack_range = weapon_attack_range,
            weapon_one_handed_dice = weapon_one_handed_dice?.DuplicateState() ?? new WeaponDice(),
            weapon_two_handed_dice = weapon_two_handed_dice?.DuplicateState() ?? new WeaponDice(),
            weapon_is_versatile = weapon_is_versatile,
            weapon_uses_two_hands = weapon_uses_two_hands,
            weapon_is_heavy = weapon_is_heavy,
            weapon_physical_damage_tag = weapon_physical_damage_tag,
            weapon_damage_nature = weapon_damage_nature,
            weapon_material = weapon_material,
        };
    }

    public bool IsEmpty()
    {
        return weapon_profile_kind == null || weapon_profile_kind.IsEmpty;
    }

    internal Godot.Collections.Dictionary ToDictionary()
    {
        return new Godot.Collections.Dictionary
        {
            ["weapon_profile_kind"] = weapon_profile_kind.ToString(),
            ["weapon_item_id"] = weapon_item_id.ToString(),
            ["weapon_instance_id"] = weapon_instance_id.ToString(),
            ["weapon_profile_type_id"] = weapon_profile_type_id.ToString(),
            ["weapon_range_type"] = weapon_range_type.ToString(),
            ["weapon_family"] = weapon_family.ToString(),
            ["weapon_current_grip"] = weapon_current_grip.ToString(),
            ["weapon_attack_range"] = weapon_attack_range,
            ["weapon_one_handed_dice"] = WeaponDiceProjection.Project(weapon_one_handed_dice),
            ["weapon_two_handed_dice"] = WeaponDiceProjection.Project(weapon_two_handed_dice),
            ["weapon_is_versatile"] = weapon_is_versatile,
            ["weapon_uses_two_hands"] = weapon_uses_two_hands,
            ["weapon_is_heavy"] = weapon_is_heavy,
            ["weapon_physical_damage_tag"] = weapon_physical_damage_tag.ToString(),
            ["weapon_damage_nature"] = DamageNatureContentRules
                .ToStringName(weapon_damage_nature)
                .ToString(),
            ["weapon_material"] = WeaponMaterialContentRules.ToStringName(weapon_material).ToString(),
        };
    }

    private static StringName ReadStringName(GDictionary source, string key)
    {
        if (source == null || !source.ContainsKey(key))
        {
            return EmptyStringName;
        }
        string text = source[key].AsString();
        return string.IsNullOrEmpty(text) ? EmptyStringName : new StringName(text);
    }

    private static int ReadInt(GDictionary source, string key)
    {
        return source != null && source.ContainsKey(key) ? source[key].AsInt32() : 0;
    }

    private static bool ReadBool(GDictionary source, string key)
    {
        return source != null && source.ContainsKey(key) && source[key].AsBool();
    }

    private static GDictionary ReadDictionary(GDictionary source, string key)
    {
        if (source == null || !source.ContainsKey(key))
        {
            return new GDictionary();
        }
        Variant value = source[key];
        return value.VariantType == Variant.Type.Dictionary
            ? value.AsGodotDictionary()
            : new GDictionary();
    }
}
