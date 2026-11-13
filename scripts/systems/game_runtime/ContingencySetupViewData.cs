using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record ContingencyStoredSpellView(
    StringName SkillId,
    int CastLevel,
    ContingencyTargetResolverKind TargetKind
);

internal sealed record ContingencyStoredSetupView(
    StringName SetupId,
    string DisplayName,
    bool Charged,
    StringName ReleaseMode,
    int MatrixLoad,
    int ReservedMpMax,
    IReadOnlyList<ContingencyStoredSpellView> StoredSpells
);

internal sealed record ContingencySetupViewData(
    StringName MemberId,
    string MemberDisplayName,
    int EffectiveMpMax,
    ContingencyStoredSetupView Setup,
    IReadOnlyList<ContingencySetupTemplateDefinition> Templates
);

internal static class ContingencySetupViewBuilder
{
    internal static ContingencySetupViewData Capture(
        PartyMemberState member,
        CharacterManagementModule characterManagement,
        IReadOnlyDictionary<StringName, ContingencySetupTemplateDefinition> templates
    )
    {
        if (member == null)
            return null;

        ContingencyMatrixSetupState stored = member.GetContingencySetupsTyped()
            .FirstOrDefault(setup => setup?.Charged == true)
            ?? member.GetContingencySetupsTyped().FirstOrDefault(setup => setup != null);
        ContingencyStoredSetupView setupView = stored == null ? null : new(
            stored.SetupId,
            stored.DisplayName,
            stored.Charged,
            stored.ReleaseMode,
            stored.MatrixLoad,
            stored.ReservedMpMax,
            Array.AsReadOnly(stored.StoredSpells.Select(spell => new ContingencyStoredSpellView(
                spell.StoredSkillId,
                spell.CastLevel,
                spell.TargetResolver?.ResolverKind ?? ContingencyTargetResolverKind.Unknown
            )).ToArray())
        );
        int effectiveMpMax = Math.Max(
            characterManagement?.GetMemberAttributeSnapshot(member.member_id)
                ?.GetValue(AttributeService.MP_MAX) ?? member.current_mp,
            0
        );
        return new(
            member.member_id,
            member.display_name,
            effectiveMpMax,
            setupView,
            Array.AsReadOnly((templates?.Values ?? Array.Empty<ContingencySetupTemplateDefinition>())
                .Where(template => template != null)
                .OrderBy(template => template.TemplateId.ToString(), StringComparer.Ordinal)
                .ToArray())
        );
    }
}
