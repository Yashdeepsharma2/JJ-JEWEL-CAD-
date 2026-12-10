using System.Text.Json;
using JJ.JewelCad.AI;
using JJ.JewelCad.Application.Cad;

internal static class IntelligentCommandContextChecks
{
    public static void Run()
    {
        // Explicit synthetic parameters only; these checks never contact a provider or build geometry.
        var proposal = new NativeToolProposal(1, NativeProposalTool.Bangle,
            JsonSerializer.SerializeToElement(new NativeBandProposal(20, 2, 1, 1), new JsonSerializerOptions(JsonSerializerDefaults.Web)), Array.Empty<string>(), Array.Empty<string>());
        var item = new CadCommandObject(Guid.NewGuid(), "Brep", "Synthetic", "Layer", true);
        var second = item with { Id = Guid.NewGuid() };
        var source = new CadCommandContext("synthetic-doc", "revision-a", "Millimeters", 0.001, new[] { item, second });
        var captured = IntelligentCadCommandReview.Snapshot(source);
        source.Selection[0] = item with { Name = "changed" };
        if (captured.Selection[0] != item) throw new InvalidOperationException("Captured selection aliases caller's array.");
        var reordered = captured with { Selection = new[] { second, item } };
        if (!IntelligentCadCommandReview.Matches(captured, reordered)) throw new InvalidOperationException("Selection enumeration order is not target intent.");
        var changes = new[] {
            captured with { DocumentId = "other" }, captured with { Revision = "revision-b" },
            captured with { Units = "Inches" }, captured with { AbsoluteTolerance = 0.01 },
            captured with { Selection = Array.Empty<CadCommandObject>() },
            captured with { Selection = new[] { item with { Editable = false }, second } },
            captured with { Selection = new[] { item with { Kind = "Mesh" }, second } },
            captured with { Selection = new[] { item with { Layer = "Other" }, second } }
        };
        foreach (var changed in changes)
        {
            if (IntelligentCadCommandReview.Matches(captured, changed) ||
                IntelligentCadCommandReview.Review(proposal, captured, changed, true).CanReview)
                throw new InvalidOperationException("Changed proposal context was accepted.");
        }
        if (!IntelligentCadCommandReview.Review(proposal, captured, captured, true).CanReview ||
            IntelligentCadCommandReview.Review(proposal, captured, captured, false).CanReview ||
            IntelligentCadCommandReview.Review(proposal with { Unknowns = new[] { "Missing explicit dimension" } }, captured, captured, true).CanReview)
            throw new InvalidOperationException("Context preflight confirmation/unknowns regression.");
        var material = new NativeToolProposal(1, NativeProposalTool.Material,
            JsonSerializer.SerializeToElement(new NativeMaterialProposal("synthetic", 1), new JsonSerializerOptions(JsonSerializerDefaults.Web)), Array.Empty<string>(), Array.Empty<string>());
        var empty = captured with { Selection = Array.Empty<CadCommandObject>() };
        var locked = captured with { Selection = new[] { item with { Editable = false } } };
        if (IntelligentCadCommandReview.Review(material, empty, empty, true).CanReview ||
            IntelligentCadCommandReview.Review(material, locked, locked, true).CanReview)
            throw new InvalidOperationException("Missing/uneditable material target accepted.");
        static void Refuse(Action action)
        {
            try { action(); } catch (ArgumentException) { return; }
            throw new InvalidOperationException("Invalid command context accepted.");
        }
        Refuse(() => IntelligentCadCommandReview.Snapshot(captured with { Selection = new[] { item, item } }));
        Refuse(() => IntelligentCadCommandReview.Snapshot(captured with { Selection = new[] { item with { Name = "bad\nname" } } }));
        Refuse(() => IntelligentCadCommandReview.Snapshot(captured with { Selection = new[] { item with { Layer = "bad\tlayer" } } }));
        Refuse(() => IntelligentCadCommandReview.Snapshot(captured with { AbsoluteTolerance = double.NaN }));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try { IntelligentCadCommandReview.Review(proposal, captured, captured, true, cancelled.Token); }
        catch (OperationCanceledException)
        {
            Console.WriteLine("PASS: typed proposal request snapshot, context drift, confirmation, unknowns, locked/missing targets, invalid context and cancellation. No provider/native execution evidence.");
            return;
        }
        throw new InvalidOperationException("Cancelled preflight was not cancelled.");
    }
}
