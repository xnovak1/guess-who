using System.Reflection;

namespace GuessWho.ArchitectureTests;

public class ModuleCompositionTests
{
    public static TheoryData<string> ModuleNames => Modules.ModuleData();

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Infrastructure_ExposesModuleEntryPointWithOwnSchema(string module)
    {
        var infrastructure = Modules.TryLoad(module, "Infrastructure");
        infrastructure.ShouldNotBeNull();

        var entryPoint = infrastructure.GetType($"GuessWho.{module}.Infrastructure.{module}Module");
        entryPoint.ShouldNotBeNull($"{module} must expose a {module}Module composition entry point.");

        entryPoint.GetMethod($"Add{module}Module", BindingFlags.Public | BindingFlags.Static).ShouldNotBeNull();
        entryPoint.GetMethod($"Map{module}Endpoints", BindingFlags.Public | BindingFlags.Static).ShouldNotBeNull();

        var schema = entryPoint.GetField("Schema", BindingFlags.Public | BindingFlags.Static)?.GetRawConstantValue();
        schema.ShouldBe(module.ToLowerInvariant());
    }
}
