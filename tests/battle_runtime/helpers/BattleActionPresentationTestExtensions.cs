// Tests read one queue entry as a concrete fact; a wrong kind yields null and fails the assertion.
internal static class BattleActionPresentationTestExtensions
{
    internal static T As<T>(this BattleActionPresentation fact) where T : BattleActionPresentation => fact as T;
}
