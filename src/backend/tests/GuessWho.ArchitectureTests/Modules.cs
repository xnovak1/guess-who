using System.Reflection;

namespace GuessWho.ArchitectureTests;

/// <summary>Catalog of the backend modules and their layer assemblies.</summary>
internal static class Modules
{
    public static readonly string[] Names = ["Billing", "Catalog", "Game", "Identity", "Statistics"];

    public static readonly string[] Layers = ["Domain", "Application", "Infrastructure", "Contracts"];

    public static readonly string[] ImplementationLayers = ["Domain", "Application", "Infrastructure"];

    public static string Namespace(string module, string layer) => $"GuessWho.{module}.{layer}";

    public static Assembly? TryLoad(string module, string layer)
    {
        try
        {
            return Assembly.Load(Namespace(module, layer));
        }
        catch (FileNotFoundException)
        {
            // Not every module has every layer (Identity has no Domain project).
            return null;
        }
    }

    public static IEnumerable<(string Module, string Layer, Assembly Assembly)> All() =>
        from module in Names
        from layer in Layers
        let assembly = TryLoad(module, layer)
        where assembly is not null
        select (module, layer, assembly);

    public static TheoryData<string> ModuleData() => new(Names);
}
