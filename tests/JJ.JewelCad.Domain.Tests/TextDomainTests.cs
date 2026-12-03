using System;
using System.Linq;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Text;
using Xunit;

namespace JJ.JewelCad.Domain.Tests;

/// <summary>
/// Tests for the Phase 14 text model: parsing and normalisation, Unicode handling, font resolution and fallback,
/// typography validation, and the edit operations that keep a text object editable.
/// </summary>
public sealed class TextDomainTests
{
    private static FontDescriptor Font(
        string family = "Times New Roman",
        string style = "Regular",
        bool available = true,
        FontOrigin origin = FontOrigin.SystemInstalled,
        FontFamilyCategory category = FontFamilyCategory.Serif) =>
        new(family, style, category, origin, isAvailable: available);

    private static JewelleryText Text(string content = "Ava", FontDescriptor? font = null, double size = 5d) =>
        new(content, font ?? Font(), sizeMillimeters: size);

    // -------------------------------------------------------------------------------------------------------------
    // Parsing and normalisation
    // -------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Ava", "Ava")]
    [InlineData("  Ava  ", "  Ava")]
    [InlineData("Ava\r\nGrace", "Ava\nGrace")]
    [InlineData("Ava\rGrace", "Ava\nGrace")]
    [InlineData("Ava\tGrace", "Ava Grace")]
    [InlineData("Ava\u00A0Grace", "Ava Grace")]
    [InlineData("Ava\u200BGrace", "AvaGrace")]
    [InlineData("Zoë", "Zoë")]
    public void Normalize_PreservesIntentWhileRemovingInvisibleNoise(string input, string expected)
    {
        Assert.Equal(expected, JewelleryText.Normalize(input));
    }

    [Fact]
    public void Normalize_KeepsCombiningMarksBecauseTheyAreMeaningful()
    {
        // "e" followed by a combining acute is a different sequence from the precomposed "é" but must survive intact.
        var decomposed = "Ava\u0301";
        Assert.Equal(decomposed, JewelleryText.Normalize(decomposed));
    }

    [Fact]
    public void Construction_RejectsEmptyContent()
    {
        Assert.Throws<DomainValidationException>(() => new JewelleryText("", Font()));
        Assert.Throws<DomainValidationException>(() => new JewelleryText("   ", Font()));
    }

    [Fact]
    public void Construction_RejectsContentBeyondTheLengthLimit()
    {
        var long_ = new string('A', JewelleryText.MaximumLength + 1);
        Assert.Throws<DomainValidationException>(() => new JewelleryText(long_, Font()));
    }

    [Fact]
    public void Construction_RejectsMoreLinesThanTheLimit()
    {
        var lines = string.Join("\n", Enumerable.Repeat("A", JewelleryText.MaximumLines + 1));
        Assert.Throws<DomainValidationException>(() => new JewelleryText(lines, Font()));
    }

    [Theory]
    [InlineData(0.5d)]
    [InlineData(0.79d)]
    [InlineData(121d)]
    public void Construction_RejectsSizeOutsideTheSupportedRange(double size)
    {
        Assert.Throws<DomainValidationException>(() => new JewelleryText("Ava", Font(), sizeMillimeters: size));
    }

    [Theory]
    [InlineData(0.8d)]
    [InlineData(5d)]
    [InlineData(120d)]
    public void Construction_AcceptsTheSizeRangeBounds(double size)
    {
        var text = Text(size: size);
        Assert.Equal(size, text.SizeMillimeters, 6);
    }

    [Fact]
    public void Construction_RejectsTrackingWiderThanTheSizeAllows()
    {
        // Tracking beyond one em is not text.
        Assert.Throws<DomainValidationException>(() =>
            new JewelleryText("Ava", Font(), sizeMillimeters: 5d, trackingMillimeters: 5.1d));
    }

    [Fact]
    public void Construction_RejectsNonFiniteSizes()
    {
        Assert.Throws<DomainValidationException>(() =>
            new JewelleryText("Ava", Font(), sizeMillimeters: double.NaN));
    }

    // -------------------------------------------------------------------------------------------------------------
    // Unicode and case handling
    // -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Unicode_SupportsSupplementaryPlaneCharacters()
    {
        // U+1D11E MUSICAL SYMBOL G CLEF, a surrogate pair in UTF-16.
        var text = Text("\uD834\uDD1E");
        Assert.True(text.IsValid);
        Assert.Equal(2, text.Content.Length);
    }

    [Fact]
    public void Unicode_RefusesALoneSurrogate()
    {
        var text = Text("Ava\uD834");
        var issues = text.Validate();
        Assert.Contains(issues, issue => issue.Code == "text.unicode.lone_surrogate");
        Assert.False(text.IsValid);
    }

    [Fact]
    public void Unicode_RefusesALoneLowSurrogate()
    {
        var text = Text("Ava\uDD1E");
        Assert.Contains(text.Validate(), issue => issue.Code == "text.unicode.lone_surrogate");
    }

    [Fact]
    public void Unicode_AllowsZeroWidthJoinerBecauseIndicAndEmojiSequencesNeedIt()
    {
        // A ZWJ sequence must not be refused: it is required for correct rendering, not noise.
        var text = Text("A\u200DB");
        var issues = text.Validate();
        Assert.DoesNotContain(issues, issue => issue.Severity == GeometryValidationSeverity.Error);
    }

    [Fact]
    public void Unicode_WarnsOnPrivateUseRatherThanRefusingIt()
    {
        var text = Text("A\uE000");
        var issues = text.Validate();
        Assert.Contains(issues, issue => issue.Code == "text.unicode.private_use");
        Assert.DoesNotContain(issues, issue => issue.Severity == GeometryValidationSeverity.Error);
    }

    [Theory]
    [InlineData("ava", TextCase.Upper, "AVA")]
    [InlineData("AVA", TextCase.Lower, "ava")]
    [InlineData("ava grace", TextCase.Title, "Ava Grace")]
    public void Case_AppliesTheExpectedTransform(string input, TextCase transform, string expected)
    {
        Assert.Equal(expected, JewelleryText.ApplyCase(input, transform));
    }

    [Fact]
    public void Case_TitleCaseHandlesTheTurkishDottedI()
    {
        // With the Turkish tag, 'i' must become 'İ'. Without it, 'I'. Getting this wrong misspells the customer's name.
        var turkish = JewelleryText.ApplyCase("istanbul", TextCase.Title, "tr-TR");
        Assert.StartsWith("İ", turkish, StringComparison.Ordinal);

        var invariant = JewelleryText.ApplyCase("istanbul", TextCase.Title);
        Assert.StartsWith("I", invariant, StringComparison.Ordinal);
    }

    [Fact]
    public void Case_UpperIsAppliedToTheSetTextButContentIsPreserved()
    {
        var text = new JewelleryText("Ava", Font(), isUppercase: true);
        Assert.Equal("Ava", text.Content);
        Assert.Equal("AVA", text.Applied);
    }

    [Fact]
    public void Case_SentenceCaseCapitalisesEachSentence()
    {
        Assert.Equal("Ava. grace! hello",
            JewelleryText.ApplyCase("ava. grace! hello", TextCase.Sentence));
    }

    [Theory]
    [InlineData("en", true)]
    [InlineData("en-GB", true)]
    [InlineData("zh-Hant-TW", true)]
    [InlineData("", false)]
    [InlineData("x", false)]
    [InlineData("en-GB-", false)]
    public void LanguageTag_WellFormednessIsChecked(string tag, bool expected)
    {
        Assert.Equal(expected, JewelleryText.IsWellFormedLanguageTag(tag));
    }

    [Fact]
    public void LanguageTag_AnUnsupportedButWellFormedTagIsAccepted()
    {
        // The tag is a hint. Rejecting a well-formed exotic tag would refuse to set perfectly good text.
        var text = new JewelleryText("Ava", Font(), languageTag: "mi");
        Assert.Equal("mi", text.LanguageTag);
    }

    // -------------------------------------------------------------------------------------------------------------
    // Validation of readability and manufacturability
    // -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Validation_AnUnavailableFontIsAnError()
    {
        var text = Text(font: Font(available: false));
        var issues = text.Validate();
        Assert.Contains(issues, issue => issue.Code == "text.font.unavailable");
        Assert.False(text.IsValid);
    }

    [Fact]
    public void Validation_AReasonableNameIsValid()
    {
        Assert.True(Text().IsValid);
    }

    [Fact]
    public void Validation_NegativeTrackingWarnsAboutMergingOutlines()
    {
        var text = new JewelleryText("Ava", Font(), sizeMillimeters: 10d, trackingMillimeters: -2d);
        var issues = text.Validate();
        Assert.Contains(issues, issue => issue.Code == "text.tracking.negative");
        // A warning, not a refusal: the user may be deliberately setting a tight monogram.
        Assert.DoesNotContain(issues, issue => issue.Code == "text.tracking.negative" &&
                                               issue.Severity == GeometryValidationSeverity.Error);
    }

    [Fact]
    public void Validation_AVerySmallSizeWarnsBecauseItMayNotBeEngravable()
    {
        var text = Text(size: 1.2d);
        Assert.Contains(text.Validate(), issue => issue.Code == "text.size.small");
    }

    [Fact]
    public void Validation_MirroredTextIsRefusedWithAnExplanationOfWhatToDoInstead()
    {
        var text = new JewelleryText("Ava", Font(), mirrored: true);
        var issue = Assert.Single(text.Validate(), i => i.Code == "text.mirrored");
        Assert.Contains("Mirror the whole design", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Validation_AnOverlongWordIsRefusedAsAProbablePasteAccident()
    {
        var text = Text(new string('A', 41));
        Assert.Contains(text.Validate(), issue => issue.Code == "text.word.too_long");
    }

    [Fact]
    public void Validation_ABlankLineWarnsBecauseItLeavesVisibleSpace()
    {
        var text = Text("Ava\n\nGrace");
        Assert.Contains(text.Validate(), issue => issue.Code == "text.line.blank");
    }

    [Fact]
    public void Lines_ArePreservedIncludingDeliberateBlankLines()
    {
        var text = Text("Ava\n\nGrace");
        Assert.Equal(3, text.Lines.Count);
        Assert.Equal("", text.Lines[1]);
    }

    // -------------------------------------------------------------------------------------------------------------
    // Font catalogue and fallback
    // -------------------------------------------------------------------------------------------------------------

    private static FontCatalogue Catalogue() => new(new[]
    {
        Font("Times New Roman"),
        Font("Times New Roman", "Bold", isBold: true),
        Font("Times New Roman", "Italic", isItalic: true),
        Font("Segoe UI", category: FontFamilyCategory.SansSerif),
        Font("Inter", "Regular", origin: FontOrigin.Bundled, category: FontFamilyCategory.SansSerif),
        Font("Missing Script", category: FontFamilyCategory.Script, available: false)
    });

    [Fact]
    public void Catalogue_ResolvesAnExactFamilyAndStyle()
    {
        var resolution = Catalogue().Resolve("Times New Roman", "Bold");
        Assert.True(resolution.IsExact);
        Assert.True(resolution.Font.IsBold);
    }

    [Fact]
    public void Catalogue_PrefersARegularUprightWhenNoStyleIsAskedFor()
    {
        var resolution = Catalogue().Resolve("Times New Roman");
        Assert.True(resolution.IsExact);
        Assert.False(resolution.Font.IsBold);
        Assert.False(resolution.Font.IsItalic);
    }

    [Fact]
    public void Catalogue_SubstitutesAndSaysSoWhenTheFamilyIsMissing()
    {
        var resolution = Catalogue().Resolve("Papyrus");
        Assert.True(resolution.WasSubstituted);
        Assert.NotNull(resolution.Reason);
        Assert.Contains("Papyrus", resolution.Reason!, StringComparison.Ordinal);
        Assert.True(resolution.Font.IsAvailable);
    }

    [Fact]
    public void Catalogue_SubstitutesWhenTheRequestedFontIsPresentButUnavailable()
    {
        var resolution = Catalogue().Resolve("Missing Script");
        Assert.True(resolution.WasSubstituted);
        Assert.NotNull(resolution.Requested);
        Assert.Equal("Missing Script", resolution.Requested!.FamilyName);
        Assert.True(resolution.Font.IsAvailable);
    }

    [Fact]
    public void Catalogue_PrefersTheBundledFallbackOverAnArbitraryFont()
    {
        var resolution = Catalogue().Resolve("Papyrus");
        Assert.Equal("Inter", resolution.Font.FamilyName);
    }

    [Fact]
    public void Catalogue_ReportsTheFallbackAsUnavailableWhenNothingIsAvailable()
    {
        // The honest answer when a machine has no usable fonts: the caller must check IsAvailable before generating.
        var catalogue = new FontCatalogue(new[] { Font("Times New Roman", available: false) });
        var resolution = catalogue.Resolve("Anything");
        Assert.True(resolution.WasSubstituted);
        Assert.False(resolution.Font.IsAvailable);
    }

    [Fact]
    public void Catalogue_SearchIsCaseAndSpaceInsensitive()
    {
        var results = Catalogue().Search("newroman");
        Assert.NotEmpty(results);
        Assert.All(results, font => Assert.Equal("Times New Roman", font.FamilyName));
    }

    [Fact]
    public void Catalogue_SearchFiltersByCategory()
    {
        var results = Catalogue().Search(null, FontFamilyCategory.SansSerif);
        Assert.NotEmpty(results);
        Assert.All(results, font => Assert.Equal(FontFamilyCategory.SansSerif, font.Category));
    }

    [Fact]
    public void Catalogue_AvailableExcludesMissingFonts()
    {
        var catalogue = Catalogue();
        Assert.DoesNotContain(catalogue.Available, font => !font.IsAvailable);
        Assert.Contains(catalogue.All, font => !font.IsAvailable);
    }

    [Fact]
    public void Catalogue_ABundledFontCannotBeShadowedByASystemFontOfTheSameName()
    {
        var catalogue = new FontCatalogue(new[]
        {
            Font("Inter", "Regular", origin: FontOrigin.Bundled),
            Font("Inter", "Regular", origin: FontOrigin.SystemInstalled)
        });
        var resolution = catalogue.Resolve("Inter");
        Assert.Equal(FontOrigin.Bundled, resolution.Font.Origin);
    }

    // -------------------------------------------------------------------------------------------------------------
    // Licensing
    // -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Licensing_ASystemFontMayBeUsedButNotRedistributed()
    {
        var system = Font();
        Assert.True(system.AllowsDesignUse);
        Assert.False(system.IsRedistributable);
    }

    [Fact]
    public void Licensing_OnlyABundledFontMayBeRedistributed()
    {
        Assert.True(Font(origin: FontOrigin.Bundled).IsRedistributable);
        Assert.False(Font(origin: FontOrigin.UserSupplied).IsRedistributable);
    }

    [Fact]
    public void Licensing_AFontWithAControlCharacterInItsPathIsRefused()
    {
        Assert.Throws<DomainValidationException>(() =>
            new FontDescriptor("Bad", "Regular", FontFamilyCategory.Serif, FontOrigin.UserSupplied,
                filePath: "C:\\fonts\\bad\u0001.ttf"));
    }

    // -------------------------------------------------------------------------------------------------------------
    // Editability
    // -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Editing_NewContentKeepsEveryTypographicSetting()
    {
        var original = new JewelleryText("Ava", Font(), sizeMillimeters: 6d, trackingMillimeters: 0.2d,
            alignment: TextAlignment.Left, rotationDegrees: 15d, isUppercase: true);

        var edited = original.WithContent("Grace");

        Assert.Equal("Grace", edited.Content);
        Assert.Equal(original.SizeMillimeters, edited.SizeMillimeters);
        Assert.Equal(original.TrackingMillimeters, edited.TrackingMillimeters);
        Assert.Equal(original.Alignment, edited.Alignment);
        Assert.Equal(original.RotationDegrees, edited.RotationDegrees);
        Assert.Equal("GRACE", edited.Applied);
    }

    [Fact]
    public void Editing_NewFontKeepsTheWordsAndLayout()
    {
        var edited = Text().WithFont(Font("Segoe UI", category: FontFamilyCategory.SansSerif));
        Assert.Equal("Ava", edited.Content);
        Assert.Equal("Segoe UI", edited.Font.FamilyName);
    }

    [Fact]
    public void Editing_ResizingValidatesAgainstTheNewSize()
    {
        var text = Text(size: 5d);
        Assert.Throws<DomainValidationException>(() => text.WithSize(0.4d));
    }

    [Fact]
    public void Editing_IsImmutableSoAnUndoStackCanHoldEveryState()
    {
        var first = Text();
        var second = first.WithSize(8d);
        Assert.Equal(5d, first.SizeMillimeters, 6);
        Assert.Equal(8d, second.SizeMillimeters, 6);
        Assert.NotSame(first, second);
    }

    [Fact]
    public void LineHeight_IncludesTheUsersExtraLeading()
    {
        var text = new JewelleryText("Ava\nGrace", Font(), sizeMillimeters: 10d, lineSpacingMillimeters: 2d);
        Assert.Equal(10d * 1.25d + 2d, text.LineHeightMillimeters, 6);
    }

    [Fact]
    public void TrackingEm_IsTheRatioOfSpacingToSize()
    {
        var text = new JewelleryText("Ava", Font(), sizeMillimeters: 4d, trackingMillimeters: 1d);
        Assert.Equal(0.25d, text.TrackingEm, 6);
    }

    // -------------------------------------------------------------------------------------------------------------
    // Lettering presets
    // -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Presets_CoverTheRequestedStyles()
    {
        var ids = LetteringPresets.All.Select(preset => preset.Id).ToArray();
        foreach (var expected in new[] { "elegant", "classic", "modern", "minimal", "vintage", "decorative" })
            Assert.Contains(expected, ids);
    }

    [Fact]
    public void Presets_DeclareASizeTheirOwnSpacingCanLiveWithin()
    {
        // A preset whose tracking exceeds its size would throw on construction, so this guards the catalogue itself.
        foreach (var preset in LetteringPresets.All)
        {
            Assert.True(Math.Abs(preset.TrackingMillimeters) <= preset.SizeMillimeters,
                $"{preset.Id} tracking exceeds its size");

            var text = new JewelleryText("Ava", Font(preset.PreferredFamily), preset.SizeMillimeters,
                preset.TrackingMillimeters, isUppercase: preset.Uppercase);
            Assert.NotNull(text);
        }
    }

    [Fact]
    public void Presets_AreFoundByIdCaseInsensitively()
    {
        Assert.NotNull(LetteringPresets.Find("ELEGANT"));
        Assert.Null(LetteringPresets.Find("nonesuch"));
    }
}

/// <summary>
/// Tests for glyph flattening and solid construction. These are the checks that decide whether a letter is manufacturable:
/// a counter must be a real hole, the body must be closed and correctly oriented, and the volume must equal the analytic
/// area times the depth.
///
/// The winding and conformity laws exercised here were established numerically outside this test suite — a Python mirror of
/// the same construction, mutation-tested against six deliberate regressions, including the cap-orientation bug that passes
/// at z = 0..d and fails at every other placement. They are asserted here so the C# cannot drift from them silently.
/// </summary>
public sealed class TextGeometryTests
{
    private static readonly OutlinePoint[] Square =
    {
        new(0, 0), new(10, 0), new(10, 10), new(0, 10)
    };

    private static readonly OutlinePoint[] Counter =
    {
        new(3, 3), new(3, 7), new(7, 7), new(7, 3)
    };

    private static GlyphGeometry.NestedContour Contour(IReadOnlyList<OutlinePoint> points, int depth) =>
        new(points, depth, OutlineGeometry.SignedArea(points));

    /// <summary>
    /// Builds the solid the same way <see cref="TextSolidBuilder"/> does. The public entry point needs a laid-out text and a
    /// real font; these tests are about the meshing law, so they drive the geometry directly through a font built from the
    /// contours under test. That keeps the assertions about the law rather than about font parsing.
    /// </summary>
    private static LetteringResult BuildFromContours(
        IReadOnlyList<GlyphGeometry.NestedContour> contours, double depth, bool recessed = false)
    {
        var font = new ContourFont(contours);
        var layout = TextLayoutEngine.Layout(TextFor(), font);
        return recessed
            ? TextSolidBuilder.BuildRecessed(layout, font, depth)
            : TextSolidBuilder.BuildRaised(layout, font, depth);
    }

    /// <summary>
    /// The text under test: one capital A at 10 mm. With 1000 units per em that is 0.01 mm per font unit, so the 10 x 10
    /// unit shapes used below are 0.1 x 0.1 mm and the 4 x 4 counter is 0.04 x 0.04 mm — dimensions a jeweller would call
    /// plausible, which is the point of using them rather than unit cube.
    /// </summary>
    private static JewelleryText TextFor()
    {
        var font = new FontDescriptor("Test", "Regular", FontFamilyCategory.SansSerif, FontOrigin.Bundled);
        return new JewelleryText("A", font, sizeMillimeters: 10d);
    }

    [Fact]
    public void Flatten_RejectsAToleranceOutsideTheSupportedRange()
    {
        var contour = new GlyphContour(new[] { new GlyphPoint(0, 0, true), new GlyphPoint(10, 0, true) });
        Assert.Throws<DomainValidationException>(() => GlyphGeometry.Flatten(contour, 10d, 1000d, 0d, 0d, 0.0001d));
        Assert.Throws<DomainValidationException>(() => GlyphGeometry.Flatten(contour, 10d, 1000d, 0d, 0d, 1d));
    }

    [Fact]
    public void Flatten_RejectsANonPositiveEmSize()
    {
        var contour = new GlyphContour(new[] { new GlyphPoint(0, 0, true), new GlyphPoint(10, 0, true) });
        Assert.Throws<DomainValidationException>(() => GlyphGeometry.Flatten(contour, 0d, 1000d, 0d, 0d, 0.01d));
    }

    [Fact]
    public void FlattenGlyph_ClassifiesACounterAsDepthOneRegardlessOfItsWinding()
    {
        // A font may wind a counter either way. Nesting depth is what makes it a hole.
        foreach (var counter in new[] { Counter, Counter.Reverse().ToArray() })
        {
            var nested = GlyphGeometry.FlattenGlyph(
                new ContourGlyph(Square, counter), emMillimeters: 10d, unitsPerEm: 1000d,
                originX: 0d, originY: 0d, tolerance: 0.01d);

            Assert.Equal(2, nested.Count);
            var outer = nested.Single(contour => contour.IsOuter);
            var hole = nested.Single(contour => !contour.IsOuter);
            Assert.Equal(0, outer.Depth);
            Assert.Equal(1, hole.Depth);
        }
    }

    [Fact]
    public void BuildRaised_RefusesANegativeDepthRatherThanInvertingTheSolid()
    {
        var contours = new[] { Contour(Square, 0) };
        Assert.Throws<DomainValidationException>(() => BuildFromContours(contours, -1d));
    }

    [Fact]
    public void BuildRaised_RefusesADepthBelowTheMinimum()
    {
        var contours = new[] { Contour(Square, 0) };
        Assert.Throws<DomainValidationException>(() => BuildFromContours(contours, 0.001d));
    }

    [Fact]
    public void BuildRaised_ProducesAClosedLetterWithTheAnalyticVolume()
    {
        var contours = new[] { Contour(Square, 0) };
        var result = BuildFromContours(contours, 1d);

        Assert.Single(result.Letters);
        var mesh = result.Letters[0].Mesh;
        Assert.True(mesh.IsClosedManifold(), "the letter must be a closed manifold");
        Assert.True(mesh.HasNoDegenerateTriangles(), "the letter must have no zero-area faces");
        Assert.True(mesh.IsOutwardWound(), "the letter must be wound outward or Rhino rejects the Brep");
        // 10 x 10 font units at 0.01 mm per unit is 0.1 x 0.1 mm; times 1 mm depth.
        Assert.Equal(0.1d * 0.1d * 1d, mesh.VolumeCubicMillimeters(), 6);
    }

    [Fact]
    public void BuildRaised_TheCounterIsARealHoleNotAFilledFace()
    {
        // This is the requirement that separates real lettering from the placeholder bars this replaces. A filled counter
        // has the same silhouette and a different volume, which is why the assertion is on the volume.
        var contours = new[] { Contour(Square, 0), Contour(Counter, 1) };
        var result = BuildFromContours(contours, 1d);

        Assert.Single(result.Letters);
        var mesh = result.Letters[0].Mesh;
        Assert.True(mesh.IsClosedManifold());
        Assert.True(mesh.IsOutwardWound());
        // (10x10 - 4x4) font units at 0.01 mm per unit, times 1 mm depth.
        var expected = (100d - 16d) * 0.01d * 0.01d * 1d;
        Assert.Equal(expected, mesh.VolumeCubicMillimeters(), 10);
        // A filled counter would give the outer area alone, which is 84/100 of nothing subtracted - 19% too much metal.
        Assert.NotEqual(100d * 0.01d * 0.01d * 1d, mesh.VolumeCubicMillimeters(), 10);
    }

    [Fact]
    public void BuildRaised_VolumeIsIndependentOfWhereThePieceSitsInZ()
    {
        // The check that found the real defect. Identically wound caps give the right volume for a piece spanning z = 0..d
        // and the wrong volume for every other placement, so a single placement test passes a body Rhino would reject.
        var contours = new[] { Contour(Square, 0), Contour(Counter, 1) };
        var raised = BuildFromContours(contours, 1d);
        var recessed = BuildFromContours(contours, 1d, recessed: true);

        Assert.Equal(
            Math.Abs(raised.Letters[0].Mesh.VolumeCubicMillimeters()),
            Math.Abs(recessed.Letters[0].Mesh.VolumeCubicMillimeters()), 10);
    }

    [Fact]
    public void BuildRecessed_ProducesAClosedCutterBelowTheSurface()
    {
        var contours = new[] { Contour(Square, 0) };
        var result = BuildFromContours(contours, 2d, recessed: true);

        var mesh = result.Letters[0].Mesh;
        Assert.True(mesh.IsClosedManifold());
        var bounds = mesh.Bounds();
        Assert.Equal(-2d, bounds.MinZ, 9);
        Assert.Equal(0d, bounds.MaxZ, 9);
    }

    [Fact]
    public void BuildRaised_ANarrowCounterStillBuildsWatertight()
    {
        // Real serifs produce stems a fraction of a millimetre apart. A vertex welding tolerance coarser than the feature
        // collapses the two walls into one and the surface either opens or folds.
        var narrow = new[]
        {
            new OutlinePoint(4.98, 0.4), new OutlinePoint(5.02, 0.4),
            new OutlinePoint(5.02, 2.6), new OutlinePoint(4.98, 2.6)
        };
        var contours = new[] { Contour(Square, 0), Contour(narrow, 1) };
        var result = BuildFromContours(contours, 1d);

        Assert.Single(result.Letters);
        Assert.True(result.Letters[0].Mesh.IsClosedManifold());
        Assert.True(result.Letters[0].Mesh.IsOutwardWound());
    }

    [Fact]
    public void BuildRaised_IsDeterministic()
    {
        var contours = new[] { Contour(Square, 0), Contour(Counter, 1) };
        var first = BuildFromContours(contours, 1d).Letters[0].Mesh;
        var second = BuildFromContours(contours, 1d).Letters[0].Mesh;
        Assert.Equal(first.Vertices, second.Vertices);
        Assert.Equal(first.TriangleIndices, second.TriangleIndices);
    }

    [Fact]
    public void BuildRaised_ALetterReportsTheCharacterItDrawsSoItStaysSelectable()
    {
        var contours = new[] { Contour(Square, 0) };
        var result = BuildFromContours(contours, 1d);
        Assert.Equal("A", result.Letters[0].Text);
        Assert.Equal('A', result.Letters[0].CodePoint);
    }

    [Fact]
    public void Combined_KeepsLettersAsSeparateShellsRatherThanWeldingThem()
    {
        // Welding two touching letters produces a non-manifold body. The union is Rhino's job, and it reports success.
        var contours = new[] { Contour(Square, 0) };
        var result = BuildFromContours(contours, 1d);
        var combined = result.Combined;
        Assert.True(combined.IsClosedManifold());
        Assert.Equal(result.Letters[0].Mesh.TriangleIndices.Count, combined.TriangleIndices.Count);
    }

    /// <summary>A font whose single glyph is a fixed set of contours, for driving the meshing law directly.</summary>
    private sealed class ContourFont : IFontOutlineSource
    {
        private readonly IReadOnlyList<GlyphGeometry.NestedContour> _contours;

        public ContourFont(IReadOnlyList<GlyphGeometry.NestedContour> contours) => _contours = contours;

        public FontMetrics Metrics { get; } = new(1000, 800, -200, 0, 700, 500, -100, 50);

        public string FaceName => "ContourFont";

        public GlyphOutline? GetGlyph(int codePoint) => new ContourGlyph(_contours);

        public double GetKerning(int leftCodePoint, int rightCodePoint) => 0d;

        public bool HasGlyph(int codePoint) => true;
    }

    /// <summary>A glyph assembled from contours that are already in millimetre-scale font units.</summary>
    private sealed class ContourGlyph : GlyphOutline
    {
        public ContourGlyph(IReadOnlyList<GlyphGeometry.NestedContour> contours)
            : base(65, ToGlyph(contours), advanceWidth: 600, leftSideBearing: 0,
                boundsMinX: 0, boundsMinY: 0, boundsMaxX: 1000, boundsMaxY: 1000, glyphIndex: 1)
        {
        }

        public ContourGlyph(IReadOnlyList<OutlinePoint> outer, IReadOnlyList<OutlinePoint> inner)
            : this(new[] { Contour(outer, 0), Contour(inner, 1) })
        {
        }

        private static IReadOnlyList<GlyphContour> ToGlyph(IReadOnlyList<GlyphGeometry.NestedContour> contours) =>
            contours
                .Select(contour => new GlyphContour(
                    contour.Points.Select(point => new GlyphPoint(point.X, point.Y, true)).ToArray()))
                .ToArray();

        private static GlyphGeometry.NestedContour Contour(IReadOnlyList<OutlinePoint> points, int depth) =>
            new(points, depth, OutlineGeometry.SignedArea(points));
    }
}

/// <summary>
/// Tests for 2D curve generation and the contour-defect checks that have to pass before anything is extruded.
/// </summary>
public sealed class TextCurveTests
{
    private static OutlinePoint[] Square => new[]
    {
        new OutlinePoint(0, 0), new OutlinePoint(10, 0), new OutlinePoint(10, 10), new OutlinePoint(0, 10)
    };

    private static TextCurve Curve(string letter, IReadOnlyList<OutlinePoint> points, int depth = 0) =>
        new(letter, letter[0], points, depth,
            new TextCurveSource("A", "Test|Regular", "Test", 5d, 0d, 0d, 0d,
                TextAlignment.Centre, TextBaseline.Baseline, 0d, false, 0.01d));

    [Fact]
    public void Validate_ACleanSquareIsNotFlagged()
    {
        // A validator that flags clean geometry trains the user to ignore it, and then the real defect goes unread.
        Assert.Empty(TextCurveBuilder.Validate(new[] { Curve("A", Square) }));
    }

    [Fact]
    public void Validate_ACircleSampledFinelyIsNotFlagged()
    {
        var circle = Enumerable.Range(0, 64)
            .Select(index => new OutlinePoint(5d * Math.Cos(2d * Math.PI * index / 64d),
                5d * Math.Sin(2d * Math.PI * index / 64d)))
            .ToArray();
        Assert.Empty(TextCurveBuilder.Validate(new[] { Curve("O", circle) }));
    }

    [Fact]
    public void SelfIntersects_ABowTieIsDetected()
    {
        var bowTie = new[]
        {
            new OutlinePoint(0, 0), new OutlinePoint(10, 10), new OutlinePoint(10, 0), new OutlinePoint(0, 10)
        };
        Assert.True(TextCurveBuilder.SelfIntersects(bowTie));
    }

    [Fact]
    public void SelfIntersects_ASpikeIsDetected()
    {
        var spike = new[]
        {
            new OutlinePoint(0, 0), new OutlinePoint(10, 0), new OutlinePoint(10, 10),
            new OutlinePoint(5, -5), new OutlinePoint(0, 10)
        };
        Assert.True(TextCurveBuilder.SelfIntersects(spike));
    }

    [Fact]
    public void SelfIntersects_ACollinearMidpointIsNotACrossing()
    {
        // Fonts routinely place a point in the middle of a straight edge; flagging that would flag almost every glyph.
        var collinear = new[]
        {
            new OutlinePoint(0, 0), new OutlinePoint(5, 0), new OutlinePoint(10, 0),
            new OutlinePoint(10, 10), new OutlinePoint(0, 10)
        };
        Assert.False(TextCurveBuilder.SelfIntersects(collinear));
    }

    [Fact]
    public void Validate_ADuplicatePointIsAnError()
    {
        var doubled = new[]
        {
            new OutlinePoint(0, 0), new OutlinePoint(10, 0), new OutlinePoint(10, 0), new OutlinePoint(10, 10)
        };
        var issues = TextCurveBuilder.Validate(new[] { Curve("A", doubled) });
        Assert.Contains(issues, issue => issue.Code == "text.curve.duplicate_point");
    }

    [Fact]
    public void Validate_AnOrphanCounterIsDetected()
    {
        var counter = new[]
        {
            new OutlinePoint(20, 0), new OutlinePoint(24, 0), new OutlinePoint(24, 4), new OutlinePoint(20, 4)
        };
        var issues = TextCurveBuilder.Validate(new[] { Curve("O", Square, 0), Curve("O", counter, 1) });
        Assert.Contains(issues, issue => issue.Code == "text.curve.displaced_counter");
    }

    [Fact]
    public void Validate_AProperlyNestedCounterIsAccepted()
    {
        var counter = new[]
        {
            new OutlinePoint(3, 3), new OutlinePoint(3, 7), new OutlinePoint(7, 7), new OutlinePoint(7, 3)
        };
        var issues = TextCurveBuilder.Validate(new[] { Curve("O", Square, 0), Curve("O", counter, 1) });
        Assert.DoesNotContain(issues, issue => issue.Severity == GeometryValidationSeverity.Error);
    }

    [Fact]
    public void Validate_ARepeatedContourIsWarnedAboutBecauseItWouldCutTwice()
    {
        var issues = TextCurveBuilder.Validate(new[] { Curve("A", Square), Curve("B", Square) });
        Assert.Contains(issues, issue => issue.Code == "text.curve.duplicate");
    }

    [Fact]
    public void JoinCoincident_TwoPiecesSharingAVertexJoinIntoOne()
    {
        var left = new[]
        {
            new OutlinePoint(5, 0), new OutlinePoint(0, 0), new OutlinePoint(2.5, 1.2)
        };
        var right = new[]
        {
            new OutlinePoint(5, 0), new OutlinePoint(10, 0), new OutlinePoint(7.5, 1.2)
        };
        var (curves, joined) = TextCurveBuilder.JoinCoincident(new[] { Curve("A", left), Curve("A", right) });
        Assert.Equal(1, curves.Count);
        Assert.Equal(1, joined);
    }

    [Fact]
    public void JoinCoincident_DistantPiecesAreLeftAlone()
    {
        var near = Square;
        var far = Square.Select(point => new OutlinePoint(point.X + 40d, point.Y)).ToArray();
        var (curves, joined) = TextCurveBuilder.JoinCoincident(new[] { Curve("A", near), Curve("A", far) });
        Assert.Equal(2, curves.Count);
        Assert.Equal(0, joined);
    }

    [Fact]
    public void Curve_CarriesItsSourceParametersSoItStaysEditable()
    {
        // This is the difference between an editable text curve and a polyline: the source must be recoverable.
        var curve = Curve("A", Square);
        Assert.Equal("A", curve.Letter);
        Assert.Equal("Test|Regular", curve.Source.FontId);
        Assert.Equal(5d, curve.Source.SizeMillimeters);
        Assert.True(curve.IsOuter);
        Assert.True(curve.IsCounterClockwise);
    }

    [Fact]
    public void Curve_DepthDeterminesOuterVersusCounter()
    {
        Assert.True(Curve("A", Square, 0).IsOuter);
        Assert.False(Curve("A", Square, 1).IsOuter);
        Assert.True(Curve("A", Square, 2).IsOuter);
    }

    [Fact]
    public void Curve_RefusesTooFewPoints()
    {
        var line = new[] { new OutlinePoint(0, 0), new OutlinePoint(1, 0) };
        Assert.Throws<DomainValidationException>(() => Curve("A", line));
    }
}
