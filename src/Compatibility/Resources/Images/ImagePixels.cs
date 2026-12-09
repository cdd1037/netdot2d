namespace Godot;

public sealed partial class Image
{
    public Color GetPixel(int x,int y)
    {
        int offset=PixelOffset(x,y);
        return _channels switch
        {
            1=>Color.Color8(_data[offset],_data[offset],_data[offset]),
            2=>Color.Color8(_data[offset],_data[offset],_data[offset],_data[offset+1]),
            3=>Color.Color8(_data[offset],_data[offset+1],_data[offset+2]),
            _=>Color.Color8(_data[offset],_data[offset+1],_data[offset+2],_data[offset+3])
        };
    }
    public Color GetPixelv(Vector2I point)=>GetPixel(point.X,point.Y);
    public void SetPixel(int x,int y,Color color)
    {
        int p=PixelOffset(x,y);
        if(_channels<=2)
        {
            _data[p]=Channel(MathF.Max(color.R,MathF.Max(color.G,color.B)));
            if(_channels==2)_data[p+1]=Channel(color.A);
        }
        else
        {
            _data[p]=Channel(color.R);_data[p+1]=Channel(color.G);_data[p+2]=Channel(color.B);
            if(_channels==4)_data[p+3]=Channel(color.A);
        }
    }
    public void SetPixelv(Vector2I point,Color color)=>SetPixel(point.X,point.Y,color);
    public Image Duplicate(bool subresources=false)=>IsEmpty()?new():new(_width,_height,GetFormat(),_data,false);
    public Image GetRegion(Rect2I region)
    {
        if(!region.HasArea()||IsEmpty())return new();
        var result=CreateEmpty(region.Size.X,region.Size.Y,false,GetFormat());
        int x=region.Position.X,y=region.Position.Y;
        int left=Math.Max(0,x),top=Math.Max(0,y);
        long right=Math.Min(_width,(long)x+region.Size.X),bottom=Math.Min(_height,(long)y+region.Size.Y);
        if(right<=left||bottom<=top)return result;
        int srcStride=_width*_channels,dstStride=result._width*_channels;
        int bytes=((int)right-left)*_channels;
        int srcOffset=top*srcStride+left*_channels;
        int dstOffset=(top-y)*dstStride+(left-x)*_channels;
        for(int row=top;row<bottom;row++,srcOffset+=srcStride,dstOffset+=dstStride)
            _data.AsSpan(srcOffset,bytes).CopyTo(result._data.AsSpan(dstOffset,bytes));
        return result;
    }
    public void FlipY()
    {
        if(IsEmpty()||_height<2)return;
        int stride=_width*_channels;
        byte[] row=new byte[stride];
        for(int y=0;y<_height/2;y++)
        {
            var top=_data.AsSpan(y*stride,stride);var bottom=_data.AsSpan((_height-1-y)*stride,stride);
            top.CopyTo(row);bottom.CopyTo(top);row.AsSpan().CopyTo(bottom);
        }
    }
    private int PixelOffset(int x,int y)
    {
        if(IsEmpty()||(uint)x>=(uint)_width||(uint)y>=(uint)_height)
            throw new ArgumentOutOfRangeException(nameof(x),$"pixel ({x}, {y}) is outside the image");
        return (y*_width+x)*_channels;
    }
    private static byte Channel(float value)=>(byte)Math.Clamp(value*255+.5f,0,255);
}
