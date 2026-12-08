namespace Godot;

public sealed class Bitmap:GodotObject
{
    private uint[] _words=[];
    private Vector2I _size;
    public void Create(Vector2I size)
    {
        if(size.X<0||size.Y<0||size.X>4096||size.Y>4096)throw new ArgumentOutOfRangeException(nameof(size));
        _size=size;_words=new uint[(size.X*size.Y+31)/32];
    }
    public Vector2I GetSize()=>_size;
    public bool GetBitv(Vector2I at)=>GetBit(at.X,at.Y);
    public bool GetBit(int x,int y)
    {
        if(!InBounds(x,y))return false;
        int index=y*_size.X+x;
        return (_words[index>>5]&(1u<<(index&31)))!=0;
    }
    public void SetBit(int x,int y,bool value)
    {
        if(!InBounds(x,y))return;
        int index=y*_size.X+x;uint mask=1u<<(index&31);
        if(value)_words[index>>5]|=mask;else _words[index>>5]&=~mask;
    }
    private bool InBounds(int x,int y)=>(uint)x<(uint)_size.X&&(uint)y<(uint)_size.Y;
}
