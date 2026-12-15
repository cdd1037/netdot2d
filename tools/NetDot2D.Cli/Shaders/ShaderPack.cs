using System.IO.Compression;
using NetDot2D.Pack;

namespace NetDot2D.Cli.Shaders;

internal static class ShaderPack
{
    private const string BuiltinResource = "NetDot2D.Shaders.Builtins.zip";
    private static readonly string[] BuiltinKeys = ["default", "solid", "radial", "tiles", "nine_patch", "quad_batch", "rounded", "rounded_mask"];
    private sealed record Shader(string Key, string Path, CanvasProfile Profile, bool External = false);
    public static void Compile(string root, CancellationToken token, string? output = null, PackGpuBackend backend = PackGpuBackend.Vulkan)
    {
        using var stream = File.OpenRead(Path.Combine(root, PackBinary.SceneFileName));
        var scene = PackBinary.ReadScene(stream);
        bool tiles = scene.EnumerateNodes().Any(node => node.Tiles is { Definitions.Length: > 0 });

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

        // All built-in formats are already prepared. Only source shaders need the compiler on this machine.
        using var compiler = shaders.Count == 0 ? null : new Shaderc(token);
        var converter = shaders.Count == 0 || backend == PackGpuBackend.Vulkan ? null : BackendShaders.For(backend, token);
        string ext = backend.ShaderExtension();
        var programs = Directory.CreateDirectory(output ?? Path.Combine(root, "programs")).FullName;
        using var data = typeof(ShaderPack).Assembly.GetManifestResourceStream(BuiltinResource)
            ?? throw new ToolException("Missing built-in shader archive.");
        using var archive = new ZipArchive(data);
        foreach (string key in BuiltinKeys)
        {
            if (key == "tiles" && !tiles) continue;
            token.ThrowIfCancellationRequested();
            foreach (string suffix in new[] { ".vert" + ext, ".frag" + ext, PackBinary.ShaderSuffix })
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
            converter?.Convert(Path.Combine(programs, shader.Key), token);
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

        using var compiler = new Shaderc(token);
        var dx = BackendShaders.For(PackGpuBackend.D3D12, token);
        var metal = BackendShaders.For(PackGpuBackend.Metal, token);
        using var bytes = new MemoryStream();
        using (var archive = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
            foreach (string key in BuiltinKeys)
            {
                token.ThrowIfCancellationRequested();
                var files = CompileProgram(compiler, new(key, "builtin " + key, key switch { "radial"=>radial, "nine_patch"=>ninePatch, _=>new() }));
                foreach (var (name, payload) in files) Add(name, payload);
                Convert(dx, PackGpuBackend.D3D12);
                Convert(metal, PackGpuBackend.Metal);

                void Convert(BackendShaders converter, PackGpuBackend backend)
                {
                    string dir = Directory.CreateTempSubdirectory("netdot2d-shaders-").FullName;
                    try
                    {
                        foreach (var (name, payload) in files)
                            if (name.EndsWith(".spv", StringComparison.Ordinal))
                                File.WriteAllBytes(Path.Combine(dir, name), payload);
                        converter.Convert(Path.Combine(dir, key), token);
                        foreach (string stage in new[] { ".vert", ".frag" })
                        {
                            string name = key + stage + backend.ShaderExtension();
                            Add(name, File.ReadAllBytes(Path.Combine(dir, name)));
                        }
                    }
                    finally { Directory.Delete(dir, recursive: true); }
                }

                void Add(string name, byte[] payload)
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
            "rounded" or "rounded_mask" => CanvasGlsl.Template("rounded_vertex"),
            _ => CanvasGlsl.Emit(p, true, external)
        };
        string fragment = key switch
        {
            "solid" => CanvasGlsl.Template("solid_fragment"),
            "quad_batch" => CanvasGlsl.Template("quad_batch_fragment"),
            "rounded" => CanvasGlsl.Template("rounded_fragment"),
            "rounded_mask" => CanvasGlsl.Template("rounded_mask_fragment"),
            _ => CanvasGlsl.Emit(p, false, external)
        };
        var descriptor = new ShaderDescriptor(p.Blend, p.Names.ToArray(), p.Defaults.Select(v=>(float)v).ToArray(),
            p.VectorNames.ToArray(), p.VectorKinds.ToArray(), p.VectorDefaults.Select(v=>(float)v).ToArray(),
            p.Samplers.Select(s => s.Name).ToArray(), p.Samplers.Select(s => s.Linear).ToArray(), external, p.ScreenSampler,
            p.ScreenSampler >= 0 && p.Samplers[p.ScreenSampler].Mipmaps);
        var compiled = compiler.CompileCanvas(vertex, fragment, path);
        using var metadata=new MemoryStream();
        PackBinary.WriteShader(metadata,descriptor);
        return [(key + ".vert.spv", compiled.Vertex),
            (key + ".frag.spv", compiled.Fragment),
            (key + PackBinary.ShaderSuffix, metadata.ToArray())];
    }
}
