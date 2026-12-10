using JJ.JewelCad.RhinoInside.Windows.Policy;

internal static class ViewportInputHintChecks
{
    public static void Run()
    {
        for (var mask = 0; mask < 8; mask++)
        {
            var shift = (mask & 1) != 0;
            var control = (mask & 2) != 0;
            var alt = (mask & 4) != 0;
            var intent = ViewportSelectionPolicy.FromInput(true, shift, control, alt);
            var text = ViewportSelectionPolicy.DescribeModifiers(shift, control, alt);
            if (string.IsNullOrWhiteSpace(text) || text.Length > 100)
                throw new InvalidOperationException("Input hint must remain bounded.");
            if (!intent.ShouldPick)
            {
                if (!text.Contains("picking paused", StringComparison.Ordinal))
                    throw new InvalidOperationException("Navigation hint contradicts pick policy.");
                continue;
            }
            if (text.Contains("extend", StringComparison.Ordinal) != intent.Extend ||
                text.Contains("sub-object", StringComparison.Ordinal) != intent.SubObjects)
                throw new InvalidOperationException("Modifier hint contradicts actual selection intent.");
        }
        Console.WriteLine("PASS: all eight modifier combinations agree with production selection intent. Not native keyboard evidence.");
    }
}
