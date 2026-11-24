using System;
using System.Linq;
using System.Collections.Generic;
using Godot;

internal sealed partial class BattleSkillExecutionOrchestrator
{
    private sealed class EquipmentSpellScope : IDisposable
    {
        private readonly BattleUnitState _unit;
        private readonly BattleEquipmentSpellCast _previous;
        internal EquipmentSpellScope(BattleUnitState unit, BattleEquipmentSpellCast cast)
        {
            _unit = unit;
            _previous = unit?.EquipmentSpellCast;
            if (unit != null) unit.EquipmentSpellCast = cast;
        }
        public void Dispose() { if (_unit != null) _unit.EquipmentSpellCast = _previous; }
    }

    private EquipmentSpellScope BeginEquipmentSpell(BattleUnitState unit, BattleCommand command,
        SkillDefinition skill, BattleSkillResolutionPolicy policy)
        => new(unit, CaptureEquipmentInsightCommandCast(unit, command, skill, policy));

    internal BattleEquipmentSpellCast CaptureEquipmentInsightCommandCast(BattleUnitState unit, BattleCommand command)
    {
        var skill = Runtime?.GetSkillDefinitionTyped(command?.skill_id ?? new StringName(""));
        var policy = skill?.CombatProfile == null ? null : Runtime._skill_resolution_rules.BuildSkillResolutionPolicy(
            skill, unit, command.skill_variant_id,
            _normalize_target_unit_ids(command, skill.CombatProfile.AllowRepeatTarget));
        return CaptureEquipmentInsightCommandCast(unit, command, skill, policy);
    }

    private BattleEquipmentSpellCast CaptureEquipmentInsightCommandCast(BattleUnitState unit, BattleCommand command,
        SkillDefinition skill, BattleSkillResolutionPolicy policy)
    {
        var cast = BattleEquipmentSpellRules.Capture(
            Runtime?._equipment_ability_runtime_service, unit, skill, policy?.EffectDefinitions,
            RtState()?.timeline?.current_tu ?? 0, command?.equipment_spell_modifier_id ?? new StringName(""));
        cast.IsEquipmentTriggered = IsEquipmentSkillCommand(command);
        cast.PreparedModifierId = command?.equipment_prepared_spell_modifier_id ?? new StringName("");
        cast.PreparedBaseMpCost = skill?.CombatProfile == null ? 0 : BattleTargetSlotCostRules.Resolve(
            skill.CombatProfile, _get_unit_skill_level(unit, skill.SkillId),
            Math.Max(1, _normalize_target_unit_ids(command, skill.CombatProfile.AllowRepeatTarget).Count)).MpCost;
        if (cast.IsEquipmentTriggered) cast.IsSpell = false;
        if (cast.IsEquipmentTriggered && unit != null)
        {
            var mindRead = Runtime._equipment_ability_runtime_service.CollectActiveBindings(unit)
                .Select(b => EquipmentMindReadRules.FindProfile(b.Binding, skill.SkillId)).FirstOrDefault(p => p != null);
            if (mindRead != null) cast.HostilePrimaryEffects = new[] { EquipmentMindReadRules.CreateSaveEffect(mindRead) };
        }
        cast.InsightRequestedTargetId = command?.equipment_insight_target_id ?? new StringName("");
        if (unit != null && command != null && skill?.CombatProfile != null && policy != null
            && cast.Sources.Any(s => s.Modifier.InsightDurationTu > 0))
        {
            IEnumerable<BattleUnitState> targets;
            if (policy.RoutesToUnitTargeting || policy.GroundCastVariantDefinition == null)
                targets = _validate_unit_skill_targets_result(unit, command, skill, policy.UnitExecutionCastVariantDefinition).TargetUnits;
            else
            {
                var ground = Runtime.ValidateGroundSkillCommandResultTyped(unit, skill, policy.GroundCastVariantDefinition, command);
                if (!ground.Allowed) targets = Array.Empty<BattleUnitState>();
                else
                {
                    var area = _skillPreviewService.PreviewGroundEffectBarrierClipContext(new BattleUnitReadView(unit),
                        skill, policy.GroundCastVariantDefinition, ground.TargetCoords);
                    cast.HostilePrimaryEffects = BattleEquipmentSpellEffectRules.HostilePrimaryEffects(skill, area.UnitEffectDefinitions);
                    var targetIds = Runtime.CollectGroundPreviewUnitIdsTyped(unit, skill,
                        area.UnitEffectDefinitions, area.UnitEffectCoords);
                    targets = targetIds.Select(id => RtState().GetUnit(id));
                }
            }
            targets = (targets ?? Array.Empty<BattleUnitState>()).Where(t => t != null
                && BattleObservationRules.CanTarget(RtState(), Runtime.GetGridService(), unit, t));
            BattleEquipmentInsightRules.Freeze(unit, cast, targets,
                command.target_unit_id, command.target_coord == new Vector2I(-1, -1) ? unit.GetAnchorCoord() : command.target_coord,
                RtState()?.timeline?.current_tu ?? 0);
        }
        return cast;
    }

    // Cost commitment reveals an ordinary caster. Freeze personal visibility after
    // that reveal, before the first effect or reaction can move either participant.
    internal void CaptureCommittedTemporarySkillObservations(BattleUnitState unit, SkillDefinition skill)
    {
        var scope = _temporaryCommand;
        var cast = unit?.EquipmentSpellCast;
        if (scope?.IsKnownEntry != true || scope.Unit != unit || cast?.Committed != true
            || !cast.IsSpell || cast.IsEquipmentTriggered || cast.SkillId != skill.SkillId
            || Runtime.EffectExecutionContext.CurrentForReporting.OriginKind != "player_command")
            return;
        cast.CanProvideTemporaryObservation = true;
        cast.ObservationSkillLevel = _get_unit_skill_level(unit, skill.SkillId);
    }

    private void CompleteEquipmentSpell(BattleUnitState unit) =>
        BattleEquipmentSpellRules.Complete(Runtime?._equipment_ability_runtime_service, unit,
            RtState()?.timeline?.current_tu ?? 0);
}
