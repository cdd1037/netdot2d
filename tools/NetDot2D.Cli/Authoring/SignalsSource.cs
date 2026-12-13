using System.Text.Json;
using Microsoft.CodeAnalysis.CSharp;
using NetDot2D.Pack;

namespace NetDot2D.Cli.Authoring;

internal sealed record AuthoredConnection(AuthoredNode Target, SceneSignal Signal, string Method);

internal sealed partial class SourceExporter
{
    private readonly SortedDictionary<string,HashSet<(SceneSignal Signal,string Method)>> _signalBindings = new(StringComparer.Ordinal);

    private static void ReadConnection(AuthoredNode root, Section connection)
    {
        foreach (string key in connection.Header.Keys)
            if (key is not ("from" or "to" or "signal" or "method" or "flags" or "binds" or "unbinds"))
                throw new InvalidDataException($"{connection.At}: unsupported connection attribute {key}");
        if (connection.Properties.Count != 0)
            throw new InvalidDataException($"{connection.At}: unsupported connection properties");
        if ((connection.Header.GetValueOrDefault("flags")?.Int() ?? 2) is not (0 or 2) ||
            (connection.Header.GetValueOrDefault("unbinds")?.Int() ?? 0) != 0 ||
            connection.Header.TryGetValue("binds", out var binds) && binds.Data is not Value[] { Length: 0 })
            throw new InvalidDataException($"{connection.At}: only ordinary scene connections without bound or unbound arguments are supported");

        var from = connection.Need("from");
        var to = connection.Need("to");
        var source = root.Find(from.Text(), from);
        var target = root.Find(to.Text(), to);
        var signal = connection.Need("signal");
        string name = signal.Text();
        var kind = (name,source.Kind) switch
        {
            ("pressed","Button" or "CheckBox") => SceneSignal.Pressed,
            ("toggled","Button" or "CheckBox") => SceneSignal.Toggled,
            ("value_changed","SpinBox") => SceneSignal.ValueChanged,
            ("timeout","Timer") => SceneSignal.Timeout,
            _ => throw signal.Error($"unsupported authored signal {name} on {source.Kind}")
        };
        var methodValue = connection.Need("method");
        string method = methodValue.Text();
        if (method.StartsWith('@') || !(SyntaxFacts.IsValidIdentifier(method) || SyntaxFacts.GetKeywordKind(method) != SyntaxKind.None))
            throw methodValue.Error($"invalid C# scene handler name {method}");
        // Resolve paths relative to the declaring scene. Keep identities through instancing and overrides.
        (source.Connections ??= []).Add(new(target,kind,method));
    }

    private SceneConnection[] BakeConnections(List<AuthoredConnection> connections, Dictionary<AuthoredNode,int> ids, List<NodeRecord> nodes)
    {
        var result = new List<SceneConnection>(connections.Count);
        foreach (var connection in connections.Distinct())
        {
            int target = ids[connection.Target];
            var script = nodes[target].Script
                ?? throw new InvalidDataException($"{connection.Target.At}: scene handler {connection.Method} requires a C# script on {connection.Target.Name}");
            if (!_signalBindings.TryGetValue(script,out var handlers))
                _signalBindings.Add(script,handlers = []);
            handlers.Add((connection.Signal,connection.Method));
            result.Add(new(target,connection.Signal,connection.Method));
        }
        return result.ToArray();
    }

    private void WriteSignalBindings(TextWriter w)
    {
        foreach (var (script,methods) in _signalBindings)
        {
            var parts = script.Split('.').Select(p=>"@"+p).ToArray();
            if (parts.Length > 1)
                w.WriteLine($"namespace {string.Join('.',parts,0,parts.Length-1)} {{");
            w.WriteLine($"partial class {parts[^1]} : global::NetDot2D.Runtime.IAuthoredSignalTarget {{");
            w.WriteLine("""
                global::System.Delegate? global::NetDot2D.Runtime.IAuthoredSignalTarget.GetHandler(global::NetDot2D.Pack.SceneSignal signal, string method) =>
                    (signal,method) switch {
                """);
            foreach (var (signal,method) in methods.OrderBy(m=>m.Signal).ThenBy(m=>m.Method,StringComparer.Ordinal))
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
