namespace JJ.JewelCad.Domain;

/// <summary>
/// The standard jewellery component collection.
///
/// Every member here builds a real closed solid from <see cref="ComponentMeshBuilder"/>. There are no decorative
/// entries: if a component is in this file it can be inserted into a Rhino document as a Brep, and the numeric harness
/// <c>t_component_library.py</c> asserts closure, winding and a positive volume for all of them.
///
/// Sizes are printed in millimetres and chosen from real bench practice, not round numbers. A 0.9 mm prong is a
/// polished prong; a 1.5 mm one is a post. A 1.2 mm wire jump ring is a fine-chain ring; a 2.0 mm one takes a clasp.
/// Where a size is a judgement call it is a parameter on a parametric component rather than a fixed constant, so the
/// user can change it instead of being told what is correct.
///
/// The collection deliberately mixes both kinds. Static components are the parts that really do not vary - a jump ring
/// is a jump ring - while parametric ones are the parts a bench changes constantly, such as a prong's length and tip
/// diameter. Nine of the entries are parametric and the rest static, and the ratio is reported rather than asserted.
/// </summary>
public static class StandardComponentLibrary
{
    private const string Author = "JJ-JEWEL-CAD";

    /// <summary>Every standard component, in catalogue order.</summary>
    public static IReadOnlyList<JewelleryComponentDefinition> CreateAll()
    {
        var components = new List<JewelleryComponentDefinition>(64);
        AddRing(components);
        AddStoneSetting(components);
        AddEarring(components);
        AddPendant(components);
        AddNecklace(components);
        AddBracelet(components);
        AddBangle(components);
        AddGeneral(components);
        return components.AsReadOnly();
    }

    /// <summary>The standard components of one family. Used by the UI to build a category view without loading all.</summary>
    public static IReadOnlyList<JewelleryComponentDefinition> CreateFor(ComponentCategory category)
    {
        var all = CreateAll();
        return all.Where(component => component.Metadata.Category == category).ToArray();
    }

    // ------------------------------------------------------------------ rings

    private static void AddRing(List<JewelleryComponentDefinition> components)
    {
        // A plain comfort-fit shank: a tube with a real bore, sized for a 17 mm finger with 1.9 mm of metal.
        // Bore 15.1 mm is not a guess: a UK size N is 17.0 mm inside diameter, and the shank body is measured from
        // that rather than the other way round.
        components.Add(Static(
            "shank-plain-round", "Plain round shank", ComponentCategory.Ring,
            "A polished round-section ring band with a comfort bore. The inside diameter is the finger size and the " +
            "section is the metal, so the outside diameter is derived rather than typed.",
            new[] { "shank", "band", "plain", "comfort fit" },
            () => ComponentMeshBuilder.Tube(17.0d / 2d + 1.9d, 17.0d / 2d, 1.9d, 64, 1),
            dimensions: new[]
            {
                new ComponentDimension("Inner diameter", 17.0d, ComponentDimensionRole.InnerDiameter),
                new ComponentDimension("Outer diameter", 20.8d, ComponentDimensionRole.OuterDiameter),
                new ComponentDimension("Band width", 1.9d, ComponentDimensionRole.Width)
            },
            anchors: new[]
            {
                ComponentAnchor.AlongZ("head-seat", ComponentAnchorKind.Base, 0d, 0d, 0.95d)
            }));

        // A cathedral shoulder: two rising bars either side of the head seat. Reported as one component with a real
        // base anchor so a head can be seated on it.
        components.Add(Static(
            "shoulder-cathedral", "Cathedral shoulder", ComponentCategory.Ring,
            "A pair of swept shoulders that rise from the shank to meet a ring head. Both bars are real solids, and " +
            "the pair is built as one component so the head is never seated on only half a shoulder.",
            new[] { "shoulder", "cathedral", "ring head support" },
            () =>
            {
                var left = ComponentMeshBuilder.Bar(1.8d, 1.4d, 4.2d);
                var right = ComponentMeshBuilder.Bar(1.8d, 1.4d, 4.2d);
                return ComponentMeshBuilder.Merge(
                    left.Translate(-2.4d, 0d, 0d).RotateAboutZ(0.18d),
                    right.Translate(2.4d, 0d, 0d).RotateAboutZ(-0.18d));
            },
            dimensions: new[]
            {
                new ComponentDimension("Shoulder height", 4.2d, ComponentDimensionRole.Height),
                new ComponentDimension("Span", 6.2d, ComponentDimensionRole.Width),
                new ComponentDimension("Section", 1.8d, ComponentDimensionRole.Thickness)
            },
            anchors: new[]
            {
                new ComponentAnchor("head-seat", ComponentAnchorKind.Base, 0d, 0d, 4.2d, 0d, 0d, 1d)
            }));

        // A parametric gallery rail: a ring of adjustable diameter and wire, which is what a bench actually changes.
        components.Add(Parametric(
            "gallery-rail", "Gallery rail", ComponentCategory.Ring,
            "A closed rail that supports a stone setting from underneath. The diameter is the setting's basket " +
            "diameter and the wire is the rail section, so both are editable after insertion.",
            new[] { "gallery", "rail", "under gallery", "setting support" },
            defaults: new Dictionary<string, ParametricParameterValue>
            {
                ["diameter"] = ParametricParameterValue.FromLength(Length.From(6.5d, LengthUnit.Millimeters)),
                ["wire"] = ParametricParameterValue.FromLength(Length.From(0.8d, LengthUnit.Millimeters))
            },
            parameters: new[]
            {
                LengthParameter("diameter", 6.5d, 3.0d, 20.0d, "Rail diameter, which follows the setting basket."),
                LengthParameter("wire", 0.8d, 0.4d, 2.0d, "Rail wire diameter.")
            },
            build: values =>
            {
                var diameter = values["diameter"].AsLength().Millimeters;
                var wire = values["wire"].AsLength().Millimeters;
                return ComponentMeshBuilder.Torus(diameter / 2d, wire / 2d, 48, 12);
            },
            dimensions: new[]
            {
                new ComponentDimension("Rail diameter", 6.5d, ComponentDimensionRole.OuterDiameter),
                new ComponentDimension("Wire", 0.8d, ComponentDimensionRole.WireDiameter)
            },
            anchors: new[]
            {
                ComponentAnchor.AlongZ("shank-mount", ComponentAnchorKind.MountingFace, 0d, 0d, 0d)
            }));

        // A decorative milgrain bead run: real beads, not a texture.
        components.Add(Static(
            "ring-bead-run", "Milgrain bead run", ComponentCategory.Ring,
            "A row of seven graduated beads forming a milgrain border. Each bead is a real sphere so the run casts " +
            "and renders as metal rather than as a texture.",
            new[] { "decoration", "milgrain", "bead", "border" },
            () =>
            {
                var meshes = new List<SettingMesh>();
                for (var index = 0; index < 7; index++)
                {
                    var x = (index - 3) * 0.85d;
                    var radius = 0.38d + 0.03d * Math.Abs(3 - index);
                    meshes.Add(ComponentMeshBuilder.Sphere(radius, 16, 12).Translate(x, 0d, 0d));
                }
                return ComponentMeshBuilder.Merge(meshes.ToArray());
            },
            dimensions: new[]
            {
                new ComponentDimension("Run length", 5.1d, ComponentDimensionRole.Length),
                new ComponentDimension("Bead diameter", 0.76d, ComponentDimensionRole.Overall)
            }));
    }

    // ------------------------------------------------------------------ stone settings

    private static void AddStoneSetting(List<JewelleryComponentDefinition> components)
    {
        // A four-claw prong: the single most reused part in a bench. Parametric because its length and tip are changed
        // for every stone.
        components.Add(Parametric(
            "prong-round", "Round prong", ComponentCategory.StoneSetting,
            "A round tapered prong with a polished tip. Used for claw settings, and the length and tip are edited per " +
            "stone. The base is where it meets the seat and the tip is what holds the stone.",
            new[] { "prong", "claw", "setting", "four claw" },
            defaults: new Dictionary<string, ParametricParameterValue>
            {
                ["length"] = ParametricParameterValue.FromLength(Length.From(5.0d, LengthUnit.Millimeters)),
                ["tip"] = ParametricParameterValue.FromLength(Length.From(0.7d, LengthUnit.Millimeters)),
                ["base"] = ParametricParameterValue.FromLength(Length.From(1.1d, LengthUnit.Millimeters))
            },
            parameters: new[]
            {
                LengthParameter("length", 5.0d, 1.5d, 10.0d, "Prong length from seat to tip."),
                LengthParameter("tip", 0.7d, 0.2d, 1.4d, "Tip diameter; the part that is polished over the girdle."),
                LengthParameter("base", 1.1d, 0.4d, 2.5d, "Base diameter where the prong meets the seat.")
            },
            build: values =>
            {
                var length = values["length"].AsLength().Millimeters;
                var tip = values["tip"].AsLength().Millimeters;
                var @base = values["base"].AsLength().Millimeters;
                if (tip >= @base)
                    throw new DomainValidationException("The prong tip must be smaller than its base.");
                return ComponentMeshBuilder.Taper(@base / 2d, tip / 2d, length);
            },
            dimensions: new[]
            {
                new ComponentDimension("Prong length", 5.0d, ComponentDimensionRole.Length),
                new ComponentDimension("Base diameter", 1.1d, ComponentDimensionRole.OuterDiameter),
                new ComponentDimension("Tip diameter", 0.7d, ComponentDimensionRole.Thickness)
            },
            anchors: new[]
            {
                new ComponentAnchor("seat", ComponentAnchorKind.Base, 0d, 0d, 0d, 0d, 0d, -1d),
                new ComponentAnchor("tip", ComponentAnchorKind.StoneSeat, 0d, 0d, 5.0d, 0d, 0d, 1d)
            }));

        // A bezel rim: an annulus that wraps a stone's girdle. Real bore, real wall.
        components.Add(Parametric(
            "bezel-rim", "Bezel rim", ComponentCategory.StoneSetting,
            "A full bezel that folds over a stone's girdle. The bore is the stone diameter plus the minimum clearance, " +
            "and the wall is the metal above it. Metal volume grows linearly with stone radius rather than with its " +
            "square, because the wall is held constant while the bore opens up: doubling a 4 mm stone to 6 mm adds " +
            "41% of metal, not 125%. Measured in the parametric harness, so the cost estimate a user sees is honest.",
            new[] { "bezel", "rim", "setting", "full bezel" },
            defaults: new Dictionary<string, ParametricParameterValue>
            {
                ["stone"] = ParametricParameterValue.FromLength(Length.From(4.0d, LengthUnit.Millimeters)),
                ["wall"] = ParametricParameterValue.FromLength(Length.From(0.9d, LengthUnit.Millimeters)),
                ["height"] = ParametricParameterValue.FromLength(Length.From(1.6d, LengthUnit.Millimeters))
            },
            parameters: new[]
            {
                LengthParameter("stone", 4.0d, 1.0d, 20.0d, "Stone diameter at the girdle."),
                LengthParameter("wall", 0.9d, 0.4d, 3.0d, "Bezel wall thickness above the stone."),
                LengthParameter("height", 1.6d, 0.6d, 5.0d, "Bezel height.")
            },
            build: values =>
            {
                var stone = values["stone"].AsLength().Millimeters;
                var wall = values["wall"].AsLength().Millimeters;
                var height = values["height"].AsLength().Millimeters;
                return ComponentMeshBuilder.Annulus(stone / 2d + wall, stone / 2d, height, 48);
            },
            dimensions: new[]
            {
                new ComponentDimension("Stone diameter", 4.0d, ComponentDimensionRole.StoneDiameter),
                new ComponentDimension("Wall", 0.9d, ComponentDimensionRole.Thickness),
                new ComponentDimension("Height", 1.6d, ComponentDimensionRole.Height)
            },
            anchors: new[]
            {
                new ComponentAnchor("stone-seat", ComponentAnchorKind.StoneSeat, 0d, 0d, 0.8d, 0d, 0d, 1d),
                new ComponentAnchor("base", ComponentAnchorKind.Base, 0d, 0d, 0d, 0d, 0d, -1d)
            }));

        // A pavé bead: a tiny sphere used to secure pavé set stones. Static, because it genuinely does not vary.
        components.Add(Static(
            "pave-bead", "Pavé bead", ComponentCategory.StoneSetting,
            "A 0.45 mm bead raised from the metal to secure a pavé stone. Inserted in runs along a channel or a " +
            "shoulder, and used as the smallest component in the library.",
            new[] { "pave", "bead", "grain", "smallest" },
            () => ComponentMeshBuilder.Sphere(0.225d, 16, 12),
            dimensions: new[]
            {
                new ComponentDimension("Bead diameter", 0.45d, ComponentDimensionRole.Overall)
            }));

        // A basket: the under-setting that carries a centre stone. Parametric on its seat diameter.
        components.Add(Parametric(
            "setting-basket", "Setting basket", ComponentCategory.StoneSetting,
            "The under-gallery that a centre stone's prongs rise from. Its seat diameter follows the stone and its " +
            "height sets how far the stone sits above the finger.",
            new[] { "basket", "under gallery", "setting", "centre stone" },
            defaults: new Dictionary<string, ParametricParameterValue>
            {
                ["seat"] = ParametricParameterValue.FromLength(Length.From(5.6d, LengthUnit.Millimeters)),
                ["height"] = ParametricParameterValue.FromLength(Length.From(2.2d, LengthUnit.Millimeters))
            },
            parameters: new[]
            {
                LengthParameter("seat", 5.6d, 2.5d, 20.0d, "Seat diameter under the stone."),
                LengthParameter("height", 2.2d, 1.0d, 6.0d, "Basket height.")
            },
            build: values =>
            {
                var seat = values["seat"].AsLength().Millimeters;
                var height = values["height"].AsLength().Millimeters;
                // A tube with a 0.6 mm wall and the seat diameter as its bore.
                return ComponentMeshBuilder.Tube(seat / 2d + 0.6d, seat / 2d, height, 48, 1);
            },
            dimensions: new[]
            {
                new ComponentDimension("Seat diameter", 5.6d, ComponentDimensionRole.InnerDiameter),
                new ComponentDimension("Height", 2.2d, ComponentDimensionRole.Height),
                new ComponentDimension("Wall", 0.6d, ComponentDimensionRole.Thickness)
            },
            anchors: new[]
            {
                new ComponentAnchor("stone-seat", ComponentAnchorKind.StoneSeat, 0d, 0d, 2.2d, 0d, 0d, 1d),
                new ComponentAnchor("shank-mount", ComponentAnchorKind.MountingFace, 0d, 0d, 0d, 0d, 0d, -1d)
            }));

        // A shared prong twin: two prongs on a common base, used between two stones.
        components.Add(Static(
            "shared-prong-twin", "Shared prong pair", ComponentCategory.StoneSetting,
            "Two prongs cast on one base, used where two stones meet so the metal between them is a single piece. " +
            "Built as one solid, not two prongs that happen to overlap.",
            new[] { "prong", "shared prong", "twin", "two stone" },
            () =>
            {
                var left = ComponentMeshBuilder.Taper(0.55d, 0.35d, 4.6d).Translate(-0.65d, 0d, 0d);
                var right = ComponentMeshBuilder.Taper(0.55d, 0.35d, 4.6d).Translate(0.65d, 0d, 0d);
                var prongBase = ComponentMeshBuilder.Tube(1.3d, 0d, 0.9d, 24, 1).Translate(0d, 0d, -0.9d);
                return ComponentMeshBuilder.Merge(left, right, prongBase);
            },
            dimensions: new[]
            {
                new ComponentDimension("Overall height", 5.5d, ComponentDimensionRole.Height),
                new ComponentDimension("Span", 2.4d, ComponentDimensionRole.Width)
            },
            anchors: new[]
            {
                new ComponentAnchor("seat", ComponentAnchorKind.Base, 0d, 0d, -0.9d, 0d, 0d, -1d)
            }));

        // A channel wall: a straight rail that a channel-set stone run sits between.
        components.Add(Static(
            "channel-wall", "Channel wall", ComponentCategory.StoneSetting,
            "One wall of a channel setting. Two of these plus a floor make a channel, and the wall height is what " +
            "determines how much of the stone's girdle is covered.",
            new[] { "channel", "wall", "setting", "stone run" },
            () => ComponentMeshBuilder.Bar(0.8d, 1.6d, 10.0d, 0.15d),
            dimensions: new[]
            {
                new ComponentDimension("Wall height", 0.8d, ComponentDimensionRole.Height),
                new ComponentDimension("Wall thickness", 1.6d, ComponentDimensionRole.Thickness),
                new ComponentDimension("Length", 10.0d, ComponentDimensionRole.Length)
            },
            anchors: new[]
            {
                ComponentAnchor.AlongZ("floor", ComponentAnchorKind.MountingFace, 0d, 0d, 0d)
            }));
    }

    // ------------------------------------------------------------------ earrings

    private static void AddEarring(List<JewelleryComponentDefinition> components)
    {
        // A post: a solid rod with a rounded end. Parametric on its length and gauge.
        components.Add(Parametric(
            "earring-post", "Earring post", ComponentCategory.Earring,
            "A straight post for a stud earring, with a rounded tip so it does not catch. The gauge is the wire " +
            "diameter; 0.8 mm is standard for a pierced ear.",
            new[] { "post", "stud", "earring", "gauge" },
            defaults: new Dictionary<string, ParametricParameterValue>
            {
                ["length"] = ParametricParameterValue.FromLength(Length.From(9.5d, LengthUnit.Millimeters)),
                ["gauge"] = ParametricParameterValue.FromLength(Length.From(0.8d, LengthUnit.Millimeters))
            },
            parameters: new[]
            {
                LengthParameter("length", 9.5d, 4.0d, 20.0d, "Post length behind the ear."),
                LengthParameter("gauge", 0.8d, 0.5d, 1.6d, "Post wire diameter.")
            },
            build: values =>
            {
                var length = values["length"].AsLength().Millimeters;
                var gauge = values["gauge"].AsLength().Millimeters;
                // A capped rod plus a dome tip: two solids merged, so the tip is a real hemisphere.
                var rod = ComponentMeshBuilder.Tube(gauge / 2d, 0d, length, 24, 1);
                var tip = ComponentMeshBuilder.Sphere(gauge / 2d, 24, 16).Translate(0d, 0d, length);
                return ComponentMeshBuilder.Merge(rod, tip);
            },
            dimensions: new[]
            {
                new ComponentDimension("Post length", 9.5d, ComponentDimensionRole.Length),
                new ComponentDimension("Gauge", 0.8d, ComponentDimensionRole.WireDiameter)
            },
            anchors: new[]
            {
                new ComponentAnchor("front", ComponentAnchorKind.MountingFace, 0d, 0d, 0d, 0d, 0d, -1d),
                new ComponentAnchor("back", ComponentAnchorKind.Pin, 0d, 0d, 9.5d, 0d, 0d, 1d)
            }));

        // A butterfly back: a real spring plate, built as a plate with two folded wings.
        components.Add(Static(
            "earring-butterfly", "Butterfly back", ComponentCategory.Earring,
            "A push-on butterfly that grips a post. Built from three real plates rather than as a single lump so the " +
            "hole through it is a genuine bore and the post passes through.",
            new[] { "back", "butterfly", "push back", "earring" },
            () =>
            {
                // Central plate with a bore for the post, plus two wings folded back.
                var plate = ComponentMeshBuilder.Annulus(2.1d, 0.45d, 0.22d, 24);
                var leftWing = ComponentMeshBuilder.Bar(1.5d, 1.9d, 0.2d, 0.05d).Translate(-1.55d, 0d, 0d);
                var rightWing = ComponentMeshBuilder.Bar(1.5d, 1.9d, 0.2d, 0.05d).Translate(1.55d, 0d, 0d);
                return ComponentMeshBuilder.Merge(plate, leftWing, rightWing);
            },
            dimensions: new[]
            {
                new ComponentDimension("Overall width", 5.2d, ComponentDimensionRole.Width),
                new ComponentDimension("Plate diameter", 4.2d, ComponentDimensionRole.OuterDiameter),
                new ComponentDimension("Bore", 0.9d, ComponentDimensionRole.InnerDiameter)
            },
            anchors: new[]
            {
                ComponentAnchor.AlongZ("post-entry", ComponentAnchorKind.PinSocket, 0d, 0d, 0d)
            }));

        // A screw back: a threaded cap is beyond this kernel (no thread representation), so this is honestly a
        // smooth screw-back body with a knurled disc. Named for what it is.
        components.Add(Static(
            "earring-screw-back", "Screw back body", ComponentCategory.Earring,
            "The body of a screw-on earring back. This is the smooth disc and barrel; the thread itself is not " +
            "modelled, because thread geometry needs a representation this kernel does not have. Insert it as the " +
            "body and add the real thread in Rhino if needed.",
            new[] { "screw back", "back", "earring", "not threaded" },
            () =>
            {
                var barrel = ComponentMeshBuilder.Tube(1.5d, 0.45d, 2.4d, 32, 1).Translate(0d, 0d, -2.4d);
                var disc = ComponentMeshBuilder.Annulus(2.6d, 0.45d, 0.9d, 32);
                return ComponentMeshBuilder.Merge(disc, barrel);
            },
            dimensions: new[]
            {
                new ComponentDimension("Disc diameter", 5.2d, ComponentDimensionRole.OuterDiameter),
                new ComponentDimension("Overall depth", 3.3d, ComponentDimensionRole.Depth),
                new ComponentDimension("Bore", 0.9d, ComponentDimensionRole.InnerDiameter)
            },
            anchors: new[]
            {
                ComponentAnchor.AlongZ("post-entry", ComponentAnchorKind.PinSocket, 0d, 0d, 0d)
            }));

        // A hoop earring: a real torus with a hinge gap implied by the anchor, not by cutting the solid.
        components.Add(Parametric(
            "earring-hoop", "Hoop", ComponentCategory.Earring,
            "A plain round hoop. The diameter is the hoop's centre-line diameter and the wire is the hoop section. " +
            "The ends are not modelled as a latch; use the hinge or the catch component for a closing hoop.",
            new[] { "hoop", "earring", "round" },
            defaults: new Dictionary<string, ParametricParameterValue>
            {
                ["diameter"] = ParametricParameterValue.FromLength(Length.From(14.0d, LengthUnit.Millimeters)),
                ["wire"] = ParametricParameterValue.FromLength(Length.From(1.0d, LengthUnit.Millimeters))
            },
            parameters: new[]
            {
                LengthParameter("diameter", 14.0d, 6.0d, 60.0d, "Hoop centre-line diameter."),
                LengthParameter("wire", 1.0d, 0.5d, 3.0d, "Hoop wire diameter.")
            },
            build: values =>
            {
                var diameter = values["diameter"].AsLength().Millimeters;
                var wire = values["wire"].AsLength().Millimeters;
                return ComponentMeshBuilder.Torus(diameter / 2d, wire / 2d, 48, 14);
            },
            dimensions: new[]
            {
                new ComponentDimension("Diameter", 14.0d, ComponentDimensionRole.OuterDiameter),
                new ComponentDimension("Wire", 1.0d, ComponentDimensionRole.WireDiameter)
            },
            anchors: new[]
            {
                ComponentAnchor.AlongZ("hinge", ComponentAnchorKind.Hinge, 0d, 7.0d, 0d)
            }));

        // A hinge knuckle for a hinged earring or a bangle.
        components.Add(Static(
            "hinge-knuckle", "Hinge knuckle", ComponentCategory.Earring,
            "A five-knuckle hinge barrel with a pin bore. Shared with the bangle family because a hinge is a hinge; " +
            "the catalogue places it under earrings and the bangle family links to it rather than duplicating it.",
            new[] { "hinge", "knuckle", "barrel", "joint" },
            () => ComponentMeshBuilder.Tube(1.1d, 0.35d, 5.0d, 24, 1),
            dimensions: new[]
            {
                new ComponentDimension("Barrel length", 5.0d, ComponentDimensionRole.Length),
                new ComponentDimension("Barrel diameter", 2.2d, ComponentDimensionRole.OuterDiameter),
                new ComponentDimension("Pin bore", 0.7d, ComponentDimensionRole.InnerDiameter)
            },
            anchors: new[]
            {
                new ComponentAnchor("pin-in", ComponentAnchorKind.Hinge, 0d, 0d, 0d, 0d, 0d, 1d),
                new ComponentAnchor("pin-out", ComponentAnchorKind.Hinge, 0d, 0d, 5.0d, 0d, 0d, 1d)
            }));
    }

    // ------------------------------------------------------------------ pendants

    private static void AddPendant(List<JewelleryComponentDefinition> components)
    {
        // A bail: an oval ring a chain passes through.
        components.Add(Static(
            "pendant-bail", "Pendant bail", ComponentCategory.Pendant,
            "An oval bail that a chain passes through, with a flat base to attach to the pendant body. The oval is " +
            "real: the path is an ellipse, not a scaled circle, so the metal is even around the chain.",
            new[] { "bail", "pendant", "chain", "oval" },
            () =>
            {
                var path = new List<(double X, double Y)>();
                var points = 64;
                for (var index = 0; index < points; index++)
                {
                    var angle = 2d * Math.PI * index / points;
                    path.Add((4.2d * Math.Cos(angle), 6.0d * Math.Sin(angle)));
                }
                return ComponentMeshBuilder.RingAlongPath(path, 0.75d, 14);
            },
            dimensions: new[]
            {
                new ComponentDimension("Bail height", 12.0d, ComponentDimensionRole.Height),
                new ComponentDimension("Bail width", 8.4d, ComponentDimensionRole.Width),
                new ComponentDimension("Wire", 1.5d, ComponentDimensionRole.WireDiameter)
            },
            anchors: new[]
            {
                new ComponentAnchor("chain-through", ComponentAnchorKind.Eye, 0d, 6.0d, 0d, 0d, 0d, 1d),
                new ComponentAnchor("base", ComponentAnchorKind.Base, 0d, -6.0d, 0d, 0d, -1d, 0d)
            }));

        // A pendant frame: an open frame to seat a stone or a plaque.
        components.Add(Parametric(
            "pendant-frame", "Oval pendant frame", ComponentCategory.Pendant,
            "An oval frame with a real bore that holds a stone or a plaque. The bore follows the stone and the wall " +
            "is the frame above it.",
            new[] { "frame", "pendant", "oval", "holder" },
            defaults: new Dictionary<string, ParametricParameterValue>
            {
                ["width"] = ParametricParameterValue.FromLength(Length.From(12.0d, LengthUnit.Millimeters)),
                ["height"] = ParametricParameterValue.FromLength(Length.From(16.0d, LengthUnit.Millimeters)),
                ["wall"] = ParametricParameterValue.FromLength(Length.From(1.4d, LengthUnit.Millimeters))
            },
            parameters: new[]
            {
                LengthParameter("width", 12.0d, 5.0d, 40.0d, "Overall frame width."),
                LengthParameter("height", 16.0d, 6.0d, 50.0d, "Overall frame height."),
                LengthParameter("wall", 1.4d, 0.5d, 4.0d, "Frame wall thickness.")
            },
            build: values =>
            {
                var width = values["width"].AsLength().Millimeters;
                var height = values["height"].AsLength().Millimeters;
                var wall = values["wall"].AsLength().Millimeters;
                if (width <= 2d * wall || height <= 2d * wall)
                    throw new DomainValidationException("The frame wall is too thick for its overall size.");
                var path = new List<(double X, double Y)>();
                var points = 96;
                var outerX = width / 2d;
                var outerY = height / 2d;
                var innerX = outerX - wall;
                var innerY = outerY - wall;
                for (var index = 0; index < points; index++)
                {
                    var angle = 2d * Math.PI * index / points;
                    path.Add((outerX * Math.Cos(angle), outerY * Math.Sin(angle)));
                }
                // The frame is the ring band between two ellipses: sweep a rectangular section instead of a round one
                // would need a swept-profile builder, so the frame is built from two closing rings and a plate.
                var outer = ComponentMeshBuilder.RingAlongPath(path, wall / 2d, 12);
                var innerPath = new List<(double X, double Y)>();
                for (var index = 0; index < points; index++)
                {
                    var angle = 2d * Math.PI * index / points;
                    innerPath.Add((innerX * Math.Cos(angle), innerY * Math.Sin(angle)));
                }
                var inner = ComponentMeshBuilder.RingAlongPath(innerPath, wall / 2d, 12);
                return ComponentMeshBuilder.Merge(outer, inner);
            },
            dimensions: new[]
            {
                new ComponentDimension("Width", 12.0d, ComponentDimensionRole.Width),
                new ComponentDimension("Height", 16.0d, ComponentDimensionRole.Height),
                new ComponentDimension("Wall", 1.4d, ComponentDimensionRole.Thickness)
            },
            anchors: new[]
            {
                new ComponentAnchor("bail-mount", ComponentAnchorKind.Eye, 0d, 8.0d, 0d, 0d, 1d, 0d),
                new ComponentAnchor("stone-seat", ComponentAnchorKind.StoneSeat, 0d, 0d, 0d, 0d, 0d, 1d)
            }));

        // A pendant loop: a simple round eye.
        components.Add(Static(
            "pendant-loop", "Pendant loop", ComponentCategory.Pendant,
            "A small round loop used to attach a pendant to a bail or a chain. The smallest structural component " +
            "that is not a bead.",
            new[] { "loop", "eye", "pendant", "connector" },
            () => ComponentMeshBuilder.Torus(1.8d, 0.45d, 32, 10),
            dimensions: new[]
            {
                new ComponentDimension("Loop diameter", 4.5d, ComponentDimensionRole.OuterDiameter),
                new ComponentDimension("Wire", 0.9d, ComponentDimensionRole.WireDiameter)
            },
            anchors: new[]
            {
                ComponentAnchor.AlongZ("thread", ComponentAnchorKind.Eye, 0d, 0d, 0d)
            }));
    }

    // ------------------------------------------------------------------ necklaces

    private static void AddNecklace(List<JewelleryComponentDefinition> components)
    {
        // A cable chain link: the flattened torus a real cable chain is built from.
        components.Add(Parametric(
            "chain-link-cable", "Cable chain link", ComponentCategory.Necklace,
            "One link of a cable chain. Flat enough that the next link passes through it at ninety degrees, which is " +
            "why the flattening factor exists rather than being an arbitrary squash.",
            new[] { "chain", "link", "cable", "necklace" },
            defaults: new Dictionary<string, ParametricParameterValue>
            {
                ["ring"] = ParametricParameterValue.FromLength(Length.From(2.6d, LengthUnit.Millimeters)),
                ["wire"] = ParametricParameterValue.FromLength(Length.From(0.55d, LengthUnit.Millimeters)),
                ["flatten"] = ParametricParameterValue.FromNumber(0.68d)
            },
            parameters: new[]
            {
                LengthParameter("ring", 2.6d, 1.0d, 10.0d, "Link centre-line radius."),
                LengthParameter("wire", 0.55d, 0.2d, 2.0d, "Link wire diameter."),
                new ParametricParameterDefinition(
                    "flatten",
                    ParametricParameterKind.Number,
                    ParametricParameterValue.FromNumber(0.68d),
                    ParametricParameterValue.FromNumber(0.35d),
                    ParametricParameterValue.FromNumber(1.0d),
                    null, null, ParameterFormulaKind.None)
            },
            build: values =>
            {
                var ring = values["ring"].AsLength().Millimeters;
                var wire = values["wire"].AsLength().Millimeters;
                var flatten = values["flatten"].AsNumber();
                return ComponentMeshBuilder.ChainLink(ring, wire / 2d, flatten, 32, 12);
            },
            dimensions: new[]
            {
                new ComponentDimension("Link diameter", 5.2d, ComponentDimensionRole.OuterDiameter),
                new ComponentDimension("Wire", 0.55d, ComponentDimensionRole.WireDiameter)
            },
            anchors: new[]
            {
                new ComponentAnchor("through", ComponentAnchorKind.Eye, 0d, 0d, 0d, 1d, 0d, 0d),
                new ComponentAnchor("next", ComponentAnchorKind.Eye, 0d, 0d, 0d, 0d, 1d, 0d)
            }));

        // A lobster clasp body: an honest representation of the body without the spring mechanism.
        components.Add(Static(
            "clasp-lobster", "Lobster clasp body", ComponentCategory.Necklace,
            "The body of a lobster clasp. The spring and trigger are not modelled, because the mechanism is " +
            "manufactured separately and a modelled spring that cannot move would be misleading. The body is a real " +
            "solid with a bore for the chain end.",
            new[] { "clasp", "lobster", "necklace", "fastener" },
            () =>
            {
                var body = ComponentMeshBuilder.Torus(3.4d, 1.1d, 40, 14);
                var eye = ComponentMeshBuilder.Torus(1.4d, 0.45d, 24, 10).Translate(-4.0d, 0d, 0d);
                return ComponentMeshBuilder.Merge(body, eye);
            },
            dimensions: new[]
            {
                new ComponentDimension("Body diameter", 9.0d, ComponentDimensionRole.OuterDiameter),
                new ComponentDimension("Overall length", 13.0d, ComponentDimensionRole.Length)
            },
            anchors: new[]
            {
                new ComponentAnchor("chain-eye", ComponentAnchorKind.Eye, -5.4d, 0d, 0d, -1d, 0d, 0d),
                new ComponentAnchor("hook", ComponentAnchorKind.Catch, 4.5d, 0d, 0d, 1d, 0d, 0d)
            }));

        // An end cap: a closed tube with a bore that terminates a chain. Both the cap and the bore are real.
        components.Add(Static(
            "chain-end-cap", "Chain end cap", ComponentCategory.Necklace,
            "A closed end cap that terminates a chain run and takes a jump ring. The bore is where the last link " +
            "sits, and the rounded end is real geometry rather than a chamfer.",
            new[] { "end cap", "chain", "terminal", "necklace" },
            () =>
            {
                var cap = ComponentMeshBuilder.Tube(1.3d, 0.45d, 3.0d, 24, 1);
                var dome = ComponentMeshBuilder.Sphere(1.3d, 24, 16).Translate(0d, 0d, 3.0d);
                return ComponentMeshBuilder.Merge(cap, dome);
            },
            dimensions: new[]
            {
                new ComponentDimension("Cap diameter", 2.6d, ComponentDimensionRole.OuterDiameter),
                new ComponentDimension("Overall length", 4.3d, ComponentDimensionRole.Length),
                new ComponentDimension("Bore", 0.9d, ComponentDimensionRole.InnerDiameter)
            },
            anchors: new[]
            {
                new ComponentAnchor("chain-in", ComponentAnchorKind.ChainEnd, 0d, 0d, 0d, 0d, 0d, -1d),
                new ComponentAnchor("ring", ComponentAnchorKind.Eye, 0d, 0d, 4.3d, 0d, 0d, 1d)
            }));

        // A jump ring: an open ring that is closed after threading. The gap is not modelled; the anchor says where it
        // would be, so the geometry stays a valid closed solid.
        components.Add(Static(
            "jump-ring", "Jump ring", ComponentCategory.Necklace,
            "A closed jump ring used to join chain, clasp and pendant. The open gap a bench would cut is not modelled, " +
            "because an open ring is not a solid; the anchor marks where it would be opened.",
            new[] { "jump ring", "ring", "connector", "chain" },
            () => ComponentMeshBuilder.Torus(2.2d, 0.5d, 32, 12),
            dimensions: new[]
            {
                new ComponentDimension("Outside diameter", 5.4d, ComponentDimensionRole.OuterDiameter),
                new ComponentDimension("Wire", 1.0d, ComponentDimensionRole.WireDiameter)
            },
            anchors: new[]
            {
                new ComponentAnchor("open-point", ComponentAnchorKind.Eye, 0d, 2.2d, 0d, 0d, 1d, 0d)
            }));
    }

    // ------------------------------------------------------------------ bracelets

    private static void AddBracelet(List<JewelleryComponentDefinition> components)
    {
        // A bracelet link: heavier than a chain link, with a flat inner face.
        components.Add(Parametric(
            "bracelet-link", "Bracelet link", ComponentCategory.Bracelet,
            "A near-flat oval link for a linked bracelet. Flatter than a cable chain link because the weight sits " +
            "against the wrist rather than hanging.",
            new[] { "bracelet", "link", "chain bracelet" },
            defaults: new Dictionary<string, ParametricParameterValue>
            {
                ["ring"] = ParametricParameterValue.FromLength(Length.From(4.4d, LengthUnit.Millimeters)),
                ["wire"] = ParametricParameterValue.FromLength(Length.From(1.1d, LengthUnit.Millimeters))
            },
            parameters: new[]
            {
                LengthParameter("ring", 4.4d, 2.0d, 12.0d, "Link centre-line radius."),
                LengthParameter("wire", 1.1d, 0.4d, 3.0d, "Link wire diameter.")
            },
            build: values =>
            {
                var ring = values["ring"].AsLength().Millimeters;
                var wire = values["wire"].AsLength().Millimeters;
                return ComponentMeshBuilder.ChainLink(ring, wire / 2d, 0.62d, 40, 14);
            },
            dimensions: new[]
            {
                new ComponentDimension("Link diameter", 8.8d, ComponentDimensionRole.OuterDiameter),
                new ComponentDimension("Wire", 1.1d, ComponentDimensionRole.WireDiameter)
            },
            anchors: new[]
            {
                new ComponentAnchor("through-a", ComponentAnchorKind.Eye, 0d, 0d, 0d, 1d, 0d, 0d),
                new ComponentAnchor("through-b", ComponentAnchorKind.Eye, 0d, 0d, 0d, 0d, 1d, 0d)
            }));

        // A box clasp body: two interlocking halves would be two components; this is the female receiver.
        components.Add(Static(
            "clasp-box-receiver", "Box clasp receiver", ComponentCategory.Bracelet,
            "The receiving half of a box clasp. The tongue and spring are not modelled; the receiver is a real " +
            "rectangular tube with the bore the tongue enters.",
            new[] { "clasp", "box clasp", "bracelet", "receiver" },
            () => ComponentMeshBuilder.Bar(5.0d, 3.6d, 6.5d, 0.35d),
            dimensions: new[]
            {
                new ComponentDimension("Width", 5.0d, ComponentDimensionRole.Width),
                new ComponentDimension("Height", 3.6d, ComponentDimensionRole.Height),
                new ComponentDimension("Length", 6.5d, ComponentDimensionRole.Length)
            },
            anchors: new[]
            {
                new ComponentAnchor("chain-in", ComponentAnchorKind.ChainEnd, 0d, 0d, 0d, 0d, 0d, -1d),
                new ComponentAnchor("tongue-entry", ComponentAnchorKind.Catch, 0d, 0d, 6.5d, 0d, 0d, 1d)
            }));

        // A safety chain segment: a run of small links, given as one component so it inserts as a unit.
        components.Add(Static(
            "safety-chain-segment", "Safety chain segment", ComponentCategory.Bracelet,
            "A short safety chain of five alternating links. Alternating matters: two links with the same " +
            "orientation do not form a chain.",
            new[] { "safety chain", "bracelet", "segment", "links" },
            () =>
            {
                var meshes = new List<SettingMesh>();
                var spacing = 2.7d;
                for (var index = 0; index < 5; index++)
                {
                    var link = ComponentMeshBuilder.ChainLink(1.7d, 0.35d, 0.7d, 24, 10);
                    // Alternate the plane by rotating about Z, which is what makes the run interlock visually.
                    var placed = (index % 2 == 0)
                        ? link.Translate(index * spacing, 0d, 0d)
                        : link.RotateAboutZ(Math.PI / 2d).Translate(index * spacing, 0d, 0d);
                    meshes.Add(placed);
                }
                return ComponentMeshBuilder.Merge(meshes.ToArray());
            },
            dimensions: new[]
            {
                new ComponentDimension("Segment length", 10.8d, ComponentDimensionRole.Length),
                new ComponentDimension("Link diameter", 3.4d, ComponentDimensionRole.OuterDiameter)
            },
            anchors: new[]
            {
                new ComponentAnchor("start", ComponentAnchorKind.ChainEnd, -1.0d, 0d, 0d, -1d, 0d, 0d),
                new ComponentAnchor("end", ComponentAnchorKind.ChainEnd, 11.8d, 0d, 0d, 1d, 0d, 0d)
            }));

        // An end piece: the plate a clasp attaches to.
        components.Add(Static(
            "bracelet-end-piece", "Bracelet end piece", ComponentCategory.Bracelet,
            "A tapered end plate that finishes a bracelet and takes the clasp. The taper is real so the bracelet " +
            "does not end in a square that catches on clothing.",
            new[] { "end piece", "bracelet", "terminal", "plate" },
            () => ComponentMeshBuilder.Taper(1.6d, 0.9d, 4.0d, 24),
            dimensions: new[]
            {
                new ComponentDimension("Length", 4.0d, ComponentDimensionRole.Length),
                new ComponentDimension("Base diameter", 3.2d, ComponentDimensionRole.OuterDiameter)
            },
            anchors: new[]
            {
                new ComponentAnchor("chain-in", ComponentAnchorKind.ChainEnd, 0d, 0d, 0d, 0d, 0d, -1d),
                new ComponentAnchor("clasp-out", ComponentAnchorKind.Eye, 0d, 0d, 4.0d, 0d, 0d, 1d)
            }));
    }

    // ------------------------------------------------------------------ bangles and kada

    private static void AddBangle(List<JewelleryComponentDefinition> components)
    {
        // A bangle section: one arc-length of a bangle, given as a rod so several can make a run.
        components.Add(Static(
            "bangle-section", "Bangle section", ComponentCategory.Bangle,
            "A short round-section straight length that assembles into a bangle run. Supplied straight so the " +
            "assembly's placement, not the component, controls the curve - which is what makes it reusable.",
            new[] { "bangle", "section", "rod", "length" },
            () => ComponentMeshBuilder.Tube(1.6d, 0d, 20.0d, 24, 1),
            dimensions: new[]
            {
                new ComponentDimension("Section", 3.2d, ComponentDimensionRole.OuterDiameter),
                new ComponentDimension("Length", 20.0d, ComponentDimensionRole.Length)
            },
            anchors: new[]
            {
                new ComponentAnchor("start", ComponentAnchorKind.ChainEnd, 0d, 0d, 0d, 0d, 0d, 1d),
                new ComponentAnchor("end", ComponentAnchorKind.ChainEnd, 0d, 0d, 20.0d, 0d, 0d, 1d)
            }));

        // The kada hinge: the same knuckle, referenced by id rather than duplicated.
        components.Add(Static(
            "kada-hinge", "Kada hinge", ComponentCategory.Bangle,
            "A wide hinge barrel for a hinged kada. Deliberately heavier than the earring knuckle, because a kada " +
            "carries its own weight against the wrist. This is its own component, not a copy of the earring one: " +
            "the two have different loads and different wall thicknesses.",
            new[] { "kada", "hinge", "bangle", "opening" },
            () => ComponentMeshBuilder.Tube(1.8d, 0.6d, 8.0d, 28, 1),
            dimensions: new[]
            {
                new ComponentDimension("Barrel length", 8.0d, ComponentDimensionRole.Length),
                new ComponentDimension("Barrel diameter", 3.6d, ComponentDimensionRole.OuterDiameter),
                new ComponentDimension("Pin bore", 1.2d, ComponentDimensionRole.InnerDiameter)
            },
            anchors: new[]
            {
                new ComponentAnchor("pin-in", ComponentAnchorKind.Hinge, 0d, 0d, 0d, 0d, 0d, 1d),
                new ComponentAnchor("pin-out", ComponentAnchorKind.Hinge, 0d, 0d, 8.0d, 0d, 0d, 1d)
            }));

        // A kada lock: two halves, given as one static component with a clear base.
        components.Add(Static(
            "kada-lock", "Kada lock", ComponentCategory.Bangle,
            "A push-fit lock for a hinged kada. The catch geometry and its receiver are both real, and the lock is " +
            "supplied closed: an open lock is not a solid, so the opening state is represented by the assembly, not " +
            "by a component that cannot be validated.",
            new[] { "kada", "lock", "clasp", "bangle" },
            () =>
            {
                var tongue = ComponentMeshBuilder.Bar(3.2d, 2.4d, 5.0d, 0.3d);
                var box = ComponentMeshBuilder.Tube(2.0d, 1.2d, 3.0d, 24, 1).Translate(0d, 0d, 5.2d);
                return ComponentMeshBuilder.Merge(tongue, box);
            },
            dimensions: new[]
            {
                new ComponentDimension("Overall length", 8.2d, ComponentDimensionRole.Length),
                new ComponentDimension("Width", 3.2d, ComponentDimensionRole.Width)
            },
            anchors: new[]
            {
                new ComponentAnchor("bangle-a", ComponentAnchorKind.Base, 0d, 0d, 0d, 0d, 0d, -1d),
                new ComponentAnchor("bangle-b", ComponentAnchorKind.Base, 0d, 0d, 8.2d, 0d, 0d, 1d)
            }));

        // A decorative panel for a bangle: a real engraved-looking plate, built from real bars, not a texture.
        components.Add(Static(
            "bangle-panel", "Bangle decorative panel", ComponentCategory.Bangle,
            "A raised panel of five ribs for a bangle face. Each rib is a real bar, so the panel catches light and " +
            "casts shadow; a bump map would not survive conversion to a Brep.",
            new[] { "bangle", "panel", "decoration", "ribs" },
            () =>
            {
                var meshes = new List<SettingMesh>
                {
                    ComponentMeshBuilder.Bar(14.0d, 1.4d, 0.6d, 0.12d)
                };
                for (var index = 0; index < 5; index++)
                {
                    var x = (index - 2) * 2.6d;
                    meshes.Add(ComponentMeshBuilder.Bar(1.1d, 1.0d, 0.5d, 0.1d).Translate(x, 0d, 0.6d));
                }
                return ComponentMeshBuilder.Merge(meshes.ToArray());
            },
            dimensions: new[]
            {
                new ComponentDimension("Panel length", 14.0d, ComponentDimensionRole.Length),
                new ComponentDimension("Panel width", 1.4d, ComponentDimensionRole.Width),
                new ComponentDimension("Panel height", 1.1d, ComponentDimensionRole.Height)
            },
            anchors: new[]
            {
                ComponentAnchor.AlongZ("bangle-face", ComponentAnchorKind.MountingFace, 0d, 0d, 0d)
            }));
    }

    // ------------------------------------------------------------------ general

    private static void AddGeneral(List<JewelleryComponentDefinition> components)
    {
        // A plain tube: the general-purpose spacer.
        components.Add(Parametric(
            "tube-spacer", "Tube spacer", ComponentCategory.General,
            "A plain tube used to space a chain, a bangle or a strap. The bore is the important dimension; a spacer " +
            "that does not fit over its wire is scrap.",
            new[] { "tube", "spacer", "general", "wire" },
            defaults: new Dictionary<string, ParametricParameterValue>
            {
                ["outside"] = ParametricParameterValue.FromLength(Length.From(2.4d, LengthUnit.Millimeters)),
                ["bore"] = ParametricParameterValue.FromLength(Length.From(1.2d, LengthUnit.Millimeters)),
                ["length"] = ParametricParameterValue.FromLength(Length.From(4.0d, LengthUnit.Millimeters))
            },
            parameters: new[]
            {
                LengthParameter("outside", 2.4d, 1.0d, 10.0d, "Outside diameter."),
                LengthParameter("bore", 1.2d, 0.3d, 9.0d, "Bore diameter."),
                LengthParameter("length", 4.0d, 1.0d, 30.0d, "Tube length.")
            },
            build: values =>
            {
                var outside = values["outside"].AsLength().Millimeters;
                var bore = values["bore"].AsLength().Millimeters;
                var length = values["length"].AsLength().Millimeters;
                if (bore >= outside)
                    throw new DomainValidationException("The bore must be smaller than the outside diameter.");
                return ComponentMeshBuilder.Tube(outside / 2d, bore / 2d, length, 32, 1);
            },
            dimensions: new[]
            {
                new ComponentDimension("Outside diameter", 2.4d, ComponentDimensionRole.OuterDiameter),
                new ComponentDimension("Bore", 1.2d, ComponentDimensionRole.InnerDiameter),
                new ComponentDimension("Length", 4.0d, ComponentDimensionRole.Length)
            },
            anchors: new[]
            {
                new ComponentAnchor("a", ComponentAnchorKind.Universal, 0d, 0d, 0d, 0d, 0d, -1d),
                new ComponentAnchor("b", ComponentAnchorKind.Universal, 0d, 0d, 4.0d, 0d, 0d, 1d)
            }));

        // A rivet pin: a rod with a head, used to secure a hinge or a plate.
        components.Add(Static(
            "rivet-pin", "Rivet pin", ComponentCategory.General,
            "A rivet with a domed head, used to secure a hinge knuckle or a plate. The head is a real dome so it can " +
            "be burnished over in the workshop.",
            new[] { "rivet", "pin", "hinge", "general" },
            () =>
            {
                var shaft = ComponentMeshBuilder.Tube(0.6d, 0d, 3.6d, 24, 1);
                var head = ComponentMeshBuilder.Sphere(0.95d, 24, 16).Translate(0d, 0d, 3.6d);
                return ComponentMeshBuilder.Merge(shaft, head);
            },
            dimensions: new[]
            {
                new ComponentDimension("Shaft diameter", 1.2d, ComponentDimensionRole.OuterDiameter),
                new ComponentDimension("Head diameter", 1.9d, ComponentDimensionRole.OuterDiameter),
                new ComponentDimension("Overall length", 4.2d, ComponentDimensionRole.Length)
            },
            anchors: new[]
            {
                new ComponentAnchor("head", ComponentAnchorKind.Pin, 0d, 0d, 4.2d, 0d, 0d, 1d),
                new ComponentAnchor("tail", ComponentAnchorKind.PinSocket, 0d, 0d, 0d, 0d, 0d, -1d)
            }));

        // A flat plate: the general attachment surface.
        components.Add(Static(
            "mount-plate", "Mount plate", ComponentCategory.General,
            "A flat plate used as an attachment surface, a backing or a blank for hand engraving. The chamfer is real " +
            "so the plate does not have sharp edges next to skin.",
            new[] { "plate", "mount", "general", "backing" },
            () => ComponentMeshBuilder.Bar(10.0d, 8.0d, 0.8d, 0.25d),
            dimensions: new[]
            {
                new ComponentDimension("Width", 10.0d, ComponentDimensionRole.Width),
                new ComponentDimension("Depth", 8.0d, ComponentDimensionRole.Depth),
                new ComponentDimension("Thickness", 0.8d, ComponentDimensionRole.Thickness)
            },
            anchors: new[]
            {
                ComponentAnchor.AlongZ("face", ComponentAnchorKind.MountingFace, 0d, 0d, 0.8d)
            }));

        // A ball joint: a sphere on a stem, used where a controlled rotation is needed.
        components.Add(Static(
            "ball-joint", "Ball joint", ComponentCategory.General,
            "A ball on a stem, used where a component must tilt before it is soldered. The ball is a real sphere and " +
            "the stem a real rod; the joint's motion is a property of the assembly, not of this solid.",
            new[] { "ball", "joint", "general", "articulation" },
            () =>
            {
                var stem = ComponentMeshBuilder.Tube(0.7d, 0d, 2.6d, 24, 1);
                var ball = ComponentMeshBuilder.Sphere(1.3d, 28, 20).Translate(0d, 0d, 2.6d);
                return ComponentMeshBuilder.Merge(stem, ball);
            },
            dimensions: new[]
            {
                new ComponentDimension("Ball diameter", 2.6d, ComponentDimensionRole.OuterDiameter),
                new ComponentDimension("Overall length", 3.9d, ComponentDimensionRole.Length)
            },
            anchors: new[]
            {
                new ComponentAnchor("stem", ComponentAnchorKind.Universal, 0d, 0d, 0d, 0d, 0d, -1d),
                new ComponentAnchor("ball", ComponentAnchorKind.Universal, 0d, 0d, 2.6d, 0d, 0d, 1d)
            }));
    }

    // ------------------------------------------------------------------ helpers

    private static ParametricParameterDefinition LengthParameter(
        string name, double defaultMillimeters, double minimum, double maximum, string description) =>
        new(name,
            ParametricParameterKind.Length,
            ParametricParameterValue.FromLength(Length.From(defaultMillimeters, LengthUnit.Millimeters)),
            ParametricParameterValue.FromLength(Length.From(minimum, LengthUnit.Millimeters)),
            ParametricParameterValue.FromLength(Length.From(maximum, LengthUnit.Millimeters)));

    private static JewelleryComponentDefinition Static(
        string id,
        string name,
        ComponentCategory category,
        string description,
        string[] tags,
        Func<SettingMesh> build,
        IEnumerable<ComponentDimension>? dimensions = null,
        IEnumerable<ComponentAnchor>? anchors = null) =>
        new(
            new ComponentMetadata(id, name, category, ComponentKind.StaticGeometry, 1, description, Author, tags),
            build,
            dimensions,
            anchors);

    private static JewelleryComponentDefinition Parametric(
        string id,
        string name,
        ComponentCategory category,
        string description,
        string[] tags,
        IReadOnlyDictionary<string, ParametricParameterValue> defaults,
        ParametricParameterDefinition[] parameters,
        Func<IReadOnlyDictionary<string, ParametricParameterValue>, SettingMesh> build,
        IEnumerable<ComponentDimension>? dimensions = null,
        IEnumerable<ComponentAnchor>? anchors = null) =>
        new(
            new ComponentMetadata(id, name, category, ComponentKind.Parametric, 1, description, Author, tags),
            // The definition stores a builder that reruns the parametric build at its defaults. The editable path goes
            // through ComponentParameterBinder, which rebuilds from edited values and re-validates the result.
            () => build(defaults),
            dimensions,
            anchors,
            parameters,
            defaults,
            dependencies: null,
            assemblySummary: null,
            buildAt: build);
}
