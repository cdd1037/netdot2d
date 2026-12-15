using NetDot2D.Cli.Shaders;
using NetDot2D.Pack;

internal static partial class UnitChecks
{
    private static void BuiltinShaderFormats()
    {
        var temp = Directory.CreateTempSubdirectory("netdot-builtins-");
        try
        {
            using (var stream = File.Create(Path.Combine(temp.FullName, PackBinary.SceneFileName)))
                PackBinary.WriteScene(stream, new ScenePack(ScenePack.CurrentVersion, 1, 1, []));
            foreach (var backend in Enum.GetValues<PackGpuBackend>())
            {
                var dir = temp.CreateSubdirectory(backend.ToString());
                ShaderPack.Compile(temp.FullName, CancellationToken.None, dir.FullName, backend);
                Check(PackGpu.Detect(name => File.Exists(Path.Combine(dir.FullName, Path.GetFileName(name)))) == backend,
                    "built-in format identifies target backend");
                Check(dir.GetFiles().Length == 21, "one shader format, seven descriptors, no unused tile program");
                foreach (var key in new[] { "default", "solid", "radial", "nine_patch", "quad_batch", "rounded", "rounded_mask" })
                {
                    Check(File.Exists(Path.Combine(dir.FullName, key + ".ndb")), "missing built-in descriptor");
                    foreach (var stage in new[] { ".vert", ".frag" })
                    {
                        var code = File.ReadAllBytes(Path.Combine(dir.FullName, key + stage + backend.ShaderExtension()));
                        Check(backend switch
                        {
                            PackGpuBackend.Vulkan => code.AsSpan().StartsWith(new byte[] { 3, 2, 35, 7 }),
                            PackGpuBackend.D3D12 => code.AsSpan().StartsWith("DXBC"u8) && code.AsSpan(4, 16).IndexOfAnyExcept((byte)0) >= 0,
                            PackGpuBackend.Metal => code[^1] == 0 && code.AsSpan().IndexOf(stage == ".vert" ? "nd_vertex("u8 : "nd_fragment("u8) >= 0,
                            _ => false
                        }, $"invalid {backend} built-in {key}{stage}");
                    }
                }
            }
            Console.WriteLine("PASS single-format Vulkan, D3D12 and Metal built-ins");
        }
        finally { temp.Delete(recursive: true); }
    }
}
