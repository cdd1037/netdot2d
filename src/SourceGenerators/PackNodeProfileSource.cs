namespace NetDot2D.Pack;

// Shared syntax for the engine's default factory and an exported game's factory.
internal static class PackNodeProfileSource
{
    private static bool NeedsBinder(string kind)=>kind is
        "FileDialog" or "OptionButton" or "LineEdit" or "SpinBox" or "RichTextLabel" or "Tree";

    public static void Write(TextWriter writer,string name,IEnumerable<string> types,bool guardFeatures)
    {
        var kinds=types.ToArray();
        writer.WriteLine($"    internal static PackedNodeProfile {name} => new(");
        writer.WriteLine("        static (kind,nodeName) => kind switch");
        writer.WriteLine("        {");
        foreach(var kind in kinds)
        {
            var feature=kind is "Label" or "RichTextLabel" or "Tree"?"NETDOT2D_TEXT":
                kind is "AudioStreamPlayer" or "VideoStreamPlayer"?"NETDOT2D_AUDIO":null;
            if(guardFeatures&&feature is not null)writer.WriteLine("#if "+feature);
            writer.WriteLine($"            \"{kind}\" => new global::Godot.{kind}(),");
            if(guardFeatures&&feature is not null)writer.WriteLine("#endif");
        }
        writer.WriteLine($"            _ => throw new InvalidDataException($\"{{nodeName}}: unsupported node {{kind}}\")");
        writer.WriteLine("        },");
        writer.WriteLine("        static binding =>");
        writer.WriteLine("        {");
        writer.WriteLine("            switch(binding.Kind)");
        writer.WriteLine("            {");
        foreach(var kind in kinds.Where(NeedsBinder))
            writer.WriteLine($"                case \"{kind}\" when binding.Node is global::Godot.{kind} node: binding.Bind{kind}(node); break;");
        writer.WriteLine("                default: break;");
        writer.WriteLine("            }");
        writer.WriteLine("        });");
    }
}
