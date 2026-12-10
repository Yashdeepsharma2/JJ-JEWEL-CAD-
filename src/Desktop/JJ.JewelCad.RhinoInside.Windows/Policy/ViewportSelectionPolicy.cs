using System;

namespace JJ.JewelCad.RhinoInside.Windows.Policy;

/// <summary>Input intent only. Native hit-testing must still enforce object visibility/locking and document identity.</summary>
public sealed class ViewportSelectionPolicy
{
    public const int MaximumHits = 10000;

    private ViewportSelectionPolicy(bool shouldPick, bool extend, bool subObjects)
    {
        ShouldPick = shouldPick;
        Extend = extend;
        SubObjects = subObjects;
    }

    public bool ShouldPick { get; }
    public bool Extend { get; }
    public bool SubObjects { get; }

    public static ViewportSelectionPolicy FromInput(bool leftButton, bool shift, bool control, bool alt)
    {
        // Leave Alt gestures and non-left buttons to native camera navigation.
        var pick = leftButton && !alt;
        return new ViewportSelectionPolicy(pick, pick && shift, pick && control);
    }

    public static void ValidateHitCount(int count)
    {
        if (count < 0 || count > MaximumHits)
        {
            throw new InvalidOperationException("Native selection hit budget exceeded; existing selection preserved.");
        }
    }
}
