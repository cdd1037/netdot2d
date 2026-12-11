namespace Godot;

// Keep trial layout, final drawing, and the reported font size on the same metrics.
internal readonly record struct TextFit(bool Enabled,int Minimum=10,int Maximum=60)
{
    public int Lower=>Math.Clamp(Minimum,6,128);

    public T Select<T>(int baseSize,Func<int,T> layout,Func<T,bool> fits) where T:class
    {
        if(!Enabled)return layout(baseSize);
        int lo=Lower,hi=Math.Clamp(Maximum,6,128);
        T? best=null;
        T? minimum=null;
        while(lo<=hi)
        {
            int size=lo+(hi-lo)/2;
            var trial=layout(size);
            if(size==Lower)minimum=trial;
            if(fits(trial)){best=trial;lo=size+1;}
            else hi=size-1;
        }
        return best??minimum??layout(Lower);
    }

    public static (Vector2 Offset,Vector2 Insets) InsetsOf(Control owner)=>
        owner.FindStyleBox("normal") is {} box?(box.GetOffset(),box.GetMinimumSize()):default;
}
