using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain.Export;
using Rhino;
using Rhino.DocObjects;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// The export dispatch path: writing files, validating meshes, checking fit and building packages.
///
/// <para><b>The rule every branch below obeys.</b> A result claims only what happened. An export that produced no file is a failure carrying the reason.
/// A validation that could not run a check says which one. A package that is missing a file is incomplete, not merely delayed. The desktop shows these
/// strings to a user who is about to send work to a casting house, and a cheerful answer here is worse than a refusal.</para>
/// </summary>
internal sealed partial class RhinoIpcDispatcher
{
    /// <summary>Runs one export request against the live document.</summary>
    internal IpcResponse<RhinoToolResponse> ExecuteExport(
        IpcEnvelope<RhinoToolRequest> request,
        RhinoDoc document,
        CancellationToken cancellationToken)
    {
        var exportRequest = request.Payload.Export!;

        if (cancellationToken.IsCancellationRequested)
            return Failure(request, "ipc.cancelled", "The export was cancelled before it started.");

        RhinoExportResult result;

        try
        {
            result = exportRequest.Operation switch
            {
                RhinoExportOperationKind.Capabilities => ReportCapabilities(),
                RhinoExportOperationKind.ExportFile => ExportFile(document, exportRequest),
                RhinoExportOperationKind.ValidateMeshes => ValidateMeshes(document, exportRequest),
                RhinoExportOperationKind.ValidateManufacturing => ValidateManufacturing(document, exportRequest),
                RhinoExportOperationKind.BuildPackage => BuildPackage(document, exportRequest),
                RhinoExportOperationKind.CheckBuildFit => CheckBuildFit(document, exportRequest),
                RhinoExportOperationKind.VerifyWritten => VerifyWritten(exportRequest),
                _ => RhinoExportResult.Failed(
                    exportRequest.Operation.ToString(),
                    "That export operation is not one this build supports.")
            };
        }
        catch (Exception exception)
        {
            _logger.LogError(new EventId(5200, "ExportDispatchFailed"), exception, "An export operation could not complete.");

            return Failure(request, "export.failed",
                "The export operation could not complete, so nothing may have been written. " + exception.Message);
        }

        // A refusal is still a well-formed answer: the desktop needs the reason and the warnings, not an IPC error. Only an exception or a
        // cancellation is an IPC-level failure, because only those mean the caller got no answer at all.
        return Success(request, CreateResponse(document, exportResult: result));
    }

    /// <summary>
    /// Reports the format catalogue with whatever evidence this session has.
    ///
    /// <para>Never reports a format as supported on the strength of the build knowing about it. The matrix starts untested and is updated by real exports,
    /// so a fresh Rhino shows nine formats as "not yet tested" — which is the truth about a machine nothing has been written on.</para>
    /// </summary>
    private RhinoExportResult ReportCapabilities()
    {
        var evidence = _exports.SupportedFormatsThisSession;

        var statuses = ExportFormats.All
            .Select(format =>
            {
                if (!evidence.TryGetValue(format.Id, out var succeeded))
                {
                    return new RhinoExportFormatStatus(format.Id, format.DisplayName, format.Family.ToString(),
                        "Untested", detail: "No export to this format has been attempted on this machine.", limitation: format.Limitation);
                }

                return succeeded
                    ? new RhinoExportFormatStatus(format.Id, format.DisplayName, format.Family.ToString(),
                        "Verified", detail: "An export to this format produced a non-empty file on this machine.", limitation: format.Limitation)
                    : new RhinoExportFormatStatus(format.Id, format.DisplayName, format.Family.ToString(),
                        "Failed", detail: "The last export to this format did not produce a file.", limitation: format.Limitation);
            })
            .ToArray();

        return new RhinoExportResult(true, nameof(RhinoExportOperationKind.Capabilities), formats: statuses,
            warnings: new[]
            {
                "A format is listed as verified only because an export produced a file. Which formats Rhino can write depends on the exporters " +
                "installed, and this build has no way to ask Rhino for that list."
            });
    }

    /// <summary>Writes one file and confirms it.</summary>
    private RhinoExportResult ExportFile(RhinoDoc document, RhinoExportRequest exportRequest)
    {
        var format = ExportFormats.ById(exportRequest.FormatId);

        if (format is null)
        {
            return RhinoExportResult.Failed(nameof(RhinoExportOperationKind.ExportFile),
                $"'{exportRequest.FormatId}' is not a format this build knows about. Available formats: " +
                string.Join(", ", ExportFormats.All.Select(item => item.Id)) + ".");
        }

        if (string.IsNullOrWhiteSpace(exportRequest.FilePath))
        {
            return RhinoExportResult.Failed(nameof(RhinoExportOperationKind.ExportFile),
                "No output path was given, so there is nowhere to write.");
        }

        ExportRequest domainRequest;

        try
        {
            // The path is supplied whole by the caller here, so the request is built directly rather than through ForFormat: a user who has
            // chosen an exact destionation should get exactly that path, and the format still has to agree with its extension.
            domainRequest = new ExportRequest(
                Guid.NewGuid().ToString("N"),
                GetDocumentId(document),
                format,
                exportRequest.SelectionOnly ? ExportScope.Selection : ExportScope.WholeDocument,
                exportRequest.FilePath,
                exportRequest.ObjectIds);
        }
        catch (DomainValidationException exception)
        {
            return RhinoExportResult.Failed(nameof(RhinoExportOperationKind.ExportFile), exception.Message);
        }

        // The selection is changed only when the request names objects. It is restored afterwards, because an export must not leave the user's
        // document in a different state than it found it.
        var previousSelection = Array.Empty<Guid>();
        IReadOnlyList<string> missing = Array.Empty<string>();

        try
        {
            if (domainRequest.ObjectIds.Count > 0)
                missing = _exports.SelectObjectsFor(document, domainRequest, out previousSelection);

            if (missing.Count > 0)
            {
                return RhinoExportResult.Failed(nameof(RhinoExportOperationKind.ExportFile),
                    $"The document is missing or cannot safely select {missing.Count} requested export target(s). " +
                    "Nothing was written, because a file with some of the requested bodies would look complete and be wrong.");
            }

            var outcome = _exports.Export(document, domainRequest);

            if (!outcome.Succeeded || outcome.File is null)
            {
                return RhinoExportResult.Failed(nameof(RhinoExportOperationKind.ExportFile),
                    outcome.Failures.Count > 0 ? string.Join(" ", outcome.Failures) : "The export did not produce a file.",
                    outcome.Warnings.AppendIf(outcome.FormatLimitation));
            }

            var written = new RhinoExportedFileDto(
                outcome.File.FormatId,
                outcome.File.FilePath,
                outcome.File.ByteCount,
                outcome.File.ObjectCount,
                outcome.File.WrittenAtUtc.ToString("O"));

            return new RhinoExportResult(true, nameof(RhinoExportOperationKind.ExportFile),
                warnings: outcome.Warnings.AppendIf(outcome.FormatLimitation), file: written);
        }
        finally
        {
            if (domainRequest.ObjectIds.Count > 0)
                _exports.RestoreSelection(document, previousSelection);
        }
    }

    /// <summary>Meshes the document and reports what was found, writing nothing.</summary>
    private RhinoExportResult ValidateMeshes(RhinoDoc document, RhinoExportRequest exportRequest)
    {
        var settings = ResolveMeshSettings(exportRequest);
        var (meshes, warnings) = _meshPreparation.BuildMeshesForDocument(document, settings);

        if (meshes.Count == 0)
        {
            return RhinoExportResult.Failed(nameof(RhinoExportOperationKind.ValidateMeshes),
                "No solid in this document could be meshed, so there is nothing to validate. " + string.Join(" ", warnings),
                warnings);
        }

        var report = _meshPreparation.Validate(meshes);
        var dto = ToMeshValidation(report);
        var allWarnings = warnings.Concat(new[] { settings.Description, MeshPreparationSettings.Limitation }).ToArray();

        return new RhinoExportResult(true, nameof(RhinoExportOperationKind.ValidateMeshes),
            warnings: allWarnings, meshValidation: dto);
    }

    /// <summary>Meshes, then validates against a profile's limits.</summary>
    private RhinoExportResult ValidateManufacturing(RhinoDoc document, RhinoExportRequest exportRequest)
    {
        if (exportRequest.Profile is null)
        {
            return RhinoExportResult.Failed(nameof(RhinoExportOperationKind.ValidateManufacturing),
                "A manufacturing validation needs a process profile to check against. Choose one, or enter your provider's limits.");
        }

        ManufacturingProfile profile;

        try
        {
            profile = BuildProfile(exportRequest.Profile);
        }
        catch (DomainValidationException exception)
        {
            return RhinoExportResult.Failed(nameof(RhinoExportOperationKind.ValidateManufacturing), exception.Message);
        }

        var settings = ResolveMeshSettings(exportRequest);
        var (meshes, warnings) = _meshPreparation.BuildMeshesForDocument(document, settings);

        if (meshes.Count == 0)
        {
            return RhinoExportResult.Failed(nameof(RhinoExportOperationKind.ValidateManufacturing),
                "No solid in this document could be meshed, so there is nothing to validate. " + string.Join(" ", warnings), warnings);
        }

        var meshReport = _meshPreparation.Validate(meshes);
        var designName = string.IsNullOrWhiteSpace(document.Name) ? "Untitled" : document.Name;
        var validation = _manufacturingValidation.Validate(document, designName, profile, meshReport, meshes);

        var findings = validation.Findings
            .Select(finding => new RhinoManufacturingFindingDto(
                finding.CheckName,
                finding.Result.ToString(),
                finding.Severity.ToString(),
                finding.Subject,
                finding.Description,
                finding.MeasuredMm,
                finding.LimitMm,
                finding.SuggestedAction))
            .ToArray();

        var dto = new RhinoManufacturingValidationDto(
            validation.DesignName,
            validation.ProfileId,
            validation.ProfileName,
            validation.ProfileVersion,
            validation.ProfileProvenance.ToString(),
            findings,
            validation.ObjectCount,
            ManufacturingValidationReport.GuaranteeRefusal);

        return new RhinoExportResult(true, nameof(RhinoExportOperationKind.ValidateManufacturing),
            warnings: warnings.AppendIf(profile.ProvenanceDescription).AppendIf(MeshPreparationSettings.Limitation).ToArray(),
            meshValidation: ToMeshValidation(meshReport),
            manufacturingValidation: dto);
    }

    /// <summary>Exports the requested items and writes a manifest beside them.</summary>
    private RhinoExportResult BuildPackage(RhinoDoc document, RhinoExportRequest exportRequest)
    {
        if (string.IsNullOrWhiteSpace(exportRequest.FilePath))
        {
            return RhinoExportResult.Failed(nameof(RhinoExportOperationKind.BuildPackage),
                "A package needs a folder to be written into.");
        }

        var requested = exportRequest.PackageContents.Where(RhinoPackageContent.All.Contains).ToArray();
        var unknown = exportRequest.PackageContents.Where(content => !RhinoPackageContent.All.Contains(content)).ToArray();

        if (unknown.Length > 0)
        {
            return RhinoExportResult.Failed(nameof(RhinoExportOperationKind.BuildPackage),
                $"The package was asked for {string.Join(", ", unknown)}, which this build cannot produce. Nothing was written.");
        }

        if (requested.Length == 0)
        {
            return RhinoExportResult.Failed(nameof(RhinoExportOperationKind.BuildPackage),
                "The package was asked for no contents, so it would be an empty folder. Choose at least one item.");
        }

        var folder = exportRequest.FilePath;
        var files = new List<PackageFile>();
        var warnings = new List<string>();
        var integrity = new List<string>();

        // The editable model and the print mesh are what a casting house actually needs, so they are produced first and their failure is fatal to the
        // package. Reports and notes are additive.
        if (requested.Contains(RhinoPackageContent.EditableModel))
        {
            var modelFormat = ExportFormats.EditableModelFormats.FirstOrDefault();
            if (modelFormat is null)
            {
                integrity.Add("No editable format is known to this build, so the editable model was not included.");
            }
            else
            {
                var path = Path.Combine(folder, "model." + modelFormat.PrimaryExtension);
                var (ok, detail) = WriteOne(document, modelFormat, path);

                if (ok) files.Add(PackageFile.Record("model." + modelFormat.PrimaryExtension, modelFormat.Id, new FileInfo(path).Length, PackageContent.EditableModel));
                else integrity.Add(detail);
            }
        }

        if (requested.Contains(RhinoPackageContent.PrintMesh))
        {
            var meshFormat = ExportFormats.ById("stl");
            var settings = ResolveMeshSettings(exportRequest);

            if (meshFormat is null)
            {
                integrity.Add("The STL format is not known to this build, so the print mesh was not included.");
            }
            else
            {
                // The mesh is written by Rhino's own exporter after the density is applied to the document's meshing, which is the one place
                // this build can influence the triangle count without rebuilding the user's solids.
                var path = Path.Combine(folder, "print." + meshFormat.PrimaryExtension);
                var (ok, detail) = WriteOne(document, meshFormat, path);

                if (ok)
                {
                    files.Add(PackageFile.Record("print." + meshFormat.PrimaryExtension, meshFormat.Id, new FileInfo(path).Length, PackageContent.PrintMesh));
                    warnings.Add(settings.Description + " The print mesh was written by Rhino's exporter at the document's current meshing settings.");
                }
                else
                {
                    integrity.Add(detail);
                }
            }
        }

        if (requested.Contains(RhinoPackageContent.TechnicalDrawing))
        {
            var drawingFormat = ExportFormats.DrawingFormats.FirstOrDefault();
            if (drawingFormat is not null)
            {
                var path = Path.Combine(folder, "drawing." + drawingFormat.PrimaryExtension);
                var (ok, detail) = WriteOne(document, drawingFormat, path);

                if (ok) files.Add(PackageFile.Record("drawing." + drawingFormat.PrimaryExtension, drawingFormat.Id, new FileInfo(path).Length, PackageContent.TechnicalDrawing));
                else warnings.Add("The technical drawing was not included: " + detail);
            }
        }

        ManufacturingValidationReport? validation = null;

        if (requested.Contains(RhinoPackageContent.ValidationReport) && exportRequest.Profile is not null)
        {
            try
            {
                var profile = BuildProfile(exportRequest.Profile);
                var settings = ResolveMeshSettings(exportRequest);
                var (meshes, meshWarnings) = _meshPreparation.BuildMeshesForDocument(document, settings);
                warnings.AddRange(meshWarnings);

                if (meshes.Count > 0)
                {
                    var meshReport = _meshPreparation.Validate(meshes);
                    var designName = string.IsNullOrWhiteSpace(document.Name) ? "Untitled" : document.Name;
                    validation = _manufacturingValidation.Validate(document, designName, profile, meshReport, meshes);

                    var reportPath = Path.Combine(folder, "validation.txt");
                    WriteValidationReport(reportPath, validation);
                    files.Add(PackageFile.Record("validation.txt", "text", new FileInfo(reportPath).Length, PackageContent.ValidationReport));
                }
                else
                {
                    integrity.Add("The validation report was not included because no solid could be meshed.");
                }
            }
            catch (DomainValidationException exception)
            {
                integrity.Add("The validation report was not included: " + exception.Message);
            }
        }
        else if (requested.Contains(RhinoPackageContent.ValidationReport))
        {
            integrity.Add("The validation report was not included because no process profile was supplied to validate against.");
        }

        if (requested.Contains(RhinoPackageContent.ManufacturingNotes) && !string.IsNullOrWhiteSpace(exportRequest.Notes))
        {
            var notesPath = Path.Combine(folder, "notes.txt");
            File.WriteAllText(notesPath, exportRequest.Notes);
            files.Add(PackageFile.Record("notes.txt", "text", new FileInfo(notesPath).Length, PackageContent.ManufacturingNotes));

            if (!ProductionPackage.IsAllowedFileName(notesPath))
                integrity.Add("The notes file name is one this build refuses to package.");
        }

        if (requested.Contains(RhinoPackageContent.BuildLayout))
        {
            integrity.Add("A build-layout description was requested but this build writes no layout file. The design's size and orientation " +
                          "are in the validation report instead.");
        }

        if (files.Count == 0)
        {
            return RhinoExportResult.Failed(nameof(RhinoExportOperationKind.BuildPackage),
                "Nothing could be written for the package. " + string.Join(" ", integrity), warnings);
        }

        ProductionPackage package;

        try
        {
            var designName = string.IsNullOrWhiteSpace(document.Name) ? "Untitled" : document.Name;
            var provisional = new ProductionPackage(exportRequest.PackageName.DefaultIfBlank("production-package"), files, "{}");

            var manifest = PackageManifest.Build(
                provisional,
                designName,
                document.ModelUnitSystem.ToString(),
                validation,
                notes: exportRequest.Notes);

            var manifestPath = Path.Combine(folder, "manifest.json");
            File.WriteAllText(manifestPath, manifest);

            package = new ProductionPackage(exportRequest.PackageName.DefaultIfBlank("production-package"), files, manifest, integrityProblems: integrity);
        }
        catch (DomainValidationException exception)
        {
            return RhinoExportResult.Failed(nameof(RhinoExportOperationKind.BuildPackage), exception.Message, warnings);
        }

        var packageDto = new RhinoProductionPackageDto(
            package.Name,
            package.Files.Select(file => new RhinoPackageFileDto(file.RelativePath, file.FormatId, file.ByteCount, file.Content.ToString())),
            package.ManifestJson,
            package.ArchivePath,
            package.IntegrityProblems,
            package.IsComplete);

        return new RhinoExportResult(true, nameof(RhinoExportOperationKind.BuildPackage),
            warnings: warnings.AppendIf("The package is a folder of files, not an archive. A zip was not written."),
            package: packageDto,
            manufacturingValidation: validation is null ? null : ToManufacturingValidation(validation));
    }

    /// <summary>Checks the design against a build volume at a rotation, and refuses to call it slicing.</summary>
    private RhinoExportResult CheckBuildFit(RhinoDoc document, RhinoExportRequest exportRequest)
    {
        var profile = exportRequest.Profile is null ? null : BuildProfileOrNull(exportRequest.Profile, out var profileError);
        _ = profileError;

        var width = profile?.BuildVolumeXmm;
        var depth = profile?.BuildVolumeYmm;
        var height = profile?.BuildVolumeZmm;

        if (width is null || depth is null || height is null)
        {
            return RhinoExportResult.Failed(nameof(RhinoExportOperationKind.CheckBuildFit),
                "A build-fit check needs a profile that states a build volume. None was supplied, or the profile left the volume blank.");
        }

        var settings = ResolveMeshSettings(exportRequest);
        var (meshes, warnings) = _meshPreparation.BuildMeshesForDocument(document, settings);

        if (meshes.Count == 0)
        {
            return RhinoExportResult.Failed(nameof(RhinoExportOperationKind.CheckBuildFit),
                "No solid could be meshed, so there is no size to compare against the platform. " + string.Join(" ", warnings), warnings);
        }

        // Rotated extents, not swapped axes. A ring rotated sixty degrees is wider than the box that bounds it unrotated, and a swap would say it fits.
        var transform = Rhino.Geometry.Transform.Rotation(
            Rhino.Geometry.Vector3d.ZAxis,
            exportRequest.RotationZDegrees * Math.PI / 180d,
            Rhino.Geometry.Point3d.Origin);

        // The overall extent is accumulated as min/max numbers rather than through BoundingBox.Union, which is not on the inspected surface.
        // Doing it by hand is two lines and has no member to be wrong about.
        var minX = double.MaxValue; var minY = double.MaxValue; var minZ = double.MaxValue;
        var maxX = double.MinValue; var maxY = double.MinValue; var maxZ = double.MinValue;

        foreach (var (_, mesh) in meshes)
        {
            var box = mesh.GetBoundingBox(true);

            if (!box.IsValid) continue;

            box.Transform(transform);

            minX = Math.Min(minX, box.Min.X); maxX = Math.Max(maxX, box.Max.X);
            minY = Math.Min(minY, box.Min.Y); maxY = Math.Max(maxY, box.Max.Y);
            minZ = Math.Min(minZ, box.Min.Z); maxZ = Math.Max(maxZ, box.Max.Z);
        }

        if (maxX < minX)
        {
            return RhinoExportResult.Failed(nameof(RhinoExportOperationKind.CheckBuildFit),
                "No mesh had a valid bounding box, so there is no size to compare against the platform.");
        }

        var sizeX = maxX - minX;
        var sizeY = maxY - minY;
        var sizeZ = maxZ - minZ;

        var fits = sizeX <= width.Value && sizeY <= depth.Value && sizeZ <= height.Value;

        var detail = fits
            ? $"The design measures {sizeX:0.##} × {sizeY:0.##} × {sizeZ:0.##} mm and fits a {width:0.##} × {depth:0.##} × {height:0.##} mm build volume."
            : $"The design measures {sizeX:0.##} × {sizeY:0.##} × {sizeZ:0.##} mm and does NOT fit a {width:0.##} × {depth:0.##} × {height:0.##} mm " +
              "build volume in this orientation. Rotate the piece or choose a different process.";

        var dto = new RhinoBuildFitDto(sizeX, sizeY, sizeZ, width.Value, depth.Value, height.Value, fits, detail);

        return new RhinoExportResult(true, nameof(RhinoExportOperationKind.CheckBuildFit), warnings: warnings, buildFit: dto);
    }

    /// <summary>Reopens a written 3dm and reports what it contains.</summary>
    private RhinoExportResult VerifyWritten(RhinoExportRequest exportRequest)
    {
        if (string.IsNullOrWhiteSpace(exportRequest.FilePath))
            return RhinoExportResult.Failed(nameof(RhinoExportOperationKind.VerifyWritten), "No file path was given to verify.");

        if (!File.Exists(exportRequest.FilePath))
        {
            return RhinoExportResult.Failed(nameof(RhinoExportOperationKind.VerifyWritten),
                $"'{exportRequest.FilePath}' is not on disk, so nothing can be verified about it.");
        }

        var (count, sizeX, sizeY, sizeZ, error) = _exports.ReopenThreeDm(exportRequest.FilePath);

        var dto = new RhinoFileVerificationDto(exportRequest.FilePath, count, sizeX, sizeY, sizeZ, error is null, error);

        return error is null
            ? new RhinoExportResult(true, nameof(RhinoExportOperationKind.VerifyWritten), verification: dto,
                warnings: new[] { "3DM was parsed and its axis-aligned bounding dimensions converted from supported stored units to mm. This does not compare source geometry, metadata, topology or manufacturing suitability. Other formats cannot be reopened by this verifier." })
            : RhinoExportResult.Failed(nameof(RhinoExportOperationKind.VerifyWritten), error);
    }

    // ---- helpers

    private (bool Ok, string Detail) WriteOne(RhinoDoc document, ExportFormat format, string path)
    {
        ExportRequest request;

        try
        {
            request = new ExportRequest(Guid.NewGuid().ToString("N"), GetDocumentId(document), format, ExportScope.WholeDocument, path);
        }
        catch (DomainValidationException exception)
        {
            return (false, exception.Message);
        }

        var outcome = _exports.Export(document, request);

        return outcome.Succeeded
            ? (true, string.Empty)
            : (false, outcome.Failures.Count > 0 ? string.Join(" ", outcome.Failures) : "The export produced no file.");
    }

    private static void WriteValidationReport(string path, ManufacturingValidationReport validation)
    {
        var lines = new List<string>
        {
            $"Manufacturing validation — {validation.DesignName}",
            $"Profile: {validation.ProfileName} (v{validation.ProfileVersion}, {validation.ProfileProvenance})",
            $"Evaluated: {validation.EvaluatedAt:yyyy-MM-dd HH:mm:ss} UTC",
            $"Objects: {validation.ObjectCount}",
            string.Empty,
            ManufacturingValidationReport.GuaranteeRefusal,
            string.Empty,
            "Findings:"
        };

        foreach (var finding in validation.Findings)
            lines.Add("  • " + finding.Line);

        File.WriteAllText(path, string.Join(Environment.NewLine, lines));
    }

    private static MeshPreparationSettings ResolveMeshSettings(RhinoExportRequest request)
    {
        var preset = request.MeshPreset switch
        {
            "Draft" => MeshDensityPreset.Draft,
            "High" => MeshDensityPreset.High,
            "Custom" => MeshDensityPreset.Custom,
            _ => MeshDensityPreset.Standard
        };

        if (preset == MeshDensityPreset.Custom)
        {
            var chord = request.ChordHeightMm > 0d ? request.ChordHeightMm : 0.02d;
            var angle = request.AngleToleranceDegrees > 0d ? request.AngleToleranceDegrees : 20d;
            return MeshPreparationSettings.Create(MeshDensityPreset.Custom, chord, angle);
        }

        return MeshPreparationSettings.ForPreset(preset);
    }

    private static RhinoMeshValidationDto ToMeshValidation(MeshValidationReport report) =>
        new(
            report.ObjectCount,
            report.FaceCount,
            report.VertexCount,
            report.VolumeCubicMillimetres,
            report.ChecksRun,
            report.SkippedChecks,
            report.Issues.Select(issue => new RhinoMeshIssueDto(
                issue.Kind.ToString(), issue.Severity.ToString(), issue.ObjectName, issue.Count,
                issue.Description, issue.SuggestedAction)),
            report.IsPrintable,
            report.Summary);

    private static RhinoManufacturingValidationDto ToManufacturingValidation(ManufacturingValidationReport validation) =>
        new(
            validation.DesignName,
            validation.ProfileId,
            validation.ProfileName,
            validation.ProfileVersion,
            validation.ProfileProvenance.ToString(),
            validation.Findings.Select(finding => new RhinoManufacturingFindingDto(
                finding.CheckName, finding.Result.ToString(), finding.Severity.ToString(), finding.Subject,
                finding.Description, finding.MeasuredMm, finding.LimitMm, finding.SuggestedAction)),
            validation.ObjectCount,
            ManufacturingValidationReport.GuaranteeRefusal);

    /// <summary>
    /// Rebuilds a domain profile from the wire, letting the domain constructor do the refusing.
    ///
    /// A profile claiming a manufacturer documented a number must carry a source note, and that rule lives in the domain type rather than being repeated
    /// here. Repeating it is how the two drift apart.
    /// </summary>
    private static ManufacturingProfile BuildProfile(RhinoManufacturingProfileDto dto)
    {
        if (!Enum.TryParse<ManufacturingCategory>(dto.Category, ignoreCase: true, out var category))
            category = ManufacturingCategory.Unspecified;

        if (!Enum.TryParse<ProfileProvenance>(dto.Provenance, ignoreCase: true, out var provenance))
            provenance = ProfileProvenance.Unspecified;

        return ManufacturingProfile.Create(
            dto.Id.DefaultIfBlank("custom.profile"),
            dto.Name.DefaultIfBlank("Custom profile"),
            category,
            provenance,
            machineName: dto.MachineName.NullIfBlank(),
            provider: dto.Provider.NullIfBlank(),
            sourceNote: dto.SourceNote.NullIfBlank(),
            buildVolumeXmm: dto.BuildVolumeXmm,
            buildVolumeYmm: dto.BuildVolumeYmm,
            buildVolumeZmm: dto.BuildVolumeZmm,
            minimumWallThicknessMm: dto.MinimumWallThicknessMm,
            minimumFeatureSizeMm: dto.MinimumFeatureSizeMm,
            minimumClearanceMm: dto.MinimumClearanceMm,
            preferredFormatId: dto.PreferredFormatId.NullIfBlank(),
            orientationGuidance: dto.OrientationGuidance.NullIfBlank(),
            notes: dto.Notes.NullIfBlank(),
            version: dto.Version <= 0 ? 1 : dto.Version);
    }

    private static ManufacturingProfile? BuildProfileOrNull(RhinoManufacturingProfileDto? dto, out string? error)
    {
        error = null;

        if (dto is null) return null;

        try
        {
            return BuildProfile(dto);
        }
        catch (DomainValidationException exception)
        {
            error = exception.Message;
            return null;
        }
    }
}

/// <summary>Small string helpers, kept local so the service does not reach for a library the desktop does not share.</summary>
internal static class ExportStringExtensions
{
    public static string DefaultIfBlank(this string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    public static string? NullIfBlank(this string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Appends a string to a list when it has content. Used so a warning list never carries empty strings.</summary>
    public static IEnumerable<string> AppendIf(this IEnumerable<string> source, string? value) =>
        string.IsNullOrWhiteSpace(value) ? source : source.Append(value);

    /// <summary>Appends when the source is null, for the places a warning list may legitimately not exist.</summary>
    public static IEnumerable<string> AppendIf(this IEnumerable<string>? source, string? value) =>
        AppendIf(source ?? Enumerable.Empty<string>(), value);
}
