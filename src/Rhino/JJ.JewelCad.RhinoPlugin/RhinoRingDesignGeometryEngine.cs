using JJ.JewelCad.Domain;
using Rhino;
using Rhino.Geometry;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// Builds a metal-only advanced ring as one Rhino Brep; stone-bearing requests refuse this legacy contract.
/// Sections are lofted around the band; heads and stones are revolved/cylindrical solids;
/// metal is Boolean-unioned and must come out a valid closed solid or the engine refuses.
/// This is authored source: no part of it has been executed against a Rhino host.
/// </summary>
internal static class RhinoRingDesignGeometryEngine
{
    private const int Stations = 36; // 10-degree loft stations around the band
    private const double FullCircle = Math.PI * 2d;
    private const double TopAzimuth = Math.PI / 2d; // ring "top" is +Y

    public static Brep? Create(
        RingDesignParameters parameters,
        ModellingPrecision precision,
        out GeometryValidationResult validation)
    {
        validation = parameters.Validate(precision);
        if (!validation.IsValid) return null;
        // This legacy return contract has one metal Brep and cannot retain independent gemstones.
        // Never Boolean-union a gemstone into metal to satisfy a one-solid result.
        if (parameters.Stones.Kind != StoneArrangementKind.None)
        {
            validation = Append(validation, Issue("ring.stone.separate_material_required",
                "This single-solid route cannot retain separate gemstone objects. Use the reviewed assembly route; no gemstone is fused into metal."));
            return null;
        }

        var displayUnit = precision.DisplayUnit;
        var innerRadius = parameters.InnerDiameter.In(displayUnit) / 2d;
        var thickness = parameters.Shank.Thickness.In(displayUnit);
        var width = parameters.Shank.Width.In(displayUnit);
        if (!IsFinitePositive(innerRadius) || !IsFinitePositive(thickness) || !IsFinitePositive(width))
        {
            validation = Append(validation, Issue("ring.document_unit.conversion_failed", "Ring design dimensions could not be represented in the active Rhino document units."));
            return null;
        }

        var parts = new List<Brep>();
        try
        {
            var shank = CreateShank(parameters, innerRadius, thickness, width, displayUnit);
            if (shank is null)
            {
                validation = Append(validation, Issue("ring.shank.construction_failed", "Rhino could not construct the shank geometry."));
                return null;
            }
            parts.AddRange(shank);

            var hasCentreStone = HasCentreStone(parameters.Stones.Kind);
            var outerRadius = innerRadius + thickness;

            if (hasCentreStone)
            {
                var centreRadius = parameters.Stones.CenterStone!.Diameter.In(displayUnit) / 2d;
                var headRise = parameters.Head.HeightAboveShank.In(displayUnit);
                var shoulders = CreateShoulders(parameters, innerRadius, outerRadius, displayUnit);
                if (shoulders is null)
                {
                    validation = Append(validation, Issue("ring.shoulder.construction_failed", "Rhino could not construct the shoulder geometry."));
                    return null;
                }
                parts.AddRange(shoulders);

                var head = CreateHead(parameters, outerRadius, centreRadius, headRise, displayUnit);
                if (head is null)
                {
                    validation = Append(validation, Issue("ring.head.construction_failed", "Rhino could not construct the ring head geometry."));
                    return null;
                }
                parts.AddRange(head);
            }

            var stones = CreateStones(parameters, outerRadius, displayUnit);
            if (stones is null)
            {
                validation = Append(validation, Issue("ring.stone.construction_failed", "Rhino could not construct the stone geometry."));
                return null;
            }
            parts.AddRange(stones);

            if (parts.Count == 0)
            {
                validation = Append(validation, Issue("ring.design.empty", "The design produced no geometry to union."));
                return null;
            }

            var union = Brep.CreateBooleanUnion(parts, precision.Tolerance.In(displayUnit));
            if (union is null || union.Length != 1)
            {
                validation = Append(validation, Issue("ring.boolean.union_failed", "Rhino could not union the ring components into one editable solid."));
                foreach (var brep in union ?? Array.Empty<Brep>()) brep.Dispose();
                return null;
            }

            var solid = union[0];
            if (!solid.IsValid || !solid.IsSolid)
            {
                solid.Dispose();
                validation = Append(validation, Issue("ring.boolean.not_solid", "The unioned ring is not a valid closed solid."));
                return null;
            }

            if (solid.SolidOrientation == BrepSolidOrientation.Inward) solid.Flip();
            if (solid.SolidOrientation != BrepSolidOrientation.Outward)
            {
                solid.Dispose();
                validation = Append(validation, Issue("ring.solid.orientation_invalid", "The ring solid has no verified outward orientation."));
                return null;
            }
            using var volume = VolumeMassProperties.Compute(solid);
            if (volume is null || double.IsNaN(volume.Volume) || double.IsInfinity(volume.Volume) || volume.Volume <= 0d)
            {
                solid.Dispose();
                validation = Append(validation, Issue("ring.solid.volume_invalid", "The ring solid has no finite positive volume."));
                return null;
            }

            return solid;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or ArithmeticException)
        {
            validation = Append(validation, Issue("ring.rhino.geometry_failed", "RhinoCommon failed to construct the advanced ring solid."));
            return null;
        }
        finally
        {
            foreach (var part in parts) part.Dispose();
        }
    }

    // ---------------- shank ----------------

    private static List<Brep>? CreateShank(RingDesignParameters parameters, double innerRadius, double thickness, double width, LengthUnit unit)
    {
        var shank = parameters.Shank;
        var kind = shank.Kind;
        if (kind is RingShankKind.Split or RingShankKind.Double)
        {
            var subThickness = thickness * (kind == RingShankKind.Double ? 0.75d : 0.6d);
            var split = shank.SplitDistance.In(unit);
            var half = Math.Max((width - split) / 2d, 0.2d);
            var offset = split / 2d + half / 2d;
            var left = LoftBand(innerRadius, subThickness, half, -offset, shank);
            var right = left is null ? null : LoftBand(innerRadius, subThickness, half, offset, shank);
            if (left is null || right is null)
            {
                left?.Dispose();
                right?.Dispose();
                return null;
            }
            return new List<Brep> { left, right };
        }

        var single = LoftBand(innerRadius, thickness, width, 0d, shank);
        return single is null ? null : new List<Brep> { single };
    }

    private static Brep? LoftBand(double innerRadius, double thickness, double width, double zOffset, RingShankParameters shank)
    {
        var stations = new List<Curve>(Stations);
        try
        {
            for (var index = 0; index < Stations; index++)
            {
                var theta = FullCircle * index / Stations;
                var section = BuildSectionPoints(innerRadius, thickness, width, shank, theta, zOffset);
                if (section is null) return null;
                stations.Add(new PolylineCurve(new Polyline(section)));
            }

            var loftBreps = Brep.CreateFromLoft(stations, Point3d.Unset, Point3d.Unset, LoftType.Normal, true);
            Brep? loft = null;
            if (loftBreps is not null && loftBreps.Length == 1)
            {
                loft = loftBreps[0];
            }
            else if (loftBreps is not null)
            {
                foreach (var candidate in loftBreps) candidate?.Dispose();
            }
            if (loft is null) return null;
            if (!loft.IsSolid)
            {
                var capped = loft.CapPlanarHoles(1e-3);
                loft.Dispose();
                loft = capped;
            }
            if (loft is null || !loft.IsValid || !loft.IsSolid)
            {
                loft?.Dispose();
                return null;
            }
            return loft;
        }
        finally
        {
            foreach (var station in stations) station.Dispose();
        }
    }

    private static List<Point3d>? BuildSectionPoints(double innerRadius, double thickness, double width, RingShankParameters shank, double theta, double zOffset)
    {
        var centreRadius = innerRadius + thickness / 2d;
        var s = Math.Abs(Math.Sin(theta)); // 0 at the band bottom, 1 at the top where the head sits
        var topRadius = innerRadius + thickness * (1d + (shank.Kind == RingShankKind.Cathedral ? shank.CurvatureRatio * SmoothFalloff(s) : 0d));
        var localWidth = WidthAlongShank(shank, width, s);
        if (localWidth <= 0d) return null;
        var outline = SectionOutline(shank, localWidth, innerRadius, topRadius);

        var twist = shank.Kind == RingShankKind.Twisted ? shank.TwistDegrees * Math.PI / 180d * (theta / FullCircle) : 0d;
        var cosT = Math.Cos(twist);
        var sinT = Math.Sin(twist);
        var bypass = shank.Kind == RingShankKind.Bypass ? shank.CurvatureRatio * width * 0.5d * Math.Sin(2d * theta) : 0d;
        var center = new Point3d(centreRadius * Math.Cos(theta), centreRadius * Math.Sin(theta), zOffset + bypass);
        var radial = new Vector3d(Math.Cos(theta), Math.Sin(theta), 0d);

        var points = new List<Point3d>(outline.Count);
        foreach (var (radialOffset, vertical) in outline)
        {
            var relative = radialOffset - centreRadius;
            var rotatedRadial = relative * cosT - vertical * sinT;
            var rotatedVertical = relative * sinT + vertical * cosT;
            points.Add(center + (radial * rotatedRadial) + new Vector3d(0d, 0d, rotatedVertical));
        }
        return points;
    }

    private static IReadOnlyList<(double Radial, double Vertical)> SectionOutline(RingShankParameters shank, double width, double innerRadius, double outerRadius)
    {
        switch (shank.Kind)
        {
            case RingShankKind.KnifeEdge:
                var ridge = Math.Max(width * 0.06d, 0.05d);
                return new[]
                {
                    (innerRadius, -width / 2d),
                    (outerRadius, -ridge / 2d),
                    (outerRadius, ridge / 2d),
                    (innerRadius, width / 2d),
                    (innerRadius, -width / 2d)
                };
            case RingShankKind.CustomProfile:
                return CustomProfileOutline(shank.CustomProfile!, innerRadius, outerRadius, width);
            default:
                return new[]
                {
                    (innerRadius, -width / 2d),
                    (outerRadius, -width / 2d),
                    (outerRadius, width / 2d),
                    (innerRadius, width / 2d),
                    (innerRadius, -width / 2d)
                };
        }
    }

    private static double WidthAlongShank(RingShankParameters shank, double baseWidth, double s) => shank.Kind switch
    {
        RingShankKind.Tapered => baseWidth * (1d - shank.TaperRatio * s),
        RingShankKind.ReverseTapered => baseWidth * (1d - shank.TaperRatio * (1d - s)),
        _ => baseWidth
    };

    private static double SmoothFalloff(double s) => s * s * (3d - 2d * s);

    private static IReadOnlyList<(double Radial, double Vertical)> CustomProfileOutline(JewelleryProfileDefinition profile, double innerRadius, double outerRadius, double width)
    {
        var thickness = outerRadius - innerRadius;
        if (profile.Kind == JewelleryProfileKind.CustomClosed && profile.CustomVertices.Count >= 3)
        {
            var points = profile.CustomVertices
                .Select(vertex => (innerRadius + thickness * vertex.RadialFraction, width * vertex.AxialFraction))
                .ToList();
            points.Add(points[0]);
            return points;
        }
        return new[]
        {
            (innerRadius, -width / 2d),
            (outerRadius, -width / 2d),
            (outerRadius, width / 2d),
            (innerRadius, width / 2d),
            (innerRadius, -width / 2d)
        };
    }

    // ---------------- shoulders ----------------

    private static List<Brep>? CreateShoulders(RingDesignParameters parameters, double innerRadius, double outerRadius, LengthUnit unit)
    {
        var shoulders = parameters.Shoulders;
        var span = Math.Clamp(shoulders.Width.In(unit) / (2d * outerRadius), 0.02d, 0.6d); // half-arc in radians
        var halfHeight = shoulders.Thickness.In(unit) / 2d;
        var seatRise = parameters.Head.HeightAboveShank.In(unit) + shoulders.HeadHeight.In(unit) * 0.25d;
        var headRise = parameters.Head.HeightAboveShank.In(unit);
        var result = new List<Brep>();

        var sides = shoulders.Side switch
        {
            RingSide.Left => new[] { -1d },
            RingSide.Right => new[] { 1d },
            _ => new[] { -1d, 1d }
        };

        foreach (var sign in sides)
        {
            var stations = new List<Curve>();
            try
            {
                // Three stations fan from the band shoulder arc up to the head base.
                foreach (var (fraction, u) in new[] { (1d, 0d), (0.55d, 0.55d), (0d, 1d) })
                {
                    var theta = TopAzimuth + sign * span * fraction;
                    var inner = outerRadius - 0.15d; // sink into the band so the union always captures it
                    var outer = outerRadius + seatRise * u;
                    var half = Math.Max(halfHeight * (1d - 0.3d * u), 0.1d);
                    var outline = new[]
                    {
                        (inner, -half),
                        (outer, -half),
                        (outer, half),
                        (inner, half),
                        (inner, -half)
                    };
                    var radial = new Vector3d(Math.Cos(theta), Math.Sin(theta), 0d);
                    var center = new Point3d(0d, 0d, 0d);
                    var points = outline
                        .Select(pair => center + (radial * pair.Item1) + new Vector3d(0d, 0d, pair.Item2))
                        .ToList();
                    stations.Add(new PolylineCurve(new Polyline(points)));
                }

                var loftBreps = Brep.CreateFromLoft(stations, Point3d.Unset, Point3d.Unset, LoftType.Normal, false);
                Brep? loft = null;
                if (loftBreps is not null && loftBreps.Length == 1)
                {
                    loft = loftBreps[0];
                }
                else if (loftBreps is not null)
                {
                    foreach (var candidate in loftBreps) candidate?.Dispose();
                }
                if (loft is null) return DisposeAll(result);
                var capped = loft.CapPlanarHoles(1e-3);
                loft.Dispose();
                if (capped is null || !capped.IsValid || !capped.IsSolid)
                {
                    capped?.Dispose();
                    return DisposeAll(result);
                }
                result.Add(capped);
            }
            finally
            {
                foreach (var station in stations) station.Dispose();
            }

            // Decorative / pave / channel / bezel / stone-set shoulder beads: two bead rows flanking the shoulder crest.
            if (shoulders.Kind is RingShoulderKind.Decorative or RingShoulderKind.Pave or RingShoulderKind.StoneSet or RingShoulderKind.Channel or RingShoulderKind.Bezel)
            {
                var beadRadius = Math.Max(halfHeight * 0.28d, 0.22d);
                for (var bead = 1; bead <= 4; bead++)
                {
                    var fraction = 0.25d + bead * 0.18d;
                    var theta = TopAzimuth + sign * span * (1d - fraction);
                    var radialDistance = outerRadius + 0.15d + headRise * fraction * 0.5d;
                    var centre = new Point3d(radialDistance * Math.Cos(theta), radialDistance * Math.Sin(theta), 0d);
                    var sphere = new Sphere(centre, beadRadius);
                    var beadBrep = Brep.CreateFromSphere(sphere);
                    if (beadBrep is null) return DisposeAll(result);
                    result.Add(beadBrep);
                }
            }
        }

        return result;
    }

    private static List<Brep>? DisposeAll(List<Brep> items)
    {
        foreach (var item in items) item?.Dispose();
        return null;
    }

    // ---------------- head ----------------

    // Seat plate top height along +Y, shared by head and stone placement.
    private static double SeatPlateTop(double outerRadius, double centreRadius, double headRise) =>
        outerRadius + Math.Max(headRise * 0.4d, 0.4d) + Math.Max(centreRadius * 0.5d, 0.7d);

    // The head sub-assembly is authored in its local frame (origin at the seat base, +Z = head axis),
    // then rotated -90 degrees about X so local +Z becomes world +Y (radial at the top azimuth),
    // then translated onto the seat base. Local z == height above the seat base everywhere below.
    private static Brep OrientIntoHeadFrame(Brep brep, double seatTopBase, double localZOffset)
    {
        brep.Transform(Transform.Rotation(-Math.PI / 2d, Vector3d.XAxis, Point3d.Origin));
        brep.Transform(Transform.Translation(0d, seatTopBase + localZOffset, 0d));
        return brep;
    }

    private static List<Brep>? CreateHead(RingDesignParameters parameters, double outerRadius, double centreRadius, double headRise, LengthUnit unit)
    {
        var head = parameters.Head;
        var seatBase = outerRadius + Math.Max(headRise * 0.4d, 0.4d);
        var seatHeight = Math.Max(centreRadius * 0.5d, 0.7d);
        var basketRadius = centreRadius + Math.Max(centreRadius * 0.18d, 0.35d);
        var result = new List<Brep>();

        // Seat plate (all head kinds except None).
        var seatPlane = new Plane(Point3d.Origin, Vector3d.XAxis, Vector3d.YAxis);
        var seatCylinder = new Cylinder(new Circle(seatPlane, basketRadius), seatHeight);
        var seat = Brep.CreateFromCylinder(seatCylinder, true, true);
        if (seat is null) return DisposeAll(result);
        result.Add(OrientIntoHeadFrame(seat, seatBase, 0d));

        if (head.Kind == RingHeadKind.Bezel)
        {
            var wallThickness = head.BezelWallThickness.In(unit);
            var wallHeight = Math.Max(centreRadius * 0.9d, 1.2d);
            var wall = CreateRevolvedWall(basketRadius, wallThickness, wallHeight);
            if (wall is null) return DisposeAll(result);
            result.Add(OrientIntoHeadFrame(wall, seatBase, seatHeight));
            return result;
        }

        // Prong heads (Raised, Cathedral, ProngBasket): N prongs leaning inward over the girdle.
        if (head.Kind is RingHeadKind.Raised or RingHeadKind.Cathedral or RingHeadKind.ProngBasket)
        {
            var prongRadius = Math.Max(basketRadius * 0.09d, 0.16d);
            var prongHeight = Math.Max(centreRadius * 1.5d, 1.6d);
            var baseRingRadius = basketRadius * 0.82d;
            var lean = 12d * Math.PI / 180d;
            for (var index = 0; index < head.ProngCount; index++)
            {
                var angle = FullCircle * index / head.ProngCount + (FullCircle / (head.ProngCount * 2d));
                var radialLocal = new Vector3d(Math.Cos(angle), Math.Sin(angle), 0d);
                var basePoint = radialLocal * baseRingRadius;
                var direction = radialLocal * (-Math.Sin(lean)) + Vector3d.ZAxis * Math.Cos(lean);
                direction.Unitize();
                // Cylinder axis along `direction`, base at local z = seatHeight.
                var helper = Math.Abs(direction.Z) < 0.9 ? Vector3d.ZAxis : Vector3d.XAxis;
                var xAxis = Vector3d.CrossProduct(direction, helper);
                xAxis.Unitize();
                var yAxis = Vector3d.CrossProduct(direction, xAxis);
                yAxis.Unitize();
                var plane = new Plane(basePoint + new Vector3d(0d, 0d, seatHeight), xAxis, yAxis);
                var prongCylinder = new Cylinder(new Circle(plane, prongRadius), prongHeight);
                var prong = Brep.CreateFromCylinder(prongCylinder, true, true);
                if (prong is null) return DisposeAll(result);
                result.Add(OrientIntoHeadFrame(prong, seatBase, 0d));
            }
        }

        return result;
    }

    private static Brep? CreateRevolvedWall(double outerRadius, double wallThickness, double wallHeight)
    {
        var inner = outerRadius - wallThickness;
        // Closed rectangular wall profile revolved around the local Z axis.
        var profile = new[]
        {
            new Point3d(inner, 0d, 0d),
            new Point3d(outerRadius, 0d, 0d),
            new Point3d(outerRadius, 0d, wallHeight),
            new Point3d(inner, 0d, wallHeight),
            new Point3d(inner, 0d, 0d)
        };
        return RevolveProfile(profile);
    }

    private static Brep? RevolveProfile(IReadOnlyList<Point3d> profile)
    {
        var axis = new Line(Point3d.Origin, new Point3d(0d, 0d, 1d));
        Curve? section = null;
        try
        {
            section = new PolylineCurve(new Polyline(new List<Point3d>(profile)));
            var surface = RevSurface.Create(section, axis, 0d, FullCircle);
            var brep = surface?.ToBrep();
            if (brep is null || !brep.IsValid || !brep.IsSolid)
            {
                brep?.Dispose();
                return null;
            }
            return brep;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or ArithmeticException)
        {
            return null;
        }
        finally
        {
            section?.Dispose();
        }
    }

    // ---------------- stones ----------------

    private static List<Brep>? CreateStones(RingDesignParameters parameters, double outerRadius, LengthUnit unit)
    {
        var arrangement = parameters.Stones;
        var seatZ = arrangement.HeightAboveSeat.In(unit);
        var result = new List<Brep>();
        var seatTop = SeatPlateTop(outerRadius, arrangement.CenterStone is null ? 0d : arrangement.CenterStone.Diameter.In(unit) / 2d, parameters.Head.HeightAboveShank.In(unit));

        void AddGemAt(GemstoneParameters? spec, Point3d position, Vector3d axis)
        {
            if (spec is null) return;
            var gem = CreateGem(spec, unit);
            if (gem is null) return;
            axis.Unitize();
            var rotationAxis = Vector3d.CrossProduct(Vector3d.ZAxis, axis);
            var sinAngle = rotationAxis.Length;
            var dot = Vector3d.ZAxis.X * axis.X + Vector3d.ZAxis.Y * axis.Y + Vector3d.ZAxis.Z * axis.Z;
            if (sinAngle < 1e-9d)
            {
                if (dot < 0d)
                    gem.Transform(Transform.Rotation(Math.PI, Vector3d.XAxis, Point3d.Origin));
            }
            else
            {
                rotationAxis.Unitize();
                gem.Transform(Transform.Rotation(Math.Atan2(sinAngle, dot), rotationAxis, Point3d.Origin));
            }
            gem.Transform(Transform.Translation(position.X, position.Y, position.Z));
            result.Add(gem);
        }

        void AddBandPlacement(GemstoneParameters? spec, double seatRadius, double angleRadians) =>
            AddGemAt(spec,
                new Point3d(seatRadius * Math.Cos(angleRadians), seatRadius * Math.Sin(angleRadians), 0d),
                new Vector3d(Math.Cos(angleRadians), Math.Sin(angleRadians), 0d));

        switch (arrangement.Kind)
        {
            case StoneArrangementKind.None:
                return result;
            case StoneArrangementKind.SingleCenter:
                AddGemAt(arrangement.CenterStone, new Point3d(0d, seatTop + seatZ, 0d), Vector3d.YAxis);
                break;
            case StoneArrangementKind.ThreeStone:
            case StoneArrangementKind.FiveStone:
            case StoneArrangementKind.SevenStone:
                var centre = arrangement.CenterStone!;
                var side = arrangement.SideStone!;
                var pitch = (centre.Diameter.In(unit) / 2d) + (side.Diameter.In(unit) / 2d) + arrangement.Spacing.In(unit);
                var pairs = arrangement.Kind == StoneArrangementKind.ThreeStone ? 1 : arrangement.Kind == StoneArrangementKind.FiveStone ? 2 : 3;
                AddGemAt(arrangement.CenterStone, new Point3d(0d, seatTop + seatZ, 0d), Vector3d.YAxis);
                for (var k = 1; k <= pairs; k++)
                {
                    var arc = (pitch * k) / outerRadius; // arc offset in radians on the seat circle
                    AddBandPlacement(side, outerRadius + seatZ, TopAzimuth + arc);
                    AddBandPlacement(side, outerRadius + seatZ, TopAzimuth - arc);
                }
                break;
            case StoneArrangementKind.CircularHalo:
            case StoneArrangementKind.DoubleHalo:
                var centreSpec = arrangement.CenterStone!;
                var halo = arrangement.HaloStone!;
                var centreRadius = centreSpec.Diameter.In(unit) / 2d;
                var haloRadius = centreRadius + arrangement.Spacing.In(unit) + halo.Diameter.In(unit) / 2d;
                var haloY = seatTop + seatZ;
                AddGemAt(centreSpec, new Point3d(0d, haloY, 0d), Vector3d.YAxis);
                for (var index = 0; index < arrangement.HaloCount; index++)
                {
                    var angle = FullCircle * index / arrangement.HaloCount;
                    AddGemAt(halo, new Point3d(haloRadius * Math.Cos(angle), haloY, haloRadius * Math.Sin(angle)), Vector3d.YAxis);
                }
                if (arrangement.Kind == StoneArrangementKind.DoubleHalo)
                {
                    var outerHaloRadius = haloRadius + halo.Diameter.In(unit) + arrangement.Spacing.In(unit);
                    for (var index = 0; index < arrangement.HaloCount; index++)
                    {
                        var angle = FullCircle * index / arrangement.HaloCount + (FullCircle / (2d * arrangement.HaloCount)); // staggered
                        AddGemAt(halo, new Point3d(outerHaloRadius * Math.Cos(angle), haloY, outerHaloRadius * Math.Sin(angle)), Vector3d.YAxis);
                    }
                }
                break;
            case StoneArrangementKind.StraightRow:
            case StoneArrangementKind.CurvedRow:
                var rowStone = arrangement.SideStone!;
                var mmPer = Length.MillimetersPer(unit);
                var row = StoneLayout.ComputeRowPlacements(rowStone.Diameter.In(unit) * mmPer, arrangement.RowCount, arrangement.ArcDegrees, outerRadius * mmPer, 0d);
                foreach (var placement in row)
                    AddBandPlacement(rowStone, outerRadius + seatZ, TopAzimuth + placement.AngleRadians);
                break;
            case StoneArrangementKind.HalfEternity:
                var halfStone = arrangement.SideStone!;
                var mmPer = Length.MillimetersPer(unit);
                var half = StoneLayout.ComputeHalfEternityPlacements(halfStone.Diameter.In(unit) * mmPer, arrangement.Spacing.In(unit) * mmPer, arrangement.ArcDegrees, outerRadius * mmPer, 0d);
                foreach (var placement in half)
                    AddBandPlacement(halfStone, outerRadius + seatZ, TopAzimuth + placement.AngleRadians);
                break;
            case StoneArrangementKind.FullEternity:
                var fullStone = arrangement.SideStone!;
                var mmPer = Length.MillimetersPer(unit);
                var full = StoneLayout.ComputeFullEternityPlacements(fullStone.Diameter.In(unit) * mmPer, arrangement.Spacing.In(unit) * mmPer, outerRadius * mmPer, 0d);
                foreach (var placement in full)
                    AddBandPlacement(fullStone, outerRadius + seatZ, placement.AngleRadians);
                break;
        }

        return result;
    }

    private static Brep? CreateGem(GemstoneParameters stone, LengthUnit unit)
    {
        var diameter = stone.Diameter.In(unit);
        var width = stone.Width.In(unit);
        var height = stone.Height.In(unit);
        var girdleRadius = diameter / 2d;
        // Profile in the XZ half-plane (y = 0), revolved around local +Z. 0.38 of the height is the crown.
        var profile = new[]
        {
            new Point3d(0d, 0d, -height * 0.55d),
            new Point3d(girdleRadius * 0.58d, 0d, -height * 0.28d),
            new Point3d(girdleRadius, 0d, 0d),
            new Point3d(girdleRadius * 0.62d, 0d, height * 0.22d),
            new Point3d(girdleRadius * 0.35d, 0d, height * 0.38d),
            new Point3d(0d, 0d, height * 0.38d)
        };
        var brep = RevolveProfile(profile);
        if (brep is null) return null;
        var widthRatio = width / Math.Max(diameter, 1e-9d);
        if (Math.Abs(widthRatio - 1d) > 1e-9d)
            brep.Transform(Transform.Scale(Plane.WorldXY, widthRatio, 1d, 1d));
        return brep;
    }

    private static bool IsFinitePositive(double value) => !double.IsNaN(value) && !double.IsInfinity(value) && value > 0d;

    private static GeometryValidationIssue Issue(string code, string message) =>
        new(code, message, GeometryValidationSeverity.Error);

    private static GeometryValidationResult Append(GeometryValidationResult existing, GeometryValidationIssue issue) =>
        new(existing.Issues.Append(issue));

    private static bool HasCentreStone(StoneArrangementKind kind) =>
        kind is StoneArrangementKind.SingleCenter or StoneArrangementKind.ThreeStone or StoneArrangementKind.FiveStone
            or StoneArrangementKind.SevenStone or StoneArrangementKind.CircularHalo or StoneArrangementKind.DoubleHalo;
}
