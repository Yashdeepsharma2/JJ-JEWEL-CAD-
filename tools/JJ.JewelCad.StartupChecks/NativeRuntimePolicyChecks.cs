using JJ.JewelCad.RhinoInside.Windows.Policy;

internal static class NativeRuntimePolicyChecks
{
    public static void Run()
    {
        NativeRuntimePolicy.Validate(new Version(8, 0), new Version(8, 0));
        NativeRuntimePolicy.Validate(new Version(10, 0), new Version(8, 32));
        NativeRuntimePolicy.Validate(new Version(10, 0), new Version(8, 33));
        foreach (var pair in new[] { (10, 8, 31), (10, 8, 0), (8, 7, 99), (10, 9, 0), (9, 8, 32), (11, 8, 32) })
        {
            try { NativeRuntimePolicy.Validate(new Version(pair.Item1, 0), new Version(pair.Item2, pair.Item3)); }
            catch (NotSupportedException) { continue; }
            throw new InvalidOperationException("Unadmitted Rhino/runtime prerequisites were accepted.");
        }
        Console.WriteLine("PASS: native runtime prerequisite policy boundary cases. Not native compatibility/runtime evidence.");
    }
}
