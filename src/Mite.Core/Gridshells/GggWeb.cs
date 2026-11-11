// The global optimisation of a GGG web (Wang, Almaskin & Pottmann 2025 §2,
// eqs. 3–6, 8–11): every lath a discrete geodesic for one vertex normal.
//
// Discrete conditions at an interior vertex p with the six neighbours V−, V+
// (along the row), U−, U+ and W−, W+ (the two lath families between the rows),
// unit chord directions â (in) and b̂ (out) per family:
//   n  = (âV − b̂V) / |âV − b̂V|          the row's inner bisector, the vertex normal
//        (Sauer 1970: the principal normal of a discrete geodesic is the surface
//        normal; the paper's eq. 13),
//   n · (âU + b̂U) = 0,  n · (âU × b̂U) = 0   the U lath has the same principal
//        normal (the paper's E_n, n ⊥ the U tangent, and E_g, n in U's osculating
//        plane; for a straight U lath the pair reduces to n ⊥ U, which is all a
//        straight geodesic needs),
//   n · (âW × b̂W) = 0                     n in the W lath's osculating plane (E_g).
// Three dimensionless residuals per vertex (sines and cosines) on three
// coordinates, as in the paper's energy; the strip rows are held by a soft
// approximation term (eq. 10, λ_appro) and all three families get the second-
// difference fairness of eq. 8 (λ_fair). Levenberg–Marquardt on the sparse normal
// equations, the Jacobian by central differences on each residual's seven-node
// stencil. Boundary vertices (fewer than six neighbours) carry no geodesic
// condition, as in the paper (Fig. 3).
//
// Why the optimisation is needed although the propagation is exact: the
// closed-form row (WebPropagation.GggNextRow) satisfies the conditions at the
// row it leaves to round-off, but a perturbation δ of a row vertex tilts that
// vertex's bisector by δ / (h θ) (h the edge, θ the row's turning angle per
// edge) and the reflected U direction by twice that, so the next row inherits
// ≈ 2δ/θ: errors grow geometrically along the rows (measured 6.5× per row at
// θ = 0.22 rad, 20× at 0.3 rad with a steeper W plane), the discrete form of an
// ill-posed Cauchy problem — the same reason the paper optimises globally after
// every propagation step (§4: 10–20 iterations each) instead of trusting the
// rays. With the strip held and fairness on, the optimisation after every row
// keeps the web smooth and the conditions at 1e-6 … 1e-8 (sines), the exact
// lattices untouched (nothing to fix, nodes move ~1e-15 at fairness 0).
using System;
using System.Collections.Generic;
using System.Linq;
using Mite.Core.Geometry;
using Mite.Core.Numerics;

namespace Mite.Core.Gridshells;

/// <summary>Global optimisation of a propagated GGG web: every lath geodesic for one normal per vertex, strip held, fairness.</summary>
public static class GggWeb
{
    public sealed class Options
    {
        /// <summary>Levenberg–Marquardt iterations.</summary>
        public int Iterations { get; set; } = 16;
        /// <summary>Weight of the second differences along every lath (eq. 8), relative to the geodesic residuals (sines).</summary>
        public double Fairness { get; set; } = 0.01;
        /// <summary>Weight holding the first two rows at their drawn positions (eq. 10); 0 lets the strip move too.</summary>
        public double StripWeight { get; set; } = 1.0;
        /// <summary>Stop when the largest step falls below this fraction of the mean row edge.</summary>
        public double Tolerance { get; set; } = 1e-12;
        /// <summary>Largest node move per iteration, as a fraction of the mean row edge (the trust region that keeps Levenberg–Marquardt on the smooth branch of an ill-conditioned problem).</summary>
        public double StepCap { get; set; } = 0.25;
        /// <summary>Weight pulling the last row to <see cref="Guess"/> (its first-order prediction), relative to the geodesic residuals.</summary>
        public double GuessWeight { get; set; } = 0.0;
        /// <summary>Positions the last row is pulled to with <see cref="GuessWeight"/> (null = none).</summary>
        public Vec3d[]? Guess { get; set; }
        public Func<bool>? ShouldCancel { get; set; }
    }

    public sealed class Result
    {
        /// <summary>Largest geodesic residual before / after, as an angle (degrees, asin of the largest sine).</summary>
        public double InitialError { get; set; }
        public double Error { get; set; }
        /// <summary>Largest node displacement.</summary>
        public double Moved { get; set; }
        public int Iterations { get; set; }
        /// <summary>Sum of squares (all terms) after the last accepted step.</summary>
        public double Cost { get; set; }
    }

    /// <summary>
    /// Optimises the rows in place (the two first rows softly held, see
    /// <see cref="Options.StripWeight"/>). <paramref name="original"/> are the
    /// positions the strip is pulled to (null = the rows as given).
    /// </summary>
    public static Result Optimize(List<Vec3d[]> rows, Options? options = null, IReadOnlyList<Vec3d[]>? original = null)
    {
        options ??= new Options();
        var res = new Result();
        int K = rows.Count;
        if (K < 3) return res;
        int n = rows[0].Length;
        int N = K * n;
        int Id(int k, int j) => k * n + j;
        var x = new double[3 * N];
        for (int k = 0; k < K; k++) for (int j = 0; j < n; j++) { var p = rows[k][j]; x[3 * Id(k, j)] = p.X; x[3 * Id(k, j) + 1] = p.Y; x[3 * Id(k, j) + 2] = p.Z; }
        var x0 = (double[])x.Clone();
        var strip = new Vec3d[2 * n];
        for (int k = 0; k < 2; k++) for (int j = 0; j < n; j++) strip[k * n + j] = original != null && k < original.Count && j < original[k].Length ? original[k][j] : rows[k][j];
        double ell = 0;
        for (int k = 0; k < K; k++) for (int j = 0; j + 1 < n; j++) ell += (rows[k][j + 1] - rows[k][j]).Length;
        ell /= K * (n - 1);
        if (ell <= 0) return res;
        double wf = Math.Max(0, options.Fairness), ws = Math.Max(0, options.StripWeight);
        double wg = options.Guess != null && options.Guess.Length == n ? Math.Max(0, options.GuessWeight) : 0;
        var guess = options.Guess;

        Vec3d P(double[] xx, int i) => new Vec3d(xx[3 * i], xx[3 * i + 1], xx[3 * i + 2]);
        // the geodesic residuals of vertex (k, j): three numbers from its seven-node stencil
        bool Interior(int k, int j) => k >= 1 && k + 1 < K && j >= 1 && j + 1 < n;
        int[] Stencil(int k, int j) => new[] { Id(k, j), Id(k, j - 1), Id(k, j + 1), Id(k - 1, j), Id(k + 1, j), Id(k - 1, j + 1), Id(k + 1, j - 1) };
        bool Residuals(double[] xx, int[] st, double[] r)
        {
            var p = P(xx, st[0]);
            var aV = p - P(xx, st[1]); var bV = P(xx, st[2]) - p;
            var aU = p - P(xx, st[3]); var bU = P(xx, st[4]) - p;
            var aW = p - P(xx, st[5]); var bW = P(xx, st[6]) - p;
            double la = aV.Length, lb = bV.Length;
            if (la < 1e-300 || lb < 1e-300) return false;
            var bis = aV / la - bV / lb;
            double lbis = bis.Length;
            if (lbis < WebPropagation.StraightTolerance) return false;
            var nn = bis / lbis;
            double lau = aU.Length, lbu = bU.Length, law = aW.Length, lbw = bW.Length;
            if (lau < 1e-300 || lbu < 1e-300 || law < 1e-300 || lbw < 1e-300) return false;
            aU = aU / lau; bU = bU / lbu; aW = aW / law; bW = bW / lbw;
            r[0] = Vec3d.Dot(nn, aU + bU);
            r[1] = Vec3d.Dot(nn, Vec3d.Cross(aU, bU));
            r[2] = Vec3d.Dot(nn, Vec3d.Cross(aW, bW));
            return true;
        }
        double WorstSine(double[] xx)
        {
            double worst = 0; var r = new double[3];
            for (int k = 1; k + 1 < K; k++) for (int j = 1; j + 1 < n; j++)
                if (Residuals(xx, Stencil(k, j), r)) worst = Math.Max(worst, Math.Max(Math.Abs(r[0]), Math.Max(Math.Abs(r[1]), Math.Abs(r[2]))));
            return worst;
        }
        res.InitialError = Math.Asin(Math.Min(1, WorstSine(x))) * 180 / Math.PI;

        // fairness stencils: both neighbours along V, U, W
        var fair = new List<(int C, int A, int B)>();
        for (int k = 0; k < K; k++) for (int j = 0; j < n; j++)
        {
            if (j >= 1 && j + 1 < n) fair.Add((Id(k, j), Id(k, j - 1), Id(k, j + 1)));
            if (k >= 1 && k + 1 < K) fair.Add((Id(k, j), Id(k - 1, j), Id(k + 1, j)));
            if (k >= 1 && k + 1 < K && j >= 1 && j + 1 < n) fair.Add((Id(k, j), Id(k - 1, j + 1), Id(k + 1, j - 1)));
        }
        double Cost(double[] xx)
        {
            double c = 0; var r = new double[3];
            for (int k = 1; k + 1 < K; k++) for (int j = 1; j + 1 < n; j++)
                if (Residuals(xx, Stencil(k, j), r)) c += r[0] * r[0] + r[1] * r[1] + r[2] * r[2];
            if (wf > 0) foreach (var (cc, a, b) in fair) { var d = (P(xx, a) - 2 * P(xx, cc) + P(xx, b)) / ell; c += wf * wf * d.LengthSquared; }
            if (ws > 0) for (int i = 0; i < 2 * n; i++) { var d = (P(xx, i) - strip[i]) / ell; c += ws * ws * d.LengthSquared; }
            if (wg > 0) for (int j = 0; j < n; j++) { var d = (P(xx, Id(K - 1, j)) - guess![j]) / ell; c += wg * wg * d.LengthSquared; }
            return c;
        }

        double cost = Cost(x), lambda = 1e-4, h = 1e-6 * ell;
        var rp = new double[3]; var rm = new double[3]; var r0 = new double[3];
        int it;
        for (it = 0; it < Math.Max(0, options.Iterations); it++)
        {
            if (options.ShouldCancel?.Invoke() == true) break;
            var ne = new NormalEquations(3 * N);
            // geodesic residuals with their central-difference rows
            var terms = new (int Col, double Val)[3][];
            for (int k = 1; k + 1 < K; k++) for (int j = 1; j + 1 < n; j++)
            {
                var st = Stencil(k, j);
                if (!Residuals(x, st, r0)) continue;
                for (int q = 0; q < 3; q++) terms[q] = new (int, double)[21];
                for (int s = 0; s < 7; s++) for (int c = 0; c < 3; c++)
                {
                    int col = 3 * st[s] + c;
                    double save = x[col];
                    x[col] = save + h; Residuals(x, st, rp);
                    x[col] = save - h; Residuals(x, st, rm);
                    x[col] = save;
                    for (int q = 0; q < 3; q++) terms[q][3 * s + c] = (col, (rp[q] - rm[q]) / (2 * h));
                }
                for (int q = 0; q < 3; q++) ne.Row(1.0, r0[q], terms[q]);
            }
            if (wf > 0) foreach (var (cc, a, b) in fair)
            {
                var d = (P(x, a) - 2 * P(x, cc) + P(x, b)) / ell;
                for (int c = 0; c < 3; c++)
                    ne.Row(wf, c == 0 ? d.X : c == 1 ? d.Y : d.Z, (3 * a + c, 1 / ell), (3 * cc + c, -2 / ell), (3 * b + c, 1 / ell));
            }
            if (ws > 0) for (int i = 0; i < 2 * n; i++)
            {
                var d = (P(x, i) - strip[i]) / ell;
                for (int c = 0; c < 3; c++) ne.Row(ws, c == 0 ? d.X : c == 1 ? d.Y : d.Z, (3 * i + c, 1 / ell));
            }
            if (wg > 0) for (int j = 0; j < n; j++)
            {
                int i = Id(K - 1, j);
                var d = (P(x, i) - guess![j]) / ell;
                for (int c = 0; c < 3; c++) ne.Row(wg, c == 0 ? d.X : c == 1 ? d.Y : d.Z, (3 * i + c, 1 / ell));
            }
            bool accepted = false;
            double step = 0, cap = Math.Max(1e-6, options.StepCap) * ell;
            for (int attempt = 0; attempt < 10 && !accepted; attempt++)
            {
                var dx = ne.Solve(lambda);
                if (dx == null) { lambda *= 10; continue; }
                double longest = 0;
                for (int i = 0; i < N; i++) longest = Math.Max(longest, Math.Sqrt(dx[3 * i] * dx[3 * i] + dx[3 * i + 1] * dx[3 * i + 1] + dx[3 * i + 2] * dx[3 * i + 2]));
                if (longest > cap) { double f = cap / longest; for (int i = 0; i < dx.Length; i++) dx[i] *= f; }
                var xn = new double[x.Length];
                for (int i = 0; i < x.Length; i++) xn[i] = x[i] + dx[i];
                double cn = Cost(xn);
                if (cn < cost)
                {
                    accepted = true; cost = cn; lambda = Math.Max(lambda / 4, 1e-15);
                    step = dx.Max(v => Math.Abs(v));
                    Array.Copy(xn, x, x.Length);
                }
                else lambda *= 10;
            }
            if (!accepted) break;
            if (step < options.Tolerance * ell || cost < 1e-30) { it++; break; }
        }
        res.Iterations = it;
        res.Cost = cost;
        double moved = 0;
        for (int k = 0; k < K; k++) for (int j = 0; j < n; j++)
        {
            var p = P(x, Id(k, j));
            moved = Math.Max(moved, (p - rows[k][j]).Length);
            rows[k][j] = p;
        }
        res.Moved = moved;
        res.Error = Math.Asin(Math.Min(1, WorstSine(x))) * 180 / Math.PI;
        return res;
    }

    /// <summary>Largest geodesic residual of the web as an angle (degrees): the three conditions of the class remarks at every interior vertex.</summary>
    public static double ErrorDegrees(IReadOnlyList<Vec3d[]> rows) => RowErrorDegrees(rows, -1);

    /// <summary>As <see cref="ErrorDegrees"/>, for the interior vertices of row <paramref name="row"/> only (−1 = every row).</summary>
    public static double RowErrorDegrees(IReadOnlyList<Vec3d[]> rows, int row)
    {
        int K = rows.Count;
        if (K < 3) return 0;
        int n = rows[0].Length;
        double worst = 0;
        for (int k = 1; k + 1 < K; k++) for (int j = 1; j + 1 < n; j++)
        {
            if (row >= 0 && k != row) continue;
            var p = rows[k][j];
            var aV = p - rows[k][j - 1]; var bV = rows[k][j + 1] - p;
            if (aV.Length < 1e-300 || bV.Length < 1e-300) continue;
            var bis = aV.Normalized() - bV.Normalized();
            if (bis.Length < WebPropagation.StraightTolerance) continue;
            var nn = bis.Normalized();
            var aU = (p - rows[k - 1][j]).Normalized(); var bU = (rows[k + 1][j] - p).Normalized();
            var aW = (p - rows[k - 1][j + 1]).Normalized(); var bW = (rows[k + 1][j - 1] - p).Normalized();
            worst = Math.Max(worst, Math.Abs(Vec3d.Dot(nn, aU + bU)));
            worst = Math.Max(worst, Math.Abs(Vec3d.Dot(nn, Vec3d.Cross(aU, bU))));
            worst = Math.Max(worst, Math.Abs(Vec3d.Dot(nn, Vec3d.Cross(aW, bW))));
        }
        return Math.Asin(Math.Min(1, worst)) * 180 / Math.PI;
    }
}
