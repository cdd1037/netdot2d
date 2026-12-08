namespace Godot;

public sealed partial class Image
{
    private static readonly (int X,int Y)[] EdgeNeighbors=
        (from y in Enumerable.Range(-4,9) from x in Enumerable.Range(-4,9)
         where x!=0||y!=0 orderby x*x+y*y,y,x select (x,y)).ToArray();
    /// <summary>Grow RGB under transparent RGBA pixels without changing the alpha coverage.</summary>
    public void FixAlphaEdges()
    {
        if(_channels!=4||IsEmpty())return;
        int minX=_width,minY=_height,maxX=-1,maxY=-1;
        for(int y=0;y<_height;y++)for(int x=0;x<_width;x++)
            if(_data[4*(y*_width+x)+3]>=20)
            {minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);}
        if(maxX<0)return;
        for(int y=Math.Max(0,minY-4);y<=Math.Min(_height-1,maxY+4);y++)
        for(int x=Math.Max(0,minX-4);x<=Math.Min(_width-1,maxX+4);x++)
        {
            int destination=4*(y*_width+x);
            if(_data[destination+3]>=20)continue;
            foreach(var (dx,dy) in EdgeNeighbors)
            {
                int nx=x+dx,ny=y+dy;
                if((uint)nx>=(uint)_width||(uint)ny>=(uint)_height)continue;
                int origin=4*(ny*_width+nx);
                // This source has alpha >= 20 and is therefore never changed.
                if(_data[origin+3]<20)continue;
                _data.AsSpan(origin,3).CopyTo(_data.AsSpan(destination,3));break;
            }
        }
    }
}
