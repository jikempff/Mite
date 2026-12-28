# Mite for Grasshopper 2

Plan and status of the port. Started 2026-12-28 against the Grasshopper2
package 9.2.26342.13001 (Rhino 9.2).

**Status: 8 of 41 components and the Mite Net type are ported and compile.
Nothing has been loaded in Rhino 9 yet.** The package holds reference
assemblies only, so the build proves the calls exist, not that they behave.

## Decisions

- **A second plugin beside the first.** Grasshopper 2 does not load `.gha`
  files, and Grasshopper 1 stays in use in Rhino 8 and 9. `src/Mite.GH2`
  builds `Mite.GH2.rhp` for net8.0 and net48; `src/Mite.Grasshopper` is not
  touched. Both use the same `Mite.Core`, which now also targets net8.0.
- **Written for Grasshopper 2, not wrapped.** A layer imitating the
  Grasshopper 1 classes would keep one source, but lose what the new version
  brings: solving on several threads, cancelling, presets on inputs,
  meta data for display and bake.
- **Same names, input order, defaults and ids as in Grasshopper 1.** McNeel's
  examples reuse the old component id as `IoId`. `Grasshopper2ParityTests`
  compares each ported component with its original and fails when they drift.
- **Shared helpers are linked, not copied**: `MeshConvert`, `CurveBuild`,
  `CurveSample`, `PaletteColours` and the icons live in `src/Mite.Grasshopper`.

## What changes in a component

| Grasshopper 1 | Grasshopper 2 |
|---|---|
| `SolveInstance(DA)` on the UI thread | `Solve(Run run)`, called from several threads at once: no fields that change during a solve |
| `DA.GetData(i, ref x)` | `run.Item(i, fallback)`, `run.List<T>(i)`, `run.Curve(i)`, `run.Mesh(i)` |
| `Optional = true` | `Requirement.MayBeMissing` |
| Right-click mode menu, value lists | Presets on the input, from the same `ModeCatalog` |
| Esc, partial output with a warning | The solution is cancelled; the partial result is dropped |
| Progress text under the component | `SetProgress` (percent) |
| `DataTree` with `BranchPath` | `run.SetBranches`: path {iteration; item} |
| `GH_Goo` + `GH_Param` | The plain type, a `TypeAssistant` and a `Parameter<T>` |
| Units from `RhinoDoc.ActiveDoc` | Units from the solution (`run.ModelToMeters()`) |

## Components

1. **Done, first set**: Test Shape, Gaussian Curvature, Mean Curvature,
   Principal Curvature, Umbilics, Minimal Surface, Asymptotic Net, Lath
   Analysis, and the Mite Net parameter. They cover every kind of input and
   output Mite has: lists, trees, optional curves, a custom type, modes,
   long solves.
2. **Next, the net components**: Mite Net, Geodesic Net, Geodesic Path,
   Asymptotic Web, AGG Web, Web Propagation, Chebyshev Net, Conjugate Net, Net
   Trim, Curvature Streamlines.
3. **Form finding and mesh**: Force Density Method, Dynamic Relaxation,
   Planarize Mesh, Mesh Cleanup, Pull To Mesh, Mesh Isocurves, Mesh Colour Map.
4. **Analysis and fabrication**: Gridshell Analysis, Net Distributions, Net
   Topology, Net Joints, Lath Sweep, Lath Strip, Lath Segment, Lath Unroll,
   Lath Labels, Lath Preview, Flat Kit.
5. **Kinetics**: Net Kinetics, Kinetic State, Kinetic Supports, Kinetic
   Drivers, Mechanism Modes. Their setup and motion types need an assistant
   and a parameter each, like Mite Net.

## To check in Rhino 9

Build, then run the `GH2Plugins` command in Rhino 9 and add the build folder
`src/Mite.GH2/bin/Release/net8.0`.

- [ ] The plugin loads and the Mite tab shows eight components with icons.
- [ ] Test Shape `enneper` → Asymptotic Net → (Net) → Lath Analysis solves, and
      the numbers equal those of the same definition in Grasshopper 1.
- [ ] Unwired optional inputs (Seeds, Guide, Section, Net) do not stop a solve.
- [ ] A Net wire into a Mesh input gives the surface.
- [ ] The Net preview is blue and red with squares and crosses at the ends; it
      bakes to `Mite::A` and `Mite::B` with names A0, A1, …
- [ ] Changing an input during a long Asymptotic Net solve cancels it cleanly.
- [ ] Saving and reopening a definition keeps values set on the inputs, and an
      internalised Net.

## Open

- The preview takes its colours from Rhino's application background, not from
  each viewport's display mode as in Grasshopper 1.
- "Show joints" of the Net parameter, and hiding plain curve outputs behind the
  Net preview, are not ported.
- Icons are the 24 px PNGs; Grasshopper 2's own format is the vector `.ghicon`.
- Packaging: `build-yak` does not include the new plugin. One package with
  both plugins or a separate Rhino 9 package is still to be decided.
