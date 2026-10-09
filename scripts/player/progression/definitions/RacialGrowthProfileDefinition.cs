using System.Collections.Generic;
using Godot;

public sealed class RacialGrowthProfileDefinition
{
    public RacialGrowthProfileDefinition(
        StringName profileId,
        StringName raceId,
        int cap,
        IReadOnlyList<RacialGrowthStageDefinition> stages,
        int initialPoints = 18
    )
    {
        ProfileId = profileId;
        RaceId = raceId;
        Cap = cap;
        InitialPoints = initialPoints;
        Stages = IdentityDefinitionProjection.FreezeList(
            stages,
            "RacialGrowthProfileDefinition.Stages"
        );
    }

    public StringName ProfileId { get; }
    public StringName RaceId { get; }
    public int Cap { get; }
    public int InitialPoints { get; }
    public IReadOnlyList<RacialGrowthStageDefinition> Stages { get; }
}
