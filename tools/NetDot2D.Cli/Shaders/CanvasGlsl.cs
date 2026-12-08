using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace NetDot2D.Cli.Shaders;

internal static class CanvasGlsl
{
    private static readonly Regex Call = new(@"\b(\w+)\s*\(");
    private static readonly Regex Slot = new("@@([A-Z]+)@@");
    private const string Time = "#define TIME (s2_frame.x)\n";
    private const string VertexBuiltins =
        Time + "#define s2_local_to_canvas mat4(vec4(s2_basis.xy,0,0),vec4(s2_basis.zw,0,0),vec4(0,0,1,0),vec4(s2_canvas.zw,0,1))\n";
    private const string FragmentBuiltins = Time + "#define SCREEN_PIXEL_SIZE (s2_frame.yz)\n" +
        "#define SCREEN_UV (gl_FragCoord.xy*SCREEN_PIXEL_SIZE)\n" +
        "#define TEXTURE_PIXEL_SIZE (1.0/vec2(textureSize(TEXTURE,0)))\n";

    internal static string Template(string name)
    {
        using var reader = new StreamReader(typeof(CanvasGlsl).Assembly.GetManifestResourceStream($"NetDot2D.Shaders.{name}.glsl")
            ?? throw new InvalidOperationException($"Missing shader template: {name}"));
        return Normalize(reader.ReadToEnd());
    }

    internal static string Normalize(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');

    public static string Emit(CanvasProfile p, bool vertex, bool external)
    {
        var stage = vertex ? "vertex" : "fragment";
        var (body, line) = p.Stages.GetValueOrDefault(stage, ("", 1));
        var definitions = new StringBuilder();
        if (external) definitions.Append(vertex ? VertexBuiltins : FragmentBuiltins);
        for (int i = 0; i < p.Names.Count; i++) definitions.Append(CultureInfo.InvariantCulture, $"#define {p.Names[i]} s2_values[{i}]\n");
        for (int i = 0; i < p.VectorNames.Count; i++)
        {
            var kind = p.VectorKinds[i];
            var value = "s2_vectors[" + i.ToString(CultureInfo.InvariantCulture) + "]" + (kind switch
            {
                "vec2" => ".xy", "vec3" => ".xyz", "vec4" or "color" => "", _ => ".x"
            });
            if (kind == "int") value = FormattableString.Invariant($"((int({value})<<16)|int(s2_vectors[{i}].y))");
            if (kind == "bool") value = $"({value}!=0.0)";
            definitions.Append($"#define {p.VectorNames[i]} {value}\n");
        }
        foreach (var constant in p.Constants) definitions.Append(constant);
        var calls = new HashSet<string>(StringComparer.Ordinal);
        void AddCalls(string text)
        {
            foreach (Match m in Call.Matches(text)) calls.Add(m.Groups[1].Value);
        }
        AddCalls(body);
        int count;
        do
        {
            count = calls.Count;
            foreach (var (name, glsl) in p.Helpers)
                if (calls.Contains(name)) AddCalls(glsl);
        } while (calls.Count != count);
        foreach (var (name, glsl) in p.Helpers)
            if (calls.Contains(name)) definitions.Append(glsl);

        var varyings = new StringBuilder();
        for (int i = 0; i < p.Varyings.Count; i++)
        {
            var (name, kind) = p.Varyings[i];
            varyings.Append(CultureInfo.InvariantCulture, $"layout(location={i + 2}) {(vertex ? "out" : "in")} {kind} {name};\n");
        }
        var samplers = new StringBuilder();
        for (int i = 0; i < p.Samplers.Count; i++)
            samplers.Append(CultureInfo.InvariantCulture, $"layout(set=2,binding={i + 1}) uniform sampler2D {p.Samplers[i].Name};\n");

        string members = p.VectorNames.Count > 0 || external ? " vec4 s2_vectors[6];" : "";
        if (external) members += vertex ? "vec4 s2_frame; vec4 s2_vertex_color;" : "vec4 s2_frame;";
        return Slot.Replace(Template(stage), m => m.Groups[1].Value switch
        {
            "MEMBERS" => members, "SAMPLERS" => samplers.ToString(),
            "VARYINGS" => varyings.ToString(), "DEFS" => definitions.ToString(),
            "LINE" => line.ToString(CultureInfo.InvariantCulture), "BODY" => body,
            "COLOR" => external ? "s2_vertex_color" : "vec4(1)",
            "TINT" => external ? "" : "*s2_tint",
            _ => throw new InvalidOperationException($"Unknown GLSL template slot {m.Value}")
        });
    }
}
