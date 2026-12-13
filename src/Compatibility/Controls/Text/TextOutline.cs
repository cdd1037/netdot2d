namespace Godot;

/// <summary>A themed outline and fill drawn with one shared text geometry.</summary>
internal readonly record struct TextOutline(int Size,Color Color)
{
    internal static TextOutline Resolve(Control control,string sizeKey="outline_size",string colorKey="font_outline_color")=>
        new(Math.Clamp(control.GetThemeConstant(sizeKey),0,32),control.FindThemeColor(colorKey)??Colors.Black);

    internal void DrawOutline(Control control,Font font,Vector2 baseline,string text,int point,float width,
        HorizontalAlignment alignment=HorizontalAlignment.Left,bool subpixel=false)
    {
        if(Size<=0||Color.A<=0)return;
        if(subpixel)control.DrawSubpixelStringOutline(font,baseline,text,width,point,Size,Color);
        else control.DrawStringOutline(font,baseline,text,alignment,width,point,Size,Color);
    }

    internal void Draw(Control control,Font font,Vector2 baseline,string text,int point,Color ink,float width=-1,
        HorizontalAlignment alignment=HorizontalAlignment.Left)
    {
        DrawOutline(control,font,baseline,text,point,width,alignment);
        control.DrawString(font,baseline,text,alignment,width,point,ink);
    }
}
