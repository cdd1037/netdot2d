namespace Godot;

/// <summary>Theme base shared by split containers.</summary>
public abstract class SplitContainer:Container;

/// <summary>Two-pane horizontal split with offset and minimum-width handling.</summary>
public class HSplitContainer:SplitContainer
{
    private int _offset;
    private bool _dragging;
    private float _pressX;
    private int _startOffset;
    private float _split,_base,_leftMinimum,_rightMaximum;
    private Texture2D? GrabberIcon=>FindThemeIcon("grabber");
    internal int Separation=>Math.Max(GrabberIcon?.GetWidth()??0,Math.Max(0,FindThemeConstant("separation")??12));
    private bool _draggingEnabled=true;
    public bool DraggingEnabled
    {
        get=>_draggingEnabled;
        set{if(_draggingEnabled!=value){_draggingEnabled=value;if(!value)EndDrag();InvalidateLayout();}}
    }
    public HSplitContainer()
    {
        VisibilityChanged+=()=>{if(!IsVisibleInTree())EndDrag();};
        MouseEntered+=QueueRedraw;
        MouseExited+=QueueRedraw;
    }
    internal override void CancelPointerGesture()=>EndDrag();
    private void EndDrag()
    {
        if(!_dragging)return;
        _dragging=false;QueueRedraw();DragEnded?.Invoke();
    }
    public int[] SplitOffsets
    {
        get=>[_offset];
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if(value.Length>1)throw new NotSupportedException("only a two-pane HSplitContainer is supported");
            SetSplitOffset(0,value.Length==0?0:value[0]);
        }
    }
    public int GetSplitOffset(int index)=>index==0?_offset:throw new ArgumentOutOfRangeException(nameof(index));
    public void SetSplitOffset(int index,int offset)
    {
        if(index!=0)throw new ArgumentOutOfRangeException(nameof(index));
        if(_offset!=offset){_offset=offset;InvalidateLayout();QueueRedraw();}
    }
    public event Action? DragStarted,DragEnded;
    public event Action<long>? Dragged;
    internal Rect2 Grip {get;private set;}
    internal float Repartition(Control left,Control right,float leftMinimum,float rightMinimum)
    {
        int gap=Separation;float width=MathF.Floor(Size.X);
        var space=MathF.Max(0,width-gap);
        bool a=(left.HorizontalFlags&2)!=0,b=(right.HorizontalFlags&2)!=0;
        _base=a&&b?MathF.Truncate(width*left.Stretch/(left.Stretch+right.Stretch)-gap/2f):a?space:0;
        _leftMinimum=leftMinimum;_rightMaximum=MathF.Max(leftMinimum,space-rightMinimum);
        _split=Math.Clamp(_base+_offset,_leftMinimum,_rightMaximum);
        Grip=new(_split,0,gap,Size.Y);QueueRedraw();return _split;
    }
    internal void ClearGrip(){Grip=default;EndDrag();QueueRedraw();}
    public override bool _HasPoint(Vector2 point)=>DraggingEnabled&&Grip.HasPoint(point);
    public override void _GuiInput(InputEvent input)
    {
        if(!DraggingEnabled||!Grip.HasArea())return;
        if(input is InputEventMouseButton {ButtonIndex:MouseButton.Left} button)
        {
            if(button.Pressed&&Grip.HasPoint(button.Position))
            {
                _dragging=true;QueueRedraw();_pressX=button.Position.X;_startOffset=(int)MathF.Round(_split-_base);
                DragStarted?.Invoke();AcceptEvent();
            }
            else if(!button.Pressed&&_dragging)
            {
                EndDrag();AcceptEvent();
            }
        }
        else if(input is InputEventMouseMotion motion&&_dragging)
        {
            if((motion.ButtonMask&MouseButtonMask.Left)==0){EndDrag();return;}
            int offset=(int)Math.Clamp(_startOffset+motion.Position.X-_pressX,_leftMinimum-_base,_rightMaximum-_base);
            if(offset!=_offset){SetSplitOffset(0,offset);Dragged?.Invoke(offset);}
            AcceptEvent();
        }
    }
    internal override void DrawBuiltIn()
    {
        if(!Grip.HasArea())return;
        if(FindStyleBox("split_bar_background") is {} style)DrawStyleBox(style,Grip);
        bool active=IsHovered()||_dragging;
        if(!active&&GetThemeConstant("autohide")!=0)return;
        if(GrabberIcon is {} icon)
        {
            var size=icon.GetSize();
            if(size.X>0&&size.Y>0)DrawTexture(icon,Grip.Position+(Grip.Size-size)/2);
            return;
        }
        float width=Math.Min(2,Grip.Size.X),height=Math.Min(18,Grip.Size.Y);
        DrawRect(new(Grip.Position+(Grip.Size-new Vector2(width,height))/2,new(width,height)),
            active?new Color(.55f,.60f,.66f):new Color(.33f,.38f,.44f));
    }
}
