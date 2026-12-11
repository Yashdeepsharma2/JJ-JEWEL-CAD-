namespace JJ.JewelCad.Customer;

/// <summary>
/// The export workspace, its transport and its directory prompt.
///
/// <para><b>Why the transport is a delegate rather than a direct client call.</b> The same reason as the render workspace: the shell should be
/// constructible and drivable without a Rhino to talk to, so the export path can be exercised in a test. A workspace that could only run against a live
/// host would need a host to verify the one thing this phase must verify - that a claimed file exists.</para>
///
/// <para><b>What a null transport means.</b> Every export operation refuses with the reason rather than appearing to succeed. That is the same rule as a
/// failed export: no connection and no file are both "nothing was written".</para>
///
/// <para><b>How the document id is resolved.</b> This partial does not cache a document id. The shell's document is fetched at the moment of the
/// request, through the same <c>_documents.GetActiveDocumentAsync</c> the rest of the shell uses. An export from a stale id would write the wrong
/// document's geometry under the right file name, which is a worse failure than a refusal.</para>
/// </summary>
public sealed partial class CustomerMainViewModel
{
    private ExportWorkspaceViewModel? _exportWorkspace;
    private Func<Contracts.RhinoExportRequest, CancellationToken, Task<Contracts.RhinoExportResult?>>? _exportTransport;
    private string _exportStatus = "No export has run in this session.";

    /// <summary>The export and manufacturing workspace, created on first use.</summary>
    public ExportWorkspaceViewModel ExportWorkspace => _exportWorkspace ??= new ExportWorkspaceViewModel(
        SendExportAsync,
        ReportExportError,
        PromptForExportDirectory,
        OpenExportFolder);

    /// <summary>Whether an export can reach a host in this build.</summary>
    public bool IsExportAvailable => _exportTransport is not null;

    /// <summary>
    /// Enables the export workspace against a live host.
    ///
    /// Called by the shell once it knows whether a Rhino connection exists. Until then the workspace shows formats as untested and refuses to write,
    /// which is accurate rather than degraded.
    /// </summary>
    /// <summary>
    /// Supplies the transport that carries an export request to the host.
    ///
    /// Kept separate from the workspace constructor so the shell can build the workspace before a connection exists, and so a test can substitute a
    /// transport that returns a refusal - which is the case worth testing.
    /// </summary>
    public void UseExportTransport(
        Func<Contracts.RhinoExportRequest, CancellationToken, Task<Contracts.RhinoExportResult?>>? transport)
    {
        _exportTransport = transport;
        RaisePropertyChanged(nameof(IsExportAvailable));
        EnableExportWorkspace(transport is not null);
    }

    public void EnableExportWorkspace(bool available) =>
        ExportStatus = available
            ? "Connected. Ask the host which formats it has actually written."
            : "No Rhino connection, so no file can be written. Formats remain untested.";

    /// <summary>What the export workspace last did, in the user's terms.</summary>
    public string ExportStatus
    {
        get => _exportStatus;
        private set => SetProperty(ref _exportStatus, value);
    }

    /// <summary>Points the export workspace at a document the shell has already resolved.</summary>
    internal void SetExportDocument(string? documentId) =>
        ExportWorkspace.DocumentId = documentId;

    /// <summary>
    /// Sends one export request, resolving the live document first.
    ///
    /// The document id on the request is replaced with the shell's current one rather than trusted: a workspace left open across a document switch would
    /// otherwise export the previous document to a new file name, and the result would look right.
    /// </summary>
    private async Task<Contracts.RhinoExportResult?> SendExportAsync(
        Contracts.RhinoExportRequest request,
        CancellationToken cancellationToken)
    {
        if (_exportTransport is null)
            return Contracts.RhinoExportResult.Failed(request.Operation.ToString(),
                "This window has no connection to Rhino, so nothing can be exported.");

        Domain.CadDocument? document;

        try
        {
            document = await _documents.GetActiveDocumentAsync(cancellationToken).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            ExportStatus = "The document could not be read: " + exception.Message;
            return Contracts.RhinoExportResult.Failed(request.Operation.ToString(),
                "The open document could not be reached, so nothing was exported. " + exception.Message);
        }

        if (document is null)
            return Contracts.RhinoExportResult.Failed(request.Operation.ToString(),
                "No document is open, so there is nothing to export.");

        ExportWorkspace.DocumentId = document.DocumentId;

        var bound = new Contracts.RhinoExportRequest(
            document.DocumentId,
            request.Operation,
            request.FilePath,
            request.FormatId,
            request.SelectionOnly,
            request.ObjectIds,
            request.MeshPreset,
            request.ChordHeightMm,
            request.AngleToleranceDegrees,
            request.Profile,
            request.PackageName,
            request.PackageContents,
            request.Notes,
            request.RotationXDegrees,
            request.RotationYDegrees,
            request.RotationZDegrees);

        ExportStatus = $"{request.Operation} sent for {document.Name}.";

        return await _exportTransport!(bound, cancellationToken).ConfigureAwait(true);
    }

    private void ReportExportError(string operation, string message) =>
        ExportStatus = $"{operation} could not complete: {message}";

    private string? PromptForExportDirectory()
    {
        // A folder browser is a window concern and this build has no verified one available from this file. The workspace accepts a typed path
        // instead, which is honest: a picker that has not been built should not appear as a button that does nothing.
        ExportStatus = "Type or paste a folder path. A folder browser is not implemented in this build.";
        return null;
    }

    private void OpenExportFolder(string folder) =>
        ExportStatus = $"The export folder is {folder}.";
}
