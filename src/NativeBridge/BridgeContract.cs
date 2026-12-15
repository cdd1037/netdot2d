using System.Runtime.InteropServices;

namespace NetDot2D.Native;

internal static partial class BridgeContract
{
    internal const string LibraryName="netdot2d";
    private const uint ExpectedAbi=2;
    // Keep these bits in sync with NetDot2DCapability in native/host.h.
    [Flags]
    private enum Capability : uint
    {
        Audio = 1,
        Text = 2,
        Ogv = 4,
        VulkanWindowAlpha = 8,
        LiveWindowPump = 16,
        D3D12WindowAlpha = 32,
        MetalWindowAlpha = 64
    }

    private const Capability FullFeatures = Capability.Audio | Capability.Text | Capability.Ogv;
    internal static bool SupportsLiveWindowPump() => (s2_capabilities() & Capability.LiveWindowPump) != 0;

    internal static bool SupportsNativeWindowAlpha(int backend) => (s2_capabilities() & (backend switch
    {
        1 => Capability.D3D12WindowAlpha,
        2 => Capability.MetalWindowAlpha,
        _ => Capability.VulkanWindowAlpha
    })) != 0;

    internal static void OverridePath(string fullPath)
    {
        var library=new Lazy<nint>(()=>NativeLibrary.Load(fullPath));
        NativeLibrary.SetDllImportResolver(typeof(BridgeContract).Assembly,(name,_,_)=>name==LibraryName?library.Value:0);
    }

    internal static void RequireFull()
    {
        try
        {
            uint abi=s2_abi_version();
            if(abi!=ExpectedAbi)
                throw new InvalidDataException($"NetDot2D native ABI {ExpectedAbi} required; loaded ABI {abi}.");
            if((s2_capabilities()&FullFeatures)!=FullFeatures)
                throw new InvalidDataException("NetDot2D.Native requires a full bridge with audio, text and OGV.");
        }
        catch(Exception e) when(e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            throw new InvalidDataException($"Cannot load the NetDot2D.Native ABI {ExpectedAbi} bridge for {RuntimeInformation.RuntimeIdentifier}. Check the package's native assets and their system dependencies.",e);
        }
    }

    [LibraryImport(LibraryName)] private static partial uint s2_abi_version();
    [LibraryImport(LibraryName)] private static partial Capability s2_capabilities();
}
