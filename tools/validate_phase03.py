#!/usr/bin/env python3
"""Statically validate Phase 03 customer UI wiring and repository policy.

This does not compile C#, parse WPF bindings, launch the UI, test Rhino/AI, or
prove any runtime behavior. Phase 04 is separately authorized and tracked.
"""
from __future__ import annotations

import subprocess
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def require(condition: bool, message: str) -> None:
    if not condition:
        raise AssertionError(message)


def check_ignore(path: str, expected_ignored: bool) -> None:
    result = subprocess.run(
        ["git", "check-ignore", "--no-index", "--quiet", path],
        cwd=ROOT,
        check=False,
        stdout=subprocess.DEVNULL,
        stderr=subprocess.PIPE,
        text=True,
    )
    require(result.returncode in (0, 1), f"git check-ignore failed for {path}: {result.stderr.strip()}")
    require((result.returncode == 0) == expected_ignored, f"Unexpected ignore status for {path}: {result.returncode == 0}")


def main() -> int:
    gitignore = (ROOT / ".gitignore").read_text(encoding="utf-8")
    editorconfig = (ROOT / ".editorconfig").read_text(encoding="utf-8")
    attributes = (ROOT / ".gitattributes").read_text(encoding="utf-8")
    repository_checks = (ROOT / "tools/validate_repository.py").read_text(encoding="utf-8")
    props = ET.parse(ROOT / "Directory.Build.props").getroot()
    packages = ET.parse(ROOT / "Directory.Packages.props").getroot()
    customer_project = ET.parse(ROOT / "src/Desktop/JJ.JewelCad.Customer/JJ.JewelCad.Customer.csproj").getroot()
    customer_tests = ET.parse(ROOT / "tests/JJ.JewelCad.Customer.Tests/JJ.JewelCad.Customer.Tests.csproj").getroot()
    customer_command_tests = (ROOT / "tests/JJ.JewelCad.Customer.Tests/AsyncRelayCommandTests.cs").read_text(encoding="utf-8")
    manifest = ET.parse(ROOT / "src/Desktop/JJ.JewelCad.Customer/app.manifest").getroot()
    readme = (ROOT / "README.md").read_text(encoding="utf-8")
    contributing = (ROOT / "CONTRIBUTING.md").read_text(encoding="utf-8")
    notices = (ROOT / "LICENSES-AND-THIRD-PARTY-NOTICES.md").read_text(encoding="utf-8")
    codeowners = (ROOT / ".github/CODEOWNERS").read_text(encoding="utf-8")
    app_xaml = (ROOT / "src/Desktop/JJ.JewelCad.Customer/App.xaml").read_text(encoding="utf-8")
    app_cs = (ROOT / "src/Desktop/JJ.JewelCad.Customer/App.xaml.cs").read_text(encoding="utf-8")
    window_xaml = (ROOT / "src/Desktop/JJ.JewelCad.Customer/MainWindow.xaml").read_text(encoding="utf-8")
    window_cs = (ROOT / "src/Desktop/JJ.JewelCad.Customer/MainWindow.xaml.cs").read_text(encoding="utf-8")
    view_model = (ROOT / "src/Desktop/JJ.JewelCad.Customer/CustomerMainViewModel.cs").read_text(encoding="utf-8")
    tool_panel = (ROOT / "src/Desktop/JJ.JewelCad.Customer/Controls/ToolCategoryPanel.xaml").read_text(encoding="utf-8")
    placement = (ROOT / "src/Desktop/JJ.JewelCad.Customer/WindowPlacementStore.cs").read_text(encoding="utf-8")
    ai_service = (ROOT / "src/AI/JJ.JewelCad.AI/AiPlanService.cs").read_text(encoding="utf-8")
    solution = (ROOT / "JJ-JEWEL-CAD.sln").read_text(encoding="utf-8")

    ignored_patterns = (
        "**/bin/", "**/obj/", ".vs/", ".env", "**/secrets.json", "**/supabase/.env",
        "/build/artifacts/", "*.pfx", "*.p12", "*.snk", "*.key", "*.pem", "*.rhp",
        "*.rhi", "*.yak", "*.3dm.autosave", "*.3dm.autosave.*", "*.3dmbak",
        "__pycache__/", ".pytest_cache/", ".venv/",
    )
    for pattern in ignored_patterns:
        require(pattern in gitignore, f".gitignore does not cover {pattern}")
    for path, expected in (
        ("build/README.md", False),
        ("build/artifacts/generated.zip", True),
        ("local/.env", True),
        ("local/secrets.json", True),
        ("local/signing.pfx", True),
        ("local/private.key", True),
        ("local/certificate.pem", True),
        ("tools/__pycache__/validator.pyc", True),
        ("rhino/Plugin.rhp", True),
        ("rhino/Package.rhi", True),
        ("rhino/Package.yak", True),
        ("rhino/model.3dm.autosave", True),
        ("rhino/model.3dm.autosave.1", True),
        ("rhino/model.3dmbak", True),
    ):
        check_ignore(path, expected)
    require("/build/" not in {line.strip() for line in gitignore.splitlines()}, "Do not ignore source-controlled build/ content")

    build_properties = props.find("./PropertyGroup")
    require(build_properties is not None, "Directory.Build.props lacks a PropertyGroup")
    for name, expected in (
        ("Nullable", "enable"),
        ("ImplicitUsings", "enable"),
        ("Deterministic", "true"),
        ("AnalysisLevel", "latest"),
        ("EnforceCodeStyleInBuild", "true"),
    ):
        require(build_properties.findtext(name) == expected, f"Directory.Build.props has incorrect {name} policy")
    require("TreatWarningsAsErrors" in [item.tag for item in build_properties], "Release warning policy is missing")
    require("root = true" in editorconfig and "[*.cs]" in editorconfig, ".editorconfig lacks a C# root section")
    for rule in (
        "dotnet_style_require_accessibility_modifiers = always:warning",
        "dotnet_style_readonly_field = true:suggestion",
        "csharp_using_directive_placement = outside_namespace:warning",
        "csharp_prefer_braces = true:warning",
    ):
        require(rule in editorconfig, f".editorconfig lacks {rule}")

    require(packages.findtext("./PropertyGroup/ManagePackageVersionsCentrally") == "true", "Central package management is not enabled")
    package_versions = packages.findall(".//PackageVersion")
    require(bool(package_versions), "Central package versions are missing")
    require(all(item.get("Include") and item.get("Version") for item in package_versions), "A central package version entry is incomplete")
    for rule in ("*.pdf binary", "*.3dm binary", "*.stl binary", "*.step binary"):
        require(rule in attributes, f".gitattributes lacks binary handling for {rule}")

    for validator in ("validate_phase01.py", "validate_phase02.py", "validate_phase03.py", "validate_project_foundation.py"):
        require(validator in repository_checks, f"Current combined checks omit {validator}")
    require("validate_phase04.py" in repository_checks, "Authorized Phase 04 static checks must be included in the combined validator")
    require(not (ROOT / "global.json").exists(), "Do not pin an unverified SDK version")
    require((ROOT / "JJ-JEWEL-CAD.sln").is_file(), "The current solution must remain present")
    require("JJ.JewelCad.Customer.Tests" in solution, "The customer UI test project is not included in the solution")
    require("JJ.JewelCad.Customer.Tests" in solution and "tests\\JJ.JewelCad.Customer.Tests" in solution,
            "Solution must map the customer UI tests project")

    customer_properties = customer_project.find("./PropertyGroup")
    require(customer_properties is not None, "Customer project lacks a PropertyGroup")
    require(customer_properties.findtext("TargetFramework") == "net10.0-windows", "Customer WPF target must stay net10.0-windows")
    require(customer_properties.findtext("UseWPF") == "true", "Customer project must remain WPF")
    require(customer_properties.findtext("ApplicationManifest") == "app.manifest", "Per-monitor DPI manifest is not wired")
    test_properties = customer_tests.find("./PropertyGroup")
    require(test_properties is not None and test_properties.findtext("TargetFramework") == "net10.0-windows",
            "Customer UI tests must target the Windows WPF host")
    for phrase in ("Execute_DisablesCommandUntilWorkCompletes", "Cancel_TreatsRequestedCancellationAsExpectedCompletion"):
        require(phrase in customer_command_tests, f"Customer command-state test coverage is missing {phrase}")
    require("PerMonitorV2" in "".join(manifest.itertext()), "Application manifest must declare PerMonitorV2 DPI awareness")

    for phrase in (
        "ShowToolsPanel", "ShowAiPanel", "Ctrl+Enter", "Ctrl+K", "Create typed design plan",
        "Attach text notes", "SESSION HISTORY", "PLAN REVIEW", "Approve and execute in Rhino",
        "genuine Rhino 8 viewport stays in Rhino", "does not embed, draw, or simulate a CAD viewport",
        "ApplicationCommands.Find", "AutomationProperties.Name",
    ):
        require(phrase in window_xaml, f"Customer window is missing UI feature/evidence string: {phrase}")
    for phrase in (
        "ToolCategories", "ApplyFilter", "no executable command is available", "Create ring band",
        "Regenerate ring band", "Inspect ring band", "Create gemstone", "Inspect gemstone", "Pavé layout", "Connect to Rhino 8",
    ):
        require(phrase in tool_panel or phrase in view_model, f"Searchable tool library is missing: {phrase}")
    for phrase in (
        "IWindowPlacementStore", "JsonWindowPlacementStore", "IUserInteractionService", "WpfUserInteractionService",
        "ITextAttachmentPicker", "WpfTextAttachmentPicker",
    ):
        require(phrase in app_cs, f"Customer DI/startup does not wire {phrase}")
    for phrase in (
        "AttachTextFilesAsync", "MaximumAttachmentBytes", "MaximumAttachmentCount", "MaximumAttachmentCharacters",
        "BuildProviderPrompt", "HasAiConsent", "PlanContextIsCurrentAsync", "CancellationToken",
        "No free-form chat response was requested or generated", "IsStatusError",
    ):
        require(phrase in view_model, f"Customer MVVM workspace is missing {phrase}")
    for phrase in ("LocalApplicationData", "window-layout.json", "IsValid: true", "File.Move(temporaryPath"):
        require(phrase in placement, f"Window placement persistence is missing {phrase}")
    require("untrusted data" in ai_service and "CreatePoint" in ai_service and "CreateSphere" in ai_service,
            "AI plan service must preserve its untrusted-input boundary and typed-operation allow-list")
    for theme in ("Dark.xaml", "Light.xaml", "HighContrast.xaml"):
        require((ROOT / "src/Desktop/JJ.JewelCad.Customer/Themes" / theme).is_file(), f"Theme resource is missing: {theme}")
    require("HighContrast" in app_cs and "AppsUseLightTheme" in app_cs, "System theme and Windows high-contrast handling are missing")

    require("Rhino 8" in readme and "WPF" in readme and "remain unavailable" in readme,
            "README must honestly describe the product and current verification blocker")
    require("python3 tools/validate_repository.py" in readme, "README must provide the combined static validation command")
    require("Microsoft support for .NET 8 ended on 2026-11-10" in readme and "ADR-0002" in readme,
            "README must expose the accepted but unresolved Rhino 8/.NET lifecycle risk")
    require("Main C# source files use the primary type or one operation" in contributing, "C# source naming policy is missing")
    require("Test files and scenario fixtures may use descriptive phrase names" in contributing, "Test naming exception is missing")
    require("has yet been selected" in notices, "Third-party inventory must not claim unverified dependencies")
    require("@Yashdeepsharma2" in codeowners, "Repository ownership rule is missing")

    print("PASS: Phase 03 customer UI source inventory — MVVM wiring, searchable/disabled tool states, typed-plan flow, attachments, consent, approval, and layout persistence")
    print("PASS: WPF target, PerMonitorV2 manifest, system/light/dark/high-contrast themes, keyboard routing, and customer UI tests are wired (including async busy/cancel scenarios)")
    print("PASS: repository ignore, style, central-package, ownership, notices, and static-validation policies")
    print("NOTE: this is static inspection only; it does not compile C#, parse WPF bindings, launch the app, call AI, or load Rhino")
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except (AssertionError, OSError, ET.ParseError) as error:
        print(f"FAIL: {error}", file=sys.stderr)
        raise SystemExit(1)
