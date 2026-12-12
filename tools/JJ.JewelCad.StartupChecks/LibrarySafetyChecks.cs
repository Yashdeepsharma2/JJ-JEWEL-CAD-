using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Domain;

internal static class LibrarySafetyChecks
{
    public static void Run()
    {
        Refuse(() => OrnamentRepetition.OnSurface("fixture", 65536, 65536, 1));
        Refuse(() => OrnamentRepetition.OnSurface("fixture", 1, 1, 1, (_, _) => double.NaN));
        Refuse(() => OrnamentRepetition.Linear("fixture", 1, 1, double.NaN));
        Refuse(() => OrnamentRepetition.AlongPath("fixture", new[] { new OutlinePoint(0, 0), new OutlinePoint(double.NaN, 1) }, 2));
        var library = new OrnamentTemplateLibrary();
        var before = library.All.Count;
        var issues = library.Import(new[] { library.All[0] });
        if (issues.Count == 0 || library.All.Count != before) throw new Exception("Built-in import identity was trusted.");
        issues = library.Import(Enumerable.Repeat<OrnamentTemplate>(null!, 2001));
        if (issues.Count > 2001 || !issues.Any(issue => issue.Code == "ornament.template.budget")) throw new Exception("Untrusted import enumeration unbounded.");
        Console.WriteLine("PASS: ornament finite/budget guards and bounded library import identity checks; no native assembly/strength claim.");
    }
    private static void Refuse(Action action)
    {
        try { action(); }
        catch (DomainValidationException) { return; }
        throw new Exception("Unsafe ornament placement accepted.");
    }
}
