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
    // Internal ownership transfer for freshly downloaded pixels. Public
    // CreateFromData still copies the caller's array.
    internal static Image TakeRgba(int width,int height,byte[] data)
    {
        if(data.Length!=PixelCount(width,height,4))throw new ArgumentException("Incorrect Image pixel count",nameof(data));
        return new Image{_width=width,_height=height,_channels=4,_data=data};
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
    private byte[] _rgba=[];
    private readonly bool _keepCpuPixels;
    private Func<ImageTexture,byte[]?>? _gpuReadback;
    private int _width,_height;
    private Image.Format _format=Image.Format.Rgba8;
    public long Revision {get;private set;}
    internal long AllocationRevision {get;private set;}
    public event Action<ImageTexture>? Released;
    public ImageTexture():base("",0,0){}
    private ImageTexture(Image image):this()=>ReplacePixels(image);
    private ImageTexture(int width,int height):this()
    {
        if(width is <1 or >4096||height is <1 or >4096)
            throw new ArgumentOutOfRangeException(nameof(width),"1–4096 pixels per axis");
        _keepCpuPixels=true;
        _rgba=new byte[width*height*4];
        _width=width;_height=height;
    }
    // The producer fills the existing RGBA storage synchronously on the scene thread.
    internal static ImageTexture CreateWritableRgba(int width,int height)=>new(width,height);
    internal Span<byte> GetWritableRgba()
    {
        ObjectDisposedException.ThrowIf(Disposed,this);
        if(!_keepCpuPixels)throw new InvalidOperationException("Texture does not have persistent writable pixels.");
        return _rgba;
    }
    internal void PublishRgba()=>Revision++;
    internal ReadOnlySpan<byte> PendingPixels=>_rgba;
    internal void MarkUploaded(Func<ImageTexture,byte[]?> readback)
    {
        // Do not discard the staging buffer if the upload fails. Video producers
        // need the same writable buffer back on the very next frame.
        if(_keepCpuPixels||Disposed)return;
        _gpuReadback=readback;
        _rgba=[];
    }
    internal void ForgetReadback(Func<ImageTexture,byte[]?>? readback)
    {
        if(_gpuReadback==readback)_gpuReadback=null;
    }
    public override int GetWidth()=>_width;
    public override int GetHeight()=>_height;
    public override Image.Format GetFormat()=>_format;
    public override Image? GetImage()
    {
        if(Disposed)return null;
        Image copy;
        if(_rgba.Length!=0)copy=Image.CreateFromData(_width,_height,false,Image.Format.Rgba8,_rgba);
        else if(_gpuReadback?.Invoke(this) is {} downloaded)copy=Image.TakeRgba(_width,_height,downloaded);
        else return null;
        copy.Convert(_format);
        return copy;
    }
    public static ImageTexture CreateFromImage(Image image)=>new(image);
    public void SetImage(Image image)
    {
        ObjectDisposedException.ThrowIf(Disposed,this);
        var before=GetSize();
        ReplacePixels(image);
        AllocationRevision++;Revision++;
        if(GetSize()!=before)Control.InvalidateSharedLayout();
    }
    private void ReplacePixels(Image image)
    {
        ValidateImage(image);
        _rgba=image.CopyRgba(_rgba);
        _width=image.GetWidth();_height=image.GetHeight();_format=image.GetFormat();
    }
    public void Update(Image image)
    {
        ObjectDisposedException.ThrowIf(Disposed,this);
        ValidateImage(image);
        if(_width==0)throw new InvalidOperationException("Initialize the texture before updating it.");
        // All supported Image instances are non-mipmapped; Image rejects mipmaps at construction.
        if(image.GetWidth()!=_width||image.GetHeight()!=_height||image.GetFormat()!=_format)
            throw new ArgumentException("Texture update must preserve dimensions and format.",nameof(image));
        _rgba=image.CopyRgba(_rgba);
        Revision++;
    }
    private static void ValidateImage(Image image)
    {
        ArgumentNullException.ThrowIfNull(image);
        ObjectDisposedException.ThrowIf(image.Disposed,image);
        if(image.IsEmpty())throw new ArgumentException("Image must not be empty.",nameof(image));
    }
    // Engine-specific raw RGBA accessor. After upload this is a fresh readback for
    // ordinary textures; it never repopulates their CPU staging buffer.
    public ReadOnlySpan<byte> Pixels=>_rgba.Length!=0?_rgba:_gpuReadback?.Invoke(this)??[];
    public override void Dispose()
    {
        if(Disposed)return;
        base.Dispose();_rgba=[];_gpuReadback=null;Released?.Invoke(this);
    }
}
