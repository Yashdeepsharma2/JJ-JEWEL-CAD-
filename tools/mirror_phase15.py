#!/usr/bin/env python3
"""Mirrored behaviour tests for the Phase 15 manufacturing validation engine.

WHY THIS FILE EXISTS
====================
There is no .NET SDK in this environment, so the C# in ``src/Core/JJ.JewelCad.Domain/Manufacturing/`` has never been
compiled and the xunit tests have never been executed. The xunit tests
(``tests/JJ.JewelCad.Domain.Tests/ManufacturingValidationTests.cs``, 61 cases) are the real tests; this file is a faithful
Python port of the same algorithms run against the same known-answer bodies, so that at least the *arithmetic and the
geometry* are checked by something that actually runs.

It was originally kept in a gitignored scratch directory. That directory was erased by an environment reset, which silently
destroyed the only behavioural evidence this phase had. A measurement you cannot re-run is not a measurement, so it lives in
``tools/`` now.

WHAT THIS DOES NOT PROVE
========================
It does not prove the C# compiles, that the C# and this port agree, or that anything works inside Rhino. Where the C# and
this file could drift, the C# is authoritative and this file is stale. Run it as a regression guard on the algorithm, not as
a substitute for ``dotnet test``.

Run: python3 tools/mirror_phase15.py        (exit 0 = all checks passed)
"""

import math
import sys

PASSED = []
FAILED = []


def check(name, condition, detail=""):
    (PASSED if condition else FAILED).append(name)
    mark = "PASS" if condition else "FAIL"
    suffix = f"  [{detail}]" if detail and not condition else ""
    print(f"  {mark}  {name}{suffix}")


# ------------------------------------------------------------------ vector helpers

def sub(a, b):
    return (a[0] - b[0], a[1] - b[1], a[2] - b[2])


def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def dot(a, b):
    return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]


def length(a):
    return math.sqrt(dot(a, a))


def normalised(a):
    n = length(a)
    return (0.0, 0.0, 0.0) if n < 1e-12 else (a[0] / n, a[1] / n, a[2] / n)


def signed_volume(verts, tris):
    """The volume the C# computes: sum of tetrahedra to the origin. Negative means inward winding."""
    total = 0.0
    for i in range(0, len(tris), 3):
        a, b, c = verts[tris[i]], verts[tris[i + 1]], verts[tris[i + 2]]
        total += dot(a, cross(b, c)) / 6.0
    return total


def edge_use_counts(tris):
    """How many times each undirected edge is used. Once = open boundary, more than twice = non-manifold."""
    counts = {}
    for i in range(0, len(tris), 3):
        for (a, b) in ((tris[i], tris[i + 1]), (tris[i + 1], tris[i + 2]), (tris[i + 2], tris[i])):
            key = (min(a, b), max(a, b))
            counts[key] = counts.get(key, 0) + 1
    return counts


def open_and_nonmanifold(tris):
    counts = edge_use_counts(tris)
    return (sum(1 for n in counts.values() if n == 1), sum(1 for n in counts.values() if n > 2))


def triangle_area(a, b, c):
    return 0.5 * length(cross(sub(b, a), sub(c, a)))


def triangle_unit_normal(a, b, c):
    return normalised(cross(sub(b, a), sub(c, a)))


# ------------------------------------------------------------------ test bodies

def cube(size):
    """Closed, outward-wound cube centred on the origin. Volume is exactly size^3."""
    h = size / 2.0
    verts = [(-h, -h, -h), (h, -h, -h), (h, h, -h), (-h, h, -h),
             (-h, -h, h), (h, -h, h), (h, h, h), (-h, h, h)]
    tris = [0, 2, 1, 0, 3, 2,   # bottom, outward -z
            4, 5, 6, 4, 6, 7,   # top,    outward +z
            0, 1, 5, 0, 5, 4,   # front,  outward -y
            1, 2, 6, 1, 6, 5,   # right,  outward +x
            2, 3, 7, 2, 7, 6,   # back,   outward +y
            3, 0, 4, 3, 4, 7]   # left,   outward -x
    return verts, tris


def cylinder_shell(outer, inner, height, segments):
    """A closed annular cylinder. The wall is (outer - inner) everywhere, which is why it is the reference body.

    The winding here matters and was got wrong once: with both annuli wound the other way the shell still had every face
    normal pointing away from the metal locally, but its volume came out at a third of its analytic value. A fixture that is
    not the shape it claims to be is worse than no fixture, because the test on top of it passes for the wrong reason.
    """
    verts = []
    half = height / 2.0

    def add(x, y, z):
        verts.append((x, y, z))
        return len(verts) - 1

    outer_top, outer_bottom, inner_top, inner_bottom = ([] for _ in range(4))
    for i in range(segments):
        angle = 2.0 * math.pi * i / segments
        c, s = math.cos(angle), math.sin(angle)
        outer_top.append(add(outer * c, outer * s, half))
        outer_bottom.append(add(outer * c, outer * s, -half))
        inner_top.append(add(inner * c, inner * s, half))
        inner_bottom.append(add(inner * c, inner * s, -half))

    tris = []
    for i in range(segments):
        n = (i + 1) % segments
        # Outer wall: normal points away from the axis.
        tris += [outer_bottom[i], outer_bottom[n], outer_top[n], outer_bottom[i], outer_top[n], outer_top[i]]
        # Inner wall: normal points toward the axis.
        tris += [inner_bottom[i], inner_top[n], inner_bottom[n], inner_bottom[i], inner_top[i], inner_top[n]]
        # Top annulus: normal +z.
        tris += [outer_top[i], inner_top[n], inner_top[i], outer_top[i], outer_top[n], inner_top[n]]
        # Bottom annulus: normal -z.
        tris += [outer_bottom[i], inner_bottom[i], inner_bottom[n], outer_bottom[i], inner_bottom[n], outer_bottom[n]]
    return verts, tris


# ------------------------------------------------------------------ the thickness analyser, ported

def vertex_normals(verts, tris):
    accum = [(0.0, 0.0, 0.0)] * len(verts)
    for i in range(0, len(tris), 3):
        a, b, c = verts[tris[i]], verts[tris[i + 1]], verts[tris[i + 2]]
        face = cross(sub(b, a), sub(c, a))
        for k in (tris[i], tris[i + 1], tris[i + 2]):
            accum[k] = (accum[k][0] + face[0], accum[k][1] + face[1], accum[k][2] + face[2])
    return [normalised(n) for n in accum]


def ray_triangle(origin, direction, a, b, c):
    """Moller-Trumbore, matching the C# including its epsilon choices."""
    eps = 1e-12
    e1 = sub(b, a)
    e2 = sub(c, a)
    h = cross(direction, e2)
    det = dot(e1, h)
    if abs(det) < eps:
        return None
    inv = 1.0 / det
    s = sub(origin, a)
    u = dot(s, h) * inv
    if u < 0.0 or u > 1.0:
        return None
    q = cross(s, e1)
    v = dot(direction, q) * inv
    if v < 0.0 or u + v > 1.0:
        return None
    t = dot(e2, q) * inv
    return t if t > eps else None


SAMPLE_PATTERN = [(0.3333, 0.3333), (0.6, 0.2), (0.2, 0.6), (0.8, 0.1), (0.1, 0.8), (0.45, 0.45)]
MINIMUM_INTERSECTION_COSINE = 0.2


def analyse_thickness(verts, tris, samples_per_mm2=0.15, max_samples=20000):
    """Returns (minimum, maximum, sample_count), or None when nothing could be measured."""
    # An open body has no defined other side, so thickness is not measured at all.
    open_edges, non_manifold = open_and_nonmanifold(tris)
    if open_edges or non_manifold:
        return None

    total_area = sum(triangle_area(verts[tris[i]], verts[tris[i + 1]], verts[tris[i + 2]])
                     for i in range(0, len(tris), 3))
    if total_area <= 0.0:
        return None

    budget = min(max_samples, max(64, int(math.ceil(total_area * samples_per_mm2))))
    triangle_count = len(tris) // 3
    per_triangle = max(1, min(len(SAMPLE_PATTERN), budget // max(1, triangle_count)))

    samples = []
    for i in range(0, len(tris), 3):
        if len(samples) >= budget:
            break
        a, b, c = verts[tris[i]], verts[tris[i + 1]], verts[tris[i + 2]]
        face = cross(sub(b, a), sub(c, a))
        double_area = length(face)
        if double_area < 1e-12:
            continue
        outward = normalised(face)
        centre = (a[0] + b[0] + c[0], a[1] + b[1] + c[1], a[2] + b[2] + c[2])
        if dot(outward, centre) < 0.0:
            outward = (-outward[0], -outward[1], -outward[2])
        area = double_area / 2.0
        count = max(1, min(len(SAMPLE_PATTERN), int(math.ceil(area * samples_per_mm2))))
        count = min(count, per_triangle)
        # Cast along the face's own normal. See WallThicknessAnalyser.SamplePoints: blending with the smoothed vertex
        # normal tilted a cap sample toward the axis and made the ray measure the body's height instead of its wall.
        blended = outward
        for step in range(count):
            u, v = SAMPLE_PATTERN[step % len(SAMPLE_PATTERN)]
            point = (a[0] + (b[0] - a[0]) * u + (c[0] - a[0]) * v,
                     a[1] + (b[1] - a[1]) * u + (c[1] - a[1]) * v,
                     a[2] + (b[2] - a[2]) * u + (c[2] - a[2]) * v)
            samples.append((point, blended, i // 3))
            if len(samples) >= budget:
                break

    distances = []
    for (position, nrm, source_triangle) in samples:
        origin = (position[0] - nrm[0] * 1e-6, position[1] - nrm[1] * 1e-6, position[2] - nrm[2] * 1e-6)
        direction = (-nrm[0], -nrm[1], -nrm[2])
        best = None
        for j in range(0, len(tris), 3):
            if j // 3 == source_triangle:
                continue
            hit = ray_triangle(origin, direction, verts[tris[j]], verts[tris[j + 1]], verts[tris[j + 2]])
            if hit is None:
                continue
            face_normal = triangle_unit_normal(verts[tris[j]], verts[tris[j + 1]], verts[tris[j + 2]])
            cosine = abs(dot(face_normal, direction))
            # Reject grazing hits: a face nearly parallel to the ray measures along the face, not across the wall.
            if cosine < MINIMUM_INTERSECTION_COSINE:
                continue
            # Correct the ray length to the perpendicular distance across the wall. Without this the ray over-reads
            # because the sampled normal is tilted by half a facet, and an over-read lets a thin wall pass a rule.
            perpendicular = hit * cosine
            if best is None or perpendicular < best:
                best = perpendicular
        if best is not None:
            distances.append(best)

    if not distances:
        return None
    return min(distances), max(distances), len(distances)


# ------------------------------------------------------------------ group 1: wall thickness

def test_thickness():
    print("\nWall thickness (WallThicknessAnalyser)")
    outer, inner, height = 10.0, 8.5, 4.0
    verts, tris = cylinder_shell(outer, inner, height, 96)

    # The fixture must be the body it claims to be before any measurement on it means anything.
    volume = signed_volume(verts, tris)
    analytic = math.pi * (outer ** 2 - inner ** 2) * height
    check("shell volume matches the analytic figure within 1%",
          abs(volume - analytic) / analytic < 0.01, f"{volume:.3f} vs {analytic:.3f}")
    check("shell is wound outward (positive volume)", volume > 0.0, f"{volume:.3f}")
    check("shell is closed and manifold", open_and_nonmanifold(tris) == (0, 0), str(open_and_nonmanifold(tris)))

    # ----------------------------------------------------------------------------------------------------------
    # REGRESSION GUARD for a fixed defect.
    #
    # An earlier version blended the face normal with the smoothed vertex normal before casting. On a flat cap that
    # tilted the ray away from the surface, and the perpendicular correction against the opposite flat face turned a
    # long downward path into a small number. The result tracked the shell's HEIGHT rather than its wall:
    #
    #      2 mm tall  -> 1.499196 mm
    #      4 mm tall  -> 0.999364 mm      (the wall is 1.500 mm in both)
    #
    # The fix (WallThicknessAnalyser.SamplePoints) casts along the face's own normal. The figure is now 1.499196 mm at
    # every height, which is what the geometry says it should be. These checks fail if the blend is reintroduced.
    # ----------------------------------------------------------------------------------------------------------
    measured_by_height = {}
    for height_mm in (2.0, 4.0, 16.0):
        h_verts, h_tris = cylinder_shell(10.0, 8.5, height_mm, 96)
        measured = analyse_thickness(h_verts, h_tris, samples_per_mm2=0.5)
        measured_by_height[height_mm] = measured[0] if measured else float("nan")

    spread = max(measured_by_height.values()) - min(measured_by_height.values())
    check("reported wall is independent of shell height", spread < 1e-6,
          "heights read " + ", ".join(f"{h:g}mm={v:.6f}" for h, v in measured_by_height.items()))

    result = analyse_thickness(verts, tris, samples_per_mm2=0.15)
    check("shell produced samples", result is not None)
    if result:
        minimum, maximum, count = result
        expected = outer - inner
        # The measurement must never exceed the true wall: an over-read lets a thin wall pass a rule it should fail.
        check("measured wall does not exceed the true wall", minimum <= expected + 1e-6,
              f"measured {minimum:.6f} > true {expected:.4f} would be a false pass")
        # And it must land on it, which is what makes the number useful rather than merely safe.
        check("wall thickness recovered within 1%", abs(minimum - expected) / expected < 0.01,
              f"measured {minimum:.6f} expected {expected:.4f}")

    thin_verts, thin_tris = cylinder_shell(10.0, 9.7, 4.0, 96)
    thin = analyse_thickness(thin_verts, thin_tris, samples_per_mm2=0.15)
    if thin and result:
        check("thinner shell measures thinner", thin[0] < result[0], f"{thin[0]:.6f} vs {result[0]:.6f}")

    # An open body has no defined other side. Reporting a number there would be worse than reporting nothing.
    open_verts, open_tris = cube(10.0)
    open_tris = open_tris[:6] + open_tris[12:]  # drop the top face
    check("open body yields no thickness measurement", analyse_thickness(open_verts, open_tris) is None)

    again = analyse_thickness(verts, tris, samples_per_mm2=0.15)
    check("sampling is deterministic", again is None or result is None or again[0] == result[0])


# ------------------------------------------------------------------ group 2: geometry integrity

def inspect_integrity(verts, tris):
    open_edges, non_manifold = open_and_nonmanifold(tris)
    degenerate = 0
    for i in range(0, len(tris), 3):
        if triangle_area(verts[tris[i]], verts[tris[i + 1]], verts[tris[i + 2]]) <= 1e-12:
            degenerate += 1
    volume = signed_volume(verts, tris)
    return {
        "open_edges": open_edges,
        "non_manifold": non_manifold,
        "degenerate": degenerate,
        "volume": volume,
        "closed": open_edges == 0 and non_manifold == 0,
        "outward": volume > 0.0,
    }


def test_integrity():
    print("\nGeometry integrity (GeometryIntegrityInspector)")

    verts, tris = cube(10.0)
    r = inspect_integrity(verts, tris)
    check("closed cube is closed and manifold", r["closed"])
    check("closed cube is wound outward", r["outward"])
    check("closed cube has no open edges", r["open_edges"] == 0)
    check("closed cube volume is exactly 1000 mm3", abs(r["volume"] - 1000.0) < 1e-9, f"{r['volume']:.6f}")
    check("closed cube has no degenerate triangles", r["degenerate"] == 0)

    missing = tris[:6] + tris[12:]
    r = inspect_integrity(verts, missing)
    check("cube with a face removed is reported open", not r["closed"])
    check("cube with a face removed has exactly 4 naked edges", r["open_edges"] == 4, str(r["open_edges"]))

    inverted = []
    for i in range(0, len(tris), 3):
        inverted += [tris[i], tris[i + 2], tris[i + 1]]
    r = inspect_integrity(verts, inverted)
    check("inverted cube has negative volume", r["volume"] < 0.0, f"{r['volume']:.3f}")
    check("inverted cube is not reported outward", not r["outward"])

    with_degenerate = tris + [0, 0, 1]
    r = inspect_integrity(verts, with_degenerate)
    check("one degenerate triangle is counted", r["degenerate"] == 1, str(r["degenerate"]))

    # A fin: three faces on one edge is non-manifold, which has no well-defined orientation.
    fin_verts = [(0, 0, 0), (1, 0, 0), (0, 1, 0), (0, 0, 1), (0, -1, 0)]
    fin_tris = [0, 1, 2, 0, 3, 1, 0, 1, 4]
    r = inspect_integrity(fin_verts, fin_tris)
    check("an edge with three faces is reported non-manifold", r["non_manifold"] > 0, str(r["non_manifold"]))

    # Two disjoint closed cubes: both closed individually, so the whole is still closed.
    a_v, a_t = cube(4.0)
    b_v, b_t = cube(4.0)
    b_v = [(x + 20.0, y, z) for (x, y, z) in b_v]
    combined_v = a_v + b_v
    combined_t = a_t + [k + len(a_v) for k in b_t]
    r = inspect_integrity(combined_v, combined_t)
    check("two disjoint closed solids together are still closed", r["closed"])
    check("two disjoint cubes have no open edges", r["open_edges"] == 0)


# ------------------------------------------------------------------ group 3: setting aggregation

class Stone:
    def __init__(self, stone_id, diameter, prong_count=0, prong_diameter=0.0, bezel_wall=0.0,
                 seat_bearing=0.0, seat_coverage=0.0, seat_depth=0.0, channel_width=0.0,
                 gap_next=float("nan"), gap_geometry=float("nan"), ambiguous=False):
        self.stone_id = stone_id
        self.diameter = diameter
        self.prong_count = prong_count
        self.prong_diameter = prong_diameter
        self.bezel_wall = bezel_wall
        self.seat_bearing = seat_bearing
        self.seat_coverage = seat_coverage
        self.seat_depth = seat_depth
        self.channel_width = channel_width
        self.gap_next = gap_next
        self.gap_geometry = gap_geometry
        self.ambiguous = ambiguous

    @property
    def has_prongs(self):
        return self.prong_count > 0

    @property
    def has_bezel(self):
        return self.bezel_wall > 0.0


def aggregate(stones):
    """Worst case across stones, feature-gated. Mirrors StoneSettingFacts.ApplyTo plus the validator's aggregation."""
    result = {"prong_diameter": None, "bezel_wall": None, "seat_bearing": None, "seat_coverage": None,
              "channel_width": None, "prong_count": None, "nearest_gap": None, "seat_depth": None}
    for stone in stones:
        # The gate: a stone without prongs must not contribute a prong minimum. Without this a bezel stone's zero
        # prong diameter drags the assembly's prong minimum to zero and fails a rule for a prong that does not exist.
        if stone.has_prongs:
            result["prong_count"] = stone.prong_count if result["prong_count"] is None \
                else min(result["prong_count"], stone.prong_count)
            if stone.prong_diameter > 0.0:
                result["prong_diameter"] = stone.prong_diameter if result["prong_diameter"] is None \
                    else min(result["prong_diameter"], stone.prong_diameter)
        if stone.has_bezel:
            result["bezel_wall"] = stone.bezel_wall if result["bezel_wall"] is None \
                else min(result["bezel_wall"], stone.bezel_wall)
        if stone.seat_bearing > 0.0:
            result["seat_bearing"] = stone.seat_bearing if result["seat_bearing"] is None \
                else min(result["seat_bearing"], stone.seat_bearing)
        if stone.seat_coverage > 0.0:
            result["seat_coverage"] = stone.seat_coverage if result["seat_coverage"] is None \
                else min(result["seat_coverage"], stone.seat_coverage)
        if stone.channel_width > 0.0:
            result["channel_width"] = stone.channel_width if result["channel_width"] is None \
                else min(result["channel_width"], stone.channel_width)
        if stone.seat_depth > 0.0:
            result["seat_depth"] = stone.seat_depth if result["seat_depth"] is None \
                else min(result["seat_depth"], stone.seat_depth)
        for gap in (stone.gap_next, stone.gap_geometry):
            if not math.isnan(gap):
                result["nearest_gap"] = gap if result["nearest_gap"] is None else min(result["nearest_gap"], gap)
    return result


def intrinsic_findings(stones):
    """Errors that do not depend on a profile: a negative gap is a collision whatever the guidance says."""
    findings = []
    for stone in stones:
        if not math.isnan(stone.gap_next) and stone.gap_next < 0.0:
            findings.append(("setting.stone_collision", "Error", stone.stone_id))
        if not math.isnan(stone.gap_geometry) and stone.gap_geometry < 0.0:
            findings.append(("setting.geometry_collision", "Error", stone.stone_id))
        if stone.ambiguous:
            findings.append(("setting.seat_ambiguous", "Warning", stone.stone_id))
        if stone.channel_width > 0.0 and stone.seat_depth > 2.0 * stone.channel_width:
            findings.append(("setting.channel_depth", "Warning", stone.stone_id))
        if stone.prong_count > 0 and stone.seat_depth > stone.diameter:
            findings.append(("setting.prong_reach", "Warning", stone.stone_id))
    return findings


def test_settings():
    print("\nStone setting (StoneSettingValidator)")

    pronged = Stone("a", 6.0, prong_count=4, prong_diameter=0.8, seat_bearing=0.05, seat_coverage=0.2, gap_next=0.3)
    bezel = Stone("b", 8.0, bezel_wall=0.5, seat_bearing=0.10, seat_coverage=0.4)
    pronged_thin = Stone("c", 4.0, prong_count=3, prong_diameter=0.55, seat_bearing=0.04, seat_coverage=0.15)

    agg = aggregate([pronged, bezel])
    check("prong minimum comes only from stones with prongs",
          agg["prong_diameter"] == 0.8, str(agg["prong_diameter"]))
    check("a bezel stone does not drag the prong minimum to zero",
          agg["prong_diameter"] != 0.0, str(agg["prong_diameter"]))
    check("bezel minimum comes only from stones with a bezel", agg["bezel_wall"] == 0.5, str(agg["bezel_wall"]))
    check("seat bearing aggregates worst case", agg["seat_bearing"] == 0.05, str(agg["seat_bearing"]))
    check("seat coverage aggregates worst case", agg["seat_coverage"] == 0.2, str(agg["seat_coverage"]))
    check("prong count aggregates worst case", agg["prong_count"] == 4, str(agg["prong_count"]))

    agg2 = aggregate([pronged, pronged_thin])
    check("thinner prongs win the minimum", agg2["prong_diameter"] == 0.55, str(agg2["prong_diameter"]))
    check("fewer prongs win the minimum", agg2["prong_count"] == 3, str(agg2["prong_count"]))

    # An unmeasured gap must stay absent, never become a number a rule could pass on.
    agg3 = aggregate([Stone("d", 5.0, prong_count=4, prong_diameter=0.7)])
    check("an unmeasured gap reports as absent rather than a number", agg3["nearest_gap"] is None, str(agg3["nearest_gap"]))

    collisions = intrinsic_findings([Stone("x", 6.0, prong_count=4, gap_next=-0.05)])
    check("a negative stone gap is a collision error",
          any(f[0] == "setting.stone_collision" and f[1] == "Error" for f in collisions), str(collisions))

    geometry = intrinsic_findings([Stone("y", 6.0, prong_count=4, gap_geometry=-0.02)])
    check("a negative geometry gap is a collision error",
          any(f[0] == "setting.geometry_collision" for f in geometry), str(geometry))

    ambiguous = intrinsic_findings([Stone("z", 6.0, prong_count=4, ambiguous=True)])
    check("an ambiguous seat is a warning",
          any(f[0] == "setting.seat_ambiguous" and f[1] == "Warning" for f in ambiguous), str(ambiguous))

    deep_channel = intrinsic_findings([Stone("w", 6.0, prong_count=4, channel_width=0.5, seat_depth=1.2)])
    check("a channel deeper than twice its width is a warning",
          any(f[0] == "setting.channel_depth" for f in deep_channel), str(deep_channel))

    long_prong = intrinsic_findings([Stone("v", 4.0, prong_count=4, seat_depth=5.0)])
    check("a seat deeper than the stone diameter is a warning",
          any(f[0] == "setting.prong_reach" for f in long_prong), str(long_prong))

    clean = intrinsic_findings([Stone("u", 6.0, prong_count=4, prong_diameter=0.8, gap_next=0.2)])
    check("a sound setting produces no intrinsic findings", clean == [], str(clean))

    # A run of stones where one narrows its channel. The narrowest channel governs, and it must be found whether it sits
    # first, in the middle or last: an earlier C# aggregation only min-updated a fixed list of features for the second and
    # later stones and never touched channel width or seat depth, so a run reported the FIRST stone's channel.
    for label, position in (("first", 0), ("middle", 5), ("last", 11)):
        run = [Stone(f"link{i}", 2.5, prong_count=4, prong_diameter=0.5, channel_width=(0.6 if i == position else 1.1),
                     seat_depth=(0.8 if i != position else 0.45))
               for i in range(12)]
        agg = aggregate(run)
        check(f"a {label} narrowing channel is reported as the run's channel",
              abs(agg["channel_width"] - 0.6) < 1e-9, str(agg["channel_width"]))

    # Seat depth must aggregate too. If it does not, the shallowest seat in a run is lost.
    deep = [Stone(f"d{i}", 2.0, prong_count=4, seat_depth=0.9) for i in range(5)]
    deep[3] = Stone("d3", 2.0, prong_count=4, seat_depth=0.4)
    check("the shallowest seat depth in a run governs", abs(aggregate(deep)["seat_depth"] - 0.4) < 1e-9,
          str(aggregate(deep).get("seat_depth")))


# ------------------------------------------------------------------ group 4: profile files

UNITS = {"mm", "mm2", "mm\u00b2", "g", "fraction", "count"}
ACCEPTED = {
    "authority": ["ApplicationDefault", "CustomerCustom", "OrganizationApproved", "OrganizationClaimedStandard"],
    "workflow": ["Casting", "Cnc", "HandFabrication", "AdditiveMetal", "General"],
    "severity": ["Passed", "Information", "Warning", "Error"],
}


def check_profile(profile):
    """Mirrors ProfileConsistency.CheckConsistency."""
    problems = []
    for rule in profile["rules"]:
        lo, hi = rule.get("minimum"), rule.get("maximum")
        if lo is not None and hi is not None and lo >= hi:
            problems.append(f"rules.{rule['id']}: minimum {lo} is not below maximum {hi}")
        unit = rule.get("unit")
        if unit not in (None, "") and unit not in UNITS:
            problems.append(f"rules.{rule['id']}: unit '{unit}' is not supported")
        if rule.get("category") == "WallThickness" and unit == "g":
            problems.append(f"rules.{rule['id']}: a wall rule in grams cannot be compared to a wall")
    return problems


def import_profile(document):
    """Mirrors ManufacturingProfileFile.TryImport, returning (profile, problems)."""
    errors = []
    if document.get("kind") != "jj-jewel-cad.manufacturing-profile":
        return None, [f"wrong kind: {document.get('kind')!r}"]
    if document.get("formatVersion", 0) > 1:
        return None, [f"format version {document['formatVersion']} is newer than this build understands"]
    body = document.get("profile")
    if not body:
        return None, ["the document contains no profile"]
    if body.get("authority") not in ACCEPTED["authority"]:
        errors.append(f"profile.authority: '{body.get('authority')}' is not one of {', '.join(ACCEPTED['authority'])}")
    if body.get("workflow") not in ACCEPTED["workflow"]:
        errors.append(f"profile.workflow: '{body.get('workflow')}' is not one of {', '.join(ACCEPTED['workflow'])}")
    rules = body.get("rules") or []
    if not rules:
        errors.append("profile.rules: a profile must contain at least one rule")
    for index, rule in enumerate(rules):
        if rule.get("severityWhenViolated") not in ACCEPTED["severity"]:
            errors.append(f"rules[{index}].severityWhenViolated: invalid")
        if rule.get("severityWhenViolated") == "Passed":
            errors.append(f"rules[{index}].severityWhenViolated: a rule cannot declare itself Passed when violated")
        if rule.get("minimum") is None and rule.get("maximum") is None:
            errors.append(f"rules[{index}].minimum: a rule needs at least one bound")
    if errors:
        return None, errors
    profile = dict(body)
    errors.extend(check_profile(profile))
    if errors:
        return None, errors
    return profile, []


def sample_document(**overrides):
    doc = {
        "kind": "jj-jewel-cad.manufacturing-profile",
        "formatVersion": 1,
        "profile": {
            "id": "jj.profile.workshop.ring",
            "name": "Workshop ring guidance",
            "version": 1,
            "authority": "ApplicationDefault",
            "workflow": "Casting",
            "category": "ring",
            "author": "test",
            "rules": [
                {"id": "wall.minimum", "version": 1, "title": "Minimum wall",
                 "measurement": "wall.minimumMillimeters", "minimum": 0.8, "maximum": None,
                 "severityWhenViolated": "Error", "category": "WallThickness",
                 "guidance": "Thicken the wall.", "unit": "mm"},
            ],
        },
    }
    for key, value in overrides.items():
        doc[key] = value
    return doc


def test_profile_files():
    print("\nProfile import and export (ManufacturingProfileFile)")

    profile, problems = import_profile(sample_document())
    check("a well-formed profile imports", profile is not None and not problems, str(problems))
    check("the imported profile keeps its rule limit",
          profile is not None and profile["rules"][0]["minimum"] == 0.8)

    _, problems = import_profile(sample_document(formatVersion=2))
    check("a newer format version is refused rather than guessed at", len(problems) == 1, str(problems))

    wrong = {"kind": "something-else", "formatVersion": 1}
    _, problems = import_profile(wrong)
    check("a file of the wrong kind is named as the wrong file", "wrong kind" in problems[0], str(problems))

    doc = sample_document()
    doc["profile"]["rules"][0]["severityWhenViolated"] = "Passed"
    _, problems = import_profile(doc)
    check("a rule that declares itself Passed when violated is refused",
          any("cannot declare itself Passed" in p for p in problems), str(problems))

    doc = sample_document()
    doc["profile"]["rules"][0]["unit"] = "inch"
    _, problems = import_profile(doc)
    check("a rule in an unsupported unit is refused",
          any("unit 'inch' is not supported" in p for p in problems), str(problems))

    doc = sample_document()
    doc["profile"]["rules"][0]["maximum"] = 0.5
    _, problems = import_profile(doc)
    check("an inverted range is refused at import",
          any("not below maximum" in p for p in problems), str(problems))

    doc = sample_document()
    doc["profile"]["rules"] = []
    _, problems = import_profile(doc)
    check("a profile with no rules is refused",
          any("at least one rule" in p for p in problems), str(problems))

    doc = sample_document()
    doc["profile"]["authority"] = "MinistryOfMagic"
    _, problems = import_profile(doc)
    check("an unknown authority lists the accepted values",
          any("ApplicationDefault" in p for p in problems), str(problems))

    doc = sample_document()
    doc["profile"]["rules"][0]["minimum"] = None
    doc["profile"]["rules"][0]["maximum"] = None
    _, problems = import_profile(doc)
    check("a rule with no bounds at all is refused",
          any("at least one bound" in p for p in problems), str(problems))

    # Every refusal must name a field, or the user cannot fix the file.
    doc = sample_document()
    doc["profile"]["workflow"] = "Teleportation"
    _, problems = import_profile(doc)
    check("every import problem names the field that was wrong",
          all(("." in p or "kind" in p) for p in problems), str(problems))


def main():
    print("Phase 15 mirrored behaviour tests")
    print("No .NET toolchain: these are Python ports of the C# logic, not the C# itself.\n")
    test_thickness()
    test_integrity()
    test_settings()
    test_profile_files()
    print(f"\n{len(PASSED)} passed, {len(FAILED)} failed")
    for name in FAILED:
        print("  FAILED:", name)
    return 1 if FAILED else 0


if __name__ == "__main__":
    sys.exit(main())
