using System.Text;
using NetDot2D.Pack;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace NetDot2D.SourceGenerators;

[Generator]
public sealed class PackedNodeGenerator : IIncrementalGenerator
{
    private static readonly DiagnosticDescriptor InvalidProfile = new("S2PACK001", "Invalid NetDot2D node profile",
        "{0}", "NetDot2D", DiagnosticSeverity.Error, true);

    // The full and scene-specific factories share this list. Optional binders apply
    // serialized state to both native and script-derived instances of the node.
    private static readonly string[] Kinds =
    [
        "Node", "Timer", "Node2D", "Camera2D", "TileMapLayer", "CanvasLayer", "Sprite2D", "AnimatedSprite2D",
        "AnimationPlayer", "AnimationTree", "Button", "Control", "HBoxContainer", "VBoxContainer", "TextureRect",
        "ColorRect", "Panel", "PanelContainer", "MarginContainer", "CenterContainer", "GridContainer", "ScrollContainer",
        "FileDialog", "OptionButton", "TabContainer", "Tree", "HFlowContainer", "LineEdit", "SpinBox", "TextureButton",
        "CheckButton", "CheckBox", "HSlider", "VSlider", "ProgressBar", "HSeparator", "Label", "RichTextLabel",
        "AudioStreamPlayer", "VideoStreamPlayer", "Window", "SubViewport", "SubViewportContainer", "BackBufferCopy"
    ];

    private static readonly HashSet<string> SpecializedBinders =
        new(StringComparer.Ordinal) { "FileDialog", "OptionButton", "LineEdit", "SpinBox", "RichTextLabel" };

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var profile = context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
        {
            var global = options.GlobalOptions;
            global.TryGetValue("build_property.NetDot2DNodeProfile", out var mode);
            return mode;
        });
        var inputs = context.AdditionalTextsProvider.Combine(context.AnalyzerConfigOptionsProvider)
            .Select(static (input, token) =>
            {
                input.Right.GetOptions(input.Left).TryGetValue("build_metadata.AdditionalFiles.NetDot2DInput", out var role);
                string path = input.Left.Path;
                if (role == "pack")
                {
                    try
                    {
                        token.ThrowIfCancellationRequested();
                        // Do not ask Roslyn to decode the opaque binary AdditionalFile as text.
                        using var stream=File.OpenRead(path);
                        var scene=PackBinary.ReadScene(stream);
                        var kinds=scene.Nodes.Select(node=>node.Kind);
                        if(scene.Scenes is {} scenes)kinds=kinds.Concat(scenes.Values.SelectMany(nodes=>nodes.Select(node=>node.Kind)));
                        return (Role:role, Path:path, Text:string.Join("\n",kinds.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)), Error:(string?)null);
                    }
                    catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
                    {
                        return (Role:role, Path:path, Text:(string?)null, Error:error.Message);
                    }
                }
                return (Role:role, Path:path, Text:role=="keep"?input.Left.GetText(token)?.ToString():null, Error:(string?)null);
            })
            .Where(static input => input.Role is "pack" or "keep").Collect();
        context.RegisterSourceOutput(profile.Combine(inputs), static (context, value) =>
        {
            var (mode, files) = value;
            if (string.IsNullOrEmpty(mode)) return; // The analyzer also runs in game assemblies.
            try
            {
                HashSet<string> kinds;
                if (mode == "full") kinds = new(Kinds, StringComparer.Ordinal);
                else if (mode == "scene")
                {
                    kinds = new(StringComparer.Ordinal);
                    var packs = files.Where(f => f.Role == "pack").ToArray();
                    if (packs.Length!=1)
                        throw new InvalidDataException("Scene node profile requires a readable NetDot2DPack/scene.ndb.");
                    if (packs[0].Text is not {} sceneKinds)
                        throw new InvalidDataException($"Cannot read scene.ndb: {packs[0].Error}");
                    kinds.UnionWith(sceneKinds.Split('\n',StringSplitOptions.RemoveEmptyEntries));
                    foreach (var keep in files.Where(f => f.Role == "keep"))
                    {
                        if (keep.Text is null) throw new InvalidDataException($"Cannot read node keep-list {keep.Path}.");
                        foreach (var line in keep.Text.Split('\n'))
                        {
                            var kind = line.Split('#', 2)[0].Trim();
                            if (kind.Length != 0) kinds.Add(kind);
                        }
                    }
                }
                else throw new InvalidDataException($"Unknown NetDot2DNodeProfile '{mode}'. Use 'full' or 'scene'.");

                var unknown = kinds.Except(Kinds, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
                if (unknown.Length != 0)
                    throw new InvalidDataException("Unknown packed node kinds: " + string.Join(", ", unknown));
                context.AddSource("PackedNodeFactory.g.cs", SourceText.From(Generate(kinds, mode == "scene"), Encoding.UTF8));
            }
            catch (Exception error) when (error is InvalidDataException or InvalidOperationException or FormatException or KeyNotFoundException)
            {
                context.ReportDiagnostic(Diagnostic.Create(InvalidProfile, Location.None, error.Message));
            }
        });
    }

    private static string Generate(HashSet<string> kinds, bool sceneProfile)
    {
        var code = new StringBuilder("""
            // <auto-generated/>
            using System.IO;
            namespace NetDot2D.Runtime;
            internal sealed partial class SceneBinder
            {
                private static global::Godot.Node CreatePackedNode(global::NetDot2D.Pack.NodeRecord r) => r.Kind switch
                {
            """).AppendLine();
        foreach (var kind in Kinds.Where(kinds.Contains))
        {
            var feature = kind is "Label" or "RichTextLabel" or "Tree" ? "NETDOT2D_TEXT" : kind is "AudioStreamPlayer" or "VideoStreamPlayer" ? "NETDOT2D_AUDIO" : null;
            if (feature is not null) code.AppendLine("#if " + feature);
            code.AppendLine($"        \"{kind}\" => new global::Godot.{kind}(),");
            if (feature is not null) code.AppendLine("#endif");
        }
        var suffix = sceneProfile ? " (not included in the scene node profile or an enabled feature)" : "";
        code.AppendLine($"        _ => throw new InvalidDataException($\"{{r.Name}}: unsupported node {{r.Kind}}{suffix}\")");
        code.AppendLine("    };");
        code.AppendLine("    private void BindPackedNode(global::Godot.Node n, global::NetDot2D.Pack.NodeRecord r)");
        code.AppendLine("    {");
        code.AppendLine("        switch (r.Kind)");
        code.AppendLine("        {");
        foreach (var kind in Kinds.Where(k => kinds.Contains(k) && SpecializedBinders.Contains(k)))
        {
            code.AppendLine($"            case \"{kind}\" when n is global::Godot.{kind} control: Bind{kind}(control, r); break;");
        }
        code.AppendLine("            default: break;");
        code.AppendLine("        }");
        code.AppendLine("    }");
        code.AppendLine("}");
        return code.ToString();
    }
}
