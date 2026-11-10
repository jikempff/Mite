using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Xunit;
using Mite.Core.Curvature;
using Mite.Core.Diagnostics;
using Mite.Core.Geometry;
using Mite.Core.Gridshells;
using Mite.Core.Streamlines;

namespace Mite.Tests;

/// <summary>
/// Runtime messages, round three (ROADMAP B follow-up c): "No curves traced"
/// names its cause from the tracers' census — the step limit with the budget
/// to set, the stub rule (2 × Spacing) with the length the longest dropped
/// trace reached and where it ended, a seed where no direction exists, seeds
/// outside the usable region, a direction along the normal — and the number
/// the message suggests makes the family appear. Analytic case: a half
/// cylinder of radius 1 (arc π across) and length 10 along the axis, whose
/// principal lines are the circles (k = 1, length π) and the rulings (k = 0,
/// length 10), so every curve length is known.
/// </summary>
public class InputAdviceTracingTests
{
    private static T Invariant<T>(Func<T> f)
    {
        var old = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try { return f(); } finally { CultureInfo.CurrentCulture = old; }
    }

    /// <summary>Half cylinder x = cos θ, z = sin θ, θ ∈ [0, π], y ∈ [0, length]; edges ≈ 0.1.</summary>
    private static MeshData HalfCylinder(double length = 10.0, int around = 32, int along = 100)
    {
        var verts = new Vec3d[(around + 1) * (along + 1)];
        var faces = new List<int[]>();
        for (int j = 0; j <= along; j++)
            for (int i = 0; i <= around; i++)
            {
                double th = Math.PI * i / around;
                verts[j * (around + 1) + i] = new Vec3d(Math.Cos(th), length * j / along, Math.Sin(th));
            }
        for (int j = 0; j < along; j++)
            for (int i = 0; i < around; i++)
            {
                int a = j * (around + 1) + i, b = a + 1, c = a + around + 1, d = c + 1;
                faces.Add(new[] { a, b, d });
                faces.Add(new[] { a, d, c });
            }
        return new MeshData(verts, faces.ToArray());
    }

    /// <summary>The vertex nearest the middle of the patch (θ = π/2, y = length / 2).</summary>
    private static int Middle(MeshData m)
    {
        var target = new Vec3d(0, 5, 1);
        int best = 0; double bd = double.MaxValue;
        for (int i = 0; i < m.VertexCount; i++) { double d = (m.Vertices[i] - target).LengthSquared; if (d < bd) { bd = d; best = i; } }
        return best;
    }

    private static List<Advice> Advice(TraceCensus c, string what, double spacing) => Invariant(() => InputAdvice.Tracing(c, what, spacing));

    // ------------------------------------------------------------ the stub rule

    [Fact]
    public void Web_AllCurvesShorterThanTwoSpacings_NamesTheLengthAndTheSpacingToSet()
    {
        var m = HalfCylinder();
        var curvature = PrincipalCurvature.Compute(m);
        // circles are 3.14 long: with Spacing 2 every circle is shorter than 2 × Spacing = 4
        var opts = new EvenlySpacedNet.Options { Spacing = 2.0, Layout = NetLayout.WebBorder, WebFillGaps = false };
        var circles = EvenlySpacedNet.TraceField(m, curvature.D2, null, Middle(m), opts);
        Assert.Empty(circles);
        var c = opts.Census;
        Assert.True(c.Traced > 0 && c.Discarded == c.Traced, $"traced {c.Traced}, dropped {c.Discarded}");
        Assert.InRange(c.LongestDiscarded, 3.05, 3.16);
        Assert.Equal(TraceEnd.MeshBorder, c.LongestDiscardedStart);
        Assert.Equal(TraceEnd.MeshBorder, c.LongestDiscardedEnd);
        Assert.Equal(4.0, c.MinLength, 12);

        var a = Advice(c, "Family A", 2.0);
        var w = Assert.Single(a);
        Assert.Equal("trace-stubs", w.Code);
        Assert.Equal(AdviceLevel.Warning, w.Level);
        Assert.Contains("shorter than 2 × Spacing = 4", w.Message);
        Assert.Contains("ran border to border after 3.1", w.Message);
        Assert.Contains("narrower than two Spacings", w.Message);
        Assert.Contains("Lower Spacing to 1.5 or less", w.Message);
        Assert.Equal(1.5, w.Suggested, 12);

        // the suggested Spacing makes the family appear
        var fixedOpts = new EvenlySpacedNet.Options { Spacing = w.Suggested, Layout = NetLayout.WebBorder, WebFillGaps = false };
        var fixedCircles = EvenlySpacedNet.TraceField(m, curvature.D2, null, Middle(m), fixedOpts);
        Assert.True(fixedCircles.Count >= 5, $"{fixedCircles.Count} circles with Spacing {w.Suggested}");
        Assert.Empty(Advice(fixedOpts.Census, "Family A", w.Suggested));

        // the rulings (10 long) are fine at Spacing 2 and raise nothing
        var optsB = new EvenlySpacedNet.Options { Spacing = 2.0, Layout = NetLayout.WebBorder, WebFillGaps = false };
        var rulings = EvenlySpacedNet.TraceField(m, curvature.D1, null, Middle(m), optsB);
        Assert.True(rulings.Count >= 1);
        Assert.Empty(Advice(optsB.Census, "Family B", 2.0));
    }

    [Fact]
    public void Fill_OnlyTheFirstCurveKept_SaysWhyTheCandidatesWereDropped()
    {
        var m = HalfCylinder();
        var curvature = PrincipalCurvature.Compute(m);
        var opts = new EvenlySpacedNet.Options { Spacing = 2.0 };
        var circles = EvenlySpacedNet.TraceField(m, curvature.D2, null, Middle(m), opts);
        Assert.Single(circles); // the first curve is kept whatever its length
        var c = opts.Census;
        Assert.Equal(1, c.Accepted);
        Assert.True(c.Discarded >= 2, $"dropped {c.Discarded}");
        Assert.Equal(0, c.StepLimited);
        var w = Assert.Single(Advice(c, "Family A", 2.0));
        Assert.Equal("trace-single-curve", w.Code);
        Assert.Contains("only the first curve was kept (3.14 long", w.Message);
        Assert.Contains($"The {c.Discarded} candidates", w.Message);
        Assert.Contains("most ended at the mesh border", w.Message);
        Assert.Contains("Lower Spacing to 1.5 or less (half the first curve) for a family", w.Message);
        Assert.Equal(1.5, w.Suggested, 12);

        var fixedOpts = new EvenlySpacedNet.Options { Spacing = w.Suggested };
        Assert.True(EvenlySpacedNet.TraceField(m, curvature.D2, null, Middle(m), fixedOpts).Count >= 5);
        Assert.Empty(Advice(fixedOpts.Census, "Family A", w.Suggested));
    }

    // ------------------------------------------------------------ the step limit

    [Fact]
    public void Web_StepLimitShorterThanTheStubRule_NamesTheBudgetAndTheStepsToSet()
    {
        var m = HalfCylinder();
        var curvature = PrincipalCurvature.Compute(m);
        // 3 steps of 0.05 = 0.15 per half: every ruling is 0.3 long, far below 2 × Spacing = 2
        var opts = new EvenlySpacedNet.Options { Spacing = 1.0, StepSize = 0.05, MaxSteps = 3, Layout = NetLayout.WebBorder, WebFillGaps = false };
        var rulings = EvenlySpacedNet.TraceField(m, curvature.D1, null, Middle(m), opts);
        Assert.Empty(rulings);
        var c = opts.Census;
        Assert.True(c.MaxStepsGiven);
        Assert.Equal(3, c.MaxSteps);
        Assert.Equal(TraceEnd.StepLimit, c.LongestDiscardedEnd);
        Assert.InRange(c.LongestDiscarded, 0.14, 0.31);
        var w = Assert.Single(Advice(c, "Family B", 1.0));
        Assert.Equal("trace-stubs-step-limit", w.Code);
        Assert.Contains("MaxSteps 3 × Step 0.05 = 0.15 per half", w.Message);
        Assert.Contains("at least 40", w.Message); // ceil(2 / 0.05): a curve from the border has one half only
        Assert.Equal(40, w.Suggested, 12);
        Assert.Contains($"automatic: {c.AutoMaxSteps} steps", w.Message);
        Assert.Equal(TraceDefaults.ResolveMaxSteps(0, 0.05, new MeshProjection(m)), c.AutoMaxSteps);

        // the suggested budget makes rulings of exactly the stub length appear; the automatic one runs them to the border
        var fixedOpts = new EvenlySpacedNet.Options { Spacing = 1.0, StepSize = 0.05, MaxSteps = (int)w.Suggested, Layout = NetLayout.WebBorder, WebFillGaps = false };
        Assert.True(EvenlySpacedNet.TraceField(m, curvature.D1, null, Middle(m), fixedOpts).Count >= 1);
        var autoOpts = new EvenlySpacedNet.Options { Spacing = 1.0, StepSize = 0.05, Layout = NetLayout.WebBorder, WebFillGaps = false };
        var auto = EvenlySpacedNet.TraceField(m, curvature.D1, null, Middle(m), autoOpts);
        Assert.True(auto.Count >= 2);
        Assert.Equal(0, autoOpts.Census.StepLimited);
        Assert.Empty(Advice(autoOpts.Census, "Family B", 1.0));
    }

    [Fact]
    public void Fill_FirstCurveCutByTheStepLimit_IsAWarningWithTheBudget()
    {
        var m = HalfCylinder();
        var curvature = PrincipalCurvature.Compute(m);
        var opts = new EvenlySpacedNet.Options { Spacing = 1.0, StepSize = 0.05, MaxSteps = 3 };
        var rulings = EvenlySpacedNet.TraceField(m, curvature.D1, null, Middle(m), opts);
        Assert.Single(rulings);
        var c = opts.Census;
        Assert.Equal(1, c.StepLimited);
        var w = Assert.Single(Advice(c, "Family B", 1.0));
        Assert.Equal("trace-cut-by-step-limit", w.Code);
        Assert.Contains("1 of 1 curves end at the step limit (MaxSteps 3 × Step 0.05 = 0.15 per half)", w.Message);
    }

    [Fact]
    public void GeodesicsTracedOneByOne_CutByTheStepLimit_AreCounted()
    {
        var m = HalfCylinder();
        int seed = Middle(m);
        var opts = new GeodesicCurves.Options { StepSize = 0.1, MaxSteps = 10 };
        var lines = GeodesicCurves.Trace(m, new[] { seed, seed - 1 }, new[] { new Vec3d(0, 1, 0) }, opts);
        Assert.Equal(2, lines.Count);
        foreach (var l in lines)
        {
            double len = 0; for (int i = 1; i < l.Length; i++) len += (l[i] - l[i - 1]).Length;
            Assert.InRange(len, 1.9, 2.05); // 10 steps of 0.1 each way along a ruling
        }
        var c = opts.Census;
        Assert.Equal(2, c.Accepted);
        Assert.Equal(2, c.StepLimited);
        Assert.Equal(4, c.AcceptedEnds[(int)TraceEnd.StepLimit]);
        var w = Assert.Single(Advice(c, "Geodesics", 0));
        Assert.Equal("trace-cut-by-step-limit", w.Code);
        Assert.Contains("2 of 2 curves end at the step limit (MaxSteps 10 × Step 0.1 = 1 per half)", w.Message);
        Assert.Contains($"automatic: {c.AutoMaxSteps} steps", w.Message);

        // the automatic budget runs the rulings to both borders: 10 long, no note
        var autoOpts = new GeodesicCurves.Options { StepSize = 0.1 };
        var full = GeodesicCurves.Trace(m, new[] { seed }, new[] { new Vec3d(0, 1, 0) }, autoOpts);
        double full0 = 0; for (int i = 1; i < full[0].Length; i++) full0 += (full[0][i] - full[0][i - 1]).Length;
        Assert.InRange(full0, 9.9, 10.1);
        Assert.Equal(2, autoOpts.Census.AcceptedEnds[(int)TraceEnd.MeshBorder]);
        Assert.Empty(Advice(autoOpts.Census, "Geodesics", 0));
    }

    // ------------------------------------------------------------ starts

    [Fact]
    public void GeodesicDirectionAlongTheNormal_IsRemarkedWithTheAngle()
    {
        var m = HalfCylinder();
        int seed = Middle(m); // at θ = π/2 the normal is ±Z
        var opts = new GeodesicCurves.Options();
        var lines = GeodesicCurves.Trace(m, new[] { seed }, new[] { new Vec3d(0, 0, 1) }, opts);
        Assert.Single(lines); // the trace still runs, along a tangent the mesh chose
        var c = opts.Census;
        Assert.Equal(1, c.ArbitraryStarts);
        Assert.InRange(c.WorstNormalAngle, 0, 0.5);
        var a = Advice(c, "Geodesics", 0);
        var r = Assert.Single(a);
        Assert.Equal("direction-along-normal", r.Code);
        Assert.Equal(AdviceLevel.Remark, r.Level);
        Assert.Contains("within 0° of the surface normal", r.Message);
        Assert.Contains("Give a direction along the surface", r.Message);

        // 10° off the normal is used as given: no remark
        var ok = new GeodesicCurves.Options();
        GeodesicCurves.Trace(m, new[] { seed }, new[] { new Vec3d(0, Math.Sin(10 * Math.PI / 180), Math.Cos(10 * Math.PI / 180)) }, ok);
        Assert.Equal(0, ok.Census.ArbitraryStarts);
        Assert.Empty(Advice(ok.Census, "Geodesics", 0));
    }

    [Fact]
    public void FieldUndefinedAtTheSeed_IsNoStart()
    {
        var m = HalfCylinder();
        var curvature = PrincipalCurvature.Compute(m);
        int seed = Middle(m);
        // a field that vanishes at and around the seed: no curve can start there
        var dirs = (Vec3d[])curvature.D1.Clone();
        var nbrs = m.BuildVertexNeighbors();
        dirs[seed] = Vec3d.Zero;
        foreach (int n in nbrs[seed]) { dirs[n] = Vec3d.Zero; foreach (int k in nbrs[n]) dirs[k] = Vec3d.Zero; }
        var opts = new EvenlySpacedNet.Options { Spacing = 1.0 };
        var lines = EvenlySpacedNet.TraceField(m, dirs, null, seed, opts);
        Assert.Empty(lines);
        var c = opts.Census;
        Assert.Equal(1, c.Traced);
        Assert.Equal(1, c.NoStart);
        var w = Assert.Single(Advice(c, "Family B", 1.0));
        Assert.Equal("trace-no-start", w.Code);
        Assert.Contains("no curve could start", w.Message);
        Assert.Contains("k1 = k2", w.Message);
    }

    [Fact]
    public void AsymptoticSeedsOutsideTheRegion_AreCounted()
    {
        // a cylinder has K = 0 everywhere: no asymptotic region, every seed outside it
        var m = HalfCylinder();
        var curvature = PrincipalCurvature.Compute(m);
        var opts = new AsymptoticCurves.Options();
        var lines = AsymptoticCurves.Trace(m, new[] { Middle(m), Middle(m) + 1 }, curvature, false, opts);
        Assert.Empty(lines);
        Assert.Equal(2, opts.Census.OutsideRegion);
        Assert.Equal(0, opts.Census.Traced);
        var w = Assert.Single(Advice(opts.Census, "Family A", 0));
        Assert.Equal("trace-seeds-outside-region", w.Code);
        Assert.Contains("2 seeds lie outside the usable region", w.Message);
    }

    // ------------------------------------------------------------ silence on good inputs

    [Fact]
    public void CompleteFamilies_RaiseNothing()
    {
        var saddle = TestMeshes.CreateSaddle(40, 3.0);
        var curvature = PrincipalCurvature.Compute(saddle);
        var field = AsymptoticCurves.ComputeDirections(curvature, saddle, 15.0);
        foreach (var layout in new[] { NetLayout.Fill, NetLayout.WebBorder, NetLayout.WebCross, NetLayout.FillFarthest })
        {
            var opts = new EvenlySpacedNet.Options { Spacing = 0.3, Layout = layout };
            var a = EvenlySpacedNet.TraceField(saddle, field.Family1, field.Exists, -1, opts, field.Family2);
            Assert.True(a.Count >= 8, $"{layout}: {a.Count} curves");
            Assert.Equal(a.Count, opts.Census.Accepted);
            Assert.Equal(0, opts.Census.StepLimited);
            Assert.Empty(Advice(opts.Census, "Family A", 0.3));
        }
        // seeds traced one by one
        var one = new AsymptoticCurves.Options();
        var lines = AsymptoticCurves.Trace(saddle, new[] { saddle.VertexCount / 2, saddle.VertexCount / 3 }, curvature, false, one);
        Assert.Equal(2, lines.Count);
        Assert.Empty(Advice(one.Census, "Family A", 0));
        // a geodesic fill and the conjugate net of the half cylinder
        var cyl = HalfCylinder();
        var geo = new EvenlySpacedNet.Options { Spacing = 0.5 };
        var geodesics = EvenlySpacedNet.TraceGeodesics(cyl, Middle(cyl), new Vec3d(0, 1, 0), geo);
        Assert.True(geodesics.Count >= 5);
        Assert.Empty(Advice(geo.Census, "Geodesics", 0.5));
        var conj = new EvenlySpacedNet.Options { Spacing = 0.5 };
        var net = ConjugateNet.Trace(cyl, Middle(cyl), conj);
        Assert.True(net.FamilyA.Count >= 5 && net.FamilyB.Count >= 15, $"{net.FamilyA.Count} / {net.FamilyB.Count}");
        Assert.NotNull(net.CensusA); Assert.NotNull(net.CensusB);
        Assert.Equal(net.FamilyA.Count, net.CensusA!.Accepted);
        Assert.Equal(net.FamilyB.Count, net.CensusB!.Accepted);
        Assert.Empty(Advice(net.CensusA, "Family A", 0.5));
        Assert.Empty(Advice(net.CensusB, "Family B", 0.5));
        // streamlines
        var sl = new CurvatureStreamlines.Options();
        var s = CurvatureStreamlines.Trace(cyl, new[] { Middle(cyl) }, PrincipalCurvature.Compute(cyl), sl);
        Assert.Single(s);
        Assert.Empty(Advice(sl.Census, "Streamlines", 0));
    }

    [Fact]
    public void ClosedCurves_CountOneEnd()
    {
        // the full cylinder's circles close: one Closed end per curve, no step limit, no note
        var cyl = TestMeshes.CreateCylinder(1.0, 4.0, 64, 40);
        var curvature = PrincipalCurvature.Compute(cyl);
        int mid = cyl.VertexCount / 2;
        var circleDirs = Math.Abs(curvature.K1[mid]) > Math.Abs(curvature.K2[mid]) ? curvature.D1 : curvature.D2;
        var opts = new EvenlySpacedNet.Options { Spacing = 0.5 };
        var circles = EvenlySpacedNet.TraceField(cyl, circleDirs, null, -1, opts);
        Assert.True(circles.Count >= 5, $"{circles.Count} circles");
        var c = opts.Census;
        Assert.True(c.AcceptedEnds[(int)TraceEnd.Closed] >= circles.Count - 1, $"closed ends {c.AcceptedEnds[(int)TraceEnd.Closed]} of {circles.Count}");
        Assert.Equal(0, c.StepLimited);
        Assert.Empty(Advice(c, "Family A", 0.5));
    }

    [Fact]
    public void CensusMergeAndClone_KeepTheCounts()
    {
        var a = new TraceCensus { MinLength = 2, Step = 0.1, MaxSteps = 50, MaxStepsGiven = true, AutoMaxSteps = 300 };
        a.Record(new[] { new Vec3d(0, 0, 0), new Vec3d(1, 0, 0), new Vec3d(2, 0, 0) }, true, TraceEnd.MeshBorder, TraceEnd.StepLimit);
        a.Record(new[] { new Vec3d(0, 0, 0), new Vec3d(0.5, 0, 0), new Vec3d(1, 0, 0) }, false, TraceEnd.MeshBorder, TraceEnd.MeshBorder);
        a.Record(new[] { new Vec3d(0, 0, 0) }, false, TraceEnd.NoStart, TraceEnd.NoStart);
        a.RecordArbitraryStart(2.0);
        var b = a.Clone();
        Assert.Equal(3, b.Traced); Assert.Equal(1, b.Accepted); Assert.Equal(2, b.Discarded);
        Assert.Equal(1, b.StepLimited); Assert.Equal(1, b.NoStart);
        Assert.Equal(1.0, b.LongestDiscarded, 12); Assert.Equal(2.0, b.LongestAccepted, 12);
        Assert.Equal(1, b.AcceptedEnds[(int)TraceEnd.StepLimit]); Assert.Equal(1, b.AcceptedEnds[(int)TraceEnd.MeshBorder]);
        Assert.Equal(2, b.DiscardedEnds[(int)TraceEnd.MeshBorder]); Assert.Equal(1, b.DiscardedEnds[(int)TraceEnd.NoStart]);
        Assert.Equal(1, b.ArbitraryStarts); Assert.Equal(2.0, b.WorstNormalAngle, 12);
        Assert.Equal(2.0, b.MinLength, 12); Assert.Equal(50, b.MaxSteps); Assert.True(b.MaxStepsGiven);
        b.Add(a);
        Assert.Equal(6, b.Traced); Assert.Equal(2, b.StepLimited);
        a.Reset();
        Assert.Equal(0, a.Traced); Assert.Equal(90.0, a.WorstNormalAngle, 12);
    }

    [Fact]
    public void Messages_FollowTheHouseStyle()
    {
        // every message: the family's name first, a number, and a fix that names the input to change
        var m = HalfCylinder();
        var curvature = PrincipalCurvature.Compute(m);
        var cases = new List<Advice>();
        var o1 = new EvenlySpacedNet.Options { Spacing = 2.0, Layout = NetLayout.WebBorder, WebFillGaps = false };
        EvenlySpacedNet.TraceField(m, curvature.D2, null, Middle(m), o1); cases.AddRange(Advice(o1.Census, "Family B", 2.0));
        var o2 = new EvenlySpacedNet.Options { Spacing = 1.0, StepSize = 0.05, MaxSteps = 3, Layout = NetLayout.WebBorder, WebFillGaps = false };
        EvenlySpacedNet.TraceField(m, curvature.D1, null, Middle(m), o2); cases.AddRange(Advice(o2.Census, "Family A", 1.0));
        var o3 = new GeodesicCurves.Options { StepSize = 0.1, MaxSteps = 10 };
        GeodesicCurves.Trace(m, new[] { Middle(m) }, new[] { new Vec3d(0, 0, 1) }, o3); cases.AddRange(Advice(o3.Census, "Geodesics", 0));
        Assert.Equal(4, cases.Count);
        foreach (var a in cases)
        {
            Assert.Matches(@"\d", a.Message);
            Assert.True(a.Message.Contains("Set MaxSteps") || a.Message.Contains("Lower Spacing") || a.Message.Contains("Give a direction"), a.Message);
            Assert.DoesNotContain("invalid", a.Message.ToLowerInvariant());
            Assert.DoesNotContain("error", a.Message.ToLowerInvariant());
            Assert.True(a.Message.StartsWith("Family") || a.Message.StartsWith("Geodesics") || a.Message.StartsWith("One seed"), a.Message);
        }
    }
}
