using System.Diagnostics;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mite.Core;
using Mite.Core.Analysis;
using Mite.Core.Curvature;
using Mite.Core.Fabrication;
using Mite.Core.FormFinding;
using Mite.Core.Geometry;
using Mite.Core.Gridshells;
using Mite.Core.Kinetics;
using Mite.Core.Streamlines;

namespace Mite.Web;

// ---------------------------------------------------------------------------
// JSON payloads (source-generated serializer: trimming/AOT safe)
// ---------------------------------------------------------------------------

public class MeshStats
{
    public int Vertices { get; set; }
    public int Faces { get; set; }
    public double[] Min { get; set; } = new double[3];
    public double[] Max { get; set; } = new double[3];
    public double AvgEdge { get; set; }
    public int Welded { get; set; }
    public int RemovedFaces { get; set; }
    public int BoundaryVertices { get; set; }
    public long Ms { get; set; }
}

public class CurvaturePayload
{
    public double[] K1 { get; set; } = Array.Empty<double>();
    public double[] K2 { get; set; } = Array.Empty<double>();
    public double[] K { get; set; } = Array.Empty<double>();
    public double[] H { get; set; } = Array.Empty<double>();
    public double[] D1 { get; set; } = Array.Empty<double>();
    public double[] D2 { get; set; } = Array.Empty<double>();
    public double[] Normals { get; set; } = Array.Empty<double>();
    public int[] Umbilics { get; set; } = Array.Empty<int>();
    /// <summary>Isolated umbilics (degenerate points of the principal direction field), flat xyz.</summary>
    public double[] UmbilicPoints { get; set; } = Array.Empty<double>();
    /// <summary>Index of each isolated umbilic: +0.5 lemon / monstar, −0.5 star.</summary>
    public double[] UmbilicIndex { get; set; } = Array.Empty<double>();
    public int Anticlastic { get; set; }
    public long Ms { get; set; }
}

public class NetOptions
{
    public double Spacing { get; set; }
    public double Step { get; set; }
    public bool Continuous { get; set; } = true;
    public int MaxCurves { get; set; } = 200;
    public int Seed { get; set; } = -1;
    public double[] Direction { get; set; } = { 1, 0, 0 };
    public double EdgeLength { get; set; }
    public int Count { get; set; } = 8;
    public double AngleDeg { get; set; } = 90;
    public int Levels { get; set; } = 10;
    public string Field { get; set; } = "K";
    public double MinAngle { get; set; } = 15;
    public bool FromBorder { get; set; } = false;
    public double BorderAngle { get; set; } = 0;
    public bool Jacobi { get; set; } = true;
    /// <summary>0 = evenly spaced fill (T-junctions), 1 = web from the border, 2 = web from the seed cross, 3 = symmetric web (Schling: node spacing along the seed curves), 4 = web from a guide curve (the horizontal section through the seed, nodes every Spacing along it).</summary>
    public int Layout { get; set; } = 0;
    /// <summary>Symmetric web: −1 detect, 0 none, n forced n-fold rotation about the seed normal.</summary>
    public int Symmetry { get; set; } = -1;
}

public class WebInfo
{
    public int Nodes { get; set; }
    public int Quads { get; set; }
    public int Rays { get; set; }
    public bool Singular { get; set; }
    public int Symmetry { get; set; }
    public bool Rotational { get; set; }
    public double SymmetryError { get; set; }
    public double[] DiagonalError { get; set; } = new double[2];
    public double[] NodePoints { get; set; } = Array.Empty<double>();
    public double[] Seed { get; set; } = new double[3];
    public string[] Notes { get; set; } = Array.Empty<string>();
}

public class AagOptions
{
    public int Iterations { get; set; } = 16;
    public double Proximity { get; set; } = 0.3;
    public int Family { get; set; } = 0;
}

public class AagPayload
{
    public double[][][] A { get; set; } = Array.Empty<double[][]>();
    public double[][][] B { get; set; } = Array.Empty<double[][]>();
    public double[][][] G { get; set; } = Array.Empty<double[][]>();
    public double StarError { get; set; }
    public double InitialStarError { get; set; }
    public double GeodesicError { get; set; }
    public double InitialGeodesicError { get; set; }
    public double MaxDeviation { get; set; }
    public double MeanDeviation { get; set; }
    public int Iterations { get; set; }
    public string? Error { get; set; }
    public long Ms { get; set; }
}

public class LathAllPayload
{
    public double[] Utilization { get; set; } = Array.Empty<double>(); // A, then B, then G
    public double[] Length { get; set; } = Array.Empty<double>();
    public double TotalLength { get; set; }
    public double MaxUtilization { get; set; }
    public int Buildable { get; set; }
    public double[] SweepVertices { get; set; } = Array.Empty<double>();
    public int[] SweepFaces { get; set; } = Array.Empty<int>();
    public long Ms { get; set; }
}

public class FrameOptions
{
    public double Width { get; set; }
    public double Thickness { get; set; }
    public int Shape { get; set; }
    /// <summary>Metres per model unit.</summary>
    public double ToMetres { get; set; } = 1.0;
    /// <summary>Line load along every lath, N/m (downward).</summary>
    public double LineLoad { get; set; } = 0.0;
    /// <summary>Area load on the surface, N/m² (downward).</summary>
    public double AreaLoad { get; set; } = 0.0;
    /// <summary>Density for self-weight, kg/m³.</summary>
    public double Density { get; set; } = 0.0;
    /// <summary>"border" (every lath end on the border), "lowest" (border ends within LowestBand of the lowest point), "picked".</summary>
    public string Supports { get; set; } = "border";
    /// <summary>Fraction of the height counted as "lowest" (0.05 = the bottom 5 %).</summary>
    public double LowestBand { get; set; } = 0.05;
    /// <summary>Picked support points (model units), flat xyz.</summary>
    public double[] Picked { get; set; } = Array.Empty<double>();
    /// <summary>0 fixed, 1 pinned.</summary>
    public int SupportType { get; set; } = 0;
    /// <summary>Joint rotational stiffness about the normal, N·m/rad: −1 rigid, 0 scissor hinge.</summary>
    public double JointStiffness { get; set; } = -1;
    public double E { get; set; } = 11e9;
    public double Allowable { get; set; } = 20e6;
}

public class KineticsOptions
{
    /// <summary>"flatten" (the seed held, every lath end slides on a plane that moves onto the seed's tangent plane), "scissor" (rotate the laths through the seed about its normal), "lift" (raise the seed node, lath ends slide on the ground), "spread" (rim ends pulled radially, the seed held), "deploy" (the net pressed flat into the seed's tangent plane — the kit as assembled — then deployed on a table by opening every scissor to its design angle, after a kick along the softest mode out of the flat bifurcation; state 0 is the flat kit).</summary>
    public string Drive { get; set; } = "flatten";
    /// <summary>deploy: open the scissors to right angles (the minimal-surface reading, Schling 2018) instead of each joint's own design angle.</summary>
    public bool RightAngles { get; set; }
    /// <summary>deploy: the kick out of the flat state along the softest mode, × the mean joint spacing (0.5 default; the sign is chosen so the design's branch comes out, not its mirror image).</summary>
    public double Kick { get; set; } = 0.5;
    /// <summary>−1…1: flatten 1 = flat (−1 deepens), scissor ±45°, lift ±40 % of the size, spread ±40 %.</summary>
    public double Amplitude { get; set; } = 0.6;
    public double Stiffness { get; set; } = 0.2;
    public int Steps { get; set; } = 10;
    public double Width { get; set; }
    public double Thickness { get; set; }
    public double MaxStrain { get; set; } = 0.005;
    public double ToMetres { get; set; } = 1.0;
}

public class KineticState
{
    public double Fold { get; set; }
    public double[][][] A { get; set; } = Array.Empty<double[][]>();
    public double[][][] B { get; set; } = Array.Empty<double[][]>();
    public double Drift { get; set; }
    public double Asymptotic { get; set; }
    public double Miss { get; set; }
    public double MinAngle { get; set; }
    public double MaxAngle { get; set; }
    public double Height { get; set; }
    public double Span { get; set; }
    public double Utilization { get; set; }
    public double Energy { get; set; }
    /// <summary>Strain energy split (J): bending (kn, kg) and twist (τg) — Schikore et al.'s diagram, Wan et al.'s stages.</summary>
    public double Bending { get; set; }
    public double Twist { get; set; }
    /// <summary>Per lath (A first, then B, as the curves): peak strain utilization in this state.</summary>
    public double[] LathUtil { get; set; } = Array.Empty<double>();
    public bool Converged { get; set; }
    /// <summary>deploy: rms / largest difference of the pairwise node distances against the design, in joint spacings (what the kit's shape misses, free of any rigid motion); node rms against the design after the best rotation about the table normal through the seed; lath ends resting on the table; how far the scissors are from their targets (degrees).</summary>
    public double ShapeRms { get; set; }
    public double ShapeMax { get; set; }
    public double AlignRms { get; set; }
    public int Contacts { get; set; }
    public double ScissorMiss { get; set; }
}

public class KineticsPayload
{
    public int Nodes { get; set; }
    public int Joints { get; set; }
    public int Laths { get; set; }
    public int Drivers { get; set; }
    public KineticState[] States { get; set; } = Array.Empty<KineticState>();
    public int Natural { get; set; } = -1;
    /// <summary>Per lath: peak utilization over the whole motion, the state where it occurs and what governs there ("kn", "kg", "twist").</summary>
    public double[] Envelope { get; set; } = Array.Empty<double>();
    public int[] EnvelopeState { get; set; } = Array.Empty<int>();
    public string[] EnvelopeSource { get; set; } = Array.Empty<string>();
    /// <summary>Laths within the strain limit in every state.</summary>
    public int BuildableLaths { get; set; }
    /// <summary>The most utilised lath over the motion and its state (−1 without a section).</summary>
    public int WorstLath { get; set; } = -1;
    public int WorstState { get; set; } = -1;
    /// <summary>deploy: the design web rigidly aligned onto the deployed state (mirrored if the other branch came out, rotated about the table normal), for the overlay; the design's rise above the table; the flat kit's press (joint spacing drift, height left over the plane); the softest mode's stiffness and the kick applied; how many scissors are driven and the span of their target angles (degrees).</summary>
    public double[][][] DesignA { get; set; } = Array.Empty<double[][]>();
    public double[][][] DesignB { get; set; } = Array.Empty<double[][]>();
    public double DesignRise { get; set; }
    public double PressDrift { get; set; }
    public double PressHeight { get; set; }
    public long PressMs { get; set; }
    public double ModeStiffness { get; set; }
    public double KickApplied { get; set; }
    public int Scissors { get; set; }
    public double TargetMin { get; set; }
    public double TargetMax { get; set; }
    public bool Mirrored { get; set; }
    public string? Error { get; set; }
    public long Ms { get; set; }
}

public class WidthStats
{
    public double Min { get; set; }
    public double Mean { get; set; }
    public double Max { get; set; }
    public double Cv { get; set; }
    public int[] Histogram { get; set; } = Array.Empty<int>(); // 12 bins over 0..2 spacing
}

public class EndStats
{
    public int Ends { get; set; }
    public int Border { get; set; }
    public int RegionEdge { get; set; }
    public int OnCurve { get; set; }
    public int Floating { get; set; }
    public int Closed { get; set; }
}

public class CrossingStats
{
    public int Count { get; set; }
    public double MinAngle { get; set; }
    public double MaxAngle { get; set; }
    public double MaxGap { get; set; }
    public double[] Points { get; set; } = Array.Empty<double>();
    public int TJunctions { get; set; }
}

public class NetPayload
{
    public string Kind { get; set; } = "";
    public double[][][] A { get; set; } = Array.Empty<double[][]>();
    public double[][][] B { get; set; } = Array.Empty<double[][]>();
    public int CountA { get; set; }
    public int CountB { get; set; }
    public double MinLength { get; set; }
    public double MaxLength { get; set; }
    public double ResolvedSpacing { get; set; }
    public double ResolvedStep { get; set; }
    public EndStats Ends { get; set; } = new EndStats();
    /// <summary>Flat xyz of every open end followed by its class: 0 border, 1 region edge, 2 on a neighbour, 3 floating.</summary>
    public double[] EndPoints { get; set; } = Array.Empty<double>();
    public int[] EndClasses { get; set; } = Array.Empty<int>();
    public WidthStats? Widths { get; set; }
    public int[] AngleHistogram { get; set; } = Array.Empty<int>(); // 9 bins of 10° from 0 to 90
    public CrossingStats? Crossings { get; set; }
    public string[] Warnings { get; set; } = Array.Empty<string>();
    /// <summary>Symmetric web only: the node diagonals of the geodesic candidate family and the web statistics.</summary>
    public double[][][] G { get; set; } = Array.Empty<double[][]>();
    public WebInfo? Web { get; set; }
    /// <summary>Guide layout: the guide curve pulled onto the mesh and its nodes (flat xyz).</summary>
    public double[][] Guide { get; set; } = Array.Empty<double[]>();
    public double[] GuideNodes { get; set; } = Array.Empty<double>();
    /// <summary>Isocurves only: the level of every curve of A, in the order of A.</summary>
    public double[] CurveLevels { get; set; } = Array.Empty<double>();
    /// <summary>Isocurves only: the levels asked for, in the order the field was sliced.</summary>
    public double[] LevelValues { get; set; } = Array.Empty<double>();
    /// <summary>Chebyshev net only: nodes, shear angles and the Hazzidakis reading per cell.</summary>
    public ChebyshevInfo? Chebyshev { get; set; }
    public long Ms { get; set; }
}

/// <summary>
/// The angle map of a Chebyshev net: one angle ω per node (degrees, 90 = square
/// cell; Garg et al. 2014 lock the wire mesh outside [45°, 135°]) and, per cell,
/// Hazzidakis' integral ∬K dA = 2π − Σ corner angles with the cell's chord area.
/// </summary>
public class ChebyshevInfo
{
    /// <summary>Flat xyz of the valid nodes.</summary>
    public double[] Nodes { get; set; } = Array.Empty<double>();
    /// <summary>Shear angle per node (degrees; NaN is sent as −1 where undefined).</summary>
    public double[] Angles { get; set; } = Array.Empty<double>();
    /// <summary>Four node indices per complete cell, counter-clockwise in (u, v).</summary>
    public int[] Quads { get; set; } = Array.Empty<int>();
    /// <summary>Hazzidakis integral ∬K dA per cell (steradians).</summary>
    public double[] CellCurvature { get; set; } = Array.Empty<double>();
    /// <summary>Chord area per cell.</summary>
    public double[] CellArea { get; set; } = Array.Empty<double>();
    public double MinAngle { get; set; }
    public double MaxAngle { get; set; }
    /// <summary>Σ of the cell integrals — the total curvature the net covers (2π is the existence limit).</summary>
    public double TotalCurvature { get; set; }
    public int NodeCount { get; set; }
    public int CellCount { get; set; }
}

/// <summary>Every crossing of two laths, as the two cutting patterns need it: entry i of each array is one joint.</summary>
public class JointsPayload
{
    /// <summary>The first lath: its family (0 A, 1 B, 2 G), its number, the segment it is crossed on and where along that segment (0 to 1).</summary>
    public int[] FamilyA { get; set; } = Array.Empty<int>();
    public int[] CurveA { get; set; } = Array.Empty<int>();
    public int[] SegmentA { get; set; } = Array.Empty<int>();
    public double[] ParamA { get; set; } = Array.Empty<double>();
    public int[] FamilyB { get; set; } = Array.Empty<int>();
    public int[] CurveB { get; set; } = Array.Empty<int>();
    public int[] SegmentB { get; set; } = Array.Empty<int>();
    public double[] ParamB { get; set; } = Array.Empty<double>();
    /// <summary>Direction of the other lath in the tangent plane: its part along this lath (the same for both) and across it, to the left seen from outside.</summary>
    public double[] Along { get; set; } = Array.Empty<double>();
    public double[] AcrossA { get; set; } = Array.Empty<double>();
    public double[] AcrossB { get; set; } = Array.Empty<double>();
}

public class LathPayload
{
    public double[] Arc { get; set; } = Array.Empty<double>();
    public double[] Kn { get; set; } = Array.Empty<double>();
    public double[] Kg { get; set; } = Array.Empty<double>();
    public double[] Tg { get; set; } = Array.Empty<double>();
    public double[] Utilization { get; set; } = Array.Empty<double>();
    public double MaxUtilization { get; set; }
    public bool Buildable { get; set; }
    public double Length { get; set; }
    public double[][] UnrollA { get; set; } = Array.Empty<double[]>();
    public double[][] UnrollB { get; set; } = Array.Empty<double[]>();
    public double[][] UnrollCenter { get; set; } = Array.Empty<double[]>();
    public double FlatLength { get; set; }
    public double Bow { get; set; }
    public double[] SweepVertices { get; set; } = Array.Empty<double>();
    public int[] SweepFaces { get; set; } = Array.Empty<int>();
    public long Ms { get; set; }
}

public class FramePayload
{
    public int Nodes { get; set; }
    public int Elements { get; set; }
    public int Supports { get; set; }
    public double MaxDisplacement { get; set; }
    public double MaxUtilization { get; set; }
    public double[] LathUtilization { get; set; } = Array.Empty<double>();
    public double[][][] Deformed { get; set; } = Array.Empty<double[][]>();
    public double[] Displacements { get; set; } = Array.Empty<double>();
    public double[] SupportPoints { get; set; } = Array.Empty<double>();
    public double TotalLoad { get; set; }
    public double ReactionSum { get; set; }
    public double EquilibriumError { get; set; }
    public int Joints { get; set; }
    public double MaxTorsion { get; set; }
    public int FloatingLaths { get; set; }
    public string? Error { get; set; }
    public long Ms { get; set; }
}

public class KitOptions
{
    /// <summary>Strip width and thickness in model units.</summary>
    public double Width { get; set; }
    public double Thickness { get; set; }
    public bool Upright { get; set; } = true;
    /// <summary>0 auto (slots for upright laths, holes for flat), 1 slots, 2 holes.</summary>
    public int Joint { get; set; }
    /// <summary>Pin hole diameter and fit clearance in model units (0 = defaults).</summary>
    public double Hole { get; set; }
    public double Clearance { get; set; }
    /// <summary>Millimetres per model unit.</summary>
    public double ToMm { get; set; } = 1000;
    public double SheetWidth { get; set; } = 600;
    public double SheetHeight { get; set; } = 400;
    public double Stiffness { get; set; } = 0.3;
    public int Steps { get; set; } = 8;
    /// <summary>Lap splice in mm for strips longer than the bed (0 = automatic, negative = never split).</summary>
    public double Splice { get; set; }
    /// <summary>Hub plates at singular nodes: 0 pin holes, 1 one plate, 2 two plates bolted (upright strips only); radius 0 = automatic.</summary>
    public int Hub { get; set; }
    public double HubRadius { get; set; }
}

public class KitPayload
{
    /// <summary>Hub plates built, their diameter (model units), the strips' angle drift through the deployment (degrees) and whether a plate is cramped.</summary>
    public int Plates { get; set; }
    public double PlateDiameter { get; set; }
    public double PlateAngleDrift { get; set; }
    public bool PlateCramped { get; set; }
    public int PlatelessHubs { get; set; }
    public int Strips { get; set; }
    public int Joints { get; set; }
    public int Hubs { get; set; }
    public int Sheets { get; set; }
    public int TooLong { get; set; }
    /// <summary>Material that becomes strips (the strips' outline area over the sheets' area), the area bound on the sheets, and the nesting of strips longer than the bed.</summary>
    public double Utilisation { get; set; }
    public int AreaBound { get; set; }
    public int Diagonal { get; set; }
    public int Split { get; set; }
    public int Pieces { get; set; }
    public double Splice { get; set; }
    public double SpliceMin { get; set; }
    public int LapClashes { get; set; }
    public string Nesting { get; set; } = "";
    public double TotalLength { get; set; }
    public double LongestStrip { get; set; }
    public double Flatness { get; set; }
    public double Drift { get; set; }
    public double MinAngle { get; set; }
    public double SlotMin { get; set; }
    public double SlotMax { get; set; }
    public string AssemblySvg { get; set; } = "";
    public string DeploymentSvg { get; set; } = "";
    public string FirstSheetSvg { get; set; } = "";
    /// <summary>Every file of the kit as a zip, base64.</summary>
    public string Zip { get; set; } = "";
    public string? Error { get; set; }
    public long Ms { get; set; }
}

public class PanelOptions
{
    /// <summary>Run Planarize Mesh on the panel mesh and return the moved nodes.</summary>
    public bool Planarize { get; set; }
    /// <summary>Hold the nodes on the net's boundary loops while planarizing.</summary>
    public bool FixBorder { get; set; }
    public int Iterations { get; set; } = 200;
    /// <summary>Include the geodesic diagonals (G) as a third family.</summary>
    public bool Diagonals { get; set; }
}

public class PanelPayload
{
    /// <summary>Flat xyz of the panel mesh vertices (the nodes that bound a panel).</summary>
    public double[] Vertices { get; set; } = Array.Empty<double>();
    /// <summary>Faces as vertex index rings, counter-clockwise about the surface normal.</summary>
    public int[][] Faces { get; set; } = Array.Empty<int[]>();
    /// <summary>Per face: planarity (diagonal distance / mean diagonal; Zadravec et al. 2010 — 0.01 is visibly skew) and plane deviation (model units).</summary>
    public double[] Planarity { get; set; } = Array.Empty<double>();
    public double[] Deviation { get; set; } = Array.Empty<double>();
    public int Quads { get; set; }
    public int Triangles { get; set; }
    public int Polygons { get; set; }
    public int Nodes { get; set; }
    public int Edges { get; set; }
    public int Tails { get; set; }
    public int Loops { get; set; }
    public double MeanPlanarity { get; set; }
    public double MaxPlanarity { get; set; }
    public double MaxDeviation { get; set; }
    /// <summary>Share of panels with planarity ≤ 0.01.</summary>
    public double PlanarShare { get; set; }
    public double TotalArea { get; set; }
    /// <summary>Planarized mesh (same faces): vertices, planarity, deviation; how far nodes moved and left the surface.</summary>
    public double[] PlanarizedVertices { get; set; } = Array.Empty<double>();
    public double[] PlanarizedPlanarity { get; set; } = Array.Empty<double>();
    public double PlanarizedMaxDeviation { get; set; }
    public double PlanarizedMeanPlanarity { get; set; }
    public double MaxMove { get; set; }
    public double MeanMove { get; set; }
    public double MaxOffSurface { get; set; }
    public int PlanarizeIterations { get; set; }
    public int FixedNodes { get; set; }
    public string? Error { get; set; }
    public long Ms { get; set; }
}

public class PiecesOptions
{
    /// <summary>Stock length, joint margin, splice (lap) length and saw kerf in model units.</summary>
    public double Stock { get; set; }
    public double Margin { get; set; }
    public double Splice { get; set; }
    public double Kerf { get; set; }
    /// <summary>Equal pieces per lath instead of full stock lengths with a remainder.</summary>
    public bool Balance { get; set; }
    public double Width { get; set; }
    public double Thickness { get; set; }
    public bool Upright { get; set; } = true;
    public int Align { get; set; }
    public int Shape { get; set; }
    /// <summary>Build the notch solids (lap notches at the crossings, half-lap splice notches at the cuts) as meshes.</summary>
    public bool Notches { get; set; }
    public double Lap { get; set; } = 0.5;
    public double Clearance { get; set; }
}

public class PiecesPayload
{
    public int Laths { get; set; }
    public int Pieces { get; set; }
    public int Splices { get; set; }
    public int Joints { get; set; }
    public int Boards { get; set; }
    public int LowerBound { get; set; }
    public int TooLong { get; set; }
    public double TotalLength { get; set; }
    public double LongestPiece { get; set; }
    public double ShortestPiece { get; set; }
    /// <summary>Σ piece lengths / (boards × stock).</summary>
    public double Material { get; set; }
    public double Waste { get; set; }
    /// <summary>Smallest distance between a cut and a joint on its lath (model units); −1 when there are no joints or no cuts.</summary>
    public double MinClearance { get; set; } = -1;
    /// <summary>Flat xyz of every cut.</summary>
    public double[] CutPoints { get; set; } = Array.Empty<double>();
    /// <summary>Every piece as a polyline, with its family (0 A, 1 B, 2 G), its index along the lath and its board.</summary>
    public double[][][] PiecePolylines { get; set; } = Array.Empty<double[][]>();
    public int[] PieceFamily { get; set; } = Array.Empty<int>();
    public int[] PieceOrdinal { get; set; } = Array.Empty<int>();
    public int[] PieceLath { get; set; } = Array.Empty<int>();
    public double[] PieceLengths { get; set; } = Array.Empty<double>();
    public int[] BoardOf { get; set; } = Array.Empty<int>();
    /// <summary>Per board: the pieces on it, in placement order.</summary>
    public int[][] BoardPieces { get; set; } = Array.Empty<int[]>();
    public double[] BoardOffcuts { get; set; } = Array.Empty<double>();
    /// <summary>Notch solids as one triangle mesh (lap notches then splice notches).</summary>
    public double[] NotchVertices { get; set; } = Array.Empty<double>();
    public int[] NotchFaces { get; set; } = Array.Empty<int>();
    public int LapNotches { get; set; }
    public int SpliceNotches { get; set; }
    public int MixedCrossings { get; set; }
    public string? Error { get; set; }
    public long Ms { get; set; }
}

// a figure with nothing to measure is NaN (the diagonals of a web too coarse to have any): it travels as "NaN", which
// the page shows as a dash, instead of failing the whole answer
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals)]
[JsonSerializable(typeof(PanelOptions))]
[JsonSerializable(typeof(PanelPayload))]
[JsonSerializable(typeof(PiecesOptions))]
[JsonSerializable(typeof(PiecesPayload))]
[JsonSerializable(typeof(JointsPayload))]
[JsonSerializable(typeof(MeshStats))]
[JsonSerializable(typeof(CurvaturePayload))]
[JsonSerializable(typeof(NetOptions))]
[JsonSerializable(typeof(NetPayload))]
[JsonSerializable(typeof(WidthStats))]
[JsonSerializable(typeof(LathPayload))]
[JsonSerializable(typeof(FramePayload))]
[JsonSerializable(typeof(WebInfo))]
[JsonSerializable(typeof(ChebyshevInfo))]
[JsonSerializable(typeof(AagOptions))]
[JsonSerializable(typeof(AagPayload))]
[JsonSerializable(typeof(LathAllPayload))]
[JsonSerializable(typeof(FrameOptions))]
[JsonSerializable(typeof(KineticsOptions))]
[JsonSerializable(typeof(KineticsPayload))]
[JsonSerializable(typeof(KitOptions))]
[JsonSerializable(typeof(KitPayload))]
internal partial class MiteJson : JsonSerializerContext { }

// ---------------------------------------------------------------------------
// API
// ---------------------------------------------------------------------------

public static partial class MiteApi
{
    /// <summary>
    /// Percent-done reports of a long solve to the page (worker.js forwards them to the status line as
    /// "pressing flat 42 %"): Nielsen 1993's 10-second limit asks for a percent-done indicator and a way to
    /// interrupt (the app's Stop restarts the worker); Myers 1985 for the percentage. Imported from the
    /// "mite" module that worker.js registers; a page without it gets nothing.
    /// </summary>
    [JSImport("progress", "mite")]
    internal static partial void ProgressToPage(double fraction, string stage);

    private static bool _progressBound = true;
    private static void Report(double fraction, string stage)
    {
        if (!_progressBound) return;
        try { ProgressToPage(fraction, stage); } catch (Exception) { _progressBound = false; }
    }
    private static readonly ProgressHandler PageProgress = Report;
    /// <summary>The page's progress mapped into [from, to] under one stage word (a stage of a longer operation).</summary>
    private static ProgressHandler Window(string stage, double from, double to) => (f, _) => Report(from + (to - from) * Math.Max(0, Math.Min(1, f)), stage);

    private static MeshData? _mesh;
    private static MeshProjection? _proj;
    private static PrincipalCurvature.Result? _pc;
    private static int _pcRadius = -1;
    private static List<Vec3d[]> _famA = new();
    private static List<Vec3d[]> _famB = new();
    private static List<Vec3d[]> _famG = new();
    private static AsymptoticWeb.Result? _web;

    [JSExport]
    public static string Version() => "Mite.Core " + typeof(MeshData).Assembly.GetName().Version;

    // ---- Mesh ------------------------------------------------------------

    [JSExport]
    public static string Shape(string name, double p1, double p2, double p3, int resolution)
    {
        var sw = Stopwatch.StartNew();
        var mesh = AnalyticShapes.Build(name, p1, p2, p3, resolution);
        return SetMesh(mesh, 0, 0, sw);
    }

    /// <summary>Loads a triangle/quad soup: flat xyz vertices and flat face indices (3 per face).</summary>
    [JSExport]
    public static string LoadMesh([JSMarshalAs<JSType.Array<JSType.Number>>] double[] vertices,
        [JSMarshalAs<JSType.Array<JSType.Number>>] int[] triangles, bool weld)
    {
        var sw = Stopwatch.StartNew();
        int nv = vertices.Length / 3;
        var v = new Vec3d[nv];
        for (int i = 0; i < nv; i++) v[i] = new Vec3d(vertices[3 * i], vertices[3 * i + 1], vertices[3 * i + 2]);
        int nf = triangles.Length / 3;
        var f = new int[nf][];
        for (int i = 0; i < nf; i++) f[i] = new[] { triangles[3 * i], triangles[3 * i + 1], triangles[3 * i + 2] };
        var mesh = new MeshData(v, f);
        int welded = 0, removed = 0;
        if (weld)
        {
            var r = MeshCleanup.Compute(mesh);
            mesh = r.Mesh;
            welded = r.WeldedVertices;
            removed = r.RemovedDegenerateFaces + r.RemovedDuplicateFaces;
        }
        return SetMesh(mesh, welded, removed, sw);
    }

    private static string SetMesh(MeshData mesh, int welded, int removed, Stopwatch sw)
    {
        _mesh = mesh.ToTriangulated();
        _proj = new MeshProjection(_mesh);
        _pc = null; _pcRadius = -1;
        _famA = new(); _famB = new(); _famG = new(); _web = null;
        var (mn, mx) = _mesh.BoundingBox();
        int boundary = 0;
        foreach (bool b in _mesh.BuildBoundaryVertexFlags()) if (b) boundary++;
        var s = new MeshStats
        {
            Vertices = _mesh.VertexCount, Faces = _mesh.FaceCount,
            Min = new[] { mn.X, mn.Y, mn.Z }, Max = new[] { mx.X, mx.Y, mx.Z },
            AvgEdge = _proj.AverageEdgeLength, Welded = welded, RemovedFaces = removed,
            BoundaryVertices = boundary, Ms = sw.ElapsedMilliseconds
        };
        return JsonSerializer.Serialize(s, MiteJson.Default.MeshStats);
    }

    [JSExport]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    public static double[] Vertices()
    {
        if (_mesh == null) return Array.Empty<double>();
        var o = new double[_mesh.VertexCount * 3];
        for (int i = 0; i < _mesh.VertexCount; i++) { var p = _mesh.Vertices[i]; o[3 * i] = p.X; o[3 * i + 1] = p.Y; o[3 * i + 2] = p.Z; }
        return o;
    }

    [JSExport]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    public static int[] Triangles()
    {
        if (_mesh == null) return Array.Empty<int>();
        var o = new int[_mesh.FaceCount * 3];
        for (int i = 0; i < _mesh.FaceCount; i++) { var f = _mesh.Faces[i]; o[3 * i] = f[0]; o[3 * i + 1] = f[1]; o[3 * i + 2] = f[2]; }
        return o;
    }

    [JSExport]
    public static int NearestVertex(double x, double y, double z) =>
        _proj == null ? -1 : _proj.NearestVertexGlobal(new Vec3d(x, y, z));

    // ---- Curvature -------------------------------------------------------

    private static PrincipalCurvature.Result Pc(int radius)
    {
        if (_mesh == null) throw new InvalidOperationException("No mesh loaded.");
        if (_pc == null || _pcRadius != radius) { _pc = PrincipalCurvature.Compute(_mesh, radius); _pcRadius = radius; }
        return _pc.Value;
    }

    [JSExport]
    public static string Curvature(int radius, double umbilicTolerance)
    {
        var sw = Stopwatch.StartNew();
        var pc = Pc(Math.Max(1, radius));
        var K = GaussianCurvature.Compute(_mesh!);
        var H = MeanCurvature.Compute(_mesh!).Values;
        var field = AsymptoticCurves.ComputeDirections(pc, _mesh, 15.0);
        int anti = 0; foreach (bool e in field.Exists) if (e) anti++;
        // isolated umbilics: the index of the direction field per face; opposite
        // pairs within two mesh edges are facet noise and cancel
        var located = Umbilics.Locate(_mesh!, pc, 2 * _proj!.AverageEdgeLength);
        var p = new CurvaturePayload
        {
            K1 = pc.K1, K2 = pc.K2, K = K, H = H,
            D1 = Flat(pc.D1), D2 = Flat(pc.D2), Normals = Flat(pc.Normals),
            Umbilics = Umbilics.Find(pc, umbilicTolerance > 0 ? umbilicTolerance : 0.05),
            UmbilicPoints = Flat(located.Select(d => d.Point).ToArray()), UmbilicIndex = located.Select(d => d.Index).ToArray(),
            Anticlastic = anti, Ms = sw.ElapsedMilliseconds
        };
        return JsonSerializer.Serialize(p, MiteJson.Default.CurvaturePayload);
    }

    // ---- Nets ------------------------------------------------------------

    [JSExport]
    public static string Net(string kind, string optionsJson)
    {
        var sw = Stopwatch.StartNew();
        if (_mesh == null || _proj == null) throw new InvalidOperationException("No mesh loaded.");
        var o = JsonSerializer.Deserialize(optionsJson, MiteJson.Default.NetOptions) ?? new NetOptions();
        var warnings = new List<string>();
        var a = new List<Vec3d[]>();
        var b = new List<Vec3d[]>();
        double resolvedSpacing = 0, resolvedStep = 0;
        bool crossFamilies = true;
        WebInfo? webInfo = null;
        ChebyshevInfo? chebInfo = null;
        var curveLevels = new List<double>();
        double[] levelValues = Array.Empty<double>();
        var diagonals = new List<Vec3d[]>();
        _web = null;

        int seed = o.Seed >= 0 && o.Seed < _mesh.VertexCount ? o.Seed : -1;
        var dir = new Vec3d(o.Direction[0], o.Direction[1], o.Direction[2]);
        if (dir.LengthSquared < 1e-20) dir = new Vec3d(1, 0, 0);
        // Layout 4: a guide curve — the app has no curve drawing, so the guide
        // is the horizontal section of the mesh through the seed (the longest
        // level-set component of z there), the "projected curve" of the Studio X
        // origin-point strategies; nodes every Spacing along it, both families
        // through every node (Schling's layout)
        Vec3d[]? guide = null;
        if (o.Layout == 4 && kind != "chebyshev" && kind != "isocurves")
        {
            int gs = seed >= 0 ? seed : _proj.NearestVertexGlobal(Centroid(_mesh));
            var zs = new double[_mesh.VertexCount];
            for (int i = 0; i < zs.Length; i++) zs[i] = _mesh.Vertices[i].Z;
            double level = _mesh.Vertices[gs].Z;
            double zmin = zs.Min(), zmax = zs.Max();
            level = Math.Min(zmax - 1e-3 * (zmax - zmin), Math.Max(zmin + 1e-3 * (zmax - zmin), level));
            var comps = MeshIsocurves.Compute(_mesh, zs, new[] { level })[0];
            if (comps.Count > 0)
            {
                guide = comps.OrderByDescending(ArcLength).First();
                if (guide.Length < 2 || ArcLength(guide) < 2 * o.Spacing) guide = null;
            }
            if (guide == null) warnings.Add("No horizontal section through the seed is long enough for a guide; move the seed or lower the spacing.");
        }
        EvenlySpacedNet.Options Opts() => new EvenlySpacedNet.Options
        {
            Spacing = o.Spacing, StepSize = o.Step, Continuous = o.Continuous, MaxCurves = Math.Max(1, o.MaxCurves),
            JacobiSeeding = o.Jacobi, FromBorder = o.FromBorder, BorderAngle = o.BorderAngle,
            Layout = o.Layout == 1 ? NetLayout.WebBorder : o.Layout == 2 ? NetLayout.WebCross : NetLayout.Fill,
            Guide = guide
        };
        List<Vec3d> guideNodes = new List<Vec3d>();

        switch (kind)
        {
            case "asymptotic":
            {
                var pc = Pc(2);
                var field = AsymptoticCurves.ComputeDirections(pc, _mesh, o.MinAngle);
                int anti = 0; foreach (bool e in field.Exists) if (e) anti++;
                if (anti == 0) { warnings.Add(o.MinAngle > 0 ? $"No usable anticlastic region: nowhere do the asymptotic families cross at more than {o.MinAngle:0}° (lower MinAngle or pick a more saddle-shaped surface)." : "No anticlastic region (K < 0): asymptotic curves do not exist on this shape."); break; }
                int s = seed >= 0 && field.Exists[seed] ? seed : -1;
                if (o.Layout == 3)
                {
                    var w = AsymptoticWeb.Build(_mesh, pc, seed, new AsymptoticWeb.Options { Spacing = o.Spacing, StepSize = o.Step, MinCrossingAngle = Math.Min(o.MinAngle, 10), Symmetry = o.Symmetry });
                    _web = w;
                    a = w.A; b = w.B;
                    resolvedSpacing = w.Spacing; resolvedStep = w.Step;
                    webInfo = new WebInfo
                    {
                        Nodes = w.Nodes.Count, Quads = w.Quads.Count, Rays = w.Rays, Singular = w.Singular,
                        Symmetry = w.SymmetryOrder == int.MaxValue ? -1 : w.SymmetryOrder, Rotational = w.RotationalWeb,
                        SymmetryError = w.SymmetryError, DiagonalError = w.DiagonalGeodesicError,
                        NodePoints = Flat(w.Nodes.ToArray()), Seed = new[] { w.Seed.X, w.Seed.Y, w.Seed.Z }, Notes = w.Notes.ToArray()
                    };
                    for (int i = 0; i < w.Diagonals.Count; i++) if (w.DiagonalFamily[i] == 0) diagonals.Add(w.Diagonals[i]);
                    break;
                }
                var oa = Opts(); var ob = Opts();
                a = EvenlySpacedNet.TraceField(_mesh, field.Family1, field.Exists, s, oa, field.Family2);
                b = EvenlySpacedNet.TraceField(_mesh, field.Family2, field.Exists, s, ob, field.Family1);
                resolvedSpacing = oa.ResolvedSpacing; resolvedStep = oa.ResolvedStepSize;
                if (oa.ReachedMaxCurves || ob.ReachedMaxCurves) warnings.Add("MaxCurves reached; raise it or the spacing.");
                if (anti < _mesh.VertexCount) warnings.Add($"{anti} of {_mesh.VertexCount} vertices are usable anticlastic region (families crossing at ≥ {o.MinAngle:0}°); curves end where the families collapse near K = 0.");
                break;
            }
            case "conjugate":
            {
                var oa = Opts();
                var r = ConjugateNet.Trace(_mesh, seed, oa);
                a = r.FamilyA; b = r.FamilyB;
                resolvedSpacing = oa.ResolvedSpacing; resolvedStep = oa.ResolvedStepSize;
                break;
            }
            case "geodesic":
            {
                var oa = Opts();
                int s = seed >= 0 ? seed : _proj.NearestVertexGlobal(Centroid(_mesh));
                a = EvenlySpacedNet.TraceGeodesics(_mesh, s, dir, oa);
                resolvedSpacing = oa.ResolvedSpacing; resolvedStep = oa.ResolvedStepSize;
                crossFamilies = false;
                if (oa.ReachedMaxCurves) warnings.Add("MaxCurves reached; raise it or the spacing.");
                break;
            }
            case "geodesicBoth":
            {
                var oa = Opts(); var ob = Opts();
                int s = seed >= 0 ? seed : _proj.NearestVertexGlobal(Centroid(_mesh));
                var hit = _proj.ClosestPoint(_mesh.Vertices[s], s);
                var d1 = dir - Vec3d.Dot(dir, hit.SmoothNormal) * hit.SmoothNormal;
                if (d1.LengthSquared < 1e-20) d1 = Vec3d.Cross(hit.SmoothNormal, new Vec3d(0, 0, 1));
                d1 = d1.Normalized();
                double ang = o.AngleDeg * Math.PI / 180.0;
                var d2 = (Math.Cos(ang) * d1 + Math.Sin(ang) * Vec3d.Cross(hit.SmoothNormal, d1).Normalized()).Normalized();
                // seeded on the border, the two families leave it symmetrically about
                // the border angle, ± half the family angle, so they cross instead of coinciding
                if (o.FromBorder || oa.Layout == NetLayout.WebBorder) { oa.BorderAngle = o.BorderAngle + 0.5 * o.AngleDeg; ob.BorderAngle = o.BorderAngle - 0.5 * o.AngleDeg; }
                a = EvenlySpacedNet.TraceGeodesics(_mesh, s, d1, oa);
                b = EvenlySpacedNet.TraceGeodesics(_mesh, s, d2, ob);
                resolvedSpacing = oa.ResolvedSpacing; resolvedStep = oa.ResolvedStepSize;
                break;
            }
            case "streamMax":
            case "streamMin":
            {
                var pc = Pc(2);
                var oa = Opts();
                a = EvenlySpacedNet.TraceField(_mesh, kind == "streamMax" ? pc.D1 : pc.D2, null, seed, oa);
                resolvedSpacing = oa.ResolvedSpacing; resolvedStep = oa.ResolvedStepSize;
                crossFamilies = false;
                break;
            }
            case "chebyshev":
            {
                int s = seed >= 0 ? seed : _proj.NearestVertexGlobal(Centroid(_mesh));
                double L = o.EdgeLength > 0 ? o.EdgeLength : 4 * _proj.AverageEdgeLength;
                var r = ChebyshevNet.Compute(_mesh, s, dir, new ChebyshevNet.Options
                {
                    EdgeLength = L, CountU = Math.Max(1, o.Count), CountV = Math.Max(1, o.Count), Angle = o.AngleDeg * Math.PI / 180.0
                });
                int nu = r.Points.GetLength(0), nv = r.Points.GetLength(1);
                int valid = 0;
                for (int i = 0; i < nu; i++)
                {
                    var l = new List<Vec3d>();
                    for (int j = 0; j < nv; j++) if (r.Valid[i, j]) { l.Add(r.Points[i, j]); valid++; } else { if (l.Count > 1) a.Add(l.ToArray()); l.Clear(); }
                    if (l.Count > 1) a.Add(l.ToArray());
                }
                for (int j = 0; j < nv; j++)
                {
                    var l = new List<Vec3d>();
                    for (int i = 0; i < nu; i++) if (r.Valid[i, j]) l.Add(r.Points[i, j]); else { if (l.Count > 1) b.Add(l.ToArray()); l.Clear(); }
                    if (l.Count > 1) b.Add(l.ToArray());
                }
                resolvedSpacing = L;
                if (valid < nu * nv) warnings.Add($"{nu * nv - valid} of {nu * nv} nodes left the mesh (ragged border).");
                chebInfo = ChebyshevAngleMap(r);
                break;
            }
            case "isocurves":
            {
                var pc = Pc(2);
                double[] values = o.Field switch
                {
                    "H" => MeanCurvature.Compute(_mesh).Values,
                    "k1" => pc.K1,
                    "k2" => pc.K2,
                    "z" => _mesh.Vertices.Select(p => p.Z).ToArray(),
                    _ => GaussianCurvature.Compute(_mesh)
                };
                double lo = values.Min(), hi = values.Max();
                int n = Math.Max(1, o.Levels);
                var levels = new List<double>();
                for (int i = 1; i <= n; i++) levels.Add(lo + (hi - lo) * i / (n + 1));
                var iso = MeshIsocurves.Compute(_mesh, values, levels);
                for (int k = 0; k < iso.Count; k++) foreach (var c in iso[k]) { a.Add(c); curveLevels.Add(levels[k]); }
                levelValues = levels.ToArray();
                crossFamilies = false;
                break;
            }
            default:
                throw new ArgumentException("Unknown net kind: " + kind);
        }

        _famA = a; _famB = b; _famG = new();
        var all = a.Concat(b).ToList();
        bool[]? regionMask = kind == "asymptotic" ? AsymptoticCurves.ComputeDirections(Pc(2), _mesh, o.MinAngle).Exists : null;
        if (guide != null)
        {
            var nodes = EvenlySpacedNet.GuideSeeds(_proj, guide, resolvedSpacing > 0 ? resolvedSpacing : o.Spacing, default, -1, Vec3d.Zero);
            guideNodes = nodes.Select(n => n.pos).ToList();
        }
        var payload = new NetPayload
        {
            Kind = kind, A = ToJagged(a), B = ToJagged(b), CountA = a.Count, CountB = b.Count,
            Guide = guide == null ? Array.Empty<double[]>() : guide.Select(q => new[] { q.X, q.Y, q.Z }).ToArray(),
            GuideNodes = guideNodes.SelectMany(q => new[] { q.X, q.Y, q.Z }).ToArray(),
            MinLength = all.Count > 0 ? all.Min(ArcLength) : 0, MaxLength = all.Count > 0 ? all.Max(ArcLength) : 0,
            ResolvedSpacing = resolvedSpacing, ResolvedStep = resolvedStep,
            Warnings = warnings.ToArray(), G = ToJagged(diagonals), Web = webInfo,
            Chebyshev = chebInfo, CurveLevels = curveLevels.ToArray(), LevelValues = levelValues
        };
        payload.Ends = EndStatistics(all, regionMask, out var endPts, out var endCls);
        if (webInfo != null)
        {
            // a web's laths end on the border, at the K = 0 line, or at their last
            // node (tails shorter than a third of the spacing are cut there)
            for (int i = 0; i < endCls.Length; i++) if (endCls[i] >= 2) endCls[i] = 0;
            payload.Ends.Border += payload.Ends.OnCurve + payload.Ends.Floating;
            payload.Ends.OnCurve = 0; payload.Ends.Floating = 0;
        }
        payload.EndPoints = endPts; payload.EndClasses = endCls;
        payload.Widths = StripWidths(a, b, resolvedSpacing > 0 ? resolvedSpacing : o.Spacing);
        if (crossFamilies && a.Count > 0 && b.Count > 0)
        {
            var xs = NetIntersections.Find(a, b, webInfo != null ? 0.3 * _proj.AverageEdgeLength : 0.0);
            // the rays of a singular web meet at the seed: not a crossing
            if (_web != null && _web.Singular) xs = xs.Where(x => (x.Point - _web.Seed).Length > 0.05 * _web.Spacing).ToList();
            var angles = new List<double>();
            foreach (var x in xs)
            {
                var ta = NetIntersections.TangentAt(a, x, false); var tb = NetIntersections.TangentAt(b, x, true);
                angles.Add(Math.Acos(Math.Min(1, Math.Abs(Vec3d.Dot(ta, tb)))) * 180 / Math.PI);
            }
            var pts = new double[xs.Count * 3];
            for (int i = 0; i < xs.Count; i++) { pts[3 * i] = xs[i].Point.X; pts[3 * i + 1] = xs[i].Point.Y; pts[3 * i + 2] = xs[i].Point.Z; }
            payload.Crossings = new CrossingStats
            {
                Count = xs.Count, MinAngle = angles.Count > 0 ? angles.Min() : 0, MaxAngle = angles.Count > 0 ? angles.Max() : 0,
                MaxGap = xs.Count > 0 ? xs.Max(x => x.Gap) : 0, Points = pts,
                TJunctions = webInfo != null ? 0 : NetIntersections.FindAll(a, b).Count(x => x.IsTJunction)
            };
            var hist = new int[9];
            foreach (double ang in angles) hist[Math.Min(8, (int)Math.Floor(ang / 10.0))]++;
            payload.AngleHistogram = hist;
        }
        payload.Ms = sw.ElapsedMilliseconds;
        return JsonSerializer.Serialize(payload, MiteJson.Default.NetPayload);
    }

    /// <summary>Nodes, shear angles, cells and Hazzidakis integrals of a Chebyshev net for the angle map.</summary>
    private static ChebyshevInfo ChebyshevAngleMap(ChebyshevNet.Result r)
    {
        int nu = r.Points.GetLength(0), nv = r.Points.GetLength(1);
        var index = new int[nu, nv];
        var nodes = new List<double>(); var angles = new List<double>();
        var w = ChebyshevNet.ShearAngles(r);
        double minA = double.MaxValue, maxA = double.MinValue;
        for (int i = 0; i < nu; i++)
            for (int j = 0; j < nv; j++)
            {
                index[i, j] = -1;
                if (!r.Valid[i, j]) continue;
                index[i, j] = nodes.Count / 3;
                var p = r.Points[i, j]; nodes.Add(p.X); nodes.Add(p.Y); nodes.Add(p.Z);
                double ang = w[i, j];
                angles.Add(double.IsNaN(ang) ? -1 : ang);
                if (!double.IsNaN(ang)) { minA = Math.Min(minA, ang); maxA = Math.Max(maxA, ang); }
            }
        var k = ChebyshevNet.CellCurvature(r);
        var quads = new List<int>(); var cellK = new List<double>(); var cellA = new List<double>();
        double total = 0;
        for (int i = 0; i + 1 < nu; i++)
            for (int j = 0; j + 1 < nv; j++)
            {
                if (double.IsNaN(k[i, j])) continue;
                quads.Add(index[i, j]); quads.Add(index[i + 1, j]); quads.Add(index[i + 1, j + 1]); quads.Add(index[i, j + 1]);
                cellK.Add(k[i, j]); cellA.Add(ChebyshevNet.CellArea(r, i, j)); total += k[i, j];
            }
        return new ChebyshevInfo
        {
            Nodes = nodes.ToArray(), Angles = angles.ToArray(), Quads = quads.ToArray(),
            CellCurvature = cellK.ToArray(), CellArea = cellA.ToArray(),
            MinAngle = angles.Count > 0 && minA <= maxA ? minA : 0, MaxAngle = angles.Count > 0 && minA <= maxA ? maxA : 0,
            TotalCurvature = total, NodeCount = nodes.Count / 3, CellCount = cellK.Count
        };
    }

    // ---- Lath --------------------------------------------------------------

    [JSExport]
    public static string Lath([JSMarshalAs<JSType.Array<JSType.Number>>] double[] polyline,
        double width, double thickness, bool upright, double maxStrain, bool sweep, int shape)
    {
        var sw = Stopwatch.StartNew();
        if (_proj == null) throw new InvalidOperationException("No mesh loaded.");
        var line = Unflat(polyline);
        // 0 = rectangle width × thickness, 1 = round bar of diameter width — the strain
        // check and the sweep read the same profile (unroll keeps the rectangle's band)
        var profile = shape == 1 ? LathProfile.Round(width, 24) : new LathProfile(width, thickness, upright);
        var la = LathAnalysis.Analyze(_proj, line, new LathAnalysis.Options
        {
            Profile = profile, MaxStrain = maxStrain > 0 ? maxStrain : 0.005
        });
        var arc = new double[line.Length];
        for (int i = 1; i < line.Length; i++) arc[i] = arc[i - 1] + (line[i] - line[i - 1]).Length;
        var p = new LathPayload
        {
            Arc = arc, Kn = la.NormalCurvature, Kg = la.GeodesicCurvature, Tg = la.GeodesicTorsion,
            Utilization = la.Utilization, MaxUtilization = la.MaxUtilization, Buildable = la.Buildable,
            Length = arc[arc.Length - 1]
        };
        var un = StripUnroll.Unroll(_proj, line, new LathProfile(width, thickness, upright));
        if (un.HasValue)
        {
            p.UnrollA = un.Value.EdgeA.Select(q => new[] { q.X, q.Y }).ToArray();
            p.UnrollB = un.Value.EdgeB.Select(q => new[] { q.X, q.Y }).ToArray();
            p.UnrollCenter = un.Value.Centerline.Select(q => new[] { q.X, q.Y }).ToArray();
            p.FlatLength = ArcLength(un.Value.Centerline);
            p.Bow = un.Value.Centerline.Max(q => q.Y) - un.Value.Centerline.Min(q => q.Y);
        }
        if (sweep)
        {
            var s = StripSweep.Sweep(_proj, line, profile);
            if (s.HasValue)
            {
                var m = s.Value.Mesh.ToTriangulated();
                p.SweepVertices = Flat(m.Vertices);
                var f = new int[m.FaceCount * 3];
                for (int i = 0; i < m.FaceCount; i++) { f[3 * i] = m.Faces[i][0]; f[3 * i + 1] = m.Faces[i][1]; f[3 * i + 2] = m.Faces[i][2]; }
                p.SweepFaces = f;
            }
        }
        p.Ms = sw.ElapsedMilliseconds;
        return JsonSerializer.Serialize(p, MiteJson.Default.LathPayload);
    }

    /// <summary>The joints of the current laths: every crossing between two different families.</summary>
    private static List<(int fa, int fb, NetIntersections.Crossing x, Vec3d ta, Vec3d tb)> JointCrossings()
    {
        var fams = new[] { _famA, _famB, _famG };
        var all = new List<(int, int, NetIntersections.Crossing, Vec3d, Vec3d)>();
        foreach (var (fa, fb) in new[] { (0, 1), (0, 2), (1, 2) })
        {
            if (fams[fa].Count == 0 || fams[fb].Count == 0) continue;
            foreach (var x in NetIntersections.Find(fams[fa], fams[fb]))
            {
                // the rays of a singular web meet at the seed: a hub, not a crossing of two
                if (_web != null && _web.Singular && (x.Point - _web.Seed).Length < 0.05 * _web.Spacing) continue;
                all.Add((fa, fb, x, NetIntersections.TangentAt(fams[fa], x, false), NetIntersections.TangentAt(fams[fb], x, true)));
            }
        }
        return all;
    }

    /// <summary>Direction of a lath at a point of it: its segment's, and at a station, where it turns, the mean of the two segments'.</summary>
    private static Vec3d Heading(Vec3d[] line, int segment, double param)
    {
        Vec3d Dir(int s) => (line[s + 1] - line[s]).Normalized();
        var d = Dir(segment);
        int other = param < 1e-3 ? segment - 1 : param > 1 - 1e-3 ? segment + 1 : -1;
        if (other < 0 || other + 1 >= line.Length || (line[other + 1] - line[other]).Length < 1e-12) return d;
        return (d + Dir(other)).Normalized();
    }

    /// <summary>Where the laths cross, for the marks on their cutting patterns.</summary>
    [JSExport]
    public static string Joints()
    {
        if (_proj == null) throw new InvalidOperationException("No mesh loaded.");
        var js = JointCrossings(); var fams = new[] { _famA, _famB, _famG };
        var along = new double[js.Count]; var acrossA = new double[js.Count]; var acrossB = new double[js.Count];
        for (int i = 0; i < js.Count; i++)
        {
            var (fa, fb, x, _, _) = js[i];
            var ta = Heading(fams[fa][x.CurveA], x.SegmentA, x.ParamA); var tb = Heading(fams[fb][x.CurveB], x.SegmentB, x.ParamB);
            var n = _proj.ClosestPoint(x.Point, _proj.NearestVertexGlobal(x.Point)).SmoothNormal;
            along[i] = Vec3d.Dot(ta, tb);
            acrossA[i] = Vec3d.Dot(tb, Vec3d.Cross(n, ta).Normalized()); // the side Strip Unroll calls B
            acrossB[i] = Vec3d.Dot(ta, Vec3d.Cross(n, tb).Normalized());
        }
        return JsonSerializer.Serialize(new JointsPayload
        {
            FamilyA = js.Select(j => j.fa).ToArray(), CurveA = js.Select(j => j.x.CurveA).ToArray(), SegmentA = js.Select(j => j.x.SegmentA).ToArray(), ParamA = js.Select(j => j.x.ParamA).ToArray(),
            FamilyB = js.Select(j => j.fb).ToArray(), CurveB = js.Select(j => j.x.CurveB).ToArray(), SegmentB = js.Select(j => j.x.SegmentB).ToArray(), ParamB = js.Select(j => j.x.ParamB).ToArray(),
            Along = along, AcrossA = acrossA, AcrossB = acrossB
        }, MiteJson.Default.JointsPayload);
    }

    // ---- AAG: geodesic diagonals by optimisation --------------------------------

    /// <summary>Includes (or drops) the geodesic diagonals of the current symmetric web as a third lath family.</summary>
    [JSExport]
    public static int UseDiagonals(bool on)
    {
        _famG = new();
        if (on && _web != null)
            for (int i = 0; i < _web.Diagonals.Count; i++) if (_web.DiagonalFamily[i] == 0) _famG.Add(_web.Diagonals[i]);
        return _famG.Count;
    }

    [JSExport]
    public static string Aag(string optionsJson)
    {
        var sw = Stopwatch.StartNew();
        var p = new AagPayload();
        if (_mesh == null || _web == null || _web.Nodes.Count == 0) { p.Error = "Trace a symmetric asymptotic web first."; return JsonSerializer.Serialize(p, MiteJson.Default.AagPayload); }
        var o = JsonSerializer.Deserialize(optionsJson, MiteJson.Default.AagOptions) ?? new AagOptions();
        try
        {
            var r = AagWeb.Optimize(_mesh, _web, new AagWeb.Options { Iterations = Math.Max(1, o.Iterations), Proximity = o.Proximity, GeodesicFamily = o.Family });
            p.A = ToJagged(r.A); p.B = ToJagged(r.B); p.G = ToJagged(r.G);
            p.StarError = r.StarError; p.InitialStarError = r.InitialStarError;
            p.GeodesicError = r.GeodesicError; p.InitialGeodesicError = r.InitialGeodesicError;
            p.MaxDeviation = r.MaxDeviation; p.MeanDeviation = r.MeanDeviation; p.Iterations = r.Iterations;
            // the optimised web becomes the current net (laths, frame)
            _famA = r.A; _famB = r.B; _famG = r.G;
        }
        catch (Exception ex) { p.Error = ex.Message; }
        p.Ms = sw.ElapsedMilliseconds;
        return JsonSerializer.Serialize(p, MiteJson.Default.AagPayload);
    }

    // ---- panels: the faces of the net and their planarity --------------------------

    /// <summary>
    /// The panels between the laths of the current net (Net Topology → NetFaces) with
    /// their planarity, and optionally the panel mesh planarized (Planarize Mesh). A
    /// conjugate net — curvature lines — gives panels planar to second order, an
    /// asymptotic net the skewest ones (Liu et al. 2006).
    /// </summary>
    [JSExport]
    public static string Panels(string optionsJson)
    {
        var sw = Stopwatch.StartNew();
        var p = new PanelPayload();
        var o = JsonSerializer.Deserialize(optionsJson, MiteJson.Default.PanelOptions) ?? new PanelOptions();
        if (_mesh == null || _proj == null || _famA.Count == 0) { p.Error = "Trace a net first."; return JsonSerializer.Serialize(p, MiteJson.Default.PanelPayload); }
        try
        {
            List<Vec3d[]> a = _famA, b = _famB;
            if (o.Diagonals && _famG.Count > 0) { b = b.Concat(_famG).ToList(); }
            if (b.Count == 0) { p.Error = "One family of curves alone bounds no panels: trace a two-family net."; return JsonSerializer.Serialize(p, MiteJson.Default.PanelPayload); }
            var xs = NetIntersections.FindAll(a, b, _web != null ? 0.3 * _proj.AverageEdgeLength : 0.0);
            var topo = NetTopology.Build(a, b, xs);
            var faces = NetFaces.Build(topo, _mesh);
            var mesh = faces.ToMesh(out var nodeOf);
            p.Vertices = Flat(mesh.Vertices); p.Faces = mesh.Faces;
            p.Planarity = faces.Faces.Select(f => f.Planarity).ToArray();
            p.Deviation = faces.Faces.Select(f => f.Deviation).ToArray();
            p.Quads = faces.Quads; p.Triangles = faces.Triangles; p.Polygons = faces.Polygons;
            p.Nodes = faces.NodeCount; p.Edges = faces.EdgeCount; p.Tails = faces.Tails; p.Loops = faces.OuterLoops;
            p.MeanPlanarity = faces.MeanPlanarity; p.MaxPlanarity = faces.MaxPlanarity; p.MaxDeviation = faces.MaxDeviation;
            p.PlanarShare = faces.Faces.Count > 0 ? faces.Faces.Count(f => f.Planarity <= 0.01) / (double)faces.Faces.Count : 0;
            p.TotalArea = faces.TotalArea;
            if (o.Planarize && mesh.FaceCount > 0)
            {
                var fixedV = new bool[mesh.VertexCount];
                if (o.FixBorder)
                {
                    // boundary nodes: those on an edge that bounds only one panel
                    var edgeFaces = new Dictionary<(int, int), int>();
                    foreach (var f in mesh.Faces)
                        for (int k = 0; k < f.Length; k++)
                        {
                            int u = f[k], v = f[(k + 1) % f.Length];
                            var key = u < v ? (u, v) : (v, u);
                            edgeFaces[key] = edgeFaces.TryGetValue(key, out int c) ? c + 1 : 1;
                        }
                    foreach (var kv in edgeFaces) if (kv.Value == 1) { fixedV[kv.Key.Item1] = true; fixedV[kv.Key.Item2] = true; }
                }
                p.FixedNodes = fixedV.Count(f => f);
                var r = Planarization.Compute(mesh, fixedV, new Planarization.Options { MaxIterations = Math.Max(1, o.Iterations), Tolerance = 1e-7 * _proj.AverageEdgeLength });
                var planar = new MeshData(r.Vertices, mesh.Faces);
                p.PlanarizedVertices = Flat(r.Vertices);
                var pl = NetFaces.Planarity(planar);
                p.PlanarizedPlanarity = pl;
                p.PlanarizedMaxDeviation = r.FaceDeviations.Length > 0 ? r.FaceDeviations.Max() : 0;
                p.PlanarizedMeanPlanarity = pl.Length > 0 ? pl.Average() : 0;
                p.PlanarizeIterations = r.Iterations;
                double maxMove = 0, sumMove = 0, off = 0;
                for (int i = 0; i < mesh.VertexCount; i++)
                {
                    double d = (r.Vertices[i] - mesh.Vertices[i]).Length;
                    maxMove = Math.Max(maxMove, d); sumMove += d;
                    off = Math.Max(off, (_proj.ClosestPointGlobal(r.Vertices[i]).Point - r.Vertices[i]).Length);
                }
                p.MaxMove = maxMove; p.MeanMove = mesh.VertexCount > 0 ? sumMove / mesh.VertexCount : 0; p.MaxOffSurface = off;
            }
        }
        catch (Exception ex) { p.Error = ex.Message; }
        p.Ms = sw.ElapsedMilliseconds;
        return JsonSerializer.Serialize(p, MiteJson.Default.PanelPayload);
    }

    // ---- every lath with one section ---------------------------------------------

    /// <summary>
    /// Strain check of every lath of the current net with one section (A and B
    /// upright when the net is asymptotic, flat otherwise; G flat), and
    /// optionally all laths swept as one solid.
    /// </summary>
    [JSExport]
    public static string LathAll(double width, double thickness, bool uprightAB, double maxStrain, int shape, bool sweep, int align)
    {
        var sw = Stopwatch.StartNew();
        var p = new LathAllPayload();
        if (_proj == null) return JsonSerializer.Serialize(p, MiteJson.Default.LathAllPayload);
        var laths = _famA.Concat(_famB).Concat(_famG).ToList();
        int nAB = _famA.Count + _famB.Count;
        var util = new double[laths.Count];
        var len = new double[laths.Count];
        var sv = new List<double>(); var sf = new List<int>();
        // A / B laths placed along the normal by align (0 out of the surface, 1 centred on it, 2 into it);
        // the flat G laths rest on the outer face of the A / B laths, where they cross them (Schling et al. 2022)
        var alignAB = align == 1 ? LathAlign.Centred : align == 2 ? LathAlign.Inside : LathAlign.Outside;
        LathProfile Profile(bool upright) => shape == 1 ? LathProfile.Round(width, 24) : new LathProfile(width, thickness, upright);
        var ab = Profile(uprightAB).WithAlign(alignAB);
        double gFloor = Math.Max(0, ab.FaceLow + (ab.NormalHigh - ab.NormalLow));
        for (int i = 0; i < laths.Count; i++)
        {
            var profile = i < nAB ? ab : Profile(false).WithOffset(_famG.Count > 0 ? gFloor : 0);
            var line = laths[i];
            len[i] = ArcLength(line);
            if (line.Length < 2) continue;
            try
            {
                var la = LathAnalysis.Analyze(_proj, line, new LathAnalysis.Options { Profile = profile, MaxStrain = maxStrain > 0 ? maxStrain : 0.005 });
                util[i] = la.MaxUtilization;
            }
            catch { util[i] = double.NaN; }
            if (sweep)
            {
                var s = StripSweep.Sweep(_proj, line, profile);
                if (s.HasValue)
                {
                    var m = s.Value.Mesh.ToTriangulated();
                    int baseV = sv.Count / 3;
                    foreach (var q in m.Vertices) { sv.Add(q.X); sv.Add(q.Y); sv.Add(q.Z); }
                    foreach (var f in m.Faces) { sf.Add(baseV + f[0]); sf.Add(baseV + f[1]); sf.Add(baseV + f[2]); }
                }
            }
        }
        p.Utilization = util; p.Length = len; p.TotalLength = len.Sum();
        p.MaxUtilization = util.Where(double.IsFinite).DefaultIfEmpty(0).Max();
        p.Buildable = util.Count(u => double.IsFinite(u) && u <= 1.0);
        p.SweepVertices = sv.ToArray(); p.SweepFaces = sf.ToArray();
        p.Ms = sw.ElapsedMilliseconds;
        return JsonSerializer.Serialize(p, MiteJson.Default.LathAllPayload);
    }

    // ---- Frame analysis of the last net -------------------------------------

    [JSExport]
    public static string Frame(string optionsJson)
    {
        var sw = Stopwatch.StartNew();
        var p = new FramePayload();
        var o = JsonSerializer.Deserialize(optionsJson, MiteJson.Default.FrameOptions) ?? new FrameOptions();
        if (_mesh == null || _proj == null || (_famA.Count + _famB.Count) == 0) { p.Error = "Trace a net first."; return JsonSerializer.Serialize(p, MiteJson.Default.FramePayload); }
        try
        {
            double s = o.ToMetres > 0 ? o.ToMetres : 1.0;
            double sampling = 2 * _proj.AverageEdgeLength;
            var famsModel = _famA.Concat(_famB).Concat(_famG).Select(l => ShortestPath.Resample(l, sampling)).ToList();
            int nA = _famA.Count, nB = _famB.Count;
            var laths = famsModel.Select(l => l.Select(q => q * s).ToArray()).ToList();
            var meshM = new MeshData(_mesh.Vertices.Select(q => q * s).ToArray(), _mesh.Faces);
            // joints: every crossing between different families (A×B, A×G, B×G)
            var joints = new List<Vec3d>();
            var A = famsModel.Take(nA).ToList(); var B = famsModel.Skip(nA).Take(nB).ToList(); var G = famsModel.Skip(nA + nB).ToList();
            joints.AddRange(NetIntersections.Find(A, B).Select(x => x.Point * s));
            if (G.Count > 0)
            {
                joints.AddRange(NetIntersections.Find(A, G).Select(x => x.Point * s));
                joints.AddRange(NetIntersections.Find(B, G).Select(x => x.Point * s));
            }
            // supports
            var ends = new List<Vec3d>();
            foreach (var l in famsModel)
                foreach (var e in new[] { l[0], l[^1] })
                {
                    var h = _proj.ClosestPoint(e, _proj.NearestVertexGlobal(e));
                    if (_proj.IsOnBoundary(h, 1e-3) || (h.Point - e).Length > 1e-6 * _proj.AverageEdgeLength) ends.Add(e);
                }
            var sup = new List<Vec3d>();
            if (o.Supports == "picked")
            {
                for (int i = 0; i + 2 < o.Picked.Length; i += 3) sup.Add(new Vec3d(o.Picked[i], o.Picked[i + 1], o.Picked[i + 2]));
            }
            else if (o.Supports == "lowest")
            {
                var (mn, mx) = _mesh.BoundingBox();
                double zCut = mn.Z + Math.Max(1e-9, o.LowestBand) * (mx.Z - mn.Z);
                var endsLow = ends.Where(e => e.Z <= zCut).ToList();
                // no lath end that low: the lowest vertices of the net
                if (endsLow.Count == 0) endsLow = famsModel.SelectMany(l => l).Where(q => q.Z <= zCut).ToList();
                sup = endsLow;
            }
            else sup = ends;
            if (sup.Count == 0) { p.Error = o.Supports == "picked" ? "Pick support points first (click lath ends or nodes with “pick supports” on)." : "No lath end lies on the border or at the lowest level, so there is nothing to support (closed surface?)."; return JsonSerializer.Serialize(p, MiteJson.Default.FramePayload); }
            var profile = o.Shape == 1 ? LathProfile.Round(o.Width * s, 24) : new LathProfile(o.Width * s, o.Thickness * s, true);
            var fr = FrameAnalysis.Compute(meshM, laths, joints, sup.Select(q => q * s).ToList(), profile, new Vec3d(0, 0, -o.LineLoad),
                new FrameAnalysis.Options
                {
                    E = o.E > 0 ? o.E : 11e9, AllowableStress = o.Allowable > 0 ? o.Allowable : 20e6,
                    Support = o.SupportType == 1 ? FrameAnalysis.SupportKind.Pinned : FrameAnalysis.SupportKind.Fixed,
                    JointRotationalStiffness = o.JointStiffness < 0 ? double.PositiveInfinity : o.JointStiffness,
                    Density = Math.Max(0, o.Density), AreaLoad = Math.Max(0, o.AreaLoad),
                    SnapTolerance = 0.0,
                });
            var util = new double[laths.Count];
            for (int e = 0; e < fr.ElementSource.Length; e++) { int c = fr.ElementSource[e].Curve; util[c] = Math.Max(util[c], fr.Utilization[e]); }
            // deformed laths: the frame's own polylines (joints inserted), in model units
            var nodeOf = new Dictionary<(int, int), int>();
            for (int n = 0; n < fr.NodeMap.Length; n++) foreach (var (c, i) in fr.NodeMap[n]) nodeOf.TryAdd((c, i), n);
            var deformed = new double[laths.Count][][];
            var disp = new List<double>();
            for (int c = 0; c < laths.Count; c++)
            {
                var pl = fr.Laths[c];
                deformed[c] = new double[pl.Length][];
                // map each frame polyline point to its node by position
                for (int i = 0; i < pl.Length; i++)
                {
                    int best = NearestIndex(fr.Nodes, pl[i]);
                    var d = fr.Displacements[best];
                    deformed[c][i] = new[] { pl[i].X / s, pl[i].Y / s, pl[i].Z / s, d.X / s, d.Y / s, d.Z / s };
                    disp.Add(d.Length);
                }
            }
            p.Nodes = fr.Nodes.Length; p.Elements = fr.Utilization.Length; p.Supports = fr.SupportNodeCount;
            p.MaxDisplacement = fr.MaxDisplacement; p.MaxUtilization = fr.MaxUtilization; p.LathUtilization = util;
            p.Deformed = deformed; p.Displacements = disp.ToArray();
            p.SupportPoints = fr.SupportNodes.SelectMany(n => new[] { fr.Nodes[n].X / s, fr.Nodes[n].Y / s, fr.Nodes[n].Z / s }).ToArray();
            p.TotalLoad = -fr.TotalLoad.Z;
            p.ReactionSum = fr.SupportNodes.Sum(n => fr.Reactions[n].Z);
            p.EquilibriumError = fr.EquilibriumError;
            p.Joints = fr.JointCount;
            p.MaxTorsion = fr.Torsion.DefaultIfEmpty(0).Max();
            p.FloatingLaths = fr.FloatingLaths.Length;
        }
        catch (Exception ex) { p.Error = ex.Message; }
        p.Ms = sw.ElapsedMilliseconds;
        return JsonSerializer.Serialize(p, MiteJson.Default.FramePayload);
    }

    private static int NearestIndex(Vec3d[] pts, Vec3d q)
    {
        int best = 0; double bd = double.MaxValue;
        for (int i = 0; i < pts.Length; i++) { double d = (pts[i] - q).LengthSquared; if (d < bd) { bd = d; best = i; } }
        return best;
    }

    // ---- Kinetics: the current asymptotic net as a scissor-jointed mechanism ------

    [JSExport]
    public static string Kinetics(string optionsJson)
    {
        var sw = Stopwatch.StartNew();
        var p = new KineticsPayload();
        var o = JsonSerializer.Deserialize(optionsJson, MiteJson.Default.KineticsOptions) ?? new KineticsOptions();
        if (_mesh == null || _proj == null || _famA.Count == 0 || _famB.Count == 0) { p.Error = "Trace an asymptotic net (two families) first."; return JsonSerializer.Serialize(p, MiteJson.Default.KineticsPayload); }
        try
        {
            var topo = NetTopology.Build(_famA, _famB, NetIntersections.FindAll(_famA, _famB, 0));
            var proj = _proj;
            var net = ScissorNet.FromTopology(topo, _famA.Count + _famB.Count, _famA.Count, 0, q => proj.ClosestPoint(q, proj.NearestVertexGlobal(q)).SmoothNormal);
            if (net.Nodes.Length > 900) { p.Error = $"{net.Nodes.Length} nodes is too many for the browser; raise the spacing (coarse) and run again."; return JsonSerializer.Serialize(p, MiteJson.Default.KineticsPayload); }
            var (mn, mx) = _mesh.BoundingBox();
            double size = (mx - mn).Length;
            var seedPt = _web != null ? _web.Seed : 0.5 * (mn + mx);
            int centre = net.NearestNode(seedPt);
            var c = net.Nodes[centre];
            var nrm = proj.ClosestPoint(c, proj.NearestVertexGlobal(c)).SmoothNormal.Normalized();
            double amp = Math.Max(-1, Math.Min(1, o.Amplitude));
            var opts = new ScissorNet.Options { Fairness = Math.Max(0, o.Stiffness), Steps = Math.Max(1, Math.Min(24, o.Steps)), MaxIterations = 40, Progress = PageProgress };
            var ends = Enumerable.Range(0, net.Nodes.Length).Where(i => !net.IsJoint[i]).ToArray();
            ScissorNet? design = null, start0 = null; Vec3d[]? designAligned = null; double[] designHeights = Array.Empty<double>();
            switch (o.Drive)
            {
                case "deploy":
                {
                    // 1. the kit as assembled: the press of "flatten" at amplitude 1, its own options (the sliding
                    //    planes must not carry into the deployment), then exactly flat in the seed's tangent plane
                    var pressOpt = new ScissorNet.Options { Fairness = opts.Fairness, Steps = 8, MaxIterations = 60, Progress = Window("pressing flat", 0, 0.3) };
                    net.PressFlat(pressOpt, centre, nrm, 1.0);
                    var pressed = net.Solve(pressOpt).Last;
                    p.PressMs = sw.ElapsedMilliseconds;
                    p.PressDrift = pressed.LengthDrift;
                    p.PressHeight = pressed.Nodes.Max(q => Math.Abs(Vec3d.Dot(q - c, nrm)));
                    var flatState = new ScissorNet.State
                    {
                        Nodes = pressed.Nodes.Select(q => q - Vec3d.Dot(q - c, nrm) * nrm).ToArray(),
                        Normals = pressed.Nodes.Select(_ => nrm).ToArray(),
                    };
                    design = net;
                    designHeights = design.Nodes.Select(q => Vec3d.Dot(q - c, nrm)).ToArray();
                    net = design.AtState(flatState);
                    start0 = net;
                    // 2. the kick out of the flat bifurcation along the softest mode, signed so that the design's
                    //    branch comes out (the mode's heights correlate with the design's), not its mirror image.
                    //    Nothing is pinned: the kit lies in the table's plane, so a held seed could neither rise to
                    //    the saddle's middle height nor let the lobes sink — the table alone holds the ends, and the
                    //    rigid motions left in the plane are taken out by the alignment below
                    opts.MaxIterations = 80;
                    opts.Progress = Window("deploying", 0.3, 1);
                    double kick = Math.Abs(o.Kick) > 1e-9 ? Math.Abs(o.Kick) : 0.5;
                    var modes = net.SoftestModes(new ScissorNet.Options { Fairness = opts.Fairness, SlideNormal = nrm }, 1);
                    var start = net;
                    if (modes.Count > 0)
                    {
                        var md = modes[0];
                        double corr = 0, d1 = 0, d2 = 0;
                        for (int i = 0; i < md.positions.Length; i++) { double h = Vec3d.Dot(md.positions[i], nrm); corr += h * designHeights[i]; d1 += h * h; d2 += designHeights[i] * designHeights[i]; }
                        double sign = corr < 0 ? -1 : 1;
                        start = net.AtState(net.Kick(md, sign * kick * net.Scale));
                        p.ModeStiffness = md.stiffness; p.KickApplied = sign * kick;
                    }
                    // 3. every scissor opens to its own design angle (or to 90°) on a one-sided table through the lath ends
                    var angles = design.RestCrossingAngles();
                    Func<int, double> target = o.RightAngles ? (_ => Math.PI / 2) : (v => angles[v]);
                    net = start.DeployFromFlat(opts, centre, nrm, target, 0.0, out _);
                    var driven = opts.Scissors.Select(v => target(v)).Where(a => !double.IsNaN(a)).ToArray();
                    p.Scissors = opts.Scissors.Count; p.Drivers = opts.Scissors.Count;
                    p.TargetMin = driven.Length > 0 ? driven.Min() * 180 / Math.PI : 0; p.TargetMax = driven.Length > 0 ? driven.Max() * 180 / Math.PI : 0;
                    p.DesignRise = designHeights.Max() - designHeights.Min();
                    break;
                }
                case "lift":
                {
                    opts.Driven = new[] { centre };
                    opts.TargetsAt = f => new[] { c + (0.4 * amp * f * size) * nrm };
                    opts.Sliding = ends;
                    p.Drivers = 1;
                    break;
                }
                case "flatten":
                {
                    net.PressFlat(opts, centre, nrm, amp);
                    p.Drivers = opts.Sliding.Count;
                    break;
                }
                case "spread":
                {
                    opts.Fixed = new[] { centre };
                    var rest = ends.Select(i => net.Nodes[i]).ToArray();
                    opts.Driven = ends;
                    opts.TargetWeight = 0.3;
                    opts.TargetsAt = f => rest.Select(q => { var v = q - c; var radial = v - Vec3d.Dot(v, nrm) * nrm; return q + (0.4 * amp * f) * radial; }).ToArray();
                    p.Drivers = ends.Length;
                    break;
                }
                default: // scissor: the laths through the seed turn about its normal, A one way, B the other
                {
                    var tips = new List<int>(); var sign = new List<double>();
                    for (int l = 0; l < net.Laths.Count; l++)
                    {
                        var lath = net.Laths[l];
                        int k = Array.IndexOf(lath, centre);
                        if (k < 0) continue;
                        foreach (int t in new[] { lath[0], lath[lath.Length - 1] })
                            if (t != centre && !tips.Contains(t)) { tips.Add(t); sign.Add(l < net.CountA ? 1.0 : -1.0); }
                    }
                    if (tips.Count == 0) { p.Error = "No lath passes through the seed node."; return JsonSerializer.Serialize(p, MiteJson.Default.KineticsPayload); }
                    var rest = tips.Select(i => net.Nodes[i]).ToArray();
                    opts.Fixed = new[] { centre };
                    opts.Driven = tips.ToArray();
                    opts.TargetsAt = f => rest.Select((q, k) => AsymptoticWeb.Rotate(q, c, nrm, sign[k] * amp * f * Math.PI / 4)).ToArray();
                    p.Drivers = tips.Count;
                    break;
                }
            }
            var res = net.Solve(opts);
            if (design != null)
            {
                // state 0 is the kit as cut, flat on the table; the solve's own first state is the kicked kit settled
                var flatKit = new ScissorNet.State { Fold = 0, Nodes = start0!.Nodes, Normals = start0.Normals, Converged = true, GroundContacts = opts.Ground.Count };
                res.States.Insert(0, flatKit);
                // the design aligned onto the deployed state for the overlay: mirrored through the table plane if the other
                // branch came out, then the best rotation about the table normal through the seed (1-D search); and per state
                // the pairwise-distance error against the design (free of rigid motion) and the node rms after that alignment
                var last = res.Last;
                var dNodes = (Vec3d[])design.Nodes.Clone();
                double cc = 0; for (int i = 0; i < dNodes.Length; i++) cc += designHeights[i] * Vec3d.Dot(last.Nodes[i] - last.Nodes[centre], nrm);
                if (cc < 0) { dNodes = dNodes.Select(q => q - 2 * Vec3d.Dot(q - c, nrm) * nrm).ToArray(); p.Mirrored = true; }
                var lc = last.Nodes[centre];
                Vec3d Rot(Vec3d q, double ang) { var r = q - c; var par = Vec3d.Dot(r, nrm) * nrm; var perp = r - par; var cross = Vec3d.Cross(nrm, perp); return perp * Math.Cos(ang) + cross * Math.Sin(ang) + par + lc; }
                double AlignErr(double ang) { double e = 0; for (int i = 0; i < dNodes.Length; i++) e += (Rot(dNodes[i], ang) - last.Nodes[i]).LengthSquared; return e; }
                double best = 0, bestE = double.MaxValue;
                for (int k = 0; k < 360; k++) { double a = k * Math.PI / 180; double e = AlignErr(a); if (e < bestE) { bestE = e; best = a; } }
                for (double h = Math.PI / 360; h > 1e-7; h /= 2) { if (AlignErr(best + h) < AlignErr(best)) best += h; else if (AlignErr(best - h) < AlignErr(best)) best -= h; }
                designAligned = dNodes.Select(q => Rot(q, best)).ToArray();
                var dPolys = design.LathPolylines(new ScissorNet.State { Nodes = designAligned });
                p.DesignA = ToJagged(dPolys.Take(design.CountA).ToList()); p.DesignB = ToJagged(dPolys.Skip(design.CountA).ToList());
            }
            List<KineticStrain.StateResult>? elastic = null;
            if (o.Width > 0 && o.Thickness > 0)
            {
                double sc = o.ToMetres > 0 ? o.ToMetres : 1.0;
                elastic = KineticStrain.Analyze(net, res, new KineticStrain.Options { Profile = new LathProfile(o.Width, o.Thickness, true), MaxStrain = o.MaxStrain > 0 ? o.MaxStrain : 0.005, UnitScale = sc });
                p.Natural = KineticStrain.NaturalState(elastic);
                var env = KineticStrain.Envelope(elastic);
                p.Envelope = env.LathUtilization; p.EnvelopeState = env.LathState;
                p.EnvelopeSource = env.LathSource.Select(SourceName).ToArray();
                p.BuildableLaths = env.BuildableLaths; p.WorstLath = env.GoverningLath; p.WorstState = env.GoverningState;
            }
            var states = new List<KineticState>();
            for (int k = 0; k < res.States.Count; k++)
            {
                var st = res.States[k];
                var polys = net.LathPolylines(st);
                var ang = net.CrossingAngles(st).Where(x => !double.IsNaN(x)).ToArray();
                double zmin = st.Nodes.Min(q => q.Z), zmax = st.Nodes.Max(q => q.Z);
                double span = 0; foreach (int i in ends) foreach (int j in ends) span = Math.Max(span, (st.Nodes[i] - st.Nodes[j]).Length);
                states.Add(new KineticState
                {
                    Fold = st.Fold,
                    A = ToJagged(polys.Take(net.CountA).ToList()), B = ToJagged(polys.Skip(net.CountA).ToList()),
                    Drift = st.LengthDrift, Asymptotic = st.AsymptoticDeviation, Miss = st.TargetMiss,
                    MinAngle = ang.Length > 0 ? ang.Min() : 0, MaxAngle = ang.Length > 0 ? ang.Max() : 0,
                    Height = zmax - zmin, Span = span, Converged = st.Converged,
                    Utilization = elastic != null ? elastic[k].MaxUtilization : 0,
                    Energy = elastic != null ? elastic[k].StrainEnergy : 0,
                    Bending = elastic != null ? elastic[k].BendingEnergy : 0,
                    Twist = elastic != null ? elastic[k].TwistEnergy : 0,
                    LathUtil = elastic != null ? elastic[k].LathUtilization : Array.Empty<double>(),
                    Contacts = st.GroundContacts, ScissorMiss = st.ScissorMiss,
                    ShapeRms = design != null ? ShapeError(st.Nodes, design.Nodes).rms / design.Scale : 0,
                    ShapeMax = design != null ? ShapeError(st.Nodes, design.Nodes).max / design.Scale : 0,
                    AlignRms = designAligned != null ? Math.Sqrt(designAligned.Zip(st.Nodes, (a, b) => (a - b).LengthSquared).Average()) / design!.Scale : 0,
                });
            }
            p.States = states.ToArray();
            p.Nodes = net.Nodes.Length; p.Joints = net.IsJoint.Count(j => j); p.Laths = net.Laths.Count;
        }
        catch (Exception ex) { p.Error = ex.Message; }
        p.Ms = sw.ElapsedMilliseconds;
        return JsonSerializer.Serialize(p, MiteJson.Default.KineticsPayload);
    }

    // ---- Pieces: stock lengths, splices, joints and boards ------------------------

    /// <summary>
    /// Cuts every lath of the current net into stock lengths (Lath Segment: cuts
    /// kept Margin away from the crossings, consecutive pieces lapping by Splice),
    /// packs the pieces into boards (first-fit decreasing with a kerf per saw cut)
    /// and, on request, builds the notch solids of Net Joints and Lath Segment.
    /// </summary>
    [JSExport]
    public static string Pieces(string optionsJson)
    {
        var sw = Stopwatch.StartNew();
        var p = new PiecesPayload();
        var o = JsonSerializer.Deserialize(optionsJson, MiteJson.Default.PiecesOptions) ?? new PiecesOptions();
        if (_mesh == null || _proj == null || (_famA.Count + _famB.Count) == 0) { p.Error = "Trace a net first."; return JsonSerializer.Serialize(p, MiteJson.Default.PiecesPayload); }
        if (o.Stock <= 0) { p.Error = "The stock length must be positive."; return JsonSerializer.Serialize(p, MiteJson.Default.PiecesPayload); }
        if (o.Splice < 0 || o.Splice >= o.Stock) { p.Error = "The splice must be shorter than the stock."; return JsonSerializer.Serialize(p, MiteJson.Default.PiecesPayload); }
        try
        {
            var fams = new[] { _famA, _famB, _famG };
            LathProfile Profile(bool upright) => o.Shape == 1 ? LathProfile.Round(o.Width, 24) : new LathProfile(o.Width, o.Thickness, upright);
            var alignAB = o.Align == 1 ? LathAlign.Centred : o.Align == 2 ? LathAlign.Inside : LathAlign.Outside;
            var ab = Profile(o.Upright).WithAlign(alignAB);
            double gFloor = Math.Max(0, ab.FaceLow + (ab.NormalHigh - ab.NormalLow));
            var gProfile = Profile(false).WithOffset(_famG.Count > 0 ? gFloor : 0);

            // joints: every crossing between different families
            var crossings = JointCrossings().Select(c => (point: c.x.Point, famA: c.fa, idxA: c.x.CurveA, famB: c.fb, idxB: c.x.CurveB, ta: c.ta, tb: c.tb)).ToList();
            p.Joints = crossings.Count;
            var jointPoints = crossings.Select(c => c.point).ToList();
            double reach = Math.Max(o.Width, _proj.AverageEdgeLength);

            var cutPts = new List<double>();
            var pieces = new List<Vec3d[]>(); var pieceFam = new List<int>(); var pieceOrd = new List<int>(); var pieceLath = new List<int>(); var pieceLen = new List<double>();
            var nv = new List<double>(); var nf = new List<int>();
            void AddBox(NotchSolid s)
            {
                int b = nv.Count / 3;
                for (int k = 0; k < 8; k++)
                {
                    double sx = (k & 1) == 0 ? -1 : 1, sy = (k & 2) == 0 ? -1 : 1, sz = (k & 4) == 0 ? -1 : 1;
                    var q = s.Center + sx * s.HalfX * s.AxisX + sy * s.HalfY * s.AxisY + sz * s.HalfZ * s.AxisZ;
                    nv.Add(q.X); nv.Add(q.Y); nv.Add(q.Z);
                }
                int[][] quads = { new[] { 0, 2, 3, 1 }, new[] { 4, 5, 7, 6 }, new[] { 0, 1, 5, 4 }, new[] { 2, 6, 7, 3 }, new[] { 0, 4, 6, 2 }, new[] { 1, 3, 7, 5 } };
                foreach (var q in quads) { nf.Add(b + q[0]); nf.Add(b + q[1]); nf.Add(b + q[2]); nf.Add(b + q[0]); nf.Add(b + q[2]); nf.Add(b + q[3]); }
            }
            if (o.Notches)
            {
                foreach (var c in crossings)
                {
                    var hit = _proj.ClosestPoint(c.point, _proj.NearestVertexGlobal(c.point));
                    var pa = c.famA == 2 ? gProfile : ab; var pb = c.famB == 2 ? gProfile : ab;
                    if (pa.Upright != pb.Upright) { p.MixedCrossings++; continue; }
                    if (JointGeometry.TryBuildLapNotches(c.point, c.ta, c.tb, hit.SmoothNormal, pa, pb, o.Lap, o.Clearance, out var na, out var nb))
                    { AddBox(na); AddBox(nb); p.LapNotches += 2; }
                }
            }

            double minClear = double.MaxValue;
            int lathIndex = 0;
            for (int f = 0; f < 3; f++)
            {
                var profile = f == 2 ? gProfile : ab;
                foreach (var line in fams[f])
                {
                    if (line.Length < 2) { lathIndex++; continue; }
                    double[]? jointArcs = jointPoints.Count > 0 ? LathSegmentation.JointArcLengths(line, jointPoints, reach) : null;
                    var r = LathSegmentation.Segment(line, o.Stock, o.Margin, jointArcs, o.Splice, o.Balance);
                    p.Laths++;
                    p.Splices += r.CutArcLengths.Length;
                    if (jointArcs != null && jointArcs.Length > 0)
                        foreach (double cut in r.CutArcLengths) minClear = Math.Min(minClear, jointArcs.Min(j => Math.Abs(j - cut)));
                    for (int k = 0; k < r.Segments.Count; k++)
                    {
                        pieces.Add(r.Segments[k]); pieceFam.Add(f); pieceOrd.Add(k); pieceLath.Add(lathIndex); pieceLen.Add(ArcLength(r.Segments[k]));
                    }
                    var arc = new double[line.Length];
                    for (int i = 1; i < line.Length; i++) arc[i] = arc[i - 1] + (line[i] - line[i - 1]).Length;
                    for (int k = 0; k < r.CutPoints.Length; k++)
                    {
                        var cut = r.CutPoints[k];
                        cutPts.Add(cut.X); cutPts.Add(cut.Y); cutPts.Add(cut.Z);
                        if (o.Notches && o.Splice > 0)
                        {
                            var hit = _proj.ClosestPoint(cut, _proj.NearestVertexGlobal(cut));
                            var tangent = TangentAtArc(line, arc, r.CutArcLengths[k]);
                            if (JointGeometry.TryBuildSpliceNotches(cut, tangent, hit.SmoothNormal, profile, o.Splice, o.Clearance, out var ne, out var ns))
                            { AddBox(ne); AddBox(ns); p.SpliceNotches += 2; }
                        }
                    }
                    lathIndex++;
                }
            }

            var pack = CuttingStock.Pack(pieceLen, o.Stock, Math.Max(0, o.Kerf));
            p.Pieces = pieces.Count; p.Boards = pack.Boards.Count; p.LowerBound = pack.LowerBound; p.TooLong = pack.TooLong;
            p.TotalLength = pieceLen.Sum(); p.LongestPiece = pieceLen.Count > 0 ? pieceLen.Max() : 0; p.ShortestPiece = pieceLen.Count > 0 ? pieceLen.Min() : 0;
            p.Material = pack.Material; p.Waste = pack.Waste;
            p.MinClearance = minClear < double.MaxValue ? minClear : -1;
            p.CutPoints = cutPts.ToArray();
            p.PiecePolylines = ToJagged(pieces); p.PieceFamily = pieceFam.ToArray(); p.PieceOrdinal = pieceOrd.ToArray(); p.PieceLath = pieceLath.ToArray(); p.PieceLengths = pieceLen.ToArray();
            p.BoardOf = pack.BoardOf; p.BoardPieces = pack.Boards.Select(b => b.ToArray()).ToArray(); p.BoardOffcuts = pack.Offcuts;
            p.NotchVertices = nv.ToArray(); p.NotchFaces = nf.ToArray();
        }
        catch (Exception ex) { p.Error = ex.Message; }
        p.Ms = sw.ElapsedMilliseconds;
        return JsonSerializer.Serialize(p, MiteJson.Default.PiecesPayload);
    }

    private static Vec3d TangentAtArc(Vec3d[] line, double[] arc, double s)
    {
        for (int i = 1; i < line.Length; i++)
        {
            double len = arc[i] - arc[i - 1];
            if (arc[i] >= s && len > 1e-15) return (line[i] - line[i - 1]) / len;
        }
        return (line[^1] - line[^2]).Normalized();
    }

    // ---- Flat kit: cut, assemble flat, deploy -----------------------------------

    [JSExport]
    public static string Kit(string optionsJson)
    {
        var sw = Stopwatch.StartNew();
        var p = new KitPayload();
        var o = JsonSerializer.Deserialize(optionsJson, MiteJson.Default.KitOptions) ?? new KitOptions();
        if (_mesh == null || _proj == null || _famA.Count == 0 || _famB.Count == 0) { p.Error = "Trace an asymptotic net (two families) first."; return JsonSerializer.Serialize(p, MiteJson.Default.KitPayload); }
        try
        {
            var proj = _proj;
            var (mn, mx) = _mesh.BoundingBox();
            var seedPt = _web != null ? _web.Seed : 0.5 * (mn + mx);
            var probe = NetTopology.Build(_famA, _famB, NetIntersections.FindAll(_famA, _famB, 0));
            if (probe.Nodes.Length > 900) { p.Error = $"{probe.Nodes.Length} joints is too many for the browser; raise the spacing (coarse) and build again."; return JsonSerializer.Serialize(p, MiteJson.Default.KitPayload); }
            var h = proj.ClosestPoint(seedPt, proj.NearestVertexGlobal(seedPt));
            var nrm = h.SmoothNormal.Normalized();
            var (net, motion, anchor) = FlatKit.Press(_famA, _famB, h.Point, nrm, q => proj.ClosestPoint(q, proj.NearestVertexGlobal(q)).SmoothNormal,
                Math.Max(2, Math.Min(16, o.Steps)), Math.Max(0.01, o.Stiffness), 40);
            var kit = FlatKit.Build(net, motion, anchor, nrm, new FlatKit.Options
            {
                Width = o.Width, Thickness = o.Thickness, Upright = o.Upright, Joint = (FlatKit.JointKind)Math.Max(0, Math.Min(2, o.Joint)),
                HoleDiameter = o.Hole, Clearance = o.Clearance, HubPlates = Math.Max(0, Math.Min(2, o.Hub)), HubRadius = Math.Max(0, o.HubRadius),
            });
            var eo = new KitExport.Options { ToMm = o.ToMm > 0 ? o.ToMm : 1000, SheetWidth = o.SheetWidth > 0 ? o.SheetWidth : 600, SheetHeight = o.SheetHeight > 0 ? o.SheetHeight : 400, Splice = o.Splice };
            var nest = KitExport.Nest(kit, eo);
            var sheets = nest.Sheets;
            p.Plates = kit.Plates.Count; p.PlatelessHubs = kit.PlatelessHubs.Count;
            if (kit.Plates.Count > 0) { p.PlateDiameter = 2 * kit.Plates.Max(x => x.Radius); p.PlateAngleDrift = kit.Plates.Max(x => x.AngleDrift); p.PlateCramped = kit.Plates.Any(x => x.Cramped); }
            var assembly = KitExport.Assembly(kit, o.Upright ? o.Thickness : o.Width, eo);
            var deploy = KitExport.Deployment(kit);
            p.AssemblySvg = KitExport.ToSvg(assembly);
            p.DeploymentSvg = KitExport.ToSvg(deploy);
            p.FirstSheetSvg = sheets.Count > 0 ? KitExport.ToSvg(sheets[0]) : "";
            p.Zip = Convert.ToBase64String(KitExport.Zip(kit, nest, assembly, deploy, eo));
            p.Strips = kit.Strips.Count; p.Joints = kit.Joints.Count; p.Hubs = kit.Joints.Count(j => j.Hub);
            p.Sheets = nest.SheetCount; p.TooLong = nest.TooLong;
            p.Utilisation = nest.Utilisation; p.AreaBound = nest.AreaBound; p.Diagonal = nest.DiagonalStrips;
            p.Split = nest.SplitStrips; p.Pieces = nest.Pieces; p.Splice = nest.Splice; p.SpliceMin = nest.SpliceMin; p.LapClashes = nest.LapClashes;
            p.Nesting = KitExport.NestingSummary(nest);
            p.TotalLength = kit.TotalLength; p.LongestStrip = kit.Strips.Max(s => s.Length);
            p.Flatness = kit.Flatness; p.Drift = kit.Drift; p.MinAngle = kit.Joints.Select(j => j.MinAngle).DefaultIfEmpty(90).Min();
            var slots = kit.Strips.SelectMany(s => s.Marks).Where(m => (m.Kind == FlatKit.MarkKind.SlotOuter || m.Kind == FlatKit.MarkKind.SlotInner) && m.Label != "hub").Select(m => m.Size).ToList();
            p.SlotMin = slots.DefaultIfEmpty(0).Min(); p.SlotMax = slots.DefaultIfEmpty(0).Max();
        }
        catch (Exception ex) { p.Error = ex.Message; }
        p.Ms = sw.ElapsedMilliseconds;
        return JsonSerializer.Serialize(p, MiteJson.Default.KitPayload);
    }

    private static string SourceName(KineticStrain.StrainSource s) => s switch
    {
        KineticStrain.StrainSource.NormalCurvature => "kn",
        KineticStrain.StrainSource.GeodesicCurvature => "kg",
        KineticStrain.StrainSource.Twist => "twist",
        _ => "",
    };

    // ---- helpers ---------------------------------------------------------------

    private static Vec3d Centroid(MeshData m)
    {
        Vec3d c = Vec3d.Zero;
        for (int i = 0; i < m.VertexCount; i++) c = c + m.Vertices[i];
        return c / Math.Max(1, m.VertexCount);
    }

    private static double[] Flat(Vec3d[] v)
    {
        var o = new double[v.Length * 3];
        for (int i = 0; i < v.Length; i++) { o[3 * i] = v[i].X; o[3 * i + 1] = v[i].Y; o[3 * i + 2] = v[i].Z; }
        return o;
    }

    private static Vec3d[] Unflat(double[] a)
    {
        var o = new Vec3d[a.Length / 3];
        for (int i = 0; i < o.Length; i++) o[i] = new Vec3d(a[3 * i], a[3 * i + 1], a[3 * i + 2]);
        return o;
    }

    /// <summary>rms and largest difference of all pairwise node distances between two configurations of one net — the shape error free of any rigid motion.</summary>
    private static (double rms, double max) ShapeError(Vec3d[] a, Vec3d[] b)
    {
        double e = 0, mx = 0; long n = 0;
        for (int i = 0; i < a.Length; i++)
            for (int j = i + 1; j < a.Length; j++) { double d = (a[i] - a[j]).Length - (b[i] - b[j]).Length; e += d * d; mx = Math.Max(mx, Math.Abs(d)); n++; }
        return (n > 0 ? Math.Sqrt(e / n) : 0, mx);
    }

    private static double[][][] ToJagged(List<Vec3d[]> lines) =>
        lines.Select(l => l.Select(p => new[] { p.X, p.Y, p.Z }).ToArray()).ToArray();

    private static double ArcLength(Vec3d[] l)
    {
        double s = 0;
        for (int i = 1; i < l.Length; i++) s += (l[i] - l[i - 1]).Length;
        return s;
    }

    private static EndStats EndStatistics(List<Vec3d[]> all, bool[]? regionMask, out double[] endPoints, out int[] endClasses)
    {
        var st = new EndStats();
        var pts = new List<double>();
        var cls = new List<int>();
        endPoints = Array.Empty<double>(); endClasses = Array.Empty<int>();
        if (_proj == null || _mesh == null) return st;
        double tol = 1e-6 * Math.Max(_proj.AverageEdgeLength, 1e-12);
        int[][]? nbrs = regionMask != null ? _mesh.BuildVertexNeighbors() : null;
        foreach (var l in all)
        {
            if (l.Length < 2) continue;
            if ((l[0] - l[^1]).LengthSquared < 1e-24) { st.Closed++; continue; }
            foreach (var p in new[] { l[0], l[^1] })
            {
                st.Ends++;
                pts.Add(p.X); pts.Add(p.Y); pts.Add(p.Z);
                var h = _proj.ClosestPoint(p, _proj.NearestVertexGlobal(p));
                if (_proj.IsOnBoundary(h, 1e-4) || (h.Point - p).Length > tol) { st.Border++; cls.Add(0); continue; }
                if (regionMask != null && nbrs != null)
                {
                    // end at the edge of the region where the field exists (K = 0 line)
                    var f = _mesh.Faces[h.Face];
                    bool edge = false;
                    foreach (int vi in f)
                    {
                        if (!regionMask[vi]) { edge = true; break; }
                        foreach (int nb in nbrs[vi]) if (!regionMask[nb]) { edge = true; break; }
                        if (edge) break;
                    }
                    if (edge) { st.RegionEdge++; cls.Add(1); continue; }
                }
                double best = double.MaxValue;
                foreach (var m in all)
                {
                    if (ReferenceEquals(m, l)) continue;
                    for (int i = 0; i + 1 < m.Length; i++)
                    {
                        var ab = m[i + 1] - m[i];
                        double t = Math.Max(0, Math.Min(1, Vec3d.Dot(p - m[i], ab) / Math.Max(ab.LengthSquared, 1e-30)));
                        best = Math.Min(best, (m[i] + t * ab - p).Length);
                        if (best < tol) break;
                    }
                    if (best < tol) break;
                }
                if (best < tol) { st.OnCurve++; cls.Add(2); } else { st.Floating++; cls.Add(3); }
            }
        }
        endPoints = pts.ToArray(); endClasses = cls.ToArray();
        return st;
    }

    /// <summary>
    /// Strip width along the curves of each family: distance from sampled
    /// points to the nearest other curve of the same family (capped at 2×
    /// spacing, which also excludes lone curves). Even nets have a low
    /// coefficient of variation.
    /// </summary>
    private static WidthStats? StripWidths(List<Vec3d[]> a, List<Vec3d[]> b, double spacing)
    {
        if (spacing <= 0) return null;
        var widths = new List<double>();
        foreach (var fam in new[] { a, b })
        {
            if (fam.Count < 2) continue;
            // registry of the family's points for a coarse nearest lookup
            foreach (var c in fam)
            {
                int stride = Math.Max(1, c.Length / 24);
                for (int i = 0; i < c.Length; i += stride)
                {
                    double best = double.MaxValue;
                    foreach (var m in fam)
                    {
                        if (ReferenceEquals(m, c)) continue;
                        // quick reject by bounding sphere of the segment run
                        for (int k = 0; k + 1 < m.Length; k++)
                        {
                            var ab = m[k + 1] - m[k];
                            double t = Math.Max(0, Math.Min(1, Vec3d.Dot(c[i] - m[k], ab) / Math.Max(ab.LengthSquared, 1e-30)));
                            double d = (m[k] + t * ab - c[i]).Length;
                            if (d < best) best = d;
                        }
                    }
                    if (best < 2 * spacing) widths.Add(best);
                }
            }
        }
        if (widths.Count < 4) return null;
        double mean = widths.Average();
        double sd = Math.Sqrt(widths.Average(w => (w - mean) * (w - mean)));
        var hist = new int[12];
        foreach (double w in widths) hist[Math.Min(11, (int)Math.Floor(w / (2 * spacing) * 12))]++;
        return new WidthStats { Min = widths.Min(), Mean = mean, Max = widths.Max(), Cv = sd / mean, Histogram = hist };
    }
}
