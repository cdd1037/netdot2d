using System.Buffers.Binary;
using System.IO.Compression;

namespace Godot;

public sealed partial class Image
{
    private const int MaxImageFileBytes=72*1024*1024;
    private static ReadOnlySpan<byte> PngSignature=>[137,80,78,71,13,10,26,10];
    private static readonly uint[] PngCrc=CreateCrc();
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
        if(buffer.Length>MaxImageFileBytes)return Error.FileCorrupt;
        try
        {
            if(!DecodePng(buffer,out int width,out int height,out int channels,out var pixels))return Error.FileCorrupt;
            _width=width;_height=height;_channels=channels;_data=pixels;
            return Error.Ok;
        }
        catch(InvalidDataException){return Error.FileCorrupt;}
        catch(EndOfStreamException){return Error.FileCorrupt;}
    }
    private static readonly (int X,int Y,int Dx,int Dy)[] Adam7=
        [(0,0,8,8),(4,0,8,8),(0,4,4,8),(2,0,4,4),(0,2,2,4),(1,0,2,2),(0,1,1,2)];

    private static bool DecodePng(ReadOnlySpan<byte> input,out int width,out int height,out int channels,out byte[] pixels)
    {
        width=height=channels=0; pixels=[];
        int kindId=-1,depth=0,components=0,interlace=0;
        byte[]? palette=null,alpha=null;
        ushort keyR=0,keyG=0,keyB=0;
        bool key=false,seenData=false,leftData=false,ended=false;
        using var compressed=new MemoryStream();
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
                if(p!=8||size!=13||data[10]!=0||data[11]!=0||data[12]>1)return false;
                width=BinaryPrimitives.ReadInt32BigEndian(data);height=BinaryPrimitives.ReadInt32BigEndian(data[4..]);
                if(width is <1 or >4096||height is <1 or >4096)return false;
                kindId=data[9];depth=data[8];interlace=data[12];
                components=kindId switch
                {
                    0 when depth is 1 or 2 or 4 or 8 or 16=>1,
                    2 when depth is 8 or 16=>3,
                    3 when depth is 1 or 2 or 4 or 8=>1,
                    4 when depth is 8 or 16=>2,
                    6 when depth is 8 or 16=>4,
                    _=>0
                };
                if(components==0)return false;
            }
            else if(components==0)return false;
            else if(kind.SequenceEqual("PLTE"u8))
            {
                if(seenData||palette is not null||key||kindId is 0 or 4||size is <3 or >768||size%3!=0||
                   kindId==3&&size/3>(1<<depth))return false;
                palette=data.ToArray();
            }
            else if(kind.SequenceEqual("tRNS"u8))
            {
                if(seenData||key||alpha is not null)return false;
                switch(kindId)
                {
                    case 0 when size==2:
                        keyR=BinaryPrimitives.ReadUInt16BigEndian(data);key=true;break;
                    case 2 when size==6:
                        keyR=BinaryPrimitives.ReadUInt16BigEndian(data);
                        keyG=BinaryPrimitives.ReadUInt16BigEndian(data[2..]);
                        keyB=BinaryPrimitives.ReadUInt16BigEndian(data[4..]);key=true;break;
                    case 3 when palette is not null&&size>0&&size<=palette.Length/3:
                        alpha=data.ToArray();break;
                    default:return false;
                }
                int limit=(1<<depth)-1;
                if(key&&(keyR>limit||keyG>limit||keyB>limit))return false;
            }
            else if(kind.SequenceEqual("IDAT"u8))
            {
                if(leftData||kindId==3&&palette is null)return false;
                seenData=true;compressed.Write(data);
            }
            else if(kind.SequenceEqual("IEND"u8))
            {
                if(size!=0||p+12!=input.Length||!seenData||compressed.Length==0)return false;
                ended=true;break;
            }
            else
            {
                if((kind[0]&32)==0)return false;
                if(seenData)leftData=true;
            }
            p+=12+size;
        }
        if(!ended)return false;
        int outputChannels=kindId switch {0=>key?2:1,2=>key?4:3,3=>alpha is null?3:4,4=>2,_=>4};
        var output=new byte[width*height*outputChannels];
        int imageWidth=width,imageHeight=height;
        compressed.Position=0;
        using var inflated=new ZLibStream(compressed,CompressionMode.Decompress);
        bool DecodePass(int x0,int y0,int dx,int dy)
        {
            if(x0>=imageWidth||y0>=imageHeight)return true;
            int passWidth=(imageWidth-x0+dx-1)/dx,passHeight=(imageHeight-y0+dy-1)/dy;
            int stride=(passWidth*components*depth+7)/8;
            int bpp=Math.Max(1,(components*depth+7)/8);
            byte[] previous=new byte[stride],row=new byte[stride];
            bool direct=kindId!=3&&!key&&depth==8;
            for(int py=0;py<passHeight;py++)
            {
                int filter=inflated.ReadByte();
                if(filter is <0 or >4)return false;
                inflated.ReadExactly(row);
                if(filter!=0)
                    for(int x=0;x<stride;x++)
                    {
                        int l=x>=bpp?row[x-bpp]:0,u=previous[x],ul=x>=bpp?previous[x-bpp]:0;
                        int predictor=filter switch {1=>l,2=>u,3=>(l+u)/2,_=>Paeth(l,u,ul)};
                        row[x]=unchecked((byte)(row[x]+predictor));
                    }
                int dest=((y0+py*dy)*imageWidth+x0)*outputChannels;
                if(direct&&dx==1)row.AsSpan().CopyTo(output.AsSpan(dest,stride));
                else for(int px=0;px<passWidth;px++,dest+=dx*outputChannels)
                {
                    int index=px*components;
                    if(direct)
                    {
                        row.AsSpan(index,components).CopyTo(output.AsSpan(dest,components));
                        continue;
                    }
                    if(kindId==3)
                    {
                        int entry=ReadSample(row,index,depth);
                        if(entry>=palette!.Length/3)return false;
                        palette.AsSpan(entry*3,3).CopyTo(output.AsSpan(dest,3));
                        if(alpha is not null)output[dest+3]=entry<alpha.Length?alpha[entry]:(byte)255;
                        continue;
                    }
                    int r=ReadSample(row,index,depth);
                    output[dest]=NormalizeSample(r,depth);
                    switch(kindId)
                    {
                        case 0 when key:
                            output[dest+1]=r==keyR?(byte)0:(byte)255;break;
                        case 4:
                            output[dest+1]=NormalizeSample(ReadSample(row,index+1,depth),depth);break;
                        case 2 or 6:
                            int g=ReadSample(row,index+1,depth),b=ReadSample(row,index+2,depth);
                            output[dest+1]=NormalizeSample(g,depth);
                            output[dest+2]=NormalizeSample(b,depth);
                            if(kindId==6)output[dest+3]=NormalizeSample(ReadSample(row,index+3,depth),depth);
                            else if(key)output[dest+3]=r==keyR&&g==keyG&&b==keyB?(byte)0:(byte)255;
                            break;
                    }
                }
                (previous,row)=(row,previous);
            }
            return true;
        }
        if(interlace==0)
        {
            if(!DecodePass(0,0,1,1))return false;
        }
        else foreach(var (x,y,dx,dy) in Adam7)
            if(!DecodePass(x,y,dx,dy))return false;
        if(inflated.ReadByte()!=-1)return false;
        channels=outputChannels;pixels=output;
        return true;
    }

    private static int ReadSample(ReadOnlySpan<byte> row,int sample,int depth)=>depth switch
    {
        8=>row[sample],
        16=>BinaryPrimitives.ReadUInt16BigEndian(row[(sample*2)..]),
        _=>(row[sample*depth/8]>>(8-depth-(sample*depth)%8))&((1<<depth)-1)
    };
    private static byte NormalizeSample(int value,int depth)=>depth switch
    {
        8=>(byte)value,
        16=>(byte)((value+128)/257),
        _=>(byte)(value*255/((1<<depth)-1))
    };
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
