using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;
using NetArchTest.Rules;
using SpacePulse.Modules.Bookings;
using SpacePulse.Modules.DeviceIntegration;
using SpacePulse.Modules.Identity;
using SpacePulse.Modules.Occupancy;
using SpacePulse.Modules.Rooms;
using Xunit;

namespace SpacePulse.Architecture.Tests;

/// <summary>Module boundary rules (guidelines §2/§3, ADR-0003, feat-002 design §1, feat-003-004 design §1.3).</summary>
public sealed class ModuleBoundaryTests
{
    private static readonly (string Name, Assembly Assembly)[] Modules =
    [
        ("Identity", typeof(IdentityModule).Assembly),
        ("Rooms", typeof(RoomsModule).Assembly),
        ("DeviceIntegration", typeof(DeviceIntegrationModule).Assembly),
        ("Occupancy", typeof(OccupancyModule).Assembly),
        ("Bookings", typeof(BookingsModule).Assembly),
    ];

    /// <summary>
    /// Allowed cross-module arrows (feat-002 design §1, feat-003-004 design §1.3): only to the target's <c>Contracts</c>.
    /// All other modules (incl. Occupancy): none.
    /// </summary>
    private static readonly Dictionary<string, string[]> AllowedArrows = new(StringComparer.Ordinal)
    {
        ["Bookings"] = ["Rooms", "Identity", "Occupancy"],
        ["DeviceIntegration"] = ["Occupancy"],
    };

    /// <summary>Internal sub-namespaces (NetArchTest matches namespace prefixes, so they are listed explicitly).</summary>
    private static readonly string[] InternalNamespaces = ["Domain", "Application", "Infrastructure", "Endpoints", "Jobs", "Ingestion"];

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
    public void Rule_A_module_depends_on_no_module_outside_its_allowed_arrows(string module)
    {
        var allowed = AllowedArrows.GetValueOrDefault(module, []);
        var forbidden = Modules
            .Where(m => m.Name != module && !allowed.Contains(m.Name))
            .Select(m => $"SpacePulse.Modules.{m.Name}")
            .ToArray();

        var result = Types.InAssembly(AssemblyOf(module)).ShouldNot().HaveDependencyOnAny(forbidden).GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Rule_B_allowed_arrows_reach_only_the_target_contracts(string module)
    {
        var internals = AllowedArrows.GetValueOrDefault(module, [])
            .SelectMany(target => InternalNamespaces.Select(ns => $"SpacePulse.Modules.{target}.{ns}"))
            .ToArray();
        if (internals.Length == 0)
        {
            return;
        }

        var result = Types.InAssembly(AssemblyOf(module)).ShouldNot().HaveDependencyOnAny(internals).GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    public void Reverse_arrows_do_not_exist()
    {
        // Design §1.3 item 3: Rooms, Identity, Occupancy → no Bookings; Occupancy → no DeviceIntegration (no cycle).
        foreach (var module in new[] { "Rooms", "Identity", "Occupancy" })
        {
            var result = Types.InAssembly(AssemblyOf(module)).ShouldNot().HaveDependencyOnAny("SpacePulse.Modules.Bookings").GetResult();
            Assert.True(result.IsSuccessful, Describe(result));
        }

        var occupancy = Types.InAssembly(AssemblyOf("Occupancy")).ShouldNot().HaveDependencyOnAny("SpacePulse.Modules.DeviceIntegration").GetResult();
        Assert.True(occupancy.IsSuccessful, Describe(occupancy));
    }

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Modules_do_not_depend_on_SignalR(string module)
    {
        // Design §1.3 item 4 (D5): only SpacePulse.Host references Microsoft.AspNetCore.SignalR.
        var result = Types.InAssembly(AssemblyOf(module)).ShouldNot().HaveDependencyOnAny("Microsoft.AspNetCore.SignalR").GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void SR_BKG_19_modules_use_no_raw_sql_string_apis(string module)
    {
        var forbidden = new[] { "FromSqlRaw", "ExecuteSqlRaw", "ExecuteSqlRawAsync", "SqlQueryRaw" };
        using var definition = AssemblyDefinition.ReadAssembly(AssemblyOf(module).Location);
        var offenders = definition.MainModule.GetTypes()
            .SelectMany(t => t.Methods)
            .Where(m => m.HasBody)
            .SelectMany(m => m.Body.Instructions
                .Where(i => (i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt) && i.Operand is MethodReference r && forbidden.Contains(r.Name))
                .Select(_ => m.FullName))
            .Distinct()
            .ToList();

        Assert.Empty(offenders);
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
