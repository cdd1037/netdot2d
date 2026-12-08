using System.Runtime.InteropServices;

namespace Godot;

public sealed partial class Image
{
    private static bool IsJpeg(ReadOnlySpan<byte> bytes)=>bytes.StartsWith([(byte)255,(byte)216,(byte)255]);
    private static bool IsWebp(ReadOnlySpan<byte> bytes)=>bytes.Length>=12&&bytes.StartsWith("RIFF"u8)&&bytes[8..].StartsWith("WEBP"u8);

    public Error LoadJpgFromBuffer(byte[] buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        return IsJpeg(buffer)?DecodeOptional(1,buffer):Error.FileUnrecognized;
    }

    public Error LoadWebpFromBuffer(byte[] buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        return IsWebp(buffer)?DecodeOptional(2,buffer):Error.FileUnrecognized;
    }

    private Error DecodeOptional(int kind,byte[] bytes)
    {
        if(bytes.Length>MaxImageFileBytes)return Error.FileCorrupt;
        try
        {
            nint native=NativeStillImage.Decode(kind,bytes,bytes.Length,out int width,out int height,out int channels);
            if(native==0)return Error.FileCorrupt;
            try
            {
                if(width is <1 or >4096||height is <1 or >4096||channels is not (1 or 3 or 4))
                    return Error.FileCorrupt;
                var pixels=GC.AllocateUninitializedArray<byte>(checked(width*height*channels));
                Marshal.Copy(native,pixels,0,pixels.Length);
                _width=width;_height=height;_channels=channels;_data=pixels;
                return Error.Ok;
            }
            finally{NativeStillImage.Release(native);}
        }
        catch(DllNotFoundException){return Error.Unavailable;}
        catch(EntryPointNotFoundException){return Error.Unavailable;}
        catch(BadImageFormatException){return Error.Unavailable;}
    }

    private static class NativeStillImage
    {
        [DllImport("netdot2d_image_codecs",EntryPoint="s2_image_decode",CallingConvention=CallingConvention.Cdecl)]
        internal static extern nint Decode(int kind,[In] byte[] data,int length,out int width,out int height,out int channels);
        [DllImport("netdot2d_image_codecs",EntryPoint="s2_image_release",CallingConvention=CallingConvention.Cdecl)]
        internal static extern void Release(nint pixels);
    }
}
