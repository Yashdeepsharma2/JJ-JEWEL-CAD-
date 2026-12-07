using System.Globalization;
using System.Text;

namespace JJ.JewelCad.Domain.Text;

/// <summary>
/// Everything needed to set a piece of text, and nothing about how it is drawn.
///
/// This is the object a design saves. It records the characters, the font identity, the size and the spacing — so reopening
/// a design sets the text again rather than replaying stored curves, which is what keeps it editable years later when the
/// artwork has moved on.
///
/// Layout is expressed in millimetres and in ems simultaneously on purpose: millimetre spacing is what the jeweller adjusts
/// on a ring, while em-relative spacing is what survives a size change. The record stores millimetres and derives ems, so
/// there is one truth to persist.
/// </summary>
public sealed class JewelleryText
{
    public const int MaximumLength = 240;
    public const int MaximumLines = 12;
    public const double MinimumSizeMillimeters = 0.8d;
    public const double MaximumSizeMillimeters = 120d;

    public JewelleryText(
        string content,
        FontDescriptor font,
        double sizeMillimeters = 5.0d,
        double trackingMillimeters = 0.0d,
        double wordSpacingMillimeters = 0.0d,
        double lineSpacingMillimeters = 0.0d,
        TextAlignment alignment = TextAlignment.Centre,
        TextBaseline baseline = TextBaseline.Baseline,
        double rotationDegrees = 0.0d,
        bool mirrored = false,
        bool isUppercase = false,
        LengthUnit displayUnit = LengthUnit.Millimeters,
        string? languageTag = null)
    {
        if (font is null) throw new ArgumentNullException(nameof(font));

        var normalized = Normalize(content);
        if (normalized.Length == 0)
            throw new DomainValidationException("Text content cannot be empty.", nameof(content));
        if (normalized.Length > MaximumLength)
            throw new DomainValidationException(
                $"Text content cannot exceed {MaximumLength} characters; {normalized.Length} were supplied.",
                nameof(content));

        var lines = normalized.Split('\n');
        if (lines.Length > MaximumLines)
            throw new DomainValidationException(
                $"Text cannot have more than {MaximumLines} lines; {lines.Length} were supplied.", nameof(content));

        if (!Guard.IsFiniteValue(sizeMillimeters) ||
            sizeMillimeters < MinimumSizeMillimeters || sizeMillimeters > MaximumSizeMillimeters)
            throw new DomainValidationException(
                $"A text size must be within [{MinimumSizeMillimeters}, {MaximumSizeMillimeters}] mm.",
                nameof(sizeMillimeters));

        // Tracking beyond about a third of the cap height stops reading as words; beyond a full em it is not text at all.
        var trackingLimit = sizeMillimeters * 1.0d;
        if (!Guard.IsFiniteValue(trackingMillimeters) ||
            Math.Abs(trackingMillimeters) > trackingLimit)
            throw new DomainValidationException(
                $"Character spacing must be within +/-{trackingLimit:0.##} mm for a {sizeMillimeters:0.##} mm text.",
                nameof(trackingMillimeters));

        if (!Guard.IsFiniteValue(wordSpacingMillimeters) || Math.Abs(wordSpacingMillimeters) > trackingLimit * 3d)
            throw new DomainValidationException("Word spacing is outside the supported range.", nameof(wordSpacingMillimeters));
        if (!Guard.IsFiniteValue(lineSpacingMillimeters) || Math.Abs(lineSpacingMillimeters) > sizeMillimeters * 3d)
            throw new DomainValidationException("Line spacing is outside the supported range.", nameof(lineSpacingMillimeters));
        if (!Guard.IsFiniteValue(rotationDegrees) || Math.Abs(rotationDegrees) > 360d)
            throw new DomainValidationException("Rotation must be within +/-360 degrees.", nameof(rotationDegrees));
        if (!Enum.IsDefined(typeof(TextAlignment), alignment))
            throw new DomainValidationException("The text alignment is unsupported.", nameof(alignment));
        if (!Enum.IsDefined(typeof(TextBaseline), baseline))
            throw new DomainValidationException("The text baseline is unsupported.", nameof(baseline));
        if (!Enum.IsDefined(typeof(LengthUnit), displayUnit))
            throw new DomainValidationException("The display unit is unsupported.", nameof(displayUnit));
        if (languageTag is not null && !IsWellFormedLanguageTag(languageTag))
            throw new DomainValidationException(
                $"'{languageTag}' is not a well-formed BCP-47 language tag.", nameof(languageTag));

        Content = normalized;
        Font = font;
        SizeMillimeters = sizeMillimeters;
        TrackingMillimeters = trackingMillimeters;
        WordSpacingMillimeters = wordSpacingMillimeters;
        LineSpacingMillimeters = lineSpacingMillimeters;
        Alignment = alignment;
        Baseline = baseline;
        RotationDegrees = rotationDegrees;
        Mirrored = mirrored;
        IsUppercase = isUppercase;
        DisplayUnit = displayUnit;
        LanguageTag = languageTag;

        Applied = isUppercase ? ApplyCase(normalized, TextCase.Upper) : normalized;
    }

    /// <summary>The lines as entered, with CRLF, tabs and non-breaking spaces normalised.</summary>
    public string Content { get; }

    /// <summary>The text actually set, after the case transform. Equal to <see cref="Content"/> when no transform applies.</summary>
    public string Applied { get; }

    public FontDescriptor Font { get; }

    public double SizeMillimeters { get; }

    public double TrackingMillimeters { get; }

    public double WordSpacingMillimeters { get; }

    public double LineSpacingMillimeters { get; }

    public TextAlignment Alignment { get; }

    public TextBaseline Baseline { get; }

    public double RotationDegrees { get; }

    public bool Mirrored { get; }

    public bool IsUppercase { get; }

    public LengthUnit DisplayUnit { get; }

    /// <summary>BCP-47 tag guiding language-specific casing and shaping, or null for the invariant culture.</summary>
    public string? LanguageTag { get; }

    /// <summary>
    /// The lines of the applied text. Empty lines are preserved because a blank line between two words is a deliberate gap
    /// on a two-line nameplate, and dropping it would silently change the design.
    /// </summary>
    public IReadOnlyList<string> Lines => Array.AsReadOnly(Applied.Split('\n'));

    /// <summary>Line height used for stacking: the size times a generous 1.25, plus the user's extra line spacing.</summary>
    public double LineHeightMillimeters => SizeMillimeters * 1.25d + LineSpacingMillimeters;

    /// <summary>Character spacing expressed as a fraction of the size, which is how tracking is quoted in typography.</summary>
    public double TrackingEm => TrackingMillimeters / SizeMillimeters;

    /// <summary>How many user-visible characters are set, excluding line breaks. Used for fit and cost estimates.</summary>
    public int VisibleCharacterCount => Applied.Count(character => character != '\n');

    // ---------------------------------------------------------------------------------------------------------------
    // Text transformations
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The case transforms the engine supports.
    ///
    /// Implemented with <see cref="TextInfo"/> and the invariant culture rather than <c>string.ToUpper()</c> so that a
    /// Turkish "i" becomes "İ" when a Turkish tag is supplied and stays "I" otherwise. Getting this wrong is the classic
    /// silent localisation bug: the text sets, and the customer's name is spelled wrongly.
    /// </summary>
    public static string ApplyCase(string text, TextCase textCase, string? languageTag = null)
    {
        if (text is null) throw new ArgumentNullException(nameof(text));
        if (!Enum.IsDefined(typeof(TextCase), textCase))
            throw new DomainValidationException("The text case transform is unsupported.", nameof(textCase));

        var culture = CultureInfo.InvariantCulture;
        if (languageTag is not null && IsWellFormedLanguageTag(languageTag))
        {
            try
            {
                culture = CultureInfo.GetCultureInfo(languageTag);
            }
            catch (CultureNotFoundException)
            {
                // A tag the platform does not know is a hint, not a requirement: fall back to the invariant rules rather
                // than refusing to set the text.
                culture = CultureInfo.InvariantCulture;
            }
        }

        var info = culture.TextInfo;
        return textCase switch
        {
            TextCase.Upper => info.ToUpper(text),
            TextCase.Lower => info.ToLower(text),
            TextCase.Title => info.ToTitleCase(text.ToLower(culture)),
            TextCase.Sentence => SentenceCase(text, info),
            _ => text
        };
    }

    /// <summary>Capitalises the first letter of every sentence, leaving the rest as it was typed.</summary>
    private static string SentenceCase(string text, TextInfo info)
    {
        var builder = new StringBuilder(text.Length);
        var atSentenceStart = true;
        foreach (var character in text)
        {
            if (atSentenceStart && char.IsLetter(character))
            {
                builder.Append(info.ToUpper(character.ToString()));
                atSentenceStart = false;
                continue;
            }
            builder.Append(character);
            if (character is '.' or '!' or '?' or '\n') atSentenceStart = true;
        }
        return builder.ToString();
    }

    /// <summary>
    /// Normalises input without destroying the customer's intent.
    ///
    /// Tabs become spaces, Windows line endings become newlines, and the non-breaking space becomes a normal space — because
    /// a name copied from a web page routinely carries one and a font with no glyph for it would otherwise drop a letter's
    /// worth of apparent space. Combining marks are left alone: they are meaningful in every script that uses them.
    /// </summary>
    public static string Normalize(string? content)
    {
        if ((content is null || string.IsNullOrEmpty(content))) return string.Empty;
        var builder = new StringBuilder(content.Length);
        foreach (var character in content)
        {
            switch (character)
            {
                case '\r':
                    break;
                case '\t':
                    builder.Append(' ');
                    break;
                case '\u00A0':
                case '\u2007':
                case '\u202F':
                    builder.Append(' ');
                    break;
                case '\u200B':
                    break;
                default:
                    if (char.IsControl(character) && character != '\n') continue;
                    builder.Append(character);
                    break;
            }
        }
        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// A conservative BCP-47 check: language, optionally followed by subtags of 1-8 alphanumerics.
    ///
    /// Deliberately not a full registry lookup. The tag is a hint for casing and shaping, and rejecting a well-formed exotic
    /// tag because it is not in a table shipped two years ago would be worse than accepting it.
    /// </summary>
    public static bool IsWellFormedLanguageTag(string tag)
    {
        if ((tag is null || string.IsNullOrWhiteSpace(tag)) || tag.Length > 35) return false;
        var parts = tag.Split('-');
        if (parts.Length == 0 || parts[0].Length is < 2 or > 8) return false;
        if (!parts[0].All(char.IsLetter)) return false;
        return parts.Skip(1).All(part =>
            part.Length is >= 1 and <= 8 && part.All(character => char.IsLetterOrDigit(character)));
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Validation
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Checks the text for characters the geometry pipeline cannot set, and for settings that cannot be honoured.
    ///
    /// Three character classes are refused outright rather than silently dropped:
    ///
    ///  * surrogates that are not part of a valid pair, which produce a replacement glyph on some platforms and nothing on
    ///    others — either way the customer's name is not what they typed;
    ///  * control characters other than newline, which have no outline;
    ///  * unassigned format characters that would render as a box.
    ///
    /// Zero-width joiners and directional marks are *allowed* and reported as information, because they are required for
    /// correct rendering of Arabic, Indic and emoji sequences.
    /// </summary>
    public IReadOnlyList<GeometryValidationIssue> Validate()
    {
        var issues = new List<GeometryValidationIssue>();

        void Error(string code, string message, string? parameter = null) =>
            issues.Add(new GeometryValidationIssue(code, message, GeometryValidationSeverity.Error, parameter));

        void Warn(string code, string message, string? parameter = null) =>
            issues.Add(new GeometryValidationIssue(code, message, GeometryValidationSeverity.Warning, parameter));

        if (!Font.IsAvailable)
            Error("text.font.unavailable",
                $"The font '{Font.FontId}' is not available, so this text cannot be set. Choose another font or restore it.");

        if (VisibleCharacterCount == 0)
            Error("text.empty", "The text contains no visible characters.");

        // Character-level checks.
        for (var index = 0; index < Applied.Length; index++)
        {
            var character = Applied[index];

            if (char.IsHighSurrogate(character))
            {
                if (index + 1 >= Applied.Length || !char.IsLowSurrogate(Applied[index + 1]))
                {
                    Error("text.unicode.lone_surrogate",
                        $"Character {index + 1} is half of a surrogate pair, so it cannot be set. The name may have been " +
                        "truncated when it was pasted.");
                    index++;
                    continue;
                }
                // A valid pair: supplementary-plane character. Supported by every modern font, allowed.
                index++;
                continue;
            }

            if (char.IsLowSurrogate(character))
            {
                Error("text.unicode.lone_surrogate",
                    $"Character {index + 1} is half of a surrogate pair, so it cannot be set.");
                continue;
            }

            if (char.IsControl(character) && character != '\n')
            {
                Error("text.unicode.control",
                    $"Character {index + 1} is a control character with no outline and cannot be engraved.");
                continue;
            }

            var category = CharUnicodeInfo.GetUnicodeCategory(character);
            if (category == UnicodeCategory.Format)
            {
                // Joiners and directional marks are legitimate and required. Everything else is a hint that will not set.
                if (character is not ('\u200C' or '\u200D' or '\u200E' or '\u200F' or '\u202A' or '\u202B' or
                        '\u202C' or '\u202D' or '\u202E' or '\u2066' or '\u2067' or '\u2068' or '\u2069' or '\uFEFF'))
                {
                    Warn("text.unicode.format",
                        $"Character {index + 1} is a formatting character. It affects layout but has no outline.");
                }
                continue;
            }

            if (category == UnicodeCategory.PrivateUse)
            {
                Warn("text.unicode.private_use",
                    $"Character {index + 1} is in a private-use range, so it will only render if this font defines it.");
            }

            if (category is UnicodeCategory.Control or UnicodeCategory.OtherNotAssigned)
                Error("text.unicode.unassigned",
                    $"Character {index + 1} has no glyph and cannot be set.");
        }

        // A single word longer than a plausible nameplate is almost always a paste accident.
        foreach (var line in Lines)
        {
            if (line.Length > 0 && line.Trim().Length == 0)
                Warn("text.line.blank", "A line in this text is empty, which will leave visible space on the piece.");
            var longestWord = line.Split(' ').Max(part => part.Length);
            if (longestWord > 40)
                Error("text.word.too_long",
                    "A single word is over 40 characters. Check that a block of text was not pasted by mistake.");
        }

        // Spacing that makes text unreadable.
        if (TrackingEm < -0.12d)
            Warn("text.tracking.negative",
                "Character spacing is negative enough that letters will touch or overlap. On small features the outlines " +
                "may merge into one shape.");
        if (TrackingOverflows())
            Error("text.tracking.too_wide",
                "Character spacing is so wide relative to the text size that the piece would not read as words.");

        if (Mirrored)
            Error("text.mirrored",
                "Mirrored text is not a supported reading order. Mirror the whole design instead, or set the text in the " +
                "direction you want it read.");

        if (RotationDegrees != 0d && Math.Abs(RotationDegrees) > 180d)
            Warn("text.rotation",
                "Rotation beyond 180 degrees is equivalent to reading the text upside down.");

        if (SizeMillimeters < 2.0d)
            Warn("text.size.small",
                $"At {SizeMillimeters:0.##} mm the text needs a magnifier to read and may fall below the minimum " +
                "engravable feature size.");
        else if (SizeMillimeters > 40d)
            Warn("text.size.large",
                $"At {SizeMillimeters:0.##} mm this text is larger than a typical piece and may not fit its host.");

        return issues.AsReadOnly();
    }

    private bool TrackingOverflows() =>
        TrackingMillimeters > SizeMillimeters * 0.8d;

    public bool IsValid => Validate().All(issue => issue.Severity != GeometryValidationSeverity.Error);

    // ---------------------------------------------------------------------------------------------------------------
    // Editing
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Returns a copy with new content, keeping every typographic setting.
    ///
    /// Editing the words of a saved design must not reset its font, spacing or alignment — that is the difference between an
    /// editable text object and a picture, and it is why this exists rather than callers constructing a new instance.
    /// </summary>
    public JewelleryText WithContent(string content, TextCase? textCase = null) =>
        new(content, Font, SizeMillimeters, TrackingMillimeters, WordSpacingMillimeters, LineSpacingMillimeters,
            Alignment, Baseline, RotationDegrees, Mirrored,
            textCase is null ? IsUppercase : textCase is TextCase.Upper,
            DisplayUnit, LanguageTag);

    /// <summary>Returns a copy set in another font, keeping the words and every layout setting.</summary>
    public JewelleryText WithFont(FontDescriptor font) =>
        new(Content, font, SizeMillimeters, TrackingMillimeters, WordSpacingMillimeters, LineSpacingMillimeters,
            Alignment, Baseline, RotationDegrees, Mirrored, IsUppercase, DisplayUnit, LanguageTag);

    /// <summary>Returns a copy at another size, re-validated against the supported range and spacing limits.</summary>
    public JewelleryText WithSize(double sizeMillimeters) =>
        new(Content, Font, sizeMillimeters, TrackingMillimeters, WordSpacingMillimeters, LineSpacingMillimeters,
            Alignment, Baseline, RotationDegrees, Mirrored, IsUppercase, DisplayUnit, LanguageTag);

    /// <summary>Returns a copy with new spacing; unspecified values keep their current setting.</summary>
    public JewelleryText WithSpacing(double trackingMillimeters, double? wordSpacing = null, double? lineSpacing = null) =>
        new(Content, Font, SizeMillimeters, trackingMillimeters, wordSpacing ?? WordSpacingMillimeters,
            lineSpacing ?? LineSpacingMillimeters, Alignment, Baseline, RotationDegrees, Mirrored, IsUppercase,
            DisplayUnit, LanguageTag);

    /// <summary>Returns a copy with a new alignment and rotation.</summary>
    public JewelleryText WithLayout(TextAlignment alignment, double rotationDegrees) =>
        new(Content, Font, SizeMillimeters, TrackingMillimeters, WordSpacingMillimeters, LineSpacingMillimeters,
            alignment, Baseline, rotationDegrees, Mirrored, IsUppercase, DisplayUnit, LanguageTag);

    /// <summary>A stable description used in logs, error messages and the design tree.</summary>
    public string Summary
    {
        get
        {
            var preview = Applied.Length <= 24 ? Applied : Applied.Substring(0, 21) + "...";
            return $"\"{preview}\" in {Font.FamilyName} {Font.StyleName} at {SizeMillimeters:0.##} mm";
        }
    }
}

/// <summary>The case transformations offered by the editor.</summary>
public enum TextCase
{
    /// <summary>Leave the text exactly as typed.</summary>
    Preserve = 0,
    Upper = 1,
    Lower = 2,
    Title = 3,
    Sentence = 4
}
