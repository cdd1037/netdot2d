#if NETDOT2D_TEXT
using Godot;
using System.Text;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class TextHost
{
    private readonly Dictionary<FontFile,nint> _nativeFaces=[];
    private const int RunBudget=16*1024*1024,MaxRuns=2048;
    private readonly Dictionary<RunKey,LinkedListNode<Run>> _runs=[];
    private readonly LinkedList<Run> _recent=[];
    private int _runBytes;
    private readonly record struct RunKey(nint Font,string Text,int Size,int Raster,int Outline,int Embolden,int LogicalStrength,float Width,int XPhase);
    private sealed record Run(RunKey Key,nint Handle,Rect2 Box,float Advance,int Bytes);

    private FontFile CreateFace(string path,nint font,Func<int,(float Ascent,float Descent)> metrics,bool allowSystemFallback=true)
    {
        FontFile? face=null;
        face=new FontFile(path,metrics,(text,point,width)=>
        {
            var native=face!.AllowSystemFallback?WithSystemFallback(font):font;
            Size(native,point);
            var bytes=Encoding.UTF8.GetBytes(text);
            return MeasureFit(native,bytes,Limit(width))/64f;
        }){AllowSystemFallback=allowSystemFallback,CharacterExists=unicode=>
        {
            if(_disposed||face is null||!_nativeFaces.ContainsKey(face))return false;
            try{return FontNative.s2_font_has_char(font,unicode)!=0;}
            catch(EntryPointNotFoundException error)
            {throw new NotSupportedException("Font.HasChar requires the matching NetDot2D native bridge.",error);}
        }};
        _nativeFaces.Add(face,font);return face;
    }
    private static int Limit(float width)=>width<0?-1:(int)MathF.Floor(width*64);
    private static int MeasureFit(nint font,byte[] text,int limit,int strength=0)
    {
        fixed(byte* p=text)return strength==0?FontNative.s2_font_measure_fit(font,p,text.Length,limit):
            FontNative.s2_font_measure_fit_bold(font,p,text.Length,limit,strength);
    }
    private nint NativeFaceOrZero(Font face)
    {
        while(face is FontVariation wrapper)face=wrapper.BaseFont;
        bool allow=true;
        if(face is SystemFont system)
        {
            allow=system.AllowSystemFallback;
            face=ResolveSystem(system)??_projectFace!;
        }
        if(face is not FontFile file)return 0;
        var raw=_nativeFaces.GetValueOrDefault(file);
        return allow&&file.AllowSystemFallback?WithSystemFallback(raw):raw;
    }
    private nint GetNativeFace(Font face)=>NativeFaceOrZero(face) is var native&&native!=0?native:
        throw new InvalidDataException("text requires a font in this pack");
    public (nint Handle,Rect2 Rect) GetRun(CanvasItem.CanvasText text,Transform2D transform)
    {
        nint native=GetNativeFace(text.Font);
        float x2=transform.X.X*transform.X.X+transform.X.Y*transform.X.Y;
        float y2=transform.Y.X*transform.Y.X+transform.Y.Y*transform.Y.Y;
        float density=MathF.Sqrt(MathF.Max(x2,y2));
        if(!float.IsFinite(density)||density<=0)return default;
        int raster=(int)Math.Clamp(MathF.Round(text.Size*density),1,512);
        int embolden=FontStrength(text.Font,raster);
        bool unitDensity=MathF.Abs(density-1)<1e-4f;
        float originX=MathF.Floor(text.Baseline.X);
        // At unit density, draw the texture on whole pixels but bake its glyphs at the
        // requested horizontal phase. Filtering a shifted bitmap would soften the glyph.
        int phase=unitDensity&&text.PreserveSubpixelX?(int)MathF.Floor((text.Baseline.X-originX)*64):0;
        var key=new RunKey(native,text.Line,text.Size,raster,text.Outline,embolden,FontStrength(text.Font,text.Size),text.Width<0?-1:text.Width,phase);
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
        var baseline=text.Baseline+new Vector2(offset,0);
        // At ordinary pixel density Godot floors bitmap glyph origins before submitting their quads.
        // Leaving a half-pixel on a run quad lets raster interpolation pick a different row.
        if(unitDensity)baseline=baseline.Floor();
        return (value.Handle,new(value.Box.Position+baseline,value.Box.Size));
    }
    private float MeasureVariation(FontVariation font,string text,int size,float width)
    {
        var face=NativeFaceOrZero(font);
        if(face==0)return font.BaseFont.GetStringSize(text,width:width,fontSize:size).X;
        Size(face,size);
        return MeasureFit(face,Encoding.UTF8.GetBytes(text),Limit(width),FontStrength(font,size))/64f;
    }
    private static int FontStrength(Font font,int size)
    {
        float bold=0;
        for(var face=font;face is FontVariation variation;face=variation.BaseFont)bold+=variation.VariationEmbolden;
        return (int)(Math.Clamp(bold,-8,8)*size*4);
    }
    private Run BakeRun(RunKey key)
    {
        float scale=key.Raster/(float)key.Size;
        byte[] bytes=Encoding.UTF8.GetBytes(key.Text);
        Size(key.Font,key.Size);
        float advance=MathF.Ceiling(MeasureFit(key.Font,bytes,Limit(key.Width),key.LogicalStrength)/64f);
        Size(key.Font,key.Raster);
        int limit=Limit(key.Width<0?-1:key.Width*scale);
        int span=(MeasureFit(key.Font,bytes,limit,key.Embolden)+63)/64;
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
            int missing=FontNative.s2_font_canvas_paint_26_6(key.Font,b,bytes.Length,pad*64+key.XPhase,pad+ascent,w,h,p,limit,radius,key.Embolden);
            if(missing<0)throw new InvalidDataException("canvas text failed to rasterize");
            if(missing>0)Console.Error.WriteLine($"Canvas text: {missing} glyphs absent in explicit font");
        }
        return new(key,assets.CreateTexture(w,h,rgba),new(-pad/scale,-(pad+ascent)/scale,w/scale,h/scale),advance,rgba.Length);
    }
    private void EvictRun()
    {
        var last=_recent.Last!.Value;
        _recent.RemoveLast();_runs.Remove(last.Key);_runBytes-=last.Bytes;
        assets.ReleaseTexture(last.Handle);
    }
    private void ClearRuns(){while(_recent.Count>0)EvictRun();}
}
#endif
