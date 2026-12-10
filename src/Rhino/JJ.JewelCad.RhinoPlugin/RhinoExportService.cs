using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain.Export;
using Microsoft.Extensions.Logging;
using Rhino;
using Rhino.DocObjects;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// Writes CAD files out of a live Rhino document.
///
/// <para><b>What it calls, and why.</b> <c>RhinoDoc.Export</c>, <c>ExportSelected</c> and <c>SaveAs</c> — all verified in McNeel's published
/// source, all public since Rhino 7. Their own doc comments state that they drive every format the running Rhino can export to, and the published
/// bodies suppress dialogs and all input and set <c>UpdateDocumentPath = false</c>. That last flag is the reason this service exists at all rather
/// than a command script: a plain save would repoint the user's document at the export path, and their next Ctrl+S would overwrite an STL with a
/// 3dm.</para>
///
/// <para><b>What it will not do.</b> It never reports a file it did not find afterwards. Every export is followed by a read of the file system, and a
/// zero-byte or missing result is a failure with the reason, not a success with a caveat. That check is the whole point of the class: a return value
/// of <c>true</c> from <c>Export</c> means Rhino's exporter did not raise an error, which is not the same as a usable file on disk.</para>
///
/// <para><b>Why format support is discovered rather than declared.</b> Which formats a given Rhino can write depends on the installed exporters. So
/// the first export to a format is the test, and its result is remembered for this session in
/// <see cref="SupportedFormatsThisSession"/>. A user sees "not yet tested" until something has actually been written — which is the only claim this
/// code is entitled to make.</para>
/// </summary>
internal sealed class RhinoExportService
{
    private readonly ILogger<RhinoExportService> _logger;

    // Format id -> whether an export to it has succeeded in this session. Absent means never tried.
    private readonly Dictionary<string, bool> _formatResults = new(StringComparer.Ordinal);

    public RhinoExportService(ILogger<RhinoExportService> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// The formats verified so far in this session, with the outcome.
    ///
    /// Read by the capability reply so the workspace shows what has been proven on this machine rather than what the build wishes were true.
    /// </summary>
    public IReadOnlyDictionary<string, bool> SupportedFormatsThisSession => _formatResults;

    /// <summary>
    /// Exports one request.
    ///
    /// <para>Exhaustive over <see cref="ExportScope"/>: a scope this build does not implement is refused by name rather than silently treated as a
    /// whole-document export, because the last thing a user wants is a different set of objects in the file than they chose.</para>
    /// </summary>
    public ExportOutcome Export(RhinoDoc document, ExportRequest request)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (request is null) throw new ArgumentNullException(nameof(request));

        if (request.Scope == ExportScope.Batch)
            return ExportOutcome.Refused(request.Id, "Batch export requires per-design dispatch; a single document export is not a batch.", request.Format.Limitation);

        var directory = System.IO.Path.GetDirectoryName(request.FilePath);

        if (string.IsNullOrWhiteSpace(directory))
            return ExportOutcome.Refused(request.Id, "The output path names no folder.", request.Format.Limitation);

        if (!System.IO.Directory.Exists(directory))
        {
            try
            {
                System.IO.Directory.CreateDirectory(directory);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(new EventId(5101, "ExportDirectoryFailed"), exception,
                    "The export folder {Directory} could not be created.", directory);

                return ExportOutcome.Refused(request.Id,
                    $"The output folder '{directory}' does not exist and could not be created: {exception.Message}",
                    request.Format.Limitation);
            }
        }

        // Never delete a user's existing CAD file before attempting an export.
        if (System.IO.File.Exists(request.FilePath))
            return ExportOutcome.Refused(request.Id, "Output already exists. Choose a new file; implicit replacement is forbidden.", request.Format.Limitation);

        // An attempted write remains failed until both the exporter and disk evidence agree.
        _formatResults[request.Format.Id] = false;
        bool wrote;

        try
        {
            wrote = Execute(document, request);
        }
        catch (Exception exception)
        {
            _logger.LogError(new EventId(5102, "ExportFailed"), exception,
                "Exporting {Format} to {Path} threw.", request.Format.Id, request.FilePath);

            return ExportOutcome.Failed(request.Id,
                $"The exporter for {request.Format.DisplayName} threw an exception: {exception.Message}",
                request.Format.Limitation);
        }

        if (!wrote)
        {
            return ExportOutcome.Failed(request.Id,
                $"Rhino's {request.Format.DisplayName} exporter reported failure. That usually means the format's exporter is not installed on " +
                $"this machine, or that the chosen objects contain nothing it can write. Nothing was written to '{request.FilePath}'.",
                request.Format.Limitation);
        }

        // Rhino said it wrote something. That is a claim; the file system is the evidence.
        var recorded = ConfirmWritten(request);
        _formatResults[request.Format.Id] = recorded is not null;

        return recorded is null
            ? ExportOutcome.Failed(request.Id,
                $"The {request.Format.DisplayName} exporter reported success but no non-empty file was found at '{request.FilePath}'. " +
                "Nothing is claimed about this export.",
                request.Format.Limitation)
            : ExportOutcome.Completed(request.Id, recorded, ConfirmationWarnings(document, request), request.Format.Limitation);
    }

    /// <summary>
    /// Calls the Rhino member that matches the request.
    ///
    /// <para>All formats, including 3DM, use Export/ExportSelected rather than SaveAs so the working document path is not repointed.</para>
    /// </summary>
    private static bool Execute(RhinoDoc document, ExportRequest request)
    {
        // 3DM goes through Export like everything else, and NOT through SaveAs.
        //
        // This is not a stylistic choice. The published body of every SaveAs overload passes UpdateDocumentPath = true, which repoints the live
        // document at the file it just wrote. The user's next Ctrl+S would then save their working model over the export, or an export over their
        // model, depending which came later. Export passes UpdateDocumentPath = false for exactly this reason.
        //
        // The cost is that Export writes the current file version rather than a chosen one, and drops SaveAs's small/strip options. That is a
        // fair trade: an export that cannot damage the open document matters more than an export that can pick a file version, and a user who
        // genuinely wants "save a copy as version 7" wants Save As... from Rhino's own menu, which is a document operation and not an export.
        _ = ExportFormats.ThreeDmId;

        // A selection export is the only scope Rhino takes from the document's own selection. Named-object and assembly scopes are handled by
        // SelectObjectsFor, which sets the selection before this call, so they also arrive here.
        return request.Scope == ExportScope.Selection || request.ObjectIds.Count > 0
            ? document.ExportSelected(request.FilePath)
            : document.Export(request.FilePath);
    }

    /// <summary>
    /// Restricts the document selection to the objects a request names.
    ///
    /// <para>Returns missing or unselectable objects so the caller refuses the entire export rather than silently writing fewer objects than requested. The previous selection is restored afterwards by <see cref="RestoreSelection"/>, because an export must not change what the user had
    /// selected.</para>
    /// </summary>
    public IReadOnlyList<string> SelectObjectsFor(RhinoDoc document, ExportRequest request, out Guid[] previousSelection)
    {
        previousSelection = document.Objects.GetSelectedObjects(false, false)
            .Select(item => item.Id)
            .ToArray();

        if (request.ObjectIds.Count == 0) return Array.Empty<string>();

        var missing = new List<string>();
        var targets = new List<RhinoObject>();
        foreach (var objectId in request.ObjectIds)
        {
            var item = Guid.TryParse(objectId, out var guid) ? document.Objects.FindId(guid) : null;
            if (item is null || item.IsHidden || item.IsLocked || item.IsReference)
                missing.Add(objectId);
            else
                targets.Add(item);
        }
        // Resolve every requested target before changing selection. No partial selection/export.
        if (missing.Count > 0) return missing;
        document.Objects.UnselectAll();
        foreach (var item in targets)
            if (item.Select(true) == 0)
                throw new InvalidOperationException("An export target could not be selected; export refused.");
        var actual = document.Objects.GetSelectedObjects(false, false).Select(item => item.Id).ToHashSet();
        if (!actual.SetEquals(targets.Select(item => item.Id)))
            throw new InvalidOperationException("Exact export selection could not be established; export refused.");

        return missing;
    }

    /// <summary>Puts the selection back the way the user had it, after an export that had to change it.</summary>
    public void RestoreSelection(RhinoDoc document, Guid[] previousSelection)
    {
        if (previousSelection is null) throw new ArgumentNullException(nameof(previousSelection));

        document.Objects.UnselectAll();

        foreach (var id in previousSelection)
            document.Objects.Select(id);
    }

    /// <summary>Reads the written file back and records it only if it exists with content.</summary>
    private static ExportedFile? ConfirmWritten(ExportRequest request)
    {
        try
        {
            var info = new System.IO.FileInfo(request.FilePath);

            if (!info.Exists || info.Length <= 0) return null;

            return ExportedFile.Record(request.Format.Id, request.FilePath, info.Length, info.LastWriteTimeUtc, request.ObjectIds.Count);
        }
        catch
        {
            // A path that cannot even be stat'ed is not a file this code can vouch for.
            return null;
        }
    }

    /// <summary>What the caller should know about this specific export, beyond the format's standing limitation.</summary>
    private static IReadOnlyList<string> ConfirmationWarnings(RhinoDoc document, ExportRequest request)
    {
        var warnings = new List<string>();

        if (request.Scope == ExportScope.WholeDocument && request.Format.Family == ExportFormatFamily.Drawing)
        {
            warnings.Add(
                "A drawing format taken from the whole document carries the 3D geometry as well as the flat curves, because that is what " +
                "Rhino's exporter writes. For a true 2D technical drawing, export the projected curves rather than the model.");
        }

        if (request.Format.Family == ExportFormatFamily.Mesh)
        {
            warnings.Add(
                "An STL and the other mesh formats record no units. Tell whoever receives the file that it is in millimetres, because the format " +
                "cannot say so.");
        }

        if (request.Format.Id == ExportFormats.ThreeDmId)
        {
            warnings.Add(
                "3DM is a native geometry archive; other readers may support subsets. Full metadata, layers, materials, blocks and plugin history have not been round-trip verified by this export.");
        }

        _ = document;
        return warnings;
    }

    /// <summary>
    /// Reopens a written 3dm and reports its object count and bounding size.
    ///
    /// <para>Deliberately limited to 3DM. Re-importing an STL or a STEP would require deciding where in the document to put it and then undoing that,
    /// which is a document mutation this class has no business performing during a verification. For the other formats the file system check is the
    /// verification, and the report says exactly that.</para>
    /// </summary>
    public (int ObjectCount, double SizeXmm, double SizeYmm, double SizeZmm, string? Error) ReopenThreeDm(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return (0, 0, 0, 0, "No path was given.");
        if (!string.Equals(System.IO.Path.GetExtension(path), ".3dm", StringComparison.OrdinalIgnoreCase))
            return (0, 0, 0, 0, "Only native .3dm archives can be reopened by this verifier.");

        try
        {
            using var reopened = Rhino.FileIO.File3dm.Read(path);

            if (reopened is null)
                return (0, 0, 0, 0, $"'{path}' could not be reopened, so its contents are unverified.");

            // File3dmObjectTable exposes GetBoundingBox(), not a BoundingBox property. Reading a property that does not exist is the exact
            // mistake this project has made most often, so this calls the method the published surface declares.
            var count = reopened.Objects.Count;

            if (count == 0)
                return (0, 0, 0, 0, "The archive is empty; no geometry verified.");

            // Unknown/custom unit scales cannot be relabelled as mm or guessed.
            var scale = reopened.Settings.ModelUnitSystem switch
            {
                UnitSystem.Millimeters => 1.0,
                UnitSystem.Centimeters => 10.0,
                UnitSystem.Meters => 1000.0,
                UnitSystem.Inches => 25.4,
                UnitSystem.Feet => 304.8,
                _ => double.NaN
            };
            if (double.IsNaN(scale))
                return (count, 0, 0, 0, "Unsupported or unknown archive units; no millimetre dimensions claimed.");

            var box = reopened.Objects.GetBoundingBox();

            if (!box.IsValid)
                return (count, 0, 0, 0, "The reopened file has objects but no valid bounding box.");
            var x = (box.Max.X - box.Min.X) * scale;
            var y = (box.Max.Y - box.Min.Y) * scale;
            var z = (box.Max.Z - box.Min.Z) * scale;
            if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z) || x < 0 || y < 0 || z < 0)
                return (count, 0, 0, 0, "Invalid or overflowing bounding dimensions; no size verified.");
            return (count, x, y, z, null);
        }
        catch (Exception exception)
        {
            return (0, 0, 0, 0, $"Reopening '{path}' failed: {exception.Message}");
        }
    }
}
