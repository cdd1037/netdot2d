using System.Buffers.Binary;
using System.IO.Compression;

namespace Godot;

public sealed partial class Image
{
    private const int MaxPngBytes=72*1024*1024;
    private static ReadOnlySpan<byte> PngSignature=>[137,80,78,71,13,10,26,10];
    private static readonly uint[] PngCrc=CreateCrc();
    public Error Load(string path)
    {
        try
        {
            using var file=File.OpenRead(ProjectSettings.GlobalizePath(path));
            if(file.Length>MaxPngBytes)return Error.FileCorrupt;
            byte[] bytes=new byte[(int)file.Length];
            file.ReadExactly(bytes);
            return LoadPngFromBuffer(bytes);
        }
        catch(FileNotFoundException){return Error.FileNotFound;}
        catch(DirectoryNotFoundException){return Error.FileNotFound;}
        catch(EndOfStreamException){return Error.FileCorrupt;}
        catch(IOException){return Error.CantOpen;}
        catch(UnauthorizedAccessException){return Error.CantOpen;}
    }
    public Error LoadPngFromBuffer(byte[] buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if(!buffer.AsSpan().StartsWith(PngSignature))return Error.FileUnrecognized;
        if(buffer.Length>MaxPngBytes)return Error.FileCorrupt;
        try
        {
            if(!DecodePng(buffer,out int width,out int height,out int channels,out var pixels))return Error.FileCorrupt;
            _width=width;_height=height;_channels=channels;_data=pixels;
            return Error.Ok;
        }
        catch(InvalidDataException){return Error.FileCorrupt;}
        catch(EndOfStreamException){return Error.FileCorrupt;}
    }
    // Content profile: non-interlaced 8-bit grayscale, RGB and RGBA without palette or chroma key.
    private static bool DecodePng(ReadOnlySpan<byte> input,out int width,out int height,out int channels,out byte[] pixels)
    {
        width=height=channels=0;pixels=[];
        using var compressed=new MemoryStream();
        bool imageData=false,leftData=false,ended=false;
        for(int p=8;p<input.Length;)
        {
            var chunk=input[p..];
            if(chunk.Length<12)return false;
            int size=BinaryPrimitives.ReadInt32BigEndian(chunk);
            if(size<0||size>chunk.Length-12)return false;
            var kind=chunk.Slice(4,4);
            var data=chunk.Slice(8,size);
            if(Crc(chunk.Slice(4,4+size))!=BinaryPrimitives.ReadUInt32BigEndian(chunk[(8+size)..]))return false;
            if(kind.SequenceEqual("IHDR"u8))
            {
                if(p!=8||size!=13||data[8]!=8||data[10]!=0||data[11]!=0||data[12]!=0)return false;
                width=BinaryPrimitives.ReadInt32BigEndian(data);height=BinaryPrimitives.ReadInt32BigEndian(data[4..]);
                channels=data[9] switch {0=>1,2=>3,6=>4,_=>0};
                if(width is <1 or >4096||height is <1 or >4096||channels==0)return false;
            }
            else if(channels==0)return false;
            else if(kind.SequenceEqual("IDAT"u8))
            {
                if(leftData)return false;
                imageData=true;
                compressed.Write(data);
            }
            else if(kind.SequenceEqual("IEND"u8))
            {
                if(size!=0||p+12!=input.Length||!imageData)return false;
                ended=true;break;
            }
            else
            {
                if((kind[0]&32)==0||kind.SequenceEqual("tRNS"u8))return false;
                if(imageData)leftData=true;
            }
            p+=12+size;
        }
        if(!ended)return false;
        compressed.Position=0;
        using var inflated=new ZLibStream(compressed,CompressionMode.Decompress);
        int stride=width*channels;
        pixels=new byte[stride*height];
        for(int y=0;y<height;y++)
        {
            int filter=inflated.ReadByte();
            if(filter is <0 or >4)return false;
            int row=y*stride;
            inflated.ReadExactly(pixels.AsSpan(row,stride));
            if(filter==0)continue;
            for(int x=0;x<stride;x++)
            {
                int left=x>=channels?pixels[row+x-channels]:0;
                int up=y>0?pixels[row+x-stride]:0;
                int corner=x>=channels&&y>0?pixels[row+x-stride-channels]:0;
                int predictor=filter switch {1=>left,2=>up,3=>(left+up)/2,_=>Paeth(left,up,corner)};
                pixels[row+x]=unchecked((byte)(pixels[row+x]+predictor));
            }
        }
        return inflated.ReadByte()==-1;
    }
    private static int Paeth(int a,int b,int c)
    {
        int p=a+b-c,pa=Math.Abs(p-a),pb=Math.Abs(p-b),pc=Math.Abs(p-c);
        return pa<=pb&&pa<=pc?a:pb<=pc?b:c;
    }
    private static uint Crc(ReadOnlySpan<byte> data)
    {
        uint crc=uint.MaxValue;
        foreach(byte v in data)crc=crc>>8^PngCrc[(crc^v)&255];
        return ~crc;
    }
    private static uint[] CreateCrc()
    {
        var table=new uint[256];
        for(uint i=0;i<table.Length;i++)
        {
            uint c=i;
            for(int j=0;j<8;j++)c=c>>1^((c&1)==0?0:0xedb88320u);
            table[i]=c;
        }
        return table;
    }
}
