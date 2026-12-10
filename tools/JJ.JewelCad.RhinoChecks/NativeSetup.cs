using System.Threading;
using NUnit.Framework;
using Rhino.Testing.Fixtures;

namespace JJ.JewelCad.RhinoChecks;

// Fixture pattern adapted from McNeel/Rhino.Testing; see root third-party notices.
[SetUpFixture]
[Apartment(ApartmentState.STA)]
public sealed class NativeSetup : RhinoSetupFixture
{
    public override void OneTimeSetup()
    {
        Assert.That(OperatingSystem.IsWindows(), Is.True, "Native checks require Windows.");
        Assert.That(Environment.Is64BitProcess, Is.True, "Native checks require an x64 test host.");
        base.OneTimeSetup();
    }
}
