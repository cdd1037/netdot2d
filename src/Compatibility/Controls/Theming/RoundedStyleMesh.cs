namespace Godot;

/* Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md). */
/* Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur.                  */
/*                                                                        */
/* Permission is hereby granted, free of charge, to any person obtaining  */
/* a copy of this software and associated documentation files (the        */
/* "Software"), to deal in the Software without restriction, including    */
/* without limitation the rights to use, copy, modify, merge, publish,    */
/* distribute, sublicense, and/or sell copies of the Software, and to     */
/* permit persons to whom the Software is furnished to do so, subject to  */
/* the following conditions:                                              */
/*                                                                        */
/* The above copyright notice and this permission notice shall be         */
/* included in all copies or substantial portions of the Software.        */
/*                                                                        */
/* THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,        */
/* EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF     */
/* MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. */
/* IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY   */
/* CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT,   */
/* TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE      */
/* SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.                 */
// Rounded ring geometry adapted from Godot Engine StyleBoxFlat.
public partial class StyleBoxFlat
{
    internal readonly record struct MeshVertex(Vector2 Point,float Border,float Coverage);
    internal sealed record RoundedMesh(MeshVertex[] Vertices);
    private readonly record struct Edges(float Left,float Top,float Right,float Bottom)
    {
        public static Edges operator +(Edges a,Edges b)=>new(a.Left+b.Left,a.Top+b.Top,a.Right+b.Right,a.Bottom+b.Bottom);
        public static Edges operator *(Edges a,float f)=>new(a.Left*f,a.Top*f,a.Right*f,a.Bottom*f);
        public Rect2 Grow(Rect2 r)
        {
            var p=r.Position-new Vector2(Left,Top);
            var end=r.End+new Vector2(Right,Bottom);
            // For a tiny box, collapse inverted rings at their midpoint.
            if(end.X<p.X)p.X=end.X=(p.X+end.X)/2;
            if(end.Y<p.Y)p.Y=end.Y=(p.Y+end.Y)/2;
            return new(p,end-p);
        }
    }
    private readonly record struct MeshKey(Vector2 Size,Edges Border,Edges Radius,int Detail,float Feather,bool Center);
    private static readonly Dictionary<MeshKey,RoundedMesh> Meshes=[];
    internal bool HasRoundedMesh=>ShadowSize==0&&
        (CornerRadiusTopLeft>0||CornerRadiusTopRight>0||CornerRadiusBottomRight>0||CornerRadiusBottomLeft>0);
    internal RoundedMesh GetRoundedMesh(Vector2 size,float scale)
    {
        var extent=size+new Vector2(ExpandMarginLeft+ExpandMarginRight,ExpandMarginTop+ExpandMarginBottom);
        float density=MathF.Round(Math.Clamp(scale,.125f,64f)*64)/64;
        var key=new MeshKey(extent,new(Math.Max(0,BorderWidthLeft),Math.Max(0,BorderWidthTop),
            Math.Max(0,BorderWidthRight),Math.Max(0,BorderWidthBottom)),
            new(Math.Max(0,CornerRadiusTopLeft),Math.Max(0,CornerRadiusTopRight),
            Math.Max(0,CornerRadiusBottomRight),Math.Max(0,CornerRadiusBottomLeft)),
            CornerDetail,AntiAliasing?AntiAliasingSize/density:0,DrawCenter);
        if(Meshes.TryGetValue(key,out var mesh))return mesh;
        if(Meshes.Count>=128)Meshes.Clear();
        return Meshes[key]=BuildRounded(key);
    }
    private static RoundedMesh BuildRounded(MeshKey k)
    {
        if(!float.IsFinite(k.Size.X)||!float.IsFinite(k.Size.Y)||k.Size.X<=0||k.Size.Y<=0)return new([]);
        float aa=k.Feather;
        float w=Math.Max(0,k.Size.X-2*aa),h=Math.Max(0,k.Size.Y-2*aa);
        static float Fit(float a,float b,float span)=>a+b>span?span/(a+b):1;
        var b=k.Border;
        float bx=Fit(b.Left,b.Right,w),by=Fit(b.Top,b.Bottom,h);
        b=new(b.Left*bx,b.Top*by,b.Right*bx,b.Bottom*by);
        Span<float> radius=stackalloc float[4]{k.Radius.Left,k.Radius.Top,k.Radius.Right,k.Radius.Bottom};
        float[] r=radius.ToArray();
        Adapt(radius,r,1,2,h,h-b.Bottom,h-b.Top);
        Adapt(radius,r,0,3,h,h-b.Bottom,h-b.Top);
        Adapt(radius,r,0,1,w,w-b.Right,w-b.Left);
        Adapt(radius,r,3,2,w,w-b.Right,w-b.Left);
        var rect=new Rect2(Vector2.Zero,k.Size);
        var inner=(b*-1).Grow(rect);
        var edges=new Edges(k.Border.Left>0?aa:0,k.Border.Top>0?aa:0,k.Border.Right>0?aa:0,k.Border.Bottom>0?aa:0);
        var basis=(edges*-1).Grow(rect);
        var points=new List<MeshVertex>((k.Detail+1)*4*27);
        int detail=k.Detail;
        Vector2[] Line(Rect2 ring)=>Contour(basis,ring,r,detail);
        var fill=new Vector2(0,1);var stroke=new Vector2(1,1);
        if(aa==0)
        {
            var inset=Line(inner);
            if(k.Center)Fill(points,inset,fill);
            if(b!=default)Ring(points,Line(rect),inset,stroke,stroke);
        }
        else
        {
            var feathers=new Edges(aa,aa,aa,aa)+(edges*-1);
            if(k.Center)
            {
                var core=Line((feathers*-.5f).Grow(inner));
                Fill(points,core,fill);
                if(feathers!=default)Ring(points,Line((feathers*.5f).Grow(inner)),core,new(0,0),fill);
            }
            if(b!=default)
            {
                var outside=Line((edges*.5f).Grow(basis));
                var inside=Line((edges*.5f).Grow(inner));
                Ring(points,outside,inside,stroke,stroke);
                Ring(points,inside,Line((edges*-.5f).Grow(inner)),stroke,k.Center?fill:new(1,0));
                Ring(points,Line((edges*.5f).Grow(rect)),outside,new(1,0),stroke);
            }
        }
        return new(points.ToArray());
        static void Adapt(ReadOnlySpan<float> requested,Span<float> current,int a,int b,float span,float maxA,float maxB)
        {
            var scale=Fit(requested[a],requested[b],span);
            current[a]=Math.Min(current[a],Math.Min(requested[a]*scale,Math.Max(0,maxA)));
            current[b]=Math.Min(current[b],Math.Min(requested[b]*scale,Math.Max(0,maxB)));
        }
    }
    private static Vector2[] Contour(Rect2 basis,Rect2 ring,float[] radius,int detail)
    {
        float l=ring.Position.X-basis.Position.X,t=ring.Position.Y-basis.Position.Y;
        float r=basis.End.X-ring.End.X,b=basis.End.Y-ring.End.Y;
        Span<float> a=stackalloc float[4]{Math.Max(0,radius[0]-Math.Min(l,t)),Math.Max(0,radius[1]-Math.Min(r,t)),
            Math.Max(0,radius[2]-Math.Min(r,b)),Math.Max(0,radius[3]-Math.Min(l,b))};
        static float Ratio(float a,float b)=>a+b>0?a/(a+b):0;
        float wl=Math.Max(0,a[0]+a[3]-ring.Size.Y),wr=Math.Max(0,a[1]+a[2]-ring.Size.Y);
        float ht=Math.Max(0,a[0]+a[1]-ring.Size.X),hb=Math.Max(0,a[2]+a[3]-ring.Size.X);
        Span<Vector2> reduction=stackalloc Vector2[4]{new(ht*Ratio(l,r),wl*Ratio(t,b)),new(ht*Ratio(r,l),wr*Ratio(t,b)),
            new(hb*Ratio(r,l),wr*Ratio(b,t)),new(hb*Ratio(l,r),wl*Ratio(b,t))};
        Span<Vector2> leftover=stackalloc Vector2[4];
        for(int i=0;i<4;i++)leftover[i]=Max(reduction[i]-new Vector2(a[i],a[i]));
        Span<Vector2> remaining=stackalloc Vector2[4];
        for(int i=0;i<4;i++)
        {
            var adjacent=leftover[(i+1)%4]+leftover[(i+3)%4];
            remaining[i]=Max(new Vector2(a[i],a[i])-reduction[i]-adjacent);
        }
        var points=new Vector2[4*(detail+1)];
        for(int i=0;i<4;i++)
        {
            var unshrink=Max(leftover[(i+1)%4]+leftover[(i+3)%4]-remaining[i]);
            var rx=a[i]*(remaining[i].X/Math.Max(1.1920929e-7f,a[i]-unshrink.X));
            var ry=a[i]*(remaining[i].Y/Math.Max(1.1920929e-7f,a[i]-unshrink.Y));
            var center=i switch {0=>ring.Position+new Vector2(rx,ry),1=>new(ring.End.X-rx,ring.Position.Y+ry),
                2=>ring.End-new Vector2(rx,ry),_=>new(ring.Position.X+rx,ring.End.Y-ry)};
            for(int j=0;j<=detail;j++)
            {
                var angle=(float)((i+j/(double)detail)*Math.PI/2+Math.PI);
                points[i*(detail+1)+j]=center+new Vector2(rx*MathF.Cos(angle),ry*MathF.Sin(angle));
            }
        }
        return points;
        static Vector2 Max(Vector2 v)=>new(Math.Max(0,v.X),Math.Max(0,v.Y));
    }
    private static void Fill(List<MeshVertex> v,Vector2[] contour,Vector2 c)
    {
        int last=contour.Length-1;
        for(int i=0;i<contour.Length/2-1;i++)
        {
            Triangle(v,contour[i],c,contour[last-i-1],c,contour[i+1],c);
            Triangle(v,contour[i],c,contour[last-i],c,contour[last-i-1],c);
        }
    }
    private static void Ring(List<MeshVertex> v,Vector2[] outer,Vector2[] inner,Vector2 a,Vector2 b)
    {
        for(int i=0;i<inner.Length;i++)
        {
            int j=(i+1)%inner.Length;
            Triangle(v,inner[i],b,inner[j],b,outer[i],a);
            Triangle(v,outer[i],a,outer[j],a,inner[j],b);
        }
    }
    private static void Triangle(List<MeshVertex> v,Vector2 a,Vector2 ac,Vector2 b,Vector2 bc,Vector2 c,Vector2 cc)
    {
        var ab=b-a;var d=c-a;
        if(Math.Abs(ab.X*d.Y-ab.Y*d.X)<=1e-7f)return;
        v.Add(new(a,ac.X,ac.Y));v.Add(new(b,bc.X,bc.Y));v.Add(new(c,cc.X,cc.Y));
    }
}
