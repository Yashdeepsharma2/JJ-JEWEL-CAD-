#!/usr/bin/env python3
"""Call-site arity and member-existence checks that per-file parsing cannot do.

`csharpcheck.py` proves each file parses. `membercheck.py` proves every *type*
name is declared somewhere. Neither can see the two failures that actually
break a build in this codebase:

  1. A tuple deconstructed into the wrong number of slots.
     `IReadOnlyList<(A, B, C, D, E)>` deconstructed as `var (a, _, c)` is a real
     C# error (CS8132), and it looks perfectly well-formed in isolation.
  2. A method invoked with the wrong number of arguments.

This tool indexes every method declaration in the tree, then checks every
`foreach (var (...) in <collection>)` and every `SomeName(...)` call that
resolves unambiguously to exactly one declaration.

Honest limits: this is name-and-arity reasoning, not type inference. When a
name has several overloads, or resolves to a delegate, or the collection type
cannot be found, the check is skipped rather than guessed at. A clean run means
"no arity mismatch against a uniquely-named declaration", not "this compiles".

Exit code 0 when clean, 1 when a mismatch is found.
"""

from __future__ import annotations

import os
import re
import sys
from collections import defaultdict
from dataclasses import dataclass
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]

KEYWORDS = {
    "if", "for", "foreach", "while", "switch", "catch", "using", "return", "lock",
    "nameof", "typeof", "sizeof", "when", "throw", "new", "default", "checked",
    "unchecked", "fixed", "base", "this", "base", "var", "await", "yield",
    "Sequence", "SequenceEqual", "ToString", "GetHashCode", "Equals", "CompareTo",
}


def strip_comments(text: str) -> str:
    """Comments and literals out, so their contents cannot be mistaken for code."""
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
                out.append("_S")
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
            out.append("_S")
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


DECL_START_RE = re.compile(
    r"^\s*(?:(?:public|internal|private|protected|static|virtual|override|abstract|sealed|async|extern|unsafe|new|partial)\s+)+"
    r"(?:[A-Za-z_][A-Za-z0-9_<>\[\],\.\?\s]*?\s+)?"
    r"([A-Za-z_][A-Za-z0-9_]*)\s*(?:<[^>()]*>)?\s*\(",
    re.MULTILINE,
)


def balanced_args(text: str, open_index: int) -> str | None:
    """The text between the paren at open_index and its balanced partner.

    A regex cannot do this: a constructor signature continues into
    `: base(message, parameterName)`, whose parens would be swallowed by a
    greedy match and inflate the parameter count.
    """
    depth = 1
    i, n = open_index + 1, len(text)
    while i < n and depth:
        ch = text[i]
        if ch in "([":
            depth += 1
        elif ch in ")]":
            depth -= 1
            if depth == 0:
                return text[open_index + 1:i]
        i += 1
    return None


FOREACH_RE = re.compile(
    r"foreach\s*\(\s*var\s*\(([^)]*)\)\s+in\s+([A-Za-z_][A-Za-z0-9_\.]*)\s*\)"
)


TYPE_START_RE = re.compile(
    r"^\s*(?:(?:public|internal|private|protected|static|sealed|abstract|partial|readonly|unsafe)\s+)*"
    r"(?:class|struct|record|interface)\s+([A-Za-z_][A-Za-z0-9_]*)",
    re.MULTILINE,
)


def ac_type_start(text: str):
    for m in TYPE_START_RE.finditer(text):
        yield m.start(), m.group(1)


@dataclass(frozen=True)
class Decl:
    name: str
    required: int   # parameters without a default value
    total: int      # every parameter, including optional ones
    variadic: bool  # has a `params T[]` tail, which accepts any arity >= required
    file: str
    line: int
    offset: int = 0  # character position in `file`, for type-scope attribution


def split_top(text: str, sep: str = ",") -> list[str]:
    """Split on `sep` at nesting depth zero.

    Angles are deliberately NOT counted as depth: `a < b` is a comparison, and
    treating it as a bracket makes every following comma look nested, which
    silently under-counts arguments. Braces and brackets are counted, so a
    `switch` expression or collection literal passed as one argument stays one
    argument.
    """
    depth, cur, out = 0, "", []
    for k, ch in enumerate(text):
        prev = text[k - 1] if k else " "
        ahead = text[k + 1:k + 2]
        if ch == "=" and ahead == ">":
            # A lambda arrow, not a closing angle. Counting its `>` as a
            # closer would pop an enclosing brace and expose the following
            # `case => value,` commas as top-level arguments.
            cur += ch
            continue
        if prev == "=" and ch == ">":
            cur += ch
            continue
        if ch in "([{":
            depth += 1
        elif ch in ">)]}":
            depth = max(0, depth - 1)
        elif ch == "<":
            # `List<int>` opens a generic; `a < b` is a comparison. Only the
            # former may suppress a comma.
            if (prev.isalnum() or prev == "_") and (ahead.isalnum() or ahead in "_("):
                depth += 1
        if ch == sep and depth == 0:
            out.append(cur)
            cur = ""
        else:
            cur += ch
    out.append(cur)
    return out


def count_params(params: str) -> int:
    if not params.strip():
        return 0
    return len([p for p in split_top(params) if p.strip()])


def optionality(params: str) -> tuple[int, int, bool]:
    """(required, total, variadic) — C# lets a caller pass fewer arguments only
    when the omitted tail has default values, and more only via `params`."""
    parts = [p.strip() for p in split_top(params) if p.strip()]
    required = sum(1 for p in parts if "=" not in p and not p.startswith("params "))
    variadic = any(p.startswith("params ") for p in parts)
    return required, len(parts), variadic


def tuple_width(fields: str) -> int:
    """Number of elements in a tuple field list like 'A x, B y, C z'."""
    parts = [p for p in split_top(fields) if p.strip()]
    return len(parts)


def main(argv: list[str]) -> int:
    roots = [Path(a).resolve() for a in argv[1:]] or [ROOT / "src", ROOT / "tests"]
    files: list[Path] = []
    for root in roots:
        if root.is_file():
            files.append(root)
        else:
            files.extend(sorted(root.rglob("*.cs")))

    decls: dict[str, list[Decl]] = defaultdict(list)
    tuple_types: dict[str, list[tuple[int, str, int]]] = defaultdict(list)
    # method name -> tuple widths of its `out` parameters, in order
    out_tuple_widths: dict[str, list[int | None]] = defaultdict(list)
    bodies: list[tuple[Path, str]] = []

    for path in files:
        raw = path.read_text(encoding="utf-8", errors="replace")
        text = strip_comments(raw)
        rel = str(path.relative_to(ROOT))

        for m in DECL_START_RE.finditer(text):
            name = m.group(1)
            if name in KEYWORDS:
                continue
            params = balanced_args(text, m.end() - 1)
            if params is None:
                continue
            # `record Foo : Base(...)` and `record Foo<T>(...)` are declarations, not calls; the balanced scan
            # starting at the first '(' would otherwise capture the base-type list.
            after_name = text[m.start(1) + len(name):m.end() - 1]
            if ":" in after_name and after_name.strip().startswith(":"):
                continue
            # A real declaration has a body brace, an expression body, or a
            # `where` constraint after the parameter list; a *call* does not.
            tail = text[m.end() - 1 + len(params) + 2:m.end() - 1 + len(params) + 60]
            stripped = tail.lstrip()
            if not (stripped.startswith("{") or stripped.startswith("=>")
                    or stripped.startswith("where") or stripped.startswith(":")
                    or stripped.startswith(";") is False and stripped.startswith("\n")):
                pass
            outs: list[int | None] = []
            for piece in split_top(params):
                piece = piece.strip()
                if not piece.startswith("out "):
                    continue
                w = None
                mt = re.search(r"<\(([^)]*)\)>", piece)
                if mt:
                    w = tuple_width(mt.group(1))
                outs.append(w)
            if outs:
                # Keyed by name AND parameter count: two classes can both define
                # `TryBuildInstancedParts` with different tuple shapes.
                out_tuple_widths[(name, len(split_top(params))) ].append(outs)

            req, tot, var = optionality(params)
            decls[name].append(Decl(name, req, tot, var, rel,
                                    text.count("\n", 0, m.start()) + 1, m.start()))

        # Named tuple element lists, so `out IReadOnlyList<(A Part, B Mesh, C Brep)>`
        # can be matched to `var (part, _, brep)`.
        for m in re.finditer(r"\bout\s+(?:IReadOnlyList|List)<\(([^)]*)\)>\s*([A-Za-z_]\w*)", text):
            tuple_types[m.group(2)].append(
                (tuple_width(m.group(1)), rel, text.count("\n", 0, m.start()) + 1))
        for m in re.finditer(
                r"\b(?:IReadOnlyList|List)<\(([^)]*)\)>\s+([A-Za-z_]\w*)\s*(?:;|=)", text):
            tuple_types[m.group(2)].append(
                (tuple_width(m.group(1)), rel, text.count("\n", 0, m.start()) + 1))

        bodies.append((path, text))

    # Map every file to the character ranges its top-level types occupy, so a call
    # site can be attributed to a class. Only then can `Circular(d, 20)` inside
    # BandMeshBuilder be distinguished from `OrnamentRepetition.Circular(...)`.
    type_ranges: dict[str, list[tuple[int, int, str]]] = {}
    for path, text in bodies:
        rel = str(path.relative_to(ROOT))
        hits = list(ac_type_start(text))
        spans = []
        for idx, (start, name) in enumerate(hits):
            end = hits[idx + 1][0] if idx + 1 < len(hits) else len(text)
            spans.append((start, end, name))
        type_ranges[rel] = spans

    def enclosing_type(rel: str, pos: int) -> str | None:
        for start, end, name in type_ranges.get(rel, ()):
            if start <= pos < end:
                return name
        return None

    # `out var instanced` binds a name whose tuple shape is decided by the
    # callee's out parameter, so the collection must be resolved through the call.
    #
    # This is done by scanning backwards from the `out var` to the innermost
    # enclosing '(', then forwards from its partner, rather than with one regex:
    # an argument list may itself contain parentheses (`new BraceletGenerator()`),
    # which any single-pass pattern either refuses to match or matches at the
    # wrong offset (binding `if` as the callee).
    def enclosing_call(text: str, pos: int):
        depth, k = 0, pos
        while k > 0:
            k -= 1
            ch = text[k]
            if ch == ")":
                depth += 1
            elif ch == "(":
                if depth == 0:
                    break
                depth -= 1
        else:
            return None
        open_at = k
        ident_end = open_at
        while ident_end > 0 and text[ident_end - 1] in " \t\r\n":
            ident_end -= 1
        ident_start = ident_end
        while ident_start > 0 and (text[ident_start - 1].isalnum()
                                   or text[ident_start - 1] == "_"):
            ident_start -= 1
        callee = text[ident_start:ident_end]
        if not callee or not (callee[0].isalpha() or callee[0] == "_"):
            return None
        if callee in KEYWORDS:
            return None
        depth, m2 = 0, open_at
        while m2 < len(text):
            if text[m2] == "(":
                depth += 1
            elif text[m2] == ")":
                depth -= 1
                if depth == 0:
                    return callee, text[open_at + 1:m2], ident_start
            m2 += 1
        return None

    for path, text in bodies:
        rel = str(path.relative_to(ROOT))
        for om in re.finditer(r"\bout\s+var\s+([A-Za-z_]\w*)", text):
            bound = om.group(1)
            call = enclosing_call(text, om.start())
            if call is None:
                continue
            callee, args, call_pos = call
            arg_count = count_params(args)
            key = (callee, arg_count)
            if key not in out_tuple_widths:
                continue
            widths = out_tuple_widths[key][-1]
            before = text[enclosing_call(text, om.start())[2]:om.start()]
            pos_index = len(re.findall(r"\bout\s+(?:var\s+)?[A-Za-z_]", before))
            w = widths[pos_index] if pos_index < len(widths) else None
            if w:
                tuple_types[bound].append(
                    (w, rel, text.count("\n", 0, call_pos) + 1))

    problems: list[str] = []
    checked_decon = 0
    skipped_decon = 0

    # ---- 1. tuple deconstruction arity ----
    for path, text in bodies:
        rel = str(path.relative_to(ROOT))
        for m in FOREACH_RE.finditer(text):
            slots = count_params(m.group(1))
            collection = m.group(2)
            line = text.count("\n", 0, m.start()) + 1
            candidates = tuple_types.get(collection)
            if not candidates:
                skipped_decon += 1
                continue
            widths = {w for w, _, _ in candidates}
            if len(widths) > 1:
                skipped_decon += 1
                continue
            width = widths.pop()
            checked_decon += 1
            if slots != width:
                declared_at = candidates[0][1]
                problems.append(
                    f"{rel}:{line}: `foreach (var ({slots} slots) in {collection})` but "
                    f"{collection} is declared as a {width}-element tuple at {declared_at}")

    # ---- 2. call arity against uniquely-named declarations ----
    # A call is only a problem when it passes FEWER arguments than the
    # declaration requires, or MORE than it can accept. A call that omits
    # optional parameters is legal C# and must not be reported.
    checked_calls = 0
    skipped_calls = 0
    call_re = re.compile(r"(?<![\w.])([A-Za-z_]\w*)\s*\(")
    for path, text in bodies:
        rel = str(path.relative_to(ROOT))
        for m in call_re.finditer(text):
            name = m.group(1)
            if name in KEYWORDS or name not in decls:
                continue
            candidates = decls[name]
            if len(candidates) != 1:
                skipped_calls += 1
                continue
            decl = candidates[0]
            # Skip when the declaration lives in a different type than the call:
            # the call is then resolving to some other, unrelated member.
            call_type = enclosing_type(rel, m.start())
            decl_type = enclosing_type(decl.file, decl.offset)
            is_construction = text[max(0, m.start() - 4):m.start()].strip().endswith("new")
            if not is_construction and call_type and decl_type and call_type != decl_type:
                skipped_calls += 1
                continue
            # find the matching close paren for the argument list
            start = m.end()
            depth, i, n = 1, start, len(text)
            while i < n and depth:
                if text[i] == "(":
                    depth += 1
                elif text[i] == ")":
                    depth -= 1
                i += 1
            if depth:
                continue
            raw_args = text[start:i - 1]
            # An inline lambda's parameter list is part of ONE argument.
            raw_args = re.sub(r"\([^()]*\)\s*=>", "_L =>", raw_args)
            args = count_params(raw_args)
            checked_calls += 1
            if os.environ.get("ARITY_DEBUG") == name:
                print(f"[debug] {rel}:{text.count(chr(10), 0, m.start()) + 1} {name}")
                for k2, p2 in enumerate(split_top(raw_args), 1):
                    print(f"   {k2}: {p2.strip()[:90]!r}")
            too_few = args < decl.required
            too_many = args > decl.total and not decl.variadic
            if too_few or too_many:
                line = text.count("\n", 0, m.start()) + 1
                shape = (f"{decl.required}" if decl.required == decl.total
                         else f"{decl.required}..{decl.total}")
                problems.append(
                    f"{rel}:{line}: `{name}(...)` called with {args} argument(s); "
                    f"declared at {decl.file}:{decl.line} taking {shape}"
                    + (" (+params)" if decl.variadic else ""))

    print(f"Indexed {sum(len(v) for v in decls.values())} method declarations "
          f"from {len(files)} files.")
    print(f"Tuple deconstructions: {checked_decon} checked, {skipped_decon} not resolvable.")
    print(f"Call sites: {checked_calls} checked for arity, {skipped_calls} ambiguous (overloaded).")

    if problems:
        print(f"\nPROBLEMS: {len(problems)}")
        for p in problems:
            print(f"  {p}")
        return 1

    print("\nNo arity mismatch against a uniquely-named declaration.")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
