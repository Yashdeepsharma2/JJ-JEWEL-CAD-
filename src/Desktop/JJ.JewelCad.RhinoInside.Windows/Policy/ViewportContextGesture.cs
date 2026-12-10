using System;

namespace JJ.JewelCad.RhinoInside.Windows.Policy;

/// <summary>Right click versus native navigation; origin is valid, not a cancellation sentinel.</summary>
public sealed class ViewportContextGesture
{
    public const int DragThreshold = 10;
    private bool _pending;
    private int _x, _y;

    public void Begin(int x, int y) { _x = x; _y = y; _pending = true; }
    public void Cancel() => _pending = false;
    public void Move(int x, int y, bool rightOnly)
    {
        if (!rightOnly || !WithinThreshold(x, y)) Cancel();
    }
    public bool Release(int x, int y, bool unmodifiedRight)
    {
        var show = _pending && unmodifiedRight && WithinThreshold(x, y);
        Cancel();
        return show;
    }
    private bool WithinThreshold(int x, int y)
    {
        // Convert before subtraction; native/synthetic extreme coordinates cannot overflow.
        var dx = (double)x - _x;
        var dy = (double)y - _y;
        return dx * dx + dy * dy < DragThreshold * DragThreshold;
    }
}
