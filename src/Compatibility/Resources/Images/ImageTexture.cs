namespace Godot;

public sealed partial class Image:Resource
{
    public enum Format
    {
        L8,La8,R8,Rg8,Rgb8,Rgba8,Rgba4444,Rgb565,Rf,Rgf,Rgbf,Rgbaf,Rh,Rgh,Rgbh,Rgbah,Rgbe9995,
        Dxt1,Dxt3,Dxt5,RgtcR,RgtcRg,BptcRgba,BptcRgbf,BptcRgbfu,Etc,Etc2R11,Etc2R11S,Etc2Rg11,Etc2Rg11S,Etc2Rgb8,
        Etc2Rgba8,Etc2Rgb8A1,Etc2RaAsRg,Dxt5RaAsRg,Astc4X4,Astc4X4Hdr,Astc8X8,Astc8X8Hdr,
        R16,Rg16,Rgb16,Rgba16,R16I,Rg16I,Rgb16I,Rgba16I,Astc6X6,Astc6X6Hdr,Max
    }
    public Format GetFormat()=>_channels switch{1=>Format.L8,2=>Format.La8,3=>Format.Rgb8,4=>Format.Rgba8,_=>Format.L8};
    private int _width,_height,_channels;
    private byte[] _data=[];
    public Image(){}
    private static int Channels(Format format)=>format switch
    {Format.L8=>1,Format.La8=>2,Format.Rgb8=>3,Format.Rgba8=>4,_=>throw new NotSupportedException($"Image format {format}")};
    private Image(int width,int height,Format format,byte[] data,bool allocate)
    {
        if(!allocate){SetData(width,height,false,format,data);return;}
        _channels=Channels(format);
        _data=new byte[PixelCount(width,height,_channels)];
        _width=width;_height=height;
    }
    private static int PixelCount(int width,int height,int channels)
    {
        if(width is <1 or >4096||height is <1 or >4096)throw new ArgumentOutOfRangeException(nameof(width),"1–4096 pixels per axis");
        return width*height*channels;
    }
    public void SetData(int width,int height,bool useMipmaps,Format format,byte[] data)
    {
        ObjectDisposedException.ThrowIf(Disposed,this);
        if(useMipmaps)throw new NotSupportedException("Image mipmaps");
        ArgumentNullException.ThrowIfNull(data);
        int channels=Channels(format);
        int bytes=PixelCount(width,height,channels);
        if(data.Length!=bytes)throw new ArgumentException("Incorrect Image pixel count",nameof(data));
        if(_data.Length!=bytes)_data=new byte[bytes];
        data.CopyTo(_data,0);
        _width=width;_height=height;_channels=channels;
    }
    public static Image CreateFromData(int width,int height,bool useMipmaps,Format format,byte[] data)
    {
        if(useMipmaps)throw new NotSupportedException("Image mipmaps");
        return new(width,height,format,data,false);
    }
    public static Image CreateEmpty(int width,int height,bool useMipmaps,Format format)
    {
        if(useMipmaps)throw new NotSupportedException("Image mipmaps");
        return new(width,height,format,[],true);
    }
    public void Convert(Format format)
    {
        int channels=Channels(format);
        if(IsEmpty()||channels==_channels)return;
        byte[] converted=new byte[_width*_height*channels];
        for(int i=0,j=0;i<_data.Length;i+=_channels,j+=channels)
        {
            byte r=_data[i],g=_channels<=2?r:_data[i+1],b=_channels<=2?r:_data[i+2];
            byte alpha=_channels is 2 or 4?_data[i+_channels-1]:(byte)255;
            if(channels<=2)
            {
                converted[j]=(byte)((13938*r+46869*g+4729*b+32768)>>16);
                if(channels==2)converted[j+1]=alpha;
            }
            else
            {
                converted[j]=r;converted[j+1]=g;converted[j+2]=b;
                if(channels==4)converted[j+3]=alpha;
            }
        }
        _data=converted;_channels=channels;
    }
    public int GetWidth()=>_width;
    public int GetHeight()=>_height;
    public byte[] GetData()=>(byte[])_data.Clone();
    public bool IsEmpty()=>_data.Length==0;
    public void Fill(Color color)
    {
        byte r=Channel(color.R),g=Channel(color.G),b=Channel(color.B),a=Channel(color.A);
        if(_channels==1){Array.Fill(_data,Math.Max(r,Math.Max(g,b)));return;}
        for(int i=0;i<_data.Length;i+=_channels)
        {
            if(_channels==2){_data[i]=Math.Max(r,Math.Max(g,b));_data[i+1]=a;}
            else
            {
                _data[i]=r;_data[i+1]=g;_data[i+2]=b;
                if(_channels==4)_data[i+3]=a;
            }
        }
    }
    internal byte[] CopyRgba(byte[]? destination=null)
    {
        if(IsEmpty())throw new ObjectDisposedException(nameof(Image));
        int length=_width*_height*4;
        byte[] outPixels=destination?.Length==length?destination:new byte[length];
        if(_channels==4){_data.CopyTo(outPixels,0);return outPixels;}
        for(int i=0,j=0;i<_data.Length;i+=_channels,j+=4)
        {
            byte r=_data[i];outPixels[j]=r;
            outPixels[j+1]=_channels<=2?r:_data[i+1];
            outPixels[j+2]=_channels<=2?r:_data[i+2];
            outPixels[j+3]=_channels==2?_data[i+1]:(byte)255;
        }
        return outPixels;
    }
    public override void Dispose(){base.Dispose();_data=[];}
}
public sealed class ImageTexture:Texture2D
{
    private byte[] _rgba;
    private Image.Format _format=Image.Format.Rgba8;
    public long Revision {get;private set;}
    public event Action<ImageTexture>? Released;
    public ImageTexture():base("",0,0)=>_rgba=[];
    private ImageTexture(Image image):base("",image.GetWidth(),image.GetHeight())
    {_rgba=image.CopyRgba();_format=image.GetFormat();}
    private ImageTexture(int width,int height):base("",width,height)
    {
        if(width is <1 or >4096||height is <1 or >4096)
            throw new ArgumentOutOfRangeException(nameof(width),"1–4096 pixels per axis");
        _rgba=new byte[width*height*4];
    }
    // The producer fills the existing RGBA storage synchronously on the scene thread.
    internal static ImageTexture CreateWritableRgba(int width,int height)=>new(width,height);
    internal Span<byte> GetWritableRgba()
    {
        ObjectDisposedException.ThrowIf(Disposed,this);
        return _rgba;
    }
    internal void PublishRgba()=>Revision++;
    public override Image.Format GetFormat()=>_format;
    public override Image? GetImage()
    {
        if(Disposed||_rgba.Length==0)return null;
        var copy=Image.CreateFromData(GetWidth(),GetHeight(),false,Image.Format.Rgba8,_rgba);
        copy.Convert(_format);
        return copy;
    }
    public static ImageTexture CreateFromImage(Image image)=>new(image);
    public void Update(Image image)
    {
        ObjectDisposedException.ThrowIf(Disposed,this);
        if(image.GetWidth()!=GetWidth()||image.GetHeight()!=GetHeight())
            throw new ArgumentException("Texture update must preserve dimensions");
        _rgba=image.CopyRgba(_rgba);_format=image.GetFormat();Revision++;
    }
    public ReadOnlySpan<byte> Pixels=>_rgba;
    public override void Dispose()
    {
        if(Disposed)return;
        base.Dispose();_rgba=[];Released?.Invoke(this);
    }
}
