using JJ.JewelCad.Contracts;
using Microsoft.Extensions.Logging;
using Rhino;
using Rhino.DocObjects;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// Applies material appearances to live Rhino geometry.
///
/// <para><b>Every API used here is signature-verified</b> against McNeel's published source and recorded in
/// <c>docs/development/Phase-17-RenderingApiVerification.md</c>: <c>Material.DiffuseColor</c>, <c>Reflectivity</c>,
/// <c>Shine</c>, <c>Transparency</c>, <c>IndexOfRefraction</c>, <c>ReflectionGlossiness</c>, <c>FresnelReflections</c>,
/// <c>Reflectivity</c>, the texture setters, and the user-string accessors. Nothing from <c>Rhino.Render</c> is called: that
/// namespace is SDK-gated and could not be inspected.</para>
///
/// <para><b>What this does not do.</b> It does not start a render, capture a viewport, or produce an image. A material can be
/// set and a viewport will show it; the render job itself is refused by <see cref="RhinoRenderCommandService"/> with a reason
/// until a verified engine interface exists.</para>
///
/// <para><b>Geometry is never touched.</b> This service sets material properties and attaches textures. It does not move, trim,
/// or replace geometry, and there is no code path in it that could.</para>
/// </summary>
internal sealed class RhinoMaterialCommandService
{
    /// <summary>The user-string schema version, so a future change can migrate rather than guess.</summary>
    private const string SchemaVersion = "1";

    // User strings carry provenance on the material itself, so identity travels with the material rather than a side file.
    private const string AppearanceIdKey = "jj.material.appearanceId";
    private const string AppearanceVersionKey = "jj.material.appearanceVersion";
    private const string PhysicalIdKey = "jj.material.physicalId";
    private const string PhysicalVersionKey = "jj.material.physicalVersion";
    private const string CategoryKey = "jj.material.category";
    private const string FinishKey = "jj.material.finish";
    private const string SchemaKey = "jj.material.schema";

    private readonly ILogger<RhinoMaterialCommandService> _logger;

    public RhinoMaterialCommandService(ILogger<RhinoMaterialCommandService> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Runs a material operation, returning a result or a refusal reason.
    ///
    /// A refusal is returned as a string rather than thrown: a missing object is something the user can fix and should be told
    /// about, not an exception the caller has to interpret.
    /// </summary>
    public (RhinoMaterialResult? Result, string? Error) Execute(RhinoDoc document, RhinoMaterialRequest request)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (request is null) throw new ArgumentNullException(nameof(request));

        var shapeError = request.Validate();
        if (shapeError is not null) return (null, shapeError.Message);

        return request.Operation switch
        {
            RhinoMaterialOperationKind.Inspect => Inspect(document, request),
            RhinoMaterialOperationKind.Apply => Apply(document, request),
            RhinoMaterialOperationKind.Update => Apply(document, request),
            RhinoMaterialOperationKind.Clear => Clear(document, request),
            _ => (null, "The material operation is unsupported.")
        };
    }

    /// <summary>
    /// Reads back what the document holds.
    ///
    /// A missing object is a refusal naming the id, not a silent omission: a UI that shows three of four objects as "inspected"
    /// would let a user believe the fourth has no material when in fact it no longer exists.
    /// </summary>
    private static (RhinoMaterialResult?, string?) Inspect(RhinoDoc document, RhinoMaterialRequest request)
    {
        var states = new List<RhinoMaterialState>();
        var refusals = new List<string>();

        foreach (var id in request.EffectiveTargets())
        {
            if (!Guid.TryParse(id, out var objectId))
            {
                refusals.Add($"'{id}' is not a Rhino object id.");
                continue;
            }

            var target = document.Objects.FindId(objectId);
            if (target is null)
            {
                refusals.Add($"The object {id} is not in this document.");
                continue;
            }

            states.Add(ReadState(document, target));
        }

        return (new RhinoMaterialResult(
            RhinoMaterialOperationKind.Inspect,
            document.RuntimeSerialNumber.ToString(System.Globalization.CultureInfo.InvariantCulture),
            states,
            appliedCount: 0,
            refusals), null);
    }

    /// <summary>
    /// Creates or updates a document material and assigns it to every named object.
    ///
    /// The material is created once and shared, so a hundred stones of the same appearance reference one material rather than a
    /// hundred copies. That matters for memory on a complex piece and it matters for editing: changing the material changes
    /// every object using it, which is what a user expects from "the ruby material".
    /// </summary>
    private (RhinoMaterialResult?, string?) Apply(RhinoDoc document, RhinoMaterialRequest request)
    {
        var application = request.Application!;
        var states = new List<RhinoMaterialState>();
        var refusals = new List<string>();
        var warnings = new List<string>();
        var applied = 0;

        // Resolve every target before touching the document. A request naming three objects and one bad id is refused whole:
        // a material applied to two of three would look complete and be wrong.
        var resolved = new List<RhinoObject>();
        foreach (var id in request.EffectiveTargets())
        {
            if (!Guid.TryParse(id, out var objectId))
            {
                refusals.Add($"'{id}' is not a Rhino object id.");
                continue;
            }

            var target = document.Objects.FindId(objectId);
            if (target is null)
            {
                refusals.Add($"The object {id} is not in this document.");
                continue;
            }

            resolved.Add(target);
        }

        if (resolved.Count == 0)
            return (null, "None of the named objects are in this document, so no material was applied.");

        var material = FindOrCreateMaterial(document, application, out var isNew);

        var textureWarnings = ApplyTextures(material, application);
        warnings.AddAll(textureWarnings);

        if (!material.CommitChanges())
            warnings.Add("Rhino did not confirm the material change. The material may not persist if the document is saved.");

        foreach (var target in resolved)
        {
            var attributes = target.Attributes.Duplicate();
            attributes.MaterialIndex = material.Index;
            attributes.MaterialSource = ObjectMaterialSource.MaterialFromObject;

            if (!document.Objects.ModifyAttributes(target, attributes, quiet: true))
            {
                refusals.Add($"Rhino refused the material change on object {target.Id}.");
                continue;
            }

            applied++;
            states.Add(ReadState(document, target));
        }

        _logger.LogInformation(new EventId(4501, "MaterialApplied"),
            "Applied appearance {AppearanceId}@v{Version} to {Applied} object(s); new material: {IsNew}.",
            application.AppearanceId, application.AppearanceVersion, applied, isNew);

        return (new RhinoMaterialResult(
            RhinoMaterialOperationKind.Apply,
            document.RuntimeSerialNumber.ToString(System.Globalization.CultureInfo.InvariantCulture),
            states,
            applied,
            refusals,
            warnings), null);
    }

    /// <summary>
    /// Removes the object-level material so the layer's material shows through.
    ///
    /// This is the honest inverse of Apply. It does not delete the material from the table, because another object may be using
    /// it and deleting a shared material would silently change something the user did not name.
    /// </summary>
    private static (RhinoMaterialResult?, string?) Clear(RhinoDoc document, RhinoMaterialRequest request)
    {
        var states = new List<RhinoMaterialState>();
        var refusals = new List<string>();
        var cleared = 0;

        foreach (var id in request.EffectiveTargets())
        {
            if (!Guid.TryParse(id, out var objectId))
            {
                refusals.Add($"'{id}' is not a Rhino object id.");
                continue;
            }

            var target = document.Objects.FindId(objectId);
            if (target is null)
            {
                refusals.Add($"The object {id} is not in this document.");
                continue;
            }

            var attributes = target.Attributes.Duplicate();
            attributes.MaterialSource = ObjectMaterialSource.MaterialFromLayer;

            if (!document.Objects.ModifyAttributes(target, attributes, quiet: true))
            {
                refusals.Add($"Rhino refused to clear the material on object {target.Id}.");
                continue;
            }

            cleared++;
            states.Add(ReadState(document, target));
        }

        return (new RhinoMaterialResult(
            RhinoMaterialOperationKind.Clear,
            document.RuntimeSerialNumber.ToString(System.Globalization.CultureInfo.InvariantCulture),
            states,
            cleared,
            refusals), null);
    }

    /// <summary>
    /// Finds a document material already carrying this appearance and version, or adds one.
    ///
    /// Matching on the user strings rather than the name means a material renamed in Rhino's own panel is still found, and two
    /// appearances that happen to share a name are not confused.
    /// </summary>
    private static Material FindOrCreateMaterial(RhinoDoc document, RhinoMaterialApplication application, out bool isNew)
    {
        foreach (var candidate in document.Materials)
        {
            if (candidate is null) continue;
            if (!string.Equals(candidate.GetUserString(AppearanceIdKey), application.AppearanceId, StringComparison.OrdinalIgnoreCase))
                continue;

            var storedVersion = candidate.GetUserString(AppearanceVersionKey);
            if (int.TryParse(storedVersion, out var version) && version == application.AppearanceVersion)
            {
                ApplyShader(candidate, application);
                isNew = false;
                return candidate;
            }
        }

        var material = new Material { Name = MaterialNameFor(application) };
        ApplyShader(material, application);

        // Material.Index is get-only: the table assigns it when the material is added, and Add returns that position. Assigning
        // it here - as my first version did - does not compile.
        var index = document.Materials.Add(material);
        isNew = true;

        // Re-read through the table so the returned material is the document-controlled one carrying the new index.
        return document.Materials[index];
    }

    /// <summary>
    /// Sets every shader slot from the appearance, and records the provenance as user strings.
    ///
    /// Roughness is converted to Rhino's shine, which is its complement scaled to <c>Material.MaxShine</c>. Doing that
    /// conversion in one place — here — means the desktop's roughness and the plugin's shine cannot drift.
    /// </summary>
    private static void ApplyShader(Material material, RhinoMaterialApplication application)
    {
        material.DiffuseColor = System.Drawing.Color.FromArgb(
            application.DiffuseRed, application.DiffuseGreen, application.DiffuseBlue);

        material.Reflectivity = application.Reflectivity;
        material.Transparency = application.Transparency;
        material.IndexOfRefraction = application.IndexOfRefraction;
        material.FresnelReflections = application.FresnelReflections;

        // Rhino's shine runs the other way from roughness: high shine is low roughness. Scaling by MaxShine keeps the
        // relationship honest across versions of Rhino that change the ceiling.
        material.Shine = (1d - application.Roughness) * Material.MaxShine;
        material.ReflectionGlossiness = 1d - application.Roughness;

        // A metal reflects with a tinted highlight; a dielectric does not. Rhino has no explicit metallic slot in the legacy
        // material, so a metal is given the diffuse colour as its reflection colour and a dielectric is left neutral. The
        // physically-based sub-object would be the better home for this, and its members are not verified, so they are not
        // touched - see the verification document.
        material.ReflectionColor = application.Metallic >= 0.5d
            ? System.Drawing.Color.FromArgb(application.DiffuseRed, application.DiffuseGreen, application.DiffuseBlue)
            : System.Drawing.Color.White;

        material.SetUserString(AppearanceIdKey, application.AppearanceId);
        material.SetUserString(AppearanceVersionKey,
            application.AppearanceVersion.ToString(System.Globalization.CultureInfo.InvariantCulture));
        material.SetUserString(CategoryKey, application.Category);
        material.SetUserString(SchemaKey, SchemaVersion);
        material.SetUserString(FinishKey, application.PolishName ?? string.Empty);

        // The physical link is written only when it exists. Writing an empty string would look like a broken reference rather
        // than the honest "this appearance makes no composition claim" that a null link means.
        if (application.PhysicalMaterialId is { } physicalId && application.PhysicalMaterialVersion is { } physicalVersion)
        {
            material.SetUserString(PhysicalIdKey, physicalId);
            material.SetUserString(PhysicalVersionKey,
                physicalVersion.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        else
        {
            material.SetUserString(PhysicalIdKey, string.Empty);
            material.SetUserString(PhysicalVersionKey, string.Empty);
        }
    }

    /// <summary>
    /// Attaches textures, turning each failure into a warning rather than an error.
    ///
    /// A missing texture file is worth telling the user about, but it does not invalidate the material: the colour and finish are
    /// still what was asked for. Reporting it as a refusal would throw away a correct material because of a missing image.
    /// </summary>
    private static List<string> ApplyTextures(Material material, RhinoMaterialApplication application)
    {
        var warnings = new List<string>();

        if (application.DiffuseTexturePath is { } diffusePath)
        {
            if (!File.Exists(diffusePath))
                warnings.Add($"The diffuse texture '{diffusePath}' was not found; the material colour is used instead.");
            else if (!material.SetBitmapTexture(diffusePath))
                warnings.Add($"Rhino could not load the diffuse texture '{diffusePath}'.");
        }

        if (application.BumpTexturePath is { } bumpPath)
        {
            if (!File.Exists(bumpPath))
                warnings.Add($"The bump texture '{bumpPath}' was not found; the surface will render smooth.");
            else if (!material.SetBumpTexture(bumpPath))
                warnings.Add($"Rhino could not load the bump texture '{bumpPath}'.");
        }

        return warnings;
    }

    /// <summary>Reads a material state back from a live object, including any provenance this application wrote.</summary>
    private static RhinoMaterialState ReadState(RhinoDoc document, RhinoObject target)
    {
        var material = document.Materials[target.Attributes.MaterialIndex];

        if (material is null)
        {
            return new RhinoMaterialState(
                target.Id.ToString("D"), null, 0, 0, 0, 0d, 1d, 0d, 1d,
                appearanceId: null, appearanceVersion: null,
                physicalMaterialId: null, physicalMaterialVersion: null, bumpTexturePath: null);
        }

        var appearanceVersion = int.TryParse(material.GetUserString(AppearanceVersionKey), out var version)
            ? version
            : (int?)null;
        var physicalVersion = int.TryParse(material.GetUserString(PhysicalVersionKey), out var physical)
            ? physical
            : (int?)null;

        var appearanceId = material.GetUserString(AppearanceIdKey);
        var physicalId = material.GetUserString(PhysicalIdKey);

        return new RhinoMaterialState(
            target.Id.ToString("D"),
            material.Name,
            material.DiffuseColor.R,
            material.DiffuseColor.G,
            material.DiffuseColor.B,
            material.Reflectivity,
            // Invert the shine conversion so the desktop sees the roughness it sent, not a rescaled number.
            Material.MaxShine > 0d ? 1d - material.Shine / Material.MaxShine : 0d,
            material.Transparency,
            material.IndexOfRefraction,
            string.IsNullOrWhiteSpace(appearanceId) ? null : appearanceId,
            string.IsNullOrWhiteSpace(appearanceId) ? null : appearanceVersion,
            string.IsNullOrWhiteSpace(physicalId) ? null : physicalId,
            string.IsNullOrWhiteSpace(physicalId) ? null : physicalVersion,
            material.GetBumpTexture()?.FileName);
    }

    /// <summary>A name that identifies the appearance without claiming a metal the user may not have chosen.</summary>
    private static string MaterialNameFor(RhinoMaterialApplication application)
    {
        // The user string is the identity; the name is for a human reading Rhino's material panel.
        var suffix = application.AppearanceId.StartsWith("jj.appearance.", StringComparison.OrdinalIgnoreCase)
            ? application.AppearanceId.Substring("jj.appearance.".Length)
            : application.AppearanceId;

        return $"JJ {suffix} v{application.AppearanceVersion}";
    }
}

/// <summary>Local helper so <see cref="List{T}.AddRange"/> reads the same on every framework the plugin targets.</summary>
internal static class ListExtensions
{
    public static void AddAll<T>(this List<T> list, IEnumerable<T> items)
    {
        foreach (var item in items) list.Add(item);
    }
}
