namespace Godot;
public class Control:Node
{
    public enum FocusModeEnum { None,Click,All }
    public float[] Anchors {get;set;}=[0,0,0,0];
    public float[] Offsets {get;set;}=[0,0,0,0];
    public Vector2 Minimum {get;set;}
    public int HorizontalFlags {get;set;}=1;
    public int VerticalFlags {get;set;}=1;
    public float Stretch {get;set;}=1;
    public Vector2 Position {get;set;}
    public Vector2 Size {get;set;}
    public Vector2 GlobalPosition=>Parent is Control c?c.GlobalPosition+Position:Position;
    public FocusModeEnum FocusMode{get;set;}
    public bool HasFocus()=>UiFocus?.Focused==this;
    public void GrabFocus()=>UiFocus?.Set(this);
    public event Action? FocusEntered;
    public event Action? FocusExited;
    public void _Focus(bool entered){if(entered)FocusEntered?.Invoke();else FocusExited?.Invoke();}
    internal UiFocus? UiFocus {get;set;}
    public bool HasPoint(float x,float y)
    {
        var p=GlobalPosition;
        return x>=p.X&&y>=p.Y&&x<p.X+Size.X&&y<p.Y+Size.Y;
    }
}
public class Button:Control
{
    public event Action? Pressed;
    public void EmitPressed()=>Pressed?.Invoke();
}
public abstract class BoxContainer(bool vertical):Control
{
    public bool Vertical {get;}=vertical;
    public int Separation {get;set;}=4;
}
public class HBoxContainer():BoxContainer(false);
public class VBoxContainer():BoxContainer(true);

public sealed class UiFocus(IReadOnlyList<Control> controls)
{
    public Control? Focused {get;private set;}
    public void Attach(){foreach(var c in controls)c.UiFocus=this;}
    public void Retain(Control? c){if(c is not null&&controls.Contains(c))Focused=c;}
    public void Set(Control c)
    {
        if(c.FocusMode==Control.FocusModeEnum.None||c==Focused)return;
        var old=Focused;Focused=c;old?._Focus(false);c._Focus(true);
    }
    public void Tab(bool reverse)
    {
        var candidates=controls.Where(c=>c.FocusMode==Control.FocusModeEnum.All).ToArray();
        if(candidates.Length==0)return;
        int i=Array.IndexOf(candidates,Focused);
        Set(candidates[i<0?(reverse?candidates.Length-1:0):
            (i+(reverse?-1:1)+candidates.Length)%candidates.Length]);
    }
}

public static class Layout2D
{
    public static void Arrange(Node root,Vector2 viewport)=>Walk(root,viewport,false);
    private static void Walk(Node node,Vector2 space,bool boxManaged)
    {
        if(node is Control c)
        {
            if(!boxManaged)
            {
                var a=c.Anchors;var o=c.Offsets;var min=Measure(c);
                var left=a[0]*space.X+o[0];var top=a[1]*space.Y+o[1];
                c.Position=new(left,top);
                c.Size=new(Math.Max(min.X,a[2]*space.X+o[2]-left),Math.Max(min.Y,a[3]*space.Y+o[3]-top));
            }
            space=c.Size;
            if(node is BoxContainer box){Sort(box);return;}
        }
        foreach(var child in node.Children)Walk(child,space,false);
    }
    private static Vector2 Measure(Control node)
    {
        if(node is not BoxContainer box)return node.Minimum;
        float main=0,cross=0;int count=0;
        foreach(var child in box.Children.OfType<Control>())
        {
            var min=Measure(child);main+=Axis(min,box.Vertical);
            cross=Math.Max(cross,Axis(min,!box.Vertical));count++;
        }
        if(count>1) main+=(count-1)*box.Separation;
        var v=Point(main,cross,box.Vertical);
        return new(Math.Max(v.X,box.Minimum.X),Math.Max(v.Y,box.Minimum.Y));
    }
    private static float Axis(Vector2 v,bool vertical)=>vertical?v.Y:v.X;
    private static Vector2 Point(float main,float cross,bool vertical)=>vertical?new(cross,main):new(main,cross);
    private static int Flags(Control c,bool vertical)=>vertical?c.VerticalFlags:c.HorizontalFlags;

    private static void Sort(BoxContainer b)
    {
        var children=b.Children.OfType<Control>().ToArray();
        int count=children.Length;
        if(count==0)return;
        var minima=children.Select(Measure).ToArray();
        var lengths=minima.Select(v=>Axis(v,b.Vertical)).ToArray();
        var expandable=children.Select(c=>(Flags(c,b.Vertical)&2)!=0 && c.Stretch>0).ToArray();
        float span=Axis(b.Size,b.Vertical)-b.Separation*(count-1);
        float available=Math.Max(span,lengths.Sum());
        // Pool flexible space; remove children whose share would violate their minimum.
        while(true)
        {
            float pool=available,weight=0;
            for(int i=0;i<count;i++){if(expandable[i])weight+=children[i].Stretch;else pool-=lengths[i];}
            if(weight<=0)break;
            bool retry=false;
            for(int i=0;i<count;i++)
                if(expandable[i]&&pool*children[i].Stretch/weight<lengths[i])
                {expandable[i]=false;retry=true;}
            if(retry)continue;
            float remainder=0;
            for(int i=0;i<count;i++)if(expandable[i])
            {
                float raw=pool*children[i].Stretch/weight+remainder;
                lengths[i]=MathF.Floor(raw+0.0001f);remainder=raw-lengths[i];
            }
            break;
        }
        float cursor=0;
        for(int i=0;i<count;i++)
        {
            var c=children[i];var m=minima[i];
            float cross=MathF.Floor(Axis(b.Size,!b.Vertical));
            var mainFit=Fit(lengths[i],Axis(m,b.Vertical),Flags(c,b.Vertical));
            var crossFit=Fit(cross,Axis(m,!b.Vertical),Flags(c,!b.Vertical));
            c.Position=Point(cursor+mainFit.Offset,crossFit.Offset,b.Vertical);
            c.Size=Point(mainFit.Size,crossFit.Size,b.Vertical);
            Walk(c,c.Size,true);
            cursor+=lengths[i]+b.Separation;
        }
        foreach(var child in b.Children)if(child is not Control)Walk(child,b.Size,false);
    }
    private static (float Offset,float Size) Fit(float room,float min,int flags)=>(flags&1)!=0?(0,Math.Max(room,min)):
        (flags&8)!=0?(room-min,min):(flags&4)!=0?(MathF.Floor((room-min)/2),min):(0,min);
}
