using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Rendering;

/// <summary>
/// The image formats this build can actually write.
///
/// <para><b>Why the list is this short.</b> The host writes what Rhino's capture hands it, and what it hands it is a
/// <c>System.Drawing.Bitmap</c>. That type saves PNG, JPEG, TIFF, BMP and GIF through <c>ImageFormat</c>, and every one of those writers
/// is part of the .NET framework rather than of Rhino. TIFF is included because <c>ImageFormat.Tiff</c> exists and is lossless, which
/// matters for a file a retoucher will open.</para>
///
/// <para><b>What is deliberately absent.</b> EXR, because writing one needs a floating-point image writer this build does not have.
/// WebP, HEIC and AVIF, for the same reason. 16-bit TIFF, because <c>System.Drawing.Bitmap</c> saves 8 bits per channel and a scene
/// advertised as 16-bit that wrote 8 would be a lie that a printer would notice after the fact.</para>
/// </summary>
public enum RenderOutputFormat
{
    /// <summary>Lossless, supports an alpha channel, the default for a deliverable image.</summary>
    Png = 0,

    /// <summary>Lossy, no alpha. Small files for a web preview, never the master.</summary>
    Jpeg = 1,

    /// <summary>Lossless TIFF, no alpha through this writer, for a retoucher's input.</summary>
    Tiff = 2,

    /// <summary>Uncompressed bitmap, no alpha. Included because the writer exists; rarely the right choice.</summary>
    Bmp = 3
}

/// <summary>
/// The quality tier of a render, which in this build controls resolution and how long the host is given, not a sampling algorithm.
///
/// <para><b>Honest limitation.</b> Rhino's render engine has its own sampling settings and this build cannot reach them: the render-settings
/// surface that is inspectable exposes shadow-map level, dithering and gamma, but not a sample count. So a "quality tier" here cannot
/// promise more samples. It controls resolution and the supersampling factor applied by capturing at a larger size and downscaling, which
/// genuinely improves edge quality, and the documentation says exactly that.</para>
/// </summary>
public enum RenderTier
{
    /// <summary>A quick look to check framing. A quarter of the final resolution.</summary>
    Draft = 0,

    /// <summary>A screen-resolution preview. Half the final resolution.</summary>
    Preview = 1,

    /// <summary>The deliverable resolution.</summary>
    Standard = 2,

    /// <summary>Twice the deliverable resolution, downscaled, for a sharper edge. Slow.</summary>
    High = 3
}

/// <summary>
/// A render's output specification: size, format, tier and where the file goes.
///
/// <para><b>Why this type validates so aggressively.</b> Almost every way a render can waste a user's time is decided here: a transparent
/// JPEG writes a black background, a 16384-pixel TIFF fails after twenty minutes, a filename with a path separator writes somewhere
/// unexpected. All of those are refused at construction, before anything is queued.</para>
/// </summary>
public sealed record RenderOutput
{
    public const int MinimumDimensionPixels = 64;
    public const int MaximumDimensionPixels = 16384;

    /// <summary>
    /// The largest total pixel count allowed, which is 8192 × 8192.
    ///
    /// A separate bound from the per-side limit because 16384 × 16384 is 268 megapixels — a quarter of a gigabyte per frame in memory —
    /// while 16384 × 1024 is perfectly reasonable for a panoramic background plate.
    /// </summary>
    public const long MaximumPixelCount = 8192L * 8192L;

    private RenderOutput(
        int widthPixels,
        int heightPixels,
        RenderOutputFormat format,
        RenderTier tier,
        int jpegQuality,
        bool transparentBackground,
        string outputDirectory,
        string fileBaseName)
    {
        WidthPixels = widthPixels;
        HeightPixels = heightPixels;
        Format = format;
        Tier = tier;
        JpegQuality = jpegQuality;
        TransparentBackground = transparentBackground;
        OutputDirectory = outputDirectory;
        FileBaseName = fileBaseName;
    }

    public int WidthPixels { get; }
    public int HeightPixels { get; }
    public RenderOutputFormat Format { get; }
    public RenderTier Tier { get; }

    /// <summary>JPEG quality, 1–100. Ignored for every other format, and only present when the format is JPEG.</summary>
    public int JpegQuality { get; }

    public bool TransparentBackground { get; }
    public string OutputDirectory { get; }

    /// <summary>The file name without extension. The extension follows <see cref="Format"/>.</summary>
    public string FileBaseName { get; }

    public long PixelCount => (long)WidthPixels * HeightPixels;

    /// <summary>Whether this format can carry an alpha channel through this build's writer.</summary>
    public static bool FormatSupportsAlpha(RenderOutputFormat format) => format == RenderOutputFormat.Png;

    /// <summary>The resolution the tier actually renders at, before any downscale.</summary>
    public (int Width, int Height) RenderResolution =>
        Tier switch
        {
            RenderTier.Draft => (Math.Max(1, WidthPixels / 4), Math.Max(1, HeightPixels / 4)),
            RenderTier.Preview => (Math.Max(1, WidthPixels / 2), Math.Max(1, HeightPixels / 2)),
            RenderTier.High => (WidthPixels * 2, HeightPixels * 2),
            _ => (WidthPixels, HeightPixels)
        };

    /// <summary>Whether the tier renders larger than the deliverable and must be downscaled afterwards.</summary>
    public bool RequiresDownscale => Tier == RenderTier.High;

    /// <summary>The file extension, with the dot, for the format.</summary>
    public string Extension => Format switch
    {
        RenderOutputFormat.Png => ".png",
        RenderOutputFormat.Jpeg => ".jpg",
        RenderOutputFormat.Tiff => ".tif",
        RenderOutputFormat.Bmp => ".bmp",
        _ => ".bin"
    };

    /// <summary>The full path this render will write.</summary>
    public string FilePath => System.IO.Path.Combine(OutputDirectory, FileBaseName + Extension);

    /// <summary>A description of what will be produced, for the confirmation a user sees before queuing.</summary>
    public string Description =>
        $"{WidthPixels} × {HeightPixels} " +
        (Tier == RenderTier.High ? $"(rendered at {RenderResolution.Width} × {RenderResolution.Height}, then downscaled) " : string.Empty) +
        $"{Format} at quality tier {Tier}" +
        (TransparentBackground ? ", transparent background" : string.Empty) +
        $", written to {FilePath}";

    public static RenderOutput Create(
        int widthPixels,
        int heightPixels,
        RenderOutputFormat format = RenderOutputFormat.Png,
        RenderTier tier = RenderTier.Standard,
        int jpegQuality = 92,
        bool transparentBackground = false,
        string outputDirectory = "",
        string fileBaseName = "render")
    {
        ValidateDimensions(widthPixels, heightPixels, nameof(widthPixels));

        if (!Enum.IsDefined(typeof(RenderOutputFormat), format))
            throw new DomainValidationException("The output format is unsupported.", nameof(format));

        if (!Enum.IsDefined(typeof(RenderTier), tier))
            throw new DomainValidationException("The quality tier is unsupported.", nameof(tier));

        // The High tier captures at twice the output before downscaling, so the render ceiling applies to the capture, not the output.
        // A legal 9000 x 9000 output would otherwise attempt an 18000 x 18000 capture and exhaust memory after the user had waited.
        if (tier == RenderTier.High && (long)widthPixels * 2 * (heightPixels * 2) > MaximumPixelCount)
            throw new DomainValidationException(
                $"A High-tier render captures at twice the output size, so {widthPixels} × {heightPixels} would need " +
                $"{widthPixels * 2} × {heightPixels * 2} pixels, beyond the {MaximumPixelCount:N0}-pixel render ceiling. " +
                "Use the Standard tier at this size, or choose a smaller output.",
                nameof(widthPixels));

        if (jpegQuality < 1 || jpegQuality > 100)
            throw new DomainValidationException("JPEG quality must be within [1, 100].", nameof(jpegQuality));

        // A transparent JPEG is not a thing. The encoder has no alpha channel and would write black where the background was, which the
        // user would find out after the render rather than before it.
        if (transparentBackground && !FormatSupportsAlpha(format))
            throw new DomainValidationException(
                $"A {format} cannot carry a transparent background through this writer. Use PNG for an alpha export, or set the " +
                "background to opaque.",
                nameof(transparentBackground));

        var cleanName = ValidateFileName(fileBaseName);

        return new RenderOutput(
            widthPixels,
            heightPixels,
            format,
            tier,
            jpegQuality,
            transparentBackground,
            (outputDirectory ?? string.Empty).Trim(),
            cleanName);
    }

    /// <summary>
    /// Validates a width and height together, including the pixel-count ceiling.
    ///
    /// Exposed because a UI that lets a user type a custom size wants to say why it refused before constructing anything.
    /// </summary>
    public static void ValidateDimensions(int widthPixels, int heightPixels, string parameterName = "widthPixels")
    {
        if (widthPixels < MinimumDimensionPixels || widthPixels > MaximumDimensionPixels)
            throw new DomainValidationException(
                $"A render width must be within [{MinimumDimensionPixels}, {MaximumDimensionPixels}] pixels.",
                parameterName);

        if (heightPixels < MinimumDimensionPixels || heightPixels > MaximumDimensionPixels)
            throw new DomainValidationException(
                $"A render height must be within [{MinimumDimensionPixels}, {MaximumDimensionPixels}] pixels.",
                parameterName);

        if ((long)widthPixels * heightPixels > MaximumPixelCount)
            throw new DomainValidationException(
                $"{widthPixels} × {heightPixels} is {(long)widthPixels * heightPixels:N0} pixels, above the " +
                $"{MaximumPixelCount:N0} limit. Lower the resolution, or render the piece in parts.",
                parameterName);
    }

    /// <summary>
    /// Refuses a file name that would escape the output directory or produce an unusable file.
    ///
    /// Path separators are the important part: a base name of `..\..\Windows\System32\evil` would write outside the directory the user
    /// chose, and a name is user input.
    /// </summary>
    private static string ValidateFileName(string fileBaseName)
    {
        var clean = ValidationFinding.Require(fileBaseName, nameof(fileBaseName), 200);

        if (clean.IndexOfAny(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }) >= 0)
            throw new DomainValidationException(
                "A file name cannot contain a path separator or one of: : * ? \" < > |. The directory is chosen separately, so a name " +
                "that contains one would write somewhere the user did not choose.",
                nameof(fileBaseName));

        if (clean is "." or "..")
            throw new DomainValidationException("A file name cannot be '.' or '..'.", nameof(fileBaseName));

        // A name ending in a dot is invalid on Windows and a name ending in a space silently loses the space.
        return clean.TrimEnd('.', ' ');
    }

    public RenderOutput WithSize(int widthPixels, int heightPixels) =>
        Create(widthPixels, heightPixels, Format, Tier, JpegQuality, TransparentBackground, OutputDirectory, FileBaseName);

    public RenderOutput WithFormat(RenderOutputFormat format) =>
        Create(WidthPixels, HeightPixels, format, Tier, JpegQuality,
            // A format change that cannot carry alpha drops the request rather than failing, because switching PNG to JPEG is a
            // reasonable thing to do and the user's intent is the format, not the alpha.
            TransparentBackground && FormatSupportsAlpha(format), OutputDirectory, FileBaseName);

    public RenderOutput WithTier(RenderTier tier) =>
        Create(WidthPixels, HeightPixels, Format, tier, JpegQuality, TransparentBackground, OutputDirectory, FileBaseName);

    public RenderOutput WithTransparency(bool transparentBackground) =>
        Create(WidthPixels, HeightPixels, Format, Tier, JpegQuality, transparentBackground, OutputDirectory, FileBaseName);

    public RenderOutput WithDirectory(string outputDirectory) =>
        Create(WidthPixels, HeightPixels, Format, Tier, JpegQuality, TransparentBackground, outputDirectory, FileBaseName);

    public RenderOutput WithFileName(string fileBaseName) =>
        Create(WidthPixels, HeightPixels, Format, Tier, JpegQuality, TransparentBackground, OutputDirectory, fileBaseName);
}

/// <summary>
/// An aspect-ratio preset, so a user picks "16:9" rather than computing 1920 × 1080.
/// </summary>
public sealed record AspectRatioPreset
{
    public const int MinimumLongEdge = RenderOutput.MinimumDimensionPixels;
    public const int MaximumLongEdge = RenderOutput.MaximumDimensionPixels;

    private AspectRatioPreset(string id, string name, int widthUnits, int heightUnits)
    {
        Id = id;
        Name = name;
        WidthUnits = widthUnits;
        HeightUnits = heightUnits;
    }

    public string Id { get; }
    public string Name { get; }
    public int WidthUnits { get; }
    public int HeightUnits { get; }

    public double Ratio => HeightUnits == 0 ? 0d : WidthUnits / (double)HeightUnits;

    /// <summary>
    /// The concrete dimensions for a given long edge.
    ///
    /// Always rounds to even numbers: odd dimensions break video encoding and half a pixel of JPEG block alignment, and a catalogue that
    /// mixes even and odd sizes is a nuisance for the layout that consumes it.
    /// </summary>
    public (int Width, int Height) Dimensions(int longEdgePixels)
    {
        if (longEdgePixels < MinimumLongEdge || longEdgePixels > MaximumLongEdge)
            throw new DomainValidationException(
                $"The long edge must be within [{MinimumLongEdge}, {MaximumLongEdge}] pixels.",
                nameof(longEdgePixels));

        var (width, height) = WidthUnits >= HeightUnits
            ? (longEdgePixels, (int)Math.Round(longEdgePixels * (double)HeightUnits / WidthUnits, MidpointRounding.AwayFromZero))
            : ((int)Math.Round(longEdgePixels * (double)WidthUnits / HeightUnits, MidpointRounding.AwayFromZero), longEdgePixels);

        return (MakeEven(width), MakeEven(height));
    }

    private static int MakeEven(int value) => value % 2 == 0 ? value : value + 1;

    public static AspectRatioPreset Create(string id, string name, int widthUnits, int heightUnits)
    {
        if (widthUnits <= 0 || heightUnits <= 0)
            throw new DomainValidationException("An aspect ratio needs two positive sides.", nameof(widthUnits));

        return new AspectRatioPreset(
            ValidationFinding.Require(id, nameof(id), 80),
            ValidationFinding.Require(name, nameof(name), 60),
            widthUnits,
            heightUnits);
    }
}

/// <summary>The shipped aspect ratios, which cover catalogue, social and print.</summary>
public static class AspectRatios
{
    public static IReadOnlyList<AspectRatioPreset> All { get; } = Array.AsReadOnly(new[]
    {
        AspectRatioPreset.Create("jj.aspect.square", "Square 1:1", 1, 1),
        AspectRatioPreset.Create("jj.aspect.portrait", "Portrait 4:5", 4, 5),
        AspectRatioPreset.Create("jj.aspect.two-three", "Portrait 2:3", 2, 3),
        AspectRatioPreset.Create("jj.aspect.landscape", "Landscape 3:2", 3, 2),
        AspectRatioPreset.Create("jj.aspect.widescreen", "Widescreen 16:9", 16, 9),
        AspectRatioPreset.Create("jj.aspect.print", "Print A4 210:297", 210, 297),
        AspectRatioPreset.Create("jj.aspect.hero", "Hero 21:9", 21, 9)
    });

    public static AspectRatioPreset? ById(string id) =>
        All.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.Ordinal));

    /// <summary>
    /// The ratio of a pair of dimensions, reduced, for showing a user what a custom size actually is.
    ///
    /// Returns a description rather than an <see cref="AspectRatioPreset"/> because a custom size is usually not one of the presets and
    /// pretending it is would be worse than saying "1920 × 1080 (16:9)".
    /// </summary>
    public static string Describe(int widthPixels, int heightPixels)
    {
        if (widthPixels <= 0 || heightPixels <= 0) return "no dimensions";

        var divisor = GreatestCommonDivisor(widthPixels, heightPixels);
        var ratio = $"{widthPixels / divisor}:{heightPixels / divisor}";

        var preset = All.FirstOrDefault(item =>
            item.WidthUnits * heightPixels == item.HeightUnits * widthPixels);

        return preset is null
            ? $"{widthPixels} × {heightPixels} ({ratio})"
            : $"{widthPixels} × {heightPixels} ({preset.Name})";
    }

    private static int GreatestCommonDivisor(int a, int b)
    {
        while (b != 0)
        {
            (a, b) = (b, a % b);
        }

        return Math.Abs(a) == 0 ? 1 : Math.Abs(a);
    }
}
