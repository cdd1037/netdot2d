using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace NetDot2D.SourceGenerators;

[Generator]
public sealed class SignalGenerator : IIncrementalGenerator
{
    private static readonly DiagnosticDescriptor Unsupported = new(
        "S2SIG001", "Unsupported signal declaration",
        "Signal '{0}' must be a void EventHandler delegate with by-value arguments in a non-generic, top-level partial GodotObject class",
        "NetDot2D", DiagnosticSeverity.Error, true);
    private const string Suffix = "EventHandler";

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var signals = context.SyntaxProvider.ForAttributeWithMetadataName("Godot.SignalAttribute",
            static (node, _) => node is DelegateDeclarationSyntax,
            static (syntax, _) => (INamedTypeSymbol)syntax.TargetSymbol).Collect();
        context.RegisterSourceOutput(signals, Generate);
    }

    private static void Generate(SourceProductionContext context, ImmutableArray<INamedTypeSymbol> signals)
    {
        var groups = new Dictionary<ISymbol, List<INamedTypeSymbol>>(SymbolEqualityComparer.Default);
        foreach (var signal in signals.Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default))
        {
            var owner = signal.ContainingType;
            if (owner is null || owner.ContainingType is not null || owner.TypeKind != TypeKind.Class ||
                owner.Arity != 0 || signal.Arity != 0 ||
                signal.Name.Length <= Suffix.Length || !signal.Name.EndsWith(Suffix, StringComparison.Ordinal) ||
                signal.DelegateInvokeMethod is not { ReturnsVoid: true } invoke ||
                invoke.Parameters.Any(p => p.RefKind != RefKind.None || p.Type.IsRefLikeType ||
                    p.Type.TypeKind is TypeKind.Pointer or TypeKind.FunctionPointer) ||
                !owner.DeclaringSyntaxReferences.Any(r => r.GetSyntax(context.CancellationToken) is ClassDeclarationSyntax c &&
                    c.Modifiers.Any(SyntaxKind.PartialKeyword)) || !ExtendsGodot(owner))
            {
                context.ReportDiagnostic(Diagnostic.Create(Unsupported, signal.Locations.FirstOrDefault(), signal.Name));
                continue;
            }
            if (!groups.TryGetValue(owner, out var list)) groups.Add(owner, list = []);
            list.Add(signal);
        }

        foreach (var entry in groups)
        {
            var type = (INamedTypeSymbol)entry.Key;
            var ns = type.ContainingNamespace;
            var delegates = entry.Value.OrderBy(s => s.Name, StringComparer.Ordinal).ToArray();
            var src = new StringBuilder("#nullable enable\n");
            if (!ns.IsGlobalNamespace) src.Append("namespace ").Append(ns.ToDisplayString()).AppendLine(";");
            src.Append("partial class @").Append(type.Name).AppendLine(" {");
            INamedTypeSymbol? inherited = null;
            for (var parent = type.BaseType; parent is not null && inherited is null; parent = parent.BaseType)
                if (groups.ContainsKey(parent) || parent.GetTypeMembers("SignalName").Any(t => !t.IsStatic && !t.IsSealed))
                    inherited = parent;
            src.Append("public ").Append(inherited is null ? "" : "new ").Append("class SignalName");
            if (inherited is not null)
                src.Append(" : ").Append(inherited.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)).Append(".SignalName");
            src.AppendLine(" { protected SignalName() {}");
            foreach (var signal in delegates)
            {
                var name = signal.Name.Substring(0, signal.Name.Length - Suffix.Length);
                src.Append("public const string @").Append(name).Append(" = \"").Append(name).AppendLine("\";");
            }
            src.AppendLine("}");
            foreach (var signal in delegates)
                src.Append("public event @").Append(signal.Name).Append("? @").Append(signal.Name.Substring(0, signal.Name.Length - Suffix.Length)).AppendLine(";");
            src.AppendLine("protected override bool DispatchGeneratedSignal(string name, object?[] args) { switch (name) {");
            foreach (var signal in delegates)
            {
                var name = signal.Name.Substring(0, signal.Name.Length - Suffix.Length);
                var args = signal.DelegateInvokeMethod!.Parameters;
                src.Append("case SignalName.@").Append(name).AppendLine(":");
                src.Append("if (args.Length != ").Append(args.Length).AppendLine(") throw new global::System.ArgumentException(\"Wrong number of signal arguments\", nameof(args));");
                for (int i = 0; i < args.Length; i++)
                    src.Append("var arg").Append(i).Append(" = (")
                        .Append(args[i].Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat))
                        .Append(")args[").Append(i).AppendLine("]!;");
                src.Append('@').Append(name).Append("?.Invoke(").Append(string.Join(", ", Enumerable.Range(0, args.Length).Select(i => $"arg{i}"))).AppendLine(");");
                src.AppendLine("return true;");
            }
            src.AppendLine("default: return base.DispatchGeneratedSignal(name, args); } } }");
            using var hash = System.Security.Cryptography.SHA256.Create();
            var hint = BitConverter.ToString(hash.ComputeHash(
                Encoding.UTF8.GetBytes(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)))).Replace("-", "");
            context.AddSource(hint + ".Signals.g.cs", SourceText.From(src.ToString(), Encoding.UTF8));
        }
    }

    private static bool ExtendsGodot(INamedTypeSymbol type)
    {
        for (var candidate = type.BaseType; candidate is not null; candidate = candidate.BaseType)
            if (candidate.Name == "GodotObject" && candidate.ContainingNamespace.ToDisplayString() == "Godot") return true;
        return false;
    }
}
