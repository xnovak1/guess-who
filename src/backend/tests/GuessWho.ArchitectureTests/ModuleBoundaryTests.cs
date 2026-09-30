using NetArchTest.Rules;

namespace GuessWho.ArchitectureTests;

public class ModuleBoundaryTests
{
    public static TheoryData<string> ModuleNames => Modules.ModuleData();

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Module_OnlyDependsOnOtherModulesThroughContracts(string module)
    {
        var forbidden = Modules.Names
            .Where(other => other != module)
            .SelectMany(other => Modules.ImplementationLayers.Select(layer => Modules.Namespace(other, layer)))
            .ToArray();

        foreach (var (_, layer, assembly) in Modules.All().Where(a => a.Module == module))
        {
            var result = Types.InAssembly(assembly)
                .ShouldNot()
                .HaveDependencyOnAny(forbidden)
                .GetResult();

            result.IsSuccessful.ShouldBeTrue(
                $"{module}.{layer} must reach other modules only via their Contracts. Offending types: {Offenders(result)}");
        }
    }

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Contracts_DoNotDependOnAnyModuleImplementation(string module)
    {
        var contracts = Modules.TryLoad(module, "Contracts");
        contracts.ShouldNotBeNull();

        var forbidden = Modules.Names
            .SelectMany(m => Modules.ImplementationLayers.Select(l => Modules.Namespace(m, l)))
            .ToArray();

        var result = Types.InAssembly(contracts)
            .ShouldNot()
            .HaveDependencyOnAny(forbidden)
            .GetResult();

        result.IsSuccessful.ShouldBeTrue($"Offending types: {Offenders(result)}");
    }

    internal static string Offenders(NetArchTest.Rules.TestResult result) =>
        string.Join(", ", result.FailingTypeNames ?? []);
}
