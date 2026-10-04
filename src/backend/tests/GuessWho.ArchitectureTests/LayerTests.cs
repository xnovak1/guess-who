using NetArchTest.Rules;

namespace GuessWho.ArchitectureTests;

public class LayerTests
{
    public static TheoryData<string> ModuleNames => Modules.ModuleData();

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Domain_IsIndependentOfOuterLayersAndFrameworks(string module)
    {
        var domain = Modules.TryLoad(module, "Domain");
        if (domain is null)
        {
            return;
        }

        var result = Types.InAssembly(domain)
            .ShouldNot()
            .HaveDependencyOnAny(
                Modules.Namespace(module, "Application"),
                Modules.Namespace(module, "Infrastructure"),
                "Microsoft.EntityFrameworkCore",
                "Microsoft.AspNetCore",
                "Amazon")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue($"Offending types: {ModuleBoundaryTests.Offenders(result)}");
    }

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Application_DoesNotDependOnInfrastructureOrWeb(string module)
    {
        var application = Modules.TryLoad(module, "Application");
        application.ShouldNotBeNull();

        var result = Types.InAssembly(application)
            .ShouldNot()
            .HaveDependencyOnAny(
                Modules.Namespace(module, "Infrastructure"),
                "Microsoft.AspNetCore",
                "Microsoft.EntityFrameworkCore",
                "Npgsql",
                "Amazon",
                "AngleSharp")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue($"Offending types: {ModuleBoundaryTests.Offenders(result)}");
    }

    [Theory]
    [InlineData("Game")]
    [InlineData("Catalog")]
    public void Application_IsIndependentOfLlmProviders(string module)
    {
        var application = Modules.TryLoad(module, "Application");
        application.ShouldNotBeNull();

        var result = Types.InAssembly(application)
            .ShouldNot()
            .HaveDependencyOnAny("Microsoft.Extensions.AI", "OpenAI", "Anthropic", "OllamaSharp", "Azure.AI")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue($"Offending types: {ModuleBoundaryTests.Offenders(result)}");
    }

    [Theory]
    [InlineData(typeof(SharedKernel.Result))]
    [InlineData(typeof(SharedKernel.Infrastructure.Policies))]
    [InlineData(typeof(SharedKernel.AI.ChatClientFactory))]
    public void SharedKernel_DoesNotDependOnModules(Type sharedType)
    {
        var result = Types.InAssembly(sharedType.Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(Modules.Names.Select(m => $"GuessWho.{m}").ToArray())
            .GetResult();

        result.IsSuccessful.ShouldBeTrue($"Offending types: {ModuleBoundaryTests.Offenders(result)}");
    }
}
