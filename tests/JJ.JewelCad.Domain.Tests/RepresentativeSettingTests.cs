using JJ.JewelCad.Domain.Manufacturing;
using Xunit;

namespace JJ.JewelCad.Domain.Tests;

/// <summary>
/// Representative stone-setting scenarios, one per jewellery category.
///
/// Task 05 asks for tests over a representative ring, pendant, earring and bracelet. What actually matters about those
/// categories for setting validation is not the metal — it is how the stones are distributed and what each one is held by:
///
/// - a **ring** has one centre stone and often a row of side stones whose gaps matter most;
/// - a **pendant** has a single stone where the bail clearance is the risk;
/// - an **earring** pair has two small matched stones where the prong count is at its minimum;
/// - a **bracelet** has a long run of stones where the worst gap anywhere in the run decides the piece.
///
/// These fixtures encode exactly those properties, with the numbers chosen so that a correct engine passes and a plausible
/// wrong one fails. Each states what makes it representative, so a reader can judge the fixture rather than trusting it.
/// </summary>
public sealed class RepresentativeSettingTests
{
    // ---------------------------------------------------------------- the four categories

    /// <summary>
    /// A solitaire ring: one 6.5 mm round centre stone in four prongs, with a row of six 1.8 mm side stones.
    ///
    /// Representative because the centre stone is comfortably set and the side stones are not: the pavé gaps are tight
    /// enough that a worst-case aggregation over the whole piece has to find the side stones rather than the centre.
    /// </summary>
    private static IReadOnlyList<StoneSettingFacts> SolitaireRing() => new[]
    {
        new StoneSettingFacts(
            "ring.centre", "prong", stoneDiameterMillimeters: 6.5d, stoneHeightMillimeters: 3.9d,
            prongCount: 4, prongDiameterMillimeters: 0.85d,
            seatBearingSquareMillimeters: 0.32d, seatCoverageFraction: 0.22d, seatDepthMillimeters: 1.1d,
            minimumRadialWallMillimeters: 1.1d, gapToNextStoneMillimeters: 0.40d,
            gapToNeighbouringGeometryMillimeters: 0.35d),

        new StoneSettingFacts(
            "ring.side.1", "pave", stoneDiameterMillimeters: 1.8d, stoneHeightMillimeters: 1.2d,
            prongCount: 4, prongDiameterMillimeters: 0.45d,
            seatBearingSquareMillimeters: 0.055d, seatCoverageFraction: 0.18d, seatDepthMillimeters: 0.45d,
            minimumRadialWallMillimeters: 0.85d, gapToNextStoneMillimeters: 0.14d,
            gapToNeighbouringGeometryMillimeters: 0.30d)
    };

    /// <summary>
    /// A pendant: a single 8 mm pear in a bezel, where the bail is close enough to the bezel that geometry clearance is
    /// the binding constraint rather than the stone's own setting.
    /// </summary>
    private static IReadOnlyList<StoneSettingFacts> BezelPendant() => new[]
    {
        new StoneSettingFacts(
            "pendant.pear", "bezel", stoneDiameterMillimeters: 8.0d, stoneHeightMillimeters: 5.4d,
            bezelWallMillimeters: 0.75d,
            seatBearingSquareMillimeters: 0.42d, seatCoverageFraction: 0.35d, seatDepthMillimeters: 1.6d,
            minimumRadialWallMillimeters: 0.9d,
            gapToNeighbouringGeometryMillimeters: 0.12d)
    };

    /// <summary>
    /// A pair of stud earrings: two matched 4 mm stones at the minimum prong count of three.
    ///
    /// Representative because a pair must match — the same stone in two different settings is a defect the customer sees.
    /// Both stones carry identical facts here, and the test asserts the aggregation produces the same answer whichever order
    /// they are supplied in.
    /// </summary>
    private static (StoneSettingFacts Left, StoneSettingFacts Right) StudEarrings() => (
        new StoneSettingFacts(
            "earring.left", "prong", stoneDiameterMillimeters: 4.0d, stoneHeightMillimeters: 2.6d,
            prongCount: 3, prongDiameterMillimeters: 0.60d,
            seatBearingSquareMillimeters: 0.16d, seatCoverageFraction: 0.20d, seatDepthMillimeters: 0.85d,
            minimumRadialWallMillimeters: 0.8d),
        new StoneSettingFacts(
            "earring.right", "prong", stoneDiameterMillimeters: 4.0d, stoneHeightMillimeters: 2.6d,
            prongCount: 3, prongDiameterMillimeters: 0.60d,
            seatBearingSquareMillimeters: 0.16d, seatCoverageFraction: 0.20d, seatDepthMillimeters: 0.85d,
            minimumRadialWallMillimeters: 0.8d));

    /// <summary>
    /// A tennis bracelet: twenty-four 2.5 mm stones in a continuous run.
    ///
    /// Representative because the piece's acceptability is decided by the single tightest link, not the average. Nineteen
    /// stones are generously spaced and one is tight; a correct aggregation reports the tight one.
    /// </summary>
    private static IReadOnlyList<StoneSettingFacts> TennisBracelet()
    {
        var stones = new List<StoneSettingFacts>(24);
        for (var index = 0; index < 24; index++)
        {
            // One stone is closer to its neighbour than the rest; a worst-case engine has to find it.
            var gap = index == 11 ? 0.06d : 0.28d;
            stones.Add(new StoneSettingFacts(
                $"bracelet.link.{index:000}", "channel", stoneDiameterMillimeters: 2.5d, stoneHeightMillimeters: 1.7d,
                seatBearingSquareMillimeters: 0.09d, seatCoverageFraction: 0.30d, seatDepthMillimeters: 0.7d,
                minimumRadialWallMillimeters: 0.95d, channelWidthMillimeters: 1.1d,
                gapToNextStoneMillimeters: gap, gapToNeighbouringGeometryMillimeters: 0.32d));
        }
        return stones;
    }

    // ---------------------------------------------------------------- the aggregation finds the worst stone

    [Fact]
    public void A_ring_reports_the_side_stone_not_the_generous_centre()
    {
        var subject = new InspectionSubject("ring-1", "ring");
        var (result, _) = StoneSettingValidator.Apply(subject, SolitaireRing());

        // The centre stone is 6.5 mm with 0.85 mm prongs and a 0.32 mm2 bearing. The side stone is smaller on every
        // measure. If the aggregation reported the centre, a tight pavé row would pass on its neighbour's numbers.
        Assert.Equal(0.055d, result.Value("setting.seatBearingSquareMillimeters")!.Value, 6);
        Assert.Equal(0.45d, result.Value("setting.prongDiameterMillimeters")!.Value, 6);
        Assert.Equal(0.14d, result.Value("clearance.stoneToStoneMillimeters")!.Value, 6);
    }

    [Fact]
    public void A_pendant_bezel_is_measured_by_its_own_wall_not_a_prong_minimum()
    {
        var subject = new InspectionSubject("pendant-1", "pendant");
        var (result, findings) = StoneSettingValidator.Apply(subject, BezelPendant());

        Assert.Equal(0.75d, result.Value("setting.bezelWallMillimeters")!.Value, 6);
        // There are no prongs on a bezel, so there must be no prong measurement at all rather than a zero.
        Assert.False(result.Has("setting.prongDiameterMillimeters"));
        // 0.12 mm is thinner than any casting clearance profile would allow, but it is a real measurement and is reported.
        Assert.Equal(0.12d, result.Value("clearance.stoneToStoneMillimeters")!.Value, 6);
        Assert.DoesNotContain(findings, finding => finding.Severity == ValidationSeverity.Error);
    }

    [Fact]
    public void An_earring_pair_aggregates_identically_in_either_order()
    {
        var (left, right) = StudEarrings();

        var forward = StoneSettingValidator.Apply(new InspectionSubject("e1", "earring"), new[] { left, right });
        var reverse = StoneSettingValidator.Apply(new InspectionSubject("e2", "earring"), new[] { right, left });

        // Two runs of the same pair must agree, or a report depends on the order the objects happened to be selected in.
        Assert.Equal(
            forward.Subject.Value("setting.prongDiameterMillimeters")!.Value,
            reverse.Subject.Value("setting.prongDiameterMillimeters")!.Value, 12);
        Assert.Equal(
            forward.Subject.Value("setting.seatBearingSquareMillimeters")!.Value,
            reverse.Subject.Value("setting.seatBearingSquareMillimeters")!.Value, 12);
    }

    [Fact]
    public void A_bracelet_reports_the_tightest_link_of_twenty_four()
    {
        var subject = new InspectionSubject("bracelet-1", "bracelet");
        var (result, _) = StoneSettingValidator.Apply(subject, TennisBracelet());

        // 23 links are 0.28 mm apart; one is 0.06 mm. An average would report about 0.27 and hide the one that matters.
        Assert.Equal(0.06d, result.Value("clearance.stoneToStoneMillimeters")!.Value, 6);
        // And the count is recorded, so a reader knows the answer came from 24 stones rather than one.
        Assert.Equal(24d, result.Value("setting.stoneCount")!.Value, 6);
    }

    // ---------------------------------------------------------------- a clean piece produces no errors

    [Fact]
    public void Representative_pieces_produce_no_setting_errors()
    {
        // Every fixture above is a piece a jeweller would consider correctly set. A negative gap or a collision anywhere
        // would be a fixture bug, and this is the check that would catch it.
        foreach (var (name, stones) in new (string, IReadOnlyList<StoneSettingFacts>)[]
                 {
                     ("ring", SolitaireRing()),
                     ("pendant", BezelPendant()),
                     ("earring", new[] { StudEarrings().Left, StudEarrings().Right }),
                     ("bracelet", TennisBracelet())
                 })
        {
            var (_, findings) = StoneSettingValidator.Apply(new InspectionSubject(name, name), stones);
            Assert.True(
                findings.All(finding => finding.Severity != ValidationSeverity.Error),
                $"{name} produced an error: {string.Join("; ", findings.Where(f => f.Severity == ValidationSeverity.Error).Select(f => f.RuleId))}");
        }
    }

    [Fact]
    public void A_collapsed_pave_row_is_always_an_error_whatever_the_profile()
    {
        // Overlapping stones are not a matter of workshop guidance: the metal cannot exist where two stones claim it.
        var collapsed = new[]
        {
            new StoneSettingFacts(
                "pave.overlap", "pave", stoneDiameterMillimeters: 2.0d, stoneHeightMillimeters: 1.4d,
                prongCount: 4, prongDiameterMillimeters: 0.45d,
                seatBearingSquareMillimeters: 0.07d, seatCoverageFraction: 0.2d, seatDepthMillimeters: 0.5d,
                minimumRadialWallMillimeters: 0.9d, gapToNextStoneMillimeters: -0.15d)
        };

        var (_, findings) = StoneSettingValidator.Apply(new InspectionSubject("pave", "ring"), collapsed);
        var collision = findings.FirstOrDefault(finding => finding.RuleId == "setting.stone_collision");

        Assert.NotNull(collision);
        Assert.Equal(ValidationSeverity.Error, collision!.Severity);
        Assert.Contains("0.15", collision.Message);
    }

    [Fact]
    public void An_empty_selection_is_a_coverage_note_not_a_pass()
    {
        var (result, findings) = StoneSettingValidator.Apply(
            new InspectionSubject("empty", "ring"), Array.Empty<StoneSettingFacts>());

        var note = findings.FirstOrDefault(finding => finding.RuleId == "setting.none");
        Assert.NotNull(note);
        Assert.Contains("not a pass", note!.Message);
        // No stone count is recorded, because no stones were seen.
        Assert.False(result.Has("setting.stoneCount")); // the empty-selection case never sets it
    }
}
