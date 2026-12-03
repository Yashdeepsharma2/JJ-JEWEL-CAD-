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

# ---------------------------------------------------------------- thickness and integrity claims
integrity = src("GeometryIntegrityInspector.cs")
if not integrity:
    fail("the geometry integrity inspector is missing")
else:
    # An exhausted pair budget must be reported as a coverage gap, never as "no self-intersections".
    if not re.search(r'SelfIntersectionCount < 0', integrity):
        fail("the self-intersection inspector cannot distinguish 'checked and clean' from 'not checked'")
    if not re.search(r'This is a coverage gap, not a pass', integrity):
        fail("the un-checked self-intersection case does not say it is not a pass")
    # Adjacent faces share vertices and must not be counted as crossing.
    if not re.search(r'if \(SharesVertex\(triangles, a, b\)\) continue;', integrity):
        fail("adjacent faces are counted as self-intersections, so every closed mesh would fail")
    if not re.search(r'if \(!integrity\.IsOutwardWound && integrity\.TriangleCount > 0\)', integrity):
        fail("an inward-wound body is not reported, though every boolean against it would subtract instead of add")

# ---------------------------------------------------------------- setting aggregation
setting = src("StoneSettingValidator.cs")
if not setting:
    fail("the stone setting validator is missing")
else:
    # A feature that a stone does not have must not tighten that feature's worst case.
    if not re.search(r'if \(ProngCount > 0\)\s*\n\s*\{\s*\n\s*subject\.Measure\("setting\.prongDiameterMillimeters"', setting):
        fail("a stone without prongs still contributes to the prong-diameter worst case, so a bezel stone would fail a "
             "prong rule for a prong that does not exist")
    if not re.search(r'if \(HasBezel\)\s*\n\s*\{\s*\n\s*subject\.Measure\("setting\.bezelWallMillimeters"', setting):
        fail("a stone without a bezel still contributes to the bezel-wall worst case")
    # The assembly view must be worst-case, not average.
    if not re.search(r'Math\.Min\(subject\.Value\("setting\.seatBearingSquareMillimeters"', setting):
        fail("seat bearing is averaged rather than worst-cased, so one failing stone in a pave field would be hidden")
    # Collisions are errors regardless of profile.
    for collision in ("setting.stone_collision", "setting.geometry_collision"):
        if collision not in setting:
            fail(f"the {collision} case is not detected")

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

# ---------------------------------------------------------------- thickness measurement
thickness = src("WallThicknessAnalyser.cs")
if not thickness:
    fail("the wall thickness analyser is missing")
else:
    # The dangerous direction for a thickness error is over-reading: it lets a thin wall pass. The ray length must be
    # corrected to the perpendicular distance, and the correction must be present as arithmetic rather than as a comment.
    if not re.search(r'var perpendicular = hit\.Value \* cosine;', thickness):
        fail("the thickness ray does not convert its length to the perpendicular distance, so a tessellated shell would "
             "over-read its wall and could pass a minimum-thickness rule it should fail")
    if not re.search(r'var cosine = Math\.Abs\(Vector3\.Dot\(faceNormal, direction\)\);', thickness):
        fail("the thickness ray does not compute the intersection cosine, so no perpendicular correction is possible")
    # Grazing rejection is what stops a nearly-parallel face reporting a distance along itself.
    if not re.search(r'if \(cosine < MinimumIntersectionCosine\) continue;', thickness):
        fail("grazing intersections are accepted, so a face nearly parallel to the ray would report a distance along the "
             "face rather than across the wall")
    # An open body has no other side; the analyser must refuse to measure rather than cast into a gap.
    if not re.search(r'if \(!mesh\.IsClosedManifold\(\)\)', thickness):
        fail("thickness is measured on open geometry, where 'the other side' is undefined")
    # Coarse sampling must mark the analysis unreliable rather than let it pass.
    # Reliability must depend on the sample spacing AND on the measured minimum being above the method floor: either one
    # alone lets a wall smaller than the sampling can see pass as measured.
    if not re.search(r'var resolvable = spacing <= thresholdMillimeters;', thickness):
        fail("reliability is not tied to whether the sample spacing can resolve the threshold, so a thin wall could hide "
             "between samples")
    if not re.search(r'isReliable: resolvable && minimum >= MinimumResolvableFeatureMillimeters', thickness):
        fail("reliability does not also require the measured minimum to exceed the method's own resolution floor")
    if not re.search(r'public double\? ReliableMinimum => IsReliable \? MinimumMillimeters : null;', thickness):
        fail("an unreliable thickness analysis still exposes its minimum to the rules, which would let it pass")
    # Determinism: a fixed sample pattern is what makes the reproducibility digest stable.
    if not re.search(r'var pattern = new\[\]', thickness):
        fail("thickness sampling is not a fixed pattern, so two runs of one mesh could produce different verdicts")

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

# ---------------------------------------------------------------- the tests that prove the claims
#
# The rules above check the code. These check that the code is still *tested*, because a suite that quietly disappeared
# leaves a green validator and no evidence. Only the presence and the specific assertions are checked here; the tests
# themselves cannot be executed without a .NET toolchain, and this validator does not pretend otherwise.
tests_path = ROOT / "tests" / "JJ.JewelCad.Domain.Tests" / "ManufacturingValidationTests.cs"
fixtures_path = ROOT / "tests" / "JJ.JewelCad.Domain.Tests" / "TestMeshes.cs"
if not tests_path.exists():
    fail("there are no domain tests for the manufacturing engine")
else:
    tests = tests_path.read_text(encoding="utf-8")
    fixtures = fixtures_path.read_text(encoding="utf-8") if fixtures_path.exists() else ""
    test_words = re.sub(r"\s+", " ", tests)

    if not fixtures_path.exists():
        fail("the defect meshes the tests assert against are not in the tree")
    else:
        # The shell fixture is the reference body for the thickness test. Its winding was wrong once, which made the
        # shell's volume a third of its analytic value and would have let the thickness test pass on a body that was
        # not the shape it claimed to be.
        if not re.search(r"public static SettingMesh CylinderShell", fixtures):
            fail("there is no cylinder-shell fixture, so wall thickness has no reference body")
        # The correct top annulus is `outerTop[index], innerTop[next], innerTop[index]`. The wrong winding pairs
        # outerTop[index] with innerTop[index], which walks the quad the other way round. Checked both ways because
        # the regression is a swapped pair, not a missing line.
        if not re.search(r"outerTop\[index\], innerTop\[next\], innerTop\[index\]", fixtures):
            fail("the shell's top annulus is not wound outer[next]-inner[index]; the mirror caught a bad winding here "
                 "once and it made the shell's volume a third of its analytic value")
        if re.search(r"outerTop\[index\], innerTop\[index\], innerTop\[next\]", fixtures):
            fail("the shell's top annulus is wound the wrong way, so the fixture is not the closed body it claims")

    # Each claim in the ladder needs a test that it is still separated from the others.
    required = {
        "invalid geometry forces not-manufacturable": "Invalid_geometry_forces_not_manufacturable",
        "a violation on valid geometry is rules-violated": "A_rule_violation_on_valid_geometry",
        "a coverage gap downgrades a clean result": "A_clean_run_with_a_coverage_gap",
        "a fully evaluated clean run satisfies the rules": "A_fully_evaluated_clean_run",
        "an unevaluated rule is never a pass": "Rule_with_no_measurement_reports_a_coverage_gap",
        "a violated rule cannot declare itself passed": "A_violated_rule_cannot_be_declared_passed",
        "the disclaimer is asserted": "carries_a_disclaimer",
        "shipped profiles are guidance": "Every_shipped_profile_is_application_default",
        "shipped profiles check integrity": "Every_shipped_profile_checks_geometry_integrity",
        "thickness refuses an open body": "Thickness_is_refused_on_an_open_body",
        "a coarse analysis hides its minimum": "A_coarse_analysis_hides_its_minimum",
        "the shell wall is recovered": "A_cylinder_shell_wall_is_measured",
        "the wall does not depend on body height": "A_wall_measurement_does_not_depend_on_the_body_height",
        "an unknown gemstone weight leaves the total unknown": "An_unknown_gemstone_weight_makes_the_model_total_unknown",
        "a measured weight outside tolerance warns without diagnosing": "A_measured_weight_outside_tolerance_warns_without_diagnosing",
        "an absurd volume is refused as a units error": "An_absurd_component_volume_is_refused_as_a_units_error",
        "reproducibility is stable across runs": "Two_runs_of_the_same_input_produce_the_same_reproducibility_key",
        "a changed measurement changes the key": "A_changed_measurement_changes_the_reproducibility_key",
        "comparison detects improvement": "A_correction_that_fixes_a_violation_is_reported_as_improved",
        "comparison detects regression": "A_correction_that_breaks_a_rule_is_reported_as_regressed",
        "a certified density must name a source": "A_certified_density_must_name_its_source",
        "a missing material is refused": "A_missing_material_is_refused",
    }
    for description, method in required.items():
        if method not in test_words:
            fail(f"no test asserts that {description} (looked for {method})")

    # The thickness test must bound the measurement from above, not only below: an over-read lets a thin wall pass.
    if not re.search(r"MinimumMillimeters <= 1\.5d \+ 1e-6d", test_words):
        fail("the thickness test does not assert that the measured wall never exceeds the true wall")

    # A test suite that only asserts happy paths would pass while every failure mode went untested.
    error_assertions = test_words.count("Assert.Throws<DomainValidationException>")
    if error_assertions < 8:
        fail(f"only {error_assertions} tests assert that invalid input is refused; the guards are mostly untested")

# ---------------------------------------------------------------- the validation surface is wired end to end
#
# A domain engine with no way to reach it is not a feature. These check that a request can travel from the client to the host,
# run the rules against live geometry, and come back with a result -- and that a version mismatch is reported rather than
# silently answered with "unsupported operation".
CONTRACTS = ROOT / "src" / "Core" / "JJ.JewelCad.Contracts"
PLUGIN = ROOT / "src" / "Rhino" / "JJ.JewelCad.RhinoPlugin"
INFRA = ROOT / "src" / "Infrastructure" / "JJ.JewelCad.Infrastructure" / "Http"

ops_text = (CONTRACTS / "RhinoIpcOperations.cs").read_text()
if not re.search(r'ValidationOperationExecute\s*=\s*"validation\.operation\.execute"', ops_text):
    fail("RhinoIpcOperations does not declare validation.operation.execute")
if not re.search(r'ValidationOperationsMinimumMinorVersion\s*=\s*11', ops_text):
    fail("the validation operation is not gated at protocol minor version 11")

envelope_text = (CONTRACTS / "IpcEnvelope.cs").read_text()
minor = re.search(r'CurrentMinorVersion\s*=\s*(\d+)', envelope_text)
if minor is None or int(minor.group(1)) < 11:
    fail("IpcEnvelope.CurrentMinorVersion is below 11, so validation could never be negotiated")

# The result must carry the disclaimer itself rather than leaving a client to add it at render time.
validation_request_text = (CONTRACTS / "RhinoValidationRequest.cs").read_text()
if "Disclaimer" not in validation_request_text:
    fail("the validation result does not carry the disclaimer, so a client that omitted it would present a "
         "validation result without one")
if not re.search(r'public bool IsActionable => GeometryIsValid && CoverageGapCount == 0', validation_request_text):
    fail("the result's actionable flag does not require both valid geometry and complete coverage")
# The REQUEST must not be able to carry measurements or findings: a client that could send its own numbers could send
# comfortable ones. Scoped to the request class - the result DTO legitimately carries Measured and Minimum, and checking the
# whole file for the word flagged the very field that makes a finding auditable.
request_class = re.search(
    r'public sealed class RhinoValidationRequest\b(.*?)\n}\n', validation_request_text, re.S)
if request_class is None:
    fail("RhinoValidationRequest class could not be located")
else:
    body = request_class.group(1)
    for forbidden in ("public double? Measured", "public IReadOnlyList<RhinoValidationFindingDto> Findings"):
        if forbidden in body:
            fail(f"RhinoValidationRequest declares '{forbidden}', so a client could dictate what was measured")
    # And the result must actually carry the measurement, or a finding cannot show the arithmetic.
    if "public double? Measured { get; }" not in validation_request_text:
        fail("the result DTO does not carry the measured value, so a finding cannot show measured-vs-limit")

# Every typed payload must be counted by the "exactly one payload" check, or its requests fail before dispatch.
tool_request_text = (CONTRACTS / "RhinoToolRequest.cs").read_text()
count_block = re.search(r'var payloadCount = (.*?);', tool_request_text, re.S)
if count_block is None:
    fail("RhinoToolRequest no longer counts its payloads, so a two-payload request would be accepted")
else:
    counted = set(re.findall(r'\((\w+) is null \? 0 : 1\)', count_block.group(1)))
    declared = set(re.findall(r'public Rhino\w+Request\? (\w+) \{ get; \}', tool_request_text))
    uncounted = declared - counted
    if uncounted:
        fail("payloads declared but not counted by the 'exactly one payload' guard: " + ", ".join(sorted(uncounted)) +
             " -- every request carrying one would be rejected before reaching its handler")

# The host must gate on the protocol version and must not fall through to a handler.
dispatcher_text = (PLUGIN / "RhinoIpcDispatcher.cs").read_text()
if not re.search(r'ValidationOperationExecute &&\s*\n\s*request\.MinorVersion < RhinoIpcOperations\.ValidationOperationsMinimumMinorVersion', dispatcher_text):
    fail("the host does not gate validation on the negotiated protocol version")
if not re.search(r'internal IpcResponse<RhinoToolResponse> ExecuteValidation\(', dispatcher_text):
    fail("the dispatcher has no ExecuteValidation handler")
# A service that returned an empty successful result when it inspected nothing would be the worst possible failure.
service_text = (PLUGIN / "RhinoValidationCommandService.cs").read_text()
if not re.search(r'return \(null,\s*\n?\s*"Nothing was inspected', service_text):
    fail("the validation service does not refuse with an error when it inspected nothing, so an empty run could read "
         "as a pass")
if not re.search(r'was not found\. Nothing was validated rather than falling back', service_text):
    fail("an unknown profile does not fail the request, so a report could be labelled with a profile never applied")
if not re.search(r'was not found in this document\. Nothing was validated', service_text):
    fail("a missing target does not fail the request, so a partial result could be read as a complete one")
if re.search(r'document\.Objects\.Find\W', service_text):
    fail("the service calls Objects.Find, which does not exist; the codebase uses Objects.FindId")

# The client must tell the user the plugin is too old rather than letting the host answer "unsupported operation".
client_text = (INFRA / "NamedPipeRhinoClient.cs").read_text()
if not re.search(r'ValidationOperationExecute &&\s*\n\s*welcome\.MinorVersion < RhinoIpcOperations\.ValidationOperationsMinimumMinorVersion', client_text):
    fail("the desktop client does not check the negotiated version before sending a validation request")

# ---------------------------------------------------------------- the workspace cannot invent a result
DESKTOP = ROOT / "src" / "Desktop" / "JJ.JewelCad.Customer"
workspace = (DESKTOP / "ValidationWorkspaceViewModel.cs").read_text()
workspace_words = re.sub(r'"\s*\+\s*"', "", workspace)
workspace_words = re.sub(r"\s+", " ", workspace_words)

# The disclaimer must come from the result, not be a constant the view can drift away from.
if not re.search(r'public string Disclaimer => _current\?\.Disclaimer \?\? string\.Empty', workspace):
    fail("the workspace does not take its disclaimer from the result, so a changed disclaimer in the host would leave the "
         "UI showing a stale one")
# No result must never render as a pass.
if not re.search(r'if \(result is null\)', workspace):
    fail("the workspace does not handle a null result, so a failed run could be shown as a completed one")
if not re.search(r'Nothing is known about this model from this run', workspace_words):
    fail("a failed run is not described as leaving the design unknown")
if not re.search(r'No result is not a clean result', workspace) and not re.search(r'not a pass', workspace_words):
    fail("the workspace does not state that an absent result is not a pass")
# The verdict must be presentable for every ladder rung, or one collapses into a generic label.
for verdict in ("NotManufacturable", "GeometricallyValidRulesViolated", "SatisfiesProfiledRulesWithGaps", "SatisfiesProfiledRules"):
    if f'"{verdict}"' not in workspace:
        fail(f"the workspace has no label for the verdict {verdict}, so that rung would display as a raw enum name")
# The UI must not be able to compute a verdict of its own.
if re.search(r'GeometryIsValid \?\s*"OK"', workspace):
    fail("the workspace computes its own verdict instead of displaying the host's")
# Measured-vs-limit must be shown, not just a verdict word.
if not re.search(r'public string MeasurementText', workspace):
    fail("a finding does not show its measured value against the limit")
# Filtering must not be able to hide an error.
if not re.search(r'ValidationSeverityFilter\.ErrorsOnly => IsError', workspace):
    fail("the errors-only filter does not select errors")

partial = (DESKTOP / "CustomerMainViewModel.Validation.cs").read_text()
partial_words = re.sub(r'"\s*\+\s*"', "", partial)
partial_words = re.sub(r"\s+", " ", partial_words)
# An unavailable transport must say so rather than the button silently doing nothing. Checked inside the command body
# specifically: the phrase also appears in the transport setter, so a whole-file check passed a command that had been gutted
# into a silent no-op. That is the difference between a validator and a spell-checker.
command_body = re.search(
    r'private async Task ValidateDocumentAsync\([^)]*\)\s*\{(.*?)\n    \}', partial, re.S)
if command_body is None:
    fail("the validate-document command could not be located")
else:
    body = re.sub(r"\s+", " ", re.sub(r'"\s*\+\s*"', "", command_body.group(1)))
    if not re.search(r'_validationRunner is null', body):
        fail("the validate-document command does not check whether a transport exists")
    guard = re.search(r'if \(_validationRunner is null\)\s*\{(.*?)\}', body, re.S)
    if guard is None:
        fail("the validate-document command has no unavailable-transport guard")
    elif not re.search(r'no Rhino transport is connected', guard.group(1)):
        fail("the validate-document command returns silently when no transport exists, so the button would look dead")
if not re.search(r'public bool IsValidationAvailable', partial):
    fail("the workspace cannot report whether validation is available at all")
# The request scope and operation must be derived from one choice, or they can disagree and the contract rejects them.
if not re.search(r'_validationIncludeAssembly\s*\?\s*RhinoValidationOperationKind\.ValidateAssembly', partial):
    fail("the validation request does not derive its scope and operation from the same choice")

# ---------------------------------------------------------------- the behavioural evidence is committed
#
# The Phase 15 geometry mirrors were once kept in a gitignored .scratch directory. An environment reset erased it and the
# only behavioural evidence this phase had disappeared without a single failing check. These assert that cannot recur: the
# mirror must exist in tools/, must be executable, and must be wired into the repository validator.
mirror = ROOT / "tools" / "mirror_phase15.py"
if not mirror.exists():
    fail("the behavioural mirror tools/mirror_phase15.py is missing; without a .NET toolchain it is the only thing that "
         "executes the phase's geometry")
else:
    mirror_text = mirror.read_text(encoding="utf-8")
    for required in ("def test_thickness", "def test_integrity", "def test_settings"):
        if required not in mirror_text:
            fail(f"the mirror does not define {required.split()[-1]}; a group of checks has been dropped")
    # The cap-versus-wall defect is fixed; these keep it fixed. A reintroduced blend changes the number, and the
    # height-independence check is what names the failure mode rather than leaving a quietly different figure.
    if "reported wall is independent of shell height" not in mirror_text:
        fail("the mirror no longer asserts that the reported wall is independent of the body's height, which is the "
             "check that caught the cap-versus-wall defect")
    if "wall thickness recovered within 1%" not in mirror_text:
        fail("the mirror no longer asserts that the measured wall lands on the true wall, only that it does not exceed it")
    if "measured wall does not exceed the true wall" not in mirror_text:
        fail("the mirror no longer asserts that a measured wall never exceeds the true wall, which is the check that "
             "stops an over-read from passing a thin wall")

repository = (ROOT / "tools" / "validate_repository.py").read_text()
if "mirror_phase15.py" not in repository:
    fail("the behavioural mirror is not wired into validate_repository.py, so it would stop running and nothing would "
         "notice")

# The limitation must be recorded where a maintainer will see it, not only in a report.
analyser = (MF / "WallThicknessAnalyser.cs").read_text()
if "FIXED DEFECT" not in analyser:
    fail("the cap-versus-wall defect is not recorded in WallThicknessAnalyser.cs, so the next maintainer would not know "
         "why the sampling casts along the face normal instead of a smoothed blend")

# The fix itself: sampling must use the face's own normal. A blend is the exact thing that was wrong.
if not re.search(r'samples\.Add\(new SamplePoint\(point, outward, index / 3\)\)', analyser):
    fail("the thickness sampler no longer casts along the face's own normal, so the cap-versus-wall defect can return")
if re.search(r'0\.5d \+\s*\n?\s*\(normals\[', analyser):
    fail("the thickness sampler blends the face normal with vertex normals again, which is the defect that made the "
         "reported wall track the body's height")

# ---------------------------------------------------------------- every measured setting feature aggregates
#
# A fixed list of min-updated features is a trap: add a feature and forget to add it to the list, and a multi-stone run
# silently reports the first stone's value. Channel width and seat depth were both missing, so a tennis bracelet whose
# channel narrowed in the middle reported the first link's channel.
setting_src = (MF / "StoneSettingValidator.cs").read_text()
multi_start = setting_src.index('if (subject.Has("setting.stoneCount"))')
multi_end = setting_src.index('return subject;', multi_start)
multi = setting_src[multi_start:multi_end]
single_start = setting_src.index('subject.Measure("setting.stoneCount", 1)')
single_end = setting_src.index('return subject;', single_start)
single = setting_src[single_start:single_end]

# Every measurement the single-stone path records must also be min-updated on the multi-stone path. Otherwise it is
# recorded once and never revised, which for a worst-case aggregation is simply wrong.
single_features = set(re.findall(r'Measure\("([^"]+)"', single))
multi_features = set(re.findall(r'Measure\("([^"]+)"', multi))
# stoneCount is a counter, not a worst case; it is incremented rather than minimised.
uncarried = single_features - multi_features - {"setting.stoneCount", "setting.stoneDiameterMillimeters",
                                                "setting.stoneHeightMillimeters"}
if uncarried:
    fail("these setting measurements are recorded for the first stone but never aggregated across stones: " +
         ", ".join(sorted(uncarried)) + " - a multi-stone run would report the first stone's value")

# And the aggregation must be a Math.Min, not an assignment.
if not re.search(r'Math\.Min\(subject\.Value\("setting\.channelWidthMillimeters"\)', multi):
    fail("channel width is not aggregated worst-case across stones")
if not re.search(r'Math\.Min\(subject\.Value\("setting\.seatDepthMillimeters"\)', multi):
    fail("seat depth is not aggregated worst-case across stones")

# ---------------------------------------------------------------- the mirror's knowledge matches the real enums
#
# The mirror restates enum member names as plain strings, because it cannot reflect over C#. Guessing one wrong makes the
# mirror agree with itself while disagreeing with the product - it will happily "reject" a valid file and "accept" an invalid
# one. I guessed WaxPrinting and DieStriking for ManufacturingWorkflow; neither exists. This check compares the two lists.
def enum_members(path, name):
    text = (MF / path).read_text()
    start = text.index("enum " + name)
    end = text.index("}", start)
    body = text[start:end]
    return set(re.findall(r"^\s{4}(\w+)\s*=", body, re.M))

if "ACCEPTED = {" in mirror_text:
    expected = {
        "workflow": enum_members("ManufacturingProfile.cs", "ManufacturingWorkflow"),
        "authority": enum_members("ManufacturingProfile.cs", "ProfileAuthority"),
    }
    for key, real in expected.items():
        listed = re.search(key + r'":\s*\[([^\]]*)\]', mirror_text)
        if listed is None:
            fail(f"the mirror no longer lists the {key} members, so drift from the real enum would go unnoticed")
            continue
        mirror_members = set(re.findall(r'"([^"]+)"', listed.group(1)))
        missing = real - mirror_members
        extra = mirror_members - real
        if missing:
            fail(f"the mirror does not know these {key} members: {', '.join(sorted(missing))}")
        if extra:
            fail(f"the mirror lists {key} members that do not exist: {', '.join(sorted(extra))} - it would accept "
                 "files the product rejects")

# ---------------------------------------------------------------- using directives accompany the types they serve
#
# A file can be perfectly shaped, pass every structural check, and still not compile because a type it names has no using
# directive. My own scripted split of ProfileDocument.cs into a domain half and an infrastructure half dropped
# "using System.Globalization;" and left the domain half calling CultureInfo.InvariantCulture. No template check noticed.
USING_REQUIREMENTS = [
    ("CultureInfo", "System.Globalization", "CultureInfo"),
    ("JsonSerializer", "System.Text.Json", "JsonSerializer"),
    ("JsonPropertyName", "System.Text.Json.Serialization", "JsonPropertyName"),
]

for cs in sorted(MF.glob("*.cs")):
    text = cs.read_text()
    for type_name, directive, _ in USING_REQUIREMENTS:
        # Only an unqualified use needs a using directive: System.Globalization.CultureInfo compiles without one. The
        # lookbehind is what distinguishes the two, and its absence made this check report two files that were correct.
        uses_type = re.search(r"(?<![.\w])" + type_name + r"\b", text) is not None
        has_directive = re.search(r"^using " + re.escape(directive) + r";", text, re.M) is not None
        if uses_type and not has_directive:
            fail(f"{cs.name} uses {type_name} but has no 'using {directive};' - it cannot compile")

# And the reverse direction: the domain must not need a JSON package it does not reference.
for cs in sorted(MF.glob("*.cs")):
    text = cs.read_text()
    if re.search(r"^using System\.Text\.Json", text, re.M):
        fail(f"{cs.name} uses System.Text.Json, but the domain project is netstandard2.0 with no package references - "
             "this would not compile. Profile file IO belongs in Infrastructure (see ManufacturingProfileFile)")

# ---------------------------------------------------------------- profile files reach the host
#
# An export nothing can load and a registry nothing consults are not a feature. These check the seam end to end.
INFRA = ROOT / "src" / "Infrastructure" / "JJ.JewelCad.Infrastructure" / "Manufacturing"
RHINO_SERVICE = ROOT / "src" / "Rhino" / "JJ.JewelCad.RhinoPlugin" / "RhinoValidationCommandService.cs"

registry = INFRA / "ManufacturingProfileRegistry.cs"
if not registry.exists():
    fail("ManufacturingProfileRegistry.cs is missing: imported profiles would have nowhere to live and the host would "
         "never see them")
else:
    text = registry.read_text()
    for phrase, consequence in [
        ("built-in profile already uses the id",
         "an imported profile could take over a shipped id, changing what an old report's citation means"),
        ("already loaded at version",
         "two versions of the same workshop profile could both be live"),
        ("_imported.Remove(clash)",
         "a workshop could never correct its own profile without a reinstall"),
    ]:
        if phrase not in text:
            fail(f"ManufacturingProfileRegistry does not refuse or handle '{phrase}': {consequence}")

    # In-memory only: no file writes belong in a registry.
    if re.search(r"File\.WriteAllText|new StreamWriter", text):
        fail("ManufacturingProfileRegistry writes to disk: importing would persist a profile the user only opened to look at")

if not RHINO_SERVICE.exists():
    fail("RhinoValidationCommandService.cs is missing")
else:
    host = RHINO_SERVICE.read_text()
    if "_additionalProfiles" not in host:
        fail("the host cannot see any profile beyond the shipped ones, so an imported profile could be loaded and never applied")
    if "StandardProfiles.All.Concat" not in host:
        fail("the host does not search shipped profiles before imported ones, so an imported profile could shadow a shipped one")
    if re.search(r"private static ManufacturingProfile\? ResolveProfile", host):
        fail("ResolveProfile is static again but reads instance state; it cannot compile")

for problem in FAIL:
    print("  - " + problem)
print(f"Phase 15 checks: {len(FAIL)} problems across {len(sources)} domain files")
if not FAIL:
    print("PASS - the validation engine keeps geometry validity, rule compliance and manufacturing suitability as separate "
          "claims, never reports an unevaluated rule as a pass, ships every profile as guidance, and every mass figure "
          "names its basis.")
sys.exit(1 if FAIL else 0)
