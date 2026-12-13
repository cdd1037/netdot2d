namespace NetDot2D.Pack;

// The pack contains exactly one shader format. Values match s2_open_root.
internal enum PackGpuBackend { Vulkan, D3D12, Metal }

internal static class PackGpu
{
    internal static bool IsSupportedOn(this PackGpuBackend backend, string rid) => backend switch
    {
        PackGpuBackend.D3D12 => rid == "win-x64",
        PackGpuBackend.Metal => rid == "osx-arm64",
        _ => true,
    };

    internal static string ShaderExtension(this PackGpuBackend backend) => backend switch
    {
        PackGpuBackend.D3D12 => ".dxil",
        PackGpuBackend.Metal => ".msl",
        _ => ".spv",
    };

    internal static PackGpuBackend Detect(Func<string, bool> exists) =>
        exists("programs/default.vert.dxil") ? PackGpuBackend.D3D12 :
        exists("programs/default.vert.msl") ? PackGpuBackend.Metal : PackGpuBackend.Vulkan;
}
