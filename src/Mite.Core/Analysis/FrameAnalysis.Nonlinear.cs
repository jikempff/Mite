using System;
using System.Collections.Generic;
using System.Linq;
using Mite.Core.Fabrication;
using Mite.Core.Geometry;
using Mite.Core.Numerics;

namespace Mite.Core.Analysis;

/// <summary>
/// Geometrically nonlinear path following of the frame of
/// <see cref="FrameAnalysis"/> (2026-11-10): the equilibrium path λ(u) of the
/// net under λ × the applied loads, traced through limit points by the
/// arc-length method, with the first linear buckling mode as a geometric
/// imperfection — the check of the linear buckling factor's trustworthiness
/// that the roadmap's priority 2 asked for (imperfection sensitivity: does the
/// imperfect net reach λ₁, or does it fold at a limit point below it?).
///
/// Element: the co-rotational Euler–Bernoulli beam of Crisfield 1990 (A
/// consistent co-rotational formulation for non-linear three-dimensional
/// beam-elements, CMAME 81, 131–150) in the form of Battini &amp; Pacoste
/// 2002 (Co-rotational beam elements with warping effects in instability
/// problems, CMAME 191, 1755–1789; transcribed through Possidente 2021 §2.3,
/// which keeps their frame and local variables). Every node carries a position
/// and a rotation matrix (one per lath at a non-rigid joint); for an element
/// with beam ends p_A, p_B (the nodes plus their rigid arms a_i = R_i r_i) the
/// co-rotated frame is r₁ = (p_B − p_A)/l_n, q = ½(q_A + q_B) with q_i = R_i R₀ ê₂,
/// r₃ = r₁ × q / |r₁ × q|, r₂ = r₃ × r₁; the local variables are the
/// elongation ū = l_n − l₀ and the two local rotation vectors
/// θ̄_i = log(R_rᵀ R_i R₀), small whatever the global motion. The local
/// element is the linear beam in those seven variables (EA/l₀ ū², GJ/l₀
/// (θ̄_xB − θ̄_xA)², EI/l₀ [4 2; 2 4] on each pair of end rotations), so the
/// internal forces are f = Bᵀ f̄ with B = ∂d̄/∂d — the exact variation of the
/// local variables with the global displacements and spins (δp_i = δx_i +
/// δw_i × a_i; δū = r₁·(δp_B − δp_A); the spin of the co-rotated frame in its
/// own axes ω₃ = r₂·Δδp/l_n, ω₂ = −r₃·Δδp/l_n, ω₁ = (r₃·δq + q₁ ω₂)/q₂ with
/// q₁ = q·r₁, q₂ = q·r₂; δθ̄_i = T⁻¹(θ̄_i) (R_rᵀ δw_i − ω), T⁻¹(θ) = I − ½θ̂ +
/// (1 − (θ/2) cot(θ/2))/θ² θ̂²). The residual is therefore the exact gradient
/// of the strain energy; the tangent K_T = ∂f/∂d is taken by central
/// differences of each element's force vector (24 evaluations of a closed-form
/// function per element, symmetrised: Crisfield 1991 vol. 1 §7.3, the
/// symmetric tangent of a conservative system at equilibrium), which avoids
/// transcribing the lengthy consistent K_h terms and keeps the Newton
/// iteration quadratic. Non-rigid joints are rotational springs on the
/// relative rotation log(R_iᵀ R_j) in the joint's own frame (the in-plane axes
/// locked, the normal at the joint stiffness); loads are conservative, acting
/// at the beam ends through the rotated arms.
///
/// Path: Crisfield 1981 (A fast incremental/iterative solution procedure that
/// handles "snap-through", Computers &amp; Structures 13, 55–62; 1991 vol. 1
/// ch. 9), the cylindrical constraint ‖Δu‖ = Δl on the displacements alone
/// (ψ = 0 — Crisfield's and Ramm's finding that the load term adds nothing,
/// Fafard &amp; Massicotte 1993, Computers &amp; Structures 46, 603–615, eqs. 32–36):
/// predictor Δλ = ±Δl/‖K_T⁻¹ q‖ with the sign of the previous increment's
/// projection on the tangent solution (Fafard eq. 35), corrector δu = δu_r +
/// δλ δu_t with δλ from a₁δλ² + a₂δλ + a₃ = 0 (a₁ = δu_tᵀδu_t, a₂ = 2(Δu +
/// δu_r)ᵀδu_t, a₃ = (Δu + δu_r)ᵀ(Δu + δu_r) − Δl²), the root that keeps the
/// increment closest to its previous direction; a negative discriminant or a
/// stalled iteration halves Δl; the length adapts as Δl √(I_desired/I)
/// (Ramm 1981, Crisfield 1991 §9.5.1). Rotations enter the constraint scaled
/// by the mean element length. The first increment is load-controlled
/// (InitialLoadFactor) and sets Δl. A limit point is where Δλ changes sign
/// along the path: it is bracketed, crossed twice more with a quarter of the
/// arc, and placed at the maximum of the cubic Hermite through the two
/// bracketing states with the path slopes dλ/ds = ±1/‖K⁻¹q‖ (the predictor's
/// solve gives them for free; a parabola through three states is the
/// fallback). The path ends at the limit point (unless asked to go on through
/// the snap), at MaxLoadFactor (reached exactly by a final load-controlled
/// step), at the displacement cap or after MaxSteps; the negative pivots of
/// the last tangent say whether a bifurcation was passed on the way.
///
/// Checked (<c>NonlinearPathTests</c>): the cantilever elastica under a dead
/// tip load against the exact ψ″ = −α cos ψ (Frisch-Fay 1962; McComb 1985,
/// NASA TM 86442: α = 3.405 at a 60° tip slope) to 3e-7 … 2e-5 with 8
/// elements; the snap-through of a shallow two-bar frame (clamped feet,
/// hinged crown) against the extensible elastica of its bars (Reissner's rod
/// shot on the pin force): the limit load to 1.3e-5 with 4 elements per bar,
/// the path on through the valley to the inverted shape; Timoshenko's
/// amplification a/(1 − P/P_cr) of a column's first-mode imperfection
/// (Timoshenko &amp; Gere 1961 §1.11) against the linear buckling factor of the
/// same model; a fixed shallow arch's knock-down by its antisymmetric mode
/// following Koiter's two-thirds law.
/// </summary>
public static partial class FrameAnalysis
{
    /// <summary>How the nonlinear path ended.</summary>
    public enum PathEnd
    {
        /// <summary>A limit point: the load factor stopped rising along the path.</summary>
        LimitPoint = 0,
        /// <summary>The path reached <see cref="PathOptions.MaxLoadFactor"/> without a limit point.</summary>
        LoadReached = 1,
        /// <summary>The displacement cap was reached.</summary>
        DisplacementReached = 2,
        /// <summary>The step budget was spent.</summary>
        StepLimit = 3,
        /// <summary>The iteration stopped converging even with the smallest step.</summary>
        Diverged = 4,
    }

    /// <summary>Settings of the geometrically nonlinear path.</summary>
    public sealed class PathOptions
    {
        /// <summary>
        /// Amplitude of the geometric imperfection, model units: the first
        /// linear buckling mode, scaled so its largest node offset is this,
        /// is added to the geometry before the path is traced (stress-free).
        /// 0 = the perfect geometry.
        /// </summary>
        public double Imperfection { get; set; } = 0.0;

        /// <summary>
        /// Load factor at which the path ends if no limit point comes first.
        /// 0 = automatic: 1.2 × the first linear buckling factor, or 2 when
        /// the linear solve finds no buckling.
        /// </summary>
        public double MaxLoadFactor { get; set; } = 0.0;

        /// <summary>Load factor of the first (load-controlled) increment, which sets the arc length. 0 = MaxLoadFactor / 20.</summary>
        public double InitialLoadFactor { get; set; } = 0.0;

        /// <summary>Largest node displacement from the (imperfect) start at which the path ends. 0 = a quarter of the net's bounding diagonal.</summary>
        public double MaxDisplacement { get; set; } = 0.0;

        /// <summary>Most increments.</summary>
        public int MaxSteps { get; set; } = 200;

        /// <summary>Relative residual (‖f_int − λ q‖ / ‖λ q‖, moments scaled by the mean element length) at which an increment is converged.</summary>
        public double Tolerance { get; set; } = 1e-6;

        /// <summary>Newton iterations per increment before the arc length is halved.</summary>
        public int MaxIterations { get; set; } = 20;

        /// <summary>Iterations the step adaptation aims at (Ramm's I_d).</summary>
        public int DesiredIterations { get; set; } = 4;

        /// <summary>True (default): the path ends at the first limit point. False: it goes on through the snap until another end condition.</summary>
        public bool StopAtLimit { get; set; } = true;

        /// <summary>Progress reports.</summary>
        public ProgressHandler? Progress { get; set; }
    }

    /// <summary>The traced equilibrium path and its end state.</summary>
    public sealed class PathResult
    {
        /// <summary>The linear analysis of the same model (its buckling factor and mode are the path's reference).</summary>
        public Result Linear;
        /// <summary>Node positions the path starts from: the frame's nodes plus the imperfection.</summary>
        public Vec3d[] StartNodes = Array.Empty<Vec3d>();
        /// <summary>The imperfection amplitude actually applied (0 when no mode was available).</summary>
        public double Imperfection;
        /// <summary>First linear buckling factor, NaN when none.</summary>
        public double LinearFactor = double.NaN;
        /// <summary>Load factor of every converged state, the start (0) included.</summary>
        public double[] LoadFactors = Array.Empty<double>();
        /// <summary>Largest node displacement from the start, per state.</summary>
        public double[] MaxDisplacements = Array.Empty<double>();
        /// <summary>Peak element utilization (the same measure as the linear solve), per state.</summary>
        public double[] Utilizations = Array.Empty<double>();
        /// <summary>Strain energy, per state.</summary>
        public double[] StrainEnergies = Array.Empty<double>();
        /// <summary>True when the load factor stopped rising along the path.</summary>
        public bool LimitFound;
        /// <summary>The limit load factor (the parabola's vertex through the three states around it), NaN when none.</summary>
        public double LimitFactor = double.NaN;
        /// <summary>The largest node displacement at the limit point (interpolated), NaN when none.</summary>
        public double LimitDisplacement = double.NaN;
        /// <summary>Index into the state arrays of the converged state with the highest load factor.</summary>
        public int PeakStep;
        /// <summary>Why the path ended.</summary>
        public PathEnd End;
        /// <summary>Node positions of the last state.</summary>
        public Vec3d[] Nodes = Array.Empty<Vec3d>();
        /// <summary>Displacements of the last state from the start nodes.</summary>
        public Vec3d[] Displacements = Array.Empty<Vec3d>();
        /// <summary>Node positions of the state with the highest load factor.</summary>
        public Vec3d[] PeakNodes = Array.Empty<Vec3d>();
        /// <summary>Load factor of the last state.</summary>
        public double FinalFactor;
        /// <summary>Utilization per element in the last state.</summary>
        public double[] ElementUtilization = Array.Empty<double>();
        /// <summary>Axial force per element in the last state (tension positive).</summary>
        public double[] ElementAxial = Array.Empty<double>();
        /// <summary>Converged increments.</summary>
        public int Steps;
        /// <summary>Newton iterations in all, failed attempts included.</summary>
        public int Iterations;
        /// <summary>Arc-length halvings.</summary>
        public int Cutbacks;
        /// <summary>Negative pivots of the tangent at the last state (0 = stable).</summary>
        public int NegativePivots;
        /// <summary>The load factor at which the peak utilization first reaches 1 along the path (interpolated between states), NaN when it never does.</summary>
        public double UtilizationFactor = double.NaN;
        /// <summary>LimitFactor / LinearFactor: the knock-down of the linear buckling factor by the imperfection and the nonlinearity, NaN without both.</summary>
        public double Knockdown => LimitFound && LinearFactor > 0 ? LimitFactor / LinearFactor : double.NaN;
        /// <summary>A note on anything that had to be decided (no mode for the imperfection, …).</summary>
        public string Note = "";

        public PathResult(Result linear) { Linear = linear; }
    }

    /// <summary>
    /// The linear analysis of <see cref="Compute(MeshData, IReadOnlyList{Vec3d[]}, IReadOnlyList{Vec3d}?, IReadOnlyList{Vec3d}?, IReadOnlyList{LathProfile}, Vec3d, Options?)"/>
    /// followed by the geometrically nonlinear path of the same frame (see
    /// the class remarks). With <see cref="PathOptions.Imperfection"/> &gt; 0
    /// at least one buckling mode is computed to shape the imperfection.
    /// </summary>
    public static PathResult TracePath(
        MeshData mesh,
        IReadOnlyList<Vec3d[]> laths,
        IReadOnlyList<Vec3d>? joints,
        IReadOnlyList<Vec3d>? supports,
        IReadOnlyList<LathProfile> profiles,
        Vec3d loadPerUnitLength,
        Options? options = null,
        PathOptions? path = null)
    {
        options ??= new Options();
        path ??= new PathOptions();
        var linOpt = CloneOptions(options);
        if (path.Imperfection > 0 && linOpt.BucklingModes < 1) linOpt.BucklingModes = 1;
        var scope = new ProgressScope(options.Progress ?? path.Progress, "linear", 0.0, path.Imperfection > 0 && options.BucklingModes < 1 ? 0.4 : 0.2);
        linOpt.Progress = scope.Active ? (f, s) => scope.Report(f) : null;
        var linear = Compute(mesh, laths, joints, supports, profiles, loadPerUnitLength, linOpt, out var model);
        var pathScope = new ProgressScope(options.Progress ?? path.Progress, "path", scope.Active ? 0.4 : 0.2, 1.0);
        return Trace(model, linear, path, pathScope);
    }

    /// <summary>The same with one profile for every lath.</summary>
    public static PathResult TracePath(
        MeshData mesh,
        IReadOnlyList<Vec3d[]> laths,
        IReadOnlyList<Vec3d>? joints,
        IReadOnlyList<Vec3d>? supports,
        LathProfile profile,
        Vec3d loadPerUnitLength,
        Options? options = null,
        PathOptions? path = null)
    {
        var same = new LathProfile[laths.Count];
        for (int i = 0; i < same.Length; i++) same[i] = profile;
        return TracePath(mesh, laths, joints, supports, same, loadPerUnitLength, options, path);
    }

    private static Options CloneOptions(Options o) => new Options
    {
        E = o.E, G = o.G, AllowableStress = o.AllowableStress, SnapTolerance = o.SnapTolerance,
        CoupleEndsOnLaths = o.CoupleEndsOnLaths, Support = o.Support, JointRotationalStiffness = o.JointRotationalStiffness,
        Density = o.Density, Gravity = o.Gravity, AreaLoad = o.AreaLoad, LoadedArea = o.LoadedArea, PointLoads = o.PointLoads,
        AxisOffsets = o.AxisOffsets, BucklingModes = o.BucklingModes, BucklingTolerance = o.BucklingTolerance,
        LateralTorsional = o.LateralTorsional, Progress = o.Progress,
    };

    // ---- Rotations ---------------------------------------------------------

    /// <summary>A rotation matrix (rows r0, r1, r2) with the few operations the co-rotational element needs.</summary>
    internal readonly struct Rot
    {
        public readonly double M00, M01, M02, M10, M11, M12, M20, M21, M22;
        public Rot(double m00, double m01, double m02, double m10, double m11, double m12, double m20, double m21, double m22)
        { M00 = m00; M01 = m01; M02 = m02; M10 = m10; M11 = m11; M12 = m12; M20 = m20; M21 = m21; M22 = m22; }
        public static Rot Identity => new(1, 0, 0, 0, 1, 0, 0, 0, 1);
        public static Rot FromColumns(Vec3d c0, Vec3d c1, Vec3d c2) => new(c0.X, c1.X, c2.X, c0.Y, c1.Y, c2.Y, c0.Z, c1.Z, c2.Z);
        public Vec3d Apply(Vec3d v) => new(M00 * v.X + M01 * v.Y + M02 * v.Z, M10 * v.X + M11 * v.Y + M12 * v.Z, M20 * v.X + M21 * v.Y + M22 * v.Z);
        public Vec3d ApplyT(Vec3d v) => new(M00 * v.X + M10 * v.Y + M20 * v.Z, M01 * v.X + M11 * v.Y + M21 * v.Z, M02 * v.X + M12 * v.Y + M22 * v.Z);
        public Rot Mul(Rot b) => new(
            M00 * b.M00 + M01 * b.M10 + M02 * b.M20, M00 * b.M01 + M01 * b.M11 + M02 * b.M21, M00 * b.M02 + M01 * b.M12 + M02 * b.M22,
            M10 * b.M00 + M11 * b.M10 + M12 * b.M20, M10 * b.M01 + M11 * b.M11 + M12 * b.M21, M10 * b.M02 + M11 * b.M12 + M12 * b.M22,
            M20 * b.M00 + M21 * b.M10 + M22 * b.M20, M20 * b.M01 + M21 * b.M11 + M22 * b.M21, M20 * b.M02 + M21 * b.M12 + M22 * b.M22);
        /// <summary>thisᵀ b.</summary>
        public Rot TMul(Rot b) => new(
            M00 * b.M00 + M10 * b.M10 + M20 * b.M20, M00 * b.M01 + M10 * b.M11 + M20 * b.M21, M00 * b.M02 + M10 * b.M12 + M20 * b.M22,
            M01 * b.M00 + M11 * b.M10 + M21 * b.M20, M01 * b.M01 + M11 * b.M11 + M21 * b.M21, M01 * b.M02 + M11 * b.M12 + M21 * b.M22,
            M02 * b.M00 + M12 * b.M10 + M22 * b.M20, M02 * b.M01 + M12 * b.M11 + M22 * b.M21, M02 * b.M02 + M12 * b.M12 + M22 * b.M22);

        /// <summary>exp(θ̂) by Rodrigues' formula (series below 1e-4).</summary>
        public static Rot Exp(Vec3d t)
        {
            double a2 = t.LengthSquared;
            double s, c; // sin θ/θ, (1 − cos θ)/θ²
            if (a2 < 1e-8) { s = 1 - a2 / 6 + a2 * a2 / 120; c = 0.5 - a2 / 24 + a2 * a2 / 720; }
            else { double a = Math.Sqrt(a2); s = Math.Sin(a) / a; c = (1 - Math.Cos(a)) / a2; }
            double x = t.X, y = t.Y, z = t.Z;
            return new Rot(
                1 - c * (y * y + z * z), -s * z + c * x * y, s * y + c * x * z,
                s * z + c * x * y, 1 - c * (x * x + z * z), -s * x + c * y * z,
                -s * y + c * x * z, s * x + c * y * z, 1 - c * (x * x + y * y));
        }

        /// <summary>The rotation vector of this rotation (angle below π).</summary>
        public Vec3d Log()
        {
            double cs = 0.5 * (M00 + M11 + M22 - 1);
            cs = Math.Max(-1.0, Math.Min(1.0, cs));
            var w = new Vec3d(M21 - M12, M02 - M20, M10 - M01); // 2 sin θ · axis
            double sn = 0.5 * w.Length;
            double ang = Math.Atan2(sn, cs);
            if (ang < 1e-6) return 0.5 * (1 + ang * ang / 6) * w;
            if (ang > Math.PI - 1e-3)
            {
                // axis from the symmetric part (sin θ too small to read it from w)
                double xx = Math.Sqrt(Math.Max(0, (M00 + 1) * 0.5)), yy = Math.Sqrt(Math.Max(0, (M11 + 1) * 0.5)), zz = Math.Sqrt(Math.Max(0, (M22 + 1) * 0.5));
                if (w.X < 0) xx = -xx; if (w.Y < 0) yy = -yy; if (w.Z < 0) zz = -zz;
                var ax = new Vec3d(xx, yy, zz);
                if (ax.LengthSquared < 1e-30) return Vec3d.Zero;
                return ang * ax.Normalized();
            }
            return (0.5 * ang / sn) * w;
        }

        /// <summary>Apply a spatial spin: exp(δŵ) · this.</summary>
        public Rot Spin(Vec3d dw) => Exp(dw).Mul(this);
    }

    /// <summary>T⁻¹(θ) δw: the change of the rotation vector θ for the spatial spin δw of exp(θ̂).</summary>
    internal static Vec3d TangentInverse(Vec3d theta, Vec3d dw)
    {
        double a2 = theta.LengthSquared;
        double c; // (1 − (θ/2) cot(θ/2)) / θ²
        if (a2 < 1e-8) c = 1.0 / 12 + a2 / 720;
        else { double a = Math.Sqrt(a2); c = (1 - 0.5 * a / Math.Tan(0.5 * a)) / a2; }
        var tx = Vec3d.Cross(theta, dw);
        return dw - 0.5 * tx + c * Vec3d.Cross(theta, tx);
    }

    /// <summary>T⁻¹(θ)ᵀ m: the generalized spin force of the moment m conjugate to the rotation vector.</summary>
    internal static Vec3d TangentInverseT(Vec3d theta, Vec3d m)
    {
        double a2 = theta.LengthSquared;
        double c;
        if (a2 < 1e-8) c = 1.0 / 12 + a2 / 720;
        else { double a = Math.Sqrt(a2); c = (1 - 0.5 * a / Math.Tan(0.5 * a)) / a2; }
        // (I − ½θ̂ + c θ̂²)ᵀ = I + ½θ̂ + c θ̂²
        var tm = Vec3d.Cross(theta, m);
        return m + 0.5 * tm + c * Vec3d.Cross(theta, tm);
    }

    // ---- The co-rotational element ------------------------------------------

    /// <summary>Per-element constants of the nonlinear model.</summary>
    private sealed class CoElem
    {
        public int A, B, BlockA, BlockB, Curve;
        public Vec3d ArmA, ArmB;     // rigid arms in the reference (material) frame of their blocks
        public Rot R0;               // initial element frame (columns ex, ey, ez) of the start geometry
        public Vec3d Ey0;            // R0 ê₂
        public double L0, EA, GJ, EIy, EIz, IpOverA;
        public Vec3d EndLoad;        // lumped load at each end per unit load factor
    }

    /// <summary>
    /// Internal forces of one element at the given end states, as 12 global
    /// generalized forces (f_A, m_A, f_B, m_B) conjugate to (δx_A, δw_A,
    /// δx_B, δw_B); minus λ × the end loads through the rotated arms. Also the
    /// local forces (N, M_x, M_yA, M_yB, M_zA, M_zB) and the strain energy.
    /// </summary>
    private static void ElementForces(CoElem el, Vec3d xA, Rot RA, Vec3d xB, Rot RB, double lambda, double[] g, double[] local, out double energy)
    {
        Vec3d aA = RA.Apply(el.ArmA), aB = RB.Apply(el.ArmB);
        Vec3d pA = xA + aA, pB = xB + aB;
        Vec3d d = pB - pA;
        double ln = d.Length;
        Vec3d r1 = d / ln;
        Vec3d qA = RA.Apply(el.Ey0), qB = RB.Apply(el.Ey0);
        Vec3d q = 0.5 * (qA + qB);
        Vec3d r3 = Vec3d.Cross(r1, q);
        r3 = r3 / r3.Length;
        Vec3d r2 = Vec3d.Cross(r3, r1);
        var Rr = Rot.FromColumns(r1, r2, r3);
        double ubar = ln - el.L0;
        Vec3d thA = Rr.TMul(RA.Mul(el.R0)).Log();
        Vec3d thB = Rr.TMul(RB.Mul(el.R0)).Log();

        // Local forces conjugate to (ū, θ̄_A, θ̄_B). The local element is the
        // linear beam with the shallow-arch membrane strain (Crisfield 1991
        // vol. 1 §7.1, the "local" von Kármán terms) and the Wagner term of the
        // twist (Battini & Pacoste 2002 eq. 2.38 in Possidente's numbering,
        // ½ r² φ′²): the mean axial strain ε = ū/l₀ + (1/2l₀) ∫ (v′² + w′²) dx
        // + (I_p/2A l₀) ∫ φ′² dx with the cubic Hermite v, w through the end
        // rotations (∫ v′² dx = l₀ (2/15 θ_A² − 1/15 θ_A θ_B + 2/15 θ_B²)) and the
        // linear twist, so that an element in compression stiffens against its
        // own bending and twist — without it a buckling half-wave spanned by few
        // elements is resolved only O(h²) from above. N = EA ε is the axial force.
        double k = 1.0 / el.L0;
        double dtx = thB.X - thA.X;
        double bendY = (2.0 / 15) * thA.Y * thA.Y - (1.0 / 15) * thA.Y * thB.Y + (2.0 / 15) * thB.Y * thB.Y;
        double bendZ = (2.0 / 15) * thA.Z * thA.Z - (1.0 / 15) * thA.Z * thB.Z + (2.0 / 15) * thB.Z * thB.Z;
        double eps = ubar * k + 0.5 * (bendY + bendZ) + 0.5 * el.IpOverA * dtx * dtx * k * k;
        double N = el.EA * eps;
        double Mx = el.GJ * k * dtx;
        double wagner = N * el.IpOverA * dtx * k; // ∂U_m/∂θ̄_xB
        var fA = new Vec3d(-Mx - wagner,
            el.EIy * k * (4 * thA.Y + 2 * thB.Y) + N * el.L0 * ((2.0 / 15) * thA.Y - (1.0 / 30) * thB.Y),
            el.EIz * k * (4 * thA.Z + 2 * thB.Z) + N * el.L0 * ((2.0 / 15) * thA.Z - (1.0 / 30) * thB.Z));
        var fB = new Vec3d(Mx + wagner,
            el.EIy * k * (2 * thA.Y + 4 * thB.Y) + N * el.L0 * ((2.0 / 15) * thB.Y - (1.0 / 30) * thA.Y),
            el.EIz * k * (2 * thA.Z + 4 * thB.Z) + N * el.L0 * ((2.0 / 15) * thB.Z - (1.0 / 30) * thA.Z));
        energy = 0.5 * N * el.L0 * eps
            + 0.5 * el.EIy * k * (4 * thA.Y * thA.Y + 4 * thA.Y * thB.Y + 4 * thB.Y * thB.Y)
            + 0.5 * el.EIz * k * (4 * thA.Z * thA.Z + 4 * thA.Z * thB.Z + 4 * thB.Z * thB.Z)
            + 0.5 * el.GJ * k * dtx * dtx;
        // section moments for the stress check: the bending part alone (the N terms are the membrane work of the bending shape)
        local[0] = N; local[1] = Mx;
        local[2] = el.EIy * k * (4 * thA.Y + 2 * thB.Y); local[3] = el.EIy * k * (2 * thA.Y + 4 * thB.Y);
        local[4] = el.EIz * k * (4 * thA.Z + 2 * thB.Z); local[5] = el.EIz * k * (2 * thA.Z + 4 * thB.Z);

        // f = Bᵀ f̄: apply the exact variation of (ū, θ̄_A, θ̄_B) to each unit global variation
        double q1 = Vec3d.Dot(q, r1), q2 = Vec3d.Dot(q, r2);
        Vec3d qAr3 = Vec3d.Cross(qA, r3), qBr3 = Vec3d.Cross(qB, r3);
        for (int j = 0; j < 12; j++)
        {
            Vec3d dxA = Vec3d.Zero, dwA = Vec3d.Zero, dxB = Vec3d.Zero, dwB = Vec3d.Zero;
            var unit = j % 3 == 0 ? new Vec3d(1, 0, 0) : j % 3 == 1 ? new Vec3d(0, 1, 0) : new Vec3d(0, 0, 1);
            switch (j / 3) { case 0: dxA = unit; break; case 1: dwA = unit; break; case 2: dxB = unit; break; default: dwB = unit; break; }
            Vec3d dpA = dxA + Vec3d.Cross(dwA, aA), dpB = dxB + Vec3d.Cross(dwB, aB);
            Vec3d dd = dpB - dpA;
            double du = Vec3d.Dot(r1, dd);
            double w3 = Vec3d.Dot(r2, dd) / ln, w2 = -Vec3d.Dot(r3, dd) / ln;
            double w1 = (0.5 * (Vec3d.Dot(dwA, qAr3) + Vec3d.Dot(dwB, qBr3)) + q1 * w2) / q2;
            var omega = new Vec3d(w1, w2, w3);
            Vec3d dthA = TangentInverse(thA, Rr.ApplyT(dwA) - omega);
            Vec3d dthB = TangentInverse(thB, Rr.ApplyT(dwB) - omega);
            g[j] = N * du + Vec3d.Dot(fA, dthA) + Vec3d.Dot(fB, dthB);
        }
        if (lambda != 0 && el.EndLoad != Vec3d.Zero)
        {
            Vec3d f = lambda * el.EndLoad;
            Vec3d mA = Vec3d.Cross(aA, f), mB = Vec3d.Cross(aB, f);
            g[0] -= f.X; g[1] -= f.Y; g[2] -= f.Z; g[3] -= mA.X; g[4] -= mA.Y; g[5] -= mA.Z;
            g[6] -= f.X; g[7] -= f.Y; g[8] -= f.Z; g[9] -= mB.X; g[10] -= mB.Y; g[11] -= mB.Z;
        }
    }

    /// <summary>Test hook: the element forces of a straight element from pA to pB (reference), with the y axis ey, at the given end states.</summary>
    internal static double[] DebugElementForces(Vec3d pA, Vec3d pB, Vec3d ey, double EA, double GJ, double EIy, double EIz, Vec3d xA, Vec3d wA, Vec3d xB, Vec3d wB, out double[] local)
    {
        Vec3d ex = (pB - pA).Normalized();
        ey = (ey - Vec3d.Dot(ey, ex) * ex).Normalized();
        var el = new CoElem { ArmA = Vec3d.Zero, ArmB = Vec3d.Zero, R0 = Rot.FromColumns(ex, ey, Vec3d.Cross(ex, ey)), Ey0 = ey, L0 = (pB - pA).Length, EA = EA, GJ = GJ, EIy = EIy, EIz = EIz, IpOverA = (EIy + EIz) / EA };
        var g = new double[12]; local = new double[6];
        ElementForces(el, xA, Rot.Exp(wA), xB, Rot.Exp(wB), 0.0, g, local, out _);
        return g;
    }

    /// <summary>Generalized forces of a joint spring on the spins of its two blocks (−m on i, +m on j) and its energy.</summary>
    private static void SpringForces((int Bi, int Bj, Vec3d T1, Vec3d T2, Vec3d N, double KLock, double Kn) s, Rot Ri, Rot Rj, double[] g, out double energy)
    {
        Vec3d th = Ri.TMul(Rj).Log();
        Vec3d mloc = s.KLock * (Vec3d.Dot(th, s.T1) * s.T1 + Vec3d.Dot(th, s.T2) * s.T2) + s.Kn * Vec3d.Dot(th, s.N) * s.N;
        energy = 0.5 * Vec3d.Dot(th, mloc);
        Vec3d m = Ri.Apply(TangentInverseT(th, mloc));
        g[0] = -m.X; g[1] = -m.Y; g[2] = -m.Z; g[3] = m.X; g[4] = m.Y; g[5] = m.Z;
    }

    // ---- The path -------------------------------------------------------------

    /// <summary>Diagnostic sink for the iteration (tests); null = silent.</summary>
    internal static Action<string>? Diagnostics;

    private sealed class State
    {
        public Vec3d[] X;
        public Rot[] R; // per 3-dof block (translation blocks unused)
        public State(Vec3d[] x, Rot[] r) { X = x; R = r; }
        public State Clone() => new((Vec3d[])X.Clone(), (Rot[])R.Clone());
    }

    private static PathResult Trace(Model m, Result linear, PathOptions po, ProgressScope progress)
    {
        var res = new PathResult(linear);
        int nn = m.Nodes.Length, ne = m.ElemA.Length, nfree = m.FreeDofs.Length, nblocks = m.Ndof / 3;
        if (m.BucklingFactors.Length > 0) res.LinearFactor = m.BucklingFactors[0];

        // ---- start geometry: the nodes plus the imperfection -------------------
        var start = (Vec3d[])m.Nodes.Clone();
        double amp = 0;
        if (po.Imperfection > 0)
        {
            if (m.BucklingVectors.Length > 0)
            {
                var v = m.BucklingVectors[0];
                var t = new Vec3d[nn];
                double big = 0;
                for (int n = 0; n < nn; n++)
                {
                    double C(int dof) { int f = m.DofMap[dof]; return f >= 0 ? v[f] : 0.0; }
                    t[n] = new Vec3d(C(m.TransBase[n]), C(m.TransBase[n] + 1), C(m.TransBase[n] + 2));
                    big = Math.Max(big, t[n].Length);
                }
                if (big > 0)
                {
                    amp = po.Imperfection;
                    for (int n = 0; n < nn; n++) start[n] = start[n] + (amp / big) * t[n];
                }
            }
            else res.Note = "no buckling mode for the imperfection (nothing in compression): the perfect geometry is traced";
        }
        res.Imperfection = amp;
        res.StartNodes = start;

        // ---- element constants on the start geometry -----------------------------
        var els = new CoElem[ne];
        double lmean = 0; int lcount = 0;
        for (int e = 0; e < ne; e++)
        {
            if (m.ElemRot[e] == null) continue;
            int a = m.ElemA[e], b = m.ElemB[e], c = m.ElemCurve[e];
            var el = new CoElem
            {
                A = a, B = b, Curve = c, BlockA = m.RotBase[(a, c)] / 3, BlockB = m.RotBase[(b, c)] / 3,
                ArmA = m.ElemArm[e][0], ArmB = m.ElemArm[e][1], EndLoad = m.ElemEndLoad[e],
                EA = m.E * m.A[c], GJ = m.G * m.J[c], EIy = m.E * m.Iy[c], EIz = m.E * m.Iz[c], IpOverA = (m.Iy[c] + m.Iz[c]) / m.A[c],
            };
            Vec3d pA = start[a] + el.ArmA, pB = start[b] + el.ArmB;
            Vec3d d = pB - pA;
            el.L0 = d.Length;
            if (el.L0 < 1e-12) continue;
            Vec3d ex = d / el.L0;
            Vec3d ey = m.ElemRot[e][1];
            ey = ey - Vec3d.Dot(ey, ex) * ex;
            if (ey.LengthSquared < 1e-20) ey = Math.Abs(ex.Y) < 0.9 ? Vec3d.Cross(ex, new Vec3d(0, 1, 0)) : Vec3d.Cross(ex, new Vec3d(1, 0, 0));
            ey = ey.Normalized();
            el.R0 = Rot.FromColumns(ex, ey, Vec3d.Cross(ex, ey));
            el.Ey0 = ey;
            els[e] = el;
            lmean += el.L0; lcount++;
        }
        lmean = lcount > 0 ? lmean / lcount : 1.0;
        var elems = els.Where(x => x != null).ToArray();

        // ---- degrees of freedom ----------------------------------------------------
        var blockIsRot = new bool[nblocks];
        var blockNode = new int[nblocks];
        for (int i = 0; i < nblocks; i++) { blockIsRot[i] = true; blockNode[i] = -1; }
        for (int n = 0; n < nn; n++) { blockIsRot[m.TransBase[n] / 3] = false; blockNode[m.TransBase[n] / 3] = n; }
        var scale = new double[nfree]; // rotations count as length × l_mean in the arc-length norm
        for (int i = 0; i < nfree; i++) scale[i] = blockIsRot[m.FreeDofs[i] / 3] ? lmean : 1.0;
        double Dot(double[] a, double[] b) { double s = 0; for (int i = 0; i < nfree; i++) s += a[i] * b[i] * scale[i] * scale[i]; return s; }
        double ForceNorm(double[] r) { double s = 0; for (int i = 0; i < nfree; i++) { double v = r[i] / scale[i]; s += v * v; } return Math.Sqrt(s); }

        var state = new State(start, new Rot[nblocks]);
        for (int i = 0; i < nblocks; i++) state.R[i] = Rot.Identity;

        // ---- residual and reference load -------------------------------------------------
        var g12 = new double[12]; var g6 = new double[6];
        var fInt = new double[m.Ndof];
        var fRef = new double[m.Ndof];
        int[] Dofs(CoElem el) => new[]
        {
            m.TransBase[el.A], m.TransBase[el.A] + 1, m.TransBase[el.A] + 2, el.BlockA * 3, el.BlockA * 3 + 1, el.BlockA * 3 + 2,
            m.TransBase[el.B], m.TransBase[el.B] + 1, m.TransBase[el.B] + 2, el.BlockB * 3, el.BlockB * 3 + 1, el.BlockB * 3 + 2,
        };
        var elemDofs = elems.Select(Dofs).ToArray();
        var springDofs = m.Springs.Select(s => new[] { s.Bi, s.Bi + 1, s.Bi + 2, s.Bj, s.Bj + 1, s.Bj + 2 }).ToArray();
        var localForces = new double[elems.Length][];
        for (int i = 0; i < elems.Length; i++) localForces[i] = new double[6];

        // Residual r = f_int − λ q on the free dofs; q = the external load per unit λ at the state.
        double Residual(State st, double lambda, double[] r, double[] qRef, out double energy)
        {
            Array.Clear(fInt, 0, fInt.Length);
            Array.Clear(fRef, 0, fRef.Length);
            energy = 0;
            for (int i = 0; i < elems.Length; i++)
            {
                var el = elems[i];
                ElementForces(el, st.X[el.A], st.R[el.BlockA], st.X[el.B], st.R[el.BlockB], 0.0, g12, localForces[i], out double ue);
                energy += ue;
                var dofs = elemDofs[i];
                for (int j = 0; j < 12; j++) fInt[dofs[j]] += g12[j];
                if (el.EndLoad != Vec3d.Zero)
                {
                    Vec3d f = el.EndLoad;
                    Vec3d mA = Vec3d.Cross(st.R[el.BlockA].Apply(el.ArmA), f), mB = Vec3d.Cross(st.R[el.BlockB].Apply(el.ArmB), f);
                    fRef[dofs[0]] += f.X; fRef[dofs[1]] += f.Y; fRef[dofs[2]] += f.Z; fRef[dofs[3]] += mA.X; fRef[dofs[4]] += mA.Y; fRef[dofs[5]] += mA.Z;
                    fRef[dofs[6]] += f.X; fRef[dofs[7]] += f.Y; fRef[dofs[8]] += f.Z; fRef[dofs[9]] += mB.X; fRef[dofs[10]] += mB.Y; fRef[dofs[11]] += mB.Z;
                }
            }
            for (int i = 0; i < m.Springs.Count; i++)
            {
                var s = m.Springs[i];
                SpringForces(s, st.R[s.Bi / 3], st.R[s.Bj / 3], g6, out double us);
                energy += us;
                var dofs = springDofs[i];
                for (int j = 0; j < 6; j++) fInt[dofs[j]] += g6[j];
            }
            for (int n = 0; n < nn; n++)
            {
                var f = m.PointLoad[n];
                if (f == Vec3d.Zero) continue;
                fRef[m.TransBase[n]] += f.X; fRef[m.TransBase[n] + 1] += f.Y; fRef[m.TransBase[n] + 2] += f.Z;
            }
            double qn = 0;
            for (int i = 0; i < nfree; i++)
            {
                int gdof = m.FreeDofs[i];
                qRef[i] = fRef[gdof];
                r[i] = fInt[gdof] - lambda * qRef[i];
                double v = qRef[i] / scale[i]; qn += v * v;
            }
            return Math.Sqrt(qn);
        }

        // Tangent on the free dofs by central differences of the element and spring forces (symmetrised).
        var gp = new double[12]; var gm = new double[12]; var locScratch = new double[6];
        double hx = 1e-6 * lmean, hw = 1e-6;
        SparseSymmetricSolver.Builder Tangent(State st, double lambda)
        {
            var K = new SparseSymmetricSolver.Builder(nfree);
            var ke = new double[12, 12];
            for (int i = 0; i < elems.Length; i++)
            {
                var el = elems[i];
                var dofs = elemDofs[i];
                Vec3d xA = st.X[el.A], xB = st.X[el.B]; Rot RA = st.R[el.BlockA], RB = st.R[el.BlockB];
                Array.Clear(ke, 0, ke.Length);
                for (int j = 0; j < 12; j++)
                {
                    if (m.FixedDof[dofs[j]]) continue;
                    var unit = j % 3 == 0 ? new Vec3d(1, 0, 0) : j % 3 == 1 ? new Vec3d(0, 1, 0) : new Vec3d(0, 0, 1);
                    double h;
                    switch (j / 3)
                    {
                        case 0: h = hx; ElementForces(el, xA + h * unit, RA, xB, RB, lambda, gp, locScratch, out _); ElementForces(el, xA - h * unit, RA, xB, RB, lambda, gm, locScratch, out _); break;
                        case 1: h = hw; ElementForces(el, xA, RA.Spin(h * unit), xB, RB, lambda, gp, locScratch, out _); ElementForces(el, xA, RA.Spin(-h * unit), xB, RB, lambda, gm, locScratch, out _); break;
                        case 2: h = hx; ElementForces(el, xA, RA, xB + h * unit, RB, lambda, gp, locScratch, out _); ElementForces(el, xA, RA, xB - h * unit, RB, lambda, gm, locScratch, out _); break;
                        default: h = hw; ElementForces(el, xA, RA, xB, RB.Spin(h * unit), lambda, gp, locScratch, out _); ElementForces(el, xA, RA, xB, RB.Spin(-h * unit), lambda, gm, locScratch, out _); break;
                    }
                    double inv = 0.5 / h;
                    for (int r = 0; r < 12; r++) ke[r, j] = (gp[r] - gm[r]) * inv;
                }
                for (int r = 0; r < 12; r++)
                {
                    int fr = m.DofMap[dofs[r]];
                    if (fr < 0) continue;
                    for (int c = r; c < 12; c++)
                    {
                        int fc = m.DofMap[dofs[c]];
                        if (fc < 0) continue;
                        double v = 0.5 * (ke[r, c] + ke[c, r]);
                        if (v != 0) K.Add(fr, fc, v);
                    }
                }
            }
            var ks = new double[6, 6]; var sp = new double[6]; var sm = new double[6];
            for (int i = 0; i < m.Springs.Count; i++)
            {
                var s = m.Springs[i];
                var dofs = springDofs[i];
                Rot Ri = st.R[s.Bi / 3], Rj = st.R[s.Bj / 3];
                Array.Clear(ks, 0, ks.Length);
                for (int j = 0; j < 6; j++)
                {
                    if (m.FixedDof[dofs[j]]) continue;
                    var unit = j % 3 == 0 ? new Vec3d(1, 0, 0) : j % 3 == 1 ? new Vec3d(0, 1, 0) : new Vec3d(0, 0, 1);
                    if (j < 3) { SpringForces(s, Ri.Spin(hw * unit), Rj, sp, out _); SpringForces(s, Ri.Spin(-hw * unit), Rj, sm, out _); }
                    else { SpringForces(s, Ri, Rj.Spin(hw * unit), sp, out _); SpringForces(s, Ri, Rj.Spin(-hw * unit), sm, out _); }
                    for (int r = 0; r < 6; r++) ks[r, j] = (sp[r] - sm[r]) * 0.5 / hw;
                }
                for (int r = 0; r < 6; r++)
                {
                    int fr = m.DofMap[dofs[r]];
                    if (fr < 0) continue;
                    for (int c = r; c < 6; c++)
                    {
                        int fc = m.DofMap[dofs[c]];
                        if (fc < 0) continue;
                        double v = 0.5 * (ks[r, c] + ks[c, r]);
                        if (v != 0) K.Add(fr, fc, v);
                    }
                }
            }
            return K;
        }

        void Apply(State st, double[] du, double factor)
        {
            int i = 0;
            while (i < nfree)
            {
                int gdof = m.FreeDofs[i];
                int blk = gdof / 3;
                if (!blockIsRot[blk])
                {
                    double v = factor * du[i];
                    int comp = gdof % 3, n = blockNode[blk];
                    if (v != 0) st.X[n] = st.X[n] + (comp == 0 ? new Vec3d(v, 0, 0) : comp == 1 ? new Vec3d(0, v, 0) : new Vec3d(0, 0, v));
                    i++;
                    continue;
                }
                // the free spin components of one block are applied together
                var w = Vec3d.Zero;
                while (i < nfree && m.FreeDofs[i] / 3 == blk)
                {
                    double c = factor * du[i];
                    int cc = m.FreeDofs[i] % 3;
                    w = w + (cc == 0 ? new Vec3d(c, 0, 0) : cc == 1 ? new Vec3d(0, c, 0) : new Vec3d(0, 0, c));
                    i++;
                }
                if (w != Vec3d.Zero) st.R[blk] = st.R[blk].Spin(w);
            }
        }

        double MaxDisp(State st)
        {
            double big = 0;
            for (int n = 0; n < nn; n++) big = Math.Max(big, (st.X[n] - start[n]).Length);
            return big;
        }
        double Utilization(out double[] perElement, out double[] axial)
        {
            perElement = new double[ne]; axial = new double[ne];
            double big = 0;
            int idx = 0;
            for (int e = 0; e < ne; e++)
            {
                if (els[e] == null) continue;
                var lf = localForces[idx++];
                int c = m.ElemCurve[e];
                double sigma = Math.Abs(lf[0]) / m.A[c] + Math.Max(Math.Abs(lf[2]), Math.Abs(lf[3])) / m.Wy[c] + Math.Max(Math.Abs(lf[4]), Math.Abs(lf[5])) / m.Wz[c];
                double tau = Math.Abs(lf[1]) * m.TauPerTorque[c];
                perElement[e] = Math.Sqrt(sigma * sigma + 3 * tau * tau) / m.AllowableStress;
                axial[e] = lf[0];
                big = Math.Max(big, perElement[e]);
            }
            return big;
        }

        // ---- bounds ------------------------------------------------------------------
        double lamMax = po.MaxLoadFactor > 0 ? po.MaxLoadFactor : (res.LinearFactor > 0 ? 1.2 * res.LinearFactor : 2.0);
        double lam0 = po.InitialLoadFactor > 0 ? po.InitialLoadFactor : lamMax / 20;
        var lo = start[0]; var hi = start[0];
        foreach (var p in start) { lo = new Vec3d(Math.Min(lo.X, p.X), Math.Min(lo.Y, p.Y), Math.Min(lo.Z, p.Z)); hi = new Vec3d(Math.Max(hi.X, p.X), Math.Max(hi.Y, p.Y), Math.Max(hi.Z, p.Z)); }
        double dispCap = po.MaxDisplacement > 0 ? po.MaxDisplacement : 0.25 * (hi - lo).Length;
        if (dispCap <= 0) dispCap = double.PositiveInfinity;

        // ---- the trace -------------------------------------------------------------------
        var lambdas = new List<double> { 0.0 };
        var disps = new List<double> { 0.0 };
        var utils = new List<double>();
        var energies = new List<double> { 0.0 };
        var arcs = new List<double> { 0.0 };
        {
            Residual(state, 0.0, new double[nfree], new double[nfree], out _);
            utils.Add(Utilization(out _, out _));
        }
        double lambda = 0.0;
        double[] dPrev = new double[nfree]; // previous converged increment (scaled space)
        bool havePrev = false;
        double dl = 0;
        double lamRef = lam0;
        int steps = 0, iterations = 0, cutbacks = 0, negPivots = 0;
        var end = PathEnd.StepLimit;
        State peakState = state.Clone(); double peakLambda = 0; int peakStep = 0;
        var r = new double[nfree]; var q = new double[nfree];
        var dut = new double[nfree]; var dur = new double[nfree]; var du = new double[nfree];
        bool limitFound = false; double limitFactor = double.NaN, limitDisp = double.NaN;
        double arcLen = 0;

        // dλ/ds of the path at each converged state (s the scaled displacement arc length): ±1/‖K⁻¹ q‖, the sign of the
        // predictor; known once an increment starts from the state, or computed on demand at a limit point
        var rates = new List<double> { double.NaN };
        double RateAt(State st, double lam, double[] dir)
        {
            Residual(st, lam, r, q, out _);
            var Kr = Tangent(st, lam);
            var sr = SparseSymmetricSolver.Factor(Kr, 1e-14, allowIndefinite: true);
            if (sr == null) return double.NaN;
            var tr = sr.Solve(q);
            double tn = Math.Sqrt(Dot(tr, tr));
            if (tn <= 0) return double.NaN;
            return (Dot(dir, tr) < 0 ? -1.0 : 1.0) / tn;
        }

        // One increment: arc-length (dl > 0) or load-controlled to lamTarget (dl ≤ 0). Returns the converged state or null.
        State? Increment(State from, double lamFrom, double arc, double lamTarget, out double lamOut, out double[] dInc, out int iters, out int negs)
        {
            var st = from.Clone();
            double lam = lamFrom;
            dInc = new double[nfree];
            iters = 0; negs = 0; lamOut = lamFrom;
            double qn = Residual(st, lam, r, q, out _);
            var K = Tangent(st, lam);
            var solver = SparseSymmetricSolver.Factor(K, 1e-14, allowIndefinite: true);
            if (solver == null) return null;
            // round-off floor of the residual: the elongation of an element of length l is
            // known to ε l, so its axial force to ε EA — a few ε ‖K‖ l_mean in all
            double floor = 32 * 2.22e-16 * K.InfinityNorm() * lmean;
            negs = solver.NegativePivotCount;
            double[] t = solver.Solve(q);
            double dlam;
            if (arc > 0)
            {
                double tn = Math.Sqrt(Dot(t, t));
                if (tn <= 0 || double.IsNaN(tn)) return null;
                dlam = arc / tn;
                if (havePrev && Dot(dPrev, t) < 0) dlam = -dlam;
                if (rates.Count == lambdas.Count) rates[rates.Count - 1] = dlam / arc; // the slope at the base state
            }
            else dlam = lamTarget - lamFrom;
            // predictor: δu = K⁻¹(−r + Δλ q)
            var rhs = new double[nfree];
            for (int i = 0; i < nfree; i++) rhs[i] = -r[i] + dlam * q[i];
            var step0 = solver.Solve(rhs);
            Apply(st, step0, 1.0);
            for (int i = 0; i < nfree; i++) dInc[i] += step0[i];
            lam += dlam;
            double rnPrev = double.PositiveInfinity;
            for (int it = 0; it < po.MaxIterations; it++)
            {
                iters++;
                qn = Residual(st, lam, r, q, out _);
                double rn = ForceNorm(r);
                double refn = qn * Math.Max(Math.Abs(lam), lamRef);
                if (refn <= 0) refn = 1;
                Diagnostics?.Invoke($"    it {it}: λ {lam:G8} |r| {rn:E3} (ref {refn:E2}, floor {floor:E2}) negs {negs}");
                if (rn <= Math.Max(po.Tolerance * refn, floor)) { lamOut = lam; return st; }
                // stalled at round-off (no decrease any more) a little above the floor: converged
                if (it >= 2 && rn >= 0.5 * rnPrev && rn <= 1e3 * floor) { lamOut = lam; return st; }
                rnPrev = rn;
                if (double.IsNaN(rn)) return null;
                K = Tangent(st, lam);
                solver = SparseSymmetricSolver.Factor(K, 1e-14, allowIndefinite: true);
                if (solver == null) return null;
                floor = 32 * 2.22e-16 * K.InfinityNorm() * lmean;
                for (int i = 0; i < nfree; i++) rhs[i] = -r[i];
                var dr = solver.Solve(rhs);
                t = solver.Solve(q);
                double dlamC;
                if (arc > 0)
                {
                    // cylindrical constraint on the accumulated increment
                    var baseInc = new double[nfree];
                    for (int i = 0; i < nfree; i++) baseInc[i] = dInc[i] + dr[i];
                    double a1 = Dot(t, t), a2 = 2 * Dot(baseInc, t), a3 = Dot(baseInc, baseInc) - arc * arc;
                    double disc = a2 * a2 - 4 * a1 * a3;
                    if (disc < 0 || a1 <= 0) { Diagnostics?.Invoke($"    no real root (disc {disc:E2}, a1 {a1:E2}, a3 {a3:E2})"); return null; }
                    double sq = Math.Sqrt(disc);
                    double l1 = (-a2 + sq) / (2 * a1), l2 = (-a2 - sq) / (2 * a1);
                    // the root whose new increment lies closest to the current one
                    double c1 = Dot(baseInc, dInc) + l1 * Dot(t, dInc), c2 = Dot(baseInc, dInc) + l2 * Dot(t, dInc);
                    dlamC = c1 >= c2 ? l1 : l2;
                }
                else dlamC = 0;
                for (int i = 0; i < nfree; i++) du[i] = dr[i] + dlamC * t[i];
                Apply(st, du, 1.0);
                for (int i = 0; i < nfree; i++) dInc[i] += du[i];
                lam += dlamC;
            }
            return null;
        }

        void Record(State st, double lam, int negs)
        {
            lambdas.Add(lam);
            rates.Add(double.NaN);
            disps.Add(MaxDisp(st));
            Residual(st, lam, r, q, out double en);
            energies.Add(en);
            utils.Add(Utilization(out _, out _));
            arcs.Add(arcLen);
            negPivots = negs;
        }

        // first increment: load control to λ₀ sets the arc length
        {
            var st = Increment(state, 0.0, 0.0, lam0, out double lamOut, out var dInc, out int it, out int negs);
            iterations += it;
            double tries = 0;
            while (st == null && tries < 8)
            {
                tries++; cutbacks++;
                lam0 *= 0.5;
                st = Increment(state, 0.0, 0.0, lam0, out lamOut, out dInc, out it, out negs);
                iterations += it;
            }
            if (st == null)
            {
                end = PathEnd.Diverged;
                res.Note = string.IsNullOrEmpty(res.Note) ? "the first increment did not converge" : res.Note + "; the first increment did not converge";
                return Finish(res, m, els, elems, localForces, state, start, lambdas, disps, utils, energies, 0.0, end, limitFound, limitFactor, limitDisp, peakState, peakStep, steps, iterations, cutbacks, negPivots, Utilization);
            }
            state = st; lambda = lamOut; steps++;
            dl = Math.Sqrt(Dot(dInc, dInc));
            Array.Copy(dInc, dPrev, nfree); havePrev = true;
            arcLen += dl;
            Record(state, lambda, negs);
            lamRef = Math.Max(lamRef, Math.Abs(lambda));
            if (lambda > peakLambda) { peakLambda = lambda; peakState = state.Clone(); peakStep = steps; }
        }
        double dlMax = dl * 32, dlMin = dl * 1e-4;
        bool wasRising = true, refining = false;
        int refinements = 0;

        while (steps < po.MaxSteps)
        {
            progress.Report(Math.Min(0.95, Math.Max(lambda / lamMax, (double)steps / po.MaxSteps)));
            if (lambda >= lamMax) { end = PathEnd.LoadReached; break; }
            if (disps[disps.Count - 1] >= dispCap) { end = PathEnd.DisplacementReached; break; }

            var fromState = state; double lambdaBefore = lambda; var dPrevBefore = (double[])dPrev.Clone();
            var next = Increment(state, lambda, dl, 0.0, out double lamN, out var dInc, out int it, out int negs);
            iterations += it;
            if (next == null)
            {
                cutbacks++;
                dl *= 0.5;
                if (dl < dlMin) { end = PathEnd.Diverged; break; }
                continue;
            }
            if (lamN >= lamMax && lambda < lamMax)
            {
                // the step crossed the load cap: land on it with a load-controlled step instead
                var stL = Increment(state, lambda, 0.0, lamMax, out double lamL, out var dIncL, out int itL, out int negsL);
                iterations += itL;
                if (stL != null)
                {
                    state = stL; lambda = lamL; steps++;
                    arcLen += Math.Sqrt(Dot(dIncL, dIncL));
                    Array.Copy(dIncL, dPrev, nfree);
                    Record(state, lambda, negsL);
                    if (lambda > peakLambda) { peakLambda = lambda; peakState = state.Clone(); peakStep = steps; }
                    end = PathEnd.LoadReached;
                    break;
                }
                cutbacks++;
                dl *= 0.5;
                if (dl < dlMin) { end = PathEnd.Diverged; break; }
                continue;
            }
            double prevLambda = lambda;
            state = next; lambda = lamN; steps++;
            arcLen += Math.Sqrt(Dot(dInc, dInc));
            Array.Copy(dInc, dPrev, nfree);
            Record(state, lambda, negs);
            lamRef = Math.Max(lamRef, Math.Abs(lambda));
            if (lambda > peakLambda) { peakLambda = lambda; peakState = state.Clone(); peakStep = steps; }

            // limit point: λ was rising and now falls. λ(s) between the two states around it is the
            // cubic Hermite through their values and slopes (dλ/ds = ±1/‖K⁻¹q‖ there); its maximum is λ_lim.
            if (wasRising && lambda < prevLambda && lambdas.Count >= 3)
            {
                if (refinements < 2)
                {
                    // bracketed: step back and cross it again with a quarter of the arc length
                    refinements++;
                    refining = true;
                    state = fromState; lambda = lambdaBefore; Array.Copy(dPrevBefore, dPrev, nfree);
                    int last = lambdas.Count - 1;
                    lambdas.RemoveAt(last); disps.RemoveAt(last); utils.RemoveAt(last); energies.RemoveAt(last); arcs.RemoveAt(last); rates.RemoveAt(last);
                    arcLen = arcs[arcs.Count - 1];
                    dl *= 0.25;
                    continue;
                }
                limitFound = true;
                int k = lambdas.Count - 1;
                double s1 = arcs[k - 1], s2 = arcs[k], l1 = lambdas[k - 1], l2 = lambdas[k];
                double m1 = rates[k - 1];
                double m2 = RateAt(state, lambda, dInc);
                rates[k] = m2;
                double hs = s2 - s1;
                bool hermite = hs > 0 && !double.IsNaN(m1) && !double.IsNaN(m2) && m1 > 0 && m2 < 0;
                double sv = double.NaN;
                if (hermite)
                {
                    // λ(τ) = h00 l1 + h10 hs m1 + h01 l2 + h11 hs m2, τ ∈ [0, 1]; dλ/dτ = 0 is a quadratic in τ
                    double a2 = 6 * l1 + 3 * hs * m1 - 6 * l2 + 3 * hs * m2;
                    double a1 = -6 * l1 - 4 * hs * m1 + 6 * l2 - 2 * hs * m2;
                    double a0 = hs * m1;
                    double disc = a1 * a1 - 4 * a2 * a0;
                    double tau = double.NaN;
                    if (Math.Abs(a2) < 1e-300 * Math.Abs(a1)) tau = -a0 / a1;
                    else if (disc >= 0)
                    {
                        double r1 = (-a1 + Math.Sqrt(disc)) / (2 * a2), r2 = (-a1 - Math.Sqrt(disc)) / (2 * a2);
                        // the root where the slope goes from + to − (d²λ/dτ² < 0)
                        double Curv(double tt) => 2 * a2 * tt + a1;
                        if (r1 >= 0 && r1 <= 1 && Curv(r1) < 0) tau = r1;
                        else if (r2 >= 0 && r2 <= 1 && Curv(r2) < 0) tau = r2;
                    }
                    if (!double.IsNaN(tau))
                    {
                        double t2 = tau * tau, t3 = t2 * tau;
                        limitFactor = (2 * t3 - 3 * t2 + 1) * l1 + (t3 - 2 * t2 + tau) * hs * m1 + (-2 * t3 + 3 * t2) * l2 + (t3 - t2) * hs * m2;
                        sv = s1 + tau * hs;
                    }
                }
                if (double.IsNaN(sv))
                {
                    // fallback: the parabola through the three states around the limit
                    double s0 = arcs[k - 2], l0 = lambdas[k - 2];
                    double denom = (s0 - s1) * (s0 - s2) * (s1 - s2);
                    double A2 = denom != 0 ? (s2 * (l1 - l0) + s1 * (l0 - l2) + s0 * (l2 - l1)) / denom : 0;
                    double B1 = denom != 0 ? (s2 * s2 * (l0 - l1) + s1 * s1 * (l2 - l0) + s0 * s0 * (l1 - l2)) / denom : 0;
                    if (A2 < 0)
                    {
                        sv = Math.Max(s0, Math.Min(s2, -B1 / (2 * A2)));
                        limitFactor = A2 * sv * sv + B1 * sv + (l1 - A2 * s1 * s1 - B1 * s1);
                    }
                    else { limitFactor = Math.Max(l0, Math.Max(l1, l2)); sv = arcs[peakStep]; }
                }
                // the largest displacement at the limit: linear in s between the bracketing states
                {
                    int lo2 = sv <= arcs[k - 1] ? k - 2 : k - 1;
                    double sa = arcs[lo2], sb = arcs[lo2 + 1];
                    double f = sb > sa ? Math.Max(0, Math.Min(1, (sv - sa) / (sb - sa))) : 0;
                    limitDisp = disps[lo2] + f * (disps[lo2 + 1] - disps[lo2]);
                }
                limitFactor = Math.Max(limitFactor, peakLambda);
                if (po.StopAtLimit) { end = PathEnd.LimitPoint; break; }
                refining = false;
            }
            wasRising = lambda >= prevLambda;
            if (lambda >= lamMax) { end = PathEnd.LoadReached; break; }

            // Ramm's adaptation of the arc length (held while a limit point is being refined)
            if (!refining)
            {
                double ratio = Math.Sqrt((double)po.DesiredIterations / Math.Max(1, it));
                dl *= Math.Max(0.5, Math.Min(2.0, ratio));
                dl = Math.Min(dl, dlMax);
            }
        }
        progress.Done();
        Residual(state, lambda, r, q, out _);
        return Finish(res, m, els, elems, localForces, state, start, lambdas, disps, utils, energies, lambda, end, limitFound, limitFactor, limitDisp, peakState, peakStep, steps, iterations, cutbacks, negPivots, Utilization);
    }

    private delegate double UtilizationFn(out double[] perElement, out double[] axial);

    private static PathResult Finish(PathResult res, Model m, CoElem[] els, CoElem[] elems, double[][] localForces, State state, Vec3d[] start,
        List<double> lambdas, List<double> disps, List<double> utils, List<double> energies, double lambda, PathEnd end,
        bool limitFound, double limitFactor, double limitDisp, State peakState, int peakStep, int steps, int iterations, int cutbacks, int negPivots, UtilizationFn utilization)
    {
        res.LoadFactors = lambdas.ToArray();
        res.MaxDisplacements = disps.ToArray();
        for (int k = 1; k < lambdas.Count; k++)
            if (utils[k] >= 1.0 && utils[k - 1] < 1.0)
            {
                double f = (1.0 - utils[k - 1]) / (utils[k] - utils[k - 1]);
                res.UtilizationFactor = lambdas[k - 1] + f * (lambdas[k] - lambdas[k - 1]);
                break;
            }
        res.Utilizations = utils.ToArray();
        res.StrainEnergies = energies.ToArray();
        res.FinalFactor = lambda;
        res.End = end;
        res.LimitFound = limitFound;
        res.LimitFactor = limitFactor;
        res.LimitDisplacement = limitDisp;
        res.PeakStep = peakStep;
        res.Nodes = (Vec3d[])state.X.Clone();
        res.Displacements = new Vec3d[state.X.Length];
        for (int n = 0; n < state.X.Length; n++) res.Displacements[n] = state.X[n] - start[n];
        res.PeakNodes = (Vec3d[])peakState.X.Clone();
        res.Steps = steps;
        res.Iterations = iterations;
        res.Cutbacks = cutbacks;
        res.NegativePivots = negPivots;
        // element forces of the last state (the local forces were last evaluated there by Record)
        utilization(out var perElement, out var axial);
        res.ElementUtilization = perElement;
        res.ElementAxial = axial;
        return res;
    }
}
