using Godot;

public static class BattleUiTheme
{
    // Chronicle obsidian & antique gold palette aligned with chronicle_theme.tres / chronicle_panel.tres.
    private static readonly Color PanelBg = new(0.043f, 0.050f, 0.060f, 0.94f);
    private static readonly Color PanelBgAlt = new(0.068f, 0.074f, 0.084f, 0.94f);
    private static readonly Color PanelBgDeep = new(0.028f, 0.033f, 0.040f, 0.96f);
    private static readonly Color PanelEdge = new(0.57f, 0.46f, 0.29f, 0.78f);
    private static readonly Color PanelEdgeSoft = new(0.56f, 0.46f, 0.31f, 0.42f);
    private static readonly Color PanelEdgeGlow = new(0.84f, 0.69f, 0.43f, 1.0f);
    private static readonly Color PanelShadow = new(0.0f, 0.0f, 0.0f, 0.50f);

    private static readonly Color ChipBg = new(0.085f, 0.092f, 0.105f, 0.94f);
    private static readonly Color ChipEdge = new(0.56f, 0.46f, 0.31f, 0.48f);

    private static readonly Color TextPrimary = new(0.91f, 0.88f, 0.81f, 1.0f);
    private static readonly Color TextSecondary = new(0.68f, 0.65f, 0.58f, 1.0f);
    private static readonly Color TextMuted = new(0.52f, 0.50f, 0.45f, 0.84f);
    private static readonly Color TextAccent = new(0.84f, 0.69f, 0.43f, 1.0f);

    private static readonly Color FateCalm = new(0.24f, 0.76f, 0.64f, 1.0f);
    private static readonly Color FateGate = new(0.46f, 0.66f, 0.94f, 1.0f);
    private static readonly Color FateWarning = new(0.94f, 0.66f, 0.26f, 1.0f);
    private static readonly Color FateDanger = new(0.92f, 0.36f, 0.34f, 1.0f);
    private static readonly Color FateHighThreat = new(0.92f, 0.78f, 0.38f, 1.0f);
    private static readonly Color FateMercy = new(0.36f, 0.78f, 0.92f, 1.0f);

    private static readonly Color ResourceHp = new(0.36f, 0.72f, 0.42f, 1.0f);
    private static readonly Color ResourceStamina = new(0.86f, 0.68f, 0.32f, 1.0f);
    private static readonly Color ResourceMp = new(0.34f, 0.64f, 0.88f, 1.0f);
    private static readonly Color ResourceAura = new(0.76f, 0.46f, 0.80f, 1.0f);

    private static readonly Color ApDotFill = new(0.90f, 0.75f, 0.42f, 1.0f);
    private static readonly Color ApDotEmpty = new(0.90f, 0.75f, 0.42f, 0.20f);

    private static readonly Color TimelineAllyRing = new(0.34f, 0.76f, 0.60f, 1.0f);
    private static readonly Color TimelineEnemyRing = new(0.90f, 0.34f, 0.32f, 1.0f);
    private static readonly Color TimelineActiveRing = new(0.92f, 0.76f, 0.42f, 1.0f);

    public static Color PANEL_BG() => PanelBg;

    public static Color PANEL_BG_ALT() => PanelBgAlt;

    public static Color PANEL_BG_DEEP() => PanelBgDeep;

    public static Color PANEL_EDGE() => PanelEdge;

    public static Color PANEL_EDGE_SOFT() => PanelEdgeSoft;

    public static Color PANEL_EDGE_GLOW() => PanelEdgeGlow;

    public static Color PANEL_SHADOW() => PanelShadow;

    public static Color CHIP_BG() => ChipBg;

    public static Color CHIP_EDGE() => ChipEdge;

    public static Color TEXT_PRIMARY() => TextPrimary;

    public static Color TEXT_SECONDARY() => TextSecondary;

    public static Color TEXT_MUTED() => TextMuted;

    public static Color TEXT_ACCENT() => TextAccent;

    public static Color FATE_CALM() => FateCalm;

    public static Color FATE_GATE() => FateGate;

    public static Color FATE_WARNING() => FateWarning;

    public static Color FATE_DANGER() => FateDanger;

    public static Color FATE_HIGH_THREAT() => FateHighThreat;

    public static Color FATE_MERCY() => FateMercy;

    public static Color RESOURCE_HP() => ResourceHp;

    public static Color RESOURCE_STAMINA() => ResourceStamina;

    public static Color RESOURCE_MP() => ResourceMp;

    public static Color RESOURCE_AURA() => ResourceAura;

    public static Color AP_DOT_FILL() => ApDotFill;

    public static Color AP_DOT_EMPTY() => ApDotEmpty;

    public static int TOPBAR_HEIGHT() => 48;

    public static int TOPBAR_RADIUS() => 0;

    public static int PANEL_RADIUS_LARGE() => 5;

    public static int PANEL_RADIUS_MEDIUM() => 4;

    public static int PANEL_RADIUS_SMALL() => 3;

    public static int PANEL_RADIUS_TINY() => 2;

    public static int PANEL_BORDER() => 1;

    public static int PANEL_CONTENT_MARGIN() => 10;

    public static int SKILL_SLOT_SIZE() => 72;

    public static int SKILL_GLOW_BAND_HEIGHT() => 3;

    public static int PROGRESS_BAR_HEIGHT_PRIMARY() => 20;

    public static int PROGRESS_BAR_HEIGHT_SECONDARY() => 20;

    public static int TIMELINE_ENTRY_SIZE() => 34;

    public static int TIMELINE_HP_BAND_HEIGHT() => 4;

    public static int TIMELINE_SEPARATION() => 5;

    public static Color TIMELINE_ALLY_RING() => TimelineAllyRing;

    public static Color TIMELINE_ENEMY_RING() => TimelineEnemyRing;

    public static Color TIMELINE_ACTIVE_RING() => TimelineActiveRing;

    public static float TIMELINE_INACTIVE_ALPHA() => 0.58f;

    public static int FONT_TITLE() => 18;

    public static int FONT_HEADING() => 15;

    public static int FONT_BODY() => 13;

    public static int FONT_LABEL() => 12;

    public static int FONT_CAPTION() => 11;

    public static int FONT_GLYPH() => 26;

    public static Color FateColor(StringName tone)
    {
        if (tone == "calm")
            return FateCalm;
        if (tone == "warning")
            return FateWarning;
        if (tone == "danger")
            return FateDanger;
        if (tone == "high_threat")
            return FateHighThreat;
        if (tone == "mercy")
            return FateMercy;
        return FateGate;
    }
}
