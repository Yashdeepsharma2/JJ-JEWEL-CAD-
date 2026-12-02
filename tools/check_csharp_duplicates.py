#!/usr/bin/env python3
"""Duplicate-member sweep across C# partial-class parts (CS0111).

A file-at-a-time syntax check cannot see this. `CustomerMainViewModel` is split
over six partial files, and two of them once declared the same
`private bool ReadNumber(string, string, out double)`. Each file parsed
cleanly; only a real compile would have failed. This tool closes that gap.

It groups every `.cs` file by the partial type it declares *within its own
project*, then reports any member signature declared more than once in a group.

Honest limits: this is textual analysis, not a C# compiler.

  * Overloads are respected. The signature key includes normalised parameter
    types, so `ExecuteAsync(OrnamentModellingRequest, CancellationToken)` and
    `ExecuteAsync(SettingModellingRequest, CancellationToken)` are not reported.
  * Types are grouped per project, so the identically named `App` class in the
    Customer and Owner projects is not a duplicate.
  * Only method and property declarations are compared; fields, events and
    explicit interface implementations are not.

A clean run means "no member is declared twice with the same name and parameter
types in one project"; it does not mean the project compiles.

Usage:  python3 tools/check_csharp_duplicates.py [path ...]
Exit:   0 clean, 1 duplicate found.
"""

from __future__ import annotations

import re
import sys
from collections import defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]

TYPE_RE = re.compile(
    r"^\s*(?:\[[^\]]*\]\s*)*"
    r"(?:(?:public|internal|private|protected|static|sealed|abstract|partial|readonly|ref|unsafe|new)\s+)*"
    r"(class|struct|record|interface)\s+([A-Za-z_][A-Za-z0-9_]*)",
    re.MULTILINE,
)

METHOD_RE = re.compile(
    r"^\s*(?:\[[^\]]*\]\s*)*"
    r"(?:(?:public|internal|private|protected|static|virtual|override|abstract|sealed|async|extern|unsafe|new|partial)\s+)+"
    r"(?:[A-Za-z_][A-Za-z0-9_<>\[\],\.\?\s]*?\s+)?"
    r"([A-Za-z_][A-Za-z0-9_]*)\s*\(([^;{]*)\)\s*(?:where[^{]*)?\{?\s*$",
    re.MULTILINE,
)

PROPERTY_RE = re.compile(
    r"^\s*(?:(?:public|internal|private|protected|static|virtual|override|abstract|sealed|required|new)\s+)+"
    r"(?:[A-Za-z_][A-Za-z0-9_<>\[\],\.\?\s]*?\s+)?"
    r"([A-Za-z_][A-Za-z0-9_]*)\s*\{\s*(?:get|set|init)",
    re.MULTILINE,
)

KEYWORDS = {
    "if", "for", "foreach", "while", "switch", "catch", "using", "return", "lock",
    "nameof", "typeof", "sizeof", "when", "throw", "new", "default", "checked",
    "unchecked", "fixed", "base", "this",
}


def strip_comments(text: str) -> str:
    """Remove comments and literals so braces and signatures inside them are inert."""
    out: list[str] = []
    i, n = 0, len(text)
    while i < n:
        ch = text[i]
        two = text[i:i + 2]
        if two == "//":
            j = text.find("\n", i)
            i = n if j < 0 else j
            continue
        if two == "/*":
            j = text.find("*/", i + 2)
            i = n if j < 0 else j + 2
            continue
        if ch == '"':
            if text[i:i + 3] == '@"':
                j = i + 2
                while j < n:
                    if text[j] == '"':
                        if text[j:j + 2] == '""':
                            j += 2
                            continue
                        j += 1
                        break
                    j += 1
                out.append('""')
                i = j
                continue
            j = i + 1
            while j < n:
                if text[j] == "\\":
                    j += 2
                    continue
                if text[j] == '"':
                    j += 1
                    break
                j += 1
            out.append('""')
            i = j
            continue
        if ch == "'":
            j = i + 1
            while j < n:
                if text[j] == "\\":
                    j += 2
                    continue
                if text[j] == "'":
                    j += 1
                    break
                j += 1
            out.append("''")
            i = j
            continue
        out.append(ch)
        i += 1
    return "".join(out)


def split_top(text: str, sep: str = ",") -> list[str]:
    """Split at nesting depth zero, counting only () [] {} — never angle brackets,
    because `a < b` in a default value is a comparison, not a generic."""
    depth, cur, out = 0, "", []
    for ch in text:
        if ch in "([{":
            depth += 1
        elif ch in ")]}":
            depth = max(0, depth - 1)
        if ch == sep and depth == 0:
            out.append(cur)
            cur = ""
        else:
            cur += ch
    out.append(cur)
    return out


def param_types(params: str) -> list[str]:
    """Normalise a parameter list to type names so overloads are distinguishable."""
    types = []
    for part in split_top(params):
        part = part.strip()
        if not part:
            continue
        if "=" in part:
            part = part.split("=", 1)[0].strip()
        for mod in ("this ", "ref ", "out ", "in ", "params ", "scoped "):
            if part.startswith(mod):
                part = part[len(mod):].strip()
        tokens = part.split()
        types.append(tokens[0] if tokens else "?")
    return types


def project_of(path: Path) -> str:
    for parent in path.parents:
        if any(parent.glob("*.csproj")):
            return str(parent)
        if parent == ROOT:
            break
    return str(path.parent)


def split_partials(path: Path) -> dict[str, str]:
    """{type name: body text} for each type declared in a `Type.Part.cs` file."""
    text = strip_comments(path.read_text(encoding="utf-8", errors="replace"))
    matches = list(TYPE_RE.finditer(text))
    groups: dict[str, str] = {}
    for idx, m in enumerate(matches):
        name = m.group(2)
        end = matches[idx + 1].start() if idx + 1 < len(matches) else len(text)
        groups[name] = groups.get(name, "") + "\n" + text[m.end():end]
    return groups


def members(body: str) -> list[str]:
    keys: list[str] = []
    for m in METHOD_RE.finditer(body):
        if m.group(1) in KEYWORDS:
            continue
        keys.append(f"{m.group(1)}({','.join(param_types(m.group(2)))})")
    for m in PROPERTY_RE.finditer(body):
        if m.group(1) in KEYWORDS:
            continue
        keys.append(f"{m.group(1)}#property")
    return keys


def main(argv: list[str]) -> int:
    roots = [Path(a).resolve() for a in argv[1:]] or [ROOT / "src", ROOT / "tests"]
    files: list[Path] = []
    for root in roots:
        if root.is_file():
            files.append(root)
        else:
            files.extend(sorted(root.rglob("*.cs")))

    # Only `Type.Part.cs` files can continue another file's type.
    parts = [p for p in files if p.name.count(".") >= 2]
    by_type: dict[str, list[Path]] = defaultdict(list)
    seen: dict[str, dict[str, list[str]]] = defaultdict(lambda: defaultdict(list))

    for path in parts:
        project = project_of(path)
        for type_name, body in split_partials(path).items():
            key_type = f"{Path(project).name}/{type_name}"
            by_type[key_type].append(path)
            for member in members(body):
                seen[key_type][member].append(str(path.relative_to(ROOT)))

    multi = {t: ps for t, ps in by_type.items() if len({str(p) for p in ps}) > 1}
    duplicates = [
        (type_name, member, paths)
        for type_name, keys in seen.items()
        for member, paths in keys.items()
        if len(set(paths)) > 1
    ]

    print(f"Scanned {len(files)} files; {len(parts)} partial parts across {len(by_type)} types.")
    print(f"Types split over more than one file: {len(multi)}")
    for type_name, paths in sorted(multi.items()):
        print(f"  {type_name}: {len({str(p) for p in paths})} parts")

    if duplicates:
        print(f"\nDUPLICATE MEMBERS: {len(duplicates)} (CS0111 in a real build)")
        for type_name, member, paths in duplicates:
            print(f"  {type_name}.{member}")
            for p in sorted(set(paths)):
                print(f"    {p}")
        return 1

    print("\nNo duplicate members across partial parts.")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
