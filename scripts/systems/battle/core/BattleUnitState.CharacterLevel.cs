public partial class BattleUnitState
{
    // Total character/creature level, projected by the roster owner. Zero means
    // the input did not declare a level; level-scaled abilities must fail closed.
    public int CharacterLevel { get; set; }
}
