using System.Runtime.InteropServices;

namespace NetDot2D.Native;

internal static unsafe partial class DialogNative
{
    [LibraryImport(BridgeContract.LibraryName,StringMarshalling=StringMarshalling.Utf8)]
    internal static partial int s2_show_startup_error(string message);

    [LibraryImport(BridgeContract.LibraryName,StringMarshalling=StringMarshalling.Utf8)]
    internal static partial int s2_open_file_dialog(nint host,delegate* unmanaged[Cdecl]<nint,nint*,int,void> callback,
        nint userdata,string title,string directory,int mode,int multiple,nint filters,int count);
}
