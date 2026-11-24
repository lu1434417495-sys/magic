using Godot;

// One depth-sorted piece of the blade trail, projected by the board from frozen cells.
public partial class BattleWhirlwindEffect : Node2D
{
    private Vector2 _from, _to;
    private float _width, _alpha;
    internal void SetSegment(Vector2 from, Vector2 to, float width, float alpha)
    { _from = from; _to = to; _width = width; _alpha = alpha; QueueRedraw(); }
    public override void _Draw()
    {
        if (_alpha <= .001f) return;
        DrawLine(_from, _to, new Color(.36f, .75f, .87f, _alpha * .24f), _width * 3, true);
        DrawLine(_from, _to, new Color(.66f, .86f, .92f, _alpha * .7f), _width * 1.3f, true);
        DrawLine(_from, _to, new Color(.94f, .98f, 1f, _alpha), Mathf.Max(1, _width * .45f), true);
    }
}
