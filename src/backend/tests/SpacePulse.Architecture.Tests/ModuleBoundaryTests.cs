using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;
using NetArchTest.Rules;
using SpacePulse.Modules.Bookings;
using SpacePulse.Modules.DeviceIntegration;
using SpacePulse.Modules.Energy;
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
        ("Energy", typeof(EnergyModule).Assembly),
    ];

    /// <summary>
    /// Allowed cross-module arrows (feat-002 design §1, feat-003-004 design §1.3): only to the target's <c>Contracts</c>.
    /// All other modules (incl. Occupancy): none.
    /// </summary>
    private static readonly Dictionary<string, string[]> AllowedArrows = new(StringComparer.Ordinal)
    {
        ["Bookings"] = ["Rooms", "Identity", "Occupancy"],
        ["DeviceIntegration"] = ["Occupancy"],

        // feat-007-008 design §1 (ARCH-DEC-ITER04-2): Rooms arrow new (room names for E1).
        ["Energy"] = ["Occupancy", "Bookings", "DeviceIntegration", "Rooms"],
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

        // feat-007-008 design §1: no module depends on Energy (reverse direction only via integration events).
        foreach (var module in Modules.Where(m => m.Name != "Energy"))
        {
            var result = Types.InAssembly(module.Assembly).ShouldNot().HaveDependencyOnAny("SpacePulse.Modules.Energy").GetResult();
            Assert.True(result.IsSuccessful, $"{module.Name}: {Describe(result)}");
        }
    }

    [Fact]
    public void Energy_does_not_reference_MQTTnet()
    {
        // D5 / feat-007-008 design §1: DeviceIntegration is the only module referencing MQTTnet (transport only).
        var result = Types.InAssembly(AssemblyOf("Energy")).ShouldNot().HaveDependencyOnAny("MQTTnet").GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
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

    [Fact]
    public void SEC_I4_04_only_the_Energy_engine_depends_on_the_indicator_command_publisher()
    {
        // BR-025 defence in depth: the only actuation path is the Energy engine (Jobs). DeviceIntegration may declare
        // (Contracts), implement (IndicatorCommandPublisher) and register (module entry point) it; nothing else may use it.
        const string publisher = "SpacePulse.Modules.DeviceIntegration.Contracts.IIndicatorCommandPublisher";
        var assemblies = Modules.Select(m => m.Assembly).Append(Assembly.Load("SpacePulse.Host")).ToArray();

        var consumers = Types.InAssemblies(assemblies).That().HaveDependencyOnAny(publisher).GetTypes()
            .Select(t => Outermost(t.ReflectionType))
            .Where(t => !string.Equals(t.FullName, publisher, StringComparison.Ordinal))
            .Distinct()
            .ToList();
        var offenders = consumers
            .Where(t => t.Namespace != "SpacePulse.Modules.Energy.Jobs")
            .Where(t => t.FullName != "SpacePulse.Modules.DeviceIntegration.Jobs.IndicatorCommandPublisher") // the implementation
            .Where(t => t != typeof(DeviceIntegrationModule)) // DI registration
            .Select(t => t.FullName)
            .ToList();

        Assert.Empty(offenders);
        Assert.Contains(consumers, t => t.FullName == "SpacePulse.Modules.Energy.Jobs.EnergyEngine"); // guard: the rule still sees its consumer
    }

    private static Type Outermost(Type type)
    {
        while (type.DeclaringType is { } outer)
        {
            type = outer;
        }

        return type;
    }

    private static string Describe(NetArchTest.Rules.TestResult result) => string.Join(", ", result.FailingTypes?.Select(t => t.FullName) ?? []);

    private static Assembly AssemblyOf(string module) => Modules.Single(m => m.Name == module).Assembly;
}
