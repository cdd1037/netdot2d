using System.Text.Json;
using NetDot2D.Pack;

namespace NetDot2D.Cli.Authoring;

// Both exporters collect script metadata differently, but games have one binding ABI.
internal sealed class GameBindings
{
    private readonly SortedDictionary<string, SortedDictionary<string, ExportFieldKind>> _scripts = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, HashSet<(SceneSignal Signal, string Method)>> _signalBindings = new(StringComparer.Ordinal);

    private readonly SortedSet<string> _nodeKinds = new(StringComparer.Ordinal);

    // Only the final records count. An instanced scene may replace a script or
    // override its properties before its local connection indices are resolved.
    public static int Write(string output, ScenePack pack)
    {
        var bindings = new GameBindings();
        bindings.Collect(pack.Nodes);
        if (pack.Scenes is not null)
            foreach (var nodes in pack.Scenes.Values) bindings.Collect(nodes);
        using var writer = File.CreateText(Path.Combine(output, "Bindings.g.cs"));
        bindings.WriteSource(writer);
        return bindings._scripts.Count;
    }

    private void Collect(NodeRecord[] nodes)
    {
        foreach (var node in nodes)
        {
            _nodeKinds.Add(node.Kind);
            if (node.Script is { } script)
            {
                if (!_scripts.TryGetValue(script, out var fields))
                    _scripts.Add(script, fields = new(StringComparer.Ordinal));
                foreach (var (name, field) in node.Fields)
                {
                    if (fields.TryGetValue(name, out var previous) && previous != field.Kind)
                        throw new InvalidDataException($"{script}.{name}: inconsistent field types {previous} and {field.Kind}");
                    fields[name] = field.Kind;
                }
            }

            if (node.Connections is null) continue;
            foreach (var connection in node.Connections)
            {
                if ((uint)connection.Target >= (uint)nodes.Length || nodes[connection.Target].Script is not { } target)
                    throw new InvalidDataException($"{node.Name}: missing scripted target for {connection.Method}");
                if (!_signalBindings.TryGetValue(target, out var handlers))
                    _signalBindings.Add(target, handlers = []);
                handlers.Add((connection.Signal, connection.Method));
            }
        }
    }

    private void WriteSource(TextWriter w)
    {
        w.WriteLine("""
            #nullable enable
            using System.IO;
            using Godot;
            namespace NetDot2D.Runtime {
            internal static class Bindings
            {
            """);
        w.WriteLine("#if NETDOT2D_GAME_NODE_PROFILE");
        PackNodeProfileSource.Write(w, "NodeProfile", _nodeKinds, guardFeatures: false);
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
        foreach (var (script, fields) in _scripts)
        {
            w.WriteLine($"            case {Literal(script)}: {{");
            w.WriteLine($"                var n = new global::{string.Join('.', script.Split('.').Select(p => "@" + p))}();");
            foreach (var (name, kind) in fields)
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
    private void WriteSignalBindings(TextWriter w)
    {
        foreach (var (script, methods) in _signalBindings)
        {
            var parts = script.Split('.').Select(p => "@" + p).ToArray();
            if (parts.Length > 1)
                w.WriteLine($"namespace {string.Join('.', parts, 0, parts.Length - 1)} {{");
            w.WriteLine($"partial class {parts[^1]} : global::NetDot2D.Runtime.IAuthoredSignalTarget {{");
            w.WriteLine("""
                global::System.Delegate? global::NetDot2D.Runtime.IAuthoredSignalTarget.GetHandler(global::NetDot2D.Pack.SceneSignal signal, string method) =>
                    (signal,method) switch {
                """);
            foreach (var (signal, method) in methods.OrderBy(m => m.Signal).ThenBy(m => m.Method, StringComparer.Ordinal))
            {
                string type = signal switch
                {
                    SceneSignal.Toggled => "Action<bool>",
                    SceneSignal.ValueChanged => "Action<double>",
                    _ => "Action"
                };
                w.WriteLine($"        (global::NetDot2D.Pack.SceneSignal.{signal}, {JsonSerializer.Serialize(method)}) => (global::System.{type})@{method},");
            }
            w.WriteLine("        _ => null };");
            w.WriteLine("}");
            if (parts.Length > 1) w.WriteLine("}");
        }
    }
}
