using System;
using System.Collections.Generic;

internal sealed partial class BattleSkillExecutionOrchestrator
{
    private sealed class EquipmentRangedCommandScope : IDisposable
    {
        private readonly BattleEquipmentRangedRuntimeService _service;
        private BattleUnitState _source;

        internal EquipmentRangedCommandScope(
            BattleEquipmentRangedRuntimeService service,
            BattleUnitState source,
            BattleCommand command,
            SkillDefinition skill,
            IReadOnlyList<CombatEffectDefinition> effects,
            BattleEventBatch batch,
            bool preview = false
        )
        {
            _service = service;
            _source = source;
            Allowed = service == null
                || service.BeginCommand(source, command, skill, effects, batch, preview);
        }

        internal EquipmentRangedCommandScope(
            BattleEquipmentRangedRuntimeService service,
            BattleUnitState source,
            BattleEquipmentRangedCommandState state,
            BattleEventBatch batch
        )
        {
            _service = service;
            _source = source;
            _service?.ResumePendingCommand(source, state, batch);
            Allowed = service == null || state != null;
        }

        internal bool Allowed { get; }

        internal void TransferToPending(SkillCostTransaction transaction)
        {
            if (!Allowed)
                return;
            _service?.MarkTransferredToPending(_source, transaction);
        }

        public void Dispose()
        {
            BattleUnitState source = _source;
            _source = null;
            if (Allowed)
                _service?.SealCommand(source);
        }
    }

    private EquipmentRangedCommandScope BeginEquipmentRangedCommand(
        BattleUnitState source,
        BattleCommand command,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects,
        BattleEventBatch batch,
        bool preview = false
    ) => new(
        Runtime?.GetEquipmentRangedRuntimeService(),
        source,
        command,
        skill,
        effects,
        batch,
        preview
    );

    private EquipmentRangedCommandScope ResumeEquipmentRangedCommand(
        BattleUnitState source,
        SkillCostTransaction transaction,
        BattleEventBatch batch
    ) => new(
        Runtime?.GetEquipmentRangedRuntimeService(),
        source,
        transaction?.EquipmentRangedCommandState,
        batch
    );
}

