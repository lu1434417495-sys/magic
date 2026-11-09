using System;

public partial class BattleUnitState
{
    public SkillProgressionEligibility CurrentSkillProgressionEligibility { get; internal set; }

    internal IDisposable EnterSkillProgressionScope(SkillProgressionEligibility eligibility) =>
        new SkillProgressionScope(this, eligibility);

    private sealed class SkillProgressionScope : IDisposable
    {
        private BattleUnitState _unit;
        private readonly SkillProgressionEligibility _previous;

        internal SkillProgressionScope(BattleUnitState unit, SkillProgressionEligibility eligibility)
        {
            _unit = unit;
            _previous = unit.CurrentSkillProgressionEligibility;
            unit.CurrentSkillProgressionEligibility = eligibility;
        }

        public void Dispose()
        {
            if (_unit == null) return;
            _unit.CurrentSkillProgressionEligibility = _previous;
            _unit = null;
        }
    }
}
