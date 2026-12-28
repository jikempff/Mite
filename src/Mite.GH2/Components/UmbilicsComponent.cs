using System;
using System.Collections.Generic;
using System.Linq;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using GrasshopperIO;
using Rhino.Geometry;
using Mite.Core.Curvature;
using Mite.Grasshopper;

namespace Mite.GH2.Components;

[IoId("B1C2D3E4-F5A6-7890-1234-567890ABCDF2")]
public sealed class UmbilicsComponent : MiteComponent
{
    private const string Title = "Umbilics";

    public UmbilicsComponent()
        : base(Title,
            "Finds umbilical points, where the two principal curvatures are equal and the " +
            "principal directions are undefined. Curve networks rotate wildly around umbilics — " +
            "use this to place net seeds deliberately or to mask regions before tracing. " +
            "Points / Indices / Mask flag the region of nearly equal curvatures; Umbilics locates " +
            "the isolated umbilics themselves as the points round which the principal directions " +
            "turn, with their index (+½ lemon or monstar, −½ star). The indices sum to the Euler " +
            "characteristic of a closed mesh: a triaxial ellipsoid has exactly four lemons.",
            "Curvature") { }

    public UmbilicsComponent(IReader reader) : base(reader) { }

    protected override string IconName => "Umbilics";

    protected override void AddInputs(InputAdder inputs)
    {
        inputs.AddMesh("Mesh", "M",
            "Input mesh");
        inputs.AddNumber("Tolerance", "T",
            "Relative |k1-k2| tolerance (default 0.05)").Set(0.05);
        inputs.AddNumber("Cancel", "Cn",
            "Distance within which a +½ and a −½ umbilic cancel each other (noise in a nearly umbilical region appears as such pairs). " +
            "0 (default) keeps every located umbilic; a few mesh edges is a sensible value on noisy meshes.").Set(0.0);
    }

    protected override void AddOutputs(OutputAdder outputs)
    {
        outputs.AddPoint("Points", "P",
            "Umbilical vertex positions", Access.Twig);
        outputs.AddInteger("Indices", "I",
            "Umbilical vertex indices (of the input mesh)", Access.Twig);
        outputs.AddBoolean("Mask", "Mk",
            "Per input vertex: true where umbilical", Access.Twig);
        outputs.AddPoint("Umbilics", "U",
            "Isolated umbilics: the points round which the principal directions turn (one per mesh face at most)", Access.Twig);
        outputs.AddNumber("Index", "Ix",
            "Index of each isolated umbilic: +0.5 (lemon / monstar, the generic umbilics of a convex surface), −0.5 (star, e.g. the flat point of a monkey saddle)", Access.Twig);
    }

    private protected override void Solve(Run run)
    {
        var input = run.Mesh(0);
        if (input == null) return;
        double tolerance = run.Item(1, 0.05);
        double cancel = run.Item(2, 0.0);

        var curvature = PrincipalCurvature.Compute(input.Data);
        var flags = new bool[input.Data.VertexCount];
        foreach (int t in Umbilics.Find(curvature, tolerance)) flags[t] = true;

        var points = new List<Point3d>();
        var indices = new List<int>();
        var mask = new bool[input.RhinoVertexCount];
        for (int i = 0; i < mask.Length; i++)
        {
            int t = input.TopoOfVertex[i];
            if (!flags[t]) continue;
            mask[i] = true;
            indices.Add(i);
            points.Add(MeshConvert.ToRhinoPoint(input.Data.Vertices[t]));
        }

        var located = Umbilics.Locate(input.Data, curvature, Math.Max(0, cancel));
        if (located.Length > 0)
        {
            int lemons = located.Count(d => d.Index > 0), stars = located.Length - lemons;
            string sum = Umbilics.IndexSum(located).ToString("0.#");
            run.Remark($"{located.Length} isolated umbilic(s): {lemons} of index +½, {stars} of index −½, sum {sum}" +
                (cancel <= 0 && lemons > 0 && stars > 0 ? " — opposite pairs close together are noise; set Cancel to a few mesh edges to remove them." : "."));
        }

        run.Access.SetTwig(0, points.ToArray());
        run.Access.SetTwig(1, indices.ToArray());
        run.Access.SetTwig(2, mask);
        run.Access.SetTwig(3, located.Select(d => MeshConvert.ToRhinoPoint(d.Point)).ToArray());
        run.Access.SetTwig(4, located.Select(d => d.Index).ToArray());
    }
}
