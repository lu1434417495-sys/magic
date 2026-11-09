using System;
using System.Collections.Generic;
using Godot;

// Root-command lifetime only. Contains identities and frozen value facts, never runtime
// contexts, callbacks, Godot resources or mutable unit references; omitted from unit/save clones.
internal sealed class BattleGrantedSkillSettlementSnapshot
{
    internal StringName OwnerId { get; init; }
    internal StringName TargetId { get; init; }
    internal Vector2I? TargetCoord { get; init; }
    internal StringName BindingId { get; init; }
    internal StringName SourceInstanceId { get; init; }
    internal StringName EffectiveSourceKey { get; init; }
    internal StringName GrantedActionId { get; init; }
    internal StringName SkillId { get; init; }
    internal StringName SkillEntryId { get; init; }
    internal IReadOnlyList<StringName> TargetUnitIds { get; init; } = Array.Empty<StringName>();
    internal int DamagedTargetCount { get; init; }
    internal int KilledTargetCount { get; init; }
    internal int HpDamageDealt { get; init; }
    internal int MovedTargetCount { get; init; }
    internal int UnmovedTargetCount { get; init; }
}
