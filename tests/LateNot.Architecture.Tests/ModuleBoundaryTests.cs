using System.Xml.Linq;

namespace LateNot.Architecture.Tests;

/// <summary>
/// Enforces the modular-monolith rules on the project reference graph:
/// modules never reference each other's implementation, only another module's .Contracts.
/// </summary>
public class ModuleBoundaryTests
{
    private static readonly string[] Modules = ["Schedule", "Planning", "Live", "Notifications", "Map"];

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Module_does_not_reference_other_module_implementations(string module)
    {
        foreach (var reference in ReferencesOf(ModuleProject(module)))
        {
            var otherModule = Modules.FirstOrDefault(m => m != module && reference == $"LateNot.{m}");
            Assert.True(otherModule is null,
                $"LateNot.{module} must not reference LateNot.{otherModule}; depend on LateNot.{otherModule}.Contracts instead.");
        }
    }

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Module_does_not_reference_the_host(string module)
        => Assert.DoesNotContain("LateNot.Api", ReferencesOf(ModuleProject(module)));

    [Fact]
    public void SharedKernel_references_no_project()
        => Assert.Empty(ReferencesOf(Path.Combine(RepoRoot(), "backend/src/LateNot.SharedKernel/LateNot.SharedKernel.csproj")));

    [Theory]
    [InlineData("Schedule")]
    [InlineData("Planning")]
    [InlineData("Live")]
    public void Contracts_do_not_reference_module_implementations(string module)
    {
        var path = Path.Combine(RepoRoot(), $"backend/src/Modules/{module}/LateNot.{module}.Contracts/LateNot.{module}.Contracts.csproj");
        Assert.DoesNotContain(ReferencesOf(path), r => Modules.Any(m => r == $"LateNot.{m}"));
    }

    public static IEnumerable<object[]> ModuleNames() => Modules.Select(m => new object[] { m });

    private static string ModuleProject(string module)
        => Path.Combine(RepoRoot(), $"backend/src/Modules/{module}/LateNot.{module}/LateNot.{module}.csproj");

    private static IEnumerable<string> ReferencesOf(string csproj)
        => XDocument.Load(csproj).Descendants("ProjectReference")
            .Select(e => Path.GetFileNameWithoutExtension(((string)e.Attribute("Include")!).Replace('\\', '/')));

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "LateNot.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("LateNot.sln not found above the test output directory.");
    }
}
