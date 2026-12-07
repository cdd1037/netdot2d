namespace Godot;
public class Control:CanvasItem
{
    public Font GetThemeFont(StringName name,StringName themeType=default)
    {
        if(name.Value!="font")throw new NotSupportedException($"Unsupported theme font: {name}");
        return CaptionFont??Tree?.ProjectFont??SceneTree.Active?.ProjectFont??throw new InvalidOperationException("No theme font is bound");
    }
    public Font? CaptionFont {get;set;}
    public string AccessibilityName {get;set;}="";
    public string TooltipText {get;set;}="";
    [Flags] public enum SizeFlags { ShrinkBegin=0,Fill=1,Expand=2,ExpandFill=3,ShrinkCenter=4,ShrinkEnd=8 }
    public SizeFlags SizeFlagsHorizontal {get=>(SizeFlags)HorizontalFlags;set{HorizontalFlags=(int)value;InvalidateLayout();}}
    public SizeFlags SizeFlagsVertical {get=>(SizeFlags)VerticalFlags;set{VerticalFlags=(int)value;InvalidateLayout();}}
    public enum FocusModeEnum { None,Click,All }
    public float[] Anchors {get;set;}=[0,0,0,0];
    public float[] Offsets {get;set;}=[0,0,0,0];
    public static long LayoutRevision {get;private set;}
    internal static void InvalidateLayout()=>LayoutRevision++;
    private Vector2 _minimum;
    public Vector2 Minimum {get=>_minimum;set{if(_minimum!=value){_minimum=value;InvalidateLayout();}}}
    internal virtual Vector2 Intrinsic=>default;
    public Vector2 CustomMinimumSize {get=>Minimum;set=>Minimum=value;}
    private bool _visible=true;
    public bool Visible {get=>_visible;set{if(_visible!=value){_visible=value;InvalidateLayout();}}}
    public void Show()=>Visible=true;
    public void Hide()=>Visible=false;
    public event Action<InputEvent>? GuiInput;
    public virtual void _GuiInput(InputEvent @event){}
    public void ReceiveGuiInput(InputEvent @event)
    {
        GuiInput?.Invoke(@event);
        if(GetViewport() is { } view&&!view.IsInputHandled())_GuiInput(@event);
    }
    public void AcceptEvent()=>GetViewport()?.SetInputAsHandled();
    public enum MouseFilterEnum { Stop,Pass,Ignore }
    private MouseFilterEnum _mouseFilter=MouseFilterEnum.Stop;
    public MouseFilterEnum MouseFilter {get=>_mouseFilter;set{if(_mouseFilter!=value){_mouseFilter=value;InvalidateLayout();}}}
    private bool _hovered;
    public event Action? MouseEntered,MouseExited;
    public bool IsHovered()=>_hovered;
    public void NotifyMouseOver(bool hovered)
    {
        if(_hovered==hovered)return;
        _hovered=hovered;
        if(IsFreed)return;
        if(hovered)MouseEntered?.Invoke();else MouseExited?.Invoke();
    }
    public bool IsVisibleInTree()=>Visible&&(Parent is not Control c||c.IsVisibleInTree());
    public int HorizontalFlags {get;set;}=1;
    public int VerticalFlags {get;set;}=1;
    public float Stretch {get;set;}=1;
    private Vector2 _position,_size;
    private Vector2 AnchorSpace=>Parent is Control c?c.Size:Tree?.ViewportSize??default;
    public Vector2 Position
    {
        get=>_position;
        set
        {
            if(_position==value)return;
            var space=AnchorSpace;var end=value+_size;
            Offsets=[value.X-Anchors[0]*space.X,value.Y-Anchors[1]*space.Y,
                end.X-Anchors[2]*space.X,end.Y-Anchors[3]*space.Y];
            SetLayoutPosition(value);InvalidateLayout();
        }
    }
    public Vector2 Size
    {
        get=>_size;
        set
        {
            if(_size==value)return;
            var space=AnchorSpace;var end=_position+value;
            Offsets=[Offsets[0],Offsets[1],end.X-Anchors[2]*space.X,end.Y-Anchors[3]*space.Y];
            SetLayoutSize(value);InvalidateLayout();
        }
    }
    internal void SetLayoutPosition(Vector2 value)=>_position=value;
    internal void SetLayoutSize(Vector2 value){if(_size==value)return;_size=value;QueueRedraw();Resized?.Invoke();}
    public event Action? Resized;
    public enum GrowDirection { Begin,End,Both }
    public GrowDirection GrowHorizontal {get;set;}=GrowDirection.End;
    public GrowDirection GrowVertical {get;set;}=GrowDirection.End;
    public Vector2 GlobalPosition=>Parent is Control c?c.GlobalPosition+Position:Position;
    public FocusModeEnum FocusMode{get;set;}
    public bool HasFocus()=>UiFocus?.Focused==this;
    public void GrabFocus()=>UiFocus?.Set(this);
    public event Action? FocusEntered;
    public event Action? FocusExited;
    public void _Focus(bool entered){if(entered)FocusEntered?.Invoke();else FocusExited?.Invoke();}
    internal UiFocus? UiFocus {get;set;}
    public bool ClipContents {get;set;}
    public bool MouseForcePassScrollEvents {get;set;}=true;
    public Rect2 GetGlobalRect()=>new(GlobalPosition,Size);
    public UiRect Bounds=>new(GlobalPosition.X,GlobalPosition.Y,Size.X,Size.Y);
    public UiRect? AncestorClip()
    {
        UiRect? clip=null;
        for(var p=Parent as Control;p is not null;p=p.Parent as Control)if(p.ClipContents)
        {
            UiRect rect=p is ScrollContainer scroll?scroll.ViewRect:p.Bounds;
            clip=clip?.Intersect(rect)??rect;
        }
        return clip;
    }
    public bool HasVisiblePoint(float x,float y)=>HasPoint(x,y)&&(AncestorClip()?.Contains(x,y)??true);
    public bool HasPoint(float x,float y)
    {
        var p=GlobalPosition;
        return x>=p.X&&y>=p.Y&&x<p.X+Size.X&&y<p.Y+Size.Y;
    }
}
public class Button:BaseButton
{
    public string Text {get;set;}="";
    public HorizontalAlignment Alignment {get;set;}=HorizontalAlignment.Center;
    public bool Flat {get;set;}
    private Texture2D? _icon;
    private bool _expandIcon;
    private Dictionary<string,StyleBox>? _styles;
    private Dictionary<string,Color>? _colors;
    private Dictionary<string,int>? _constants;
    public Texture2D? Icon {get=>_icon;set{if(_icon!=value){_icon=value;InvalidateLayout();}}}
    public bool ExpandIcon {get=>_expandIcon;set{if(_expandIcon!=value){_expandIcon=value;InvalidateLayout();}}}
    public HorizontalAlignment IconAlignment {get;set;}
    public void AddThemeStyleboxOverride(StringName name,StyleBox stylebox)
    {
        ArgumentNullException.ThrowIfNull(stylebox);
        (_styles??=new(StringComparer.Ordinal))[name.Value]=stylebox;InvalidateLayout();
    }
    public void RemoveThemeStyleboxOverride(StringName name)
    {if(_styles?.Remove(name.Value)==true)InvalidateLayout();}
    public void AddThemeConstantOverride(StringName name,int value)
    {(_constants??=new(StringComparer.Ordinal))[name.Value]=value;InvalidateLayout();}
    public void RemoveThemeConstantOverride(StringName name)
    {if(_constants?.Remove(name.Value)==true)InvalidateLayout();}
    public void AddThemeColorOverride(StringName name,Color value)=>(_colors??=new(StringComparer.Ordinal))[name.Value]=value;
    public void RemoveThemeColorOverride(StringName name)=>_colors?.Remove(name.Value);
    public StyleBox? StyleOverride(string state)=>_styles?.GetValueOrDefault(state);
    public Vector2 FitIcon(Vector2 available)
    {
        if(_icon is not {} texture)return default;
        var raw=texture.GetSize();
        if(raw.X<=0||raw.Y<=0)return default;
        float fit=_expandIcon?MathF.Min(available.X/raw.X,available.Y/raw.Y):1;
        int maxWidth=_constants?.GetValueOrDefault("icon_max_width")??0;
        if(maxWidth>0)fit=MathF.Min(fit,maxWidth/raw.X);
        return new(MathF.Round(raw.X*fit,MidpointRounding.AwayFromZero),MathF.Round(raw.Y*fit,MidpointRounding.AwayFromZero));
    }
    public Color IconTint(string state)
    {
        if(_colors?.TryGetValue("icon_"+state+"_color",out var color)==true)return color;
        return state=="disabled"?new Color(1,1,1,.4f):Colors.White;
    }
    internal override Vector2 Intrinsic
    {
        get
        {
            var margins=Vector2.Zero;
            if(_styles is not null)
                foreach(var (name,style) in _styles)
                    if(name!="focus")
                    {
                        var m=style.GetMinimumSize();margins=new(MathF.Max(margins.X,m.X),MathF.Max(margins.Y,m.Y));
                    }
            return margins+(!_expandIcon?FitIcon(default):default);
        }
    }
}
public abstract class BoxContainer(bool vertical):Container
{
    public bool Vertical {get;}=vertical;
    public enum AlignmentMode { Begin,Center,End }
    private AlignmentMode _alignment;
    public AlignmentMode Alignment
    {
        get=>_alignment;
        set{if(_alignment!=value){_alignment=value;InvalidateLayout();}}
    }
    private int _separation=4;
    public int Separation
    {
        get=>_separation;
        set{if(_separation!=value){_separation=value;InvalidateLayout();}}
    }
}
public class HBoxContainer():BoxContainer(false);
public class VBoxContainer():BoxContainer(true);

public sealed class UiFocus(IReadOnlyList<Control> controls)
{
    public Control? Focused {get;private set;}
    public void Attach(){foreach(var c in controls)c.UiFocus=this;}
    public void Retain(Control? c){if(c is not null&&controls.Contains(c))Focused=c;}
    public void Set(Control c,bool allowDisabled=false)
    {
        if(c.FocusMode==Control.FocusModeEnum.None||c==Focused||!c.IsVisibleInTree()||!c.CanProcess()||
            !allowDisabled&&c is BaseButton {Disabled:true})return;
        var old=Focused;Focused=c;old?._Focus(false);c._Focus(true);
        for(var p=c.Parent;p is not null;p=p.Parent)
            if(p is ScrollContainer {FollowFocus:true} scroll)scroll.EnsureControlVisible(c);
    }
    public void Tab(bool reverse)
    {
        var candidates=controls.Where(c=>c.FocusMode==Control.FocusModeEnum.All&&c.IsVisibleInTree()&&c.CanProcess()&&c is not BaseButton {Disabled:true}).ToArray();
        if(candidates.Length==0)return;
        int i=Array.IndexOf(candidates,Focused);
        Set(candidates[i<0?(reverse?candidates.Length-1:0):
            (i+(reverse?-1:1)+candidates.Length)%candidates.Length]);
    }
}

public static partial class Layout2D
{
    public static void Arrange(Node root,Vector2 viewport)
    {
        // A flow obtains its width from its parent; measured row height then travels back up.
        for(int pass=0;pass<4;pass++)
        {
            long before=HFlowContainer.WrapRevision;
            Walk(root,viewport,false);
            if(before==HFlowContainer.WrapRevision)break;
        }
    }
    private static void Walk(Node node,Vector2 space,bool boxManaged)
    {
        if(node is Control c)
        {
            if(!boxManaged)
            {
                var a=c.Anchors;var o=c.Offsets;var min=Measure(c);
                var left=a[0]*space.X+o[0];var top=a[1]*space.Y+o[1];
                float rawW=a[2]*space.X+o[2]-left,rawH=a[3]*space.Y+o[3]-top;
                float w=Math.Max(min.X,rawW),h=Math.Max(min.Y,rawH);
                static float Shift(Control.GrowDirection dir,float added)=>dir==Control.GrowDirection.Begin?added:dir==Control.GrowDirection.Both?added/2:0;
                c.SetLayoutPosition(new(left-Shift(c.GrowHorizontal,w-rawW),top-Shift(c.GrowVertical,h-rawH)));
                c.SetLayoutSize(new(w,h));
            }
            space=c.Size;
            if(node is ScrollContainer scroll){SortScroll(scroll);return;}
            if(node is HFlowContainer flow){SortFlow(flow);return;}
            if(node is BoxContainer box){Sort(box);return;}
            if(node is MarginContainer or CenterContainer or GridContainer or PanelContainer){SortCommon(c);return;}
        }
        foreach(var child in node.Children)Walk(child,space,false);
    }
    private static Vector2 Measure(Control node)
    {
        if(node is ScrollContainer scroll)return Max(node.Minimum,MeasureScroll(scroll));
        if(node is HFlowContainer flow)
        {
            float width=0;foreach(var child in ChildrenOf(flow))width=MathF.Max(width,Measure(child).X);
            return Max(node.Minimum,new(width,flow.MeasuredHeight));
        }
        if(node is not BoxContainer box)
            return Max(node.Minimum,MeasureCommon(node));
        float main=0,cross=0;int count=0;
        foreach(var child in ChildrenOf(box))
        {
            var min=Measure(child);main+=Axis(min,box.Vertical);
            cross=Math.Max(cross,Axis(min,!box.Vertical));count++;
        }
        if(count>1) main+=(count-1)*box.Separation;
        var v=Point(main,cross,box.Vertical);
        return new(Math.Max(v.X,box.Minimum.X),Math.Max(v.Y,box.Minimum.Y));
    }
    private static Vector2 ScrollContent(ScrollContainer scroll)
    {
        Vector2 size=default;
        foreach(var child in ChildrenOf(scroll))size=Max(size,Measure(child));
        return size;
    }
    private static Vector2 MeasureScroll(ScrollContainer scroll)
    {
        var c=ScrollContent(scroll);
        var h=scroll.HorizontalScrollMode;var v=scroll.VerticalScrollMode;
        float minX=h is ScrollContainer.ScrollMode.Disabled or ScrollContainer.ScrollMode.MaximizeFirst?c.X:0;
        float minY=v is ScrollContainer.ScrollMode.Disabled or ScrollContainer.ScrollMode.MaximizeFirst?c.Y:0;
        if(minX>0&&(ScrollContainer.Shows(v,c.Y,scroll.Size.Y)||v==ScrollContainer.ScrollMode.Reserve))minX+=scroll.VThickness+scroll.HSeparation;
        if(minY>0&&(ScrollContainer.Shows(h,c.X,scroll.Size.X)||h==ScrollContainer.ScrollMode.Reserve))minY+=scroll.HThickness+scroll.VSeparation;
        return new(minX,minY);
    }
    private static void SortScroll(ScrollContainer scroll)
    {
        scroll.SetExtents(ScrollContent(scroll));
        foreach(var child in ChildrenOf(scroll))
        {
            var m=Measure(child);
            var room=new Vector2((child.HorizontalFlags&2)!=0?Math.Max(m.X,scroll.ViewSize.X):m.X,
                (child.VerticalFlags&2)!=0?Math.Max(m.Y,scroll.ViewSize.Y):m.Y);
            Place(child,new(-scroll.ScrollHorizontal,-scroll.ScrollVertical),room);
        }
    }
    private static float Axis(Vector2 v,bool vertical)=>vertical?v.Y:v.X;
    private static Vector2 Point(float main,float cross,bool vertical)=>vertical?new(cross,main):new(main,cross);
    private static int Flags(Control c,bool vertical)=>vertical?c.VerticalFlags:c.HorizontalFlags;

    private static void Sort(BoxContainer b)
    {
        var children=ChildrenOf(b);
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
        float spare=Math.Max(0,MathF.Floor(span)-lengths.Sum());
        float cursor=b.Alignment switch {BoxContainer.AlignmentMode.Center=>MathF.Floor(spare/2),BoxContainer.AlignmentMode.End=>spare,_=>0};
        for(int i=0;i<count;i++)
        {
            var c=children[i];var m=minima[i];
            float cross=MathF.Floor(Axis(b.Size,!b.Vertical));
            var mainFit=Fit(lengths[i],Axis(m,b.Vertical),Flags(c,b.Vertical));
            var crossFit=Fit(cross,Axis(m,!b.Vertical),Flags(c,!b.Vertical));
            c.SetLayoutPosition(Point(cursor+mainFit.Offset,crossFit.Offset,b.Vertical));
            c.SetLayoutSize(Point(mainFit.Size,crossFit.Size,b.Vertical));
            Walk(c,c.Size,true);
            cursor+=lengths[i]+b.Separation;
        }
        foreach(var child in b.Children)if(child is not Control)Walk(child,b.Size,false);
    }
    private static (float Offset,float Size) Fit(float room,float min,int flags)=>(flags&1)!=0?(0,Math.Max(room,min)):
        (flags&8)!=0?(room-min,min):(flags&4)!=0?(MathF.Floor((room-min)/2),min):(0,min);
}
