namespace JJ.JewelCad.Domain.History;
public enum NativeHistoryAction { UndoLast,RedoLast }
public sealed record NativeHistoryContext(string DocumentId,string Revision,uint NextUndoSerial,bool RecordingActive,bool UndoActive,bool RedoActive,bool RecordingEnabled);
/// <summary>Preflight only; cannot enumerate Rhino stack, identify a past receipt or promise recoverability.</summary>
public static class NativeUndoReview
{
    public static void Validate(NativeHistoryAction action,NativeHistoryContext approved,NativeHistoryContext current)
    {
        static bool Text(string? s,int max)=>!(s is null || string.IsNullOrWhiteSpace(s))&&s.Length<=max&&!s.Any(char.IsControl);
        if(!Enum.IsDefined(typeof(NativeHistoryAction),action)||approved is null||current is null||!Text(approved.DocumentId,100)||!Text(approved.Revision,256)||!Text(current.DocumentId,100)||!Text(current.Revision,256))throw new DomainValidationException("Invalid native history request/context.");
        if(approved.DocumentId!=current.DocumentId||approved.Revision!=current.Revision||approved.NextUndoSerial!=current.NextUndoSerial)throw new DomainValidationException("Document/revision/native undo serial changed; approve again.");
        if(!approved.RecordingEnabled||!current.RecordingEnabled||approved.RecordingActive||current.RecordingActive||approved.UndoActive||current.UndoActive||approved.RedoActive||current.RedoActive)throw new DomainValidationException("Undo recording disabled/active or native undo/redo busy; finish current operation before retry.");
    }
}
