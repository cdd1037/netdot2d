using System.Text.Json;

namespace NetDot2D.Cli.Shaders;

internal static class ShaderPack
{
    private sealed record Shader(string Key, string Path, CanvasProfile Profile, bool External = false);
    private sealed record Descriptor(int Blend, List<string> Names, List<double> Defaults,
        List<string> VectorNames, List<string> VectorKinds, List<double> VectorDefaults,
        string[] SamplerNames, bool[] SamplerLinear, bool CanvasBuiltins, int ScreenSampler, bool ScreenMipmaps);

    public static void Compile(string root, CancellationToken token)
    {
        var radial = new CanvasProfile();
        radial.VectorNames.AddRange(["mask01", "mask23", "mask45", "mask67", "mask_rect"]);
        radial.VectorKinds.AddRange(Enumerable.Repeat("vec4", 5));
        radial.VectorDefaults.AddRange(new double[20]);
        radial.Stages.Add("vertex", (CanvasGlsl.Template("radial_vertex"), 1));
        radial.Stages.Add("fragment", (CanvasGlsl.Template("radial_fragment"), 1));
        // The fragment reaches both built-in helpers through this block.
        radial.Helpers.Add(("s2_point", CanvasGlsl.Template("radial_helpers")));
        radial.Varyings.Add(("s2_local", "vec2"));
        List<Shader> shaders =
            [new("default", "builtin default", new()), new("solid", "builtin solid", new()), new("radial", "builtin radial", radial)];
        using var scene = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "scene.json")));
        bool HasTiles(JsonElement nodes) => nodes.EnumerateArray().Any(
            n => n.TryGetProperty("Tiles", out var tile) && tile.ValueKind == JsonValueKind.Object &&
                tile.GetProperty("Definitions").GetArrayLength() > 0);
        var top = scene.RootElement;
        if (HasTiles(top.GetProperty("Nodes")) ||
            (top.TryGetProperty("Scenes", out var scenes) && scenes.ValueKind == JsonValueKind.Object &&
             scenes.EnumerateObject().Any(p => HasTiles(p.Value))))
            shaders.Add(new("tiles", "builtin tiles", new()));
        var source = Path.Combine(root, "shader-source");
        if (Directory.Exists(source))
            foreach (var file in Directory.EnumerateFiles(source, "*.gdshader").Order(StringComparer.Ordinal))
            {
                token.ThrowIfCancellationRequested();
                string path = CanvasGlsl.Normalize(File.ReadAllText(Path.ChangeExtension(file, ".path")));
                var profile = CanvasProfile.Parse(CanvasGlsl.Normalize(File.ReadAllText(file)), path);
                shaders.Add(new(Path.GetFileNameWithoutExtension(file), path, profile, External: true));
            }

        var programs = Path.Combine(root, "programs");
        Directory.CreateDirectory(programs);
        using var compiler = new Shaderc();
        foreach (var shader in shaders)
        {
            token.ThrowIfCancellationRequested();
            var (key, path, p, external) = shader;
            string Vertex() => key switch
            {
                "solid" => CanvasGlsl.Template("solid_vertex"), "tiles" => CanvasGlsl.Template("tiles_vertex"),
                _ => CanvasGlsl.Emit(p, true, external)
            };
            string Fragment() => key == "solid" ? CanvasGlsl.Template("solid_fragment") : CanvasGlsl.Emit(p, false, external);
            byte[] vs = compiler.Compile(true, Vertex(), path);
            byte[] fs = compiler.Compile(false, Fragment(), path);
            File.WriteAllBytes(Path.Combine(programs, key + ".vert.spv"), vs);
            File.WriteAllBytes(Path.Combine(programs, key + ".frag.spv"), fs);
            var descriptor = new Descriptor(p.Blend, p.Names, p.Defaults, p.VectorNames, p.VectorKinds, p.VectorDefaults,
                p.Samplers.Select(s => s.Name).ToArray(), p.Samplers.Select(s => s.Linear).ToArray(), external, p.ScreenSampler,
                p.ScreenSampler >= 0 && p.Samplers[p.ScreenSampler].Mipmaps);
            File.WriteAllBytes(Path.Combine(programs, key + ".json"), JsonSerializer.SerializeToUtf8Bytes(descriptor));
            Console.WriteLine($"SHADER {path} uniforms {p.Names.Count + p.VectorNames.Count + p.Samplers.Count}");
        }
    }
}
