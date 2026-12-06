# Phase 26 — Packaging, identification and dispatch (in progress)

**Overall: NOT COMPLETED.** This is the first source increment, not a packaging-to-delivery sign-off. Earlier phases remain incomplete/unverified; no Phase 27 progression.

## Implemented scope

New domain `JJ.JewelCad.Domain.Packaging`:

- `PackagingSpecification`: twelve requested packaging families, explicit dimensions in mm, material and protection instructions. It describes a template, not inventory. No stock quantity is inferred.
- `PackagingRecord`: supplied production job/order/project/business IDs, specification, physical item ID and issue movement reference, quantity, packer and timestamp. This is record validation only: a service must resolve the actual inventory movement, its tenant, item, quantity, usage and authorization. No automatic inventory deductions; no duplicate-issue prevention yet.
- `InternalTrackingCode`: canonical `JJ1:KIND:32_UPPERCASE_HEX` opaque internal identifiers for product/inventory/order/package/dispatch/product-document records. Strict parser rejects URLs, extra text, invalid kinds, empty IDs and noncanonical input. No personal data, token or free-text field accepted. IDs are not secret or authorization; lookup must authenticate and check record access. GUID uniqueness needs persistence constraints, not trust in the image.
- `RetailBarcodeValidation`: UPC-A/EAN-13 digit/checksum validation only. Does NOT allocate commercial identifiers or establish GS1 ownership. No retail identifier generator.
- `DispatchReadiness`: checks supplied package/job/design/QC/approval/workflow associations and always reports the unresolved authoritative-service blocker. Fail-closed: even apparently consistent objects do NOT authorize dispatch. Full latest-QC/open-rework checks, physical issue resolution and transactional role authorization are absent.
- `ShipmentTransitionRules`: ten-status allow-listed event-order validation including failed-delivery retry/return and pre-dispatch cancellation. These are rules only, NOT tracking events, courier calls or dispatch authorization.
- `ProductInformationDocument`: manufacturer-issued record with product/order/project IDs, issue date/issuer, version, specifications and replacement-chain reference. An immutable prior record is not overwritten. Explicitly not lab grading, assay certification or a digital signature. No document verification/revocation service yet.

New Infrastructure `Packaging/TrackingImageGenerator`:

- Library-backed Code 128 and QR SVG generation for opaque internal payloads only.
- Code 128 uses ZXing.Net; QR uses QRCoder with error-correction level Q and quiet-zone defaults. SVG export stages/flushes/compares bytes and publishes a new file without overwrite.
- Integer/module-based library output is not a physical print-size guarantee. No printer, scanner, label-layout editor or PDF generator is implemented here.
- `QRCoder` 1.7.0 and `ZXing.Net` 0.16.11 centrally pinned and referenced by Infrastructure. Package restore/build has NOT RUN. See API evidence below.

All implemented source components: **IMPLEMENTED BUT NOT FULLY VERIFIED**.

## Task-by-task status

| Task | Status / outstanding requirements |
|---|---|
| 1 Architecture | Domain foundation only. No authenticated packaging/dispatch repositories/services, schema, RLS, durable history or application wiring. |
| 2 Packaging | Specification and assignment models only. Branding/finish/photographs, supplier/cost catalogue, inventory resolution/consumption, template editor and UI NOT COMPLETED. |
| 3 Barcodes | Code 128 generator and retail checksum validation implemented but unexecuted. Code 39/retail image generation, durable uniqueness/search, hardware scanning, printing and independent output verification NOT COMPLETED. |
| 4 QR | Internal payload/parser and library SVG generator only. No resource access granted by a QR. Lookup/auth service, secure pages/links, version/replacement store, scan history and scan UI NOT COMPLETED. |
| 5 Labels | NOT COMPLETED: no label designer, confidential-price permission gate, layout, printer settings/history, measured output or PDF labels. |
| 6 Documents | Manufacturer information/replacement model only. Actual PDF generation, trusted source attachments, revocation/verification service and authorized issuance NOT COMPLETED. |
| 7 Shipment | Transition rules only. Actual dispatch records/services, private delivery addresses, courier integration, tracking receipts and delivery confirmation NOT COMPLETED. |
| 8 Dashboard | NOT COMPLETED: no packaging/dispatch browser, stock dashboard or reports. Dispatch preflight remains intentionally blocked. |
| 9 AI | NOT COMPLETED: no packaging/dispatch/document actions exposed to AI or unrestricted scripts. |
| 10 Verification | NOT COMPLETED: baseline static checks pass; builds, runtime barcode/QR decoding, database/printing/security and end-to-end workflow not run. |

## Library API evidence

Inspected published source at pinned tags through GitHub API (not NuGet restore):

- `codebude/QRCoder`, tag `v1.7.0`, `QRCoder/QRCodeGenerator.cs`: `CreateQrCode(string, ECCLevel, ...)`; `QRCoder/SvgQRCode.cs`: constructor taking `QRCodeData`, `GetGraphic(int pixelsPerModule)`.
- `micjahn/ZXing.Net`, tag `v0.16.11.0`, `Source/lib/BarcodeWriter.SvgImage.cs`: public `BarcodeWriterSvg`, default SVG renderer; `Source/lib/renderer/SVGRenderer.cs`: `SvgImage.ToString()` returns rendered content.
- An initial guessed ZXing source path returned 404; the tagged repository tree identified the actual file before implementation. Nothing relies on the guessed file.

Packages are external dependencies, not vendored source. Verify restore, target-framework compatibility and licenses/notices in the shipping dependency audit (QRCoder MIT; ZXing.Net Apache-2.0). Source inspection is not binary/API execution evidence.

## Test evidence and printing limitations

Authored `PackagingTests` for canonical internal identifier round-trip, malformed/URL rejection, published numeric checksum examples, transition refusal and information-document replacement preservation. The retail examples test checksum arithmetic, not permission to print commercial codes.

Authored `TrackingImageGeneratorTests` for actual library SVG XML structure and new-file overwrite refusal. Added a dispatch-preflight fail-closed test to `QualityTests`. All C# tests HAVE NOT RUN. No actual generator output is claimed.

`tools/verify_tracking_images.py` consumes PNG rasterizations of ACTUAL C# SVG outputs and uses the separate zxing-cpp reader to require one exact-format/payload match for each image. It does not generate fake fixtures or substitute a Python encoding. Only CLI help was run; no images were decoded. ZXing.Net and zxing-cpp share ZXing lineage, so this is cross-implementation verification, not fully independent barcode-design provenance; QR generation uses a different library. Hardware scan and physical printing remain separate requirements.

Qualified-host procedure:

1. Restore pinned packages, build Infrastructure/tests, execute C# suites and generate real SVGs from known TEST records.
2. Rasterize those exact SVGs without cropping quiet zones. Preserve the SVG and PNG hashes.
3. In an isolated Python environment install Pillow and zxing-cpp; run:
   `python tools/verify_tracking_images.py --barcode code128.png --qr qr.png --expected JJ1:PRODUCT:<ACTUAL_32_HEX_ID>`
   Replace placeholder with the actual generated ID; this command is a procedure, not test evidence.
4. Print configured labels at 100% scaling, measure dimensions/module widths and scan both formats using separate software and intended hardware. Test small sizes, quiet-zone boundaries and contrast. Never label a file or preview alone as printer verification.

## Security, dispatch and external dependencies

No schema deployed, no database selected, no credentials created and no courier/customer communication sent. Desktop code contains no privileged key. No private URLs are encoded or automatically opened. Opaque IDs can be copied, so scans must never act as bearer authorization. Customer details and pricing are not included in these payloads.

Dispatch must atomically verify the latest physical inspection and final authorized approval, completed production, resolved defects/rework, matching saved design, physical packaging issue and no duplicate dispatch under server-side roles. The current Phase 21–25 data objects do not prove these conditions. This is why preflight never returns authorization. Do not bypass the blocker using a caller-supplied boolean.

No .NET SDK/compiler is installed; prior Microsoft-host download attempts failed under sandbox outbound restrictions. No Windows/WPF, printer/scanner or licensed Rhino environment is available. All solution/customer/owner/plugin builds, C# tests, physical printing, actual image decoding, end-to-end shipping and authentication/RLS/concurrency tests remain NOT RUN. No complete feature is marked COMPLETED AND VERIFIED.

## Previous-phase audit

Inventoried canonical reports for Phases 01–25; 02 and 14 remain missing under canonical filenames. Retained the previous outstanding-work ledger and Phase 24 audit checkpoint. Inspected Phase 22 order identity, Phase 23 inventory identity/issue boundaries, Phase 24 production completion and Phase 25 approval records. Existing `validate_repository.py` passes its 21 Phase 01–20 validators plus foundation/cross-file checks. `git diff --check` clean. These are partial audit/static evidence, NOT the full required Phase 01–26 source/runtime/completeness audit.

Key unresolved integrations: no persisted product identity, project/business/organization tenant mapping, order completion service, job-linked stock issue, latest-state QC approval service or dispatch repository. All remain unfinished; no previous phase is promoted by new packaging models.

## Next work

1. Complete tenant mapping and authoritative production/QC/inventory services. Add reviewed packaging/dispatch schema, policies, idempotency and cross-tenant constraints; test with explicitly selected isolated Supabase users/data.
2. Implement actual product/packaging CRUD, durable internal-code uniqueness, label templates/editor and stock integration. Resolve packaging issue records without double consumption.
3. Restore/build/test the pinned generators, independently decode real output and verify physical print dimensions/hardware compatibility.
4. Implement manufacturer-issued PDF documents with permission-bound issuance, source references, revocation/replacement and verification. Do not imitate independent laboratory certificates.
5. Implement dispatch history and authenticated courier adapters only when authorized provider contracts/credentials are available; do not invent delivery events.
6. Add dashboard and typed approval-bound AI actions. Execute the fifteen-step test workflow and all earlier feasible repairs/regressions before sign-off.
