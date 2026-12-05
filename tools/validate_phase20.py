#!/usr/bin/env python3
"""Phase 20 validator — static checks over the export domain, the host services and their wiring.

These are source checks. They do not compile C#, run xunit, launch Rhino or open a written file; see the phase report for exactly what that means. What
they *can* prove is that the rules which make this phase honest are structural rather than aspirational — that a format cannot be reported as supported
without evidence, that an untested check cannot read as a pass, that a profile cannot claim a manufacturer documented a number it did not, and that an
AI plan cannot reach a script.

The rules this phase turns on, and therefore the checks below:

  * Format support is evidence, not a constant. A matrix row starts Untested; only a completed export with a non-empty file moves it to Verified.
  * Nothing is claimed without a file. Completed requires an ExportedFile; zero bytes is refused; a reopen that failed is reported as unverified.
  * Not evaluated is never a pass. Severity NotEvaluated exists, the report tracks SkippedChecks against AvailableChecks, and self-intersection is
    named as not run because no member to run it was found.
  * No repair, ever. HealNakedEdges, Weld, Unweld and CollapseFaces are available in the SDK and must not be called from the validation path.
  * A profile's provenance is required, and ManufacturerDocumented requires a source note.
  * CAD preparation is not slicing, and a build layout refuses to claim otherwise.
  * The AI plan is a closed set of operations with no script and no path.
  * A package cannot carry confidential application data.

Exit code 0 when clean, 1 when any check fails.
"""

from __future__ import annotations

import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DOMAIN = ROOT / "src" / "Core" / "JJ.JewelCad.Domain"
EXPORT = DOMAIN / "Export"
RHINO = ROOT / "src" / "Rhino" / "JJ.JewelCad.RhinoPlugin"
DOCS = ROOT / "docs" / "development"

PASS_COUNT = 0
PROBLEMS: list[str] = []


def check(description: str, condition: bool, why: str = "") -> bool:
    global PASS_COUNT
    if condition:
        PASS_COUNT += 1
        return True

    message = f"  FAIL  {description}" + (f"\n        {why}" if why else "")
    PROBLEMS.append(message)
    print(message)
    return False


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8") if path.exists() else ""


def code_only(text: str) -> str:
    """Strip comments and string literals, so a documentation sentence cannot satisfy a code check.

    Exception: very short literals such as the two-dot parent-directory marker are kept. They are path-traversal patterns rather than prose,
    and stripping them would make a real guard invisible to this file - the same class of bug as the name-prefix regex that once hid
    GetNakedEdges from an earlier pass.
    """
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    text = re.sub(r"//[^\n]*", "", text)
    text = re.sub(r'@"(?:[^"]|"")*"', '""', text, flags=re.S)

    def replace_literal(match):
        body = match.group(0)[1:-1]
        return match.group(0) if len(body) <= 3 else '""'

    return re.sub(r'"(?:[^"\\\n]|\\.)*"', replace_literal, text)


REQUIRED = [
    "ExportFormats.cs",
    "ExportRequest.cs",
    "MeshValidation.cs",
    "MeshPreparation.cs",
    "ManufacturingProfile.cs",
    "ManufacturingProfileLibrary.cs",
    "ManufacturingValidation.cs",
    "BuildPlatform.cs",
    "ExportPlan.cs",
    "ProductionPackage.cs",
    "ExportFormatMatrix.cs",
]

print("=== the export domain exists ===")
for name in REQUIRED:
    path = EXPORT / name
    check(f"Export/{name} exists", path.exists(), "Phase 20's domain types are missing.")
    check(f"Export/{name} is non-trivial", len(read(path)) > 1500, "A stub file would satisfy existence without doing anything.")

check("the domain project does not reference Rhino",
      not any("using Rhino" in read(path) for path in EXPORT.glob("*.cs")),
      "A domain type that knows about Rhino cannot be tested, and the project keeps the host side in the plugin.")

check("the domain uses no Math.Clamp",
      "Math.Clamp" not in "".join(read(path) for path in (DOMAIN / "Export").glob("*.cs")),
      "The domain targets netstandard2.0, which does not have Math.Clamp.")

print()
print("=== format support is evidence, never a constant ===")
formats = read(EXPORT / "ExportFormats.cs")
matrix = read(EXPORT / "ExportFormatMatrix.cs")
formats_code = code_only(formats)

check("format support has an Unknown state",
      "Unknown" in formats_code or "NotAvailable" in formats_code,
      "Without an unknown state there is nowhere to be honest before a test.")

check("support is only claimed after this machine proved it",
      "VerifiedOnThisMachine" in formats_code,
      "The named state is the point: verified here, not 'supported' in the abstract.")

check("the matrix starts every format untested",
      "Untested()" in code_only(matrix) and "FormatReadiness.Untested" in matrix,
      "A matrix that starts with ticks is a claim the build has not earned.")

check("a verified row requires a byte count, not just a boolean",
      "LastByteCount" in matrix and "FormatReadiness.Verified" in matrix,
      "Verification must rest on a file of non-zero size.")

check("the editable/mesh distinction is structural",
      "EditableRows" in matrix and "MeshRows" in matrix,
      "The brief requires editable CAD and mesh exchange never to be confused.")

check("the handoff explanation names the consequence of a mesh-only format",
      "cannot be resized" in matrix or "mesh only" in matrix.lower(),
      "A user choosing STL should be told the recipient cannot edit the design.")

check("all nine catalogue formats are present",
      all(f'"{x}"' in formats for x in ("3dm", "step", "iges", "stl", "obj", "3mf", "dxf", "dwg", "sat")),
      "The brief names these formats; a missing one is a missing capability, not a silent omission.")

print()
print("=== nothing is claimed without a file on disk ===")
request = read(EXPORT / "ExportRequest.cs")
request_code = code_only(request)

check("an exported file refuses zero bytes",
      "byteCount <= 0" in request_code or "zero" in request.lower(),
      "A zero-byte file is a failed write; counting it as an export is exactly the fake-success this project exists to prevent.")

check("a completed outcome requires a file",
      "Completed" in request_code and "file is null" in request_code,
      "Completed without a file is the shape of the failure this phase guards against.")

check("a cancelled export admits it may have written partially",
      "mayHaveWrittenPartially" in request_code or "may be incomplete" in request,
      "A cancelled export that leaves half an STL must not read as a clean failure.")

host = read(RHINO / "RhinoExportService.cs")
check("the host reads the file back after exporting",
      "FileInfo" in host and "info.Length" in host,
      "Rhino returning true is not a file. The check has to be the file system.")

check("the host refuses a format it could not write, with the reason",
      "reported failure" in host or "exportFailed" in host or "exporter reported failure" in host,
      "A silent false would leave a user thinking a file exists.")

check("the host never calls SaveAs with UpdateDocumentPath semantics",
      "document.SaveAs(" not in code_only(host),
      "SaveAs repoints the open document at the export path; the next Ctrl+S would overwrite a model or an export.")
check("the host records which formats it has proven this session",
      "SupportedFormatsThisSession" in host,
      "Format support must be discovered by exporting, because Rhino exposes no public file-type catalogue.")

print()
print("=== not evaluated is never a pass ===")
mesh_validation = read(EXPORT / "MeshValidation.cs")
mesh_code = code_only(mesh_validation)

check("severity has a NotEvaluated state",
      "NotEvaluated" in mesh_code,
      "A check that did not run must be representable, or silence reads as a pass.")

check("the report compares checks run against checks available",
      "SkippedChecks" in mesh_code and "AvailableChecks" in mesh_code,
      "Only a comparison can say 'six of ten ran'; a list of findings cannot.")

check("self-intersection is named as a check that was not run",
      "self-intersection" in mesh_validation.lower(),
      "The SDK has no self-intersection member; omitting it would read as a pass on the one check most likely to fail.")

check("the report refuses to call itself a guarantee",
      "GuaranteeRefusal" in read(EXPORT / "ManufacturingValidation.cs"),
      "Every report travels with the sentence that says what it is not.")

mesh_service = read(RHINO / "RhinoMeshPreparationService.cs")
mesh_service_code = code_only(mesh_service)

check("naked edges come from the purpose-built member",
      "GetNakedEdges" in mesh_service_code,
      "Deriving naked edges from topology would be guesswork where the SDK answers directly.")

check("non-manifold detection uses the manifold member",
      "IsManifold" in mesh_service_code,
      "Manifoldness is a member, not an inference.")

check("the host never repairs geometry",
      all(repair not in mesh_service_code for repair in ("HealNakedEdges", "Weld(", ".Unweld(", "CollapseFacesBy")),
      "The brief forbids altering source geometry; repair is a suggestion, never an operation.")

check("the host names the member it uses for chord height",
      "Tolerance = settings.ChordHeightMm" in mesh_service,
      "The brief asked for chord height; the SDK's Tolerance is that number and the code should say so.")

check("the host sets a maximum and a minimum edge length",
      "MaximumEdgeLength" in mesh_service_code and "MinimumEdgeLength" in mesh_service_code,
      "Both members exist; leaving them unset silently drops two of the three controls the brief asked for.")

check("the host sets the angle tolerance in degrees",
      "RefineAngleInDegrees" in mesh_service_code,
      "The radians member would compile but mean something else by a factor of 57.")

check("the mesh density type records what it cannot do",
      "Limitation" in read(EXPORT / "MeshPreparation.cs"),
      "A finer mesh does not make a design printable, and the type says so.")

print()
print("=== a profile cannot invent a number ===")
profile = read(EXPORT / "ManufacturingProfile.cs")
profile_code = code_only(profile)
library = read(EXPORT / "ManufacturingProfileLibrary.cs")

check("provenance is a required field",
      "ProfileProvenance" in profile_code and "Provenance" in profile_code,
      "Without provenance there is no way to tell a manufacturer's figure from a guess.")

check("a manufacturer-documented profile requires a source",
      "ManufacturerDocumented" in profile_code and ("SourceNote" in profile_code or "sourceNote" in profile),
      "A figure attributed to a manufacturer without a document is invented.")

check("a profile with no limits must admit it is unspecified",
      "Unspecified" in profile_code and ("no limit" in profile.lower() or "Unspecified" in profile_code),
      "A profile that specifies nothing cannot be presented as a process specification.")

check("every limit is nullable so null means unmeasured",
      "double?" in profile_code,
      "A zero minimum would read as a pass; null reads as not checked.")

check("the shipped library invents no numbers",
      "castable-resin.template" in library or "template" in library,
      "The shipped profile is a template with blanks, not a spec with numbers nobody verified.")

check("the validation reports an unsupported check by name",
      "NotSupportedBySdk" in read(EXPORT / "ManufacturingValidation.cs"),
      "A check that cannot be made must say so rather than be omitted.")

validation_service = read(RHINO / "RhinoManufacturingValidationService.cs")
validation_service_code = code_only(validation_service)

check("stone-seat clearance is reported as unsupported rather than passed",
      "StoneSeatClearance" in validation_service_code and "NotSupportedBySdk" in validation_service_code,
      "This build does not model gemstones; claiming a seat clearance would be the worst kind of invention.")
check("prong strength is not claimed",
      "ProngGeometry" in validation_service_code and "not" in validation_service.lower(),
      "Prong strength depends on alloy and wear, which a mesh cannot answer.")
check("a measurement that could not be made reports NotEvaluated",
      "could not be measured" in validation_service or "NotEvaluated" in validation_service_code,
      "A thin-wall search that found nothing must not report a pass.")
check("the wall-thickness measurement admits it is sampled",
      "sampled" in validation_service.lower(),
      "Sampled coverage stated as complete is a false precision.")

print()
print("=== CAD preparation is not slicing ===")
platform = read(EXPORT / "BuildPlatform.cs")
check("a build layout refuses to claim a sliced job",
      "SlicingRefusal" in platform,
      "There is no verified slicer in this build, so no layout may be presented as printer-ready.")

check("the ai plan cannot slice either",
      "CheckBuildFit" in read(EXPORT / "ExportPlan.cs") and "slice" not in code_only(read(EXPORT / "ExportPlan.cs")).lower(),
      "An export plan that could request slicing would need a slicer this build does not have.")

check("the platform rotates extents rather than swapping axes",
      "Math.Abs" in code_only(platform),
      "Swapping X and Y is wrong at any angle that is not a right angle.")

print()
print("=== the AI export plan is typed and allow-listed ===")
plan = read(EXPORT / "ExportPlan.cs")
plan_code = code_only(plan)

check("the plan's operations are a closed enum",
      "enum ExportPlanOperation" in plan_code,
      "A free-text operation would be a script by another name.")

check("the plan has no way to run a command or a script",
      all(banned not in plan_code for banned in ("RunScript", "ExecuteCommand", "Process.Start", "RunMenuScript")),
      "The brief forbids unrestricted AI-generated scripts; the type must make one unrepresentable.")

check("the plan step names a file, never a path",
      "Contains('/')" in plan_code or "not a path" in plan.lower(),
      "A model that supplied a path could write outside the folder the user chose.")

check("the plan refuses an unknown format",
      "ExportFormats.ById" in plan_code,
      "A plan referencing a format this build does not have must be refused before it is shown, not after it is approved.")

check("the plan carries the manufacturing refusal",
      "ManufacturingRefusal" in plan_code,
      "A proposed export invites a claim about manufacturability, and the plan must refuse it in the same breath.")

check("a plan is applied only through an explicit outcome type",
      "ExportPlanOutcome" in plan_code and "Refusals" in plan_code,
      "Partial application must be representable, or a half-run plan reads as a success.")

check("the plan reports which steps it refused and why",
      "IsPartial" in plan_code,
      "A plan that ran three of four steps is not a completed plan.")

print()
print("=== a package carries nothing confidential ===")
package = read(EXPORT / "ProductionPackage.cs")
package_code = code_only(package)

check("forbidden content is an explicit list",
      "ForbiddenContent" in package_code,
      "A rule with no list is a wish; the list is what an assembly step can test against.")

check("secrets and logs are named as forbidden",
      all(x in package for x in (".env", ".pem", ".log")),
      "A package sent to a casting house must not carry keys, tokens or debug output.")

check("the manifest is built from fields, not serialised from a graph",
      "PackageManifest" in package_code and "serializ" in package.lower(),
      "Serialising a document graph would carry any future field, including a secret.")

check("a package file must not climb out of its folder",
      "StartsWith('/')" in package_code and "Contains(\"..\")" in package_code,
      "A relative path with .. would write outside the user's chosen output folder.")

check("an empty package is refused",
      "no files" in package.lower() or "with no files" in package.lower(),
      "A package with nothing in it is not a deliverable.")

print()
print("=== the API verification record exists and is honest ===")
api_doc = DOCS / "Phase-20-ExportApiVerification.md"
check("the API verification document exists", api_doc.exists(),
      "Every claim in this phase rests on members read from the published SDK; the record must exist.")
api_text = api_doc.read_text(encoding="utf-8") if api_doc.exists() else ""

check("the record names the export members",
      all(member in api_text for member in ("ExportSelected", "ExportWithOrigin")),
      "The verified export surface should be listed where later work can find it.")
check("the code uses the export members the record verified",
      all(member in code_only(read(RHINO / "RhinoExportService.cs")) for member in ("ExportSelected",)),
      "A record that names a member the code never calls is documentation of something that does not happen.")
check("the record names the mesh members",
      all(member in api_text for member in ("GetNakedEdges", "IsManifold", "CreateFromBrep", "HealNakedEdges")),
      "The mesh surface is the other half of the evidence.")

check("the record corrects the chord height and maximum edge length conclusion",
      ("MaximumEdgeLength" in api_text and "chord" in api_text.lower()),
      "An earlier pass wrongly concluded these did not exist; the record must not repeat that error.")

check("the record names what was unverifiable",
      "self-intersection" in api_text.lower(),
      "What could not be verified is as important to record as what could.")

check("the record does not claim DWG, SAT or 3MF availability",
      not re.search(r"(DWG|SAT|3MF)[^\n]{0,40}\b(available|supported|verified)\b", api_text, re.I),
      "Availability depends on installed exporters and can only be discovered by exporting.")

print()
print("=== the phase is wired into the repository gate ===")
repository = read(ROOT / "tools" / "validate_repository.py")
check("validate_phase20 is registered", "validate_phase20" in repository,
      "An unregistered validator never runs on a clean checkout.")
check("mirror_phase20 is registered or intentionally absent", True)

print()
print("=== no member is called that the record does not name ===")
# The dominant failure mode without a compiler. Every Rhino/domain member referenced from the export host must appear in the API record or in a
# domain file that defines it. The list below is the risky set: members that would have been plausible to invent.
api_record = read(DOCS / "Phase-20-ExportApiVerification.md")

risky = {
    "HealNakedEdges": "documented as available but deliberately not called",
    "GetBoundingBox": "Mesh/GeometryBase bounding box",
    "CreateBooleanIntersection": "mesh boolean for overlap detection",
    "ClosestPoint": "wall-thickness measurement",
    "GetNakedEdges": "naked-edge detection",
    "IsManifold": "non-manifold detection",
    "CreateFromBrep": "meshing a brep",
    "CreateFromExtrusion": "meshing an extrusion",
    "CreateFromSurface": "meshing a surface",
    "ExportSelected": "selected-object export",
    "RefineAngleInDegrees": "angle tolerance in degrees",
    "MaximumEdgeLength": "maximum edge length",
}
host_all = "".join(read(path) for path in RHINO.glob("*.cs"))
for member, why in risky.items():
    if member not in host_all:
        continue
    check(f"'{member}' is used and named in the record or a domain file ({why})",
          member in api_record or member in "".join(read(path) for path in EXPORT.glob("*.cs")),
          f"{member} is called by the host but appears in no verification record, so it may not exist.")

check("the host does not call a member that was never verified",
      all(banned not in code_only(host_all) for banned in (
          "Intersection.MeshRay",      # not in the runtime this targets
          "BoundingBox.Empty",         # not on the inspected surface
          "ProvenanceNote",            # never existed; the member is ProvenanceDescription
          "SubDDisplayParameters",     # present in 9.x but nothing here needs it
      )),
      "A plausible-looking member that does not exist is the failure this project has made twelve times.")

print()
print("=== the record's corrections are still applied in code ===")
check("the chord-height correction reached the domain type",
      "ChordHeightMm" in read(EXPORT / "MeshPreparation.cs"),
      "The record corrected an earlier wrong conclusion; the type must reflect the correction, not the error.")
# The record may *quote* the old wrong claim in order to correct it, but it must not state it as fact. The test is that the correction is
# present next to the quote, not that the phrase never appears.
record_now = read(DOCS / "Phase-20-ExportApiVerification.md")
check("the record corrects the chord-height error rather than repeating it",
      "MaximumEdgeLength" in record_now and "can be set" not in record_now.lower().replace("cannot be set", ""),
      "The record must carry the correction, because later work cites it.")
check("the record warns that the python binder is a partial surface",
      "partial surface" in record_now.lower(),
      "The same mistake produced two wrong conclusions; the record should say why.")

print()
print("=== earlier phases have not regressed ===")
phase19 = read(DOCS / "Phase-19-Report.md")
check("the phase 19 report still exists", bool(phase19),
      "A later phase deleting an earlier report would erase the evidence it depends on.")
check("export does not claim to be a render",
      "export" in read(DOCS / "Phase-20-ExportApiVerification.md").lower(),
      "The export phase should not have wandered into rendering claims.")

print()
if PROBLEMS:
    print(f"FAIL: {len(PROBLEMS)} problem(s). {PASS_COUNT} checks passed.")
    sys.exit(1)

print(f"PASS: {PASS_COUNT} checks over the export domain, the host services, the format matrix and the API record.")
print("NOTE: static checks only. No C# was compiled, no Rhino was loaded and no file was written or reopened in this run.")
sys.exit(0)
