namespace JJ.JewelCad.Domain.Manufacturing;

/// <summary>
/// Who authored a profile, which decides how much authority a passing result can borrow from it.
///
/// The distinction is not administrative tidiness. A profile that a workshop wrote for its own bench is useful guidance, and
/// a profile presented as a published industry standard is a claim about the world. The engine must never let the second
/// happen by accident, so provenance is a required field rather than a comment.
/// </summary>
public enum ProfileAuthority
{
    /// <summary>Shipped with the application as starting guidance. Explicitly not a standard and not a recommendation for any
    /// particular workshop.</summary>
    ApplicationDefault = 0,

    /// <summary>Published by an organization for its own use, approved by that organization.</summary>
    OrganizationApproved = 1,

    /// <summary>Created by a customer for their own work. Private unless they share it.</summary>
    CustomerCustom = 2,

    /// <summary>
    /// Derived from a standard the organization supplied and is responsible for having verified. The engine records the
    /// claim and its source; it does not and cannot verify the claim itself.
    /// </summary>
    OrganizationClaimedStandard = 3
}

/// <summary>What manufacturing workflow a profile is written for. Thresholds differ sharply between them.</summary>
public enum ManufacturingWorkflow
{
    /// <summary>Investment (lost-wax) casting: minimum walls, sprue allowance, shrinkage.</summary>
    Casting = 0,

    /// <summary>Subtractive machining: detail size limited by tool radius, not by metal flow.</summary>
    Cnc = 1,

    /// <summary>Hand fabrication from stock: sheet and wire limits, solder joints.</summary>
    HandFabrication = 2,

    /// <summary>Metal additive (SLM/DMLS): minimum feature, support and trapped-powder constraints.</summary>
    AdditiveMetal = 3,

    /// <summary>Rules that do not depend on the workflow, only on the metal and the stone.</summary>
    General = 4
}

/// <summary>
/// A versioned, authored set of manufacturing rules for a jewellery category and workflow.
///
/// A profile is data. It carries the rules, who wrote them, which version they are, when they take effect, and — crucially —
/// what claim they are allowed to make. The engine applies a profile but never upgrades its authority: a customer profile
/// stays a customer profile in the report, and a default stays a default even if every rule passes.
/// </summary>
public sealed class ManufacturingProfile
{
    public const int MaximumRules = 200;
    public const int MinimumVersion = 1;

    private readonly ManufacturingRule[] _rules;

    public ManufacturingProfile(
        string id,
        string name,
        int version,
        ProfileAuthority authority,
        ManufacturingWorkflow workflow,
        string category,
        IEnumerable<ManufacturingRule> rules,
        string author,
        DateTimeOffset effectiveFrom,
        DateTimeOffset? effectiveTo = null,
        bool isReadOnly = false,
        string? sourceNote = null,
        bool passesAsGuidanceOnly = true)
    {
        Id = ValidationFinding.Require(id, nameof(id), 120);
        Name = ValidationFinding.Require(name, nameof(name), 160);
        if (version < MinimumVersion)
            throw new DomainValidationException("A profile version must be at least 1.", nameof(version));
        if (!Enum.IsDefined(typeof(ProfileAuthority), authority))
            throw new DomainValidationException("The profile authority is unsupported.", nameof(authority));
        if (!Enum.IsDefined(typeof(ManufacturingWorkflow), workflow))
            throw new DomainValidationException("The manufacturing workflow is unsupported.", nameof(workflow));
        if (effectiveTo.HasValue && effectiveTo.Value <= effectiveFrom)
            throw new DomainValidationException(
                "A profile's effective-to date must be after its effective-from date, or the profile is never valid.",
                nameof(effectiveTo));

        Version = version;
        Authority = authority;
        Workflow = workflow;
        Category = ValidationFinding.Require(category, nameof(category), 40).ToLowerInvariant();
        Author = ValidationFinding.Require(author, nameof(author), 160);
        EffectiveFrom = effectiveFrom;
        EffectiveTo = effectiveTo;
        IsReadOnly = isReadOnly;
        SourceNote = ValidationFinding.Optional(sourceNote, 400, nameof(sourceNote));

        // A default profile is guidance by definition. A caller that tries to mark a default as authoritative is
        // over-claiming on the application's behalf, so the flag is forced back rather than trusted.
        PassesAsGuidanceOnly = authority is ProfileAuthority.ApplicationDefault or ProfileAuthority.CustomerCustom
            || passesAsGuidanceOnly;

        var list = (rules ?? throw new ArgumentNullException(nameof(rules))).Where(rule => rule is not null).ToArray();
        if (list.Length > MaximumRules)
            throw new DomainValidationException($"A profile holds at most {MaximumRules} rules.", nameof(rules));

        // Duplicate rule ids would put two different limits under one identity, and a report citing that id would be
        // ambiguous about which limit was applied.
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in list)
        {
            if (!seen.Add(rule.Id))
                throw new DomainValidationException(
                    $"The rule id '{rule.Id}' appears twice in this profile; a finding citing it could not be reproduced.",
                    nameof(rules));
        }

        _rules = list;
    }

    public string Id { get; }
    public string Name { get; }
    public int Version { get; }
    public ProfileAuthority Authority { get; }
    public ManufacturingWorkflow Workflow { get; }

    /// <summary>The jewellery category this profile is written for, lower-case.</summary>
    public string Category { get; }

    public string Author { get; }
    public DateTimeOffset EffectiveFrom { get; }
    public DateTimeOffset? EffectiveTo { get; }

    /// <summary>Whether the profile may be edited in place. Published profiles are replaced by a new version instead.</summary>
    public bool IsReadOnly { get; }

    /// <summary>Where the numbers came from, in the author's words.</summary>
    public string? SourceNote { get; }

    /// <summary>
    /// True when a passing result means only "this satisfies the configured guidance".
    ///
    /// Forced true for default and customer profiles. Even for an organization-approved profile it remains a property the
    /// report reads, because the software must never decide on its own that a profile has become authoritative.
    /// </summary>
    public bool PassesAsGuidanceOnly { get; }

    public IReadOnlyList<ManufacturingRule> Rules => Array.AsReadOnly((ManufacturingRule[])_rules.Clone());

    /// <summary>Whether the profile is in force on the given date.</summary>
    public bool IsEffectiveOn(DateTimeOffset moment) =>
        moment >= EffectiveFrom && (EffectiveTo is null || moment < EffectiveTo.Value);

    /// <summary>The rules that apply to a subject of the given category.</summary>
    public IReadOnlyList<ManufacturingRule> RulesFor(string? category) =>
        Array.AsReadOnly(_rules.Where(rule => rule.AppliesToCategory(category)).ToArray());

    /// <summary>
    /// A short statement of what this profile may claim, used verbatim in reports.
    ///
    /// Written here rather than in the report renderer so there is exactly one wording for each authority, and so that a
    /// report cannot accidentally describe a default profile as a standard.
    /// </summary>
    public string AuthorityStatement => Authority switch
    {
        ProfileAuthority.ApplicationDefault =>
            "Shipped as configurable guidance with JJ-JEWEL-CAD. These thresholds are starting points, not an industry " +
            "standard and not a recommendation for any particular workshop. Verify every limit against your own process.",
        ProfileAuthority.CustomerCustom =>
            "A private profile created by the account that is using it. It records that account's own limits and carries " +
            "no external authority.",
        ProfileAuthority.OrganizationApproved =>
            "Published and approved by the organization that owns it for use on its own work. It is not an industry standard.",
        ProfileAuthority.OrganizationClaimedStandard =>
            "The publishing organization states that this profile follows a standard it is responsible for verifying. " +
            "JJ-JEWEL-CAD records that claim and its source; it has not verified the standard.",
        _ => "The authority of this profile is not stated."
    };

    /// <summary>
    /// The reproducibility key: profile identity plus version plus every rule version.
    ///
    /// Two runs producing the same key applied the same rules; two runs producing different keys did not, even if the
    /// profile id and name are identical. This is what makes a stored report evidence rather than a screenshot.
    /// </summary>
    public string ProvenanceKey
    {
        get
        {
            var builder = new System.Text.StringBuilder();
            builder.Append(Id).Append('@').Append(Version).Append('|').Append(Workflow).Append('|').Append(Category);
            foreach (var rule in _rules.OrderBy(rule => rule.Id, StringComparer.OrdinalIgnoreCase))
            {
                builder.Append('|').Append(rule.Id).Append(':').Append(rule.Version);
            }
            return builder.ToString();
        }
    }

    public override string ToString() => $"{Name} v{Version} ({Category}, {Workflow}, {Authority})";
}
