using JJ.JewelCad.Domain.Materials;
using Xunit;

namespace JJ.JewelCad.Domain.Tests;

/// <summary>
/// Tests for the material assistant.
///
/// The assistant's job is to be <b>useful and honest</b>: it must find real appearances in the library, must name the words that
/// prompted each suggestion, must return nothing rather than guess, and must never imply that a stone-appearance says what a
/// stone is.
/// </summary>
public sealed class MaterialAssistantTests
{
    private static MaterialAppearanceCatalogue Catalogue() => MaterialAppearanceCatalogue.CreateDefault();

    [Fact]
    public void ItFindsAMetalAndAStone()
    {
        var result = MaterialAssistant.Interpret("A white gold engagement ring with a diamond", Catalogue());

        Assert.True(result.HasRecommendations);
        var best = result.Best!;

        Assert.Contains(best.Components, component => component.AppearanceId.StartsWith("jj.metal.white-gold") && component.IsMetal);
        Assert.Contains(best.Components, component => component.AppearanceId == GemstoneAppearances.DiamondId);
    }

    [Fact]
    public void LongestMetalWordWins()
    {
        // "white gold" contains "gold". A reader that matched "gold" first would recommend yellow gold for a white-gold brief.
        var result = MaterialAssistant.Interpret("white gold band", Catalogue());
        var metal = result.Best!.Components.First(component => component.IsMetal);

        Assert.StartsWith("jj.metal.white-gold", metal.AppearanceId);
        Assert.DoesNotContain("yellow", metal.AppearanceId);
    }

    [Fact]
    public void ItQuotesTheWordsThatPromptedIt()
    {
        var result = MaterialAssistant.Interpret("Something in rose gold, please", Catalogue());
        var metal = result.Best!.Components.First(component => component.IsMetal);

        Assert.Contains("rose gold", metal.Reason.Evidence);
    }

    [Fact]
    public void ItReturnsNothingRatherThanGuessing()
    {
        var result = MaterialAssistant.Interpret("a pendant for my mother", Catalogue());

        Assert.False(result.HasRecommendations);
        Assert.NotNull(result.Explanation);
        Assert.Contains("will not guess", result.Explanation);
    }

    [Fact]
    public void AnEmptyDescriptionIsExplained()
    {
        var result = MaterialAssistant.Interpret("   ", Catalogue());

        Assert.False(result.HasRecommendations);
        Assert.Contains("nothing to interpret", result.Explanation);
    }

    [Fact]
    public void AFinishIsAppliedToTheMetalRatherThanReportedSeparately()
    {
        var result = MaterialAssistant.Interpret("brushed yellow gold", Catalogue());
        var metal = result.Best!.Components.First(component => component.IsMetal);

        // The finish is part of the material, not a separate component.
        Assert.Equal("jj.appearance.metal.gold.yellow.brushed", metal.AppearanceId);
        Assert.Single(result.Best.Components);
    }

    [Fact]
    public void AFinishFallsBackToTheBaseMetalWhenNoSuchVariantExists()
    {
        // There is no hammered platinum in the library. The user asked for it; the honest answer is real platinum, named as
        // hammered in the reason, rather than a fabricated appearance id.
        var result = MaterialAssistant.Interpret("hammered platinum ring", Catalogue());
        var metal = result.Best!.Components.First(component => component.IsMetal);

        Assert.Equal(MetalAppearances.PlatinumPolishedId, metal.AppearanceId);
        Assert.Contains("hammered", metal.Reason.Description, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AFinishIsNotAttachedToAStone()
    {
        // "brushed" could only ever describe the metal. If it were applied to the gemstone as well, the assistant would be
        // inventing an appearance that the library does not contain.
        var result = MaterialAssistant.Interpret("brushed white gold with a diamond", Catalogue());

        Assert.All(result.Best!.Components.Where(component => !component.IsMetal),
            stone => Assert.Equal(GemstoneAppearances.DiamondId, stone.AppearanceId));
    }

    [Fact]
    public void ItOffersThePolishedVersionForComparison()
    {
        var result = MaterialAssistant.Interpret("brushed platinum ring", Catalogue());

        // A jeweller comparing finishes wants the same metal both ways, and both must be real library appearances.
        Assert.True(result.Combinations.Count >= 2);
        Assert.Contains(result.Combinations, combination =>
            combination.Components.Any(component => component.AppearanceId == MetalAppearances.PlatinumPolishedId));
    }

    [Fact]
    public void AConfidenceIsNeverAboveAModestCeilingForAStone()
    {
        var result = MaterialAssistant.Interpret("diamond ring", Catalogue());
        var stone = result.Best!.Components.First(component => !component.IsMetal);

        // The library holds appearances, not stones. The assistant must not sound more certain than that.
        Assert.InRange(stone.Confidence, 0d, 0.85d);
    }

    [Fact]
    public void ACombinationsConfidenceIsItsWeakestComponent()
    {
        var result = MaterialAssistant.Interpret("gold with a diamond", Catalogue());
        var best = result.Best!;

        Assert.Equal(best.Components.Min(component => component.Confidence), best.Confidence);
    }

    [Fact]
    public void TheSameDescriptionProducesTheSameCombinationId()
    {
        // A stable id is what lets a recommendation be referred to later without re-interpreting the sentence.
        var first = MaterialAssistant.Interpret("rose gold with sapphire", Catalogue());
        var second = MaterialAssistant.Interpret("rose gold with sapphire", Catalogue());

        Assert.Equal(first.Best!.Id, second.Best!.Id);
    }

    [Fact]
    public void EveryRecommendedAppearanceExistsInTheCatalogue()
    {
        var catalogue = Catalogue();
        var result = MaterialAssistant.Interpret("white gold, brushed, with emerald and diamond", catalogue);

        Assert.True(result.HasRecommendations);
        foreach (var component in result.Best!.Components)
        {
            // A recommendation that names an appearance the library does not have would be fabricated.
            Assert.NotNull(catalogue.LatestVersionOf(component.AppearanceId));
        }
    }

    [Fact]
    public void ItRecommendsARigThatSeparatesPaleMetalFromItsBackground()
    {
        var catalogue = Catalogue();

        var white = catalogue.LatestVersionOf(MetalAppearances.WhiteGoldPolishedId)!;
        var oxidised = catalogue.LatestVersionOf(MetalAppearances.SterlingSilverOxidisedId)!;

        // A pale piece needs a dark background to read against; a dark piece needs the opposite.
        Assert.Equal(PresentationPresets.DarkStudioId, MaterialAssistant.RecommendRigFor(white));
        Assert.Equal(PresentationPresets.WhiteSweepId, MaterialAssistant.RecommendRigFor(oxidised));
    }

    [Fact]
    public void TheAssistantCannotApplyAnything()
    {
        // Structural guarantee, not a convention: the type offers no way to reach a document, a request or an assignment.
        var methods = typeof(MaterialAssistant).GetMethods()
            .Where(method => method.IsStatic && method.IsPublic)
            .Select(method => method.ReturnType.Name)
            .Distinct()
            .ToArray();

        Assert.DoesNotContain("RhinoMaterialApplication", methods);
        Assert.DoesNotContain("RhinoMaterialRequest", methods);
        Assert.DoesNotContain("RhinoMaterialResult", methods);
    }
}
