using Godot;

public sealed class PassiveSourceContext
{
    public PartyMemberState member_state;
    public UnitProgress unit_progress;
    public System.Collections.Generic.IReadOnlyList<ActiveProfessionFeature> profession_features =
        System.Array.Empty<ActiveProfessionFeature>();

    public RaceDefinition race_def;
    public SubraceDefinition subrace_def;
    public BloodlineDefinition bloodline_def;
    public BloodlineStageDefinition bloodline_stage_def;
    public AscensionDefinition ascension_def;
    public AscensionStageDefinition ascension_stage_def;
}
