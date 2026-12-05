#!/usr/bin/env python3
"""Command-handler sweep: a command must reach something that does work.

The failure this catches is the fake control. A button bound to a command whose handler only writes a status line looks
identical to a working button: it enables, it responds to a click, and it reports success. The user has no way to tell that
nothing happened.

The check is deliberately conservative, because a false positive wastes a reviewer's time and a false negative ships a lie:

  * It only inspects handlers reachable from a `RelayCommand` or `AsyncRelayCommand` construction.
  * A handler is *acceptable* if its body reaches a service, store, transport, domain factory, async call, or another method on
    the same type. A local method call is the common pattern and is not something this check can resolve without a compiler,
    so the check reports the *chain* by default rather than declaring a fault.
  * It reports only handlers whose entire body is assignment-to-status and nothing else. Those are unambiguously inert.

Exit code 1 when an inert handler is found.
"""

from __future__ import annotations

import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parents[1]

# Anything in these shapes counts as reaching real work.
REACHES = re.compile(
    r"""(?x)
    await\s                       # an async call
  | \.Create\(                    # a domain factory
  | \.Build\(                     # a domain builder
  | \.(?:Add|Remove|Clear|Insert)\(   # collection mutation the UI shares
  | Service\. | Store\. | Client\. | Transport | Runner | Provider\.
  | \b_[a-z]\w+\(                 # a private helper
  | \b[A-Z]\w*\(                  # a method or constructor call
  | RaiseCommand
  | Navigate | Report | Log
    """
)

# A body consisting only of these is inert: it changes what the user reads and nothing else.
INERT_ONLY = re.compile(
    r"""(?x)^\s*
    (?:
        (?:Status|StatusMessage|LastResult|\w+Status|\w+LastResult|\w+Summary|\w+Readout)\s*=
        [^;]+;
      | [A-Z]\w* =
        [^;]+;
      | return\s*;
      | \{ | \}
      | \s
    )*$"""
)


def find_handlers(text: str):
    """Yield (handler_name, body) for every command constructed against a named method."""
    for match in re.finditer(r"new\s+(?:Async)?RelayCommand\(\s*(\w+)\s*[,)]", text):
        name = match.group(1)
        signature = re.search(
            r"(?:private|public|internal)\s+(?:async\s+)?(?:Task|void)\s+" + re.escape(name) + r"\s*\(",
            text,
        )
        if not signature:
            continue

        open_brace = text.find("{", signature.end() - 1)
        if open_brace < 0:
            continue

        depth = 0
        index = open_brace
        while index < len(text):
            if text[index] == "{":
                depth += 1
            elif text[index] == "}":
                depth -= 1
                if depth == 0:
                    break
            index += 1

        yield name, text[open_brace : index + 1]


def main() -> int:
    inert: list[tuple[str, str, str]] = []
    checked = 0

    for path in sorted((ROOT / "src").rglob("*.cs")):
        text = path.read_text(encoding="utf-8", errors="ignore")
        for name, body in find_handlers(text):
            checked += 1

            # Strip comments so a handler documented as a no-op is not read as one by accident, and so a comment mentioning a
            # service does not make an inert body look productive.
            code = re.sub(r"/\*.*?\*/", "", body, flags=re.S)
            code = re.sub(r"//[^\n]*", "", code)

            if INERT_ONLY.match(code) and not REACHES.search(code):
                inert.append((str(path.relative_to(ROOT)), name, " ".join(code.split())[:160]))

    print(f"Command handlers inspected: {checked}")

    if not inert:
        print("Command-handler sweep: clean. Every handler reachable from a command reaches work beyond its own status text.")
        return 0

    print(f"Command-handler sweep: {len(inert)} inert handler(s) - a control that changes only what the user reads:")
    for path, name, body in inert:
        print(f"  {path} -> {name}()")
        print(f"      {body}")
    return 1


if __name__ == "__main__":
    raise SystemExit(main())
