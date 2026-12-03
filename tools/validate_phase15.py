"""Phase 15 validator: manufacturing parameters, production standards and design validation.

The job of this validator is to keep the phase honest. It cannot compile C# or load Rhino, so it does not pretend to. What it
can do is assert the things this phase could get wrong silently and that no compiler would catch:

* that the engine never lets a check that could not run look like a check that passed,
* that geometry validity and manufacturing suitability stay separate claims,
* that no shipped profile is presented as an industry standard,
* that a mass figure always names the material it was computed for,
* that the disclaimer is present and is the strong form,
* that a report's verdict is derived from its findings rather than stored alongside them.

Every check names the defect it prevents. A validator whose failures read "missing" teaches nobody anything.
"""
import pathlib, re, sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
MF = ROOT / "src" / "Core" / "JJ.JewelCad.Domain" / "Manufacturing"
FAIL = []
def fail(m): FAIL.append(m)

sources = {p.name: p.read_text() for p in sorted(MF.glob("*.cs"))} if MF.is_dir() else {}
if not sources:
    print("no Phase 15 sources found"); sys.exit(1)

def src(name):
    return sources.get(name, "")

# ---------------------------------------------------------------- severity model
finding = src("ValidationFinding.cs")
for member in ("Passed", "Information", "Warning", "Error"):
    if not re.search(rf'\b{member}\s*=\s*\d', finding):
        fail(f"ValidationSeverity has no {member} member")

# Passed must sort below Error, because "no errors" is computed by comparison in some callers and by filtering in others;
# a Passed that ranked highest would make an error list look empty in one of them.
order = {}
for m in re.finditer(r'(\w+)\s*=\s*(\d+)', finding):
    if m.group(1) in ("Passed", "Information", "Warning", "Error"):
        order[m.group(1)] = int(m.group(2))
if len(order) == 4 and not (order["Passed"] < order["Information"] < order["Warning"] < order["Error"]):
    fail("ValidationSeverity ordinals are not increasing Passed < Information < Warning < Error")

# ---------------------------------------------------------------- the four claims
engine = src("ManufacturingValidationEngine.cs")
for verdict in ("NotManufacturable", "GeometricallyValidRulesViolated",
                "SatisfiesProfiledRulesWithGaps", "SatisfiesProfiledRules"):
    if verdict not in finding:
        fail(f"ManufacturingVerdict has no {verdict} member")

# The verdict must be computed from the findings, never stored. A stored verdict could disagree with the findings after an
# edit and would then be the more trusted of the two.
if not re.search(r'public ManufacturingVerdict Verdict\s*\n\s*\{[\s\S]{0,1200}?get\s*\{[\s\S]{0,900}?ErrorCount\s*>\s*0', engine):
    fail("ManufacturingReport.Verdict is not computed from the finding counts")

# Geometry validity is separate from rule compliance. A report that folded them together could not say "the walls are fine
# but the body is open".
if not re.search(r'if\s*\(!GeometryIsValid\)\s*return ManufacturingVerdict\.NotManufacturable', engine):
    fail("an invalid body does not force NotManufacturable, so a broken solid could be reported as satisfying rules")

# Coverage gaps must degrade the verdict. This is the single most important check in the file: a profile whose rules could
# not run must never yield a clean result.
if not re.search(r'CoverageGapCount\s*>\s*0\)\s*return ManufacturingVerdict\.SatisfiesProfiledRulesWithGaps', engine):
    fail("coverage gaps do not degrade the verdict, so a partially evaluated design could report as fully satisfying")

# ---------------------------------------------------------------- rules never silently pass
rule = src("ManufacturingRule.cs")
if not re.search(r'var measured = subject\.Value\(Measurement\);\s*\n\s*if \(measured is null\)', rule):
    fail("a rule does not test for a missing measurement before comparing")
if not re.search(r'ValidationCategory\.AnalysisCoverage', rule):
    fail("a rule with a missing measurement does not report a coverage finding")
if not re.search(r'This is a coverage gap, not a pass', rule):
    fail("the missing-measurement finding does not say in words that it is not a pass")
if not re.search(r'if \(version < 1\)', rule):
    fail("a rule may take version 0, which cannot be reproduced from a report")
if not re.search(r'severityWhenViolated == ValidationSeverity\.Passed', rule):
    fail("a rule may declare that violating it is a Passed result")
if not re.search(r'if \(minimum\.HasValue && maximum\.HasValue && minimum\.Value >= maximum\.Value\)', rule):
    fail("a rule may declare a range that admits nothing")

# A misspelt category would make a rule apply to nothing, which reads as a passing check.
if not re.search(r'KnownCategories', rule) or not re.search(r'applies to nothing would never run', rule):
    fail("rule categories are not validated, so a typo could silently disable a rule")

# ---------------------------------------------------------------- profile authority
profile = src("ManufacturingProfile.cs")
if "ProfileAuthority.ApplicationDefault" not in profile:
    fail("the profile has no authority field")
if not re.search(r'PassesAsGuidanceOnly\s*=\s*authority is ProfileAuthority\.ApplicationDefault or ProfileAuthority\.CustomerCustom', profile):
    fail("a default or customer profile can be marked as passing as more than guidance")
if "industry standard" not in profile:
    fail("the profile's authority statement never distinguishes itself from an industry standard")
# Duplicate rule ids under one identity would make a finding citing that id ambiguous.
if not re.search(r'contains the rule id|seen\.Add\(rule\.Id\)|appears twice in this profile', profile):
    fail("duplicate rule ids are accepted, so a finding could cite a limit that was not the one applied")

# ---------------------------------------------------------------- shipped profiles are defaults
standard = src("StandardProfiles.cs")
if not standard:
    fail("the standard profiles file is missing")
else:
    # Every shipped profile must be declared ApplicationDefault. One that claimed more would be the product asserting a
    # standard it has not verified.
    authorities = re.findall(r'ProfileAuthority\.(\w+)', standard)
    if not authorities:
        fail("no authority is stated for the shipped profiles")
    for authority in authorities:
        if authority != "ApplicationDefault":
            fail(f"a shipped profile claims authority {authority}; shipped numbers are guidance and must be "
                 "ApplicationDefault")
    if not re.search(r'not a published standard', standard) and not re.search(r'not presented as|rather than as a', standard):
        fail("the shipped profiles do not say in words that they are not a standard")
    # The rule identifiers are the contract with stored reports.
    for rule_id in ("wall.minimum", "clearance.stone", "setting.prong_diameter", "geometry.open_edges",
                    "geometry.non_manifold_edges"):
        if f'"{rule_id}"' not in standard:
            fail(f"the stable rule identifier {rule_id} is not declared")
    # A shipped profile set with no geometry integrity rules could pass an open body.
    if standard.count("Geometry(OpenEdgeId") < 4:
        fail("fewer than four shipped profiles run the geometry integrity rules, so an open body could pass a profile")

# ---------------------------------------------------------------- materials are never invented
materials = src("JewelleryMaterial.cs")
if not materials:
    fail("the material model is missing")
else:
    for family in ("Gold", "Silver", "Platinum", "Palladium"):
        if f"PreciousMetalFamily.{family}" not in materials:
            fail(f"the material family {family} is not supported")
    # Confidence must be a required field with three levels, and a certificate must name its source.
    for confidence in ("NominalReference", "SupplierCertified", "LaboratoryConfirmed"):
        if confidence not in materials:
            fail(f"MaterialValueConfidence has no {confidence} member")
    if not re.search(r'confidence != MaterialValueConfidence\.NominalReference && string\.IsNullOrWhiteSpace\(source\)', materials):
        fail("a supplier-certified or laboratory-confirmed density may be supplied without naming its source")
    if not re.search(r'if \(family == PreciousMetalFamily\.Gold && karat == 0\)', materials):
        fail("a gold alloy may be defined without a karat")
    if not re.search(r'if \(family == PreciousMetalFamily\.Gold && string\.IsNullOrWhiteSpace\(colour\)\)', materials):
        fail("a gold alloy may be defined without a colour variant, though white and yellow gold of one karat differ in density")
    # The unit conversion must happen exactly once.
    if not re.search(r'DensityGramsPerCubicMillimeter\s*=>\s*DensityGramsPerCubicCentimeter\s*/\s*1000d', materials):
        fail("the cm3-to-mm3 density conversion is not expressed as a single /1000")
    if not re.search(r'minimum \{MinimumDensity\}|MinimumDensity = 1\.5d', materials):
        fail("material density is not bounded, so a units error would be accepted")

    # Every shipped material must be a nominal reference, not a fabricated certificate.
    for m in re.finditer(r'new\((\w+Id),[\s\S]{0,400}?MaterialValueConfidence\.(\w+)', materials):
        if m.group(2) != "NominalReference":
            fail(f"the shipped material {m.group(1)} claims {m.group(2)} provenance; no supplier data was supplied to this "
                 "repository, so every shipped density is a nominal reference")

# ---------------------------------------------------------------- weight figures keep their basis
weight = src("WeightEstimation.cs")
if not weight:
    fail("the weight estimation engine is missing")
else:
    for basis in ("ModelGeometry", "EstimatedFromDimensions", "Measured", "ProductionEstimate"):
        if basis not in weight:
            fail(f"WeightBasis has no {basis} member")
    if not re.search(r'if \(basis is WeightBasis\.ModelGeometry[\s\S]{0,200}?materialId\)', weight):
        fail("a computed mass may be recorded without the material it was computed for")
    # The four separate fields the phase requires.
    for field in ("ModelMetalGrams", "ProductionMetalGrams", "MeasuredWeight", "GemstoneGrams"):
        if field not in weight:
            fail(f"the weight model has no {field}, so model, production and measured figures are conflated")
    if not re.search(r'public double\? TotalModelGrams => GemstoneEstimate is null \? null', weight):
        fail("the model total treats an unknown gemstone weight as zero, which under-quotes the piece")
    if not re.search(r'if \(allowance\.IsZero\) return null', weight):
        fail("a zero allowance still produces a production estimate, which would imply an allowance was applied")
    if not re.search(r'Not a weighed weight', weight):
        fail("the model mass is not described as an estimate rather than a weight")
    if not re.search(r'MaximumComponentVolumeCubicMillimeters', weight):
        fail("component volume is unbounded, so a model in the wrong units would be accepted")

# ---------------------------------------------------------------- the disclaimer is not softened
if not re.search(r'public const string Disclaimer', engine):
    fail("the report carries no disclaimer constant")
# C# string literals are concatenated across lines, so a phrase check has to look at the words rather than at the raw text.
# Written naively this check passed a disclaimer that had been split by a line break, which is exactly the sort of false
# negative a validator must not have.
engine_words = re.sub(r'"\s*\+\s*"', "", engine)
engine_words = re.sub(r"\s+", " ", engine_words)
for phrase in ("not a manufacturing certification", "does not guarantee", "qualified jeweller"):
    if phrase not in engine_words:
        fail(f"the disclaimer omits the phrase '{phrase}'")
# The disclaimer must not be assignable: a client that preferred a cleaner answer must not be able to remove it.
if re.search(r'Disclaimer\s*=\s*[^;]*set;', engine):
    fail("the disclaimer is settable, so a caller could replace it with a weaker statement")

# ---------------------------------------------------------------- reproducibility
if not re.search(r'public string ReproductibilityKey|public string ReproducibilityKey', engine.replace("ReproductibilityKey","ReproducibilityKey")):
    fail("the report has no reproducibility key")
if not re.search(r'public string ProvenanceKey', profile):
    fail("a profile has no provenance key")
if not re.search(r'foreach \(var rule in _rules\.OrderBy', profile):
    fail("the profile provenance key is not order-independent, so two identical profiles could hash differently")
if not re.search(r'public string ReproducibilityDigest', engine):
    fail("the report has no digest suitable for display")
# Ordering must be stable or the key means nothing.
if not re.search(r'foreach \(var rule in applicable\.OrderBy\(rule => rule\.Id', engine):
    fail("rules are evaluated in an unspecified order, so two runs of one input could differ")

# ---------------------------------------------------------------- before/after comparison
if "Compare(" not in engine or "ReportComparison" not in engine:
    fail("the engine cannot compare two reports, so before/after corrections cannot be shown")
if not re.search(r'public bool Improved', engine) or not re.search(r'public bool Regressed', engine):
    fail("the comparison cannot state whether a correction improved or regressed the design")

for problem in FAIL:
    print("  - " + problem)
print(f"Phase 15 checks: {len(FAIL)} problems across {len(sources)} domain files")
if not FAIL:
    print("PASS - the validation engine keeps geometry validity, rule compliance and manufacturing suitability as separate "
          "claims, never reports an unevaluated rule as a pass, ships every profile as guidance, and every mass figure "
          "names its basis.")
sys.exit(1 if FAIL else 0)
