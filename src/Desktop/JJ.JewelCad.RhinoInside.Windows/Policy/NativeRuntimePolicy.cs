using System;

namespace JJ.JewelCad.RhinoInside.Windows.Policy;

/// <summary>Conservative prerequisite gate, never a runtime compatibility certificate.</summary>
public static class NativeRuntimePolicy
{
    public static void Validate(Version managedRuntime, Version rhinoFileVersion)
    {
        if (managedRuntime is null) throw new ArgumentNullException(nameof(managedRuntime));
        if (rhinoFileVersion is null) throw new ArgumentNullException(nameof(rhinoFileVersion));
        if (rhinoFileVersion.Major != 8)
            throw new NotSupportedException("JJ experimental native host requires Rhino 8; no different-major fallback.");
        if (managedRuntime.Major != 8 && managedRuntime.Major != 10)
            throw new NotSupportedException("This host only admits .NET 8 or .NET 10 prerequisites; other runtimes need explicit verification.");
        if (managedRuntime.Major == 10 && rhinoFileVersion.Minor < 32)
            throw new NotSupportedException("A .NET 10 host requires Rhino 8.32 or newer. Update Rhino before native startup.");
    }
}
