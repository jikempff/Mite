using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace Mite.Tests;

/// <summary>
/// A component ported to Grasshopper 2 (src/Mite.GH2) keeps the identity and
/// the wiring of its Grasshopper 1 original: same id, name, panel and icon,
/// the same inputs and outputs in the same order with the same names, codes,
/// types, access, defaults and optional flags. Both projects need Rhino
/// assemblies, so the sources are read as text.
/// </summary>
public class Grasshopper2ParityTests
{
    private sealed record Param(string Type, string Name, string Code, string Access, string Default, bool Optional);

    private sealed record Comp(string Id, string Name, string Panel, string Icon, List<Param> Inputs, List<Param> Outputs);

    private static readonly string Src = Path.Combine(ReleaseConsistencyTests.Root(), "src");

    public static IEnumerable<object[]> Ported() =>
        Directory.GetFiles(Path.Combine(Src, "Mite.GH2", "Components"), "*Component.cs")
            .OrderBy(f => f, StringComparer.Ordinal).Select(f => new object[] { Path.GetFileName(f) });

    [Theory]
    [MemberData(nameof(Ported))]
    public void PortedComponent_MatchesItsGrasshopper1Original(string file)
    {
        var one = ReadGrasshopper1(File.ReadAllText(Path.Combine(Src, "Mite.Grasshopper", "Components", file)));
        var two = ReadGrasshopper2(File.ReadAllText(Path.Combine(Src, "Mite.GH2", "Components", file)));
        Assert.Equal((one.Id, one.Name, one.Panel, one.Icon), (two.Id, two.Name, two.Panel, two.Icon));
        Assert.NotEmpty(one.Inputs);
        Assert.NotEmpty(one.Outputs);
        Assert.Equal(one.Inputs, two.Inputs);
        Assert.Equal(one.Outputs, two.Outputs);
    }

    [Fact]
    public void Project_HasTheSameVersion_AndItsOwnPluginId()
    {
        string Version(string project) => Regex.Match(File.ReadAllText(Path.Combine(Src, project, project + ".csproj")), "<Version>(.+?)</Version>").Groups[1].Value;
        Assert.Equal(Version("Mite.Grasshopper"), Version("Mite.GH2"));

        string Id(string text, string pattern) => Regex.Match(text, pattern).Groups[1].Value.ToUpperInvariant();
        string one = Id(File.ReadAllText(Path.Combine(Src, "Mite.Grasshopper", "MiteInfo.cs")), @"Guid Id => new\(""(.+?)""\)");
        string two = Id(File.ReadAllText(Path.Combine(Src, "Mite.GH2", "Properties", "AssemblyInfo.cs")), @"assembly: Guid\(""(.+?)""\)");
        Assert.True(Guid.TryParse(one, out _) && Guid.TryParse(two, out _));
        Assert.NotEqual(one, two);
    }

    [Fact]
    public void NetParameter_KeepsItsId()
    {
        string one = File.ReadAllText(Path.Combine(Src, "Mite.Grasshopper", "MiteNet.cs"));
        string two = File.ReadAllText(Path.Combine(Src, "Mite.GH2", "MiteNet.cs"));
        string id = Regex.Match(one, @"Guid ComponentGuid => new\(""(.+?)""\)").Groups[1].Value;
        Assert.NotEmpty(id);
        Assert.Contains($"[IoId(\"{id}\")]", two);
    }

    // ---------- reading the sources ----------

    private static Comp ReadGrasshopper1(string src)
    {
        var strings = new Regex(@":\s*base\((.*?)\)\s*\{\s*\}", RegexOptions.Singleline).Match(src).Groups[1].Value;
        var args = Split(strings);
        string id = Regex.Match(src, @"ComponentGuid => new\(""(.+?)""\)").Groups[1].Value;
        return new Comp(id, Unquote(args[0]), Unquote(args[3]), Unquote(args[4]),
            Grasshopper1Params(Body(src, "void RegisterInputParams")), Grasshopper1Params(Body(src, "void RegisterOutputParams")));
    }

    private static List<Param> Grasshopper1Params(string body)
    {
        var list = new List<Param>();
        foreach (var call in Statements(body))
        {
            if (Helper(call, "Register", out var shared)) { list.AddRange(shared); continue; }
            var optional = Regex.Match(call, @"pManager\[(\d+)\]\.Optional = true");
            if (optional.Success)
            {
                int i = int.Parse(optional.Groups[1].Value);
                list[i] = list[i] with { Optional = true };
                continue;
            }
            var m = Regex.Match(call, @"^pManager\.Add(\w+)Parameter\((.*)\)$", RegexOptions.Singleline);
            Assert.True(m.Success, "not understood: " + call);
            var a = Split(m.Groups[2].Value);
            string access = a[3].Substring("GH_ParamAccess.".Length);
            list.Add(new Param(m.Groups[1].Value, Unquote(a[0]), Unquote(a[1]), access, a.Count > 4 ? a[4] : "", false));
        }
        return list;
    }

    private static Comp ReadGrasshopper2(string src)
    {
        string One(string pattern)
        {
            var m = Regex.Match(src, pattern, RegexOptions.Singleline);
            Assert.True(m.Success, "not found: " + pattern);
            return m.Groups[1].Value;
        }
        var args = Split(One(@"base\((Title,.*?)\)\s*\{\s*\}"));
        return new Comp(One(@"\[IoId\(""(.+?)""\)\]"), One(@"const string Title = ""(.+?)"""), Unquote(args[2]), One(@"IconName => ""(.+?)"""),
            Grasshopper2Params(Body(src, "void AddInputs")), Grasshopper2Params(Body(src, "void AddOutputs")));
    }

    private static List<Param> Grasshopper2Params(string body)
    {
        var list = new List<Param>();
        var variables = new Dictionary<string, int>();
        foreach (var call in Statements(body))
        {
            if (Helper(call, "Add", out var shared)) { list.AddRange(shared); continue; }
            if (call.StartsWith("AddModePresets(") || Regex.IsMatch(call, @"^\w+\.Presets\.Add\(")) continue;
            var set = Regex.Match(call, @"^(\w+)\.Set\((.+)\)$");
            if (set.Success)
            {
                int i = variables[set.Groups[1].Value];
                list[i] = list[i] with { Default = set.Groups[2].Value };
                continue;
            }
            var m = Regex.Match(call, @"^(?:var (\w+) = )?(?:inputs|outputs)\.Add(\w+)\((.*)$", RegexOptions.Singleline);
            Assert.True(m.Success, "not understood: " + call);
            int end = Closing(m.Groups[3].Value);
            var a = Split(m.Groups[3].Value.Substring(0, end));
            var value = Regex.Match(m.Groups[3].Value.Substring(end + 1), @"^\.Set\((.+)\)$");
            string access = a.Contains("Access.Twig") ? "list" : a.Contains("Access.Tree") ? "tree" : "item";
            bool optional = a.Any(x => x == "requirement: Requirement.MayBeMissing");
            if (m.Groups[1].Success) variables[m.Groups[1].Value] = list.Count;
            list.Add(new Param(m.Groups[2].Value, Unquote(a[0]), Unquote(a[1]), access, value.Groups[1].Value, optional));
        }
        return list;
    }

    /// <summary>
    /// The inputs and outputs both base classes register for several components
    /// (Register…(pManager) in Grasshopper 1, Add…(inputs) in Grasshopper 2),
    /// read from the base class itself.
    /// </summary>
    private static bool Helper(string call, string prefix, out List<Param> shared)
    {
        shared = new List<Param>();
        var m = Regex.Match(call, "^" + prefix + @"(SectionInputs|NetInput|NetOutput|GuideInput)\(");
        if (!m.Success) return false;
        bool one = prefix == "Register";
        string src = File.ReadAllText(Path.Combine(Src, one ? "Mite.Grasshopper" : "Mite.GH2", "MiteComponent.cs"));
        int at = src.IndexOf("static void " + prefix + m.Groups[1].Value + "(", StringComparison.Ordinal);
        Assert.True(at >= 0, call);
        int next = src.IndexOf("static void ", at + 1, StringComparison.Ordinal);
        string body = src.Substring(at, (next < 0 ? src.Length : next) - at);
        foreach (Match p in Regex.Matches(body, @"(?:Add\w*\(|new MiteNetParameter\(\), |new MiteNetParameter\()""(\w+)"", ""(\w+)"""))
            shared.Add(new Param("shared", p.Groups[1].Value, p.Groups[2].Value, "item", "", false));
        Assert.NotEmpty(shared);
        return true;
    }

    private static string Unquote(string s) => s.Trim().Trim('"');

    private static string Body(string src, string method)
    {
        int open = src.IndexOf('{', src.IndexOf(method, StringComparison.Ordinal));
        string rest = src.Substring(open + 1);
        return Regex.Replace(rest.Substring(0, Closing(rest)), @"(?m)(?<=[;)]\s*)//.*$", "");
    }

    /// <summary>Index of the bracket that closes the one opened just before <paramref name="s"/>.</summary>
    private static int Closing(string s)
    {
        int depth = 0;
        foreach (var (i, c) in Code(s))
        {
            if (c is '(' or '[' or '{') depth++;
            else if (c is ')' or ']' or '}' && depth-- == 0) return i;
        }
        throw new InvalidOperationException("unbalanced: " + s);
    }

    private static List<string> Split(string args) => Cut(args, ',');
    private static List<string> Statements(string body) => Cut(body, ';').Where(s => s.Length > 0).ToList();

    private static List<string> Cut(string s, char separator)
    {
        var parts = new List<string>();
        int depth = 0, start = 0;
        foreach (var (i, c) in Code(s))
        {
            if (c is '(' or '[' or '{') depth++;
            else if (c is ')' or ']' or '}') depth--;
            else if (c == separator && depth == 0) { parts.Add(s.Substring(start, i - start).Trim()); start = i + 1; }
        }
        parts.Add(s.Substring(start).Trim());
        return parts;
    }

    /// <summary>The characters outside string literals.</summary>
    private static IEnumerable<(int, char)> Code(string s)
    {
        bool quoted = false;
        for (int i = 0; i < s.Length; i++)
        {
            if (quoted && s[i] == '\\') i++;
            else if (s[i] == '"') quoted = !quoted;
            else if (!quoted) yield return (i, s[i]);
        }
    }
}
