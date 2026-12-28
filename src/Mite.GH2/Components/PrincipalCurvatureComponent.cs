using System;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using GrasshopperIO;
using Mite.Core.Curvature;

namespace Mite.GH2.Components;

[IoId("B1C2D3E4-F5A6-7890-1234-567890ABCDE1")]
public sealed class PrincipalCurvatureComponent : MiteComponent
{
    private const string Title = "Principal Curvature";

    public PrincipalCurvatureComponent()
        : base(Title,
            "Computes principal curvatures and directions per vertex (Rusinkiewicz per-face " +
            "second-fundamental-form fit, tensor-smoothed over R vertex rings). " +
            "Outputs are one item per input mesh vertex, ready for Mesh Colours.",
            "Curvature") { }

    public PrincipalCurvatureComponent(IReader reader) : base(reader) { }

    protected override string IconName => "PrincipalCurvature";

    protected override void AddInputs(InputAdder inputs)
    {
        inputs.AddMesh("Mesh", "M",
            "Input mesh");
        inputs.AddInteger("Radius", "R",
            "Smoothing radius in vertex rings (1 = none, default 2)").Set(2);
    }

    protected override void AddOutputs(OutputAdder outputs)
    {
        outputs.AddNumber("K1", "K1",
            "Maximum principal curvature per vertex", Access.Twig);
        outputs.AddNumber("K2", "K2",
            "Minimum principal curvature per vertex", Access.Twig);
        outputs.AddVector("D1", "D1",
            "Maximum curvature direction per vertex", Access.Twig);
        outputs.AddVector("D2", "D2",
            "Minimum curvature direction per vertex", Access.Twig);
        outputs.AddVector("Normals", "N",
            "Vertex normals used for the tangent frames ((D1, D2, N) is right-handed)", Access.Twig);
    }

    private protected override void Solve(Run run)
    {
        var input = run.Mesh(0);
        if (input == null) return;
        int radius = Math.Max(1, run.Item(1, 2));

        var result = PrincipalCurvature.Compute(input.Data, radius);
        run.Access.SetTwig(0, input.Expand(result.K1));
        run.Access.SetTwig(1, input.Expand(result.K2));
        run.SetVectors(2, input.Expand(result.D1));
        run.SetVectors(3, input.Expand(result.D2));
        run.SetVectors(4, input.Expand(result.Normals));
    }
}
