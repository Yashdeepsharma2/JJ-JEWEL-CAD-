using System.Xml.Linq;
using Xunit;

namespace JJ.JewelCad.Architecture.Tests;

public sealed class ProjectBoundaryTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    [Fact]
    public void DomainAndContracts_HaveNoProjectReferences()
    {
        Assert.Empty(ProjectReferences("src/Core/JJ.JewelCad.Domain/JJ.JewelCad.Domain.csproj"));
        Assert.Empty(ProjectReferences("src/Core/JJ.JewelCad.Contracts/JJ.JewelCad.Contracts.csproj"));
    }

    [Fact]
    public void PresentationTargets_KeepWindowsAndRhinoRuntimesSeparate()
    {
        Assert.Equal("net10.0-windows", TargetFramework("src/Desktop/JJ.JewelCad.Customer/JJ.JewelCad.Customer.csproj"));
        Assert.Equal("net10.0-windows", TargetFramework("src/Desktop/JJ.JewelCad.Owner/JJ.JewelCad.Owner.csproj"));
        Assert.Equal("net8.0", TargetFramework("src/Rhino/JJ.JewelCad.RhinoPlugin/JJ.JewelCad.RhinoPlugin.csproj"));
    }

    [Fact]
    public void DesktopAndRhinoProcesses_DoNotReferenceEachOtherDirectly()
    {
        var customerReferences = ProjectReferences("src/Desktop/JJ.JewelCad.Customer/JJ.JewelCad.Customer.csproj");
        var ownerReferences = ProjectReferences("src/Desktop/JJ.JewelCad.Owner/JJ.JewelCad.Owner.csproj");
        Assert.DoesNotContain(customerReferences, reference => reference.Contains("RhinoPlugin", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(ownerReferences, reference => reference.Contains("RhinoPlugin", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void NativeAiBridgeDoesNotPullNet10CompanionOrNonCoreServicesIntoRhino()
    {
        const string bridge = "src/AI/JJ.JewelCad.AI.RhinoBridge/JJ.JewelCad.AI.RhinoBridge.csproj";
        Assert.Equal("net8.0", TargetFramework(bridge));
        Assert.All(ProjectReferences(bridge), reference => Assert.Contains("/Core/", reference.Replace('\\', '/'), StringComparison.Ordinal));
        Assert.DoesNotContain(ProjectReferences("src/Rhino/JJ.JewelCad.RhinoPlugin/JJ.JewelCad.RhinoPlugin.csproj"),
            reference => reference.EndsWith("/JJ.JewelCad.AI.csproj", StringComparison.Ordinal));
    }

    [Fact]
    public void DesktopConfiguration_DoesNotContainServerCredentialMaterial()
    {
        var desktopRoot = Path.Combine(RepositoryRoot, "src", "Desktop");
        foreach (var path in Directory.EnumerateFiles(desktopRoot, "appsettings*.json", SearchOption.AllDirectories))
        {
            var content = File.ReadAllText(path);
            Assert.DoesNotContain("service_role", content, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("private_key", content, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("signing_secret", content, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static IReadOnlyList<string> ProjectReferences(string relativePath)
    {
        var project = XDocument.Load(Path.Combine(RepositoryRoot, relativePath));
        return project.Descendants("ProjectReference")
            .Select(element => (string?)element.Attribute("Include") ?? string.Empty)
            .ToArray();
    }

    private static string TargetFramework(string relativePath)
    {
        var project = XDocument.Load(Path.Combine(RepositoryRoot, relativePath));
        return project.Descendants("TargetFramework").Single().Value;
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Directory.Build.props")) && Directory.Exists(Path.Combine(directory.FullName, "src")))
                return directory.FullName;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Repository root could not be located from the test output directory.");
    }
}
