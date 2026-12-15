using Microsoft.CodeAnalysis.CSharp;
using NetDot2D.Pack;

namespace NetDot2D.Cli.Authoring;

internal sealed record AuthoredConnection(AuthoredNode Target, SceneSignal Signal, string Method);

internal sealed partial class SourceExporter
{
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
        var kind = (name, source.Kind) switch
        {
            ("pressed", "Button" or "CheckBox" or "CheckButton" or "TextureButton" or "OptionButton") => SceneSignal.Pressed,
            ("toggled", "Button" or "CheckBox" or "CheckButton" or "TextureButton" or "OptionButton") => SceneSignal.Toggled,
            ("value_changed", "SpinBox" or "HSlider" or "VSlider" or "ProgressBar") => SceneSignal.ValueChanged,
            ("timeout", "Timer") => SceneSignal.Timeout,
            _ => throw signal.Error($"unsupported authored signal {name} on {source.Kind}")
        };
        var methodValue = connection.Need("method");
        string method = methodValue.Text();
        if (method.StartsWith('@') || !(SyntaxFacts.IsValidIdentifier(method) || SyntaxFacts.GetKeywordKind(method) != SyntaxKind.None))
            throw methodValue.Error($"invalid C# scene handler name {method}");
        // Resolve paths relative to the declaring scene. Keep identities through instancing and overrides.
        (source.Connections ??= []).Add(new(target, kind, method));
    }

    private static SceneConnection[] BakeConnections(List<AuthoredConnection> connections, Dictionary<AuthoredNode, int> ids, List<NodeRecord> nodes)
    {
        var result = new List<SceneConnection>(connections.Count);
        foreach (var connection in connections.Distinct())
        {
            int target = ids[connection.Target];
            if (nodes[target].Script is null)
                throw new InvalidDataException($"{connection.Target.At}: scene handler {connection.Method} requires a C# script on {connection.Target.Name}");
            result.Add(new(target, connection.Signal, connection.Method));
        }
        return result.ToArray();
    }
}
