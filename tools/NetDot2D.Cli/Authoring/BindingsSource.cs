using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NetDot2D.Pack;

namespace NetDot2D.Cli.Authoring;

internal sealed partial class SourceExporter
{
    private sealed record ScriptType(string Qualified, Dictionary<string, ExportFieldKind?> Exports, string[] Resources)
    {
        public string Shape => JsonSerializer.Serialize(new { Qualified, Exports = Exports.OrderBy(x => x.Key, StringComparer.Ordinal), Resources });
    }
    private readonly Dictionary<string, ScriptType> _scriptTypes = new(StringComparer.Ordinal);

    private ScriptType Script(string path)
    {
        if (_scriptTypes.TryGetValue(path, out var cached)) return cached;
        if (!path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{path}: only C# scripts are supported");
        var file = FilePath(path, binding: true);
        var stamp = inputs is null ? null : PackInputs.Digest(file);
        var script = ReadScript(file, path);
        inputs?.TrackScript(file, stamp, script.Shape);
        foreach (var resource in script.Resources) IncludeResource(resource, path, optional: true);
        return _scriptTypes[path] = script;
    }

    internal static string ScriptShape(string file) => ReadScript(file, file).Shape;

    private static ScriptType ReadScript(string file, string path)
    {
        var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file), path: path);
        if (tree.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error) is { } diagnostic)
            throw new InvalidDataException(diagnostic.ToString());
        var name = Path.GetFileNameWithoutExtension(path);
        var types = tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Where(t => t.Identifier.ValueText == name && !t.Ancestors().OfType<TypeDeclarationSyntax>().Any()).ToArray();
        if (types.Length != 1 || types[0].TypeParameterList is not null)
            throw new InvalidDataException($"{path}: expected one non-generic top-level class named {name}");
        var type = types[0];
        var namespaceParts = type.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse()
            .SelectMany(ns => ns.Name.DescendantTokens().Where(t => t.IsKind(SyntaxKind.IdentifierToken)).Select(t => t.ValueText));
        string qualified = string.Join('.', namespaceParts.Append(name));
        static bool Exported(SyntaxList<AttributeListSyntax> lists) => lists.SelectMany(l => l.Attributes)
            .Any(a => a.Name.ToString().Split('.').Last() is "Export" or "ExportAttribute");
        var exports = new Dictionary<string, ExportFieldKind?>(StringComparer.Ordinal);
        foreach (var member in type.Members)
        {
            if (member is PropertyDeclarationSyntax prop && Exported(prop.AttributeLists) &&
                prop.Modifiers.Any(m => m.IsKind(SyntaxKind.PublicKeyword)))
                exports.Add(prop.Identifier.ValueText, Kind(prop.Type));
            if (member is FieldDeclarationSyntax field && Exported(field.AttributeLists) &&
                field.Modifiers.Any(m => m.IsKind(SyntaxKind.PublicKeyword)))
                foreach (var variable in field.Declaration.Variables)
                    exports.Add(variable.Identifier.ValueText, Kind(field.Declaration.Type));
        }
        return new(qualified, exports, LiteralResources(type).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray());
        static ExportFieldKind? Kind(TypeSyntax syntax) => syntax.ToString().TrimEnd('?').Split('.').Last() switch
        {
            "int" or "Int32" => ExportFieldKind.Number,
            "string" or "String" => ExportFieldKind.String,
            "NodePath" => ExportFieldKind.NodePath,
            "Texture2D" => ExportFieldKind.Texture,
            "PackedScene" => ExportFieldKind.Scene,
            _ => null
        };
    }

    // Only examine scripts reached from scenes. Unused tools, tests and sample
    // levels elsewhere in the project must not grow the player's resource pack.
    private static IEnumerable<string> LiteralResources(ClassDeclarationSyntax type)
    {
        foreach (var call in type.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (call.ArgumentList.Arguments is not [{ Expression: LiteralExpressionSyntax literal }] ||
                literal.Token.Value is not string path || !PackResourcePath.Canonical(path)) continue;
            bool scene = path.EndsWith(".tscn", StringComparison.OrdinalIgnoreCase);
            if (call.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ChangeSceneToFile" }
                or MemberBindingExpressionSyntax { Name.Identifier.ValueText: "ChangeSceneToFile" })
            {
                if (scene) yield return path;
            }
            else if (call.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Load" } load &&
                     load.Expression.GetLastToken().ValueText is "GD" or "ResourceLoader" &&
                     (scene || PackResourcePath.IsTexture(path) || PackResourcePath.IsShader(path) || PackResourcePath.IsVideo(path)))
                yield return path;
        }
    }

    private string BindScript(string path, Dictionary<string, AuthoredValue> remaining, Dictionary<string, ExportField> fields)
    {
        var script = Script(path);
        foreach (var (name, kind) in script.Exports)
        {
            if (!remaining.Remove(name, out var raw)) continue; // Retain the initializer from the C# script.
            string? scene = null;
            var type = kind ?? throw raw.Value.Error($"unsupported exported C# field {name}");
            fields.Add(name, type switch
            {
                ExportFieldKind.Number => new(type, raw.Value.Int()),
                ExportFieldKind.String => new(type, Text: raw.Value.Text()),
                ExportFieldKind.NodePath => new(type, Text: raw.Value.AsCall("NodePath", 1).Args[0].Text()),
                ExportFieldKind.Texture => new(type, Asset: raw.Value.Data is null ? null : Texture(External(raw))),
                ExportFieldKind.Scene => new(type, Text: scene = raw.Value.Data is null ? null : External(raw)),
                _ => throw raw.Value.Error($"unsupported exported C# field {name}")
            });
            if (scene is not null) _references.Add(scene);
        }
        return script.Qualified;
    }
}
