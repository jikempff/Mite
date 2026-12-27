using System;
using System.Collections.Generic;
using System.Linq;
using Mite.Core.Curvature;
using Mite.Core.Geometry;
using Mite.Core.Gridshells;
using Xunit;
using Xunit.Abstractions;

namespace Mite.Tests;

/// <summary>
/// The two phases of <see cref="AagWeb"/> (fair first, then a tenth of the
/// fairness): a phase that settles hands over to the next one, and more
/// iterations never give a worse web. Before, a solve that settled in the fair
/// phase ended there: the catenoid web's stars were 0.03° off with 16
/// iterations and 1.36° with 64.
/// </summary>
public class AagScheduleTests
{
    private readonly ITestOutputHelper _out;
    public AagScheduleTests(ITestOutputHelper output) => _out = output;

    private static (MeshData mesh, AsymptoticWeb.Result web) Web(string name, double p1, double p2, double p3, int res, double spacing)
    {
        var m = AnalyticShapes.Build(name, p1, p2, p3, res).ToTriangulated();
        return (m, AsymptoticWeb.Build(m, PrincipalCurvature.Compute(m, 2), -1, new AsymptoticWeb.Options { Spacing = spacing }));
    }

    private static double Apart(AagWeb.Result a, AagWeb.Result b) => a.Nodes.Zip(b.Nodes, (p, q) => (p - q).Length).Max();

    [Theory]
    [InlineData("catenoid", 1.0, 1.2, 0.0, 0.3)]
    [InlineData("crpc", 1.0 / 3.0, 1.2, 0.0, 0.3)]
    [InlineData("hyperboloid", 0.0, 0.0, 0.0, 0.0)]
    [InlineData("ruled", 0.0, 0.0, 0.0, 0.0)]
    [InlineData("annulus", 0.0, 0.0, 0.0, 0.0)]
    public void MoreIterations_GiveTheSameWeb(string name, double p1, double p2, double p3, double spacing)
    {
        var (m, w) = Web(name, p1, p2, p3, 48, spacing);
        var r16 = AagWeb.Optimize(m, w, new AagWeb.Options { Iterations = 16 });
        foreach (int it in new[] { 32, 64, 200 })
        {
            var r = AagWeb.Optimize(m, w, new AagWeb.Options { Iterations = it });
            _out.WriteLine($"{name} {it}: {r.Ending}, stars {r16.StarError:F4}° → {r.StarError:F4}°, geodesic {r16.GeodesicError:F4}° → {r.GeodesicError:F4}°, apart {Apart(r16, r) / w.Spacing:E1} spacings, cost {r.FinalCost:G6}");
            Assert.True(r.Settled);
            Assert.InRange(r.Iterations, 1, 24);
            Assert.InRange(r.FairIterations, 1, 8);
            Assert.True(r.FairIterations < r.Iterations, "the solve ended in the fair phase");
            Assert.InRange(Apart(r16, r), 0, 1e-3 * w.Spacing);
            Assert.InRange(r.StarError, 0, r16.StarError + 1e-3);
            Assert.InRange(r.GeodesicError, 0, r16.GeodesicError + 1e-3);
        }
    }

    [Fact]
    public void Catenoid_ManyIterations_KeepTheExactRotationalWeb()
    {
        // the rotational web of the catenoid r = cosh z is an AAG web already:
        // its nodes stay on the surface and on their N meridians
        var (m, w) = Web("catenoid", 1.0, 1.2, 0, 48, 0.3);
        var r = AagWeb.Optimize(m, w, new AagWeb.Options { Iterations = 64 });
        double off = r.Nodes.Max(p => Math.Abs(Math.Sqrt(p.X * p.X + p.Y * p.Y) - Math.Cosh(p.Z)) / Math.Cosh(p.Z)) / w.Spacing;
        double turned = 0;
        for (int i = 0; i < r.Nodes.Length; i++)
        {
            var p = r.Nodes[i]; var q = w.Nodes[i];
            turned = Math.Max(turned, Math.Abs(p.X * q.Y - p.Y * q.X) / Math.Sqrt(q.X * q.X + q.Y * q.Y) / w.Spacing);
        }
        _out.WriteLine($"stars {r.StarError:F4}°, geodesic {r.GeodesicError:F4}°, off the catenoid {off:F4} spacings, off the meridians {turned:F4} spacings, moved {r.MaxNodeMove / w.Spacing:F4}, {r.Ending}");
        Assert.InRange(r.StarError, 0, 0.05);       // 1.36° before
        Assert.InRange(r.GeodesicError, 0, 0.05);
        Assert.InRange(r.MaxNodeMove, 0, 0.1 * w.Spacing);   // 0.74 spacings before
        Assert.InRange(off, 0, 0.02);
        Assert.InRange(turned, 0, 0.02);
    }

    [Theory]
    [InlineData("saddle", 2.0, 1.0, 1.0, 0.15, true)]
    [InlineData("enneper", 1.2, 0.0, 0.0, 0.25, true)]
    [InlineData("enneper", 1.2, 0.0, 0.0, 0.25, false)]   // carries no node-to-node AAG web
    public void FromSixteenOn_MoreIterationsNeverRaiseTheCost(string name, double p1, double p2, double p3, double spacing, bool midpoint)
    {
        var (m, w) = Web(name, p1, p2, p3, 48, spacing);
        double last = double.MaxValue;
        var log = new List<string>();
        foreach (int it in new[] { 16, 17, 20, 32, 48 })
        {
            var r = AagWeb.Optimize(m, w, new AagWeb.Options { Iterations = it, Midpoint = midpoint });
            log.Add($"{it}: {r.FinalCost:G5} (geodesic {r.GeodesicError:F3}°)");
            Assert.True(r.FinalCost <= last * (1 + 1e-9), $"{name}: {string.Join(", ", log)}");
            Assert.True(r.Settled || r.Iterations == it);
            last = r.FinalCost;
        }
        _out.WriteLine($"{name}{(midpoint ? " tri-hex" : "")}: {string.Join(", ", log)}");
    }

    [Fact]
    public void ShortSolves_AndTheEnding()
    {
        var (m, w) = Web("catenoid", 1.0, 1.2, 0, 48, 0.3);
        var none = AagWeb.Optimize(m, w, new AagWeb.Options { Iterations = 0 });
        Assert.Equal(0, none.Iterations);
        Assert.False(none.Settled);
        var six = AagWeb.Optimize(m, w, new AagWeb.Options { Iterations = 6 });
        Assert.Equal(6, six.Iterations);
        Assert.Equal(3, six.FairIterations);
        Assert.Contains("not settled", six.Ending);
        // no fairness at all: one phase
        var bare = AagWeb.Optimize(m, w, new AagWeb.Options { Fairness = 0, Iterations = 12 });
        Assert.Equal(0, bare.FairIterations);
        var full = AagWeb.Optimize(m, w, new AagWeb.Options { Iterations = 64 });
        Assert.StartsWith("settled after", full.Ending);
    }
}
