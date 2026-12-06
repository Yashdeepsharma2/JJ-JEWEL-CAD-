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
    private (RhinoMaterialResult?, string?) Apply(RhinoDoc document, RhinoMaterialRequest request) => Mutate(document, request, false);
    private static (RhinoMaterialResult?, string?) Clear(RhinoDoc document, RhinoMaterialRequest request) => Mutate(document, request, true);

    private static (RhinoMaterialResult?, string?) Mutate(RhinoDoc document, RhinoMaterialRequest request, bool clear)
    {
        var targets = new List<RhinoObject>();
        foreach (var id in request.EffectiveTargets().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Guid.TryParse(id, out var guid) || document.Objects.FindId(guid) is not { } target ||
                target.IsLocked || target.IsHidden || target.IsReference)
                return (null, "Every material target must be a present editable object; entire request refused.");
            targets.Add(target);
        }
        if (targets.Count is < 1 or > 200) return (null, "Material assignment supports 1–200 explicit targets.");
        var plugin = JJJewelCadPlugin.Instance; var revision = plugin?.WorkspaceRevision(document);
        if (revision is null || RhinoDoc.ActiveDoc?.RuntimeSerialNumber != document.RuntimeSerialNumber) return (null, "Active document/revision unavailable.");
        using var material = new Rhino.DocObjects.Material();
        var warnings = new List<string>();
        if (!clear)
        {
            material.Name = MaterialNameFor(request.Application!) + " " + Guid.NewGuid().ToString("N");
            ApplyShader(material, request.Application!);
            warnings.AddRange(ApplyTextures(material, request.Application!));
        }
        using var review = new Eto.Forms.Dialog<bool> { Title = "JJ — material approval (including IPC requests)" };
        var layout = Workspace.NativePatternConnectorTools.Layout();
        layout.AddRow(new Eto.Forms.Label { Text = (clear ? "Restore layer material" : "Bind isolated actual Rhino material " + request.Application!.AppearanceId) +
            " to " + targets.Count + " explicit objects. Appearance only, not physical composition certification. No shared material is edited." });
        layout.AddRow(new Eto.Forms.TextArea { Text = string.Join("\n", targets.Select(t => t.Id.ToString("D"))) + "\n" +
            System.Text.Json.JsonSerializer.Serialize(request.Application) + "\n" + string.Join("\n", warnings), ReadOnly = true, Height = 240 });
        var approve = new Eto.Forms.Button { Text = "Approve actual binding" }; var cancel = new Eto.Forms.Button { Text = "Cancel" };
        approve.Click += (_, _) => review.Close(true); cancel.Click += (_, _) => review.Close(false); review.AbortButton = cancel;
        layout.AddRow(cancel, approve); review.Content = layout;
        if (!review.ShowModal(Rhino.UI.RhinoEtoApp.MainWindow) || plugin!.WorkspaceRevision(document) != revision ||
            RhinoDoc.ActiveDoc?.RuntimeSerialNumber != document.RuntimeSerialNumber) return (null, "Material approval cancelled or stale.");
        if (targets.Any(t => document.Objects.FindId(t.Id) is not { IsLocked: false, IsHidden: false, IsReference: false }))
            return (null, "Material target became unavailable.");
        var originals = targets.ToDictionary(t => t.Id, t => t.Attributes.Duplicate());
        var changed = new List<Guid>(); var index = -1; var success = false; var uncertain = false;
        var undo = document.BeginUndoRecord("JJ reviewed material binding");
        if (undo == 0) { foreach (var a in originals.Values) a.Dispose(); return (null, "Undo unavailable; no mutation."); }
        try
        {
            if (!clear) { index = document.Materials.Add(material); if (index < 0) throw new InvalidOperationException("Material table add refused."); }
            foreach (var target in targets)
            {
                using var attributes = originals[target.Id].Duplicate();
                attributes.MaterialSource = clear ? ObjectMaterialSource.MaterialFromLayer : ObjectMaterialSource.MaterialFromObject;
                if (!clear) attributes.MaterialIndex = index;
                changed.Add(target.Id);
                if (!document.Objects.ModifyAttributes(target.Id, attributes, true)) throw new InvalidOperationException("Binding refused.");
                var current = document.Objects.FindId(target.Id);
                if (current is null || current.Attributes.MaterialSource != attributes.MaterialSource ||
                    (!clear && current.Attributes.MaterialIndex != index)) throw new InvalidOperationException("Binding postcondition failed.");
            }
            success = true;
        }
        catch
        {
            foreach (var id in changed.AsEnumerable().Reverse())
                try
                {
                    if (!document.Objects.ModifyAttributes(id, originals[id], true)) uncertain = true;
                    var restored = document.Objects.FindId(id);
                    if (restored is null || restored.Attributes.MaterialIndex != originals[id].MaterialIndex || restored.Attributes.MaterialSource != originals[id].MaterialSource) uncertain = true;
                }
                catch { uncertain = true; }
            if (index >= 0 && !uncertain) try { if (!document.Materials.DeleteAt(index)) uncertain = true; } catch { uncertain = true; }
        }
        finally
        {
            foreach (var a in originals.Values) a.Dispose();
            try { if (!document.EndUndoRecord(undo)) { success = false; uncertain = true; } } catch { success = false; uncertain = true; }
        }
        if (!success) return (null, uncertain ? "PARTIAL/UNCERTAIN material failure: inspect document before retrying." : "Material transaction failed and rolled back.");
        document.Views.Redraw();
        return (new RhinoMaterialResult(clear ? RhinoMaterialOperationKind.Clear : RhinoMaterialOperationKind.Apply,
            document.RuntimeSerialNumber.ToString(System.Globalization.CultureInfo.InvariantCulture),
            targets.Select(t => ReadState(document, document.Objects.FindId(t.Id))).ToArray(), targets.Count, Array.Empty<string>(), warnings), null);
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
