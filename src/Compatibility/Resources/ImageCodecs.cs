using System.Runtime.InteropServices;
using System.Text;

namespace Godot;

public sealed partial class Image
{
    private enum StillCodec { Jpeg, Webp, Svg }

    private static bool IsJpeg(ReadOnlySpan<byte> bytes)=>bytes.StartsWith([(byte)255,(byte)216,(byte)255]);
    private static bool IsWebp(ReadOnlySpan<byte> bytes)=>bytes.Length>=12&&bytes.StartsWith("RIFF"u8)&&bytes[8..].StartsWith("WEBP"u8);

    public Error LoadJpgFromBuffer(byte[] buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        return IsJpeg(buffer)?DecodeOptional(StillCodec.Jpeg,buffer):Error.FileUnrecognized;
    }

    public Error LoadWebpFromBuffer(byte[] buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        return IsWebp(buffer)?DecodeOptional(StillCodec.Webp,buffer):Error.FileUnrecognized;
    }

    public Error LoadSvgFromBuffer(byte[] buffer,float scale=1)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if(!float.IsFinite(scale)||scale<=0)return Error.InvalidParameter;
        return DecodeOptional(StillCodec.Svg,buffer,scale);
    }

    public Error LoadSvgFromString(string svgStr,float scale=1)
    {
        ArgumentNullException.ThrowIfNull(svgStr);
        if(!float.IsFinite(scale)||scale<=0)return Error.InvalidParameter;
        if(Encoding.UTF8.GetByteCount(svgStr)>MaxImageFileBytes)return Error.FileCorrupt;
        return LoadSvgFromBuffer(Encoding.UTF8.GetBytes(svgStr),scale);
    }

    private Error DecodeOptional(StillCodec kind,byte[] bytes,float scale=1)
    {
        if(bytes.Length>MaxImageFileBytes)return Error.FileCorrupt;
        try
        {
            int width,height,channels;
            nint native=kind switch
            {
                StillCodec.Jpeg=>NativeStillImage.DecodeJpeg(bytes,bytes.Length,out width,out height,out channels),
                StillCodec.Webp=>NativeStillImage.DecodeWebp(bytes,bytes.Length,out width,out height,out channels),
                _=>NativeStillImage.DecodeSvg(bytes,bytes.Length,scale,out width,out height,out channels)
            };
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
        [DllImport("netdot2d",EntryPoint="s2_jpeg_decode",CallingConvention=CallingConvention.Cdecl)]
        internal static extern nint DecodeJpeg([In] byte[] data,int length,out int width,out int height,out int channels);
        [DllImport("netdot2d",EntryPoint="s2_webp_decode",CallingConvention=CallingConvention.Cdecl)]
        internal static extern nint DecodeWebp([In] byte[] data,int length,out int width,out int height,out int channels);
        [DllImport("netdot2d",EntryPoint="s2_svg_decode",CallingConvention=CallingConvention.Cdecl)]
        internal static extern nint DecodeSvg([In] byte[] data,int length,float scale,out int width,out int height,out int channels);
        [DllImport("netdot2d",EntryPoint="s2_image_release",CallingConvention=CallingConvention.Cdecl)]
        internal static extern void Release(nint pixels);
    }
}
