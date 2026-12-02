using System.Text.Json;
using System.Text.Json.Serialization;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Infrastructure.Files;

/// <summary>
/// Local JSON file store for the ring design template library. The file is bounded, written atomically
/// (temporary file + replace), and every entry is validated on load: corrupted entries are reported
/// as diagnostics and skipped instead of failing the whole library. Exports never contain user secrets.
/// </summary>
public sealed class JsonFileRingDesignTemplateStore : IRingDesignTemplateStore
{
    public const int CurrentSchemaVersion = 1;
    private const long MaximumFileBytes = 8L * 1024 * 1024;
    private const int MaximumTemplates = 2_000;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        MaxDepth = 16,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private readonly string _path;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public JsonFileRingDesignTemplateStore(string path) =>
        _path = string.IsNullOrWhiteSpace(path)
            ? throw new ArgumentException("Template library path is required.", nameof(path))
            : Path.GetFullPath(path);

    public IReadOnlyList<RingDesignTemplate> LoadAll(out IReadOnlyList<string> loadDiagnostics)
    {
        _gate.Wait();
        try
        {
            loadDiagnostics = LoadCore();
            return _lastLoad;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void SaveAll(IReadOnlyList<RingDesignTemplate> templates)
    {
        if (templates is null) throw new ArgumentNullException(nameof(templates));
        if (templates.Count > MaximumTemplates)
            throw new InvalidOperationException($"The ring design library is capped at {MaximumTemplates} templates.");

        _gate.Wait();
        try
        {
            var document = new TemplateFileDto
            {
                SchemaVersion = CurrentSchemaVersion,
                Templates = templates.Select(ToDto).ToArray()
            };
            var directory = Path.GetDirectoryName(_path)!;
            Directory.CreateDirectory(directory);
            var temporary = _path + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.WriteThrough))
                {
                    JsonSerializer.Serialize(stream, document, JsonOptions);
                    stream.Flush(flushToDisk: true);
                }
                File.Move(temporary, _path, overwrite: true);
            }
            finally
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); } catch (IOException) { /* best effort */ }
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private List<RingDesignTemplate> _lastLoad = new(); // valid after LoadCore runs

    private IReadOnlyList<string> LoadCore()
    {
        var diagnostics = new List<string>();
        _lastLoad = new List<RingDesignTemplate>();
        if (!File.Exists(_path)) return diagnostics;

        var info = new FileInfo(_path);
        if (info.Length > MaximumFileBytes)
        {
            diagnostics.Add("ring-templates.library_too_large: The template library file exceeds the 8 MB safety limit and was not loaded.");
            return diagnostics;
        }

        TemplateFileDto? document;
        try
        {
            if (info.Length < 1)
            {
                diagnostics.Add("ring-templates.empty_file: The template library file is empty and was ignored.");
                return diagnostics;
            }
            using var stream = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.SequentialScan);
            document = JsonSerializer.Deserialize<TemplateFileDto>(stream, JsonOptions);
        }
        catch (JsonException exception)
        {
            PreserveCorruptFile();
            diagnostics.Add($"ring-templates.corrupt_file: The template library file was not valid JSON and was moved aside ({exception.Message}).");
            return diagnostics;
        }

        if (document is null)
        {
            diagnostics.Add("ring-templates.empty_document: The template library file did not contain a document.");
            return diagnostics;
        }
        if (document.SchemaVersion != CurrentSchemaVersion)
        {
            diagnostics.Add(document.SchemaVersion > CurrentSchemaVersion
                ? "ring-templates.newer_version: The template library was written by a newer application version and was not loaded."
                : "ring-templates.unsupported_version: The template library schema version is unsupported.");
            return diagnostics;
        }

        var loaded = new List<RingDesignTemplate>(Math.Min(document.Templates?.Length ?? 0, MaximumTemplates));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var entries = document.Templates ?? Array.Empty<TemplateEntryDto>();
        for (var index = 0; index < entries.Length && loaded.Count < MaximumTemplates; index++)
        {
            var entry = entries[index];
            try
            {
                if (entry is null)
                    throw new DomainValidationException("A template entry is missing.", nameof(entry));
                if (!Guid.TryParse(entry.TemplateId, out _))
                    throw new DomainValidationException("A template identifier is not a GUID.", nameof(entry.TemplateId));
                if (!seen.Add(entry.TemplateId))
                    throw new DomainValidationException("A template identifier appears twice in the library.", nameof(entry.TemplateId));
                var template = RingDesignTemplate.Import(
                    entry.TemplateId!,
                    entry.Name!,
                    entry.Category!,
                    entry.Version,
                    entry.CreatedUtc,
                    entry.UpdatedUtc,
                    entry.PreviewNote,
                    ToDomainParameters(entry.Parameters));
                var templateValidation = template.Validate(ModellingPrecision.DefaultFor(LengthUnit.Millimeters));
                if (!templateValidation.IsValid)
                    throw new DomainValidationException(
                        "A template entry failed validation (" + (templateValidation.Errors.FirstOrDefault()?.Code ?? "unknown") + ").",
                        nameof(entry));
                loaded.Add(template);
            }
            catch (Exception exception) when (exception is DomainValidationException or ArgumentException or InvalidOperationException or JsonException)
            {
                diagnostics.Add($"ring-templates.entry_skipped: Template entry {index + 1} was skipped ({exception.Message}).");
            }
        }
        if (entries.Length > MaximumTemplates)
            diagnostics.Add($"ring-templates.library_capped: Only the first {MaximumTemplates} templates were loaded.");

        _lastLoad = loaded;
        return diagnostics;
    }

    private void PreserveCorruptFile()
    {
        try
        {
            var backup = _path + ".corrupt-" + DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmssfff", System.Globalization.CultureInfo.InvariantCulture);
            File.Move(_path, backup, overwrite: false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            /* The library still loads empty; availability beats tidiness. */
        }
    }

    // ---------- domain <-> wire ----------

    private static TemplateEntryDto ToDto(RingDesignTemplate template) =>
        new()
        {
            TemplateId = template.TemplateId,
            Name = template.Name,
            Category = template.Category,
            Version = template.Version,
            CreatedUtc = template.CreatedUtc,
            UpdatedUtc = template.UpdatedUtc,
            PreviewNote = template.PreviewNote,
            Parameters = ToWireParameters(template.Parameters)
        };

    private static RhinoRingDesignParameters ToWireParameters(RingDesignParameters parameters) =>
        new(
            ToWireStyle(parameters.Style),
            parameters.InnerDiameter.Millimeters,
            RhinoLengthUnit.Millimeters,
            ToWireShank(parameters.Shank),
            ToWireShoulder(parameters.Shoulders),
            ToWireHead(parameters.Head),
            ToWireArrangement(parameters.Stones),
            parameters.Material,
            parameters.DisplayName,
            parameters.ParameterVersion);

    private static RhinoRingShankParameters ToWireShank(RingShankParameters shank)
    {
        var profile = shank.CustomProfile;
        return new RhinoRingShankParameters(
            ToWireShankKind(shank.Kind),
            shank.Width.Millimeters,
            shank.Thickness.Millimeters,
            RhinoLengthUnit.Millimeters,
            shank.TaperRatio,
            shank.SplitDistance.Millimeters,
            shank.TwistDegrees,
            shank.CurvatureRatio,
            shank.Symmetric,
            profile?.ProfileId,
            profile is null ? RhinoJewelleryProfileKind.Rectangular : ToWireProfileKind(profile.Kind),
            profile?.CustomVertices.Select(vertex => new RhinoProfileVertex(vertex.RadialFraction, vertex.AxialFraction)).ToArray());
    }

    private static RhinoRingShoulderParameters ToWireShoulder(RingShoulderParameters shoulders) =>
        new(
            ToWireShoulderKind(shoulders.Kind),
            shoulders.Width.Millimeters,
            shoulders.Height.Millimeters,
            shoulders.Thickness.Millimeters,
            shoulders.HeadHeight.Millimeters,
            RhinoLengthUnit.Millimeters,
            shoulders.HeadPosition,
            ToWireSide(shoulders.Side),
            shoulders.Symmetric);

    private static RhinoRingHeadParameters ToWireHead(RingHeadParameters head) =>
        new(
            ToWireHeadKind(head.Kind),
            head.HeightAboveShank.Millimeters,
            RhinoLengthUnit.Millimeters,
            head.ProngCount == 0 ? 4 : head.ProngCount,
            head.BezelWallThickness.Millimeters);

    private static RhinoStoneArrangementParameters ToWireArrangement(StoneArrangementParameters stones) =>
        new(
            ToWireArrangementKind(stones.Kind),
            ToWireGemstone(stones.CenterStone),
            ToWireGemstone(stones.SideStone),
            ToWireGemstone(stones.HaloStone),
            stones.HaloCount,
            stones.Spacing.Millimeters,
            stones.Clearance.Millimeters,
            stones.HeightAboveSeat.Millimeters,
            stones.ArcDegrees,
            stones.RowCount);

    private static RhinoGemstoneParameters? ToWireGemstone(GemstoneParameters? stone) =>
        stone is null
            ? null
            : new RhinoGemstoneParameters(
                ToWireCutKind(stone.Cut),
                stone.Diameter.Millimeters,
                stone.Width.Millimeters,
                stone.Height.Millimeters,
                stone.RotationDegrees);

    private static RingDesignParameters ToDomainParameters(RhinoRingDesignParameters? wire)
    {
        if (wire is null)
            throw new DomainValidationException("A template entry is missing its ring design parameters.", nameof(wire));
        var unit = FromWireUnit(wire.Unit);
        var innerDiameter = Length.From(wire.InnerDiameter, unit);
        return new RingDesignParameters(
            FromWireStyle(wire.Style),
            innerDiameter,
            ToDomainShank(wire.Shank),
            ToDomainShoulder(wire.Shoulders),
            ToDomainHead(wire.Head),
            ToDomainArrangement(wire.Stones, wire.Unit),
            wire.Material,
            wire.DisplayName,
            wire.ParameterVersion);
    }

    private static RingShankParameters ToDomainShank(RhinoRingShankParameters? shank)
    {
        if (shank is null)
            throw new DomainValidationException("A template entry is missing its shank parameters.", nameof(shank));
        var unit = FromWireUnit(shank.Unit);
        var profile = shank.CustomProfileId is null ? null : new JewelleryProfileDefinition(
            shank.CustomProfileId,
            FromWireProfileKind(shank.CustomProfileKind),
            shank.CustomProfileKind == RhinoJewelleryProfileKind.Tapered ? shank.TaperRatio : 0d,
            shank.CustomVertices?.Select(vertex => new ProfileVertex(vertex.RadialFraction, vertex.AxialFraction)));
        return new RingShankParameters(
            FromWireShankKind(shank.Kind),
            Length.From(shank.Width, unit),
            Length.From(shank.Thickness, unit),
            shank.TaperRatio,
            shank.SplitDistance > 0d ? Length.From(shank.SplitDistance, unit) : null,
            shank.TwistDegrees,
            shank.CurvatureRatio,
            shank.Symmetric,
            profile);
    }

    private static RingShoulderParameters ToDomainShoulder(RhinoRingShoulderParameters? shoulders)
    {
        if (shoulders is null)
            throw new DomainValidationException("A template entry is missing its shoulder parameters.", nameof(shoulders));
        var unit = FromWireUnit(shoulders.Unit);
        return new RingShoulderParameters(
            FromWireShoulderKind(shoulders.Kind),
            Length.From(shoulders.Width, unit),
            Length.From(shoulders.Height, unit),
            Length.From(shoulders.Thickness, unit),
            Length.From(shoulders.HeadHeight, unit),
            shoulders.HeadPosition,
            FromWireSide(shoulders.Side),
            shoulders.Symmetric);
    }

    private static RingHeadParameters ToDomainHead(RhinoRingHeadParameters? head)
    {
        if (head is null)
            throw new DomainValidationException("A template entry is missing its head parameters.", nameof(head));
        var unit = FromWireUnit(head.Unit);
        return new RingHeadParameters(
            FromWireHeadKind(head.Kind),
            Length.From(head.HeightAboveShank, unit),
            head.ProngCount == 0 ? 4 : head.ProngCount,
            Length.From(head.BezelWallThickness, unit));
    }

    private static StoneArrangementParameters ToDomainArrangement(RhinoStoneArrangementParameters? stones, RhinoLengthUnit designUnit)
    {
        if (stones is null)
            throw new DomainValidationException("A template entry is missing its stone arrangement.", nameof(stones));
        var unit = FromWireUnit(designUnit);
        return new StoneArrangementParameters(
            FromWireArrangementKind(stones.Kind),
            ToDomainGemstone(stones.CenterStone, designUnit),
            ToDomainGemstone(stones.SideStone, designUnit),
            ToDomainGemstone(stones.HaloStone, designUnit),
            stones.HaloCount,
            Length.From(stones.Spacing, unit),
            Length.From(stones.Clearance, unit),
            Length.From(stones.HeightAboveSeat, unit),
            stones.ArcDegrees,
            stones.RowCount);
    }

    private static GemstoneParameters? ToDomainGemstone(RhinoGemstoneParameters? stone, RhinoLengthUnit designUnit)
    {
        if (stone is null) return null;
        var unit = FromWireUnit(designUnit);
        return new GemstoneParameters(
            FromWireCutKind(stone.Cut),
            Length.From(stone.Diameter, unit),
            Length.From(stone.Width, unit),
            Length.From(stone.Height, unit),
            stone.RotationDegrees);
    }

    private static LengthUnit FromWireUnit(RhinoLengthUnit unit) => unit switch
    {
        RhinoLengthUnit.Millimeters => LengthUnit.Millimeters,
        RhinoLengthUnit.Centimeters => LengthUnit.Centimeters,
        RhinoLengthUnit.Meters => LengthUnit.Meters,
        RhinoLengthUnit.Inches => LengthUnit.Inches,
        RhinoLengthUnit.Feet => LengthUnit.Feet,
        _ => throw new DomainValidationException("Template library entry uses an unsupported length unit.", nameof(unit))
    };

    private sealed class TemplateFileDto
    {
        public int SchemaVersion { get; set; }
        public TemplateEntryDto[]? Templates { get; set; }
    }

    private sealed class TemplateEntryDto
    {
        public string? TemplateId { get; set; }
        public string? Name { get; set; }
        public string? Category { get; set; }
        public int Version { get; set; }
        public DateTimeOffset CreatedUtc { get; set; }
        public DateTimeOffset UpdatedUtc { get; set; }
        public string? PreviewNote { get; set; }
        public RhinoRingDesignParameters? Parameters { get; set; }
    }

    private static RhinoRingStyleKind ToWireStyle(RingStyleKind kind) => kind switch
    {
        RingStyleKind.Solitaire => RhinoRingStyleKind.Solitaire,
        RingStyleKind.Halo => RhinoRingStyleKind.Halo,
        RingStyleKind.DoubleHalo => RhinoRingStyleKind.DoubleHalo,
        RingStyleKind.ThreeStone => RhinoRingStyleKind.ThreeStone,
        RingStyleKind.FiveStone => RhinoRingStyleKind.FiveStone,
        RingStyleKind.SevenStone => RhinoRingStyleKind.SevenStone,
        RingStyleKind.Eternity => RhinoRingStyleKind.Eternity,
        RingStyleKind.HalfEternity => RhinoRingStyleKind.HalfEternity,
        RingStyleKind.WeddingBand => RhinoRingStyleKind.WeddingBand,
        RingStyleKind.Engagement => RhinoRingStyleKind.Engagement,
        _ => throw new DomainValidationException("Ring style kind is unsupported.", nameof(kind))
    };

    private static RingStyleKind FromWireStyle(RhinoRingStyleKind kind) => kind switch
    {
        RhinoRingStyleKind.Solitaire => RingStyleKind.Solitaire,
        RhinoRingStyleKind.Halo => RingStyleKind.Halo,
        RhinoRingStyleKind.DoubleHalo => RingStyleKind.DoubleHalo,
        RhinoRingStyleKind.ThreeStone => RingStyleKind.ThreeStone,
        RhinoRingStyleKind.FiveStone => RingStyleKind.FiveStone,
        RhinoRingStyleKind.SevenStone => RingStyleKind.SevenStone,
        RhinoRingStyleKind.Eternity => RingStyleKind.Eternity,
        RhinoRingStyleKind.HalfEternity => RingStyleKind.HalfEternity,
        RhinoRingStyleKind.WeddingBand => RingStyleKind.WeddingBand,
        RhinoRingStyleKind.Engagement => RingStyleKind.Engagement,
        _ => throw new DomainValidationException("Ring style kind is unsupported.", nameof(kind))
    };

    private static RhinoRingShankKind ToWireShankKind(RingShankKind kind) => kind switch
    {
        RingShankKind.Straight => RhinoRingShankKind.Straight,
        RingShankKind.Tapered => RhinoRingShankKind.Tapered,
        RingShankKind.ReverseTapered => RhinoRingShankKind.ReverseTapered,
        RingShankKind.Split => RhinoRingShankKind.Split,
        RingShankKind.Double => RhinoRingShankKind.Double,
        RingShankKind.Twisted => RhinoRingShankKind.Twisted,
        RingShankKind.Bypass => RhinoRingShankKind.Bypass,
        RingShankKind.KnifeEdge => RhinoRingShankKind.KnifeEdge,
        RingShankKind.Cathedral => RhinoRingShankKind.Cathedral,
        RingShankKind.CustomProfile => RhinoRingShankKind.CustomProfile,
        _ => throw new DomainValidationException("Shank kind is unsupported.", nameof(kind))
    };

    private static RingShankKind FromWireShankKind(RhinoRingShankKind kind) => kind switch
    {
        RhinoRingShankKind.Straight => RingShankKind.Straight,
        RhinoRingShankKind.Tapered => RingShankKind.Tapered,
        RhinoRingShankKind.ReverseTapered => RingShankKind.ReverseTapered,
        RhinoRingShankKind.Split => RingShankKind.Split,
        RhinoRingShankKind.Double => RingShankKind.Double,
        RhinoRingShankKind.Twisted => RingShankKind.Twisted,
        RhinoRingShankKind.Bypass => RingShankKind.Bypass,
        RhinoRingShankKind.KnifeEdge => RingShankKind.KnifeEdge,
        RhinoRingShankKind.Cathedral => RingShankKind.Cathedral,
        RhinoRingShankKind.CustomProfile => RingShankKind.CustomProfile,
        _ => throw new DomainValidationException("Shank kind is unsupported.", nameof(kind))
    };

    private static RhinoRingShoulderKind ToWireShoulderKind(RingShoulderKind kind) => kind switch
    {
        RingShoulderKind.Plain => RhinoRingShoulderKind.Plain,
        RingShoulderKind.StoneSet => RhinoRingShoulderKind.StoneSet,
        RingShoulderKind.Pave => RhinoRingShoulderKind.Pave,
        RingShoulderKind.Channel => RhinoRingShoulderKind.Channel,
        RingShoulderKind.Bezel => RhinoRingShoulderKind.Bezel,
        RingShoulderKind.Cathedral => RhinoRingShoulderKind.Cathedral,
        RingShoulderKind.Split => RhinoRingShoulderKind.Split,
        RingShoulderKind.Decorative => RhinoRingShoulderKind.Decorative,
        _ => throw new DomainValidationException("Shoulder kind is unsupported.", nameof(kind))
    };

    private static RingShoulderKind FromWireShoulderKind(RhinoRingShoulderKind kind) => kind switch
    {
        RhinoRingShoulderKind.Plain => RingShoulderKind.Plain,
        RhinoRingShoulderKind.StoneSet => RingShoulderKind.StoneSet,
        RhinoRingShoulderKind.Pave => RingShoulderKind.Pave,
        RhinoRingShoulderKind.Channel => RingShoulderKind.Channel,
        RhinoRingShoulderKind.Bezel => RingShoulderKind.Bezel,
        RhinoRingShoulderKind.Cathedral => RingShoulderKind.Cathedral,
        RhinoRingShoulderKind.Split => RingShoulderKind.Split,
        RhinoRingShoulderKind.Decorative => RingShoulderKind.Decorative,
        _ => throw new DomainValidationException("Shoulder kind is unsupported.", nameof(kind))
    };

    private static RhinoRingHeadKind ToWireHeadKind(RingHeadKind kind) => kind switch
    {
        RingHeadKind.None => RhinoRingHeadKind.None,
        RingHeadKind.Raised => RhinoRingHeadKind.Raised,
        RingHeadKind.Cathedral => RhinoRingHeadKind.Cathedral,
        RingHeadKind.Bezel => RhinoRingHeadKind.Bezel,
        RingHeadKind.ProngBasket => RhinoRingHeadKind.ProngBasket,
        RingHeadKind.Custom => RhinoRingHeadKind.Custom,
        _ => throw new DomainValidationException("Head kind is unsupported.", nameof(kind))
    };

    private static RingHeadKind FromWireHeadKind(RhinoRingHeadKind kind) => kind switch
    {
        RhinoRingHeadKind.None => RingHeadKind.None,
        RhinoRingHeadKind.Raised => RingHeadKind.Raised,
        RhinoRingHeadKind.Cathedral => RingHeadKind.Cathedral,
        RhinoRingHeadKind.Bezel => RingHeadKind.Bezel,
        RhinoRingHeadKind.ProngBasket => RingHeadKind.ProngBasket,
        RhinoRingHeadKind.Custom => RingHeadKind.Custom,
        _ => throw new DomainValidationException("Head kind is unsupported.", nameof(kind))
    };

    private static RhinoRingSide ToWireSide(RingSide side) => side switch
    {
        RingSide.Both => RhinoRingSide.Both,
        RingSide.Left => RhinoRingSide.Left,
        RingSide.Right => RhinoRingSide.Right,
        _ => throw new DomainValidationException("Shoulder side is unsupported.", nameof(side))
    };

    private static RingSide FromWireSide(RhinoRingSide side) => side switch
    {
        RhinoRingSide.Both => RingSide.Both,
        RhinoRingSide.Left => RingSide.Left,
        RhinoRingSide.Right => RingSide.Right,
        _ => throw new DomainValidationException("Shoulder side is unsupported.", nameof(side))
    };

    private static RhinoStoneArrangementKind ToWireArrangementKind(StoneArrangementKind kind) => kind switch
    {
        StoneArrangementKind.None => RhinoStoneArrangementKind.None,
        StoneArrangementKind.SingleCenter => RhinoStoneArrangementKind.SingleCenter,
        StoneArrangementKind.ThreeStone => RhinoStoneArrangementKind.ThreeStone,
        StoneArrangementKind.FiveStone => RhinoStoneArrangementKind.FiveStone,
        StoneArrangementKind.SevenStone => RhinoStoneArrangementKind.SevenStone,
        StoneArrangementKind.CircularHalo => RhinoStoneArrangementKind.CircularHalo,
        StoneArrangementKind.DoubleHalo => RhinoStoneArrangementKind.DoubleHalo,
        StoneArrangementKind.StraightRow => RhinoStoneArrangementKind.StraightRow,
        StoneArrangementKind.CurvedRow => RhinoStoneArrangementKind.CurvedRow,
        StoneArrangementKind.HalfEternity => RhinoStoneArrangementKind.HalfEternity,
        StoneArrangementKind.FullEternity => RhinoStoneArrangementKind.FullEternity,
        _ => throw new DomainValidationException("Stone arrangement kind is unsupported.", nameof(kind))
    };

    private static StoneArrangementKind FromWireArrangementKind(RhinoStoneArrangementKind kind) => kind switch
    {
        RhinoStoneArrangementKind.None => StoneArrangementKind.None,
        RhinoStoneArrangementKind.SingleCenter => StoneArrangementKind.SingleCenter,
        RhinoStoneArrangementKind.ThreeStone => StoneArrangementKind.ThreeStone,
        RhinoStoneArrangementKind.FiveStone => StoneArrangementKind.FiveStone,
        RhinoStoneArrangementKind.SevenStone => StoneArrangementKind.SevenStone,
        RhinoStoneArrangementKind.CircularHalo => StoneArrangementKind.CircularHalo,
        RhinoStoneArrangementKind.DoubleHalo => StoneArrangementKind.DoubleHalo,
        RhinoStoneArrangementKind.StraightRow => StoneArrangementKind.StraightRow,
        RhinoStoneArrangementKind.CurvedRow => StoneArrangementKind.CurvedRow,
        RhinoStoneArrangementKind.HalfEternity => StoneArrangementKind.HalfEternity,
        RhinoStoneArrangementKind.FullEternity => StoneArrangementKind.FullEternity,
        _ => throw new DomainValidationException("Stone arrangement kind is unsupported.", nameof(kind))
    };

    private static RhinoStoneCutKind ToWireCutKind(StoneCutKind cut) => cut switch
    {
        StoneCutKind.Round => RhinoStoneCutKind.Round,
        StoneCutKind.Princess => RhinoStoneCutKind.Princess,
        StoneCutKind.Oval => RhinoStoneCutKind.Oval,
        StoneCutKind.Pear => RhinoStoneCutKind.Pear,
        StoneCutKind.Emerald => RhinoStoneCutKind.Emerald,
        StoneCutKind.Marquise => RhinoStoneCutKind.Marquise,
        StoneCutKind.Cushion => RhinoStoneCutKind.Cushion,
        _ => throw new DomainValidationException("Stone cut kind is unsupported.", nameof(cut))
    };

    private static StoneCutKind FromWireCutKind(RhinoStoneCutKind cut) => cut switch
    {
        RhinoStoneCutKind.Round => StoneCutKind.Round,
        RhinoStoneCutKind.Princess => StoneCutKind.Princess,
        RhinoStoneCutKind.Oval => StoneCutKind.Oval,
        RhinoStoneCutKind.Pear => StoneCutKind.Pear,
        RhinoStoneCutKind.Emerald => StoneCutKind.Emerald,
        RhinoStoneCutKind.Marquise => StoneCutKind.Marquise,
        RhinoStoneCutKind.Cushion => StoneCutKind.Cushion,
        _ => throw new DomainValidationException("Stone cut kind is unsupported.", nameof(cut))
    };

    private static RhinoJewelleryProfileKind ToWireProfileKind(JewelleryProfileKind kind) => kind switch
    {
        JewelleryProfileKind.Flat => RhinoJewelleryProfileKind.Flat,
        JewelleryProfileKind.Rounded => RhinoJewelleryProfileKind.Rounded,
        JewelleryProfileKind.Round => RhinoJewelleryProfileKind.Round,
        JewelleryProfileKind.HalfRound => RhinoJewelleryProfileKind.HalfRound,
        JewelleryProfileKind.Square => RhinoJewelleryProfileKind.Square,
        JewelleryProfileKind.Rectangular => RhinoJewelleryProfileKind.Rectangular,
        JewelleryProfileKind.Oval => RhinoJewelleryProfileKind.Oval,
        JewelleryProfileKind.Tapered => RhinoJewelleryProfileKind.Tapered,
        JewelleryProfileKind.CustomClosed => RhinoJewelleryProfileKind.CustomClosed,
        _ => throw new DomainValidationException("Ring profile kind is unsupported.", nameof(kind))
    };

    private static JewelleryProfileKind FromWireProfileKind(RhinoJewelleryProfileKind kind) => kind switch
    {
        RhinoJewelleryProfileKind.Flat => JewelleryProfileKind.Flat,
        RhinoJewelleryProfileKind.Rounded => JewelleryProfileKind.Rounded,
        RhinoJewelleryProfileKind.Round => JewelleryProfileKind.Round,
        RhinoJewelleryProfileKind.HalfRound => JewelleryProfileKind.HalfRound,
        RhinoJewelleryProfileKind.Square => JewelleryProfileKind.Square,
        RhinoJewelleryProfileKind.Rectangular => JewelleryProfileKind.Rectangular,
        RhinoJewelleryProfileKind.Oval => JewelleryProfileKind.Oval,
        RhinoJewelleryProfileKind.Tapered => JewelleryProfileKind.Tapered,
        RhinoJewelleryProfileKind.CustomClosed => JewelleryProfileKind.CustomClosed,
        _ => throw new DomainValidationException("Ring profile kind is unsupported.", nameof(kind))
    };
}
