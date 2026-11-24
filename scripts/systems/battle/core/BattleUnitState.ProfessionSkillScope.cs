using System;

public partial class BattleUnitState
{
    // Command-local eligibility is independent of mastery: an equipment entry may
    // train an already learned skill while still paying its full startup cost.
    internal bool ProfessionStartupDiscountEligible { get; set; } = true;

    internal IDisposable EnterProfessionStartupDiscountScope(bool eligible) => new ProfessionStartupDiscountScope(this, eligible);

    private sealed class ProfessionStartupDiscountScope : IDisposable
    {
        private BattleUnitState _unit;
        private readonly bool _previous;
        internal ProfessionStartupDiscountScope(BattleUnitState unit, bool eligible)
        {
            _unit = unit; _previous = unit.ProfessionStartupDiscountEligible;
            unit.ProfessionStartupDiscountEligible = eligible;
        }
        public void Dispose()
        {
            if (_unit == null) return;
            _unit.ProfessionStartupDiscountEligible = _previous;
            _unit = null;
        }
    }
}
