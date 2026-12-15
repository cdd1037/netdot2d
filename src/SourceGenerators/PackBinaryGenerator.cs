using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace NetDot2D.SourceGenerators;

// The primary constructor is the wire schema. Keep the codec static for trimmed and AOT games.
[Generator]
public sealed class PackBinaryGenerator : IIncrementalGenerator
{
    private static readonly DiagnosticDescriptor Unsupported = new(
        "S2PACK001", "Unsupported pack field", "Cannot encode {0}.{1}: {2}",
        "NetDot2D", DiagnosticSeverity.Error, true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var records = context.SyntaxProvider.CreateSyntaxProvider(
            static (node, _) => node is RecordDeclarationSyntax { ParameterList: not null },
            static (syntax, ct) => syntax.SemanticModel.Compilation.AssemblyName == "NetDot2D.Contract"
                ? syntax.SemanticModel.GetDeclaredSymbol((RecordDeclarationSyntax)syntax.Node, ct) as INamedTypeSymbol
                : null);
        context.RegisterSourceOutput(records, static (output, record) =>
        {
            if (record?.ContainingNamespace.ToDisplayString() == "NetDot2D.Pack")
                Generate(output, record);
        });
    }

    private static void Generate(SourceProductionContext context, INamedTypeSymbol record)
    {
        string name = record.Name;
        var ctor = record.InstanceConstructors.Single(c => c.DeclaringSyntaxReferences
            .Any(r => r.GetSyntax(context.CancellationToken) is RecordDeclarationSyntax));
        var args = new List<string>();
        var flags = new StringBuilder();
        var payload = new StringBuilder();
        int bits = 0;
        foreach (var field in ctor.Parameters)
        {
            if (name == "ScenePack" && field.Name == "Version")
            {
                args.Add("ScenePack.CurrentVersion"); // Already checked by the header reader.
                continue;
            }
            try
            {
                var type = field.Type;
                string value = $"v.@{field.Name}";
                string? guard = null, fallback = null;
                if (field.HasExplicitDefaultValue)
                {
                    if (bits == 64) throw new NotSupportedException("at most 64 optional fields per record");
                    string bit = $"(1UL << {bits++})";
                    fallback = field.ExplicitDefaultValue is null ? "null" :
                        Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatPrimitive(
                            field.ExplicitDefaultValue, quoteStrings: true, useHexadecimalNumbers: false);
                    if (type.SpecialType == SpecialType.System_Single) fallback += "f";
                    if (type.SpecialType == SpecialType.System_Double) fallback += "d";
                    string differs = type.SpecialType switch
                    {
                        SpecialType.System_Single => $"BitConverter.SingleToInt32Bits({value}) != BitConverter.SingleToInt32Bits({fallback})",
                        SpecialType.System_Double => $"BitConverter.DoubleToInt64Bits({value}) != BitConverter.DoubleToInt64Bits({fallback})",
                        _ when fallback == "null" => $"{value} is not null",
                        _ => $"{value} != {fallback}"
                    };
                    flags.AppendLine($"        if ({differs}) mask |= {bit};");
                    guard = $"(mask & {bit}) != 0";
                    if (type.SpecialType == SpecialType.System_Boolean)
                    {
                        args.Add(fallback == "true" ? $"(mask & {bit}) == 0" : guard);
                        continue; // The bit itself is the payload.
                    }
                    if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
                    {
                        type = nullable.TypeArguments[0];
                        value += ".GetValueOrDefault()";
                    }
                    else if (type.IsReferenceType)
                    {
                        type = type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
                        value += "!";
                    }
                }
                var codec = Codec(type, value, 0);
                args.Add(guard is null ? codec.Read : $"{guard} ? {codec.Read} : {fallback}");
                payload.Append("        ");
                if (guard is not null) payload.Append($"if ({guard}) ");
                payload.AppendLine(codec.Write + ";");
            }
            catch (NotSupportedException error)
            {
                context.ReportDiagnostic(Diagnostic.Create(Unsupported, field.Locations.FirstOrDefault(),
                    name, field.Name, error.Message));
                return;
            }
        }

        bool validate = record.GetMembers("Validate").Length != 0;
        var code = new StringBuilder()
            .AppendLine("// <auto-generated/>")
            .AppendLine("#nullable enable")
            .AppendLine("namespace NetDot2D.Pack;")
            .AppendLine("public static partial class PackBinary")
            .AppendLine("{")
            .AppendLine($"    private static {name} Read{name}(Reader r)")
            .AppendLine("    {");
        if (bits != 0) code.AppendLine($"        ulong mask = r.Mask({bits});");
        code.AppendLine($"        var v = new {name}(")
            .Append("            ").Append(string.Join(",\n            ", args)).AppendLine(");");
        if (validate) code.AppendLine("        v.Validate();");
        code.AppendLine("        return v;")
            .AppendLine("    }")
            .AppendLine($"    private static void Write{name}(Writer w, {name} v)")
            .AppendLine("    {");
        if (validate) code.AppendLine("        v.Validate();");
        if (bits != 0) code.AppendLine("        ulong mask = 0;").Append(flags).AppendLine("        w.UInt(mask);");
        code.Append(payload).AppendLine("    }").AppendLine("}");
        context.AddSource($"PackBinary.{name}.g.cs", SourceText.From(code.ToString(), Encoding.UTF8));
    }

    private static (string Read, string Write) Codec(ITypeSymbol type, string value, int depth)
    {
        string r = depth == 0 ? "r" : $"r{depth}";
        string w = depth == 0 ? "w" : $"w{depth}";
        string? primitive = type.SpecialType switch
        {
            SpecialType.System_String => type.NullableAnnotation == NullableAnnotation.Annotated ? "NullableString" : "String",
            SpecialType.System_Int32 => "Int",
            SpecialType.System_Single => "Float",
            SpecialType.System_Double => "Double",
            SpecialType.System_Boolean => "Bool",
            _ => null
        };
        if (primitive != null) return ($"{r}.{primitive}()", $"{w}.{primitive}({value})");

        if (type.NullableAnnotation == NullableAnnotation.Annotated)
            throw new NotSupportedException("use a default of null for optional fields");
        if (type is IArrayTypeSymbol { Rank: 1 } array) return Collection("Array", array.ElementType);
        if (type is INamedTypeSymbol { Name: "Dictionary", Arity: 2 } map &&
            map.ContainingNamespace.ToDisplayString() == "System.Collections.Generic" &&
            map.TypeArguments[0].SpecialType == SpecialType.System_String)
            return Collection("Map", map.TypeArguments[1]);
        if (type is INamedTypeSymbol { EnumUnderlyingType.SpecialType: SpecialType.System_Int32 })
            return ($"CheckedEnum(({type.Name}){r}.Int())", $"{w}.Int((int)CheckedEnum({value}))");
        if (type.IsRecord) return ($"Read{type.Name}({r})", $"Write{type.Name}({w}, {value})");
        throw new NotSupportedException($"unsupported type {type}");

        (string, string) Collection(string method, ITypeSymbol element)
        {
            int next = depth + 1;
            var nested = Codec(element, $"item{next}", next);
            return ($"{r}.{method}(static r{next} => {nested.Read})",
                $"{w}.{method}({value}, static (w{next}, item{next}) => {nested.Write})");
        }
    }
}
