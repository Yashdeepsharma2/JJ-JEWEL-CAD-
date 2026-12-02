namespace JJ.JewelCad.Domain;

public sealed class ParameterUpdateResult
{
    private ParameterUpdateResult(bool succeeded, string? error, string[] changedParameterNames, int revision)
    {
        Succeeded = succeeded;
        Error = error;
        ChangedParameterNames = (string[])changedParameterNames.Clone();
        Revision = revision;
    }

    public bool Succeeded { get; }
    public string? Error { get; }
    public string[] ChangedParameterNames { get; }
    public int Revision { get; }

    public static ParameterUpdateResult Success(IEnumerable<string> changed, int revision) =>
        new(true, null, changed.ToArray(), revision);

    public static ParameterUpdateResult Failure(string error, int revision) =>
        new(false, error, Array.Empty<string>(), revision);
}
