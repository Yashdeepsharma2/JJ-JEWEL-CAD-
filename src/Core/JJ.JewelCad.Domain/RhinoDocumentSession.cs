namespace JJ.JewelCad.Domain;

public enum RhinoConnectionState
{
    Disconnected,
    Connecting,
    Connected,
    Faulted
}

public sealed class RhinoDocumentSession
{
    public RhinoDocumentSession(string sessionId, string rhinoVersion, CadDocument? activeDocument, RhinoConnectionState state)
    {
        SessionId = Guard.Required(sessionId, nameof(sessionId), 160);
        RhinoVersion = Guard.Required(rhinoVersion, nameof(rhinoVersion), 80);
        if (!Enum.IsDefined(typeof(RhinoConnectionState), state))
        {
            throw new DomainValidationException("Rhino connection state is invalid.", nameof(state));
        }

        if (state == RhinoConnectionState.Connected && activeDocument is null)
        {
            throw new DomainValidationException("A connected session must identify its active document.", nameof(activeDocument));
        }

        ActiveDocument = activeDocument;
        State = state;
    }

    public string SessionId { get; }
    public string RhinoVersion { get; }
    public CadDocument? ActiveDocument { get; }
    public RhinoConnectionState State { get; }
}
