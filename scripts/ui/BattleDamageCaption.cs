using System;
using System.Linq;
using Godot;

/// <summary>Shared damage typography and motion; the action owns timing and node cleanup.</summary>
public partial class BattleDamageCaption : Label
{
    private const float OverlapThresholdX = 32.0f;
    private const float OverlapThresholdY = 64.0f;
    private const float MinVerticalClearance = 62.0f;
    private const float StaggerStepCompact = 68.0f;
    private const float StaggerStepWithDetails = 92.0f;
    private const int MaxStaggerSlots = 6;

    private Vector2 _anchor;
    private Label _details;
    private float _staggerOffsetY;
    private float _lastProgress;

    internal static BattleDamageCaption Create(string name, string text, Vector2 anchor, string details = "",
        BattleDamagePresentation damage = null)
    {
        var components = damage?.Components ?? Array.Empty<BattleDamageComponent>();
        // Zero/immune components must not recolor a positive component of another
        // type. Keep their type only when the entire result dealt no damage.
        var active = components.Where(component =>
            component.HpDamage > 0
            || component.ShieldAbsorbed > 0
            || component.TemporaryHpAbsorbed > 0).ToArray();
        var shown = active.Length > 0 ? active : components.ToArray();
        bool hpDamage = active.Any(component => component.HpDamage > 0);
        bool shieldOnly = !hpDamage && active.Any(component => component.ShieldAbsorbed > 0);
        bool temporaryHpOnly =
            !hpDamage
            && !shieldOnly
            && active.Any(component => component.TemporaryHpAbsorbed > 0);
        if (temporaryHpOnly)
        {
            int absorbed = active.Sum(component => component.TemporaryHpAbsorbed);
            text = $"临时生命 −{absorbed}";
        }
        Color neutral = new(1, 0.99f, 0.94f);
        Color typeColor = shown.Length == 1 ? TypeColor(shown[0].Kind) : neutral;
        string typeDetails = shown.Length == 1 ? TypeLabel(shown[0].Kind)
            : shown.Length > 1 ? "混合：" + string.Join(" + ", shown.Select(ComponentText)) : "";
        if (typeDetails.Length > 0) details = string.IsNullOrEmpty(details) ? typeDetails : typeDetails + " · " + details;
        var caption = new BattleDamageCaption
        {
            Name = name, Text = text, Size = new Vector2(310, 60),
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore, ZAsRelative = false, ZIndex = 4094,
            _anchor = anchor,
        };
        caption.AddThemeFontSizeOverride("font_size", 44);
        caption.AddThemeColorOverride(
            "font_color",
            hpDamage
                ? typeColor
                : shieldOnly
                    ? new Color("8fe7ff")
                    : temporaryHpOnly
                        ? new Color("ffe6a6")
                        : neutral
        );
        caption.AddThemeColorOverride("font_outline_color", new Color(0.025f, 0.018f, 0.015f));
        caption.AddThemeConstantOverride("outline_size", 8);
        if (!string.IsNullOrEmpty(details))
        {
            caption._details = new Label
            {
                Name = "Details", Text = details, Size = new Vector2(310, 32),
                HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore,
            };
            caption._details.AddThemeFontSizeOverride("font_size", 22);
            caption._details.AddThemeColorOverride("font_color", shown.Length > 0 ? typeColor : new Color(1, 0.85f, 0.53f));
            caption._details.AddThemeColorOverride("font_outline_color", new Color(0.025f, 0.018f, 0.015f));
            caption._details.AddThemeConstantOverride("outline_size", 5);
            caption.AddChild(caption._details);
        }
        caption.Seek(0);
        return caption;
    }

    private static string ComponentText(BattleDamageComponent component)
    {
        string text = TypeLabel(component.Kind);
        if (component.HpDamage > 0) text += $" −{component.HpDamage}";
        if (component.ShieldAbsorbed > 0) text += $" 护盾−{component.ShieldAbsorbed}";
        if (component.TemporaryHpAbsorbed > 0)
            text += $" 临时生命−{component.TemporaryHpAbsorbed}";
        return text;
    }

    private static string TypeLabel(DamageTagKind kind) => kind switch
    {
        DamageTagKind.PhysicalSlash => "斩击",
        DamageTagKind.PhysicalPierce => "穿刺",
        DamageTagKind.PhysicalBlunt => "钝击",
        DamageTagKind.Fire => "火焰",
        DamageTagKind.Freeze => "寒冰",
        DamageTagKind.Lightning => "闪电",
        DamageTagKind.NegativeEnergy => "负能量",
        DamageTagKind.Force => "力场",
        DamageTagKind.Psychic => "心灵",
        DamageTagKind.Radiant => "光耀",
        DamageTagKind.Thunder => "雷鸣",
        DamageTagKind.Magic => "魔法",
        DamageTagKind.Acid => "强酸",
        DamageTagKind.Poison => "毒素",
        _ => "伤害",
    };

    private static Color TypeColor(DamageTagKind kind) => kind switch
    {
        DamageTagKind.Fire => new("ffad72"),
        DamageTagKind.Freeze => new("83e8ff"),
        DamageTagKind.Lightning => new("fff278"),
        DamageTagKind.NegativeEnergy => new("c59cde"),
        DamageTagKind.Force => new("c4a0ff"),
        DamageTagKind.Psychic => new("ff9ed6"),
        DamageTagKind.Radiant => new("ffe2a0"),
        DamageTagKind.Thunder => new("a8bfff"),
        DamageTagKind.Magic => new("86b4ff"),
        DamageTagKind.Acid => new("d8ef78"),
        DamageTagKind.Poison => new("93d988"),
        _ => new(1, 0.99f, 0.94f),
    };

    public override void _EnterTree()
    {
        base._EnterTree();
        _staggerOffsetY = ResolveSimultaneousStaggerOffset();
        Seek(_lastProgress);
    }

    private float ResolveSimultaneousStaggerOffset()
    {
        Node parent = GetParent();
        if (parent == null)
            return 0.0f;

        float candidate = 0.0f;
        for (int attempt = 0; attempt < MaxStaggerSlots; attempt++)
        {
            float collisionStep = 0.0f;
            foreach (Node child in parent.GetChildren())
            {
                if (
                    child == this
                    || child is not BattleDamageCaption sibling
                    || !GodotObject.IsInstanceValid(sibling)
                    || !sibling.Visible
                    || sibling._lastProgress >= 0.85f
                )
                {
                    continue;
                }
                if (
                    MathF.Abs(sibling._anchor.X - _anchor.X) > OverlapThresholdX
                    || MathF.Abs(sibling._anchor.Y - _anchor.Y) > OverlapThresholdY
                )
                {
                    continue;
                }
                float requiredGap = sibling._details != null ? StaggerStepWithDetails : StaggerStepCompact;
                if (MathF.Abs(sibling._staggerOffsetY - candidate) < MinVerticalClearance)
                {
                    collisionStep = MathF.Max(collisionStep, sibling._staggerOffsetY + requiredGap - candidate);
                }
            }
            if (collisionStep <= 0.0f)
                return candidate;
            candidate += collisionStep;
        }
        return candidate;
    }

    internal void Seek(float progress)
    {
        float p = Math.Clamp(progress, 0, 1);
        _lastProgress = p;
        float rise = 10 * (1 - (1 - p) * (1 - p));
        float width = Math.Max(310, GetCombinedMinimumSize().X);
        Size = new Vector2(width, 60);
        PivotOffset = new Vector2(width * 0.5f, 60);
        Position = _anchor + new Vector2(-width * 0.5f, -112 - _staggerOffsetY - rise);
        float pop = Math.Max(0, 1 - p / 0.17f);
        Scale = Vector2.One * (1 + 0.18f * pop * pop);
        Modulate = new Color(1, 1, 1, 1 - Math.Max(0, (p - 0.78f) / 0.22f));
        if (_details != null)
        {
            float detailWidth = Math.Max(310, _details.GetCombinedMinimumSize().X);
            _details.Size = new Vector2(detailWidth, 32);
            _details.Position = new Vector2((width - detailWidth) * 0.5f, 64);
        }
    }
}
