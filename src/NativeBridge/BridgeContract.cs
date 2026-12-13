using System.Runtime.InteropServices;

namespace NetDot2D.Native;

internal static partial class BridgeContract
{
    internal const string LibraryName="netdot2d";
    private const uint ExpectedAbi=2;
    private const uint FullFeatures=1|2|4; // Audio, text, OGV

    private const uint VulkanWindowAlpha=8;
    private const uint LiveWindowPump=16;

    internal static bool SupportsLiveWindowPump() => (s2_capabilities() & LiveWindowPump) != 0;
    private const uint D3D12WindowAlpha=32;
    private const uint MetalWindowAlpha=64;

    internal static bool SupportsNativeWindowAlpha(int backend) => (s2_capabilities() & (backend switch
    {
        1=>D3D12WindowAlpha,
        2=>MetalWindowAlpha,
        _=>VulkanWindowAlpha,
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
    [LibraryImport(LibraryName)] private static partial uint s2_capabilities();
}
