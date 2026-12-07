#if SLIM2D_TEXT
using Godot;
using Slim2D.Pack;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace Slim2D.Runner;
internal static unsafe partial class FontNative
{
    private const string Lib="slim2d_text";
    [LibraryImport(Lib)] internal static partial nint s2_font_open(byte* source,int bytes,int point);
    [LibraryImport(Lib)] internal static partial void s2_font_close(nint font);
    [LibraryImport(Lib)] internal static partial int s2_font_size(nint font,int point);
    [LibraryImport(Lib)] internal static partial void s2_font_metrics(nint font,out int asc,out int desc);
    [LibraryImport(Lib)] internal static partial int s2_font_measure(nint font,byte* text,int bytes);
    [LibraryImport(Lib)] internal static partial int s2_font_paint(nint font,byte* text,int bytes,int x,int y,int w,int h,byte* rgba);
}

internal sealed unsafe class TextHost(nint gpu,Assets assets,string directory):IDisposable
{
    private readonly Dictionary<string,nint> _fonts=[];
    public float RasterScale {get;set;}=1;
    private readonly Dictionary<Control,LabelState> _labels=[];
    private sealed class LabelState(LabelRecord record,nint font,Func<string> content,Func<int> wrap,Func<int> horizontal,Func<int> vertical, Func<int> inset)
    {
        public LabelRecord Record=record;
        public Func<string> Content=content;
        public Func<int> Wrap=wrap,Horizontal=horizontal,Vertical=vertical,Inset=inset;
        public nint Font=font,Texture;
        public (string Text,int Width,int Height,int Wrap,int Horizontal,int Vertical)? Layout;
        public List<string> Lines=[];
        public int[] Widths=[];
        public int Ascender,Descender,RasterSize;
    }
    public void Bind(Label label,LabelRecord record)
    {
        label.Text=record.Text;label.AutowrapMode=(TextServer.AutowrapMode)record.Wrap;
        label.HorizontalAlignment=(HorizontalAlignment)record.Horizontal;
        label.VerticalAlignment=(VerticalAlignment)record.Vertical;
        BindText(label,record,()=>label.Text,()=>(int)label.AutowrapMode,()=>(int)label.HorizontalAlignment,()=>(int)label.VerticalAlignment,()=>0);
        label.LineCount=()=>{EnsureLayout(label,_labels[label]);return _labels[label].Lines.Count;};
    }
    public void BindCaption(Control control,LabelRecord record)
    {
        switch(control)
        {
            case Button b:BindText(b,record,()=>b.Text,()=>0,()=>(int)b.Alignment,()=>1,()=>b is CheckBox?21:3);break;
            case ProgressBar bar:BindText(bar,record,()=>bar.ShowPercentage?Math.Round((bar.MaxValue==bar.MinValue?1:bar.Ratio)*100,MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture)+"%":"",()=>0,()=>1,()=>1,()=>0);break;
        }
    }
    private void BindText(Control control,LabelRecord record,Func<string> content,Func<int> wrap,Func<int> horizontal,Func<int> vertical,Func<int> inset)
    {
        if(record.Size is <6 or >128 || record.Color.Length!=4||record.Color.Any(c=>!float.IsFinite(c)) ||
           record.Spacing is <0 or >64 || record.Wrap is <0 or >3 ||
           record.Horizontal is <0 or >2||record.Vertical is <0 or >2)
            throw new InvalidDataException("invalid Label settings");
        var key=record.Font;
        if(key.Length is not (68 or 70) || key[64..] is not (".ttf" or ".woff2") ||
           key[..64].Any(c=>!char.IsAsciiHexDigitLower(c)))
            throw new InvalidDataException("invalid font key");
        if(!_fonts.TryGetValue(key,out nint font))
        {
            byte[] data=File.ReadAllBytes(Path.Combine(directory,"fonts",key));
            fixed(byte* p=data)font=FontNative.s2_font_open(p,data.Length,record.Size);
            if(font==0)throw new InvalidDataException($"font could not be loaded: {key}");
            _fonts.Add(key,font);
        }
        _labels.Add(control,new(record,font,content,wrap,horizontal,vertical,inset));
    }
    public void Prepare()
    {
        // Keep off-tree instances, but release departed scenes' text surfaces.
        foreach(var l in _labels.Keys)
        {
            if(l.IsFreed){var t=_labels[l].Texture;if(t!=0)Gpu.s2_free_texture(gpu,t);_labels.Remove(l);}
            else if(l.IsInsideTree()&&l.IsVisibleInTree())EnsureTexture(l);
        }
    }
    public (nint Handle,float[]? Tint) Get(Control l)=>_labels.TryGetValue(l,out var s)?(s.Texture,s.Record.Color):default;
    private static void Size(nint font,int height)
    {
        if(FontNative.s2_font_size(font,height)==0)throw new InvalidDataException($"invalid font pixel size: {height}");
    }
    private static void EnsureLayout(Control l,LabelState state)
    {
        var layout=(Text:state.Content(),Width:(int)MathF.Ceiling(l.Size.X),Height:(int)MathF.Ceiling(l.Size.Y),
            Wrap:state.Wrap(),Horizontal:state.Horizontal(),Vertical:state.Vertical());
        if(state.Layout==layout)return;
        if(layout.Text.Length>4096 || layout.Width is <0 or >4096 || layout.Height is <0 or >4096 ||
            (long)layout.Width*layout.Height>4194304)throw new InvalidDataException("Label exceeds text profile");
        Size(state.Font,state.Record.Size);
        state.Lines=Wrap(layout.Text,layout.Width,layout.Wrap,state.Font);
        state.Widths=state.Lines.Select(line=>(Measure(state.Font,line)+63)/64).ToArray();
        FontNative.s2_font_metrics(state.Font,out state.Ascender,out state.Descender);
        state.Layout=layout;state.RasterSize=0;
    }
    private void EnsureTexture(Control l)
    {
        var state=_labels[l];
        EnsureLayout(l,state);
        var layout=state.Layout!.Value;
        int point=state.Record.Size;
        int raster=Math.Clamp((int)MathF.Round(point*RasterScale),1,512);
        int width=Physical(layout.Width,raster,point),height=Physical(layout.Height,raster,point);
        while(raster>1&&(width>4096||height>4096||(long)width*height>4194304))
        {
            raster--;width=Physical(layout.Width,raster,point);height=Physical(layout.Height,raster,point);
        }
        if(state.RasterSize==raster)return;
        if(state.Texture!=0){Gpu.s2_free_texture(gpu,state.Texture);state.Texture=0;}
        if(width>0&&height>0&&layout.Text.Length>0)
        {
            int step=state.Ascender+state.Descender+state.Record.Spacing,total=step*state.Lines.Count-state.Record.Spacing;
            int spare=Math.Max(0,layout.Height-total);
            int y=state.Ascender+(layout.Vertical==1?spare/2:layout.Vertical==2?spare:0);
            Size(state.Font,raster);
            byte[] rgba=new byte[4*width*height];int missing=0;
            fixed(byte* pixels=rgba)
            for(int i=0;i<state.Lines.Count;i++)
            {
                int inset=state.Inset();
                int right=l is CheckButton?30:inset;
                int gap=Math.Max(0,layout.Width-state.Widths[i]-inset-right);
                int x=inset+(layout.Horizontal==1?gap/2:layout.Horizontal==2?gap:0);
                byte[] text=Encoding.UTF8.GetBytes(state.Lines[i]);
                fixed(byte* p=text)
                    missing+=FontNative.s2_font_paint(state.Font,p,text.Length,Physical(x,raster,point),Physical(y,raster,point),width,height,pixels);
                y+=step;
            }
            if(missing!=0)Console.Error.WriteLine($"Label {l.Name}: {missing} glyphs absent in explicit font");
            state.Texture=assets.CreateTexture(width,height,rgba);
        }
        state.RasterSize=raster;
    }
    private static int Physical(int size,int raster,int point)=>(size*raster+point-1)/point;
    private static int Measure(nint font,string text)
    {
        byte[] bytes=Encoding.UTF8.GetBytes(text);
        fixed(byte* b=bytes)return FontNative.s2_font_measure(font,b,bytes.Length);
    }
    private static List<string> Wrap(string text,int width,int mode,nint font)
    {
        List<string> result=[];
        foreach(string line in text.Replace("\r\n","\n",StringComparison.Ordinal).Split('\n'))
        {
            if(mode==0||width<=0||line.Length==0){result.Add(line);continue;}
            int[] starts=StringInfo.ParseCombiningCharacters(line);
            int total=starts.Length;
            for(int start=0;start<total;)
            {
                int Cut(int end)=>end>=total?line.Length:starts[end];
                int lo=start+1,hi=total,best=start;
                while(lo<=hi)
                {
                    int mid=(lo+hi)/2;
                    if(Measure(font,line[starts[start]..Cut(mid)])<=width*64)
                    {best=mid;lo=mid+1;}else hi=mid-1;
                }
                int end=best==start?start+1:best;
                if(mode is 2 or 3 && end<total)
                {
                    int legal=end;
                    while(legal>start && !BreakAfter(line[starts[legal-1]],line[starts[legal]]))legal--;
                    if(legal>start)end=legal;
                    else if(mode==2)
                        while(end<total && !BreakAfter(line[starts[end-1]],line[starts[end]]))end++;
                }
                result.Add(line[starts[start]..Cut(end)].TrimEnd(' '));
                start=end;
                while(start<total&&line[starts[start]]==' ')start++;
            }
        }
        return result;
    }
    private static bool BreakAfter(char a,char b)
    {
        const string noStart="，。！？；：、）】》〉」』…,.!?;:)]";
        const string noEnd="（【《〈「『([";
        return !noStart.Contains(b)&&!noEnd.Contains(a)&&
            (char.IsWhiteSpace(a)||Cjk(a)||Cjk(b));
    }
    private static bool Cjk(char c)=>c is >= '\u2e80' and <= '\u9fff' or >= '\uff00' and <= '\uffef';
    public void Dispose()
    {
        foreach(var s in _labels.Values)if(s.Texture!=0)Gpu.s2_free_texture(gpu,s.Texture);
        foreach(nint f in _fonts.Values)FontNative.s2_font_close(f);
    }
}
#endif
