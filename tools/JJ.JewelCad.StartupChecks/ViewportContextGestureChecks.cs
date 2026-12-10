using JJ.JewelCad.RhinoInside.Windows.Policy;

internal static class ViewportContextGestureChecks
{
    public static void Run()
    {
        var gesture = new ViewportContextGesture();
        void Expect(bool actual, bool expected)
        {
            if (actual != expected) throw new InvalidOperationException("Viewport context gesture invariant failed.");
        }
        Expect(gesture.Release(0, 0, true), false);
        gesture.Begin(0, 0);
        Expect(gesture.Release(0, 0, true), true);
        Expect(gesture.Release(0, 0, true), false);
        gesture.Begin(20, 20);
        gesture.Move(30, 20, true);
        gesture.Move(20, 20, true);
        Expect(gesture.Release(20, 20, true), false); // dragging out and back stays cancelled
        gesture.Begin(20, 20);
        Expect(gesture.Release(26, 27, true), true);
        gesture.Begin(20, 20);
        Expect(gesture.Release(30, 20, true), false);
        gesture.Begin(0, 0);
        gesture.Move(0, 0, false);
        Expect(gesture.Release(0, 0, true), false);
        gesture.Begin(0, 0);
        Expect(gesture.Release(0, 0, false), false);
        gesture.Begin(0, 0);
        gesture.Cancel();
        Expect(gesture.Release(0, 0, true), false);
        gesture.Begin(int.MinValue, int.MinValue);
        Expect(gesture.Release(int.MaxValue, int.MaxValue, true), false);
        Console.WriteLine("PASS: context gesture origin, one-shot release, drag cancellation, modifiers/capture cancellation and coordinate overflow. Not native input evidence.");
    }
}
