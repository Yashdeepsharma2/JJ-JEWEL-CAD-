namespace JJ.JewelCad.Domain.Export;

/// <summary>
/// The format families this application deals in, and — the part that matters — whether a file in that format is an editable model or a
/// frozen snapshot of one.
///
/// <para><b>Why this distinction is in the type system rather than in the documentation.</b> A jeweller who is sent an STL and expected to
/// edit it will discover the loss in their own CAD program, after the design has been committed to. A customer told "we export STEP" and handed
/// an STL has been misled about what came back. If the family carries <see cref="IsEditableModel"/>, then every screen, manifest and package
/// summary can say "mesh — not editable" without any caller having to remember the rule.</para>
///
/// <para><b>Why it is not the format string.</b> Rhino decides what it can write from its installed exporters, not from a list this code owns.
/// So a family is a claim about the *kind* of file — a boundary representation or a triangle soup — and whether a particular machine can
/// actually produce it is a separate question answered at run time.</para>
/// </summary>
public enum ExportFormatFamily
{
    /// <summary>An editable boundary-representation model that another CAD system can open and modify.</summary>
    EditableModel = 0,

    /// <summary>A triangle mesh: exact enough to print, not something to edit.</summary>
    Mesh = 1,

    /// <summary>A two-dimensional drawing: curves, dimensions and annotation, with no solid.</summary>
    Drawing = 2,

    /// <summary>A package of several files with a manifest.</summary>
    Package = 3
}

/// <summary>
/// How a format is tested, and what this build may claim about it.
///
/// <para><b>Why support is a state rather than a boolean.</b> "We support STEP" is either true or false on a given machine on a given day, and a
/// build that hardcodes `true` is claiming something it has not checked. Support here starts <see cref="Unknown"/> and becomes
/// <see cref="VerifiedOnThisMachine"/> only after an actual export returned success. <see cref="NotAvailable"/> is a recorded failure, not an
/// absence of information.</para>
/// </summary>
public enum ExportFormatSupport
{
    /// <summary>Nobody has tried. The only honest starting state for a format whose availability depends on the installed Rhino.</summary>
    Unknown = 0,

    /// <summary>An export to this format succeeded on this machine, and the file was found on disk afterwards.</summary>
    VerifiedOnThisMachine = 1,

    /// <summary>An export was attempted and failed. The reason is recorded with it.</summary>
    NotAvailable = 2,

    /// <summary>Rhino describes the format as native, so no exporter is required. 3DM is the only one.</summary>
    Native = 3
}

/// <summary>
/// One exchange format this application knows how to ask Rhino for.
///
/// <para><b>What a format record is allowed to say.</b> It carries the extension Rhino keys on, the family that tells a user whether the file is
/// editable, and the support state that was actually observed. It does not carry a claim that the exporter exists: that is discovered by
/// calling <c>Export</c> and reading the answer.</para>
///
/// <para><b>Why extensions are a list.</b> Rhino resolves the exporter from the extension, so a format that accepts both <c>.step</c> and
/// <c>.stp</c> is one format with two spellings. Storing both means a user's file name is respected instead of being rewritten to whichever
/// spelling this code happened to prefer.</para>
/// </summary>
public sealed record ExportFormat
{
    public string Id { get; }
    public string DisplayName { get; }
    public ExportFormatFamily Family { get; }

    /// <summary>Every extension Rhino accepts for this format, lower-case and without the dot, most common first.</summary>
    public IReadOnlyList<string> Extensions { get; }

    /// <summary>What to tell a user about what the file will and will not contain.</summary>
    public string Limitation { get; }

    /// <summary>Whether this format carries the layers and object names a catalogue needs.</summary>
    public bool CarriesLayers { get; }

    /// <summary>Whether this format can carry colour, which matters for a material preview export.</summary>
    public bool CarriesColour { get; }

    private ExportFormat(
        string id,
        string displayName,
        ExportFormatFamily family,
        IReadOnlyList<string> extensions,
        string limitation,
        bool carriesLayers,
        bool carriesColour)
    {
        if ((id is null || string.IsNullOrWhiteSpace(id)))
            throw new DomainValidationException("An export format needs an id.", nameof(id));

        if (extensions is null || extensions.Count == 0)
            throw new DomainValidationException("An export format needs at least one extension.", nameof(extensions));

        Id = id.Trim();
        DisplayName = (displayName is null || string.IsNullOrWhiteSpace(displayName)) ? Id : displayName.Trim();
        Family = family;
        Extensions = Array.AsReadOnly(extensions.Select(NormaliseExtension).Distinct(StringComparer.Ordinal).ToArray());
        Limitation = (limitation is null || string.IsNullOrWhiteSpace(limitation)) ? string.Empty : limitation.Trim();
        CarriesLayers = carriesLayers;
        CarriesColour = carriesColour;
    }

    public static ExportFormat Create(
        string id,
        string displayName,
        ExportFormatFamily family,
        IEnumerable<string> extensions,
        string limitation,
        bool carriesLayers = false,
        bool carriesColour = false) =>
        new(id, displayName, family, extensions.ToArray(), limitation, carriesLayers, carriesColour);

    /// <summary>Whether a file name ends in one of this format's extensions.</summary>
    public bool MatchesFileName(string path)
    {
        if ((path is null || string.IsNullOrWhiteSpace(path))) return false;

        var cleaned = path.Trim().ToLowerInvariant();

        return Extensions.Any(extension =>
            cleaned.EndsWith("." + extension, StringComparison.Ordinal));
    }

    /// <summary>The extension this format prefers, which is the first one.</summary>
    public string PrimaryExtension => Extensions[0];

    /// <summary>
    /// Whether a file in this format is something the user can go on editing.
    ///
    /// The single most important boolean in this file: it is what stops a mesh being presented as a CAD model.
    /// </summary>
    public bool IsEditableModel => Family == ExportFormatFamily.EditableModel;

    private static string NormaliseExtension(string extension)
    {
        var cleaned = (extension ?? string.Empty).Trim().TrimStart('.').ToLowerInvariant();

        if (cleaned.Length == 0)
            throw new DomainValidationException("A format extension cannot be empty.", nameof(extension));

        if (cleaned.Contains('/') || cleaned.Contains('\\') || cleaned.Contains(' '))
            throw new DomainValidationException($"'{cleaned}' is not a usable file extension.", nameof(extension));

        return cleaned;
    }

    public override string ToString() => $"{DisplayName} ({string.Join(", ", Extensions.Select(extension => "." + extension))})";
}

/// <summary>
/// The formats this application offers, each with an honest statement of what it loses.
///
/// <para><b>What this table does not say.</b> It does not say that a given machine can write any of them except 3DM. The support column starts
/// <see cref="ExportFormatSupport.Unknown"/> for all but 3DM, and only an actual export moves it. A user therefore sees "not yet tested" rather
/// than a green tick that means nothing.</para>
///
/// <para><b>Why the limitations are written from what each format genuinely cannot carry.</b> A STEP file loses Rhino's object user strings and
/// its render meshes; an STL is triangles with no topology at all beyond connectivity; a DXF carries curves and text with no solid. Those are
/// properties of the formats, not of this implementation, and a user deciding which one to send to a manufacturer needs them.</para>
/// </summary>
public static class ExportFormats
{
    public const string ThreeDmId = "3dm";
    public const string StepId = "step";
    public const string IgesId = "iges";
    public const string StlId = "stl";
    public const string ObjId = "obj";
    public const string ThreeMfId = "3mf";
    public const string DxfId = "dxf";
    public const string DwgId = "dwg";
    public const string SatId = "sat";

    private static readonly IReadOnlyList<ExportFormat> _all = Array.AsReadOnly(new[]
    {
        ExportFormat.Create(
            ThreeDmId, "Rhino 3DM", ExportFormatFamily.EditableModel, new[] { "3dm" },
            "Rhino's own format. Keeps layers, names, materials, user strings and the full NURBS geometry, so it opens here exactly as " +
            "it left. Only Rhino reads it natively; a vendor without Rhino needs another format.",
            carriesLayers: true, carriesColour: true),

        ExportFormat.Create(
            StepId, "STEP", ExportFormatFamily.EditableModel, new[] { "step", "stp" },
            "An ISO boundary-representation exchange format, and the right choice for sending real solid geometry to another CAD system. " +
            "Layers and names generally survive; Rhino's render meshes and user strings do not, and a re-import is a new model rather than " +
            "the original.",
            carriesLayers: true, carriesColour: false),

        ExportFormat.Create(
            IgesId, "IGES", ExportFormatFamily.EditableModel, new[] { "iges", "igs" },
            "An older surface exchange format. It carries surfaces well and solids poorly, so a solid may arrive as a set of trimmed " +
            "surfaces that the receiving system has to re-join. Prefer STEP where the receiver accepts it.",
            carriesLayers: true, carriesColour: true),

        ExportFormat.Create(
            StlId, "STL", ExportFormatFamily.Mesh, new[] { "stl" },
            "Triangles only. No layers, no names, no units recorded in the file, and no way back to the NURBS model it came from. It is " +
            "what a printer or a casting service needs and the wrong thing to send someone who intends to edit the design.",
            carriesLayers: false, carriesColour: false),

        ExportFormat.Create(
            ObjId, "Wavefront OBJ", ExportFormatFamily.Mesh, new[] { "obj" },
            "A mesh with optional material and texture references. Useful for a visualisation pipeline; not an engineering exchange format, " +
            "and it carries no units.",
            carriesLayers: false, carriesColour: true),

        ExportFormat.Create(
            ThreeMfId, "3MF", ExportFormatFamily.Mesh, new[] { "3mf" },
            "A modern print format that records units and can carry several objects in one file. Rhino support depends on the installed " +
            "exporter, which this build verifies at run time rather than assuming.",
            carriesLayers: false, carriesColour: true),

        ExportFormat.Create(
            DxfId, "DXF", ExportFormatFamily.Drawing, new[] { "dxf" },
            "Curves, text and dimensions in a 2D or 3D interchange format. A technical drawing is flat by nature: it records what a section " +
            "looks like, not the solid it was cut from.",
            carriesLayers: true, carriesColour: true),

        ExportFormat.Create(
            DwgId, "DWG", ExportFormatFamily.Drawing, new[] { "dwg" },
            "Autodesk's native drawing format. Whether this installation can write it depends on the installed translator and its licence, " +
            "which this build checks by attempting an export rather than asserting support.",
            carriesLayers: true, carriesColour: true),

        ExportFormat.Create(
            SatId, "SAT (ACIS)", ExportFormatFamily.EditableModel, new[] { "sat" },
            "An ACIS solids export. Availability depends on the installed translator. Solids and their topology are the point; appearance " +
            "and naming are largely lost.",
            carriesLayers: false, carriesColour: false)
    });

    public static IReadOnlyList<ExportFormat> All => _all;

    public static ExportFormat? ById(string id) =>
        _all.FirstOrDefault(format => string.Equals(format.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The format a file name asks for, resolved from its extension.
    ///
    /// Returns null rather than a default, because guessing would pick a format the user did not ask for and write it under the name they
    /// gave — the worst possible outcome for an export.
    /// </summary>
    public static ExportFormat? ForFileName(string path) =>
        _all.FirstOrDefault(format => format.MatchesFileName(path));

    /// <summary>The formats a manufacturer or printer accepts: the meshes.</summary>
    public static IReadOnlyList<ExportFormat> MeshFormats =>
        _all.Where(format => format.Family == ExportFormatFamily.Mesh).ToArray();

    /// <summary>The formats another CAD system can open and edit.</summary>
    public static IReadOnlyList<ExportFormat> EditableModelFormats =>
        _all.Where(format => format.IsEditableModel).ToArray();

    /// <summary>The 2D drawing formats.</summary>
    public static IReadOnlyList<ExportFormat> DrawingFormats =>
        _all.Where(format => format.Family == ExportFormatFamily.Drawing).ToArray();
}
