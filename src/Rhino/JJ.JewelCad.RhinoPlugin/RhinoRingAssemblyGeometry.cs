using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.AiDesign;
using Rhino.Geometry;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>Composite adapter, not a second band/gem/prong engine. Stone NEVER participates in the metal union.
/// Supplied placement must connect the original shank and all setting parts; no head/support dimensions are invented.</summary>
internal sealed class RhinoRingAssemblyGeometry : IDisposable
{
    internal Brep Metal { get; }
    internal Brep Stone { get; }
    private RhinoRingAssemblyGeometry(Brep metal, Brep stone) { Metal = metal; Stone = stone; }
    public void Dispose() { Metal.Dispose(); Stone.Dispose(); }

    internal static RhinoRingAssemblyGeometry Build(JewelleryDesignSpecification specification, ProngLayout layout,
        double tolerance, CancellationToken cancellationToken, IReadOnlyList<NativeAssemblySupport> supports)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!double.IsFinite(tolerance) || tolerance <= 0d || tolerance > 0.1d)
            throw new DomainValidationException("Assembly requires an explicit positive millimetre tolerance no greater than 0.1 mm.");
        if (supports is null || supports.Count > 32 || supports.Any(support => support is null))
            throw new DomainValidationException("Assembly supports must be non-null and bounded to 32 explicit members.");
        var compiled = JewellerySpecificationCompiler.Compile(specification, true);
        var parts = new List<Brep>(); Brep? stone = null; Brep? metal = null;
        IReadOnlyList<(SettingPart Part, Mesh Mesh, Brep Brep)> settingParts = Array.Empty<(SettingPart, Mesh, Brep)>();
        try
        {
            var band = RhinoRingBandGeometryEngine.Create(compiled.Shank,
                new ModellingPrecision(Length.From(tolerance, LengthUnit.Millimeters), 3, LengthUnit.Millimeters), out var validation);
            if (band is null || !validation.IsValid) throw new DomainValidationException("Assembly shank generation failed.");
            parts.Add(band);
            // Original band revolves in XY about Z. Finger axis becomes Y, ring top +Z; centre remains origin.
            if (!band.Transform(Transform.Rotation(Math.PI / 2, Vector3d.XAxis, Point3d.Origin)))
                throw new DomainValidationException("Cannot align assembly shank.");
            var spec = specification;
            var depth = spec.StoneHeightMm / ((spec.StoneLengthMm + spec.StoneWidthMm) / 2) * 100;
            var wire = NativeGemstoneCommandCompiler.Compile(RhinoGemstoneShapeKind.Oval, RhinoGemstoneCutKind.MixedCut,
                spec.StoneLengthMm, spec.StoneWidthMm, depth);
            using var gem = RhinoGemstoneGeometryEngine.Create(wire, tolerance, out validation);
            if (gem is null || !validation.IsValid) throw new DomainValidationException("Assembly gemstone generation failed.");
            stone = gem.Brep.DuplicateBrep();
            // Correct snapshot for this mesh: girdle mid-plane is z=0; pavilion reaches -girdle/2 - pavilionDepth.
            // The historic FromGemstone snapshot uses a different depth convention, so do not silently use it here.
            var proportions = gem.Definition.CutParameters;
            var average = (spec.StoneLengthMm + spec.StoneWidthMm) / 2;
            var crown = average * (proportions.CrownHeightPercentage + proportions.GirdleThicknessPercentage / 2) / 100;
            var pavilion = average * (proportions.PavilionDepthPercentage + proportions.GirdleThicknessPercentage / 2) / 100;
            var reference = new SettingStoneReference(gem.Definition.Id, gem.Definition.Name, GemstoneShape.Oval,
                GemstoneCut.MixedCut, spec.StoneLengthMm, spec.StoneWidthMm, spec.StoneHeightMm, crown, pavilion,
                GemstoneOutline.Generate(GemstoneShape.Oval, spec.StoneLengthMm, spec.StoneWidthMm, null), "assembly-mesh-v1");
            var configuration = ((ProngSettingConfiguration)compiled.Setting.Configuration) with { Layout = layout };
            var setting = SettingDefinition.Create(spec.Name + " setting", reference, configuration, compiled.Setting.Seat);
            if (!RhinoSettingGeometryEngine.TryBuildBrepParts(setting, SettingEngine.CreateDefault(), tolerance, out settingParts, out _))
                throw new DomainValidationException("Assembly setting failed clearance/geometry validation.");
            var rotate = Transform.Rotation(spec.StoneRotationDegrees * Math.PI / 180, Vector3d.ZAxis, Point3d.Origin);
            var translate = Transform.Translation(spec.StoneXmm, spec.StoneYmm, spec.StoneGirdleZmm);
            if (!stone.Transform(rotate) || !stone.Transform(translate)) throw new DomainValidationException("Cannot place assembly gemstone.");
            foreach (var item in settingParts)
            {
                var brep = item.Brep.DuplicateBrep(); parts.Add(brep);
                if (!brep.Transform(rotate) || !brep.Transform(translate)) throw new DomainValidationException("Cannot place assembly setting.");
            }
            foreach (var support in supports)
            {
                support.Validate();
                var origin = new Point3d(support.BaseXmm, support.BaseYmm, support.BaseZmm);
                var end = new Point3d(support.TopXmm, support.TopYmm, support.TopZmm);
                var direction = end - origin;
                // New assembly support primitive: explicit endpoints, capped cylinder. No hidden head dimensions.
                var cylinder = new Cylinder(new Circle(new Rhino.Geometry.Plane(origin, direction), support.RadiusMm), direction.Length).ToBrep(true, true);
                if (cylinder is null) throw new DomainValidationException("Cannot build explicit support.");
                parts.Add(cylinder);
            }
            foreach (var part in parts)
            {
                if (part.SolidOrientation == BrepSolidOrientation.Inward) part.Flip();
                if (!Valid(part)) throw new DomainValidationException("Assembly contains an invalid/non-outward metal input.");
            }
            if (stone.SolidOrientation == BrepSolidOrientation.Inward) stone.Flip();
            cancellationToken.ThrowIfCancellationRequested();
            var union = Brep.CreateBooleanUnion(parts, tolerance);
            if (union is null || union.Length != 1)
            {
                foreach (var piece in union ?? Array.Empty<Brep>()) piece.Dispose();
                throw new DomainValidationException("Supplied placement does not form one connected metal solid. Review head/support/placement dimensions; nothing was created.");
            }
            metal = union[0];
            if (!Valid(metal) || !Valid(stone)) throw new DomainValidationException("Assembly requires valid closed positive-volume metal and stone solids.");
            // Refuse metal swallowing the stone. Contact/seat overlaps are not certified manufacturing fits.
            var intersections = Brep.CreateBooleanIntersection(metal, stone, tolerance);
            if (intersections is null) throw new DomainValidationException("Cannot verify metal/stone Boolean intersection.");
            try
            {
                var overlap = 0d;
                foreach (var piece in intersections)
                { using var volume = VolumeMassProperties.Compute(piece); if (volume is null || !piece.IsValid || !piece.IsSolid || !double.IsFinite(volume.Volume)) throw new DomainValidationException("Cannot measure assembly interference."); overlap += Math.Abs(volume.Volume); }
                if (!double.IsFinite(overlap) || overlap > tolerance * tolerance * tolerance)
                    throw new DomainValidationException("Metal intersects the gemstone beyond document volume tolerance. Review seat/placement; no geometry committed.");
            }
            finally { foreach (var piece in intersections) piece.Dispose(); }
            cancellationToken.ThrowIfCancellationRequested();
            var result = new RhinoRingAssemblyGeometry(metal, stone); metal = null; stone = null; return result;
        }
        finally
        {
            foreach (var part in parts) part.Dispose();
            foreach (var part in settingParts) { part.Brep.Dispose(); part.Mesh.Dispose(); }
            metal?.Dispose(); stone?.Dispose();
        }
    }
    private static bool Valid(Brep brep)
    {
        using var volume = VolumeMassProperties.Compute(brep);
        return brep.IsValid && brep.IsSolid && brep.SolidOrientation == BrepSolidOrientation.Outward && volume is not null && double.IsFinite(volume.Volume) && volume.Volume > 0;
    }
}
