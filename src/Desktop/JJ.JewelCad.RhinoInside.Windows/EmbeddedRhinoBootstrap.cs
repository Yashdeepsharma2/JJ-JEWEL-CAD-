using System;
using System.Runtime.CompilerServices;
using System.Windows;
using JJ.JewelCad.RhinoInside.Windows.Policy;

namespace JJ.JewelCad.RhinoInside.Windows;

/// <summary>Explicit experimental entry point; resolver runs before JIT loads Rhino-dependent code.</summary>
public static class EmbeddedRhinoBootstrap
{
    private static readonly HostLifetimePolicy Lifetime = new();
    public static FrameworkElement Create(IntPtr owner, Func<bool> mayEdit)
    {
        ArgumentNullException.ThrowIfNull(mayEdit);
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Native viewport hosting requires Windows.");
        if (owner == IntPtr.Zero) throw new ArgumentException("Create the owner window handle before starting Rhino.", nameof(owner));
        if (!Environment.Is64BitProcess) throw new PlatformNotSupportedException("Rhino hosting requires x64.");
        if (System.Threading.Thread.CurrentThread.GetApartmentState() != System.Threading.ApartmentState.STA)
            throw new PlatformNotSupportedException("Native Rhino hosting requires an STA UI thread.");
        System.Windows.Application.Current?.Dispatcher.VerifyAccess();
        Lifetime.BeginStart();
        try
        {
            RhinoInside.Resolver.Initialize();
            var view = CreateResolved(owner, mayEdit);
            Lifetime.MarkRunning();
            return view;
        }
        catch
        {
            Lifetime.MarkFailed("native.startup_failed");
            throw;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static FrameworkElement CreateResolved(IntPtr owner, Func<bool> mayEdit) => new EmbeddedRhinoView(owner, mayEdit, Lifetime.MarkDisposed);
}
