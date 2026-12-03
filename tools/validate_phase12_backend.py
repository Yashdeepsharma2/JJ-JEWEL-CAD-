#!/usr/bin/env python3
"""Static validation of the Phase 12 (T08) trusted-backend sources.

This checks the Supabase migration and the publish-component Edge Function for the properties that make the sharing
boundary correct. It does NOT apply the migration, does NOT deploy the function, and does NOT exercise RLS against a
live database — none of which is possible here. It asserts internal consistency and the security invariants that a
reviewer would otherwise have to read the SQL to confirm.

The strongest claim this file supports is: "the sources are self-consistent and contain no privileged secret". It does
not support "sharing works".
"""
from __future__ import annotations

import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
FAILURES: list[str] = []
CHECKS = 0

MIGRATION = "supabase/migrations/20261201000100_phase12_components.sql"
FUNCTION = "supabase/functions/publish-component/index.ts"


def fail(message: str) -> None:
    FAILURES.append(message)


def check(label: str, condition: bool, detail: str = "") -> None:
    global CHECKS
    CHECKS += 1
    if not condition:
        fail(f"{label}{': ' + detail if detail else ''}")


def read(relative: str) -> str:
    path = ROOT / relative
    if not path.exists():
        fail(f"missing file: {relative}")
        return ""
    return path.read_text(encoding="utf-8", errors="ignore")


def main() -> int:
    global CHECKS
    sql = read(MIGRATION)
    fn = read(FUNCTION)
    if not sql or not fn:
        print(f"Phase 12 backend validation: {len(FAILURES)} failure(s)")
        for failure in FAILURES:
            print(f"  - {failure}")
        return 1

    # The code without comment lines, for assertions that must not be satisfied by a comment.
    code_lines = [line for line in sql.split("\n") if not line.strip().startswith("--")]
    code = "\n".join(code_lines)

    # ---------------------------------------------------------------- atomicity and idempotence
    check("the migration runs in one transaction",
          sql.lstrip().split("\n")[0].startswith("--") and "begin;" in code and "commit;" in code)
    check("tables are created idempotently", code.count("create table if not exists") == 3,
          f"found {code.count('create table if not exists')}")

    # ---------------------------------------------------------------- RLS is on for every table
    for table in ["organization_members", "components", "component_audit"]:
        check(f"{table} has row level security enabled",
              f"alter table public.{table} enable row level security" in code)

    # ---------------------------------------------------------------- no privileged secret ships
    check("no service-role key in the migration", "service_role" not in sql.lower())
    check("no JWT literal in the function", re.search(r"eyJ[A-Za-z0-9_-]{20,}", fn) is None)
    check("the function reads its key from the environment",
          'Deno.env.get("SUPABASE_SERVICE_ROLE_KEY")' in fn)
    check("responses never echo an exception message", "error.message" not in fn)

    # ---------------------------------------------------------------- identity comes from auth
    check("the caller is resolved from the JWT", "caller.auth.getUser()" in fn)
    check("the body cannot supply an identity",
          re.search(r"candidate\.(userId|user_id|ownerId|owner_id)", fn) is None)

    # ---------------------------------------------------------------- policies are least-privilege
    check("every policy targets authenticated", code.count("to authenticated") >= 7)
    check("no policy targets anon", "to anon" not in code)
    check("there is no DELETE policy", re.search(r"for\s+delete", code, re.I) is None)

    # ---------------------------------------------------------------- the data model cannot lie
    check("a published component must be approved", "scope <> 'published' or state = 'approved'" in code)
    check("a shared component must name an organisation",
          "organization_shared' and organization_id is not null" in code)
    check("a published component must not belong to an organisation",
          "organization_id is null and published_at is not null" in code)
    check("the builder kind is constrained to shipped builders", "builder_kind ~ '^(standard:" in code)
    check("the schema stores no geometry column", re.search(r"\bgeometry\b", code, re.I) is None)
    check("the schema stores the recipe", "builder_kind" in code and "parameters" in code)
    check("the recipe size is bounded", "octet_length(parameters::text) <= 8192" in code)

    # ---------------------------------------------------------------- policy-referenced functions
    # PostgreSQL validates a policy expression when the policy is created, so a function used by a policy must already
    # exist. A forward reference fails the whole migration at that statement.
    lines = sql.split("\n")

    def declared_at(name: str) -> int:
        for index, line in enumerate(lines):
            if f"create or replace function public.{name}(" in line:
                return index
        return -1

    def first_use_after_declaration(name: str) -> int:
        declared = declared_at(name)
        for index, line in enumerate(lines):
            if index == declared or line.strip().startswith("--"):
                continue
            if re.search(rf"\b{re.escape(name)}\s*\(", line):
                return index
        return -1

    for function_name in ["component_role_in", "can_view_component", "p_organization_id_is_member"]:
        declared = declared_at(function_name)
        check(f"{function_name} is declared in the migration", declared >= 0)
        used = first_use_after_declaration(function_name)
        check(f"{function_name} is declared before its first use",
              declared >= 0 and (used < 0 or declared < used),
              f"declared line {declared + 1}, used line {used + 1}")
        check(f"{function_name} revokes public execute",
              re.search(rf"revoke all on function public\.{re.escape(function_name)}\(", code) is not None)
        check(f"{function_name} is granted to authenticated",
              re.search(rf"grant execute on function public\.{re.escape(function_name)}\(", code) is not None)

    check("the policy call is schema-qualified", "public.p_organization_id_is_member(organization_id)" in code)

    # ---------------------------------------------------------------- the function's behaviour
    for column in ["component_id", "version", "scope", "state", "builder_kind", "parameters", "dependencies",
                   "organization_id", "published_by", "published_at", "owner_id"]:
        check(f"the function writes {column}", column in fn)
    check("promotion copies rather than mutates", ".insert({" in fn and ".update(" not in fn)
    check("only publisher and owner may share", 'role !== "publisher" && role !== "owner"' in fn)
    check("the caller must own the component", "source.owner_id !== user.id" in fn)
    check("a retired component cannot be promoted", 'source.state === "retired"' in fn)
    check("a reason is mandatory", "reason.trim().length === 0" in fn)
    check("a duplicate promotion is a conflict", '"23505"' in fn)
    check("every outcome is audited", fn.count("writeAudit(service, user") >= 6,
          f"{fn.count('writeAudit(service, user')} call(s)")
    check("an audit failure is not swallowed", "audit insert failed" in fn)
    check("only POST is accepted", 'request.method !== "POST"' in fn)
    check("responses are not cached", "no-store" in fn)

    # ---------------------------------------------------------------- the gap is documented
    report = read("docs/development/Phase-12-Report.md")
    # The report must be explicit that the deployment gap exists, not merely avoid the word "works".
    check("the report states the migration is unapplied", "not been applied" in report)
    check("the report states the function is undeployed", "not been deployed" in report)
    check("the report records the missing RLS negative tests", "RLS negative tests" in report)
    check("the report states the migration has not been applied",
          "not applied" in report.lower() or "nothing is deployed" in report.lower()
          or "not been applied" in report.lower())

    print()
    if FAILURES:
        print(f"Phase 12 backend validation: {len(FAILURES)} failure(s) across {CHECKS} checks")
        for failure in FAILURES:
            print(f"  - {failure}")
        return 1
    print(f"Phase 12 backend validation: {CHECKS} checks passed, 0 failures")
    return 0


if __name__ == "__main__":
    sys.exit(main())
