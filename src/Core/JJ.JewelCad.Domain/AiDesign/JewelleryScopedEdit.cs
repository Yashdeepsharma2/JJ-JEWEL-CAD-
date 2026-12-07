namespace JJ.JewelCad.Domain.AiDesign;

public enum JewelleryEditTarget { Shank, CentreStone, Setting, Material, ShankAndSetting }

/// <summary>Pure revision and scope check. A returned compilation is a proposal, never execution authority.</summary>
public static class JewelleryScopedEdit
{

    /// <summary>Produces an immutable, reviewable regeneration scope. This is not approval or execution authority.
    /// Centre-stone edits regenerate their dependent setting; material edits affect metal only, never the stone.</summary>
    public static JewelleryScopedEditPlan Plan(JewelleryDesignSpecification before,
        JewelleryDesignSpecification proposed, JewelleryEditTarget target, long expectedRevision, long actualRevision,
        bool assumptionsApproved)
    {
        if (expectedRevision < 0 || expectedRevision != actualRevision) throw new DomainValidationException("Stale document revision; refresh and re-review.");
        return Plan(before, proposed, target, expectedRevision.ToString(System.Globalization.CultureInfo.InvariantCulture),
            actualRevision.ToString(System.Globalization.CultureInfo.InvariantCulture), assumptionsApproved);
    }

    /// <summary>Host revision tokens include document identity; never parse away the document portion.</summary>
    public static JewelleryScopedEditPlan Plan(JewelleryDesignSpecification before,
        JewelleryDesignSpecification proposed, JewelleryEditTarget target, string expectedRevision, string actualRevision,
        bool assumptionsApproved)
    {
        if ((expectedRevision is null || string.IsNullOrWhiteSpace(expectedRevision)) || expectedRevision.Length > 256 || expectedRevision.Any(char.IsControl) ||
            !string.Equals(expectedRevision, actualRevision, StringComparison.Ordinal))
            throw new DomainValidationException("Stale/missing host document revision; refresh and re-review.");
        var compilation = ValidateScope(before, proposed, target, assumptionsApproved);

        _ = JewellerySpecificationCompiler.Compile(before, true);
        var changed = typeof(JewelleryDesignSpecification).GetProperties()
            .Where(p => p.Name != "Assumptions" && p.Name != "Unknowns" && p.Name != "Confidence" &&
                !Equals(p.GetValue(before), p.GetValue(proposed))).Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        if (changed.Length == 0) throw new DomainValidationException("Scoped edit has no dimensional or material change.");
        var prefix = before.DesignId.ToString("N") + "/";
        var roles = target switch {
            JewelleryEditTarget.Shank => new[] { "shank", "setting" },
            JewelleryEditTarget.ShankAndSetting => new[] { "shank", "setting" },
            JewelleryEditTarget.CentreStone => new[] { "centre", "setting" },
            JewelleryEditTarget.Setting => new[] { "setting" },
            JewelleryEditTarget.Material => new[] { "shank", "setting" },
            _ => throw new DomainValidationException("Unknown edit target.")
        };
        return new JewelleryScopedEditPlan(target, expectedRevision, compilation, Array.AsReadOnly(changed),
            Array.AsReadOnly(roles.Select(r => prefix + r).ToArray()),
            Array.AsReadOnly(new[] { "shank", "centre", "setting" }.Except(roles).Select(r => prefix + r).ToArray()));
    }

    public static JewelleryCompilation ValidateProposal(JewelleryDesignSpecification before,
        JewelleryDesignSpecification proposed, JewelleryEditTarget target, long expectedRevision, long actualRevision,
        bool assumptionsApproved)
    {
        if (expectedRevision < 0 || expectedRevision != actualRevision) throw new DomainValidationException("Stale document revision; refresh and re-review.");
        return ValidateScope(before, proposed, target, assumptionsApproved);
    }
    private static JewelleryCompilation ValidateScope(JewelleryDesignSpecification before,
        JewelleryDesignSpecification proposed, JewelleryEditTarget target, bool assumptionsApproved)
    {
        if (before is null || proposed is null) throw new ArgumentNullException(nameof(proposed));
        if (before.DesignId != proposed.DesignId) throw new DomainValidationException("Scoped edit cannot replace design identity.");
        string[] allowed = target switch {
            JewelleryEditTarget.Shank => new[] { "ShankWidthMm", "ShankThicknessMm", "ShankProfile", "TaperRatio" },
            JewelleryEditTarget.CentreStone => new[] { "StoneLengthMm", "StoneWidthMm", "StoneHeightMm", "StoneRotationDegrees", "StoneXmm", "StoneYmm", "StoneGirdleZmm" },
            JewelleryEditTarget.Setting => new[] { "ProngCount", "ProngDiameterMm", "ProngBaseDiameterMm", "ProngHeightMm", "ProngTipLengthMm", "GripMm", "SeatDepthMm", "BearingWidthMm", "GirdleOverlapMm" },
            // Deliberately narrower than the union of arbitrary shank/setting edits: optimizer cannot change style, counts, grip or seat features.
            JewelleryEditTarget.ShankAndSetting => new[] { "ShankWidthMm", "ShankThicknessMm", "TaperRatio", "ProngDiameterMm", "ProngBaseDiameterMm", "ProngHeightMm", "ProngTipLengthMm" },
            JewelleryEditTarget.Material => new[] { "Metal", "PurityFraction" },
            _ => throw new DomainValidationException("Unknown edit target.")
        };
        foreach (var field in typeof(JewelleryDesignSpecification).GetProperties())
        {
            if (allowed.Contains(field.Name) || field.Name == "Assumptions" || field.Name == "Unknowns" || field.Name == "Confidence") continue;
            if (!Equals(field.GetValue(before), field.GetValue(proposed)))
                throw new DomainValidationException($"Scoped edit changed unrelated field {field.Name}.");
        }
        // Stone changes invalidate dependent setting geometry; the returned DAG exposes this regeneration dependency.
        return JewellerySpecificationCompiler.Compile(proposed, assumptionsApproved);
    }
}

/// <summary>A review-only proposal. Stable component IDs refer to the compiler DAG, not arbitrary host object IDs.
/// A host adapter must resolve them uniquely and preserve unaffected object identity before committing.</summary>
public sealed record JewelleryScopedEditPlan(JewelleryEditTarget Target, string ExpectedRevision,
    JewelleryCompilation Compilation, IReadOnlyList<string> ChangedFields,
    IReadOnlyList<string> AffectedComponentIds, IReadOnlyList<string> PreservedComponentIds);
