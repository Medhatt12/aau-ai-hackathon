using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;
using NetArchTest.Rules;
using SpacePulse.Modules.DeviceIntegration;
using SpacePulse.Modules.Identity;
using SpacePulse.Modules.Rooms;
using Xunit;

namespace SpacePulse.Architecture.Tests;

/// <summary>Module boundary rules (guidelines §2/§3, ADR-0003).</summary>
public sealed class ModuleBoundaryTests
{
    private static readonly (string Name, Assembly Assembly)[] Modules =
    [
        ("Identity", typeof(IdentityModule).Assembly),
        ("Rooms", typeof(RoomsModule).Assembly),
        ("DeviceIntegration", typeof(DeviceIntegrationModule).Assembly),
    ];

    public static TheoryData<string> ModuleNames() => new(Modules.Select(m => m.Name));

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Only_contracts_and_module_entry_point_are_public(string module)
    {
        var assembly = AssemblyOf(module);
        var offenders = assembly.GetExportedTypes()
            .Where(t => t.Namespace != $"SpacePulse.Modules.{module}.Contracts" && t.FullName != $"SpacePulse.Modules.{module}.{module}Module")
            .Select(t => t.FullName)
            .ToList();

        Assert.Empty(offenders);
    }

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Module_does_not_reference_other_modules_internals(string module)
    {
        var others = Modules.Where(m => m.Name != module).Select(m => $"SpacePulse.Modules.{m.Name}").ToArray();

        // ITER-00 has no cross-module arrows yet: a module may not depend on any other module (not even Contracts).
        var result = Types.InAssembly(AssemblyOf(module)).ShouldNot().HaveDependencyOnAny(others).GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Domain_does_not_depend_on_ef_core_or_aspnet(string module)
    {
        var result = Types.InAssembly(AssemblyOf(module))
            .That().ResideInNamespace($"SpacePulse.Modules.{module}.Domain")
            .ShouldNot().HaveDependencyOnAny("Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    public void Building_blocks_do_not_reference_modules()
    {
        var result = Types.InAssembly(typeof(SpacePulse.BuildingBlocks.Organization).Assembly)
            .ShouldNot().HaveDependencyOnAny("SpacePulse.Modules")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Modules_use_TimeProvider_instead_of_system_clock(string module)
    {
        var forbidden = new HashSet<string>(StringComparer.Ordinal)
        {
            "System.DateTime System.DateTime::get_Now()",
            "System.DateTime System.DateTime::get_UtcNow()",
            "System.DateTime System.DateTime::get_Today()",
            "System.DateTimeOffset System.DateTimeOffset::get_Now()",
            "System.DateTimeOffset System.DateTimeOffset::get_UtcNow()",
        };

        using var definition = AssemblyDefinition.ReadAssembly(AssemblyOf(module).Location);
        var offenders = definition.MainModule.GetTypes()
            .SelectMany(t => t.Methods)
            .Where(m => m.HasBody)
            .SelectMany(m => m.Body.Instructions
                .Where(i => (i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt) && i.Operand is MethodReference r && forbidden.Contains(r.FullName))
                .Select(_ => m.FullName))
            .Distinct()
            .ToList();

        Assert.Empty(offenders);
    }

    private static string Describe(NetArchTest.Rules.TestResult result) => string.Join(", ", result.FailingTypes?.Select(t => t.FullName) ?? []);

    private static Assembly AssemblyOf(string module) => Modules.Single(m => m.Name == module).Assembly;
}
