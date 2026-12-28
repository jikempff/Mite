using System;
using System.Linq;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using GrasshopperIO;
using Mite.Core.FormFinding;

namespace Mite.GH2.Components;

[IoId("B1C2D3E4-F5A6-7890-1234-567890ABCDE6")]
public sealed class MinimalSurfaceComponent : MiteComponent
{
    private const string Title = "Minimal Surface";

    public MinimalSurfaceComponent()
        : base(Title,
            "Finds a minimal surface with fixed boundaries by iterating exact cotangent " +
            "Laplace solves (each iteration freezes the weights and solves the sparse linear system). " +
            "Leave Fixed empty to fix the mesh boundary.",
            "Form Finding") { }

    public MinimalSurfaceComponent(IReader reader) : base(reader) { }

    protected override string IconName => "MinimalSurface";

    protected override void AddInputs(InputAdder inputs)
    {
        inputs.AddMesh("Mesh", "M",
            "Input mesh");
        inputs.AddBoolean("Fixed", "F",
            "Fixed vertex flags, one per input mesh vertex (empty = fix the boundary)", Access.Twig, requirement: Requirement.MayBeMissing);
        inputs.AddInteger("Iterations", "I",
            "Max weight-update iterations (default 20)").Set(20);
        inputs.AddNumber("Tolerance", "T",
            "Convergence: max vertex move per iteration as a fraction of the mesh size (default 1e-8)").Set(1e-8);
    }

    protected override void AddOutputs(OutputAdder outputs)
    {
        outputs.AddMesh("Mesh", "M",
            "Resulting minimal surface mesh");
        outputs.AddInteger("Iterations", "I",
            "Iterations performed");
        outputs.AddNumber("Residual", "R",
            "Max vertex movement in the last iteration");
    }

    private protected override void Solve(Run run)
    {
        var input = run.Mesh(0, out var mesh);
        if (input == null) return;
        var flags = run.List<bool>(1);
        int maxIterations = run.Item(2, 20);
        double tolerance = run.Item(3, 1e-8);

        bool[] isFixed;
        if (flags.Count == 0)
        {
            isFixed = input.Data.BuildBoundaryVertexFlags();
            run.Remark("No Fixed flags given: the mesh boundary is fixed.");
        }
        else if (flags.Count == input.RhinoVertexCount)
        {
            isFixed = input.Collapse(flags);
        }
        else
        {
            run.Error($"Fixed needs one flag per vertex: got {flags.Count}, mesh has {input.RhinoVertexCount}.");
            return;
        }
        if (!isFixed.Contains(true))
        {
            run.Error("At least one vertex must be fixed (typically the boundary), or the mesh collapses to a point.");
            return;
        }

        MinimalSurface.Result result;
        try
        {
            result = MinimalSurface.Compute(input.Data, isFixed, new MinimalSurface.Options
            {
                MaxIterations = Math.Max(1, maxIterations), Tolerance = tolerance,
                ShouldCancel = run.Cancelled, Progress = run.Progress()
            });
        }
        catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
        {
            run.Error(ex.Message);
            return;
        }
        run.StopIfCancelled();

        run.Access.SetItem(0, input.WithVertices(mesh!, result.Vertices));
        run.Access.SetItem(1, result.Iterations);
        run.Access.SetItem(2, result.Residual);
    }
}
