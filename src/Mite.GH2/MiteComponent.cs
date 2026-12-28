using System;
using System.Collections.Generic;
using System.Linq;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using Grasshopper2.Parameters.Standard;
using Grasshopper2.UI;
using Grasshopper2.UI.Icon;
using GrasshopperIO;
using Mite.Core.Modes;

namespace Mite.GH2;

/// <summary>
/// Shared base of Mite's Grasshopper 2 components. Grasshopper 2 solves the
/// iterations of a component on several threads at once, so a component keeps
/// no state between calls: everything one iteration needs (inputs, messages,
/// progress, cancellation) is in the <see cref="Run"/> passed to
/// <see cref="Solve"/>. Names, input order, defaults and ids are those of the
/// Grasshopper 1 component (checked by tests/Mite.Tests/Grasshopper2ParityTests).
/// </summary>
public abstract class MiteComponent : Component
{
    protected MiteComponent(string name, string info, string section)
        : base(new Nomen(name, info, "Mite", section)) { }

    protected MiteComponent(IReader reader) : base(reader) { }

    /// <summary>File name of the icon in Resources, without extension.</summary>
    protected abstract string IconName { get; }

    protected override IIcon IconInternal => MiteIcons.Get(IconName) ?? base.IconInternal;

    protected sealed override void Process(IDataAccess access) => Solve(new Run(this, access));

    /// <summary>One iteration. Called from several threads at once.</summary>
    private protected abstract void Solve(Run run);

    // ---- inputs and outputs several components share ----------------------

    /// <summary>
    /// Offers the values of a mode input as named presets, from the same
    /// catalogue (Mite.Core's <see cref="ModeCatalog"/>) that builds the
    /// right-click menus in Grasshopper 1.
    /// </summary>
    private protected static void AddModePresets(string component, IntegerParameter parameter, string input)
    {
        foreach (var o in Mode(component, input).Options) parameter.Presets.Add(o.Label, o.Hint, o.Value);
    }

    /// <inheritdoc cref="AddModePresets(string, IntegerParameter, string)"/>
    private protected static void AddModePresets(string component, BooleanParameter parameter, string input)
    {
        foreach (var o in Mode(component, input).Options) parameter.Presets.Add(o.Label, o.Hint, o.Value != 0);
    }

    private static ModeInput Mode(string component, string input) =>
        ModeCatalog.For(component).First(m => m.Input == input);

    /// <summary>Appends the shared Shape / Section inputs.</summary>
    private protected static void AddSectionInputs(string component, InputAdder inputs)
    {
        var shape = inputs.AddInteger("Shape", "Sh",
            "Section shape applied to every curve: 0 = rectangle W × T, 1 = round bar of diameter W, " +
            "2 = custom closed planar Section curve (its plane X = across / Y = surface normal; Upright swaps them)");
        shape.Set(0);
        AddModePresets(component, shape, "Shape");
        inputs.AddCurve("Section", "Sc",
            "Closed planar section curve for Shape = 2 (drawn around the origin of its own plane, any units of the model)",
            requirement: Requirement.MayBeMissing);
    }

    /// <summary>Appends the optional Net input (always last).</summary>
    private protected static void AddNetInput(InputAdder inputs, string? extra = null) =>
        inputs.Add(new MiteNetParameter("Net", "Nt",
            "Mite Net (from a net component or Mite Net): supplies the surface, the laths and — when it carries one — " +
            "the profile in one wire. Anything wired beside it (Mesh, Curves, section inputs) overrides that part of the net" +
            (extra != null ? ". " + extra : "")), Requirement.MayBeMissing);

    /// <summary>Appends the Net output (always last).</summary>
    private protected static void AddNetOutput(OutputAdder outputs) =>
        outputs.Add(new MiteNetParameter("Net", "Nt",
            "The whole net in one wire (surface + both families): plug it into Lath Analysis, " +
            "or into a Mesh input for its surface"));

    /// <summary>Appends the optional Guide input of the net components.</summary>
    private protected static void AddGuideInput(InputAdder inputs, string family) =>
        inputs.AddCurve("Guide", "Gd",
            $"Guide (seed) curve: when given, {family} is a web seeded from it instead of the border or the seed cross, whatever Layout says. " +
            "The curve is pulled onto the mesh and nodes are placed every Spacing of arc length along it (centred on an open curve; " +
            "L / round(L / Spacing) apart on a closed one); one curve runs through every node, border to border, so both families of a net " +
            "cross at every node — Schling's layout (the node distance along the seed curve is the repeated parameter). Neighbouring curves " +
            "are then Spacing × sin(angle to the guide) apart. A guide along one family's own curve seeds only the other family. " +
            "Geodesics leave the guide with the first Direction carried along it by parallel transport (Pottmann et al. 2010). " +
            "Gaps elsewhere are filled as for the other webs.", requirement: Requirement.MayBeMissing);
}
