namespace JJ.JewelCad.Domain.Materials;

/// <summary>What a composed presentation includes, so the caller can see what the picture will show before making it.</summary>
public sealed record PresentationPlan
{
    private PresentationPlan(
        PresentationScene scene,
        CameraView camera,
        LightingRig rig,
        IReadOnlyList<string> missingAppearances,
        IReadOnlyList<string> notes)
    {
        Scene = scene;
        Camera = camera;
        Rig = rig;
        MissingAppearances = missingAppearances;
        Notes = notes;
    }

    /// <summary>The saved scene: camera id, rig id and exact appearance versions.</summary>
    public PresentationScene Scene { get; }

    /// <summary>The camera as resolved, which the host needs and a scene only stores by id.</summary>
    public CameraView Camera { get; }

    /// <summary>The rig as resolved, for the same reason.</summary>
    public LightingRig Rig { get; }

    /// <summary>
    /// Appearances a material assignment named that the catalogue does not hold at that version.
    ///
    /// Listed rather than silently dropped. A scene that restored eight of nine materials without saying so would produce a
    /// picture that is subtly not the one that was approved.
    /// </summary>
    public IReadOnlyList<string> MissingAppearances { get; }

    /// <summary>Anything the user should know before rendering: a missing texture, a fallback rig.</summary>
    public IReadOnlyList<string> Notes { get; }

    public bool IsComplete => MissingAppearances.Count == 0;

    public static PresentationPlan Create(
        PresentationScene scene,
        CameraView camera,
        LightingRig rig,
        IEnumerable<string>? missingAppearances = null,
        IEnumerable<string>? notes = null)
    {
        if (scene is null) throw new ArgumentNullException(nameof(scene));
        if (camera is null) throw new ArgumentNullException(nameof(camera));
        if (rig is null) throw new ArgumentNullException(nameof(rig));

        return new PresentationPlan(
            scene,
            camera,
            rig,
            Array.AsReadOnly((missingAppearances ?? Array.Empty<string>()).Where(item => !(item is null || string.IsNullOrWhiteSpace(item))).Distinct().ToArray()),
            Array.AsReadOnly((notes ?? Array.Empty<string>()).Where(item => !(item is null || string.IsNullOrWhiteSpace(item))).Distinct().ToArray()));
    }
}

/// <summary>
/// Composes a presentation — camera, lighting and materials — into a scene that can be reopened and rendered again.
///
/// <para><b>The problem this solves.</b> A picture is an approval artefact. If a jeweller shows a client a ring in brushed rose
/// gold on a dark studio and the client says yes, that picture has to be reproducible months later, on a different machine, after
/// the material library has gained a dozen presets. That is only possible if the scene records <b>ids</b> and <b>versions</b>, and
/// if composing it is deterministic.</para>
///
/// <para><b>What it will not do.</b> It does not resolve "the latest gold". It resolves the exact version recorded, and if that
/// version is gone it says so in <see cref="PresentationPlan.MissingAppearances"/> rather than substituting a newer one. A scene
/// that quietly rendered in today's gold would be a false record of an approval.</para>
/// </summary>
public static class PresentationComposer
{
    /// <summary>
    /// Builds a plan for the default presentation of a piece: the assistant's rig choice for its main metal, a hero camera framed
    /// on the piece, and the given material assignments.
    ///
    /// This is what "present this piece" should mean, so that the first picture a user makes is a competent one rather than a
    /// wireframe from an arbitrary angle.
    /// </summary>
    public static PresentationPlan Compose(
        MaterialAppearanceCatalogue catalogue,
        string sceneId,
        string sceneName,
        double centreX,
        double centreY,
        double centreZ,
        double radiusMillimeters,
        string? primaryAppearanceId = null,
        IReadOnlyDictionary<string, MaterialAppearance>? assignments = null,
        string? cameraId = null,
        string? rigId = null,
        bool isolateTarget = true,
        string? notes = null)
    {
        if (catalogue is null) throw new ArgumentNullException(nameof(catalogue));

        var cameras = PresentationPresets.CamerasFor(centreX, centreY, centreZ, radiusMillimeters);
        var camera = cameras.FirstOrDefault(view => string.Equals(view.Id, cameraId ?? PresentationPresets.HeroCameraId,
                             StringComparison.OrdinalIgnoreCase)) ?? cameras[0];

        var planNotes = new List<string>();

        // The rig follows the piece's main metal when the user has not chosen one: a pale metal needs separation from its
        // background, and leaving the default to chance is how a white-gold ring ends up invisible on a white sweep.
        var resolvedRigId = rigId;
        if (resolvedRigId is null && primaryAppearanceId is not null &&
            catalogue.LatestVersionOf(primaryAppearanceId) is { } primary)
        {
            resolvedRigId = MaterialAssistant.RecommendRigFor(primary);
            planNotes.Add($"The '{primary.Name}' is shown on the '{PresentationPresets.RigFor(resolvedRigId ?? PresentationPresets.NeutralStudioId).Name}' rig, " +
                          "chosen so the piece separates from its background.");
        }

        var rig = PresentationPresets.RigFor(resolvedRigId ?? PresentationPresets.NeutralStudioId);
        if (resolvedRigId is null)
            planNotes.Add($"No metal was chosen, so the neutral '{rig.Name}' rig was used. It neither flatters nor penalises a pale " +
                          "or a dark piece.");

        // Assignments are recorded as id@vN, and every one is checked against the catalogue at that exact version.
        var recorded = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var missing = new List<string>();

        if (assignments is not null)
        {
            foreach (var pair in assignments)
            {
                if (pair.Value is null) continue;

                var (atVersion, error) = catalogue.Resolve(pair.Value.Id, pair.Value.Version);

                if (atVersion is null)
                {
                    // The refusal says which of the two problems it is - no such appearance, or not at that version - and both
                    // are reported rather than papered over with a newer appearance.
                    missing.Add(error ?? $"{pair.Value.Id}@v{pair.Value.Version}");
                    continue;
                }

                recorded[pair.Key] = PresentationScene.Encode(atVersion.Id, atVersion.Version);

                if (atVersion.Texture is { } texture && !(texture.Path is null || string.IsNullOrWhiteSpace(texture.Path)))
                    planNotes.Add($"'{atVersion.Name}' uses the texture '{texture.Path}'. If that file has moved, the surface will " +
                                  "render untextured and the picture will not match the one approved.");
            }
        }

        var scene = PresentationScene.Create(
            sceneId,
            sceneName,
            camera.Id,
            rig.Id,
            recorded,
            isolateTarget,
            notes);

        return PresentationPlan.Create(scene, camera, rig, missing, planNotes);
    }

    /// <summary>
    /// Re-resolves a saved scene for rendering.
    ///
    /// Every assignment is resolved at the exact version the scene recorded. A version that no longer exists is reported, never
    /// upgraded: the entire value of a saved scene is that it reproduces the picture that was approved.
    /// </summary>
    public static PresentationPlan Reopen(
        MaterialAppearanceCatalogue catalogue,
        PresentationScene scene,
        double centreX,
        double centreY,
        double centreZ,
        double radiusMillimeters)
    {
        if (catalogue is null) throw new ArgumentNullException(nameof(catalogue));
        if (scene is null) throw new ArgumentNullException(nameof(scene));

        var cameras = PresentationPresets.CamerasFor(centreX, centreY, centreZ, radiusMillimeters);
        var camera = cameras.FirstOrDefault(view => string.Equals(view.Id, scene.CameraId, StringComparison.OrdinalIgnoreCase));
        var notes = new List<string>();

        if (camera is null)
        {
            // A scene saved with a camera this build does not have. Falling back to the hero view is reasonable, but it must be
            // said out loud or the picture will be presented as the one that was approved.
            camera = cameras[0];
            notes.Add($"The scene was saved with camera '{scene.CameraId}', which this build does not have. It is shown from the " +
                      "hero view instead, so this is not the exact frame that was approved.");
        }

        var rig = ResolveRig(scene.RigId, notes);
        var missing = new List<string>();

        foreach (var targetId in scene.MaterialAssignments.Keys)
        {
            if (scene.AppearanceFor(targetId) is not { } reference) continue;

            var (resolved, error) = catalogue.Resolve(reference.AppearanceId, reference.Version);
            if (resolved is null) missing.Add(error ?? $"{reference.AppearanceId}@v{reference.Version}");
        }

        return PresentationPlan.Create(scene, camera, rig, missing, notes);
    }

    private static LightingRig ResolveRig(string rigId, ICollection<string> notes)
    {
        try
        {
            return PresentationPresets.RigFor(rigId);
        }
        catch (DomainValidationException)
        {
            notes.Add($"The scene was saved with the rig '{rigId}', which this build does not have. The neutral studio is used " +
                      "instead, so the lighting is not the lighting that was approved.");
            return PresentationPresets.RigFor(PresentationPresets.NeutralStudioId);
        }
    }
}
