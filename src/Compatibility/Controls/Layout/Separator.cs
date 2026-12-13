namespace Godot;

public abstract class Separator:Control
{
    protected Separator()=>MouseFilter=MouseFilterEnum.Ignore;
}

public class HSeparator:Separator
{
    internal override Vector2 Intrinsic=>new(3,FindThemeConstant("separation")??4);
    internal override void DrawBuiltIn()
    {
        if(FindStyleBox("separator") is {} box)
        {
            float height=box.GetMinimumSize().Y;
            DrawStyleBox(box,new(0,MathF.Floor((Size.Y-height)*.5f),Size.X,height));
        }
        else DrawRect(new(0,MathF.Floor((Size.Y-1)*.5f),Size.X,1),new(.35f,.35f,.35f,.5f));
    }
}
