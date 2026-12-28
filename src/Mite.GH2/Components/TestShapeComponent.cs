using System;
using System.Collections.Generic;
using System.Linq;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using GrasshopperIO;
using Rhino.Geometry;
using Mite.Core.Geometry;
using Mite.Grasshopper;

namespace Mite.GH2.Components;

/// <summary>
/// An analytic test surface with its exact curvature at every vertex, so the
/// curvature components can be checked against the truth inside Grasshopper
/// (the same shapes, meshes and closed forms the bench page and the test
/// suite use: do Carmo 1976 §3-3 for the parametric shapes, Goldman 2005 for
/// the implicit nodal surfaces).
/// </summary>
[IoId("B1C2D3E4-F5A6-7890-1234-567890ABCE21")]
public sealed class TestShapeComponent : MiteComponent
{
    private const string Title = "Test Shape";

    public TestShapeComponent()
        : base(Title,
            "Builds one of Mite's analytic test surfaces (sphere, torus, ellipsoid, hyperboloid, catenoid, Enneper, " +
            "monkey saddle, cone, vault, annulus, wave, Schwarz D, gyroid, Schoen's Batwing …) as a mesh together with the exact " +
            "Gaussian, mean and principal curvatures, principal and asymptotic directions at every vertex, from " +
            "the closed-form parametrisation — the ground truth to wire next to Principal / Gaussian / Mean Curvature " +
            "and Umbilics. The mesh is the one the bench page and the test suite measure.",
            "Curvature") { }

    public TestShapeComponent(IReader reader) : base(reader) { }

    protected override string IconName => "TestShape";

    protected override void AddInputs(InputAdder inputs)
    {
        inputs.AddText("Name", "N",
            "Shape: saddle, sphere, torus, hyperboloid, monkey, ellipsoid, catenoid, enneper, vault, cone, dome, annulus, wave, " +
            "enneper3, ruled, schwarzd, gyroid, crpc, batwing. Parameters P1–P3 (0 = default): saddle size, a, b (z = a x² − b y²); " +
            "sphere r; dome r, half-angle°; ellipsoid a, b, c; torus R, r; hyperboloid a, c, height; catenoid c, height; " +
            "enneper radius; vault R, width, length; cone r, height, top r; annulus r in, r out, k; wave size, amplitude, frequency; " +
            "monkey size, k; enneper3 folds, radius; ruled size, twist, skew; schwarzd / gyroid extent (× π), cells, relaxation iterations (< 0: none); " +
            "batwing cube edge (default 2), piece (1 cube, 2 four-fold star, 3 single wing, 4 node with twelve openings)").Set("torus");
        inputs.AddNumber("P1", "P1",
            "First shape parameter (0 = default)").Set(0.0);
        inputs.AddNumber("P2", "P2",
            "Second shape parameter (0 = default)").Set(0.0);
        inputs.AddNumber("P3", "P3",
            "Third shape parameter (0 = default)").Set(0.0);
        inputs.AddInteger("Resolution", "R",
            "Segments along the longer direction (default 40)").Set(40);
    }

    protected override void AddOutputs(OutputAdder outputs)
    {
        outputs.AddMesh("Mesh", "M",
            "The test surface as a triangle mesh (vertex normals along x_u × x_v)");
        outputs.AddNumber("K", "K",
            "Exact Gaussian curvature per vertex", Access.Twig);
        outputs.AddNumber("H", "H",
            "Exact mean curvature per vertex, in Mite's sign (a sphere with outward normals: +1/r)", Access.Twig);
        outputs.AddNumber("K1", "K1",
            "Exact larger principal curvature per vertex", Access.Twig);
        outputs.AddNumber("K2", "K2",
            "Exact smaller principal curvature per vertex", Access.Twig);
        outputs.AddVector("D1", "D1",
            "Exact unit principal direction of K1 (a line: the sign is arbitrary)", Access.Twig);
        outputs.AddVector("D2", "D2",
            "Exact unit principal direction of K2", Access.Twig);
        outputs.AddVector("A1", "A1",
            "Exact unit asymptotic direction where K ≤ 0 (zero vector where K > 0)", Access.Twig);
        outputs.AddVector("A2", "A2",
            "The other exact asymptotic direction (equal to A1 where K = 0)", Access.Twig);
        outputs.AddPoint("UV", "UV",
            "Chart parameters (u, v, 0) of every vertex (empty for the implicit shapes)", Access.Twig);
        outputs.AddText("Report", "Rp",
            "What was built and how exact the values are");
    }

    private protected override void Solve(Run run)
    {
        string name = run.Item(0, "torus").Trim().ToLowerInvariant();
        double p1 = run.Item(1, 0.0), p2 = run.Item(2, 0.0), p3 = run.Item(3, 0.0);
        int resolution = run.Item(4, 40);
        if (Array.IndexOf(AnalyticShapes.Names, name) < 0)
        {
            run.Error($"Unknown shape '{name}'. Use one of: {string.Join(", ", AnalyticShapes.Names)}.");
            return;
        }
        if (resolution < 4)
        {
            run.Remark($"Resolution {resolution} raised to 4, the smallest grid.");
            resolution = 4;
        }

        if (name == "batwing")
        {
            SolveBatwing(run, p1, p2, resolution);
            return;
        }

        var surface = AnalyticShapes.Surface(name, p1, p2, p3);
        MeshData mesh;
        AnalyticSurface.Curvature[] truth;
        var uvOut = new List<Point3d>();
        string how;
        if (surface.IsParametric)
        {
            mesh = surface.Mesh(resolution, out var uv, out _);
            truth = new AnalyticSurface.Curvature[uv.Length];
            int nudged = 0;
            for (int i = 0; i < uv.Length; i++)
            {
                truth[i] = surface.At(uv[i].u, uv[i].v);
                if (truth[i].Degenerate)
                {
                    // a collapsed pole or the centre of a polar chart: the chart is singular there, the surface is not —
                    // take the limit a step of 1e-7 of the parameter range inside the domain
                    double dv = 1e-7 * (surface.V1 - surface.V0) * (uv[i].v <= surface.V0 ? 1 : -1);
                    truth[i] = surface.At(uv[i].u, uv[i].v + dv);
                    nudged++;
                }
                uvOut.Add(new Point3d(uv[i].u, uv[i].v, 0));
            }
            how = $"closed-form parametrisation x(u, v) with exact derivatives (do Carmo §3-3): K, H, k1, k2 and the directions are exact to round-off" +
                  (nudged > 0 ? $"; {nudged} pole vertex/vertices evaluated 1e-7 of the chart inside the singular row" : "");
        }
        else
        {
            mesh = AnalyticShapes.Build(name, p1, p2, p3, resolution);
            truth = new AnalyticSurface.Curvature[mesh.VertexCount];
            double worstF = 0;
            for (int i = 0; i < mesh.VertexCount; i++)
            {
                truth[i] = surface.AtPoint(mesh.Vertices[i]);
                worstF = Math.Max(worstF, Math.Abs(surface.F!(mesh.Vertices[i])));
            }
            bool relaxed = !(p3 < 0);
            how = $"curvature of the nodal function F = 0 at the mesh vertices (Goldman 2005): exact on the nodal surface itself" +
                  (relaxed ? $"; this mesh was relaxed towards H = 0 (P3 ≥ 0), so its vertices sit up to |F| = {worstF:G3} off the nodal surface and the values are approximate — set P3 = −1 for the unrelaxed nodal mesh"
                           : $"; the marching-tetrahedra vertices interpolate F linearly along the cell edges, |F| ≤ {worstF:G3}");
            if (relaxed) run.Remark("Relaxed nodal surface: the curvature is that of the nodal approximation, not exact here. P3 = −1 keeps the nodal mesh.");
        }

        Vec3d Safe(Vec3d v) => double.IsNaN(v.X) ? Vec3d.Zero : v;
        double SafeD(double d) => double.IsNaN(d) ? 0 : d;
        run.Access.SetItem(0, MeshConvert.ToRhinoMesh(mesh));
        run.Access.SetTwig(1, truth.Select(t => SafeD(t.K)).ToArray());
        run.Access.SetTwig(2, truth.Select(t => SafeD(t.H)).ToArray());
        run.Access.SetTwig(3, truth.Select(t => SafeD(t.K1)).ToArray());
        run.Access.SetTwig(4, truth.Select(t => SafeD(t.K2)).ToArray());
        run.SetVectors(5, truth.Select(t => Safe(t.D1)));
        run.SetVectors(6, truth.Select(t => Safe(t.D2)));
        run.SetVectors(7, truth.Select(t => Safe(t.A1)));
        run.SetVectors(8, truth.Select(t => Safe(t.A2)));
        run.Access.SetTwig(9, uvOut.ToArray());

        int degenerate = truth.Count(t => t.Degenerate);
        int anticlastic = truth.Count(t => !t.Degenerate && t.K < -1e-12), flat = truth.Count(t => !t.Degenerate && Math.Abs(t.K) <= 1e-12);
        var kAbs = truth.Where(t => !t.Degenerate).Select(t => Math.Max(Math.Abs(t.K1), Math.Abs(t.K2))).DefaultIfEmpty(0);
        string report = $"{name}: {mesh.VertexCount} vertices, {mesh.FaceCount} triangles; K < 0 at {anticlastic}, K = 0 at {flat}, K > 0 at {mesh.VertexCount - anticlastic - flat - degenerate} vertices; " +
                        $"largest |k| {kAbs.Max():G4}; {how}.";
        run.Access.SetItem(10, report);
    }

    /// <summary>The Batwing has no closed form: the mesh is solved and H = 0 is the only exact value there is.</summary>
    private static void SolveBatwing(Run run, double cube, double piece, int resolution)
    {
        int kind = piece > 0 ? (int)Math.Round(piece) : 1;
        if (kind < 1 || kind > 4)
        {
            run.Error($"The Batwing has no piece {kind}. Set P2 to 1 (cube), 2 (four-fold star), 3 (single wing) or 4 (node with twelve openings).");
            return;
        }
        var mesh = AnalyticShapes.Build("batwing", cube, kind, 0, resolution);
        run.Access.SetItem(0, MeshConvert.ToRhinoMesh(mesh));
        run.Access.SetTwig(2, new double[mesh.VertexCount]);
        run.Remark("The Batwing has no closed form: only H = 0 is exact, K, K1, K2 and the directions stay empty. Read them from the mesh with Gaussian and Principal Curvature.");
        string what = kind switch { 1 => "the surface in 1/8 of the cubic cell (12 patches)", 2 => "four-fold star (8 patches)", 3 => "single wing (2 patches)", _ => "node with twelve openings (48 patches)" };
        run.Access.SetItem(10, $"batwing: {what}, {mesh.VertexCount} vertices, {mesh.FaceCount} triangles. Schoen's Batwing, genus 25 per cubic cell, solved through its adjoint patch and Newton steps on the mesh's area; " +
                       "its straight lines and mirror planes are exact, H = 0 along the normal to round-off.");
    }
}
