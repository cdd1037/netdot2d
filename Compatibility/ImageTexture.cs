namespace Godot;

// The San9 client already decodes PNG in its own asset pipeline. This layer only accepts raw pixels.
public sealed class Image:IDisposable
{
    public enum Format { L8=0,Rgb8=4,Rgba8=5 }
    private readonly int _width,_height,_channels;
    private byte[] _data;
    private Image(int width,int height,Format format,byte[] data,bool allocate)
    {
        _width=width;_height=height;
        _channels=format switch {Format.L8=>1,Format.Rgb8=>3,Format.Rgba8=>4,_=>throw new NotSupportedException($"Image format {format}")};
        if(width is <1 or >4096||height is <1 or >4096)throw new ArgumentOutOfRangeException(nameof(width),"1–4096 pixels per axis");
        int bytes=width*height*_channels;
        if(!allocate&&data.Length!=bytes)throw new ArgumentException("Incorrect Image pixel count");
        _data=allocate?new byte[bytes]:(byte[])data.Clone();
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
    public int GetWidth()=>_width;
    public int GetHeight()=>_height;
    public byte[] GetData()=>(byte[])_data.Clone();
    public bool IsEmpty()=>_data.Length==0;
    public void Fill(Color color)
    {
        static byte Channel(float f)=>(byte)Math.Clamp((int)MathF.Floor(f*255+.5f),0,255);
        byte r=Channel(color.R),g=Channel(color.G),b=Channel(color.B),a=Channel(color.A);
        if(_channels==1){Array.Fill(_data,Math.Max(r,Math.Max(g,b)));return;}
        for(int i=0;i<_data.Length;i+=_channels)
        {
            _data[i]=r;_data[i+1]=g;_data[i+2]=b;
            if(_channels==4)_data[i+3]=a;
        }
    }
    internal byte[] CopyRgba()
    {
        if(IsEmpty())throw new ObjectDisposedException(nameof(Image));
        if(_channels==4)return GetData();
        byte[] outPixels=new byte[_width*_height*4];
        for(int i=0,j=0;i<_data.Length;i+=_channels,j+=4)
        {
            byte r=_data[i];outPixels[j]=r;
            outPixels[j+1]=_channels==1?r:_data[i+1];
            outPixels[j+2]=_channels==1?r:_data[i+2];
            outPixels[j+3]=255;
        }
        return outPixels;
    }
    public void Dispose()=>_data=[];
}
public sealed class ImageTexture:Texture2D
{
    private byte[] _rgba;
    public long Revision {get;private set;}
    public bool Disposed {get;private set;}
    public event Action<ImageTexture>? Released;
    public ImageTexture():base("",0,0)=>_rgba=[];
    private ImageTexture(Image image):base("",image.GetWidth(),image.GetHeight())=>_rgba=image.CopyRgba();
    public static ImageTexture CreateFromImage(Image image)=>new(image);
    public void Update(Image image)
    {
        ObjectDisposedException.ThrowIf(Disposed,this);
        if(image.GetWidth()!=GetWidth()||image.GetHeight()!=GetHeight())
            throw new ArgumentException("Texture update must preserve dimensions");
        _rgba=image.CopyRgba();Revision++;
    }
    public ReadOnlySpan<byte> Pixels=>_rgba;
    public override void Dispose()
    {
        if(Disposed)return;
        Disposed=true;_rgba=[];Released?.Invoke(this);
    }
}
