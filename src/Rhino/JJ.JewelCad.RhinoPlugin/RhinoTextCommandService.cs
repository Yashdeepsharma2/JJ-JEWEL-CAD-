using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Text;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// Carries out a text operation against a live Rhino document.
///
/// The structure is the same for every operation and it is the point of the type:
///
/// <list type="number">
/// <item>Resolve the font. If it cannot be resolved, refuse before touching the document.</item>
/// <item>Build the geometry in the domain, where it is validated and testable without Rhino.</item>
/// <item>Reject the whole operation if the domain reported an error, naming the first one.</item>
/// <item>Open one undo record, add or modify, then close it.</item>
/// <item>On any failure inside the record, delete everything added and report the document as preserved.</item>
/// </list>
///
/// Engraving and embossing are the destructive cases and get one extra step: the boolean is performed by Rhino, and the
/// result is checked for solidity before it replaces the original. A boolean that returns a non-solid is discarded and the
/// host body is left exactly as it was.
/// </summary>
internal sealed class RhinoTextCommandService
{
    public const string UserStringPrefix = "jj-jewel-cad-text";

    private const string ComponentIdKey = "jj.component.id";
    private const string DesignIdKey = "jj.design.id";
    private const string TextKey = "jj.text.content";
    private const string FontKey = "jj.text.font";
    private const string OperationKey = "jj.text.operation";
    private const string PartKey = "jj.text.part";

    private readonly RhinoTextFontLibrary _fonts;
    private readonly Action<RhinoDoc>? _redraw;

    /// <summary>
    /// Creates the service.
    ///
    /// The redraw is injected rather than calling <c>document.Views.Redraw()</c> directly so the command can be exercised
    /// without a viewport, which is how a headless check of the document mutation works.
    /// </summary>
    public RhinoTextCommandService(RhinoTextFontLibrary fonts, Action<RhinoDoc>? redraw = null)
    {
        _fonts = fonts ?? throw new ArgumentNullException(nameof(fonts));
        _redraw = redraw;
    }

    /// <summary>Runs the requested operation and returns its result. Never throws for a bad request.</summary>
    public RhinoTextResult Execute(RhinoDoc document, RhinoTextRequest request)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (request is null) throw new ArgumentNullException(nameof(request));

        var requestError = request.Validate();
        if (requestError is not null)
            return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                "text.request.invalid", requestError);

        // Regenerate rebuilds from stored parameters only; it never trusts geometry the user has since moved, because doing
        // so would re-engrave over a body that has already changed.
        if (request.Operation == RhinoTextOperationKind.Regenerate)
        {
            return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                "text.regenerate.unsupported",
                "Regenerating text needs the stored parameters of an existing text object; pass CreateSolid to rebuild it.");
        }

        if (!_fonts.TryResolve(request.FontFamily, request.FontStyle, out var font, out var resolution, out var fontError))
        {
            return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                "text.font.unavailable", fontError ?? "The requested font could not be resolved.");
        }

        if (resolution.WasSubstituted)
            return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(), "text.font.substitution_requires_choice", "Choose the actual available face explicitly before approval.");
        var substituted = resolution.WasSubstituted ? resolution.Font.FontId : null;

        try
        {
            var text = RhinoTextGeometryEngine.ToText(request);

            return request.Operation switch
            {
                RhinoTextOperationKind.CreateCurves => CreateCurves(document, request, text, font!),
                RhinoTextOperationKind.CreateSolid => CreateSolid(document, request, text, font!, substituted, resolution),
                RhinoTextOperationKind.CreateNameplate => CreateNameplate(document, request, text, font!, substituted),
                RhinoTextOperationKind.Engrave => EngraveOrEmboss(document, request, text, font!, substituted,
                    engrave: true),
                RhinoTextOperationKind.Emboss => EngraveOrEmboss(document, request, text, font!, substituted,
                    engrave: false),
                RhinoTextOperationKind.ImportLogo => RhinoTextResult.Refused(
                    request.DesignId, request.ComponentId, request.Operation.ToString(),
                    "text.logo.import_path",
                    "Importing a logo is handled by the logo import path, which supplies the contour data."),
                _ => RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                    "text.operation.unsupported",
                    "The text operation is not supported by this host.")
            };
        }
        catch (DomainValidationException exception)
        {
            // A parameter the domain refused is the user's input being wrong, not a bug: it is reported as a refusal with
            // the domain's own message, which names the parameter and says why.
            return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                "text.request.invalid", exception.Message);
        }
    }

    /// <summary>
    /// Creates the lettering as closed curves.
    ///
    /// This is the editable form: the customer can pull a control point, replace one letter, or hand the curves to a
    /// draughtsman. Counters arrive as their own curves so they can be punched out without re-deriving which loop is a hole.
    /// </summary>
    private RhinoTextResult CreateCurves(
        RhinoDoc document, RhinoTextRequest request, JewelleryText text, IFontOutlineSource font)
    {
        var curves = TextCurveBuilder.Build(text, font, request.FlatteningToleranceMillimeters);
        var error = RhinoTextGeometryEngine.FirstError(curves.Issues);
        if (error is not null)
            return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                "text.curves.invalid", error);

        var rhinoCurves = RhinoTextGeometryEngine.ToRhinoCurves(curves);
        if (rhinoCurves.Count == 0)
            return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                "text.curves.none", "The text produced no usable closed curves.");

        var added = new List<Guid>();
        var success = false; var uncertain = false; uint undoSerial = 0;
        try
        {
            if (!Workspace.NativeHostPreviewApproval.Review(document, rhinoCurves, "Text curves", System.Text.Json.JsonSerializer.Serialize(request)))
                return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(), "preview.cancelled_or_stale", "Curve approval cancelled or stale.");
            undoSerial = document.BeginUndoRecord("JJ reviewed text curves");
            if (undoSerial == 0) return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(), "undo.unavailable", "Undo unavailable; no curves added.");
            foreach (var curve in rhinoCurves)
            {
                using var attributes = BuildAttributes(request, "curve");
                var id = document.Objects.AddCurve(curve, attributes);
                if (id == Guid.Empty) throw new InvalidOperationException("Curve addition refused.");
                added.Add(id);
                if (document.Objects.FindId(id) is not { } current || !GeometryBase.GeometryEquals(current.Geometry, curve)) throw new InvalidOperationException("Curve postcondition failed.");
            }
            success = true;
        }
        catch
        {
            foreach (var id in added.AsEnumerable().Reverse())
                try { if (!document.Objects.Delete(id, true)) uncertain = true; } catch { uncertain = true; }
        }
        finally
        {
            foreach (var curve in rhinoCurves) curve.Dispose();
            if (undoSerial != 0) try { if (!document.EndUndoRecord(undoSerial)) { success = false; uncertain = true; } } catch { success = false; uncertain = true; }
        }
        if (!success) return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
            uncertain ? "text.curves.partial_failure" : "text.curves.failed", uncertain ? "Curve transaction uncertain; inspect document before retrying." : "Curve transaction failed and rolled back.");

        var ids = added.Select(id => id.ToString("D")).ToArray();
        var parts = added.Select((id, index) => new RhinoTextPart(
            "curve-" + index.ToString(System.Globalization.CultureInfo.InvariantCulture),
            id.ToString("D"), RhinoTextPartKind.Curve, "curve",
            contourCount: 1, counterCount: 0)).ToArray();

        _redraw?.Invoke(document);

        return new RhinoTextResult(request.DesignId, request.ComponentId, request.Operation.ToString(),
            succeeded: true, parts, RhinoTextGeometryEngine.ToWarnings(curves.Issues),
            documentRevision: null, substitutedFont: null,
            previousModelPreserved: false,
            textWidthMillimeters: curves.Layout.WidthMillimeters,
            textHeightMillimeters: curves.Layout.HeightMillimeters,
            curveObjectIds: ids);
    }

    private RhinoTextResult CreateSolid(
        RhinoDoc document, RhinoTextRequest request, JewelleryText text, IFontOutlineSource font,
        string? substitutedFont, FontResolution resolution)
    {
        var lettering = RhinoTextGeometryEngine.BuildLettering(request, text, font);
        if (!lettering.Succeeded) return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
            "text.solid.invalid", RhinoTextGeometryEngine.FirstError(lettering.Issues) ?? "No lettering generated.");
        var meshes = lettering.Letters.Select(l => l.Mesh).ToArray();
        // Recessed BuildLettering returns local cutters; placement must be explicit, never an automatic host lift.
        return CommitTextMeshes(document, request, meshes, lettering.Issues, substitutedFont, lettering.ArcLengthMillimeters, 0,
            request.Relief == RhinoTextRelief.Recessed && request.Placement == RhinoTextPlacement.Planar);
    }

    private RhinoTextResult CreateNameplate(
        RhinoDoc document, RhinoTextRequest request, JewelleryText text, IFontOutlineSource font, string? substitutedFont)
    {
        var nameplate = RhinoTextGeometryEngine.BuildNameplate(request, text, font);
        if (nameplate.Plate is null || nameplate.Issues.Any(i => i.Severity == GeometryValidationSeverity.Error))
            return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(), "text.nameplate.invalid",
                RhinoTextGeometryEngine.FirstError(nameplate.Issues) ?? "No plate generated.");
        return CommitTextMeshes(document, request, new[] { nameplate.Plate }.Concat(nameplate.Letters.Select(l => l.Mesh)).Concat(nameplate.Attachments).ToArray(),
            nameplate.Issues, substitutedFont, nameplate.LengthMillimeters, nameplate.WidthMillimeters, false);
    }

    private RhinoTextResult CommitTextMeshes(RhinoDoc document, RhinoTextRequest request, IReadOnlyList<SettingMesh> meshes,
        IReadOnlyList<GeometryValidationIssue> issues, string? substitutedFont, double width, double height, bool translateLocal)
    {
        var revision = JJJewelCadPlugin.Instance?.WorkspaceRevision(document);
        if (revision is null) return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(), "text.document.unavailable", "Document revision unavailable.");
        using var draft = new Workspace.NativePreparedGeometry { Recipe = System.Text.Json.JsonSerializer.Serialize(request) };
        foreach (var mesh in meshes)
        {
            var brep = RhinoTextGeometryEngine.ToSolidBrep(document, mesh);
            if (brep is null) return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(), "text.solid.invalid", "Every part must convert; partial text is not committed.");
            draft.Parts.Add(brep);
            if ((translateLocal && !brep.Transform(Transform.Translation(request.OriginX, request.OriginY, request.OriginZ))) || !Workspace.NativeFinishingReview.Valid(brep))
                return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(), "text.solid.invalid", "A part is not a valid closed solid at the explicit placement.");
        }
        if (!Workspace.NativeFinishingReview.ReviewAndCommit(document, draft, request.Operation.ToString(), revision, "Independent prepared text/nameplate solids. No manufacturing certification."))
            return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(), "text.commit.refused", "Approval cancelled/stale or transaction refused; inspect document if rollback was uncertain.");
        var parts = draft.CommittedIds.Select((id, i) => new RhinoTextPart("part-" + i, id.ToString("D"),
            RhinoTextPartKind.Lettering, "prepared text body", VolumeOf(draft.Parts[i]), true, 1, 0)).ToArray();
        return new RhinoTextResult(request.DesignId, request.ComponentId, request.Operation.ToString(), true, parts,
            RhinoTextGeometryEngine.ToWarnings(issues), substitutedFont: substitutedFont, previousModelPreserved: false,
            textWidthMillimeters: width, textHeightMillimeters: height);
    }

    private RhinoTextResult EngraveOrEmboss(
        RhinoDoc document, RhinoTextRequest request, JewelleryText text, IFontOutlineSource font,
        string? substitutedFont, bool engrave)
    {
        RhinoTextResult Refuse(string reason) => RhinoTextResult.Refused(request.DesignId, request.ComponentId,
            request.Operation.ToString(), "text.boolean.refused", reason);
        if (request.Placement is not (RhinoTextPlacement.Planar or RhinoTextPlacement.Cylindrical))
            return Refuse("This boolean adapter supports explicit planar XY or world-Z cylindrical placement only; mapped relief is unavailable.");
        var matches = document.Objects.Where(o => o.Attributes.GetUserString(ComponentIdKey) == request.HostComponentId &&
            o.Attributes.GetUserString(ComponentIdKey) != request.ComponentId).Take(2).ToArray();
        if (matches.Length != 1 || matches[0].IsLocked || matches[0].IsHidden || matches[0].IsReference ||
            matches[0].Geometry is not Brep { IsSolid: true } host) return Refuse("Host must uniquely resolve to one editable solid Brep.");
        var revision = JJJewelCadPlugin.Instance?.WorkspaceRevision(document);
        if (revision is null) return Refuse("Document revision unavailable.");
        using var prepared = new Workspace.NativePreparedGeometry { ReplacementId = matches[0].Id, Original = host.DuplicateBrep(),
            Recipe = System.Text.Json.JsonSerializer.Serialize(request) };
        var placement = RhinoTextGeometryEngine.BuildLettering(request, text, font);
        if (!placement.Succeeded) return Refuse(RhinoTextGeometryEngine.FirstError(placement.Issues) ?? "Lettering produced no solids.");
        using var tools = new Workspace.NativePreparedGeometry();
        foreach (var letter in placement.Letters)
        {
            var cutter = RhinoTextGeometryEngine.ToSolidBrep(document, letter.Mesh);
            if (cutter is null) return Refuse("Every letter must become a solid; no partial-letter execution.");
            tools.Parts.Add(cutter);
            if (request.Relief == RhinoTextRelief.Recessed && request.Placement == RhinoTextPlacement.Planar && !cutter.Transform(Transform.Translation(request.OriginX, request.OriginY, request.OriginZ))) return Refuse("Placement failed.");
            if (!Workspace.NativeFinishingReview.Valid(cutter)) return Refuse("Invalid letter solid.");
        }
        Brep? working = host.DuplicateBrep();
        try
        {
            foreach (var cutter in tools.Parts)
            {
                using var before = VolumeMassProperties.Compute(working);
                var result = engrave ? Brep.CreateBooleanDifference(working, cutter, document.ModelAbsoluteTolerance) :
                    Brep.CreateBooleanUnion(new[] { working, cutter }, document.ModelAbsoluteTolerance);
                if (result is null || result.Length != 1)
                { if (result is not null) foreach (var part in result) part.Dispose(); return Refuse("Every letter must leave one connected solid; nothing committed."); }
                var next = result[0];
                using var after = VolumeMassProperties.Compute(next);
                if (!Workspace.NativeFinishingReview.Valid(next) || before is null || after is null ||
                    (engrave ? after.Volume >= before.Volume - Math.Pow(document.ModelAbsoluteTolerance, 3) : after.Volume <= before.Volume + Math.Pow(document.ModelAbsoluteTolerance, 3)))
                { next.Dispose(); return Refuse("Every letter must change host volume in the requested direction. Review explicit placement/depth."); }
                working.Dispose(); working = next;
            }
            prepared.Parts.Add(working); working = null;
            var volume = VolumeOf(prepared.Parts[0]);
            if (!Workspace.NativeFinishingReview.ReviewAndCommit(document, prepared, engrave ? "IPC planar engraving" : "IPC planar emboss", revision,
                "Host ID preserved; explicit world coordinates. No automatic lift. Old parametric baseline becomes stale.")) return Refuse("Geometry approval cancelled, stale or transaction refused; inspect host if rollback was reported uncertain.");
            return new RhinoTextResult(request.DesignId, request.ComponentId, request.Operation.ToString(), true,
                new[] { new RhinoTextPart("host", matches[0].Id.ToString("D"), RhinoTextPartKind.Host, engrave ? "engraved" : "embossed", volume, true, 1, 0) },
                RhinoTextGeometryEngine.ToWarnings(placement.Issues), substitutedFont: substitutedFont, previousModelPreserved: false,
                textWidthMillimeters: placement.ArcLengthMillimeters, textHeightMillimeters: 0);
        }
        finally { working?.Dispose(); }
    }

    /// <summary>
    /// Finds the host body by component id.
    ///
    /// Matching on the user string the component command service writes is deliberate: it is the same key that survives a
    /// save and reopen, so an engraving requested after reopening the file finds the same body it would have found before.
    /// </summary>
    private static (RhinoObject Object, Guid Id)? FindHost(RhinoDoc document, string hostComponentId, string ownComponentId)
    {
        RhinoObject? match = null;
        foreach (var item in document.Objects)
        {
            if (item is null) continue;
            var value = item.Attributes.GetUserString(ComponentIdKey);
            if (!string.Equals(value, hostComponentId, StringComparison.OrdinalIgnoreCase)) continue;
            if (string.Equals(value, ownComponentId, StringComparison.OrdinalIgnoreCase)) continue;
            if (item is BrepObject) { match = item; break; }
            match ??= item;
        }
        return match is null ? null : (match, match.Id);
    }

    /// <summary>Adds one domain mesh as a solid Brep, reporting why when it cannot.</summary>
    private static bool AddBody(
        RhinoDoc document, RhinoTextRequest request, SettingMesh mesh, string label, RhinoTextPartKind kind,
        List<Guid> added, List<RhinoTextPart> parts, out string? error)
    {
        error = null;
        var brep = RhinoTextGeometryEngine.ToSolidBrep(document, mesh);
        if (brep is null || !brep.IsValid)
        {
            error = $"The part '{label}' could not be converted to a valid Rhino solid.";
            return false;
        }

        var attributes = BuildAttributes(request, label);
        attributes.Name = $"{Describe(request)} / {label}";
        var id = document.Objects.AddBrep(brep, attributes);
        if (id == Guid.Empty)
        {
            error = $"Rhino refused the part '{label}'.";
            return false;
        }

        added.Add(id);
        parts.Add(new RhinoTextPart(
            kind.ToString().ToLowerInvariant() + "-" + parts.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
            id.ToString("D"), kind, label,
            volumeCubicMillimeters: mesh.VolumeCubicMillimeters(),
            isClosedSolid: brep.IsSolid,
            contourCount: 1,
            counterCount: 0));
        return true;
    }

    /// <summary>
    /// Deletes everything added inside the current undo record and closes it.
    ///
    /// Closing the record is what makes the rollback visible as one undo step rather than as a dozen deletions the user has
    /// to unwind by hand.
    /// </summary>
    private static void RollBack(RhinoDoc document, List<Guid> added, uint undoSerial)
    {
        foreach (var id in added)
        {
            try { document.Objects.Delete(id, true); }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
            {
                // Nothing useful can be done here; the undo record still lets the user step back.
            }
        }
        added.Clear();
        document.EndUndoRecord(undoSerial);
    }

    private static ObjectAttributes BuildAttributes(RhinoTextRequest request, string partLabel)
    {
        var attributes = new ObjectAttributes();
        attributes.SetUserString(ComponentIdKey, request.ComponentId);
        attributes.SetUserString(DesignIdKey, request.DesignId);
        attributes.SetUserString(TextKey, request.Content.Length > 200 ? request.Content.Substring(0, 200) : request.Content);
        attributes.SetUserString(FontKey, string.IsNullOrWhiteSpace(request.FontStyle)
            ? request.FontFamily
            : request.FontFamily + "|" + request.FontStyle);
        attributes.SetUserString(OperationKey, request.Operation.ToString());
        attributes.SetUserString(PartKey, partLabel);
        attributes.SetUserString(UserStringPrefix, "1");
        return attributes;
    }

    /// <summary>A short human description, used for the object name a user sees in the layer panel.</summary>
    private static string Describe(RhinoTextRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.DisplayName)) return request.DisplayName!;
        var content = request.Content.Replace('\n', ' ').Trim();
        if (content.Length > 40) content = content.Substring(0, 40).TrimEnd() + "...";
        return content.Length == 0 ? "Text" : content;
    }

    private static double VolumeOf(Brep brep)
    {
        var properties = VolumeMassProperties.Compute(brep);
        return properties is null ? 0d : properties.Volume;
    }
}
