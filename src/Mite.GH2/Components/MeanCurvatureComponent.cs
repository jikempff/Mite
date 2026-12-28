using Grasshopper2.Components;
using Grasshopper2.Parameters;
using GrasshopperIO;
using Mite.Core.Curvature;

namespace Mite.GH2.Components;

[IoId("B1C2D3E4-F5A6-7890-1234-567890ABCDE3")]
public sealed class MeanCurvatureComponent : MiteComponent
{
    private const string Title = "Mean Curvature";

    public MeanCurvatureComponent()
        : base(Title,
            "Computes per-vertex mean curvature via the cotangent Laplacian (mixed Voronoi areas, " +
            "consistent with Gaussian Curvature). Boundary vertices are zero. One value per input mesh vertex.",
            "Curvature") { }

    public MeanCurvatureComponent(IReader reader) : base(reader) { }

    protected override string IconName => "MeanCurvature";

    protected override void AddInputs(InputAdder inputs)
    {
        inputs.AddMesh("Mesh", "M",
            "Input mesh");
    }

    protected override void AddOutputs(OutputAdder outputs)
    {
        outputs.AddNumber("H", "H",
            "Signed mean curvature per vertex", Access.Twig);
        outputs.AddVector("HN", "HN",
            "Mean curvature normal vector per vertex (length |H|)", Access.Twig);
    }

    private protected override void Solve(Run run)
    {
        var input = run.Mesh(0);
        if (input == null) return;

        var result = MeanCurvature.Compute(input.Data);
        run.Access.SetTwig(0, input.Expand(result.Values));
        run.SetVectors(1, input.Expand(result.CurvatureNormals));
    }
}
