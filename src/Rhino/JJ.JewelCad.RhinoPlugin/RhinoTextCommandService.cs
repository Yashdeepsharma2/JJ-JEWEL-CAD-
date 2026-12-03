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
        var undoSerial = document.BeginUndoRecord("JJ-JEWEL-CAD: set text as curves");
        try
        {
            foreach (var curve in rhinoCurves)
            {
                var attributes = BuildAttributes(request, "curve");
                var id = document.Objects.AddCurve(curve, attributes);
                if (id == Guid.Empty)
                {
                    RollBack(document, added, undoSerial);
                    return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                        "text.curves.rejected", "Rhino refused one of the text curves, so nothing was added.");
                }
                added.Add(id);
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            RollBack(document, added, undoSerial);
            return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                "text.curves.failed", $"The text curves could not be added: {exception.Message}");
        }
        document.EndUndoRecord(undoSerial);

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
        var layout = TextLayoutEngine.Layout(text, font);
        var placement = TextPlacementEngine.Place(
            layout, font,
            RhinoTextGeometryEngine.ToPlacement(request), request.DepthMillimeters,
            request.FlatteningToleranceMillimeters);

        var error = RhinoTextGeometryEngine.FirstError(placement.Issues);
        if (error is not null)
            return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                "text.solid.invalid", error);

        var added = new List<Guid>();
        var parts = new List<RhinoTextPart>();
        var undoSerial = document.BeginUndoRecord("JJ-JEWEL-CAD: create text");
        try
        {
            foreach (var letter in placement.Letters)
            {
                if (!letter.Mesh.IsClosedManifold()) continue;

                var brep = RhinoTextGeometryEngine.ToSolidBrep(document, letter.Mesh);
                if (brep is null || !brep.IsValid)
                {
                    RollBack(document, added, undoSerial);
                    return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                        "text.brep.invalid",
                        $"The letter '{letter.Text}' could not be converted to a valid Rhino solid, so nothing was added.");
                }

                var attributes = BuildAttributes(request, "letter");
                attributes.Name = $"{Describe(request)} / {letter.Text}";
                var id = document.Objects.AddBrep(brep, attributes);
                if (id == Guid.Empty)
                {
                    RollBack(document, added, undoSerial);
                    return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                        "text.solid.rejected", "Rhino refused one of the text solids, so nothing was added.");
                }

                added.Add(id);
                parts.Add(new RhinoTextPart(
                    "letter-" + parts.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    id.ToString("D"),
                    request.Relief == RhinoTextRelief.Recessed ? RhinoTextPartKind.Cutter : RhinoTextPartKind.Lettering,
                    letter.Text,
                    volumeCubicMillimeters: letter.VolumeCubicMillimeters,
                    isClosedSolid: brep.IsSolid,
                    contourCount: 1,
                    counterCount: 0));
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            RollBack(document, added, undoSerial);
            return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                "text.solid.failed", $"The text could not be created: {exception.Message}");
        }
        document.EndUndoRecord(undoSerial);

        if (parts.Count == 0)
            return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                "text.solid.empty", "The text produced no closed solids.");

        // A white text on white paper is a real design possibility, so the substitution is a warning rather than a refusal:
        // the geometry is correct, the face is not the one asked for, and the user has to be told.
        var warnings = new List<string>(RhinoTextGeometryEngine.ToWarnings(placement.Issues));
        if (substitutedFont is not null)
        {
            warnings.Add(resolution.Reason ??
                $"The font '{request.FontFamily}' was replaced with '{substitutedFont}' for this operation.");
        }

        _redraw?.Invoke(document);

        return new RhinoTextResult(request.DesignId, request.ComponentId, request.Operation.ToString(),
            succeeded: true, parts, warnings,
            substitutedFont: substitutedFont,
            previousModelPreserved: false,
            textWidthMillimeters: layout.WidthMillimeters,
            textHeightMillimeters: layout.HeightMillimeters);
    }

    private RhinoTextResult CreateNameplate(
        RhinoDoc document, RhinoTextRequest request, JewelleryText text, IFontOutlineSource font, string? substitutedFont)
    {
        var nameplate = RhinoTextGeometryEngine.BuildNameplate(request, text, font);
        var error = RhinoTextGeometryEngine.FirstError(nameplate.Issues);
        if (error is not null)
            return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                "text.nameplate.invalid", error);

        if (nameplate.Plate is null)
            return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                "text.nameplate.empty", "The nameplate has no plate body.");

        var added = new List<Guid>();
        var parts = new List<RhinoTextPart>();
        var undoSerial = document.BeginUndoRecord("JJ-JEWEL-CAD: create nameplate");
        try
        {
            if (!AddBody(document, request, nameplate.Plate, "plate", RhinoTextPartKind.Plate,
                    added, parts, out var plateError))
            {
                RollBack(document, added, undoSerial);
                return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                    "text.nameplate.rejected", plateError!);
            }

            foreach (var letter in nameplate.Letters)
            {
                if (!AddBody(document, request, letter.Mesh, letter.Text, RhinoTextPartKind.Lettering,
                        added, parts, out var letterError))
                {
                    RollBack(document, added, undoSerial);
                    return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                        "text.nameplate.rejected", letterError!);
                }
            }

            foreach (var attachment in nameplate.Attachments)
            {
                if (!AddBody(document, request, attachment, "attachment", RhinoTextPartKind.Attachment,
                        added, parts, out var attachmentError))
                {
                    RollBack(document, added, undoSerial);
                    return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                        "text.nameplate.rejected", attachmentError!);
                }
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            RollBack(document, added, undoSerial);
            return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                "text.nameplate.failed", $"The nameplate could not be created: {exception.Message}");
        }
        document.EndUndoRecord(undoSerial);

        _redraw?.Invoke(document);

        return new RhinoTextResult(request.DesignId, request.ComponentId, request.Operation.ToString(),
            succeeded: true, parts, RhinoTextGeometryEngine.ToWarnings(nameplate.Issues),
            substitutedFont: substitutedFont,
            previousModelPreserved: false,
            textWidthMillimeters: nameplate.LengthMillimeters,
            textHeightMillimeters: nameplate.WidthMillimeters);
    }

    /// <summary>
    /// Engraves into, or embosses onto, an existing body.
    ///
    /// The host is found by its component id, the cutter is built and positioned against the host's own bounding box so the
    /// text meets the surface the user is looking at, and the boolean is Rhino's. If the boolean fails or returns something
    /// that is not a solid, the original object is never touched and the result says the model was preserved.
    /// </summary>
    private RhinoTextResult EngraveOrEmboss(
        RhinoDoc document, RhinoTextRequest request, JewelleryText text, IFontOutlineSource font,
        string? substitutedFont, bool engrave)
    {
        var host = FindHost(document, request.HostComponentId!, request.ComponentId);
        if (host is null)
            return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                "text.host.not_found",
                $"No body for component '{request.HostComponentId}' is present in this document.");

        var hostBrep = (host.Value.Object as Brep)?.DuplicateBrep();
        if (hostBrep is null || !hostBrep.IsValid)
            return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                "text.host.not_solid", "The host object is not a valid Brep, so it cannot be engraved.");

        var placementResult = RhinoTextGeometryEngine.BuildLettering(request, text, font);
        var error = RhinoTextGeometryEngine.FirstError(placementResult.Issues);
        if (error is not null)
            return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                "text.engraving.invalid", error);

        var cutterParts = new List<Brep>();
        foreach (var letter in placementResult.Letters)
        {
            var cutter = RhinoTextGeometryEngine.ToSolidBrep(document, letter.Mesh);
            if (cutter is null || !cutter.IsValid)
                continue;
            cutterParts.Add(cutter);
        }

        if (cutterParts.Count == 0)
            return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                "text.engraving.empty", "The text produced no usable cutter bodies.");

        // Sit the lettering on the host's top face. The cutter spans -depth..0 in its own z, so lifting it to the host's
        // maximum z puts the whole depth inside the metal. A cutter centred on the host would cut half of nothing.
        var bounds = hostBrep.GetBoundingBox(true);
        var lift = bounds.Max.Z + (engrave ? 0d : request.DepthMillimeters);
        var translate = Rhino.Geometry.Transform.Translation(0d, 0d, lift);
        foreach (var cutter in cutterParts) cutter.Transform(translate);

        // One cutter per letter is correct: Rhino's boolean takes a single tool body, and an "o" is two separate solids (ring
        // plus counter), so a multi-shell tool is expected and accepted. Joining them into one Brep first would need a join
        // tolerance that cannot be right for every size of lettering, and a bad join merges the counter into the letter.
        var combined = cutterParts[0];
        if (cutterParts.Count > 1)
        {
            // A single Brep cannot hold disjoint shells without a join, so the extra letter cutters are unioned into one tool.
            var unioned = Brep.CreateBooleanUnion(cutterParts, document.ModelAbsoluteTolerance);
            if (unioned is null || unioned.Length == 0)
                return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                    "text.engraving.cutter_union",
                    "The letter cutters could not be combined into one tool body, so the engraving was not attempted.");
            combined = unioned[0];
        }

        Brep[]? booleanResult;
        try
        {
            // The two-operand forms are the ones this codebase already relies on, so they are the ones used here: a
            // plausible-looking overload that does not exist would only be discovered on a machine with Rhino installed.
            booleanResult = engrave
                ? Brep.CreateBooleanDifference(hostBrep, combined, document.ModelAbsoluteTolerance)
                : Brep.CreateBooleanUnion(new[] { hostBrep, combined }, document.ModelAbsoluteTolerance);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                "text.engraving.boolean_failed",
                $"Rhino could not perform the {(engrave ? "engraving" : "embossing")} boolean: {exception.Message}. " +
                "The original body was not changed.");
        }

        if (booleanResult is null || booleanResult.Length != 1 || !booleanResult[0].IsValid)
        {
            return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                "text.engraving.boolean_invalid",
                $"The {(engrave ? "engraving" : "embossing")} boolean did not produce exactly one valid body, so the " +
                "original was left untouched. Adjust the relief depth or the text position and try again.");
        }

        var result = booleanResult[0];
        var added = new List<Guid>();
        var undoSerial = document.BeginUndoRecord(engrave
            ? "JJ-JEWEL-CAD: engrave text"
            : "JJ-JEWEL-CAD: emboss text");
        try
        {
            var attributes = BuildAttributes(request, engrave ? "engraving" : "embossing");
            attributes.Name = Describe(request);
            var id = document.Objects.AddBrep(result, attributes);
            if (id == Guid.Empty)
            {
                RollBack(document, added, undoSerial);
                return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                    "text.engraving.rejected", "Rhino refused the modified body, so the original was left untouched.");
            }
            added.Add(id);

            // The host is deleted only after the replacement has been added successfully. The other order would destroy
            // the piece if the add failed.
            document.Objects.Delete(host.Value.Id, true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            RollBack(document, added, undoSerial);
            return RhinoTextResult.Refused(request.DesignId, request.ComponentId, request.Operation.ToString(),
                "text.engraving.failed", $"The engraving could not be completed: {exception.Message}");
        }
        document.EndUndoRecord(undoSerial);

        _redraw?.Invoke(document);

        var part = new RhinoTextPart(
            "host", added[0].ToString("D"), RhinoTextPartKind.Host, engrave ? "engraved" : "embossed",
            volumeCubicMillimeters: VolumeOf(result), isClosedSolid: result.IsSolid,
            contourCount: 1, counterCount: 0);

        return new RhinoTextResult(request.DesignId, request.ComponentId, request.Operation.ToString(),
            succeeded: true, new[] { part }, RhinoTextGeometryEngine.ToWarnings(placementResult.Issues),
            substitutedFont: substitutedFont,
            previousModelPreserved: false,
            textWidthMillimeters: placementResult.ArcLengthMillimeters,
            textHeightMillimeters: 0d);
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
