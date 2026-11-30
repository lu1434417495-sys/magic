using Godot;
using System.Collections.Generic;

public partial class CharacterCreationWindow
{
    private PanelContainer _creationPanel;

    private void _configure_responsive_phases()
    {
        _creationPanel = GetNode<PanelContainer>("CenterContainer/Panel");
        foreach (Control phase in new[] { name_phase, attribute_phase, race_phase, age_phase, identity_options_phase })
        {
            var children = new List<Node>();
            foreach (Node child in phase.GetChildren())
                children.Add(child);
            // The final button row remains visible even when the body scrolls.
            var scroll = new ScrollContainer
            {
                Name = "BodyScroll",
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
                SizeFlagsVertical = SizeFlags.ExpandFill,
            };
            var body = new VBoxContainer { Name = "Body", SizeFlagsHorizontal = SizeFlags.ExpandFill };
            body.AddThemeConstantOverride("separation", 12);
            phase.AddChild(scroll);
            phase.MoveChild(scroll, 0);
            scroll.AddChild(body);
            for (int i = 0; i < children.Count - 1; i++)
                children[i].Reparent(body, false);
            phase.SizeFlagsVertical = SizeFlags.ExpandFill;
            phase.VisibilityChanged += _update_creation_layout;
        }
        Resized += _update_creation_layout;
        _update_creation_layout();
    }

    private void _update_creation_layout()
    {
        if (_creationPanel == null || !IsInsideTree())
            return;
        var frame = GetNode<CenterContainer>("CenterContainer");
        bool compact = Size.X < 1500;
        bool shortViewport = Size.Y < 820;
        frame.AnchorLeft = compact ? 0.38f : 0.46f;
        frame.AnchorRight = compact ? 0.97f : 0.96f;
        frame.AnchorTop = 0.015f;
        frame.AnchorBottom = 0.985f;
        if (shade?.Material is ShaderMaterial veil)
            veil.SetShaderParameter("ui_start", frame.AnchorLeft);
        Vector2 available = new(
            Size.X * (frame.AnchorRight - frame.AnchorLeft) - 2,
            Size.Y * (frame.AnchorBottom - frame.AnchorTop) - 2
        );
        _creationPanel.CustomMinimumSize = new Vector2(
            Mathf.Max(available.X, 320),
            Mathf.Max(available.Y, 320)
        );

        var margin = _creationPanel.GetNode<MarginContainer>("Margin");
        int horizontalMargin = compact ? 12 : 18;
        int verticalMargin = shortViewport ? 8 : 18;
        margin.AddThemeConstantOverride("margin_left", horizontalMargin);
        margin.AddThemeConstantOverride("margin_right", horizontalMargin);
        margin.AddThemeConstantOverride("margin_top", verticalMargin);
        margin.AddThemeConstantOverride("margin_bottom", verticalMargin);
        content_root.AddThemeConstantOverride("separation", shortViewport ? 6 : 12);

        foreach (Control phase in new[]
        {
            name_phase, attribute_phase, race_phase, age_phase, identity_options_phase,
        })
        {
            phase.AddThemeConstantOverride("separation", shortViewport ? 8 : 16);
            int bodySeparation = phase == attribute_phase
                ? (shortViewport ? 6 : 10)
                : (shortViewport ? 8 : 14);
            phase.GetNode<VBoxContainer>("BodyScroll/Body")
                .AddThemeConstantOverride("separation", bodySeparation);
        }
        attribute_phase.GetNode<VBoxContainer>("BodyScroll/Body/AttributeList")
            .AddThemeConstantOverride("separation", shortViewport ? 4 : 6);
        foreach (PanelContainer row in _attributeRowPanels.Values)
            row.CustomMinimumSize = new Vector2(0, shortViewport ? 44 : 52);
        foreach (SpinBox threshold in _attributeThresholdSpinboxes.Values)
            threshold.CustomMinimumSize = new Vector2(104, shortViewport ? 32 : 40);
        content_root.GetNode<Control>("ChapterRule").CustomMinimumSize =
            new Vector2(0, shortViewport ? 10 : 18);
        _creationPanel.ResetSize();
    }
}
