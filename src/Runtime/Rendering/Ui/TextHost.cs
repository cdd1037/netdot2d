#if NETDOT2D_TEXT
using Godot;
using NetDot2D.Pack;
using System.Globalization;
using System.Text;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class TextHost(Assets assets,PackFiles files):IDisposable
{
    private readonly Dictionary<string,nint> _fonts=[];
    private readonly List<NativeReadStream> _fontReaders=[];
    private readonly Dictionary<(string Key,string Path),FontFile> _faces=[];
    private ProjectFontRecord? _project;
    private Font? _projectFont,_projectResource,_engineDefaultFont;
    private FontFile? _projectFace;
    private bool _disposed;
    public (Font Theme,Font Resource) BindProjectFont(ProjectFontRecord record)
    {
        static bool ValidPath(string p)=>p.StartsWith("res://",StringComparison.Ordinal)&&p.Length>6;
        // The standalone exporter has no editor metrics. Legacy packs may still supply Godot's logical metrics.
        bool useNativeMetrics=record.Ascent.Length==0&&record.Descent.Length==0;
        if(!ValidPath(record.ResourcePath)||!ValidPath(record.BasePath)||
            record.Variation==(record.ResourcePath==record.BasePath)||
            (!useNativeMetrics&&(record.Ascent.Length!=123||record.Descent.Length!=123))||
            record.Ascent.Concat(record.Descent).Any(v=>!float.IsFinite(v)||v<0||v>2048))
            throw new InvalidDataException("invalid project font metadata");
        var native=OpenFont(record.Asset,16);
        _project=record;
        (float,float) Metrics(int size)
        {
            if(size is <6 or >128)throw new ArgumentOutOfRangeException(nameof(size),"project font supports sizes 6–128");
            if(!useNativeMetrics)return (record.Ascent[size-6],record.Descent[size-6]);
            Size(native,size);
            FontNative.s2_font_metrics(native,out int asc,out int desc);
            return (asc,desc);
        }
        _projectFace=CreateFace(record.BasePath,native,Metrics);
        // Godot loads the theme font bypassing the path cache, but both share the same TTF bytes.
        _projectFont=record.Variation?new FontVariation(record.ResourcePath,_projectFace):CreateFace(record.BasePath,native,Metrics);
        _projectResource=record.Variation?new FontVariation(record.ResourcePath,_projectFace):_projectFace;
        return (_projectFont,_projectResource);
    }
    public Font GetEngineDefaultFont()=>_engineDefaultFont??=SceneFont(PackBuiltInFonts.DefaultAsset,null);

    public void EnableSystemFontResolution()
    {
        _systemResolver=ResolveSystem;
        SystemFont.ResolveBackend=_systemResolver;
        SystemFont.ExplicitCharacterBackend=ResolveExplicitCharacters;
        FontVariation.MeasureBackend=MeasureVariation;
    }
    private Font BoundFont(string key,string path,nint font,bool projectDefault)
    {
        if(key==_project?.Asset)
        {
            if(path==_project.ResourcePath)return projectDefault?_projectFont!:_projectResource!;
            if(path==_project.BasePath)return _projectFace!;
        }
        if(_faces.TryGetValue((key,path),out var face))return face;
        face=CreateFace(path,font,size=>
        {
            if(size is <6 or >128)throw new ArgumentOutOfRangeException(nameof(size));
            Size(font,size);FontNative.s2_font_metrics(font,out int asc,out int desc);
            return (asc,desc);
        });
        _faces.Add((key,path),face);return face;
    }
    public float RasterScale {get;set;}=1;
    private readonly Dictionary<Control,LabelState> _labels=[];
    private sealed class LabelState(LabelRecord record,nint font,Func<string> content,Func<int> wrap,Func<int> horizontal,Func<int> vertical, Func<int> inset)
    {
        public LabelRecord Record=record;
        public Func<string> Content=content;
        public Func<int> Wrap=wrap,Horizontal=horizontal,Vertical=vertical,Inset=inset;
        public nint Font=font,Texture;
        public (string Text,int Width,int Height,int Wrap,int Horizontal,int Vertical,bool Clip,TextServer.OverrunBehavior Overrun,int MaxLines)? Layout;
        public List<string> Lines=[];
        public int[] Widths=[];
        public int Ascender,Descender,RasterSize;
    }
    public void Bind(Label label,LabelRecord record)
    {
        label.Text=record.Text;label.AutowrapMode=(TextServer.AutowrapMode)record.Wrap;
        label.HorizontalAlignment=(HorizontalAlignment)record.Horizontal;
        label.VerticalAlignment=(VerticalAlignment)record.Vertical;
        if(record.Overrun is <0 or >6)throw new InvalidDataException("invalid Label overrun behavior");
        label.ClipText=record.ClipText;label.TextOverrunBehavior=(TextServer.OverrunBehavior)record.Overrun;label.MaxLinesVisible=record.MaxLines;
        BindText(label,record,()=>label.Text,()=>(int)label.AutowrapMode,()=>(int)label.HorizontalAlignment,()=>(int)label.VerticalAlignment,()=>0);
        if(record.Settings is {} styled)label.LabelSettings=new LabelSettings
        {
            Font=styled.Font is {} key?SceneFont(key,styled.Path,styled.Size):null,FontSize=styled.Size,LineSpacing=styled.Spacing,
            FontColor=SceneBinder.SceneColor(styled.Color),OutlineSize=styled.Outline,OutlineColor=SceneBinder.SceneColor(styled.OutlineColor),
            ShadowSize=styled.Shadow,ShadowOffset=new(styled.ShadowX,styled.ShadowY),ShadowColor=SceneBinder.SceneColor(styled.ShadowColor)
        };
        if(record.FontFit is {} fit)
        {
            label.MinimumFontSize=fit.Minimum;label.MaximumFontSize=fit.Maximum;label.ResizeFontToFit=fit.Enabled;
        }
        ConfigureLabel(label);
    }
    public Font SceneFont(string key,string? path,int size=16)=>BoundFont(key,path??"",OpenFont(key,size),false);
    public void BindRichCaption(RichTextLabel rich,LabelRecord record)
    {
        rich.CaptionFont=SceneFont(record.Font,record.ResourcePath,record.Size);
        rich.CaptionFontSize=record.Size;
        if(rich.FindThemeColor("default_color") is null)rich.AddThemeColorOverride("default_color",SceneBinder.SceneColor(record.Color));
    }
    public void BindDirectCaption(Control control,LabelRecord record)=>
        control.CaptionFont=BoundFont(record.Font,record.ResourcePath??"",OpenFont(record.Font,record.Size),record.ProjectDefault);
    public void BindCaption(Control control,LabelRecord record)
    {
        switch(control)
        {
            case LineEdit:BindDirectCaption(control,record);break;
            case Button b:BindText(b,record,()=>b.Text,()=>0,()=>(int)b.Alignment,()=>1,()=>b is CheckBox?21:3);break;
            case ProgressBar:BindDirectCaption(control,record);break;
        }
    }
    private void BindText(Control control,LabelRecord record,Func<string> content,Func<int> wrap,Func<int> horizontal,Func<int> vertical,Func<int> inset)
    {
        if(record.Size is <6 or >128 || record.Color.Length!=4||record.Color.Any(c=>!float.IsFinite(c)) ||
           record.Spacing is <0 or >64 || record.Wrap is <0 or >3 ||
           record.Horizontal is <0 or >2||record.Vertical is <0 or >2)
            throw new InvalidDataException("invalid Label settings");
        var font=OpenFont(record.Font,record.Size);
        control.CaptionFont=BoundFont(record.Font,record.ResourcePath??"",font,record.ProjectDefault);
        _labels.Add(control,new(record,font,content,wrap,horizontal,vertical,inset));
    }
    private nint OpenFont(string key,int size)
    {
        if(key.Length is not (68 or 70) || key[64..] is not (".ttf" or ".otf" or ".woff2") ||
           key[..64].Any(c=>!char.IsAsciiHexDigitLower(c)))
            throw new InvalidDataException("invalid font key");
        if(!_fonts.TryGetValue(key,out nint font))
        {
            string entry="fonts/"+key;
            if(files.FindSlice(entry) is {} region)
                font=FontNative.s2_font_open_slice(region.Path,region.Offset,region.Length,size,0,int.MaxValue,out _);
            else if(key==PackBuiltInFonts.DefaultAsset&&!files.Exists(entry))
                font=OpenFontReader(typeof(TextHost).Assembly.GetManifestResourceStream("NetDot2D.Fonts.OpenSans_SemiBold.woff2")
                    ??throw new InvalidDataException("missing bundled Open Sans default font"),size);
            else if(files.IsArchive)
                font=OpenFontReader(files.Open(entry),size);
            else font=FontNative.s2_font_open_file(files.PhysicalPath(entry),size,0,int.MaxValue,out _);
            if(font==0)throw new InvalidDataException($"font could not be loaded: {key}");
            _fonts.Add(key,font);
        }
        return font;
    }
    private nint OpenFontReader(Stream stream,int size)
    {
        var reader=new NativeReadStream(stream);
        try
        {
            nint font=FontNative.s2_font_open_reader(NativeReadStream.Callback,reader.Context,reader.Length,size,0,int.MaxValue,out _);
            if(font!=0)_fontReaders.Add(reader);
            else reader.Dispose();
            return font;
        }
        catch(EntryPointNotFoundException error)
        {
            reader.Dispose();
            throw new NotSupportedException("Embedded fonts need a NetDot2D native bridge with font stream support.",error);
        }
        catch {reader.Dispose();throw;}
    }
    public void Prepare()
    {
        // Keep off-tree instances, but release departed scenes' text surfaces.
        foreach(var l in _labels.Keys)
        {
            if(l.IsFreed){var t=_labels[l].Texture;if(t!=0)assets.ReleaseTexture(t);_labels.Remove(l);}
            else if(l.IsInsideTree()&&l.IsVisibleInTree())
            {
                if(l is Label label&&HasStyledLabelFont(label)||l is Button {HasThemeCaption:true})ReleaseLabelTexture(_labels[l]);
                else EnsureTexture(l);
            }
        }
        foreach(var l in _styled.Keys)if(l.IsFreed)_styled.Remove(l);
    }
    private void ReleaseLabelTexture(LabelState state)
    {
        if(state.Texture==0)return;
        assets.ReleaseTexture(state.Texture);state.Texture=0;state.RasterSize=0;
    }
    public (nint Handle,float[]? Tint) Get(Control l)=>_labels.TryGetValue(l,out var s)?(s.Texture,s.Record.Color):default;
    private static void Size(nint font,int height)
    {
        if(FontNative.s2_font_size(font,height)==0)throw new InvalidDataException($"invalid font pixel size: {height}");
    }
    private void EnsureLayout(Control l,LabelState state)
    {
        var label=l as Label;
        var layout=(Text:state.Content(),Width:(int)MathF.Ceiling(l.Size.X),Height:(int)MathF.Ceiling(l.Size.Y),
            Wrap:state.Wrap(),Horizontal:state.Horizontal(),Vertical:state.Vertical(),Clip:label?.ClipText??false,
            Overrun:label?.TextOverrunBehavior??default,MaxLines:label?.MaxLinesVisible??-1);
        var native=l.CaptionFont is {} caption?GetNativeFace(caption):state.Font;
        if(state.Layout==layout&&state.Font==native)return;
        state.Font=native;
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
        if(state.Texture!=0){assets.ReleaseTexture(state.Texture);state.Texture=0;}
        int count=state.Lines.Count;
        int lineHeight=state.Ascender+state.Descender;
        int step=lineHeight+state.Record.Spacing;
        if(l is Label label)count=DisplayCount(label,count,lineHeight,step);
        if(width>0&&height>0&&layout.Text.Length>0&&count>0)
        {
            List<string> lines=state.Lines;
            var widths=state.Widths;
            if(l is Label display&&layout.Overrun!=TextServer.OverrunBehavior.NoTrimming)
            {
                Size(state.Font,point);
                lines=DisplayLines(display,state.Lines,count,state.Font);
                widths=lines.Select(line=>(Measure(state.Font,line)+63)/64).ToArray();
            }
            int total=step*count-state.Record.Spacing;
            int spare=Math.Max(0,layout.Height-total);
            int y=state.Ascender+(layout.Vertical==1?spare/2:layout.Vertical==2?spare:0);
            Size(state.Font,raster);
            byte[] rgba=new byte[4*width*height];int missing=0;
            fixed(byte* pixels=rgba)
            for(int i=0;i<count;i++)
            {
                int inset=state.Inset();
                int right=l is CheckButton?30:inset;
                int gap=Math.Max(0,layout.Width-widths[i]-inset-right);
                int x=inset+(layout.Horizontal==1?gap/2:layout.Horizontal==2?gap:0);
                byte[] text=Encoding.UTF8.GetBytes(lines[i]);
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
    private static int Measure(nint font,string text,int strength=0)
    {
        byte[] bytes=Encoding.UTF8.GetBytes(text);
        if(strength!=0)return MeasureFit(font,bytes,-1,strength);
        fixed(byte* b=bytes)return FontNative.s2_font_measure(font,b,bytes.Length);
    }
    private static List<string> Wrap(string text,int width,int mode,nint font,int strength=0)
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
                    if(Measure(font,line[starts[start]..Cut(mid)],strength)<=width*64)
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
    private Font? ResolveExplicitCharacters(SystemFont font)=>BuildSystemFont(font,explicitOnly:true);
    public void Dispose()
    {
        if(_disposed)return;
        _disposed=true;
        ClearRuns();
        foreach(var s in _labels.Values)if(s.Texture!=0)assets.ReleaseTexture(s.Texture);
        if(SystemFont.ResolveBackend==_systemResolver)SystemFont.ResolveBackend=null;
        if(SystemFont.ExplicitCharacterBackend==ResolveExplicitCharacters)SystemFont.ExplicitCharacterBackend=null;
        if(FontVariation.MeasureBackend==MeasureVariation)FontVariation.MeasureBackend=null;
        foreach(var (raw,wrapped) in _systemFallbackWrappers)
            if(raw!=wrapped)FontNative.s2_font_close(wrapped);
        for(int i=_systemHandles.Count-1;i>=0;i--)FontNative.s2_font_close(_systemHandles[i]);
        foreach(nint f in _fonts.Values)FontNative.s2_font_close(f);
        foreach(var reader in _fontReaders)reader.Dispose();
        _fontReaders.Clear();
    }
}
#endif
