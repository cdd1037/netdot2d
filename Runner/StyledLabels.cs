#if SLIM2D_TEXT
using Godot;

namespace Slim2D.Runner;

internal sealed unsafe partial class TextHost
{
    private readonly Dictionary<Label,StyledLayout> _styled=[];
    private sealed record StyledLayout(string Text,Font Font,int Size,int Width,TextServer.AutowrapMode Wrap,
        List<string> Lines,int[] Widths);
    private readonly record struct LabelLook(Font Font,int FontSize,float LineSpacing,Color FontColor,int OutlineSize,
        Color OutlineColor,int ShadowSize,Vector2 ShadowOffset,Color ShadowColor);
    private static LabelLook Look(Label label)
    {
        if(label.LabelSettings is {} s)return new(s.Font??label.GetThemeFont("font"),s.FontSize,s.LineSpacing,s.FontColor,
            s.OutlineSize,s.OutlineColor,s.ShadowSize,s.ShadowOffset,s.ShadowColor);
        return new(label.GetThemeFont("font"),label.GetThemeFontSize("font_size"),label.FindThemeConstant("line_spacing")??3,
            label.GetThemeColor("font_color"),label.GetThemeConstant("outline_size"),
            label.FindThemeColor("font_outline_color")??Colors.Transparent,0,Vector2.One,
            label.FindThemeColor("font_shadow_color")??Colors.Transparent);
    }
    public void BindDynamic(Label label)
    {
        if(_project is not {} font||_labels.ContainsKey(label))return;
        BindText(label,new(label.Text,font.Asset,16,3,0,0,0,[1,1,1,1],font.ResourcePath,true),
            ()=>label.Text,()=>(int)label.AutowrapMode,()=>(int)label.HorizontalAlignment,()=>(int)label.VerticalAlignment,()=>0);
        ConfigureLabel(label);
    }
    private void ConfigureLabel(Label label)
    {
        label.LineCount=()=>
        {
            if(label.LabelSettings is not null||label.UsesThemedText)return StyledLines(label,Look(label)).Lines.Count;
            var state=_labels[label];EnsureLayout(label,state);return state.Lines.Count;
        };
        label.TextMinimum=()=>
        {
            if(label.LabelSettings is null&&!label.UsesThemedText)return default;
            var styled=Look(label);var l=StyledLines(label,styled);
            float span=l.Font.GetHeight(l.Size),step=Math.Max(0,span+styled.LineSpacing);
            return new(label.AutowrapMode==TextServer.AutowrapMode.Off?l.Widths.Max():1,
                MathF.Ceiling(span+step*Math.Max(0,l.Lines.Count-1)));
        };
    }
    private StyledLayout StyledLines(Label label,LabelLook styled)
    {
        Font font=styled.Font;
        int width=Math.Max(0,(int)MathF.Ceiling(label.Size.X));
        int size=styled.FontSize;
        if(size is <6 or >128||!float.IsFinite(styled.LineSpacing)||Math.Abs(styled.LineSpacing)>64||
            label.Text.Length>4096||styled.OutlineSize is <0 or >32||styled.ShadowSize is <0 or >32||
            !float.IsFinite(styled.ShadowOffset.X)||!float.IsFinite(styled.ShadowOffset.Y))
            throw new InvalidDataException("styled Label exceeds the text profile");
        if(label.AutowrapMode==TextServer.AutowrapMode.Off)width=0;
        if(_styled.TryGetValue(label,out var cached)&&cached.Font==font&&cached.Text==label.Text&&
            cached.Size==size&&cached.Width==width&&cached.Wrap==label.AutowrapMode)return cached;
        nint face=GetNativeFace(font);Size(face,size);
        var lines=Wrap(label.Text,width,(int)label.AutowrapMode,face);
        var widths=lines.Select(line=>(Measure(face,line)+63)/64).ToArray();
        return _styled[label]=new(label.Text,font,size,width,label.AutowrapMode,lines,widths);
    }
    public void DrawStyled(Label label,Transform2D transform,Action<Rect2,Color,nint> draw)
    {
        var s=Look(label);
        var layout=StyledLines(label,s);
        float height=layout.Font.GetHeight(layout.Size);
        float step=Math.Max(0,height+s.LineSpacing);
        float total=height+step*Math.Max(0,layout.Lines.Count-1);
        float spare=Math.Max(0,label.Size.Y-total);
        float y=layout.Font.GetAscent(layout.Size)+(label.VerticalAlignment switch
        {
            VerticalAlignment.Center=>MathF.Floor(spare/2),
            VerticalAlignment.Bottom=>spare,
            _=>0
        });
        for(int i=0;i<layout.Lines.Count;i++,y+=step)
        {
            string line=layout.Lines[i];if(line.Length==0)continue;
            float gap=Math.Max(0,label.Size.X-layout.Widths[i]);
            float x=label.HorizontalAlignment switch
            {
                HorizontalAlignment.Center=>MathF.Floor(gap/2),
                HorizontalAlignment.Right=>gap,
                _=>0
            };
            var at=new Vector2(x,y);
            Layer(s.ShadowColor,at+s.ShadowOffset,s.ShadowSize);
            if(s.OutlineSize>0)Layer(s.OutlineColor,at,s.OutlineSize);
            Layer(s.FontColor,at,0);
            void Layer(Color tint,Vector2 origin,int outline)
            {
                if(tint.A<=0)return;
                var (texture,box)=GetRun(new(layout.Font,origin,line,HorizontalAlignment.Left,-1,layout.Size,outline),transform);
                if(texture!=0)draw(box,tint,texture);
            }
        }
    }
}
#endif
