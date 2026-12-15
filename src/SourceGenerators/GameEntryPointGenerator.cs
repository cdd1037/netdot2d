using Microsoft.CodeAnalysis;

namespace NetDot2D.SourceGenerators;

[Generator]
public sealed class GameEntryPointGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // Bindings.g.cs is an ordinary compiler input. A user-supplied Main or
        // top-level program takes precedence without a second MSBuild setting.
        var needsEntry = context.CompilationProvider.Select(static (compilation, token) =>
            compilation.Options.OutputKind is OutputKind.ConsoleApplication or OutputKind.WindowsApplication &&
            compilation.Assembly.GetTypeByMetadataName("NetDot2D.Runtime.Bindings") is not null &&
            compilation.GetEntryPoint(token) is null);
        context.RegisterSourceOutput(needsEntry, static (output, enabled) =>
        {
            if (enabled) output.AddSource("NetDot2D.Entry.g.cs", """
                namespace NetDot2D.Runtime;
                internal static class GameEntryPoint
                {
                    private static int Main(string[] args) =>
                        Bindings.Run(args is [] or ["capture", ..] or ["-h" or "--help"] ? args : ["--", .. args]);
                }
                """);
        });
    }
}
