using System.Runtime.InteropServices;

namespace Godot;

public sealed partial class Image
{
    private const int MaxImageFileBytes=72*1024*1024;
    private static ReadOnlySpan<byte> PngSignature=>[137,80,78,71,13,10,26,10];
    public Error Load(string path)
    {
        try
        {
            using var file=File.OpenRead(ProjectSettings.GlobalizePath(path));
            if(file.Length>MaxImageFileBytes)return Error.FileCorrupt;
            byte[] bytes=new byte[(int)file.Length];
            file.ReadExactly(bytes);
            if(IsJpeg(bytes))return LoadJpgFromBuffer(bytes);
            if(IsWebp(bytes))return LoadWebpFromBuffer(bytes);
            if(!bytes.AsSpan().StartsWith(PngSignature)&&Path.GetExtension(path).Equals(".svg",StringComparison.OrdinalIgnoreCase))
                return LoadSvgFromBuffer(bytes);
            return LoadPngFromBuffer(bytes);
        }
        catch(FileNotFoundException){return Error.FileNotFound;}
        catch(DirectoryNotFoundException){return Error.FileNotFound;}
        catch(EndOfStreamException){return Error.FileCorrupt;}
        catch(IOException){return Error.CantOpen;}
        catch(UnauthorizedAccessException){return Error.CantOpen;}
    }
    public unsafe Error LoadPngFromBuffer(byte[] buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if(!buffer.AsSpan().StartsWith(PngSignature))return Error.FileUnrecognized;
        if(buffer.Length>MaxImageFileBytes)return Error.FileCorrupt;
        try
        {
            fixed(byte* source=buffer)
            {
                nint reader=NativePng.Open(source,buffer.Length,out int width,out int height,out int channels);
                if(reader==0)return Error.FileCorrupt;
                try
                {
                    var pixels=GC.AllocateUninitializedArray<byte>(checked(width*height*channels));
                    fixed(byte* target=pixels)
                        if(NativePng.Read(reader,target,pixels.Length)==0)return Error.FileCorrupt;
                    _width=width;_height=height;_channels=channels;_data=pixels;
                    return Error.Ok;
                }
                finally{NativePng.Close(reader);}
            }
        }
        catch(DllNotFoundException){return Error.Unavailable;}
        catch(EntryPointNotFoundException){return Error.Unavailable;}
        catch(BadImageFormatException){return Error.Unavailable;}
    }

    public unsafe Error SavePng(string path)
    {
        if(IsEmpty())return Error.Failed;
        string destination;
        try{destination=LocalPath.Resolve(path,write:true);}
        catch(Exception error) when(LocalPath.Expected(error)){return LocalPath.Failure(error);}

        var result=EncodePng(out nint data,out int length);
        if(result!=Error.Ok)return result;
        try
        {
            using var file=File.Create(destination);
            file.Write(new ReadOnlySpan<byte>((void*)data,length));
            return Error.Ok;
        }
        catch(Exception error) when(LocalPath.Expected(error)){return LocalPath.Failure(error);}
        finally{NativePng.Release(data);}
    }

    public byte[] SavePngToBuffer()
    {
        if(IsEmpty()||EncodePng(out nint data,out int length)!=Error.Ok)return [];
        try
        {
            var buffer=GC.AllocateUninitializedArray<byte>(length);
            Marshal.Copy(data,buffer,0,length);
            return buffer;
        }
        finally{NativePng.Release(data);}
    }

    private unsafe Error EncodePng(out nint data,out int length)
    {
        data=0;length=0;
        try
        {
            fixed(byte* source=_data)
                data=NativePng.Encode(source,_width,_height,_channels,out length);
            return data!=0?Error.Ok:Error.Failed;
        }
        catch(DllNotFoundException){return Error.Unavailable;}
        catch(EntryPointNotFoundException){return Error.Unavailable;}
        catch(BadImageFormatException){return Error.Unavailable;}
    }

    private static class NativePng
    {
        private const string Bridge="netdot2d";
        [DllImport(Bridge,EntryPoint="s2_png_open",CallingConvention=CallingConvention.Cdecl)]
        internal static extern unsafe nint Open(byte* source,int length,out int width,out int height,out int channels);
        [DllImport(Bridge,EntryPoint="s2_png_read",CallingConvention=CallingConvention.Cdecl)]
        internal static extern unsafe int Read(nint reader,byte* pixels,int length);
        [DllImport(Bridge,EntryPoint="s2_png_close",CallingConvention=CallingConvention.Cdecl)]
        internal static extern void Close(nint reader);
        [DllImport(Bridge,EntryPoint="s2_png_encode",CallingConvention=CallingConvention.Cdecl)]
        internal static extern unsafe nint Encode(byte* pixels,int width,int height,int channels,out int length);
        [DllImport(Bridge,EntryPoint="s2_png_release",CallingConvention=CallingConvention.Cdecl)]
        internal static extern void Release(nint data);
    }
}
