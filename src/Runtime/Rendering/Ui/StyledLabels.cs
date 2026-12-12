#if NETDOT2D_TEXT
using Godot;
using System.Globalization;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class TextHost
{
    private readonly Dictionary<Label,StyledLayout> _styled=[];
    private readonly record struct LayoutKey(string Text,Font Font,nint Face,long FontRevision,int BaseSize,int Width,int Height,
        TextServer.AutowrapMode Wrap,TextFit Fit,float LineSpacing,int MaxLines);
    private sealed record StyledLayout(LayoutKey Key,int Size,int Strength,List<string> Lines,int[] Widths)
    {
        public Font Font=>Key.Font;
        public (float Width,int Count,TextServer.OverrunBehavior Mode)? DrawKey;
        public List<string>? DrawLines;
        public int[]? DrawWidths;
    }
    private readonly record struct LabelLook(Font Font,int FontSize,float LineSpacing,Color FontColor,int OutlineSize,
        Color OutlineColor,int ShadowSize,Vector2 ShadowOffset,Color ShadowColor);
    private static LabelLook Look(Label label)
    {
        if(label.LabelSettings is {} s)return new(s.Font??label.GetThemeFont("font"),s.FontSize,s.LineSpacing,s.FontColor,
            s.OutlineSize,s.OutlineColor,s.ShadowSize,s.ShadowOffset,s.ShadowColor);
        return new(label.GetThemeFont("font"),label.GetThemeFontSize("font_size"),label.FindThemeConstant("line_spacing")??3,
            label.GetThemeColor("font_color"),label.GetThemeConstant("outline_size"),
            label.FindThemeColor("font_outline_color")??Colors.Transparent,
            label.GetThemeConstant("shadow_outline_size"),
            new(label.FindThemeConstant("shadow_offset_x")??1,label.FindThemeConstant("shadow_offset_y")??1),
            label.FindThemeColor("font_shadow_color")??Colors.Transparent);
    }
    public void BindDynamic(Label label)
    {
        if(_labels.ContainsKey(label))return;
        if(_project is not {} font){ConfigureLabel(label);return;}
        BindText(label,new(label.Text,font.Asset,16,3,0,0,0,[1,1,1,1],font.ResourcePath,true),
            ()=>label.Text,()=>(int)label.AutowrapMode,()=>(int)label.HorizontalAlignment,()=>(int)label.VerticalAlignment,()=>0);
        ConfigureLabel(label);
    }
    private void ConfigureLabel(Label label)
    {
        label.RenderedFontSize=()=>HasStyledLabelFont(label)?StyledLines(label,Look(label)).Size:
            label.LabelSettings?.FontSize??label.GetThemeFontSize("font_size");
        label.LineCount=()=>
        {
            if(HasStyledLabelFont(label))return StyledLines(label,Look(label)).Lines.Count;
            if(!_labels.TryGetValue(label,out var state))return 1;
            EnsureLayout(label,state);return state.Lines.Count;
        };
        label.TextMinimum=()=>
        {
            bool wraps=label.AutowrapMode!=TextServer.AutowrapMode.Off;
            bool trims=label.TextOverrunBehavior!=TextServer.OverrunBehavior.NoTrimming;
            bool narrow=wraps||label.ClipText||trims;
            if(label.ResizeFontToFit)
            {
                var font=label.LabelSettings?.Font??label.FindThemeFont();
                float height=font?.GetHeight(label.FontFit.Lower)??label.FontFit.Lower;
                if(wraps&&(label.ClipText||trims))
                {
                    float spacing=label.LabelSettings?.LineSpacing??(label.FindThemeConstant("line_spacing")??3);
                    height=!label.ClipText&&label.MaxLinesVisible>0?Math.Min(height,(height+spacing)*label.MaxLinesVisible):1;
                }
                return new Vector2(1,MathF.Ceiling(height));
            }
            if(!HasStyledLabelFont(label))
            {
                if(!label.ClipText&&!trims)return default;
                if(!_labels.TryGetValue(label,out var state))return default;
                EnsureLayout(label,state);
                int lineHeight=state.Ascender+state.Descender;
                return Minimum(lineHeight,lineHeight+state.Record.Spacing,state.Lines.Count,state.Widths.Max());
            }
            var styled=Look(label);var l=StyledLines(label,styled);
            float span=l.Font.GetHeight(l.Size);
            return Minimum(span,Math.Max(0,span+styled.LineSpacing),l.Lines.Count,l.Widths.Max());
            Vector2 Minimum(float height,float step,int count,int width)
            {
                float minHeight=height+step*Math.Max(0,count-1);
                if(wraps&&(label.ClipText||trims))
                    minHeight=!label.ClipText&&label.MaxLinesVisible>0?Math.Min(minHeight,step*label.MaxLinesVisible):1;
                return new(narrow?1:width,MathF.Ceiling(minHeight));
            }
        };
    }
    public static bool HasStyledLabelFont(Label label)=>label.LabelSettings?.Font is not null||
        (label.ResizeFontToFit||label.LabelSettings is not null||label.NormalStyle is not null||label.UsesThemedText)&&
        label.FindThemeFont() is not null;
    private StyledLayout StyledLines(Label label,LabelLook styled)
    {
        Font font=styled.Font;
        var fit=label.FontFit;
        var insets=label.StyleInsets.Insets;
        var area=label.Size-insets;
        int width=Math.Max(0,(int)(fit.Enabled?area.X:MathF.Ceiling(area.X)));
        int height=fit.Enabled?Math.Max(0,(int)area.Y):0;
        if(styled.FontSize is <6 or >128||!float.IsFinite(styled.LineSpacing)||Math.Abs(styled.LineSpacing)>64||
            label.Text.Length>4096||styled.OutlineSize is <0 or >32||styled.ShadowSize is <0 or >32||
            !float.IsFinite(styled.ShadowOffset.X)||!float.IsFinite(styled.ShadowOffset.Y))
            throw new InvalidDataException("styled Label exceeds the text profile");
        if(!fit.Enabled&&label.AutowrapMode==TextServer.AutowrapMode.Off)width=0;
        nint face=GetNativeFace(font);
        var key=new LayoutKey(label.Text,font,face,Godot.Theme.VisualRevision,styled.FontSize,width,height,label.AutowrapMode,
            fit,styled.LineSpacing,fit.Enabled?label.MaxLinesVisible:-1);
        if(_styled.TryGetValue(label,out var cached)&&cached.Key==key)return cached;

        StyledLayout AtSize(int size)
        {
            int strength=FontStrength(font,size);
            Size(face,size);
            var lines=Wrap(key.Text,width,(int)key.Wrap,face,strength);
            var widths=lines.Select(line=>LabelWidth(face,line,strength)).ToArray();
            return new(key,size,strength,lines,widths);
        }
        bool Fits(StyledLayout trial)
        {
            if(key.Wrap==TextServer.AutowrapMode.Off&&trial.Widths.Max()>width)return false;
            int count=key.MaxLines<0?trial.Lines.Count:Math.Min(key.MaxLines,trial.Lines.Count);
            float lineHeight=font.GetHeight(trial.Size);
            return count==0||lineHeight+Math.Max(0,lineHeight+styled.LineSpacing)*(count-1)<=height;
        }
        return _styled[label]=width>0&&height>0?fit.Select(styled.FontSize,AtSize,Fits):AtSize(styled.FontSize);
    }
    private static int LabelWidth(nint face,string text,int strength)=>
        (Measure(face,text,strength)+(strength==0?63:32))/64;
    public void DrawStyled(Label label,Transform2D transform,Action<Rect2,Color,nint> draw)
    {
        var s=Look(label);
        var layout=StyledLines(label,s);
        float height=layout.Font.GetHeight(layout.Size);
        float step=Math.Max(0,height+s.LineSpacing);
        var (offset,insets)=label.StyleInsets;
        var area=label.Size-insets;
        int count=DisplayCount(label,layout.Lines.Count,height,step,area.Y);
        if(count==0)return;
        List<string> lines=layout.Lines;
        int[] widths=layout.Widths;
        if(label.TextOverrunBehavior!=TextServer.OverrunBehavior.NoTrimming)
        {
            var key=(area.X,count,label.TextOverrunBehavior);
            if(layout.DrawKey!=key)
            {
                nint face=GetNativeFace(layout.Font);Size(face,layout.Size);
                layout.DrawLines=DisplayLines(label,layout.Lines,count,face,layout.Strength,area.X);
                layout.DrawWidths=layout.DrawLines.Select(line=>LabelWidth(face,line,layout.Strength)).ToArray();
                layout.DrawKey=key;
            }
            lines=layout.DrawLines!;widths=layout.DrawWidths!;
        }
        float total=height+step*Math.Max(0,count-1);
        float spare=Math.Max(0,area.Y-total);
        float y=layout.Font.GetAscent(layout.Size)+(label.VerticalAlignment switch
        {
            VerticalAlignment.Center=>MathF.Floor(spare/2),
            VerticalAlignment.Bottom=>spare,
            _=>0
        });
        for(int i=0;i<count;i++,y+=step)
        {
            string line=lines[i];if(line.Length==0)continue;
            float gap=Math.Max(0,area.X-widths[i]);
            float x=label.HorizontalAlignment switch
            {
                HorizontalAlignment.Center=>MathF.Floor(gap/2),
                HorizontalAlignment.Right=>gap,
                _=>0
            };
            var at=offset+new Vector2(x,y);
            if(s.ShadowSize>0)Layer(s.ShadowColor,at+s.ShadowOffset,s.ShadowSize);
            Layer(s.ShadowColor,at+s.ShadowOffset,0);
            if(label.LabelSettings is {} settings)
                foreach(var shadow in settings.StackedShadows.Reverse())Layer(shadow.Color,at+shadow.Offset,0);
            if(s.OutlineSize>0)Layer(s.OutlineColor,at,s.OutlineSize);
            Layer(s.FontColor,at,0);
            void Layer(Color tint,Vector2 origin,int outline)
            {
                if(tint.A<=0)return;
                var (texture,box)=GetRun(new(layout.Font,origin,line,HorizontalAlignment.Left,-1,layout.Size,outline),label.OversampleWithScale?transform:Transform2D.Identity);
                if(texture!=0)draw(box,tint,texture);
            }
        }
    }
    private static int DisplayCount(Label label,int count,float fontHeight,float step,float? areaHeight=null)
    {
        if(label.MaxLinesVisible>=0)count=Math.Min(count,label.MaxLinesVisible);
        if(label.ClipText||label.TextOverrunBehavior!=TextServer.OverrunBehavior.NoTrimming)
        {
            float room=MathF.Ceiling(areaHeight??label.Size.Y)-fontHeight;
            if(room<0)return 0;
            if(step>0)count=Math.Min(count,1+(int)MathF.Floor(room/step));
        }
        return count;
    }
    private static List<string> DisplayLines(Label label,List<string> lines,int count,nint face,int strength=0,float? areaWidth=null)
    {
        bool wrapped=label.AutowrapMode!=TextServer.AutowrapMode.Off;
        int width=(int)MathF.Ceiling(areaWidth??label.Size.X)*64;
        List<string> result=new(count);
        for(int i=0;i<count;i++)
        {
            bool hiddenBelow=wrapped&&i==count-1&&count<lines.Count;
            result.Add(!wrapped||hiddenBelow?FitLine(lines[i],width,label.TextOverrunBehavior,hiddenBelow,face,strength):lines[i]);
        }
        return result;
    }
    private static string FitLine(string text,int width,TextServer.OverrunBehavior behavior,bool hiddenBelow,nint face,int strength)
    {
        if(!hiddenBelow&&Measure(face,text,strength)<=width||text.Length==0)return text;
        if(width<=0)return "";
        bool suffixWanted=behavior>=TextServer.OverrunBehavior.TrimEllipsis;
        bool always=hiddenBelow||behavior>=TextServer.OverrunBehavior.TrimEllipsisForce;
        bool wholeWords=behavior is TextServer.OverrunBehavior.TrimWord or TextServer.OverrunBehavior.TrimWordEllipsis or TextServer.OverrunBehavior.TrimWordEllipsisForce;
        int[] starts=StringInfo.ParseCombiningCharacters(text);
        int Fit(string suffix)
        {
            int low=0,high=starts.Length;
            while(low<high)
            {
                int mid=(low+high+1)/2;
                string head=text[..(mid==starts.Length?text.Length:starts[mid])];
                if(Measure(face,head+suffix,strength)<=width)low=mid;else high=mid-1;
            }
            return low;
        }
        string suffix=suffixWanted&&Measure(face,"…",strength)<=width?"…":"";
        int count=Fit(suffix);
        if(suffix.Length>0&&!always&&count<6){suffix="";count=Fit(suffix);}
        var prefix=text[..(count==starts.Length?text.Length:starts[count])];
        if(wholeWords&&count<starts.Length&&prefix.Length>0)
        {
            int boundary=prefix.Length;
            while(boundary>0&&!char.IsWhiteSpace(prefix[boundary-1]))boundary--;
            if(boundary>0)prefix=prefix[..boundary].TrimEnd();
        }
        return prefix+suffix;
    }

}
#endif
