using System.Text.Json;
using System.Text.Json.Serialization;
using JJ.JewelCad.Domain.Manufacturing;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Infrastructure.Manufacturing;

/// <summary>
/// Export and import of a manufacturing profile as a versioned, self-describing JSON file.
///
/// This lives in Infrastructure rather than the domain because it needs <c>System.Text.Json</c>, and the domain targets
/// <c>netstandard2.0</c> with no package references. The rule semantics - what a valid rule is, whether a profile's numbers are
/// internally consistent - stay in <see cref="ProfileConsistency"/> in the domain, because they are statements about the rules
/// and not about a file.
///
/// The format is plain, non-polymorphic JSON with a <c>kind</c> marker and an explicit <c>formatVersion</c>, so a workshop can
/// export its rules, back them up, read them in a text editor, and move them between machines without this application.
/// </summary>
public static class ManufacturingProfileFile
{
    /// <summary>The format this build writes. A file claiming a higher version is refused rather than guessed at.</summary>
    public const int CurrentFormatVersion = 1;

    /// <summary>The <c>kind</c> marker, so a wrong file dropped in by mistake is named rather than reported as a parse error.</summary>
    public const string Kind = "jj-jewel-cad.manufacturing-profile";

    /// <summary>The largest file this will read, so a misdirected path cannot exhaust memory.</summary>
    public const int MaximumCharacters = 2_000_000;

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    /// <summary>Serialises a profile to the document text.</summary>
    public static string Export(ManufacturingProfile profile, DateTimeOffset? exportedAt = null)
    {
        if (profile is null) throw new ArgumentNullException(nameof(profile));

        var document = new ProfileDocument
        {
            ExportedAt = exportedAt ?? DateTimeOffset.UtcNow,
            Profile = new ProfileBody
            {
                Id = profile.Id,
                Name = profile.Name,
                Version = profile.Version,
                Authority = profile.Authority.ToString(),
                Workflow = profile.Workflow.ToString(),
                Category = profile.Category,
                Author = profile.Author,
                EffectiveFrom = profile.EffectiveFrom,
                EffectiveTo = profile.EffectiveTo,
                IsReadOnly = profile.IsReadOnly,
                SourceNote = profile.SourceNote,
                PassesAsGuidanceOnly = profile.PassesAsGuidanceOnly,
                Rules = profile.Rules.Select(rule => new RuleBody
                {
                    Id = rule.Id,
                    Version = rule.Version,
                    Title = rule.Title,
                    Measurement = rule.Measurement,
                    Minimum = rule.Minimum,
                    Maximum = rule.Maximum,
                    SeverityWhenViolated = rule.SeverityWhenViolated.ToString(),
                    Category = rule.Category.ToString(),
                    Guidance = rule.Guidance,
                    Unit = rule.Unit,
                    Source = rule.Source,
                    AppliesTo = rule.AppliesTo.Count == 0 ? null : rule.AppliesTo.ToList()
                }).ToList()
            }
        };

        return JsonSerializer.Serialize(document, WriteOptions);
    }

    /// <summary>
    /// Reads a profile from document text, or explains precisely why it cannot.
    ///
    /// Every failure names the field that was wrong. "Invalid profile" is useless to someone who has hand-edited a limit and
    /// transposed two digits; "rules[3].minimum: a rule needs at least one bound" is not.
    /// </summary>
    public static bool TryImport(string json, out ManufacturingProfile? profile, out IReadOnlyList<string> problems)
    {
        var errors = new List<string>();
        problems = errors;
        profile = null;

        if (string.IsNullOrWhiteSpace(json))
        {
            errors.Add("The file is empty.");
            return false;
        }

        if (json.Length > MaximumCharacters)
        {
            errors.Add($"The file is {json.Length:N0} characters, beyond the {MaximumCharacters:N0} this build will read.");
            return false;
        }

        ProfileDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<ProfileDocument>(json, ReadOptions);
        }
        catch (JsonException exception)
        {
            errors.Add($"The file is not valid JSON: {exception.Message}");
            return false;
        }

        if (document is null)
        {
            errors.Add("The file contains no document.");
            return false;
        }

        // The kind check comes before the version check: a completely different JSON file dropped in by mistake should be
        // named as the wrong file, not reported as an unsupported profile format.
        if (!string.Equals(document.DocumentKind, Kind, StringComparison.Ordinal))
        {
            errors.Add(
                "This is not a JJ-JEWEL-CAD manufacturing profile: the kind field is " +
                $"'{document.DocumentKind ?? "(absent)"}', expected '{Kind}'.");
            return false;
        }

        if (document.FormatVersion < 1)
        {
            errors.Add($"The format version {document.FormatVersion} is not valid.");
            return false;
        }

        if (document.FormatVersion > CurrentFormatVersion)
        {
            errors.Add(
                $"This profile was written in format version {document.FormatVersion}, and this build understands up to " +
                $"{CurrentFormatVersion}. It was not imported, because reading a newer format by guessing at its meaning " +
                "could apply the wrong limits to your work.");
            return false;
        }

        var body = document.Profile;
        if (body is null)
        {
            errors.Add("The document contains no profile.");
            return false;
        }

        // Enum names are matched case-insensitively against the real members, so a hand-edited file that says "casting"
        // works while a misspelling is refused with the accepted values listed.
        var authority = ParseEnum<ProfileAuthority>(body.Authority, "profile.authority", errors);
        var workflow = ParseEnum<ManufacturingWorkflow>(body.Workflow, "profile.workflow", errors);

        if (body.Rules is null || body.Rules.Count == 0)
            errors.Add("profile.rules: a profile must contain at least one rule.");
        else if (body.Rules.Count > ManufacturingProfile.MaximumRules)
            errors.Add($"profile.rules: at most {ManufacturingProfile.MaximumRules} rules are supported.");

        var rules = new List<ManufacturingRule>();
        if (body.Rules is not null)
        {
            for (var index = 0; index < body.Rules.Count; index++)
            {
                var ruleBody = body.Rules[index];
                var path = $"rules[{index}]";
                var severity = ParseEnum<ValidationSeverity>(
                    ruleBody.SeverityWhenViolated, path + ".severityWhenViolated", errors);
                var category = ParseEnum<ValidationCategory>(ruleBody.Category, path + ".category", errors);

                // A rule that cannot be violated is not a rule. Catching it here gives a clear message; letting the
                // constructor throw only says the rule was invalid, not which field of which rule.
                if (severity is ValidationSeverity.Passed)
                {
                    errors.Add($"{path}.severityWhenViolated: a rule cannot declare itself Passed when violated.");
                    continue;
                }

                if (severity is null || category is null) continue;

                try
                {
                    rules.Add(new ManufacturingRule(
                        ruleBody.Id ?? string.Empty,
                        ruleBody.Version,
                        ruleBody.Title ?? string.Empty,
                        ruleBody.Measurement ?? string.Empty,
                        ruleBody.Minimum,
                        ruleBody.Maximum,
                        severity.Value,
                        category.Value,
                        ruleBody.Guidance ?? string.Empty,
                        ruleBody.Unit ?? "mm",
                        ruleBody.Source,
                        ruleBody.AppliesTo));
                }
                catch (DomainValidationException exception)
                {
                    // The constructor's message names the offending parameter; prefix it with the path so a reader can go
                    // straight to the field in the file.
                    errors.Add($"{path}.{exception.ParamName ?? "rule"}: {exception.Message}");
                }
                catch (ArgumentException exception)
                {
                    errors.Add($"{path}: {exception.Message}");
                }
            }
        }

        if (authority is null || workflow is null || errors.Count > 0) return false;

        ManufacturingProfile created;
        try
        {
            created = new ManufacturingProfile(
                body.Id ?? string.Empty,
                body.Name ?? string.Empty,
                body.Version,
                authority.Value,
                workflow.Value,
                body.Category ?? string.Empty,
                rules,
                body.Author ?? string.Empty,
                body.EffectiveFrom,
                body.EffectiveTo,
                body.IsReadOnly,
                body.SourceNote,
                body.PassesAsGuidanceOnly);
        }
        catch (DomainValidationException exception)
        {
            errors.Add($"profile.{exception.ParamName ?? "unknown"}: {exception.Message}");
            return false;
        }
        catch (ArgumentException exception)
        {
            errors.Add($"profile: {exception.Message}");
            return false;
        }

        // The profile is structurally valid; now check that its numbers mean something.
        foreach (var problem in ProfileConsistency.CheckConsistency(created))
            errors.Add(problem);

        if (errors.Count > 0) return false;

        profile = created;
        return true;
    }

    /// <summary>
    /// Parses an enum name, adding a message that lists the accepted values when it cannot.
    ///
    /// Listing the accepted values is the difference between "authority is invalid" and a user being able to fix it without
    /// opening the source.
    /// </summary>
    private static TEnum? ParseEnum<TEnum>(string? value, string path, List<string> errors)
        where TEnum : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add($"{path}: this field is required.");
            return null;
        }

        if (Enum.TryParse<TEnum>(value, ignoreCase: true, out var parsed) && Enum.IsDefined(typeof(TEnum), parsed))
            return parsed;

        var accepted = string.Join(", ", Enum.GetNames(typeof(TEnum)));
        errors.Add($"{path}: '{value}' is not one of {accepted}.");
        return null;
    }

    /// <summary>The wire shape. Public only so the serializer can see it.</summary>
    private sealed class ProfileDocument
    {
        [JsonPropertyName("kind")] public string? DocumentKind { get; set; } = Kind;
        [JsonPropertyName("formatVersion")] public int FormatVersion { get; set; } = CurrentFormatVersion;
        [JsonPropertyName("application")] public string Application { get; set; } = "JJ-JEWEL-CAD";
        [JsonPropertyName("exportedAt")] public DateTimeOffset ExportedAt { get; set; }
        [JsonPropertyName("profile")] public ProfileBody? Profile { get; set; }
    }

    private sealed class ProfileBody
    {
        [JsonPropertyName("id")] public string? Id { get; set; }
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("version")] public int Version { get; set; }
        [JsonPropertyName("authority")] public string? Authority { get; set; }
        [JsonPropertyName("workflow")] public string? Workflow { get; set; }
        [JsonPropertyName("category")] public string? Category { get; set; }
        [JsonPropertyName("author")] public string? Author { get; set; }
        [JsonPropertyName("effectiveFrom")] public DateTimeOffset EffectiveFrom { get; set; }
        [JsonPropertyName("effectiveTo")] public DateTimeOffset? EffectiveTo { get; set; }
        [JsonPropertyName("isReadOnly")] public bool IsReadOnly { get; set; }
        [JsonPropertyName("sourceNote")] public string? SourceNote { get; set; }
        [JsonPropertyName("passesAsGuidanceOnly")] public bool PassesAsGuidanceOnly { get; set; } = true;
        [JsonPropertyName("rules")] public List<RuleBody>? Rules { get; set; }
    }

    private sealed class RuleBody
    {
        [JsonPropertyName("id")] public string? Id { get; set; }
        [JsonPropertyName("version")] public int Version { get; set; }
        [JsonPropertyName("title")] public string? Title { get; set; }
        [JsonPropertyName("measurement")] public string? Measurement { get; set; }
        [JsonPropertyName("minimum")] public double? Minimum { get; set; }
        [JsonPropertyName("maximum")] public double? Maximum { get; set; }
        [JsonPropertyName("severityWhenViolated")] public string? SeverityWhenViolated { get; set; }
        [JsonPropertyName("category")] public string? Category { get; set; }
        [JsonPropertyName("guidance")] public string? Guidance { get; set; }
        [JsonPropertyName("unit")] public string? Unit { get; set; }
        [JsonPropertyName("source")] public string? Source { get; set; }
        [JsonPropertyName("appliesTo")] public List<string>? AppliesTo { get; set; }
    }
}
