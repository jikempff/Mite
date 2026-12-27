# Food4Rhino listing — Mite 1.8.0

Paste-ready copy for https://www.food4rhino.com/en/app/mite-curvature-form-finding-and-gridshell-nets-grasshopper
(edit form; the address follows the title since 1.5.1 — the old /en/app/mite still shows the 1.3.2 page). Images
to upload are listed at the end; the package itself goes up with
`yak push dist/mite-1.8.0-rh8_0-any.yak`, which also sets the package icon (1.7.0 is on the server; 1.8.0 adds the nonlinear load path, the drivers' force, GGG webs, press and deployment as one motion, Schoen's Batwing, and messages that say why a net is empty or how much a seed reaches).

## Title
Mite — curvature, form finding and gridshell nets for Grasshopper

## Short description (one line)
Mesh curvature analysis, form finding, asymptotic / geodesic / Chebyshev nets, lath buildability and fabrication — open source, pure .NET, with a browser twin at kempffsele.me/mite.

## Description
Mite is an open-source Grasshopper toolkit (Rhino 8, Windows and Mac) for
designing gridshells from meshes: 41 components in seven panels, no external
dependencies, MIT licence.

**Curvature.** Principal, Gaussian and mean curvature per vertex (Rusinkiewicz
tensors, tensor-smoothed), curvature streamlines, umbilics, isocurves and a
one-step colour map.

**Form finding.** Planarization, minimal surfaces, force density method and
dynamic relaxation on a built-in sparse solver — tens of thousands of vertices
in seconds.

**Webs.** Asymptotic webs after Schling: nodes every spacing along the two
asymptotic curves through a seed, every other node where the curves through
them cross — clean quad nets with no stubs or T-junctions that keep the
surface's symmetry (flat points become singular nodes, surfaces of revolution
rotational webs). An AAG option makes one family of node diagonals geodesic:
gridshells of three families of straight flat slats, two upright and one
lying on the surface (Schling, Wang, Hoyer & Pottmann 2022) — node to node or
through the lath midpoints (tri-hex), at a chosen crossing angle. AGG Web gives
the two-geodesic counterpart, Web Propagation grows an AAG or all-geodesic (GGG)
web free in space from a drawn boundary strip (Wang, Almaskin & Pottmann 2025).

**Nets.** Asymptotic nets (both families of zero-normal-curvature curves,
combed labels, minimum crossing angle), geodesic nets (straightest geodesics
with Jacobi-field seeding for even strips, from a seed or from a border),
Chebyshev nets (equal edge lengths, the kinematics of elastic gridshells),
conjugate nets (curvature lines, the layout for planar quads) and exact shortest
geodesic paths (edge flips, Sharp & Crane 2020). Curves run border to border; merged traces end on their
neighbour as T-junctions.

**Buildability.** Lath Analysis splits each curve into geodesic curvature,
normal curvature and geodesic torsion in the Darboux frame and converts them
to bending and twist strains for the chosen section — flat or upright strip,
round bar or your own profile; Gridshell Analysis solves the whole net as a
beam frame with one section per lath family (crossings and T-junctions coupled,
laths stacked in layers joined through their lever arm, supports on the border,
utilisation per lath, linear and lateral–torsional buckling factors with mode
shapes, and the nonlinear load path of the imperfect net). Runtime messages say what was measured and the value to enter: a
modulus typed in GPa, a mesh with non-manifold edges or separate parts, an input
set for a mode that is off, the reason a net came back empty.

**Fabrication.** Lath Sweep (rectangular, round or custom sections, flat or
upright — one profile for every curve, and the same profile the strain check
and the beam frame use), Net Joints (half-lap and egg-crate
notches at every crossing), Lath Unroll (exact cutting patterns), Lath Segment
(stock lengths with splice joints away from joints), Lath Labels (IDs and a
BOM), Net Topology (nodes and members for any downstream solver).

**Kinetics.** Net Kinetics moves a scissor-jointed asymptotic net as a
semi-compliant grid mechanism (fixed, sliding and moved nodes, cables, a fold
slider) and reads every state elastically: bending and twist strains of each
lath, the strain energy along the motion and the natural, least-energy state.
Kinetic Supports and Kinetic Drivers set it up as one wire each, Mechanism
Modes shows how a net can move before you drive it, Kinetic State reads any
moment of a motion to bake or pass on, and Net Kinetics gives the force the
drivers need along the way. A flat kit deploys by opening every
scissor to its own design angle — in Grasshopper and in the browser.

**Tested against analytic truth.** Cylinder, hyperboloid, catenoid, Enneper,
ruled patches and Schwarz D are part of the test suite with closed-form
curvature, rulings and asymptotic directions; every algorithm is checked
where the answer is exact. The same library runs in the browser at
kempffsele.me/mite — start from an example or your own OBJ, and share the design
by its link, before installing anything.

Source, examples and roadmap: https://github.com/jikempff/Mite

## Version notes — 1.8.0
- Gridshell Analysis: the geometrically nonlinear path of the imperfect net. Switch `Nonlinear` on and the load is raised step by step on a net that starts slightly bent in its first buckling mode, until it folds or carries `MaxFactor`. New outputs: the load factor at which it folds (empty when it does not), the path and the deformed shape. Large nets take a minute or so.
- Net Kinetics: the force the drivers need along the motion (`Force`, in N per cable or moved point, N·m per scissor), a remark where a cable would hang slack, and the folds where the net holds itself (`Balance`).
- Net Kinetics and Kinetic State: with Flatten and Deploy both on, pressing and deploying are now one motion on one fold slider, the press from −1 to 0 and the deployment from 0 to 1; Kinetic State's new `Stage` output names the operation.
- Web Propagation: all-geodesic (GGG) webs, three families of flat strips grown from a drawn strip (`Kind` = 1; Wang, Almaskin & Pottmann 2025).
- Test Shape: Schoen's Batwing, as a piece of the cubic cell, a star, a single wing or a node.
- Asymptotic Web: the Report says how much of the surface the seed reaches, and a message names a better seed when there is one. AAG webs: more iterations no longer spoil the web.
- Chebyshev Net stops where it would fold over itself and names the counts that fit. A definition that used to run past that line now returns fewer nodes.
- An empty net says why: Asymptotic, Geodesic and Conjugate Net and Curvature Streamlines report what stopped the curves and the Spacing or MaxSteps that brings them back.
- Web app (kempffsele.me/mite): share a design by its link, examples to start from, undo and redo, results that follow the lath section and loads, cutting patterns at true size (they were written far too small), DXF export, a phone layout and keyboard control.
- 41 components; every new input and output is appended, so saved definitions keep their wires.

## Version notes — 1.7.0
- Gridshell Analysis: lateral–torsional buckling — the bending moments of the solve enter the geometric stiffness, so upright laths (tall, thin strips) buckle sideways at the load they really do, not only by Euler; a new `Lateral` input switches back to Euler buckling for comparison.
- Net Kinetics 3–9× faster on large nets (the solver factors in 3 × 3 blocks and reuses its analysis over the motion), and `Angle` ≤ 0 opens every scissor to its own design angle — the drive that reproduces any anticlastic design.
- Runtime messages, round two: material and load inputs typed in another unit are named with the value to enter (E 11 → "enter 11e9"), every mesh input is checked for non-manifold edges, mixed winding and separate parts ("run Mesh Cleanup"), and an input set for a mode that is off says which mode it waits for.
- The Mite Net preview draws the black, white and neon palette against the viewport's own background (darkened to 3:1 on Rhino's grey), marks T-junction ends as squares and free ends as crosses, shows joint dots on request, and bakes the families to the layers Mite::A and Mite::B; the curve outputs it duplicates start with their preview off.
- Web app: the deployment from the flat kit (pressed flat, kicked out of the flat state, every scissor opened on a table, the design as a dashed ghost and the shape error against it), percent done in the status line, and the 3D viewer in each theme's colours.
- 41 components; saved definitions open unchanged (every new input is appended).

## Version notes — 1.6.0
- Kinetics: Kinetic Supports and Kinetic Drivers set up a scissor net as one wire each — fixed and sliding points, points moved to targets, cables to lengths. The points snap to the nearest joints of whichever net they are wired into, so one setup feeds Mechanism Modes (which motions are left free) and Net Kinetics (the motion under the drivers); both gain appended Supports / Drivers inputs, and their own inputs keep working. A motion driven through the setup is identical to the same motion set up by hand.
- 41 components.

## Version notes — 1.5.1
- Kinetics panel: Mechanism Modes shows how a scissor net can move before you set any driver — its softest motions, which of them are free (mechanisms), each drawn displaced; Kinetic State reads any moment of a Net Kinetics motion (new Motion output) to draw, bake or pass on, exact at the solved states.
- Web app: record the motion as a video (record button beside play), and a new symbol for loading your own mesh.
- Package: built from a clean folder (1.5.0 carried an unused old zip); new Package Manager description.

## Version notes — 1.5.0
- Gridshell Analysis reads the structure as it is built: one section per lath family (the asymptotic–geodesic hybrid, upright lamellas with flat slats), laths stacked in layers and bolted through the lever arm of the stack (joint eccentricity, reaction moments), and linear buckling factors with mode shapes and a Sturm check.
- New components: AGG Web and Web Propagation (Gridshells), Net Trim (cut a net to a boundary), Mite Net (one wire for surface, both families and profiles), Net Distributions (spacing, angles and utilization as distributions), Lath Strip (developable plank strips) — 37 components in all.
- Nets: seeded from a guide curve, a farthest-point fill, families labelled by their twist, tri-hex AAG webs at a constant crossing angle, smooth refined AAG laths, Chebyshev nets with an exact compass step, a lock angle and their own shear and curvature, geodesic laths that end straight on their neighbours.
- Form finding: Dynamic Relaxation after Barnes (elastic lath bending), Planarize Mesh by guided projection, panels of a net with their planarity.
- Fabrication: Flat Kit nests its strips on the laser bed and holds a 3-fold hub with laser-cut plates; Lath Segment packs pieces on stock boards with balanced cuts and kerf; Net Joints threads a flat slat through an upright lamella.
- Kinetics: deploy a net from its flat state on a table, with the strain of every lath along the motion.
- Everywhere: the active modes and the progress under each component, Esc on every long solve, runtime messages that name the fix, right-click mode menus, one black / white / neon colour language with legends, Mesh Cleanup that closes cracks and T-junctions, exact curvature on the analytic test shapes (Test Shape).

## Version notes — 1.3.2
- Geodesic Path gives the exact geodesic of the mesh (new Method input, on by default): the path is shortened by intrinsic edge flips until it is straight across every face and edge, then returned as a polyline through every edge crossing. It goes round a cone tip, never over it; on a cone the length matches the exact unfolded value to 1e-13. Faster than before (1.2–15×); the old curve shortening stays as Method 0.

## Version notes — 1.3.1
- Net Kinetics presses a net flat (new Flatten input): the lath ends slide onto a plane and the mechanism finds the flat assembly state — a 3-fold Enneper web lays flat into a hexagon with every joint spacing kept. Read backwards, it is the deployment of the flat grid. Also the default motion in the browser app.

## Version notes — 1.3.0
- New Asymptotic Web component: Schling's symmetric asymptotic webs — no short stubs, no T-junctions, the surface's symmetry kept (a 3-fold Enneper web is one sector rotated three times around a singular node of six laths; a catenoid web is rotational with geodesic meridian diagonals).
- AAG webs: one family of node diagonals optimised to exact geodesics with planar node stars — three families of straight flat slats. On a 10 m Enneper web of 60 × 6 mm timber the deflection drops from 1.7 m (quads) to 11 mm (AAG).
- Gridshell Analysis: every crossing is now its own frame node (dense nets used to collapse into a few nodes); fixed or pinned supports, rigid / hinged / semi-rigid joints, self-weight, area and point loads, reactions with an equilibrium check.
- Browser app: symmetric webs and AAG, one lath section in millimetres for every curve, supports and joints in the structure check, the net moving as a scissor mechanism, and a black / white / neon look.

## Version notes — 1.2.8
- New Net Kinetics component (Mite > Kinetics): a scissor-jointed asymptotic net moved as a mechanism — constant joint spacing, hinges normal to the surface, each lath's bending held against its rest shape; drivers are fixed, sliding and moved nodes and cables, one state per fold step. Checked against the exact doubly ruled hyperboloid mechanism of Schikore et al. (2020) to 2e-12 through the whole motion.
- Every kinetic state is read elastically: normal and geodesic curvature and geodesic torsion of every lath, strains for the chosen section, utilisation per lath, the strain energy along the motion and the natural (least-energy) configuration.

## Version notes — 1.2.7
- Nets follow the exact curves: the curvature estimate at the border rows is an osculating-jet fit instead of a one-sided difference (8° → 0.7° direction error at a catenoid rim), so traced asymptotic curves stay within 0.01–0.03 mesh edge of the closed-form lines.
- New `Layout` input on Asymptotic Net, Conjugate Net, Curvature Streamlines and Geodesic Net: 1 = web from the border, 2 = web from a seed cross — every curve runs border to border, seeds exactly one spacing apart, gaps filled at the right spacing; 0 = the evenly spaced fill as before.
- Browser app: layout choice (border web by default) and a legend that explains every marker in the viewport.

## Version notes — 1.2.6
- One profile everywhere: Lath Analysis and Gridshell Analysis take the `Shape` / `Section` inputs of Lath Sweep — round bars and custom sections are strain-checked with their real fibre distances and Saint-Venant twist, and the beam frame gets their A, I, J.
- 1.2.5: new logo (black hexagon, knot tab icon), full icon set in the Grasshopper house style, loading-error fix; Lath Sweep `Shape` (rectangle / round bar / custom closed section) applied to every curve.
- Lath Analysis: normal curvature read from the surface normal's rotation — straight rulings now report kn ≈ 0 instead of facet noise (an upright lath was falsely at utilisation 1.8).
- Geodesic tracer: parallel transport of the direction — a 45° helix on a cylinder stays at 45.01° instead of drifting to 42° with small steps.
- 1.2.2: combed asymptotic families with a minimum crossing angle; Jacobi-field geodesic seeding and border seeding; the browser app.
- Test surfaces: cylinder, hyperboloid, catenoid, 2/3-fold Enneper, bilinear ruled patch, Schwarz D, gyroid.
- Browser app at kempffsele.me/mite: each block names the plugin component it runs (with its icon), catalogue surfaces, section choice, share image.

## Keywords
gridshell, asymptotic, geodesic, chebyshev, curvature, minimal surface, form finding, force density, dynamic relaxation, lath, timber, fabrication, unroll, planarization, mesh

## Images (in `food4rhino/`; 1600 × 1000, from the web app and the bench at 1.5.1)
Food4Rhino takes at most 10 gallery images, and shows them in the order of the
form: the first is the hero. The live gallery since 1.5.1, in order:
1. `app-01-catenoid-asymptotic.png` — the symmetric asymptotic web on a catenoid (hero).
2. `app-02-catenoid-gaussian.png` — Gaussian curvature under the web (K < 0 everywhere: a minimal surface).
3. `app-03-catenoid-beam-frame.png` — Gridshell Analysis: the net as a beam frame, utilisation per element.
4. `app-04-catenoid-pieces.png` — Pieces: laths cut to stock with splices clear of the joints, boards packed.
5. `app-06-dome-chebyshev-angle-map.png` — Chebyshev net on a dome with its shear-angle map.
6. `app-08-enneper-3fold-web.png` — the 3-fold Enneper web.
7. `app-09-enneper-kinetics-strain.png` — Net Kinetics: laths coloured by strain along the motion.
8. `app-11-enneper-flat-kit.png` — Flat Kit: the flat assembly, deployment and nested strip sheets.
9. `bench-13-mechanism-modes.png` — Mechanism Modes (new in 1.5.1), its Mite Bench card.
10. `10-component-icons.png` — the components by panel (`python3 tools/icon-sheet.py`, retaken each release).

Also in the folder, for a release that swaps one in (replace an image of the
same kind, keep the hero first): `app-05-catenoid-panels-planarity.png`,
`app-07-hyperboloid-rulings.png`, `app-10-enneper-pressed-flat.png`,
`app-12-enneper-dark.png`, `bench-14-kinetic-state.png`,
`bench-15-gridshell-analysis.png`, `bench-16-asymptotic-web.png`.
Still to take on your machine: the Mite tab, a catenoid definition Asymptotic
Net → Lath Analysis → Lath Sweep → Net Joints, Gridshell Analysis deformed net,
Net Kinetics with Kinetic State on a slider.
Logo: `logo/mite-logo-512.png` (transparent, 512 × 512).
