using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Tests;

/// <summary>
/// Meshes whose defects are known by construction, so a test can assert that a defect was found rather than that a number
/// came out.
///
/// Each builder states the property it is built to have. A test that needs "an open body" uses
/// <see cref="CubeWithoutOneFace"/> rather than deleting a face inline, so the defect is named once and cannot drift.
/// </summary>
internal static class TestMeshes
{
    /// <summary>A closed, outward-wound cube centred on the origin. Volume is exactly <c>size³</c>.</summary>
    public static SettingMesh Cube(double size)
    {
        var half = size / 2d;
        var vertices = new List<SettingMesh.Vertex>
        {
            new(-half, -half, -half), // 0
            new(half, -half, -half),  // 1
            new(half, half, -half),   // 2
            new(-half, half, -half),  // 3
            new(-half, -half, half),  // 4
            new(half, -half, half),   // 5
            new(half, half, half),    // 6
            new(-half, half, half)    // 7
        };

        var triangles = new List<int>
        {
            0, 2, 1, 0, 3, 2, // bottom, outward -z
            4, 5, 6, 4, 6, 7, // top, outward +z
            0, 1, 5, 0, 5, 4, // front, outward -y
            1, 2, 6, 1, 6, 5, // right, outward +x
            2, 3, 7, 2, 7, 6, // back, outward +y
            3, 0, 4, 3, 4, 7  // left, outward -x
        };

        return new SettingMesh(vertices, triangles);
    }

    /// <summary>The cube with one face removed. Four of its edges become naked, so the body is no longer closed.</summary>
    public static SettingMesh CubeWithoutOneFace(double size)
    {
        var cube = Cube(size);
        var triangles = cube.TriangleIndices.ToList();
        triangles.RemoveRange(triangles.Count - 6, 6); // drop the last face (two triangles)
        return new SettingMesh(cube.Vertices.ToList(), triangles);
    }

    /// <summary>The cube with every face wound the other way, so its signed volume is negative.</summary>
    public static SettingMesh InvertedCube(double size)
    {
        var cube = Cube(size);
        var source = cube.TriangleIndices;
        var triangles = new List<int>(source.Count);
        for (var index = 0; index < source.Count; index += 3)
        {
            triangles.Add(source[index]);
            triangles.Add(source[index + 2]);
            triangles.Add(source[index + 1]);
        }
        return new SettingMesh(cube.Vertices.ToList(), triangles);
    }

    /// <summary>The cube with one additional zero-area triangle appended.</summary>
    public static SettingMesh CubeWithDegenerateFace(double size)
    {
        var cube = Cube(size);
        var triangles = cube.TriangleIndices.ToList();
        triangles.AddRange(new[] { 0, 0, 1 });
        return new SettingMesh(cube.Vertices.ToList(), triangles);
    }

    /// <summary>
    /// A closed cylinder shell: outer wall, inner wall, and annuli top and bottom.
    ///
    /// The wall thickness is <c>outerRadius - innerRadius</c> everywhere, which is what makes it the reference body for the
    /// thickness analyser. Winding is chosen so every face points away from the metal.
    /// </summary>
    public static SettingMesh CylinderShell(double outerRadius, double innerRadius, double height, int segments)
    {
        if (outerRadius <= innerRadius)
            throw new DomainValidationException("A shell's outer radius must exceed its inner radius.");
        if (segments < 8)
            throw new DomainValidationException("A shell needs at least eight segments.");

        var vertices = new List<SettingMesh.Vertex>();
        var triangles = new List<int>();
        var half = height / 2d;

        int Add(double x, double y, double z)
        {
            vertices.Add(new SettingMesh.Vertex(x, y, z));
            return vertices.Count - 1;
        }

        var outerTop = new int[segments];
        var outerBottom = new int[segments];
        var innerTop = new int[segments];
        var innerBottom = new int[segments];

        for (var index = 0; index < segments; index++)
        {
            var angle = 2d * Math.PI * index / segments;
            var cos = Math.Cos(angle);
            var sin = Math.Sin(angle);
            outerTop[index] = Add(outerRadius * cos, outerRadius * sin, half);
            outerBottom[index] = Add(outerRadius * cos, outerRadius * sin, -half);
            innerTop[index] = Add(innerRadius * cos, innerRadius * sin, half);
            innerBottom[index] = Add(innerRadius * cos, innerRadius * sin, -half);
        }

        for (var index = 0; index < segments; index++)
        {
            var next = (index + 1) % segments;

            // Outer wall: normal points away from the axis.
            triangles.AddRange(new[]
            {
                outerBottom[index], outerBottom[next], outerTop[next],
                outerBottom[index], outerTop[next], outerTop[index]
            });

            // Inner wall: normal points toward the axis, so the winding is reversed relative to the outer wall.
            triangles.AddRange(new[]
            {
                innerBottom[index], innerTop[next], innerBottom[next],
                innerBottom[index], innerTop[index], innerTop[next]
            });

            // Top annulus: normal +z. Wound so the cross product points up; the mirror wound these the other way and the
            // shell's volume came out at a third of its analytic value, which would have made the thickness test pass on a
            // body that was not the shape it claimed to be.
            triangles.AddRange(new[]
            {
                outerTop[index], innerTop[next], innerTop[index],
                outerTop[index], outerTop[next], innerTop[next]
            });

            // Bottom annulus: normal -z.
            triangles.AddRange(new[]
            {
                outerBottom[index], innerBottom[index], innerBottom[next],
                outerBottom[index], innerBottom[next], outerBottom[next]
            });
        }

        return new SettingMesh(vertices, triangles);
    }
}
