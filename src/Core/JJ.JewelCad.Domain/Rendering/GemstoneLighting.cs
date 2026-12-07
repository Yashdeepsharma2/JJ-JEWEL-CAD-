namespace JJ.JewelCad.Domain.Rendering;

/// <summary>
/// Turns per-stone settings into the lights a scene needs, and back again.
///
/// <para><b>Why this exists separately from <see cref="GemstoneSceneSettings"/>.</b> A setting is a description: "this stone should catch a small
/// hard source from 0.4 radii away". A scene holds lights, which are positions and intensities. Something has to convert one to the other, and
/// that conversion has to be the same every time or the same stone in two scenes would be lit differently by accident.</para>
///
/// <para><b>Why the light ids are derived from the component id.</b> So applying a stone plan twice replaces its lights rather than duplicating
/// them. A scene with six sparkle lights for three stones would double the stone brightness every time a user pressed apply, and the picture
/// would drift brighter with each press.</para>
///
/// <para><b>Why nothing here reads geometry.</b> A stone's settings say where its light goes relative to the piece, not where the stone is. The
/// polar coordinates are relative to the piece's centre and radius, so a scene works for any design of the right size and a user's stone
/// settings survive a redesign. Placing a light at a stone's actual facet needs the mesh, which is the host's job, not the domain's.</para>
/// </summary>
public static class GemstoneLighting
{
    /// <summary>The prefix every derived sparkle light id carries.</summary>
    public const string SparkleLightIdPrefix = "stone.sparkle.";

    /// <summary>
    /// The sparkle light for one stone group, or null when the settings ask for none.
    ///
    /// A stone that receives no dedicated light gets null rather than a zero-intensity light, because a light of zero intensity is still a row
    /// in a scene's light list and would appear in the UI as a light that does nothing.
    /// </summary>
    public static StudioLightDefinition? SparkleLightFor(GemstoneSceneSettings settings, double maximumIntensity = 100d)
    {
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        if (settings.SparkleIntensity <= 0d) return null;

        var intensity = Math.Min(maximumIntensity, 18d * settings.SparkleIntensity);

        // The sparkle source sits above and slightly to the front of the stone, at the azimuth a three-quarter camera reads as a highlight
        // on the table. It is a spot rather than a softbox: a broad source on a brilliant produces a soft patch, not a point of light.
        return StudioLightDefinition.Create(
            SparkleLightId(settings.ComponentId),
            "Sparkle — " + settings.ComponentId,
            StudioLightKind.Spot,
            StudioLightPurpose.Sparkle,
            intensity,
            AppearanceColourRef.White,
            azimuthDegrees: 35d,
            elevationDegrees: 62d,
            distanceMultiplier: settings.SparkleDistanceMultiplier,
            sizeMultiplier: 0.08d,
            castsShadow: settings.ShadowIntensity > 0.05d,
            shadowIntensity: settings.ShadowIntensity);
    }

    /// <summary>The light id one stone group's sparkle source will take.</summary>
    public static string SparkleLightId(string componentId)
    {
        if ((componentId is null || string.IsNullOrWhiteSpace(componentId)))
            throw new DomainValidationException("A stone group needs a component id to name its sparkle light.", nameof(componentId));

        return SparkleLightIdPrefix + componentId.Trim();
    }

    /// <summary>
    /// Applies a set of stone settings to a scene, replacing any sparkle lights previously derived from the same components.
    ///
    /// <para>The scene's own rig lights are untouched: a stone plan adds and replaces stone lights, it never removes a softbox a designer put
    /// there. A component that had a sparkle light and now asks for none has its light removed, which is why the merge is by id and not by
    /// append.</para>
    /// </summary>
    public static RenderScene Apply(RenderScene scene, IEnumerable<GemstoneSceneSettings> settings)
    {
        if (scene is null) throw new ArgumentNullException(nameof(scene));
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        var stoneSettings = settings.ToArray();

        foreach (var setting in stoneSettings) setting.ValidateAgainstCatalogue();

        // Every component this call speaks about: the ones gaining a light and the ones losing one.
        var touched = new HashSet<string>(
            stoneSettings.Select(item => SparkleLightId(item.ComponentId)),
            StringComparer.Ordinal);

        var keptLights = scene.Lights
            .Where(light => !touched.Contains(light.Id))
            .ToList();

        var added = new List<StudioLightDefinition>();
        var warnings = new List<string>();

        foreach (var setting in stoneSettings)
        {
            var light = SparkleLightFor(setting);
            if (light is null) continue;

            if (keptLights.Count + added.Count >= RenderScene.MaximumLights)
            {
                warnings.Add(
                    $"The scene already holds {RenderScene.MaximumLights} lights, so the sparkle source for '{setting.ComponentId}' was not " +
                    "added. Remove a light and apply the stone settings again.");
                continue;
            }

            added.Add(light);
        }

        var notes = BuildNotes(scene, stoneSettings, warnings);

        return scene
            .WithLights(keptLights.Concat(added))
            .WithNotes(notes);
    }

    /// <summary>
    /// The stone settings a scene's lights imply.
    ///
    /// The inverse of <see cref="Apply"/>, so a saved scene can repopulate the per-stone panel. It reconstructs only what the lights carry -
    /// intensity, distance, shadow - and names the appearance as unknown, because a scene stores component ids in its overrides and a light id
    /// alone does not say which catalogue appearance the stone wears.
    /// </summary>
    public static IReadOnlyList<GemstoneSceneSettings> SettingsFrom(RenderScene scene)
    {
        if (scene is null) throw new ArgumentNullException(nameof(scene));

        return scene.Lights
            .Where(light => light.Id.StartsWith(SparkleLightIdPrefix, StringComparison.Ordinal))
            .Select(light => new GemstoneSceneSettings(
                componentId: light.Id.Substring(SparkleLightIdPrefix.Length),
                appearanceId: GemstoneStones.AppearanceIdForComponent(scene, light.Id.Substring(SparkleLightIdPrefix.Length)),
                sparkleIntensity: light.Intensity / 18d,
                sparkleDistanceMultiplier: light.DistanceMultiplier,
                shadowIntensity: light.ShadowIntensity,
                receivesHighlight: true,
                note: "Reconstructed from the sparkle light in this scene. The stone's appearance is read from the scene's material " +
                      "overrides; a component with no override cannot say which stone it wears."))
            .ToArray();
    }

    private static string? BuildNotes(RenderScene scene, IReadOnlyList<GemstoneSceneSettings> settings, IReadOnlyList<string> warnings)
    {
        if (settings.Count == 0 && warnings.Count == 0) return scene.Notes;

        var lines = new List<string>();

        if (warnings.Count > 0)
        {
            lines.AddRange(warnings);
        }

        var lit = settings.Where(item => item.SparkleIntensity > 0d).Select(item => item.ComponentId).ToArray();
        var unlit = settings.Where(item => item.SparkleIntensity <= 0d).Select(item => item.ComponentId).ToArray();

        if (lit.Length > 0)
            lines.Add($"Sparkle sources added for: {string.Join(", ", lit)}.");

        if (unlit.Length > 0)
            lines.Add($"Stones lit only by the rig, with no dedicated sparkle source: {string.Join(", ", unlit)}.");

        lines.Add("Stone lighting is a photographic choice. A brighter or clearer-looking stone in a render is not a better or more valuable " +
                  "one, and the rendering does not establish a stone's identity, quality, origin or certification.");

        return string.Join(" ", lines);
    }
}

/// <summary>Bridges a scene's material overrides to the stone lighting that should follow from them.</summary>
public static class GemstoneStones
{
    /// <summary>
    /// The appearance a component wears, from the scene's material overrides.
    ///
    /// Returns the empty string when the scene says nothing about the component, which is a state the caller can see rather than a refused
    /// call: a component with no override wears whatever the document assigns it, and this layer does not know what that is.
    /// </summary>
    public static string AppearanceIdForComponent(RenderScene scene, string componentId)
    {
        if (scene is null) throw new ArgumentNullException(nameof(scene));

        return scene.OverrideFor(componentId)?.MaterialId ?? string.Empty;
    }

    /// <summary>
    /// The recommendations for every stone a scene's overrides name.
    ///
    /// Only components whose override names a gemstone appearance appear: a metal override is skipped rather than refused, because a scene
    /// legitimately names both, and asking for stone lighting for an all-metal scene should return nothing rather than fail.
    /// </summary>
    public static IReadOnlyList<GemstoneSceneSettings> RecommendationsFor(RenderScene scene)
    {
        if (scene is null) throw new ArgumentNullException(nameof(scene));

        var recommendations = new List<GemstoneSceneSettings>();

        foreach (var materialOverride in scene.MaterialOverrides)
        {
            var appearance = Materials.MaterialAppearanceCatalogue.CreateDefault().LatestVersionOf(materialOverride.MaterialId);
            if (appearance is null || appearance.Category != Materials.MaterialCategory.Gemstone) continue;

            recommendations.Add(GemstoneSceneRecommendations.For(materialOverride.ComponentId, materialOverride.MaterialId));
        }

        return recommendations;
    }
}
