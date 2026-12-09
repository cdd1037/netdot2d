using System.IO.Compression;
using System.Text.Json;

namespace NetDot2D.Cli.Shaders;

internal static class ShaderPack
{
    private const string BuiltinResource = "NetDot2D.Shaders.Builtins.zip";
    private static readonly string[] BuiltinKeys = ["default", "solid", "radial", "tiles", "nine_patch", "quad_batch"];
    private static readonly string[] ProgramSuffixes = [".vert.spv", ".frag.spv", ".json"];
    private sealed record Shader(string Key, string Path, CanvasProfile Profile, bool External = false);
    private sealed record Descriptor(int Blend, List<string> Names, List<double> Defaults,
        List<string> VectorNames, List<string> VectorKinds, List<double> VectorDefaults,
        string[] SamplerNames, bool[] SamplerLinear, bool CanvasBuiltins, int ScreenSampler, bool ScreenMipmaps);

    public static void Compile(string root, CancellationToken token, string? output = null)
    {
        using var scene = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "scene.json")));
        bool HasTiles(JsonElement nodes) => nodes.EnumerateArray().Any(
            n => n.TryGetProperty("Tiles", out var tile) && tile.ValueKind == JsonValueKind.Object &&
                tile.GetProperty("Definitions").GetArrayLength() > 0);
        var top = scene.RootElement;
        bool tiles = HasTiles(top.GetProperty("Nodes")) ||
            (top.TryGetProperty("Scenes", out var scenes) && scenes.ValueKind == JsonValueKind.Object &&
             scenes.EnumerateObject().Any(p => HasTiles(p.Value)));

        var source = Path.Combine(root, "shader-source");
        var shaders = new List<Shader>();
        if (Directory.Exists(source))
            foreach (var file in Directory.EnumerateFiles(source, "*.gdshader").Order(StringComparer.Ordinal))
            {
                token.ThrowIfCancellationRequested();
                string path = CanvasGlsl.Normalize(File.ReadAllText(Path.ChangeExtension(file, ".path")));
                var profile = CanvasProfile.Parse(CanvasGlsl.Normalize(File.ReadAllText(file)), path);
                shaders.Add(new(Path.GetFileNameWithoutExtension(file), path, profile, External: true));
            }

        // Built-in SPIR-V is already prepared. Only source shaders need the compiler on this machine.
        using var compiler = shaders.Count == 0 ? null : new Shaderc();
        var programs = Directory.CreateDirectory(output ?? Path.Combine(root, "programs")).FullName;
        using var data = typeof(ShaderPack).Assembly.GetManifestResourceStream(BuiltinResource)
            ?? throw new ToolException("Missing built-in shader archive.");
        using var archive = new ZipArchive(data);
        foreach (string key in BuiltinKeys)
        {
            if (key == "tiles" && !tiles) continue;
            token.ThrowIfCancellationRequested();
            foreach (string suffix in ProgramSuffixes)
            {
                string name = key + suffix;
                var entry = archive.GetEntry(name) ?? throw new ToolException($"Missing built-in shader entry {name}.");
                entry.ExtractToFile(Path.Combine(programs, name), overwrite: true);
            }
        }
        foreach (var shader in shaders)
        {
            token.ThrowIfCancellationRequested();
            foreach (var (name, bytes) in CompileProgram(compiler!, shader))
                File.WriteAllBytes(Path.Combine(programs, name), bytes);
            Console.WriteLine($"SHADER {shader.Path} uniforms {shader.Profile.Names.Count + shader.Profile.VectorNames.Count}");
        }
    }

    // Explicit maintainer command. Keep built-in GLSL templates and their generated archive together.
    public static void RebuildBuiltins(string output, CancellationToken token)
    {
        var radial = new CanvasProfile();
        radial.VectorNames.AddRange(["mask01", "mask23", "mask45", "mask67", "mask_rect"]);
        radial.VectorKinds.AddRange(Enumerable.Repeat("vec4", 5));
        radial.VectorDefaults.AddRange(new double[20]);
        radial.Stages.Add("vertex", (CanvasGlsl.Template("radial_vertex"), 1));
        radial.Stages.Add("fragment", (CanvasGlsl.Template("radial_fragment"), 1));
        radial.Helpers.Add(("s2_point", CanvasGlsl.Template("radial_helpers")));
        radial.Varyings.Add(("s2_local", "vec2"));

        var ninePatch=new CanvasProfile();
        ninePatch.VectorNames.AddRange(["patch_source","patch_target","patch_insets","patch_modes"]);
        ninePatch.VectorKinds.AddRange(Enumerable.Repeat("vec4",4));
        ninePatch.VectorDefaults.AddRange(new double[16]);
        ninePatch.Stages.Add("fragment",(CanvasGlsl.Template("nine_patch_fragment"),1));
        ninePatch.Helpers.Add(("s2_patch_axis",CanvasGlsl.Template("nine_patch_helpers")));

        using var compiler = new Shaderc();
        using var bytes = new MemoryStream();
        using (var archive = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
            foreach (string key in BuiltinKeys)
            {
                token.ThrowIfCancellationRequested();
                foreach (var (name, payload) in CompileProgram(compiler, new(key, "builtin " + key, key switch { "radial"=>radial, "nine_patch"=>ninePatch, _=>new() })))
                {
                    var entry = archive.CreateEntry(name, CompressionLevel.SmallestSize);
                    entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
                    using var sink = entry.Open();
                    sink.Write(payload);
                }
            }
        File.WriteAllBytes(output, bytes.ToArray());
    }

    private static (string Name, byte[] Bytes)[] CompileProgram(Shaderc compiler, Shader shader)
    {
        var (key, path, p, external) = shader;
        string vertex = key switch
        {
            "solid" => CanvasGlsl.Template("solid_vertex"), "tiles" => CanvasGlsl.Template("tiles_vertex"),
            "quad_batch" => CanvasGlsl.Template("quad_batch_vertex"),
            _ => CanvasGlsl.Emit(p, true, external)
        };
        string fragment = key switch
        {
            "solid" => CanvasGlsl.Template("solid_fragment"),
            "quad_batch" => CanvasGlsl.Template("quad_batch_fragment"),
            _ => CanvasGlsl.Emit(p, false, external)
        };
        var descriptor = new Descriptor(p.Blend, p.Names, p.Defaults, p.VectorNames, p.VectorKinds, p.VectorDefaults,
            p.Samplers.Select(s => s.Name).ToArray(), p.Samplers.Select(s => s.Linear).ToArray(), external, p.ScreenSampler,
            p.ScreenSampler >= 0 && p.Samplers[p.ScreenSampler].Mipmaps);
        var compiled = compiler.CompileCanvas(vertex, fragment, path);
        return [(key + ".vert.spv", compiled.Vertex),
            (key + ".frag.spv", compiled.Fragment),
            (key + ".json", JsonSerializer.SerializeToUtf8Bytes(descriptor))];
    }
}
