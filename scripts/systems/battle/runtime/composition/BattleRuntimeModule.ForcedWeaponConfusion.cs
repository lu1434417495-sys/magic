public sealed partial class BattleRuntimeModule
{
    internal BattleMovementQueryService GetForcedWeaponConfusionMovementQuery()
    {
        BattleMovementQueryService query = _runtime_services?.AiMovementQuery;
        if (
            query == null
            || _state == null
            || _grid_service == null
            || _ai_move_query_cost_callback == null
        )
        {
            return query;
        }

        // Forced confusion is resolved before the ordinary AI decision helpers are bound.
        // Bind the shared query to the current production board so its distance-band search
        // uses the same movement costs and snapshot invalidation as an ordinary AI action.
        query.Setup(
            _battleCacheEpoch,
            _state,
            _grid_service,
            _ai_move_query_cost_callback
        );
        return query;
    }
}
