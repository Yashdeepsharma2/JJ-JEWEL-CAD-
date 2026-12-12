using JJ.JewelCad.Customer;

internal static class WindowPlacementChecks
{
    public static void Run()
    {
        var valid = WindowPlacementState.Default;
        if (!valid.IsValid || !(valid with { Left = -1920, Top = -1080 }).IsValid)
            throw new InvalidOperationException("Valid default/multi-monitor placement refused.");
        var invalid = new[]
        {
            valid with { Width = double.NaN }, valid with { Height = double.PositiveInfinity },
            valid with { Left = double.NegativeInfinity }, valid with { Top = 100001 },
            valid with { Width = 959 }, valid with { Height = 649 },
            valid with { Width = 8001 }, valid with { Height = 6001 },
            valid with { ToolsPanelWidth = 209 }, valid with { ToolsPanelWidth = 481 },
            valid with { AiPanelWidth = 299 }, valid with { AiPanelWidth = 561 },
            valid with { AiPanelWidth = double.NaN }
        };
        if (invalid.Any(value => value.IsValid))
            throw new InvalidOperationException("Invalid persisted workspace layout accepted.");
        var boundary = valid with
        {
            Width = 960, Height = 650, Left = -100000, Top = 100000,
            ToolsPanelWidth = 210, AiPanelWidth = 560
        };
        if (!boundary.IsValid) throw new InvalidOperationException("Valid layout boundary refused.");
        Console.WriteLine("PASS: workspace placement bounds, nonfinite values and negative monitor coordinates.");
    }
}
