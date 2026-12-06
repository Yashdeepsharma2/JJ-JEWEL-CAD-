#!/usr/bin/env python3
"""Optional tree-sitter C# syntax parse. NOT type checking, compilation, tests or host verification.
Install pinned parser packages from tools/requirements-source-syntax.txt into an isolated environment first.
"""
from pathlib import Path
try:
    from tree_sitter import Language, Parser
    import tree_sitter_c_sharp
except ImportError:
    raise SystemExit('Parser dependencies missing; install tools/requirements-source-syntax.txt. NOT a passing syntax check.')
root = Path(__file__).resolve().parents[1]
parser = Parser(Language(tree_sitter_c_sharp.language()))
count = 0
bad = []
for folder in ('src', 'tests'):
    for path in sorted((root / folder).rglob('*.cs')):
        if any(p in path.parts for p in ('bin', 'obj')): continue
        count += 1
        tree = parser.parse(path.read_bytes())
        if tree.root_node.has_error: bad.append(str(path.relative_to(root)))
print(f'C# syntax parser: {count} files; {len(bad)} with syntax errors.')
for path in bad: print('FAIL:', path)
print('Syntax only: no C# type/API resolution, build, executed tests or Rhino runtime acceptance.')
raise SystemExit(bool(bad))
