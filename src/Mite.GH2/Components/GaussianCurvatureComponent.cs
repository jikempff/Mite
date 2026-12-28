using Grasshopper2.Components;
using Grasshopper2.Parameters;
using GrasshopperIO;
using Mite.Core.Curvature;

namespace Mite.GH2.Components;

[IoId("B1C2D3E4-F5A6-7890-1234-567890ABCDE2")]
public sealed class GaussianCurvatureComponent : MiteComponent
{
    private const string Title = "Gaussian Curvature";

    public GaussianCurvatureComponent()
        : base(Title,
            "Computes per-vertex Gaussian curvature via angle deficit over mixed Voronoi areas. " +
            "Positive on domes, negative on saddles, zero on developable and boundary vertices. " +
            "One value per input mesh vertex.",
            "Curvature") { }

    public GaussianCurvatureComponent(IReader reader) : base(reader) { }

    protected override string IconName => "GaussianCurvature";

    protected override void AddInputs(InputAdder inputs)
    {
        inputs.AddMesh("Mesh", "M",
            "Input mesh");
    }

    protected override void AddOutputs(OutputAdder outputs)
    {
        outputs.AddNumber("K", "K",
            "Gaussian curvature per vertex", Access.Twig);
    }

    private protected override void Solve(Run run)
    {
        var input = run.Mesh(0);
        if (input == null) return;
        run.Access.SetTwig(0, input.Expand(GaussianCurvature.Compute(input.Data)));
    }
}
