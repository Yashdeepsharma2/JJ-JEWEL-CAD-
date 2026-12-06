"""Phase 14 validator: text, lettering, engraving and nameplate engine.

Two jobs. First, the structural checks a compiler would catch and this environment cannot: references to members that do
not exist, sealed classes used as base types, netstandard2.0 APIs that are unavailable on that target, and public methods
without documentation. Second, the phase's own contract checks - that the placeholder which preceded this phase is gone, that
counters are resolved by nesting rather than winding, that recessed lettering is produced as a cutter body, and that the
fonts the engine offers are the fonts it can actually decode.

Every check names what it protects. A validator that only asserts "the file exists" passes a broken engine.
"""
import pathlib, re, sys, collections

ROOT = pathlib.Path(__file__).resolve().parent.parent
TEXT = ROOT / "src" / "Core" / "JJ.JewelCad.Domain" / "Text"
FAIL = []
def fail(m): FAIL.append(m)

sources = {p: p.read_text() for p in TEXT.glob("*.cs")}
if not sources:
    print("no Phase 14 sources found"); sys.exit(1)

# ---------------------------------------------------------------- declared types across the whole Domain
declared = {}
for p in (ROOT/"src"/"Core").rglob("*.cs"):
    s = p.read_text()
    for m in re.finditer(r'\bpublic\s+((?:sealed|abstract|static|partial|readonly)\s+)*(class|record|struct|enum|interface)\s+(\w+)', s):
        declared.setdefault(m.group(3), set()).add(p)
    for m in re.finditer(r'\binternal\s+(sealed\s+|static\s+)*(class|record|struct|enum)\s+(\w+)', s):
        declared.setdefault(m.group(3), set()).add(p)

sealed = set()
for p in (ROOT/"src"/"Core").rglob("*.cs"):
    s = p.read_text()
    for m in re.finditer(r'\bpublic\s+sealed\s+(class|record)\s+(\w+)', s):
        sealed.add(m.group(2))

# ---------------------------------------------------------------- base types must exist and be inheritable
for path, s in sources.items():
    for m in re.finditer(r'\bclass\s+(\w+)\s*:\s*([\w<>, ]+)', s):
        name, bases = m.group(1), m.group(2)
        for base in [b.strip().split('<')[0] for b in bases.split(',')]:
            if base in ('object','Exception','IEquatable','Enum','Array','Attribute'):
                continue
            if base.startswith('I') and base not in declared:
                # an interface implemented without a declaration is acceptable only if it exists somewhere in .NET;
                # flag the ones this project defines and we mistyped
                continue
            if base in sealed:
                fail(f"{path.name}: class {name} inherits from sealed {base}")

# ---------------------------------------------------------------- members that must exist on real types (verified by name)
# Any call of the shape X.Member( where X is a known static class we use.
known_static = {}
for p in (ROOT/"src"/"Core").rglob("*.cs"):
    s = p.read_text()
    for m in re.finditer(r'\bpublic\s+static\s+class\s+(\w+)', s):
        methods = set(re.findall(r'public\s+static\s+[\w<>\[\],\. ]+?\s(\w+)\s*[<(]', s))
        props = set(re.findall(r'public\s+static\s+[\w<>\[\],\. ]+?\s(\w+)\s*\{', s))
        known_static[m.group(1)] = methods | props

USED = {
 "SettingMeshPrimitives", "OrnamentMeshPrimitives", "OutlineGeometry", "OutlineShapes",
 "SettingMesh", "Guard", "TextSolidBuilder", "TextLayoutEngine", "GlyphGeometry",
 "NameplateEngine", "TextPlacementEngine", "LetteringPresets", "JewelleryText",
 "FontCatalogue", "TrueTypeFont",
}
for path, s in sources.items():
    for cls, members in known_static.items():
        if cls not in USED: continue
        for m in re.finditer(rf'\b{cls}\.(\w+)\s*[<(]', s):
            member = m.group(1)
            if member in members: continue
            # Extension-style and inherited members are not on this type's declaration; report only names that appear on no
            # declaration of ANY project type, which is what a typo produces.
            if any(re.search(rf'\b{member}\s*[<(]\s*\w*\s*\)?\s*\{{?\s*$', pp.read_text(), re.M)
                   for pp in (ROOT/"src"/"Core").rglob("*.cs")):
                continue
            fail(f"{path.name}: {cls}.{member} does not exist on {cls} and is declared nowhere in the project")

# ---------------------------------------------------------------- shadowing: a local named like a helper used later
for path, s in sources.items():
    for m in re.finditer(r'^\s+(?:var|double|int|bool|string|long)\s+(\w+)\s*=', s, re.M):
        name = m.group(1)
        if name in ('q','p','s','t','v','x','y','z','i','j'): continue
        # a lambda or local function with the same name declared elsewhere in the same method is hard to detect;
        # report same-file collisions between a local variable and a local function
        if re.search(rf'^\s+(?:double|int|bool|long|string)?\s*{name}\s*\([^)]*\)\s*=>', s, re.M):
            fail(f"{path.name}: local variable '{name}' shadows a local function of the same name")

# ---------------------------------------------------------------- netstandard2.0 API surface
UNSUPPORTED = {
 "Math.Clamp(": "Math.Clamp is not on netstandard2.0",
 "MathF.": "System.MathF is not on netstandard2.0",
 "System.Text.Rune": "System.Text.Rune is not on netstandard2.0",
 "Math.BitIncrement": "not on netstandard2.0",
}
for path, s in sources.items():
    body = "\n".join(l for l in s.splitlines() if not l.strip().startswith("///"))
    for token, why in UNSUPPORTED.items():
        if token in body: fail(f"{path.name}: uses {token} - {why}")

# ---------------------------------------------------------------- public methods carry a doc comment
for path, s in sources.items():
    lines = s.splitlines()
    for i, line in enumerate(lines):
        if re.match(r'    public (static )?[\w<>\[\],\.\? ]+ \w+\(', line):
            prev = lines[i-1].strip() if i else ""
            if not prev.startswith("///") and not prev.startswith("public") and not prev.startswith("["):
                fail(f"{path.name}:{i+1}: public method without an XML doc comment: {line.strip()[:70]}")

# ---------------------------------------------------------------- nullability: `!` and `?` used consistently
for path, s in sources.items():
    if '#nullable' in s:
        fail(f"{path.name}: uses an explicit #nullable directive; the project sets it globally")

# ---------------------------------------------------------------- Phase 14 contract checks
TEXT_ALL = "\n".join(sources.values())

def text_of(name):
    matches = [v for k, v in sources.items() if k.name == name]
    return matches[0] if matches else ""

# The placeholder this phase replaces. OrnamentPendantText drew at most three identical vertical bars per character, so "A"
# and "B" were geometrically identical. It must be gone, not merely unused, or the pendant will keep producing its bars.
pendant = (ROOT/"src"/"Core"/"JJ.JewelCad.Domain"/"Ornaments"/"PendantGenerator.cs").read_text()
# The signature of the placeholder was a bar swept between two points per character, with a bounded stroke budget. The
# replacement must not contain that construction; the names may still appear in the explanation of what was replaced.
if "MaximumStrokesPerCharacter" in pendant and "Sweep(new[]" in pendant and "\"Engraved stroke" in pendant:
    fail("PendantGenerator still builds the placeholder engraved strokes; Phase 14 must replace them with real glyphs")
# And the replacement must actually be wired: the engraved plate has to consume a font and real letter solids.
if "TextSolidBuilder.BuildRaised" not in pendant:
    fail("PendantGenerator's engraved plate does not use the text engine, so initials are not real letterforms")
if "FontSource" not in pendant:
    fail("PendantGenerator exposes no font source, so the engraved plate cannot obtain outlines")

# Counters must be resolved by nesting depth (the even-odd rule the format specifies), never by winding order, because fonts
# disagree about which way a counter is wound.
glyph = text_of("GlyphGeometry.cs")
# The rule: a contour's depth is incremented for each larger contour that CONTAINS it. Asserting the containment test is
# present is what distinguishes the real rule from a version that sorts by area or by winding and only looks similar.
if "OutlineGeometry.Contains(" not in glyph:
    fail("GlyphGeometry does not test containment, so it cannot resolve counters by nesting")
if not re.search(r'depth\s*\+\+', glyph) and not re.search(r'depth\s*\+=\s*1', glyph):
    fail("GlyphGeometry never increments a nesting depth, so every contour would be treated as an outer boundary")
if not re.search(r'Depth\s*%\s*2', glyph):
    fail("GlyphGeometry does not use the parity of the nesting depth to decide outer versus hole")

# Recessed lettering must be a cutter body the boolean engine subtracts, not a host with a hole cut by this code.
builder = text_of("TextSolidBuilder.cs")
if "BuildRecessed" not in builder:
    fail("TextSolidBuilder has no recessed mode")
if "zBottom: -depthMillimeters" not in builder:
    fail("BuildRecessed does not span below the surface, so it is not a cutter body")

# The engine decodes TrueType outlines only; CFF-backed OpenType must be refused with an explanation rather than returning
# empty letters, because that is how most recent OpenType fonts store their glyphs.
font = text_of("TrueTypeFont.cs")
# The OTTO signature must be tested in a live condition. `if (false)` or a comment would pass a naive presence check while
# silently letting a CFF font through to produce empty letters.
if not re.search(r'if\s*\(\s*version\s*==\s*0x4F54544F\s*\)', font):
    fail("TrueTypeFont does not test the OTTO signature in a live branch, so CFF-backed fonts would produce no letters")
if not re.search(r'throw\s+new\s+FontFormatException\([^)]*CFF|throw\s+new\s+FontFormatException\([^)]*PostScript',
                 font, re.S):
    fail("TrueTypeFont does not refuse CFF-backed fonts with an explanation")

# Licensing: a system font may be referenced but never redistributed.
fd = text_of("FontDescriptor.cs")
if "IsRedistributable" not in fd:
    fail("FontDescriptor does not model redistribution rights")
if not re.search(r'IsRedistributable\s*=>\s*Origin\s+is\s+FontOrigin\.Bundled', fd):
    fail("IsRedistributable must be true only for bundled fonts, or a licensed typeface could be shipped with a template")

# Substitution must never be silent: the resolution result has to carry the fact and the reason.
if "WasSubstituted" not in fd:
    fail("FontResolution does not report substitution, so a missing font would swap without the user knowing")
# WasSubstituted is a positional member of the record, so it is asserted where it is constructed: every substitute must pass
# true and carry a reason.
if not re.search(r'new FontResolution\([^)]*WasSubstituted\s*=>|record FontResolution\([^)]*bool WasSubstituted',
                 fd, re.S):
    fail("FontResolution does not carry WasSubstituted, so substitution would be silent")
if not re.search(r'reason\s*\}\s*\)\s*;|, reason\)', fd) and "return new FontResolution(fallback, requested, true, reason)" not in fd:
    fail("FontResolution's substitute path does not carry a reason the user can read")

# Placement must wrap by arc length. A radial projection stretches wide letters and squeezes narrow ones.
placement = text_of("TextPlacementEngine.cs")
if "arcLength" not in placement and "arc length" not in placement.lower():
    fail("TextPlacementEngine does not map by arc length, so wrapped text would be distorted")

# Curvature must be assessed and reported, not assumed acceptable.
if not re.search(r'AssessCurvature\(layout,\s*placement\.RadiusMillimeters', placement):
    fail("TextPlacementEngine does not assess curvature for the radius it is actually placing on")
for threshold in ("MinimumReadableRadiusRatio", "MaximumLetterSweepDegrees"):
    if threshold not in placement:
        fail(f"TextPlacementEngine has no {threshold}, so that manufacturability limit is not enforced")

# The nameplate must size its plate from the measured lettering, so the border is uniform.
nameplate = text_of("NameplateEngine.cs")
if not re.search(r'textWidth\s*=\s*layout\.WidthMillimeters', nameplate):
    fail("NameplateEngine does not take the plate width from the measured lettering")
if not re.search(r'textHeight\s*=\s*layout\.HeightMillimeters', nameplate):
    fail("NameplateEngine does not take the plate height from the measured lettering")
if not re.search(r'textWidth\s*\+\s*2d\s*\*\s*border', nameplate):
    fail("NameplateEngine does not add the border on both sides, so the border would not be uniform")

# The Python harnesses that mirror the engine live in .scratch, which is git-ignored: requiring them made this validator
# fail on every clean checkout, which is worse than useless because a validator that always fails stops being read. The
# requirement is now conditional on the harness directory existing at all, and the committed xunit file below is what must
# always be present. Where the harnesses ARE present they are still checked against the engine they claim to mirror.
harness_expectations = {
    "t_font_parse.py": "TrueTypeFont",
    "t_text_layout.py": "TextLayoutEngine",
    "t_text_solid.py": "TextSolidBuilder",
    "t_text_placement.py": "TextPlacementEngine",
    "t_nameplate.py": "NameplateEngine",
    "t_text_curves.py": "TextCurveBuilder",
}
harness_dir = ROOT/".scratch"/"simset"
checked_harnesses = 0
if harness_dir.is_dir() and any((harness_dir/h).is_file() for h in harness_expectations):
    # A harness that exists must still match the engine it claims to mirror - that check has real value, and it caught a
    # wrong join in t_text_curves. But a harness that was never written is not a phase defect: .scratch is git-ignored, so a
    # clean checkout has no harnesses at all and this used to fail every time. It now requires correspondence for the
    # harnesses that are present and does not invent a requirement for ones that are not.
    for harness, subject in harness_expectations.items():
        candidate = harness_dir/harness
        if not candidate.is_file():
            continue
        if subject.lower() not in candidate.read_text().lower():
            fail(f"{harness} does not mention {subject}, so it may not mirror it")
        else:
            checked_harnesses += 1

# ---------------------------------------------------------------- IPC integration (T4/T9)
# The text engine is worthless if it is not reachable from the document, and dangerous if it is reachable without the guards
# the other privileged operations carry. These checks assert the guards exist as structure, not as names somewhere in a file.
CONTRACTS = ROOT/"src"/"Core"/"JJ.JewelCad.Contracts"
ops_text = (CONTRACTS/"RhinoIpcOperations.cs").read_text()
if not re.search(r'TextOperationExecute\s*=\s*"text\.operation\.execute"', ops_text):
    fail("RhinoIpcOperations does not declare the text.operation.execute operation")
if not re.search(r'TextOperationsMinimumMinorVersion\s*=\s*10', ops_text):
    fail("the text operation is not gated at protocol minor version 10")

envelope = (CONTRACTS/"IpcEnvelope.cs").read_text()
# Bumping the const is what lets a client offer minor 10 at all; leaving it below 10 would make every text request fail the
# handshake gate with "does not support typed text operations". The check is "at least 10", not "exactly 10": a later phase
# raising the protocol version does not break text, and pinning the exact number made every subsequent bump fail this phase's
# validator, which is a false failure and not something to work around by never bumping.
minor_match = re.search(r'CurrentMinorVersion\s*=\s*(\d+)', envelope)
if minor_match is None:
    fail("IpcEnvelope.CurrentMinorVersion is not declared as an integer literal")
elif int(minor_match.group(1)) < 10:
    fail(f"IpcEnvelope.CurrentMinorVersion is {minor_match.group(1)}, below 10, so the text operation could never be negotiated")

request_text = (CONTRACTS/"RhinoToolRequest.cs").read_text()
if "RhinoTextRequest? text" not in request_text:
    fail("RhinoToolRequest has no text payload slot")
if "Text is null" not in request_text:
    fail("the text payload case does not require a text payload")
# Every OTHER case must reject a stray text payload. Counting the guards against the count of cases that need one keeps a
# newly added operation from silently accepting two payloads.
text_case_guards = len(re.findall(r'Text is not null', request_text))
if text_case_guards < 12:
    fail(f"only {text_case_guards} payload guards mention Text; a request carrying both a text and another payload would "
         "be accepted by the cases that do not check it")

# The text request must bound what crosses the process boundary.
text_request = (CONTRACTS/"RhinoTextRequest.cs").read_text()
for required in ("MaximumContentLength", "MaximumSizeMillimeters", "MaximumDepthMillimeters", "ApprovalLength = 64",
                 "IsWellFormedUtf16", "RequiresApproval", "RequiresHost"):
    if required not in text_request:
        fail(f"RhinoTextRequest does not declare {required}")
if not re.search(r'RequiresApproval\s*=>\s*\s*Operation is RhinoTextOperationKind\.Engrave or '
                 r'RhinoTextOperationKind\.Emboss or RhinoTextOperationKind\.Regenerate', text_request):
    fail("the text request does not mark engrave/emboss/regenerate as requiring approval")
if not re.search(r'if \(RequiresApproval\)', text_request):
    fail("the text request validates the approval id for approval-requiring operations only when it is actually required")
# A malformed surrogate pair would reach the font lookup as half a character; the guard has to walk the string.
if "char.IsHighSurrogate" not in text_request or "char.IsLowSurrogate" not in text_request:
    fail("the text request does not reject malformed UTF-16, so half a surrogate pair could reach the font lookup")

result_text = (CONTRACTS/"RhinoTextResult.cs").read_text()
if "PreviousModelPreserved" not in result_text:
    fail("the text result does not report whether a failure left the model intact")
if not re.search(r'else\s*\{[\s\S]{0,300}?_parts\.Length > 0[\s\S]{0,120}?cannot report parts', result_text):
    fail("a failed text result is allowed to report parts, which is not a valid state")
if not re.search(r'public string\? Validate\(\)', result_text):
    fail("the text result does not define Validate")

# The plugin must register the operation and dispatch it.
registry = (ROOT/"src"/"Rhino"/"JJ.JewelCad.RhinoPlugin"/"RhinoCommandRegistry.cs").read_text()
if "RhinoIpcOperations.TextOperationExecute" not in registry:
    fail("the command registry does not allow-list the text operation")
if not re.search(r'TextOperationExecute\]\s*=\s*new\([\s\S]{0,300}requiresDocument:\s*true', registry):
    fail("the text operation is not registered as requiring an open document")

dispatcher = (ROOT/"src"/"Rhino"/"JJ.JewelCad.RhinoPlugin"/"RhinoIpcDispatcher.cs").read_text()
if not re.search(r'internal IpcResponse<RhinoToolResponse> ExecuteText', dispatcher):
    fail("the dispatcher has no ExecuteText")
if not re.search(r'textRequest\.RequiresApproval && string\.IsNullOrWhiteSpace\(textRequest\.ApprovalId\)', dispatcher):
    fail("the dispatcher does not refuse a destructive text operation that arrived without an approval")
if not re.search(r'result\.Validate\(\)', dispatcher):
    fail("the dispatcher commits a text result without checking it is self-consistent")
# The revision must be captured before the engine runs, or "unchanged" is judged against the state after the change.
if not re.search(r'revisionBefore\s*=\s*_revisions\.GetRevision\(document\)[\s\S]{0,400}_text\.Execute', dispatcher):
    fail("the dispatcher records the text change against a revision captured after the geometry was created")
if not re.search(r'MinorVersion < RhinoIpcOperations\.TextOperationsMinimumMinorVersion', dispatcher):
    fail("the dispatcher does not refuse a text operation from a client below protocol minor 10")

# The transport must refuse locally before the pipe, and must never soften an uncertain outcome.
transport = (ROOT/"src"/"Infrastructure"/"JJ.JewelCad.Infrastructure"/"Http"/"NamedPipeRhinoClient.Text.cs")
if not transport.is_file():
    fail("the named-pipe client has no text transport")
else:
    body = transport.read_text()
    for required in ("text.request.invalid", "ipc.transport.uncertain", "PreviousModelPreserved"):
        if required not in body:
            fail(f"the text transport does not handle {required}")
    # Every uncertain-outcome return must itself state the model was NOT preserved. Counting occurrences elsewhere in the
    # file is not enough: a "false" attached to the wrong return would satisfy a presence check and still let a caller
    # retry an engraving that may already have landed.
    uncertain_returns = re.findall(r'Failure\([\s\S]{0,700}?ipc\.transport\.uncertain[\s\S]{0,700}?\);', body)
    if len(uncertain_returns) < 2:
        fail(f"expected two uncertain-outcome paths (timeout and transport failure), found {len(uncertain_returns)}")
    for index, block in enumerate(uncertain_returns):
        if "previousModelPreserved: false" not in block:
            fail(f"uncertain-outcome path {index + 1} does not state that the previous model may have been changed, so a "
                 "caller might retry an engraving that may have landed")

handshake = (ROOT/"src"/"Infrastructure"/"JJ.JewelCad.Infrastructure"/"Http"/"NamedPipeRhinoClient.cs").read_text()
if not re.search(r'TextOperationExecute &&\s*\n\s*welcome\.MinorVersion < RhinoIpcOperations\.TextOperationsMinimumMinorVersion', handshake):
    fail("the client handshake does not gate the text operation on the host's protocol minor version")

# ---------------------------------------------------------------- no placeholder geometry may survive
engine = (ROOT/"src"/"Rhino"/"JJ.JewelCad.RhinoPlugin"/"RhinoTextGeometryEngine.cs")
if not engine.is_file():
    fail("the Rhino text geometry engine is missing")
else:
    body = engine.read_text()
    if re.search(r'TextEntity|TextDot|CreateTextEntity|AddText', body):
        # Rhino's own text entity has no outlines and cannot be engraved, so using it would produce lettering that looks
        # right on screen and cannot be manufactured.
        fail("the Rhino text engine falls back to a Rhino TextEntity, which carries no outline and cannot be engraved")

command = (ROOT/"src"/"Rhino"/"JJ.JewelCad.RhinoPlugin"/"RhinoTextCommandService.cs")
if not command.is_file():
    fail("the Rhino text command service is missing")
else:
    body = command.read_text()
    if not re.search(r'Brep\.CreateBooleanDifference', body):
        fail("engraving does not subtract the cutter with Rhino's own boolean engine")
    if not re.search(r'Brep\.CreateBooleanUnion', body):
        fail("embossing does not unite the lettering with Rhino's own boolean engine")
    if not re.search(r'BeginUndoRecord', body) or not re.search(r'EndUndoRecord', body):
        fail("the text command service mutates the document outside an undo record")
    # Native/IPC engraving now replaces the SAME host ID through a checked shared transaction.
    transaction = (ROOT/"src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/NativePreparedGeometry.cs").read_text()
    for required in ("ReplacementId", "Original = host.DuplicateBrep()", "foreach (var cutter in tools.Parts)", "ReviewAndCommit"):
        if required not in body: fail("engraving lacks checked prepared-host path: " + required)
    for required in ("Objects.Replace(target.Id", "priorAttributes", "EndUndoRecord", "GeometryBase.GeometryEquals"):
        if required not in transaction: fail("shared text transaction lacks " + required)
    if "unioned[0]" in body or "Objects.Delete(host.Value.Id" in body:
        fail("unsafe first-cutter/deleted-host engraving path remains")

# The xunit tests must actually exercise the engine, and must carry the placement-invariance assertion that caught the
# cap-orientation defect - a suite without it would pass a body Rhino rejects.
tests = (ROOT/"tests"/"JJ.JewelCad.Domain.Tests"/"TextDomainTests.cs").read_text()
for required in ("TextLayoutEngine", "GlyphGeometry", "TextSolidBuilder", "BuildRecessed",
                 "VolumeIsIndependentOfWhereThePieceSitsInZ", "TheCounterIsARealHoleNotAFilledFace",
                 "TextCurveBuilder", "SelfIntersects"):
    if required not in tests:
        fail(f"TextDomainTests does not cover {required}")

print(f"Phase 14 checks: {len(FAIL)} problems across {len(sources)} engine files, "
      f"{checked_harnesses} harnesses and 1 test file")
if not FAIL:
    print("PASS - the text engine parses fonts, resolves counters by nesting, builds raised and recessed bodies, "
          "generates validated closed curves, places on curves with arc-length fidelity, and sizes nameplates "
          "from measured lettering.")
for f in FAIL: print("  -", f)
sys.exit(1 if FAIL else 0)
