using System.Globalization;
using System.Text.RegularExpressions;

namespace NetDot2D.Cli.Shaders;

internal sealed class CanvasProfile
{
    public List<string> Names { get; } = [];
    public List<double> Defaults { get; } = [];
    public List<string> VectorNames { get; } = [];
    public List<string> VectorKinds { get; } = [];
    public List<double> VectorDefaults { get; } = [];
    public List<(string Name, bool Linear, bool Mipmaps)> Samplers { get; } = [];
    public List<(string Name, string Kind)> Varyings { get; } = [];
    public Dictionary<string, (string Body, int Line)> Stages { get; } = new(StringComparer.Ordinal);
    public List<string> Constants { get; } = [];
    public List<(string Name, string Glsl)> Helpers { get; } = [];
    public int Blend { get; private set; }
    public int ScreenSampler { get; private set; } = -1;

    private const string Number = @"[-+]?(?:\d+(?:\.\d*)?|\.\d+)(?:[Ee][-+]?\d+)?";
    private static readonly Regex Ranged = new(@"\Ahint_range\s*\(\s*" + Number + @"\s*,\s*" + Number + @"(?:\s*,\s*" + Number + @")?\s*\)\z");
    private static readonly Regex Numeric = new(@"\A" + Number + @"\z");
    private static readonly Regex Declaration = new("""
        \G\s*(?:shader_type\s+(?<shader>\w+)\s*;|render_mode\s+(?<mode>[\w,\s]+);
        |uniform\s+(?<type>float|int|bool|vec[234]|sampler2D)\s+(?<name>[A-Za-z_]\w*)
        (?:\s*:\s*(?<hint>(?:[\w,\s]|\([^();]*\))+?))?(?:\s*=\s*(?<default>[^;]+))?\s*;
        |const\s+(?<ctype>int|float|bool)\s+(?<cname>[A-Za-z_]\w*)\s*=\s*(?<cvalue>[^;]+)\s*;
        |varying\s+(?<vtype>float|vec[234])\s+(?<vname>[A-Za-z_]\w*)\s*;
        |void\s+(?<stage>vertex|fragment)\s*\(\s*\)\s*\{
        |(?<helper>(?:bool|float|int|vec[234])\s+(?<helpername>[A-Za-z_]\w*)\s*\([^(){};]*\))\s*\{)
        """, RegexOptions.IgnorePatternWhitespace, TimeSpan.FromSeconds(2));
    private static readonly Regex Matrix = new(@"\bCANVAS_MATRIX\s*\*\s*MODEL_MATRIX\b");
    private static readonly Regex Blocked = new(@"\b(?:LIGHT\w*|SCREEN_MATRIX|INSTANCE_CUSTOM|VERTEX_ID|FRAGCOORD)\b");
    private static readonly Regex SplitMatrix = new(@"\b(?:MODEL_MATRIX|CANVAS_MATRIX)\b");
    private static readonly Regex FragmentOnly = new(@"\b(?:discard|SCREEN_UV|SCREEN_PIXEL_SIZE|TEXTURE_PIXEL_SIZE|textureLod)\b");
    private static readonly Regex Comment = new(@"//[^\n]*|/\*.*?\*/", RegexOptions.Singleline);

    public static CanvasProfile Parse(string source, string path)
    {
        var profile = new CanvasProfile();
        var src = Comment.Replace(source, m => BlankComment(m.Value));
        var declarations = new HashSet<string>(StringComparer.Ordinal);
        bool shader = false;
        string[]? modes = null;
        InvalidDataException Error(string text) => new($"{path}: {text}");
        int Line(int at) => 1 + src.AsSpan(0, Math.Min(at, src.Length)).Count('\n');

        try
        {
            for (int at = 0; at < src.Length;)
            {
                while (at < src.Length && char.IsWhiteSpace(src[at])) at++;
                if (at == src.Length) break;
                var m = Declaration.Match(src, at);
                if (!m.Success) throw new InvalidDataException($"{path}:{Line(at)}: declaration outside supported shader profile");
                at = m.Index + m.Length;
                string Group(string name) => m.Groups[name].Value;
                if (m.Groups["shader"].Success)
                {
                    if (shader || Group("shader") != "canvas_item") throw Error("expected one shader_type canvas_item");
                    shader = true;
                }
                else if (m.Groups["mode"].Success)
                {
                    if (modes is not null) throw Error("duplicate render_mode");
                    modes = Group("mode").Split(',', StringSplitOptions.TrimEntries);
                }
                else if (m.Groups["ctype"].Success)
                {
                    var (kind, name, value) = (Group("ctype"), Group("cname"), Group("cvalue").Trim());
                    if (!declarations.Add(name) || Reserved(name)) throw Error($"unsupported/duplicate constant {name}");
                    if (kind == "int")
                    {
                        var integer = Integer(value, path, name);
                        value = integer == int.MinValue ? "(-2147483647-1)" : integer.ToString(CultureInfo.InvariantCulture);
                    }
                    else if (kind == "bool" && value is not ("true" or "false")) throw Error($"unsupported bool constant {name}");
                    else if (kind == "float" && !Numeric.IsMatch(value)) throw Error($"unsupported float constant {name}");
                    profile.Constants.Add($"const {kind} {name}={value};\n");
                }
                else if (m.Groups["vtype"].Success)
                {
                    var name = Group("vname");
                    if (!declarations.Add(name) || Reserved(name) || profile.Varyings.Count == 4)
                        throw Error($"unsupported/duplicate varying {name}");
                    profile.Varyings.Add((name, Group("vtype")));
                }
                else if (m.Groups["type"].Success)
                {
                    var name = Group("name");
                    if (!declarations.Add(name) || Reserved(name) || name != name.ToLowerInvariant())
                        throw Error($"unsupported/duplicate uniform {name}");
                    profile.AddUniform(Group("type"), name, Group("hint").Trim(), Group("default").Trim(), path);
                }
                else
                {
                    int begin = at, depth = 1;
                    while (at < src.Length && depth > 0)
                    {
                        depth += src[at] == '{' ? 1 : src[at] == '}' ? -1 : 0;
                        at++;
                    }
                    bool helper = m.Groups["helper"].Success;
                    string tag = Group(helper ? "helpername" : "stage");
                    if (depth != 0 || profile.Stages.ContainsKey(tag) || profile.Helpers.Any(h => h.Name == tag) ||
                        Reserved(tag) || tag == "main") throw Error($"invalid {tag} declaration");
                    var body = Matrix.Replace(src[begin..(at - 1)], "s2_local_to_canvas");
                    var blocked = Blocked.Match(body);
                    if (!blocked.Success) blocked = SplitMatrix.Match(body);
                    int preprocessor = body.IndexOf('#');
                    if (blocked.Success || preprocessor >= 0)
                    {
                        int offset = blocked.Success ? blocked.Index : preprocessor;
                        throw new InvalidDataException($"{path}:{Line(begin + offset)}: unsupported {(blocked.Success ? blocked.Value : "preprocessor")}");
                    }
                    if (!helper && tag == "vertex" && FragmentOnly.IsMatch(body))
                        throw Error("fragment-only builtin used in vertex");
                    if (helper) profile.Helpers.Add((tag, $"#line {Line(begin)}\n{Group("helper")}{{{body}}}\n"));
                    else profile.Stages.Add(tag, (body, Line(begin)));
                }
            }
        }
        catch (RegexMatchTimeoutException) { throw Error("shader declaration is too complex"); }
        if (profile.ScreenSampler < 0 && Regex.IsMatch(src, @"\btextureLod\b"))
            throw Error("textureLod requires a screen sampler");
        if (!shader) throw Error("missing shader_type");
        bool sawBlend = false;
        foreach (var mode in modes ?? [])
        {
            if (mode == "unshaded") continue;
            int blend = mode switch { "blend_mix" => 0, "blend_add" => 1, "blend_disabled" => 2, _ => -1 };
            if (blend < 0) throw Error($"unsupported render mode {mode}");
            if (sawBlend) throw Error("multiple blend modes");
            sawBlend = true;
            profile.Blend = blend;
        }
        return profile;
    }

    private void AddUniform(string kind, string name, string hint, string initial, string path)
    {
        InvalidDataException Error(string text) => new($"{path}: {text}");
        if (kind == "sampler2D")
        {
            var hints = hint.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            string[] filters = ["filter_nearest", "filter_linear", "filter_nearest_mipmap", "filter_linear_mipmap"];
            bool mip = hints.Any(h => h.EndsWith("_mipmap", StringComparison.Ordinal));
            bool screen = hints.Contains("hint_screen_texture");
            if (initial.Length > 0 || Samplers.Count == 4 || hints.Distinct().Count() != hints.Length ||
                hints.Count(filters.Contains) > 1 ||
                hints.Any(h => !filters.Contains(h) && h is not ("repeat_disable" or "hint_screen_texture")) ||
                (mip && !screen)) throw Error($"unsupported sampler2D declaration {name}");
            if (screen)
            {
                if (ScreenSampler >= 0) throw Error("multiple screen texture samplers");
                ScreenSampler = Samplers.Count;
            }
            Samplers.Add((name, !hints.Any(h => h.StartsWith("filter_nearest", StringComparison.Ordinal)), mip));
            return;
        }

        if (hint.Length > 0 && !(kind == "vec4" && hint == "source_color") &&
            !(kind is "float" or "int" && Ranged.IsMatch(hint))) throw Error($"unsupported uniform hints for {name}");

        if (kind is "float" or "int" or "bool")
        {
            double[] values;
            if (kind == "float")
            {
                if (initial.Length > 0 && !Numeric.IsMatch(initial)) throw Error($"unsupported float uniform {name}");
                var value = initial.Length == 0 ? 0 : Decimal(initial, path, name);
                if (Names.Count < 4)
                {
                    Names.Add(name);
                    Defaults.Add(value);
                    return;
                }
                values = [value, 0, 0, 0];
            }
            else if (kind == "int")
            {
                int value = Integer(initial.Length == 0 ? "0" : initial, path, name);
                values = [(value >> 16) & 65535, value & 65535, 0, 0];
            }
            else
            {
                if (initial is not ("" or "true" or "false")) throw Error($"unsupported bool uniform {name}");
                values = [initial == "true" ? 1 : 0, 0, 0, 0];
            }
            if (VectorNames.Count == 6) throw Error("too many packed uniforms");
            VectorNames.Add(name);
            VectorKinds.Add(kind);
            VectorDefaults.AddRange(values);
            return;
        }

        int n = kind[^1] - '0';
        if (VectorNames.Count == 6) throw Error("too many vector uniforms");
        var packed = new double[4];
        if (initial.Length > 0)
        {
            var vector = Regex.Match(initial, @"\A" + kind + @"\s*\((.*)\)\z", RegexOptions.Singleline);
            var parts = vector.Success ? vector.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries) : [];
            if ((parts.Length != 1 && parts.Length != n) || !parts.All(Numeric.IsMatch))
                throw Error($"unsupported default for {name}");
            for (int i = 0; i < n; i++) packed[i] = Decimal(parts[parts.Length == 1 ? 0 : i], path, name);
        }
        VectorNames.Add(name);
        VectorKinds.Add(hint == "source_color" ? "color" : kind);
        VectorDefaults.AddRange(packed);
    }

    private static bool Reserved(string name) => name.StartsWith("s2_", StringComparison.Ordinal);
    private static int Integer(string value, string path, string name) =>
        Regex.IsMatch(value, @"\A[-+]?\d+\z") && int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
            ? number : throw new InvalidDataException($"{path}: unsupported int {name}");

    private static double Decimal(string value, string path, string name) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number)
            ? number : throw new InvalidDataException($"{path}: unsupported float uniform {name}");

    private static string BlankComment(string source) =>
        string.Create(source.Length, source, (span, input) =>
        {
            for (int i = 0; i < span.Length; i++) span[i] = input[i] == '\n' ? '\n' : ' ';
        });
}
