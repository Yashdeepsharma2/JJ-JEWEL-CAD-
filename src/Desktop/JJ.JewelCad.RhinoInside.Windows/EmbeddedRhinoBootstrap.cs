using System;
using System.Runtime.CompilerServices;
using System.Windows;

namespace JJ.JewelCad.RhinoInside.Windows;

/// <summary>Explicit experimental entry point; resolver runs before JIT loads Rhino-dependent code.</summary>
public static class EmbeddedRhinoBootstrap
{
    public static FrameworkElement Create(IntPtr owner)
    {
        if (!Environment.Is64BitProcess) throw new PlatformNotSupportedException("Rhino hosting requires x64.");
        RhinoInside.Resolver.Initialize();
        return CreateResolved(owner);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static FrameworkElement CreateResolved(IntPtr owner) => new EmbeddedRhinoView(owner);
}
