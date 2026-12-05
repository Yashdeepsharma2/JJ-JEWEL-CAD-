namespace JJ.JewelCad.Domain.Materials;

/// <summary>
/// The studio presets shipped with the application: lighting rigs and camera angles a jeweller can reach in one click.
///
/// <para><b>Why these are good defaults.</b> Each rig is a three-light setup — key, fill and rim — because that is what makes a
/// piece read as a solid object rather than a flat silhouette. A single light produces a hard shadow and a black side; no light
/// produces a wireframe. The key-to-fill ratio differs by preset: a white sweep is soft and even so the metal's own highlights
/// carry the form, while a dark studio is contrastier so a pale piece separates from the background.</para>
///
/// <para><b>What these are not.</b> They are not measured studio setups and the intensities are relative, not photometric. They
/// are a starting point chosen to look competent, and every value can be adjusted.</para>
/// </summary>
public static class PresentationPresets
{
    public const string WhiteSweepId = "jj.rig.white-sweep";
    public const string DarkStudioId = "jj.rig.dark-studio";
    public const string NeutralStudioId = "jj.rig.neutral-studio";
    public const string SoftTentId = "jj.rig.soft-tent";

    public const string HeroCameraId = "jj.camera.hero";
    public const string FrontCameraId = "jj.camera.front";
    public const string TopCameraId = "jj.camera.top";
    public const string ThreeQuarterCameraId = "jj.camera.three-quarter";

    private static readonly IReadOnlyList<LightingRig> _rigs = Array.AsReadOnly(BuildRigs().ToArray());

    public static IReadOnlyList<LightingRig> Rigs => _rigs;

    public static LightingRig RigFor(string id)
    {
        var rig = _rigs.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));
        return rig ?? throw new JJ.JewelCad.Domain.DomainValidationException("The lighting preset is unsupported.", nameof(id));
    }

    private static IEnumerable<LightingRig> BuildRigs()
    {
        // A white sweep: a bright, even background that a catalogue shot sits on. The key is large and soft so a polished
        // surface gets a broad highlight rather than a pinpoint that reads as a scratch.
        yield return LightingRig.Create(
            WhiteSweepId,
            "White sweep",
            new[]
            {
                StudioLight.Create(LightRole.Key, 1.0d, AppearanceColour.FromHex("#FFF9F2"),
                    azimuthDegrees: 35d, elevationDegrees: 40d, sizeDegrees: 45d),
                StudioLight.Create(LightRole.Fill, 0.65d, AppearanceColour.FromHex("#F2F6FF"),
                    azimuthDegrees: -50d, elevationDegrees: 20d, sizeDegrees: 60d),
                StudioLight.Create(LightRole.Rim, 0.4d, AppearanceColour.FromHex("#FFFFFF"),
                    azimuthDegrees: 160d, elevationDegrees: 55d, sizeDegrees: 25d, castsShadow: false)
            },
            BackgroundKind.Gradient,
            AppearanceColour.FromHex("#FFFFFF"),
            AppearanceColour.FromHex("#EDEDED"),
            useGroundPlane: false,
            isBuiltIn: true,
            description: "A bright, even sweep for catalogue photography. Pale metals separate poorly against it, which is why " +
                         "the assistant does not recommend it for them.");

        // A dark studio: contrast. A pale or polished piece reads strongly against it and the rim light picks out the edge.
        yield return LightingRig.Create(
            DarkStudioId,
            "Dark studio",
            new[]
            {
                StudioLight.Create(LightRole.Key, 1.0d, AppearanceColour.FromHex("#FFFFFF"),
                    azimuthDegrees: 30d, elevationDegrees: 45d, sizeDegrees: 30d),
                StudioLight.Create(LightRole.Fill, 0.35d, AppearanceColour.FromHex("#DCE6FF"),
                    azimuthDegrees: -60d, elevationDegrees: 15d, sizeDegrees: 55d),
                StudioLight.Create(LightRole.Rim, 0.9d, AppearanceColour.FromHex("#FFFFFF"),
                    azimuthDegrees: 175d, elevationDegrees: 50d, sizeDegrees: 18d, castsShadow: false)
            },
            BackgroundKind.Gradient,
            AppearanceColour.FromHex("#26262A"),
            AppearanceColour.FromHex("#111113"),
            useGroundPlane: true,
            groundPlaneHeightMillimeters: -15d,
            isBuiltIn: true,
            description: "A high-contrast studio for pale and polished metals. The strong rim light separates the piece from the " +
                         "background, which a white sweep cannot do for white metal.");

        // A neutral studio: the middle ground, and the safest default when the metal is unknown.
        yield return LightingRig.Create(
            NeutralStudioId,
            "Neutral studio",
            new[]
            {
                StudioLight.Create(LightRole.Key, 1.0d, AppearanceColour.FromHex("#FFFFFF"),
                    azimuthDegrees: 40d, elevationDegrees: 45d, sizeDegrees: 40d),
                StudioLight.Create(LightRole.Fill, 0.55d, AppearanceColour.FromHex("#FFFFFF"),
                    azimuthDegrees: -45d, elevationDegrees: 25d, sizeDegrees: 50d),
                StudioLight.Create(LightRole.Rim, 0.45d, AppearanceColour.FromHex("#FFFFFF"),
                    azimuthDegrees: 170d, elevationDegrees: 45d, sizeDegrees: 22d, castsShadow: false)
            },
            BackgroundKind.Gradient,
            AppearanceColour.FromHex("#8C8C8E"),
            AppearanceColour.FromHex("#5E5E61"),
            useGroundPlane: true,
            groundPlaneHeightMillimeters: -15d,
            isBuiltIn: true,
            description: "A balanced mid-grey studio. The safe default when the metal has not been chosen yet, because it neither " +
                         "flatters nor penalises a pale or a dark piece.");

        // A soft tent: the most even rig, for highly reflective or complex multi-stone pieces where a directional key would put
        // a hard specular streak across a facet.
        yield return LightingRig.Create(
            SoftTentId,
            "Soft tent",
            new[]
            {
                StudioLight.Create(LightRole.Key, 0.9d, AppearanceColour.FromHex("#FFFFFF"),
                    azimuthDegrees: 20d, elevationDegrees: 60d, sizeDegrees: 120d),
                StudioLight.Create(LightRole.Fill, 0.8d, AppearanceColour.FromHex("#FFFFFF"),
                    azimuthDegrees: -40d, elevationDegrees: 30d, sizeDegrees: 120d),
                StudioLight.Create(LightRole.Ambient, 0.5d, AppearanceColour.FromHex("#FFFFFF"),
                    azimuthDegrees: 0d, elevationDegrees: 90d, sizeDegrees: 180d, castsShadow: false)
            },
            BackgroundKind.SolidColour,
            AppearanceColour.FromHex("#E8E8E8"),
            useGroundPlane: true,
            groundPlaneHeightMillimeters: -15d,
            isBuiltIn: true,
            description: "A large, even source for highly reflective pieces and multi-stone settings. Bigger sources mean softer " +
                         "highlights, which stops a polished pavé from becoming a field of white points.");
    }

    /// <summary>
    /// The camera angles a jeweller reaches for, framed on a piece of the given size.
    ///
    /// Framed rather than fixed: a ring is 20 mm across and a necklace 450 mm, and a fixed camera distance frames one as a
    /// speck and the other off the edge.
    /// </summary>
    public static IReadOnlyList<CameraView> CamerasFor(double centreX, double centreY, double centreZ, double radiusMillimeters)
    {
        return Array.AsReadOnly(new[]
        {
            // Hero: the three-quarter view that shows the face and the band at once.
            CameraView.Framed(HeroCameraId, "Hero (three-quarter)", centreX, centreY, centreZ, radiusMillimeters,
                azimuthDegrees: 35d, elevationDegrees: 20d),

            // Front: straight on, for a piece whose face is the point.
            CameraView.Framed(FrontCameraId, "Front", centreX, centreY, centreZ, radiusMillimeters,
                azimuthDegrees: 0d, elevationDegrees: 0d),

            // Top: looking down, which is how a ring is often photographed to show the setting.
            CameraView.Framed(TopCameraId, "Top", centreX, centreY, centreZ, radiusMillimeters,
                azimuthDegrees: 0d, elevationDegrees: 88d),

            // Three-quarter from the other side, so a pair of earrings can be shown without looking identical.
            CameraView.Framed(ThreeQuarterCameraId, "Three-quarter (left)", centreX, centreY, centreZ, radiusMillimeters,
                azimuthDegrees: -35d, elevationDegrees: 20d)
        });
    }
}
