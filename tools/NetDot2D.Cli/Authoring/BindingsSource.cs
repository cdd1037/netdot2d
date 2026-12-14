using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NetDot2D.Pack;

namespace NetDot2D.Cli.Authoring;

internal sealed partial class SourceExporter
{
    private sealed record ScriptType(string Qualified, Dictionary<string,string> Exports)
    {
        public string Shape => JsonSerializer.Serialize(new { Qualified, Exports = Exports.OrderBy(x => x.Key, StringComparer.Ordinal) });
    }
    private readonly Dictionary<string,ScriptType> _scriptTypes = new(StringComparer.Ordinal);

    private ScriptType Script(string path)
    {
        if (_scriptTypes.TryGetValue(path, out var cached)) return cached;
        if (!path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{path}: only C# scripts are supported");
        var file = FilePath(path, binding: true);
        var stamp = PackInputs.FileStamp.Read(file, hashContents: true);
        var script = ReadScript(file, path);
        inputs?.TrackScript(file, stamp, script.Shape);
        return _scriptTypes[path] = script;
    }

    internal static string ScriptShape(string file) => ReadScript(file, file).Shape;

    private static ScriptType ReadScript(string file, string path)
    {
        var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file), path:path);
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
        string qualified = string.Join('.',namespaceParts.Append(name));
        static bool Exported(SyntaxList<AttributeListSyntax> lists) => lists.SelectMany(l=>l.Attributes)
            .Any(a=>a.Name.ToString().Split('.').Last() is "Export" or "ExportAttribute");
        var exports = new Dictionary<string,string>(StringComparer.Ordinal);
        foreach (var member in type.Members)
        {
            if (member is PropertyDeclarationSyntax prop && Exported(prop.AttributeLists) &&
                prop.Modifiers.Any(m=>m.IsKind(SyntaxKind.PublicKeyword)))
                exports.Add(prop.Identifier.ValueText, Kind(prop.Type));
            if (member is FieldDeclarationSyntax field && Exported(field.AttributeLists) &&
                field.Modifiers.Any(m=>m.IsKind(SyntaxKind.PublicKeyword)))
                foreach (var variable in field.Declaration.Variables)
                    exports.Add(variable.Identifier.ValueText, Kind(field.Declaration.Type));
        }
        return new(qualified,exports);
        static string Kind(TypeSyntax syntax) => syntax.ToString().TrimEnd('?').Split('.').Last() switch
        {
            "int" or "Int32" => "Number",
            "string" or "String" => "String",
            "NodePath" => "NodePath",
            "Texture2D" => "Texture",
            "PackedScene" => "Scene",
            _ => ""
        };
    }

    private string BindScript(string path, Dictionary<string,AuthoredValue> remaining, Dictionary<string,ExportField> fields)
    {
        var script = Script(path);
        if (!_scripts.TryGetValue(script.Qualified, out var types))
            _scripts.Add(script.Qualified, types = new(StringComparer.Ordinal));
        foreach (var (name, kind) in script.Exports)
        {
            if (!remaining.Remove(name, out var raw)) continue; // Retain the initializer from the C# script.
            string? scene = null;
            fields.Add(name, kind switch
            {
                "Number" => new(kind,raw.Value.Int(),null),
                "String" => new(kind,0,null,raw.Value.Text()),
                "NodePath" => new(kind,0,null,raw.Value.AsCall("NodePath",1).Args[0].Text()),
                "Texture" => new(kind,0,raw.Value.Data is null?null:Texture(External(raw))),
                "Scene" => new(kind,0,null,scene=raw.Value.Data is null?null:External(raw)),
                _ => throw raw.Value.Error($"unsupported exported C# field {name}")
            });
            if (scene is not null) _references.Add(scene);
            types[name] = kind;
        }
        return script.Qualified;
    }

    private void WriteBindings(ScenePack pack)
    {
        using var w = File.CreateText(Path.Combine(output,"Bindings.g.cs"));
        w.WriteLine("""
            #nullable enable
            using System.IO;
            using Godot;
            namespace NetDot2D.Runtime {
            internal static class Bindings
            {
            """);
        w.WriteLine("#if NETDOT2D_GAME_NODE_PROFILE");
        var nodes=pack.Scenes is {} scenes?pack.Nodes.Concat(scenes.Values.SelectMany(scene=>scene)):pack.Nodes;
        PackNodeProfileSource.Write(w,"NodeProfile",nodes.Select(node=>node.Kind).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal),false);
        w.WriteLine("#endif");
        w.WriteLine("""
                public static int Run(string[] args)
                {
            #if NETDOT2D_GAME_NODE_PROFILE
                    return Player.RunWithNodeProfile(args, NodeProfile, Create);
            #else
                    return Player.Run(args, Create);
            #endif
                }
            #if NETDOT2D_BOUND_GAME
                public static Node Create(NetDot2D.Pack.NodeRecord r, Assets a) => Create(new ScriptBinding(r,a));
            #endif
                public static Node Create(ScriptBinding binding)
                {
                    switch (binding.Script)
                    {
            """);
        foreach (var (script,fields) in _scripts)
        {
            w.WriteLine($"            case {Literal(script)}: {{");
            w.WriteLine($"                var n = new global::{string.Join('.',script.Split('.').Select(p=>"@"+p))}();");
            foreach (var (name,kind) in fields)
            {
                w.WriteLine($"                {{ if (binding.TryGet{kind}({Literal(name)}, out var value)) n.@{name} = value!; }}");
            }
            w.WriteLine("                return n; }");
        }
        w.WriteLine("""
                        default: throw new InvalidDataException(binding.NodeName + ": unknown script " + binding.Script);
                    }
                }
            }
            }
            """);
        WriteSignalBindings(w);
        static string Literal(string text) => JsonSerializer.Serialize(text);
    }
}
