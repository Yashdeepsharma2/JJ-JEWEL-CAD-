using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.History;

internal static class NativeHistoryPreflightChecks
{
    public static void Run()
    {
        var captured = new NativeHistoryContext("document", "revision", 7, false, false, false, true);
        foreach (var action in new[] { NativeHistoryAction.UndoLast, NativeHistoryAction.RedoLast })
        {
            NativeUndoReview.Validate(action, captured, captured);
            var invalid = new[]
            {
                captured with { DocumentId = "other" }, captured with { Revision = "new" },
                captured with { NextUndoSerial = 8 }, captured with { RecordingActive = true },
                captured with { UndoActive = true }, captured with { RedoActive = true },
                captured with { RecordingEnabled = false }, captured with { DocumentId = "bad\n" }
            };
            foreach (var current in invalid)
            {
                Refuse(() => NativeUndoReview.Validate(action, captured, current));
                Refuse(() => NativeUndoReview.Validate(action, current, captured));
            }
        }
        Refuse(() => NativeUndoReview.Validate((NativeHistoryAction)99, captured, captured));
        Console.WriteLine("PASS: native history preflight rejects stale/busy/disabled contexts. Does not execute or prove native Undo/Redo.");
    }

    private static void Refuse(Action action)
    {
        try { action(); }
        catch (DomainValidationException) { return; }
        throw new InvalidOperationException("Unsafe native-history context accepted.");
    }
}
