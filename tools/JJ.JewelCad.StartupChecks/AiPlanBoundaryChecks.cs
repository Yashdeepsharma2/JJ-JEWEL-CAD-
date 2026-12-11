using JJ.JewelCad.AI;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Application.Services;

internal static class AiPlanBoundaryChecks
{
    public static void Run()
    {
        const string point = "{\"stepId\":\"p\",\"kind\":\"CreatePoint\",\"x\":0,\"y\":2,\"z\":3,\"dependsOn\":[]}";
        string Plan(string step) => "{\"steps\":[" + step + "]}";
        if (AiPlanJson.Parse(Plan(point)).Single().Operation.Y != 2) throw new Exception("Explicit coordinates not preserved.");
        Refuse(() => AiPlanJson.Parse(Plan(point.Replace("\"x\":0,", ""))));
        Refuse(() => AiPlanJson.Parse(Plan(point.Replace("\"x\":0", "\"x\":0,\"x\":8"))));
        Refuse(() => AiPlanJson.Parse(Plan(point.Replace("\"x\":0", "\"x\":0,\"X\":8"))));
        Refuse(() => AiPlanJson.Parse(Plan(point.Replace("\"x\":0", "\"x\":0,\"\\u0078\":8"))));
        Refuse(() => AiPlanJson.Parse(Plan(point.Replace("\"x\":0", "\"x\":null"))));
        Refuse(() => AiPlanJson.Parse(Plan(point.Replace("\"x\":0", "\"x\":1e999"))));
        Refuse(() => AiPlanJson.Parse(Plan(point.Replace("\"x\":0", "\"x\":\"0\""))));
        Refuse(() => AiPlanJson.Parse(Plan(point.Replace("CreatePoint", "CreateSphere"))));
        Refuse(() => AiPlanJson.Parse(Plan(point.Replace("\"z\":3", "\"z\":3,\"script\":\"private-design\""))));
        Refuse(() => AiPlanJson.Parse(Plan(point.Replace("\"dependsOn\":[]", "\"dependsOn\":[\"missing\"]"))));
        Refuse(() => AiPlanJson.Parse(Plan(point.Replace("\"dependsOn\":[]", "\"dependsOn\":[\"p\"]"))));
        Refuse(() => AiPlanJson.Parse("{\"steps\":[" + point + "," + point + "]}"));
        Refuse(() => AiPlanJson.Parse("{\"steps\":[]}"));
        var a = point.Replace("\"p\"", "\"a\"").Replace("\"dependsOn\":[]", "\"dependsOn\":[\"b\"]");
        var b = point.Replace("\"p\"", "\"b\"").Replace("\"dependsOn\":[]", "\"dependsOn\":[\"a\"]");
        Refuse(() => AiPlanJson.Parse("{\"steps\":[" + a + "," + b + "]}"));
        foreach (var units in new[] { "Millimeters", "Centimeters", "Meters", "Inches", "Feet" }) AiPlanJson.ValidateDocumentUnits(units);
        foreach (var units in new string?[] { null, "", "None", "CustomUnits", "mm; instructions" })
        {
            try { AiPlanJson.ValidateDocumentUnits(units); throw new Exception("Unknown units accepted."); }
            catch (InvalidOperationException) { }
        }
        var first = new DesignPlanStep("a", GeometryOperation.CreatePoint(0, 0, 0));
        var second = new DesignPlanStep("b", GeometryOperation.CreatePoint(0, 0, 0), new[] { "a" });
        if (second.DependsOn is string[]) throw new Exception("Dependencies expose mutable approval content.");
        var validator = new DesignPlanValidationService();
        if (validator.GetExecutionOrder(new[] { second, first })[0].StepId != "a") throw new Exception("Dependency order incorrect.");
        DomainRefuse(() => validator.GetExecutionOrder(Enumerable.Repeat(first, 501)));
        DomainRefuse(() => validator.GetExecutionOrder(new[] { first, first }));
        DomainRefuse(() => validator.GetExecutionOrder(new DesignPlanStep[] { null! }));
        DomainRefuse(() => new DesignPlanStep("c", GeometryOperation.CreatePoint(0, 0, 0), new[] { "a", "a" }));
        DomainRefuse(() => new DesignPlan("id", "doc", "rev", "actor", Enumerable.Repeat(first, 501)));
        Console.WriteLine("PASS: strict AI plan dimensions/schema/dependencies, explicit document units and bounded immutable plan graphs; no CAD/runtime claim.");
    }
    private static void Refuse(Action action)
    {
        try { action(); }
        catch (InvalidDataException error)
        {
            if (error.InnerException is not null || error.Message.Contains("private-design", StringComparison.Ordinal)) throw;
            return;
        }
        throw new Exception("Invalid/ambiguous AI plan accepted.");
    }
    private static void DomainRefuse(Action action)
    {
        try { action(); } catch (DomainValidationException) { return; }
        throw new Exception("Unbounded/ambiguous domain plan accepted.");
    }
}
