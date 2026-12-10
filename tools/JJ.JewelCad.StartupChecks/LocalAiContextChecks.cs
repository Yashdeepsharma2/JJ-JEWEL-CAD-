using System.Text.Json;
using JJ.JewelCad.RhinoInside.Windows.Policy;

internal static class LocalAiContextChecks
{
    public static void Run()
    {
        var layer = Guid.NewGuid();
        var first = new LocalAiObject(Guid.NewGuid(), layer, "Brep", false, false, false);
        var second = new LocalAiObject(Guid.NewGuid(), layer, "Curve", false, true, false);
        LocalAiContext Capture(IEnumerable<LocalAiObject> rows, string revision = "C:/private/model.3dm:revision1", string units = "Millimeters") =>
            new(new WorkspaceContext(7, revision), units, 0.001, 1, WorkspaceView.Perspective, rows);
        var source = new List<LocalAiObject> { first, second };
        var captured = Capture(source);
        source.Clear();
        if (captured.Selection.Count != 2 || !captured.Matches(Capture(new[] { second, first })))
            throw new InvalidOperationException("Selection snapshot must be immutable and insensitive to enumeration order.");
        if (captured.Matches(Capture(new[] { first, second }, "revision2")) ||
            captured.Matches(Capture(new[] { first }, units: "Millimeters")) ||
            captured.Matches(Capture(new[] { first, second with { Locked = false } })) ||
            captured.Matches(Capture(new[] { first, second }, units: "None")))
            throw new InvalidOperationException("Stale context/state was accepted.");
        var json = captured.ToPreviewJson();
        if (json.Contains("private", StringComparison.Ordinal) || json.Contains("model.3dm", StringComparison.Ordinal))
            throw new InvalidOperationException("Raw backend revision leaked a filename.");
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (!root.GetProperty("readOnly").GetBoolean() || root.GetProperty("uploaded").GetBoolean() ||
            root.GetProperty("grantsExecutionPermission").GetBoolean())
            throw new InvalidOperationException("Read-only envelope incorrectly grants upload/execution scope.");
        if (root.GetProperty("selection").EnumerateArray().Count(item => item.GetProperty("editableByStateOnly").GetBoolean()) != 1)
            throw new InvalidOperationException("Locked object reported editable by state.");
        static void Refuse(Action action)
        {
            try { action(); }
            catch (ArgumentException) { return; }
            throw new InvalidOperationException("Invalid local context was accepted.");
        }
        Refuse(() => Capture(new[] { first, first }));
        Refuse(() => Capture(new[] { first with { Id = Guid.Empty } }));
        Refuse(() => Capture(new[] { first with { LayerId = Guid.Empty } }));
        Refuse(() => Capture(new[] { first with { Kind = "execute(script)" } }));
        Refuse(() => Capture(Enumerable.Range(0, 65).Select(_ => first with { Id = Guid.NewGuid() })));
        Refuse(() => new LocalAiContext(new WorkspaceContext(7, "a"), "mm", double.NaN, 1, WorkspaceView.Top, new[] { first }));
        var maximum = Capture(Enumerable.Range(0, 64).Select(_ => first with { Id = Guid.NewGuid() }));
        if (maximum.ToPreviewJson().Length > LocalAiContext.MaximumJsonLength || Capture(Array.Empty<LocalAiObject>()).Selection.Count != 0)
            throw new InvalidOperationException("Context budgets/empty selection handling failed.");
        Console.WriteLine("PASS: local AI context immutable capture, stale detection, path redaction, read-only envelope, target identity/state and selection budgets. Not native/provider evidence.");
    }
}
