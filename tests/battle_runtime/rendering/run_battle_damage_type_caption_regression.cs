using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Focused shared-caption fixture. It exercises committed damage metadata and
// the production caption node; it does not resolve or mutate battle gameplay.
public partial class run_battle_damage_type_caption_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private readonly List<BattleDamageCaption> _captions = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            AssertFrozenAggregation();
            Root.ContentScaleSize = Vector2I.Zero;
            Root.Size = new Vector2I(1280, 720);
            AssertCaptionTypes();
            await Frames(2);
            await Capture();
        }
        catch (Exception exception)
        {
            _test.Fail($"Damage type caption regression: {exception}");
        }
        finally
        {
            foreach (BattleDamageCaption caption in _captions) caption.QueueFree();
            await Frames(2);
            RequestTestExit(_test.Finish("Battle damage type caption regression"));
        }
    }

    private void AssertFrozenAggregation()
    {
        var sourceEvents = new[]
        {
            Damage("force", 7, 1),
            Damage("fire", 0, 4),
            Damage("force", 3, 2),
        };
        var source = new AttackEffectResolutionResult { DamageEvents = sourceEvents };
        BattleDamagePresentation frozen = BattleDamagePresentation.From(source);

        sourceEvents[0] = Damage("poison", 99, 99);
        source.DamageEvents = Array.Empty<DamageEventResult>();

        _test.Eq(frozen.Components.Count, 2,
            "Damage presentation aggregates repeated committed types.");
        BattleDamageComponent force = frozen.Components.Single(component => component.Kind == DamageTagKind.Force);
        BattleDamageComponent fire = frozen.Components.Single(component => component.Kind == DamageTagKind.Fire);
        _test.Eq(force.HpDamage, 10, "Force HP damage is aggregated before the source can change.");
        _test.Eq(force.ShieldAbsorbed, 3, "Force shield absorption is aggregated independently.");
        _test.Eq(fire.HpDamage, 0, "A shield-only component retains zero HP damage.");
        _test.Eq(fire.ShieldAbsorbed, 4, "A shield-only component retains its committed type.");
    }

    private void AssertCaptionTypes()
    {
        BattleDamageCaption physical = Add("物理斩击", new(180, 250),
            new BattleDamageComponent(DamageTagKind.PhysicalSlash, 12, 0));
        BattleDamageCaption force = Add("力场", new(410, 250),
            new BattleDamageComponent(DamageTagKind.Force, 12, 0));
        BattleDamageCaption fire = Add("火焰", new(640, 250),
            new BattleDamageComponent(DamageTagKind.Fire, 12, 0));
        BattleDamageCaption freeze = Add("寒冰", new(870, 250),
            new BattleDamageComponent(DamageTagKind.Freeze, 12, 0));
        BattleDamageCaption lightning = Add("闪电", new(1100, 250),
            new BattleDamageComponent(DamageTagKind.Lightning, 12, 0));
        BattleDamageCaption mixed = Add("混合", new(410, 520),
            new BattleDamageComponent(DamageTagKind.PhysicalPierce, 8, 0),
            new BattleDamageComponent(DamageTagKind.Fire, 4, 3));
        BattleDamageCaption shield = Add("力场护盾", new(780, 520),
            new BattleDamageComponent(DamageTagKind.Force, 0, 9));
        BattleDamageCaption neutral = AddCaption("无元数据", "−12", new(1100, 520), "", null);
        BattleDamageCaption zeroForce = Add("零伤害分量", new(-500, -500),
            new BattleDamageComponent(DamageTagKind.Freeze, 12, 0),
            new BattleDamageComponent(DamageTagKind.Force, 0, 0));

        var typed = new[] { physical, force, fire, freeze, lightning };
        string[] labels = { "斩击", "力场", "火焰", "寒冰", "闪电" };
        for (int index = 0; index < typed.Length; index++)
        {
            Label details = typed[index].GetNodeOrNull<Label>("Details");
            _test.True(details != null && details.Text.Contains(labels[index]),
                $"{labels[index]} caption exposes its Chinese damage type.");
        }

        Color physicalColor = MainColor(physical);
        Color forceColor = MainColor(force);
        Color fireColor = MainColor(fire);
        Color freezeColor = MainColor(freeze);
        Color lightningColor = MainColor(lightning);
        _test.False(physicalColor.IsEqualApprox(forceColor),
            "Physical and force damage use visibly distinct main-number colors.");
        _test.False(forceColor.IsEqualApprox(fireColor), "Force and fire colors remain distinct.");
        _test.False(fireColor.IsEqualApprox(freezeColor), "Fire and freeze colors remain distinct.");
        _test.False(freezeColor.IsEqualApprox(lightningColor), "Freeze and lightning colors remain distinct.");

        Label mixedDetails = mixed.GetNodeOrNull<Label>("Details");
        _test.True(mixedDetails != null
            && mixedDetails.Text.Contains("混合")
            && mixedDetails.Text.Contains("穿刺 −8")
            && mixedDetails.Text.Contains("火焰 −4")
            && mixedDetails.Text.Contains("护盾−3"),
            "Mixed captions expose per-type HP and shield amounts.");
        _test.True(MainColor(mixed).IsEqualApprox(MainColor(neutral)),
            "Mixed damage keeps the neutral main-number color.");
        _test.False(MainColor(mixed).IsEqualApprox(forceColor),
            "Mixed damage is not misrepresented as pure force damage.");

        Label shieldDetails = shield.GetNodeOrNull<Label>("Details");
        _test.True(shieldDetails != null && shieldDetails.Text.Contains("力场"),
            "Shield-only damage retains its type in the details.");
        _test.False(MainColor(shield).IsEqualApprox(forceColor),
            "Shield-only results use the shield number color instead of the force HP color.");
        _test.True(neutral.GetNodeOrNull<Label>("Details") == null,
            "Captions without damage metadata remain neutral.");
        Label zeroDetails = zeroForce.GetNodeOrNull<Label>("Details");
        _test.True(MainColor(zeroForce).IsEqualApprox(freezeColor)
            && zeroDetails?.Text.Contains("寒冰") == true
            && zeroDetails.Text.Contains("混合") == false
            && zeroDetails.Text.Contains("力场") == false,
            "A zero-damage force component does not recolor or relabel positive freeze damage.");
    }

    private BattleDamageCaption Add(string displayName, Vector2 anchor,
        params BattleDamageComponent[] components)
    {
        int hpDamage = components.Sum(component => component.HpDamage);
        int shieldAbsorbed = components.Sum(component => component.ShieldAbsorbed);
        string text = hpDamage > 0 ? $"−{hpDamage}"
            : shieldAbsorbed > 0 ? $"护盾 −{shieldAbsorbed}" : "抵消";
        return AddCaption(displayName, text, anchor, "", new BattleDamagePresentation(components));
    }

    private BattleDamageCaption AddCaption(string displayName, string text, Vector2 anchor,
        string details, BattleDamagePresentation damage)
    {
        BattleDamageCaption caption = BattleDamageCaption.Create(displayName, text, anchor, details, damage);
        Root.AddChild(caption);
        _captions.Add(caption);
        return caption;
    }

    private static Color MainColor(BattleDamageCaption caption) => caption.GetThemeColor("font_color");

    private static DamageEventResult Damage(StringName tag, int hpDamage, int shieldAbsorbed) => new()
    {
        DamageTag = tag,
        HpDamage = hpDamage,
        ShieldAbsorbed = shieldAbsorbed,
    };

    private async Task Capture()
    {
        string directory = OS.GetEnvironment("MAGIC_DAMAGE_TYPE_CAPTION_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.GetSize(), new Vector2I(1280, 720), "Native comparison capture is 1280x720.");
        _test.Eq(image.SavePng(Path.Combine(directory, "damage_type_caption_comparison.png")),
            Error.Ok, "Native damage-type comparison capture saved.");
    }

    private async Task Frames(int count)
    {
        for (int index = 0; index < count; index++)
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }
}
