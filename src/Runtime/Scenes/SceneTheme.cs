using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    internal static Color SceneColor(float[] v)=>v.Length==4&&v.All(float.IsFinite)
        ?new(v[0],v[1],v[2],v[3]):throw new InvalidDataException("invalid scene color");
    private Theme BindTheme(ThemeRecord r)
    {
        var theme=new Theme {DefaultFontSize=r.DefaultSize};
#if NETDOT2D_TEXT
        if(r.DefaultFont is {} key)theme.DefaultFont=_text!.SceneFont(key,r.FontPath);
#endif
        if(r.Variations is {} variations)
            foreach(var variation in variations)theme.SetTypeVariation(variation.Name,variation.Base);
        foreach(var item in r.Items)BindThemeItem(null,theme,item);
        return theme;
    }
    private void BindThemeItem(Control? c,Theme? t,ThemeItem item)
    {
        var n=item.Name;var type=item.Type;
        switch(item.Kind)
        {
            case "color" when item.Color is {} rgba:
                if(c is null)t!.SetColor(n,type,SceneColor(rgba));else c.AddThemeColorOverride(n,SceneColor(rgba));break;
            case "size":
                if(c is null)t!.SetFontSize(n,type,item.Number);else c.AddThemeFontSizeOverride(n,item.Number);break;
            case "constant":
                if(c is null)t!.SetConstant(n,type,item.Number);else c.AddThemeConstantOverride(n,item.Number);break;
            case "style" when item.Style is {} style:
                if(c is null)t!.SetStylebox(n,type,SceneStyle(style));else c.AddThemeStyleboxOverride(n,SceneStyle(style));break;
            case "icon" when _assets.Load(item.Asset) is {} icon:
                if(c is null)t!.SetIcon(n,type,icon);else c.AddThemeIconOverride(n,icon);break;
#if NETDOT2D_TEXT
            case "font" when item.Asset is {} key:
                var font=_text!.SceneFont(key,item.Path);
                if(c is null)t!.SetFont(n,type,font);else c.AddThemeFontOverride(n,font);break;
#else
            case "font":break;
#endif
            default:throw new InvalidDataException("invalid theme item "+item.Kind);
        }
    }
    private StyleBox SceneStyle(StyleRecord r)
    {
        StyleBox result=r switch
        {
            {Kind:"empty"}=>new StyleBoxEmpty(),
            {Kind:"flat",Color:{} bg,Border:{} border,Widths:[var bl,var bt,var br,var bb],
                Corners:[var tl,var tr,var brc,var blc],Expand:[var el,var et,var er,var eb]}=>new StyleBoxFlat
            {
                BgColor=SceneColor(bg),BorderColor=SceneColor(border),DrawCenter=r.Center,
                AntiAliasing=r.AntiAliasing,AntiAliasingSize=r.AntiAliasingSize,CornerDetail=r.CornerDetail,
                ShadowSize=r.ShadowSize,ShadowColor=r.ShadowColor is {} shadow?SceneColor(shadow):new Color(0,0,0,.6f),
                ShadowOffset=r.ShadowOffset is [var sx,var sy]?new(sx,sy):default,
                BorderWidthLeft=bl,BorderWidthTop=bt,BorderWidthRight=br,BorderWidthBottom=bb,
                CornerRadiusTopLeft=tl,CornerRadiusTopRight=tr,CornerRadiusBottomRight=brc,CornerRadiusBottomLeft=blc,
                ExpandMarginLeft=el,ExpandMarginTop=et,ExpandMarginRight=er,ExpandMarginBottom=eb
            },
            {Kind:"texture",Color:{} tint,Expand:[var el,var et,var er,var eb],Region:[var x,var y,var w,var h],
                TextureMargins:[var ml,var mt,var mr,var mb]}=>new StyleBoxTexture
            {
                Texture=_assets.Load(r.Texture),RegionRect=new(x,y,w,h),ModulateColor=SceneColor(tint),DrawCenter=r.Center,
                TextureMarginLeft=ml,TextureMarginTop=mt,TextureMarginRight=mr,TextureMarginBottom=mb,
                ExpandMarginLeft=el,ExpandMarginTop=et,ExpandMarginRight=er,ExpandMarginBottom=eb,
                AxisStretchHorizontal=(StyleBoxTexture.AxisStretchMode)r.H,AxisStretchVertical=(StyleBoxTexture.AxisStretchMode)r.V
            },
            _=>throw new InvalidDataException("invalid scene stylebox")
        };
        if(r.Margins.Length!=4)throw new InvalidDataException("invalid stylebox margins");
        for(int i=0;i<4;i++)result.SetContentMargin((Side)i,r.Margins[i]);
        return result;
    }
}

internal static partial class SceneConnections
{
    public static void Connect(BaseButton source,Node target,string method)
    {
        bool connected=false;
        ConnectPacked(source,target,method,ref connected);
        if(!connected)throw new InvalidDataException("unknown authored pressed handler "+method);
    }
    static partial void ConnectPacked(BaseButton source,Node dest,string method,ref bool connected);
}
