#if NETDOT2D_TEXT
using Godot;
using System.Runtime.InteropServices;
using System.Text;

namespace NetDot2D.Runtime;

internal static unsafe partial class FontNative
{
    [LibraryImport(Lib)] internal static partial int s2_font_measure_fit(nint font,byte* text,int bytes,int limit);
    [LibraryImport(Lib)] internal static partial int s2_font_canvas_paint(nint font,byte* text,int bytes,int x,int y,
        int w,int h,byte* rgba,int limit,int radius,int embolden);
}
internal sealed unsafe partial class TextHost
{
    private readonly Dictionary<FontFile,nint> _nativeFaces=[];
    private const int RunBudget=16*1024*1024,MaxRuns=2048;
    private readonly Dictionary<RunKey,LinkedListNode<Run>> _runs=[];
    private readonly LinkedList<Run> _recent=[];
    private int _runBytes;
    private readonly record struct RunKey(nint Font,string Text,int Size,int Raster,int Outline,int Embolden,float Width);
    private sealed record Run(RunKey Key,nint Handle,Rect2 Box,float Advance,int Bytes);

    private FontFile CreateFace(string path,nint font,Func<int,(float Ascent,float Descent)> metrics)
    {
        var face=new FontFile(path,metrics,(text,point,width)=>
        {
            Size(font,point);
            var bytes=Encoding.UTF8.GetBytes(text);
            return MeasureFit(font,bytes,Limit(width))/64f;
        });
        _nativeFaces.Add(face,font);return face;
    }
    private static int Limit(float width)=>width<0?-1:(int)MathF.Floor(width*64);
    private static int MeasureFit(nint font,byte[] text,int limit)
    {
        fixed(byte* p=text)return FontNative.s2_font_measure_fit(font,p,text.Length,limit);
    }
    private nint GetNativeFace(Font face)
    {
        while(face is FontVariation wrapper)face=wrapper.BaseFont;
        if(face is SystemFont system)face=ResolveSystem(system)??_projectFace??throw new InvalidDataException("no available font");
        if(face is not FontFile f||!_nativeFaces.TryGetValue(f,out var native))
            throw new InvalidDataException("text requires a font in this pack");
        return native;
    }
    public (nint Handle,Rect2 Rect) GetRun(CanvasItem.CanvasText text,Transform2D transform)
    {
        nint native=GetNativeFace(text.Font);
        float x2=transform.X.X*transform.X.X+transform.X.Y*transform.X.Y;
        float y2=transform.Y.X*transform.Y.X+transform.Y.Y*transform.Y.Y;
        float density=MathF.Sqrt(MathF.Max(x2,y2));
        if(!float.IsFinite(density)||density<=0)return default;
        int raster=(int)Math.Clamp(MathF.Round(text.Size*density),1,512);
        float bold=0;
        for(var face=text.Font;face is FontVariation variation;face=variation.BaseFont)bold+=variation.VariationEmbolden;
        int embolden=(int)MathF.Round(Math.Clamp(bold,-8,8)*raster*4);
        var key=new RunKey(native,text.Line,text.Size,raster,text.Outline,embolden,text.Width<0?-1:text.Width);
        if(!_runs.TryGetValue(key,out var cached))
        {
            var run=BakeRun(key);
            if(run.Handle==0)return default;
            cached=_recent.AddFirst(run);
            _runs.Add(key,cached);_runBytes+=run.Bytes;
            while(_runBytes>RunBudget||_runs.Count>MaxRuns)EvictRun();
        }
        else{_recent.Remove(cached);_recent.AddFirst(cached);}
        var value=cached.Value;
        float spare=text.Width<0?0:MathF.Max(0,text.Width-value.Advance);
        float offset=text.Alignment==HorizontalAlignment.Right?spare:text.Alignment==HorizontalAlignment.Center?MathF.Floor(spare/2):0;
        return (value.Handle,new(value.Box.Position+text.Baseline+new Vector2(offset,0),value.Box.Size));
    }
    private Run BakeRun(RunKey key)
    {
        float scale=key.Raster/(float)key.Size;
        byte[] bytes=Encoding.UTF8.GetBytes(key.Text);
        Size(key.Font,key.Size);
        float advance=MathF.Ceiling(MeasureFit(key.Font,bytes,Limit(key.Width))/64f);
        Size(key.Font,key.Raster);
        int limit=Limit(key.Width<0?-1:key.Width*scale);
        int span=(MeasureFit(key.Font,bytes,limit)+63)/64;
        if(span<=0)return new(key,0,default,advance,0);
        // Godot's outline units are quarters of a logical pixel.
        int radius=key.Outline==0?0:Math.Max(1,(int)MathF.Round(key.Outline*16*scale));
        int pad=2+key.Raster/3+(radius+63)/64;
        FontNative.s2_font_metrics(key.Font,out int ascent,out int descent);
        int w=span+2*pad,h=ascent+descent+2*pad;
        if(w>4096||h>4096||(long)w*h*4>RunBudget)
            throw new InvalidDataException("canvas text run exceeds the raster budget");
        var rgba=new byte[4*w*h];
        fixed(byte* b=bytes,p=rgba)
        {
            int missing=FontNative.s2_font_canvas_paint(key.Font,b,bytes.Length,pad,pad+ascent,w,h,p,limit,radius,key.Embolden);
            if(missing<0)throw new InvalidDataException("canvas text failed to rasterize");
            if(missing>0)Console.Error.WriteLine($"Canvas text: {missing} glyphs absent in explicit font");
        }
        return new(key,assets.CreateTexture(w,h,rgba),new(-pad/scale,-(pad+ascent)/scale,w/scale,h/scale),advance,rgba.Length);
    }
    private void EvictRun()
    {
        var last=_recent.Last!.Value;
        _recent.RemoveLast();_runs.Remove(last.Key);_runBytes-=last.Bytes;
        Gpu.s2_free_texture(gpu,last.Handle);
    }
    private void ClearRuns(){while(_recent.Count>0)EvictRun();}
}
#endif
